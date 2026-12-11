// ===== 새로 추가 : 파일 전체 (보스 화염 공격이 지나간 바닥 : 불탐 → 검게 식음 → 원상복구) =====
using UnityEngine;

namespace PROJECT3D
{
    // 화염 공격 범위에 남는 탄 자국 (그림 + 불꽃 파티클만. 데미지 없음)
    //  - 화염구 폭발(원) · 브레스(부채꼴) · 공중 브레스(직선)가 Spawn으로 꺼내 쓴다 (풀)
    //  - 흐름 : 번짐(spreadTime) → 타는 중(burnTime, 불꽃) → 식음(coolTime) → 검게 남음(holdTime) → 사라짐(fadeTime) → 풀로
    //  - 셰이더 PROJECT3D/BossBurnScar 값(_Spread · _StartBurning · _StopBurning · _Fade)을 MaterialPropertyBlock으로 넣는다
    //  - 불꽃은 모양 안(± margin)에서, 번짐이 닿은 자리에서만 직접 뿜는다 (ParticleSystem.Emit)
    public class BossBurnScar : MonoBehaviour, IObjectPoolItem
    {
        private enum ScarShape { Circle, Sector, Line } // 셰이더 _Shape 값과 같은 순서

        private static readonly int ShapeId     = Shader.PropertyToID("_Shape");
        private static readonly int ShapeSizeId = Shader.PropertyToID("_ShapeSize");
        private static readonly int BoundsId    = Shader.PropertyToID("_Bounds");
        private static readonly int MarginId    = Shader.PropertyToID("_Margin");
        private static readonly int SpreadId    = Shader.PropertyToID("_Spread");
        private static readonly int StartId     = Shader.PropertyToID("_StartBurning");
        private static readonly int StopId      = Shader.PropertyToID("_StopBurning");
        private static readonly int FadeId      = Shader.PropertyToID("_Fade");
        private static readonly int HeightLimitId = Shader.PropertyToID("_HeightLimit"); // 새로 추가 : 높이 제한 (시작 아래 · 위, 끝 아래 · 위)

        [Header("연결 (에디터 메뉴가 넣는다)")]
        [SerializeField] private Renderer scarRenderer;  // 자식 Scar ([변경] 눕힌 판 → 범위를 감싸는 상자 Cube. 셰이더가 상자 안 실제 바닥에 그린다)
        [SerializeField] private ParticleSystem flames;  // 자식 Flames (Emit으로만 뿜는다)
        [SerializeField] private ParticleSystem smoke;   // 자식 Smoke  (없으면 생략)

        [Header("모양")]
        [SerializeField] private float margin       = 0.6f;  // 범위 밖으로 번지는 정도 (미터, ±)
        [SerializeField] private float projectHeight = 8f;  // [변경] groundOffset → 상자 높이 (위아래 절반씩. 울퉁불퉁한 바닥을 이만큼 덮는다)
        [SerializeField] private LayerMask groundMask = (1 << 10) | (1 << 11); // 새로 추가 : 불꽃을 바닥 높이에 붙이는 레이캐스트 대상 ([변경] 10 Ground + 11 Obstacle : 장애물 위에도 불꽃)
        [SerializeField] private float heightSampleSpacing = 3f;  // 새로 추가 : 범위 안 바닥 높이를 재는 간격 (미터). 경사 · 언덕을 따라 상자를 늘린다
        [SerializeField] private float heightSearch = 20f;        // 새로 추가 : 바닥 높이를 찾을 때 생긴 자리 위아래로 이만큼까지

        [Header("시간 (게임 시간 초)")]
        [SerializeField] private float spreadTime = 0.5f; // 시작점에서 끝까지 번지는 시간 (브레스는 Spawn에서 따로 준다)
        [SerializeField] private float igniteTime = 0.4f; // 그을림 → 숯불 (StartBurning 0 → 1)
        [SerializeField] private float burnTime   = 2.5f; // 불꽃이 타오르는 시간 (번짐이 끝난 뒤부터)
        [SerializeField] private float coolTime   = 1.5f; // 불빛이 꺼지며 검게 식는 시간 (StopBurning 0 → 1)
        [SerializeField] private float holdTime   = 2f;   // 검게 남아 있는 시간
        [SerializeField] private float fadeTime   = 1.5f; // 조각조각 사라지는 시간

        [Header("불꽃")]
        [SerializeField] private float flameRate = 1.2f;  // 1제곱미터당 초당 불꽃 수 (타는 중 최대)
        [SerializeField] private float smokeRate = 0.15f; // 1제곱미터당 초당 연기 수

        public string Key { get; set; }
        public GameObject GameObject => gameObject;

        private MaterialPropertyBlock block;
        private ScarShape shape;
        private float sizeA;        // 반경 또는 길이
        private float sizeB;        // 부채꼴 반각(라디안) 또는 직선 반폭
        private Vector2 boundsMin;  // 판 범위 (내 기준 x 오른쪽 · y 앞, 미터)
        private Vector2 boundsSize;
        private float area;         // 불꽃 수 계산용 넓이
        private float groundMinY;   // 새로 추가 : 범위 안 가장 낮은 바닥 (월드 높이)
        private float groundMaxY;   // 새로 추가 : 범위 안 가장 높은 바닥
        private float currentSpreadTime;
        private float timer;
        private float flameCount;   // 이번 프레임까지 쌓인 불꽃 수 (소수점은 다음 프레임으로)
        private float smokeCount;
        private float density = 1f; // 새로 추가 : 불꽃 · 연기 수 배율
        private float spreadLimit = 1f; // 새로 추가 : 번짐이 여기까지만 (돌진이 벽에 막혀 일찍 멈추면 거기서 멈춘다)
        // 새로 추가 : 이 높이 사이 바닥만 탄다 (범위 밖 바닥 = 낭떠러지 아래 등은 안 탄다)
        //  [변경] 시작(중심 · 직선 시작) → 끝(반경 · 직선 끝)으로 높이 제한이 이어진다 (브레스 줄기처럼 멀수록 낮아지는 범위)
        private const float NoLimit = 100000f;
        private Vector4 heightLimit = new Vector4(-NoLimit, NoLimit, -NoLimit, NoLimit); // x 시작 아래 · y 시작 위 · z 끝 아래 · w 끝 위

        #region 꺼내기

        // 원 (화염구 폭발) : position = 중심
        public static BossBurnScar SpawnCircle(BossBurnScar prefab, Vector3 position, float radius)
        {
            BossBurnScar scar = Get(prefab);
            if (scar != null) scar.Begin(position, Vector3.forward, ScarShape.Circle, radius, 0f, scar.spreadTime);
            return scar;
        }

        // 부채꼴 (브레스) : position = 꼭짓점, forward = 가운데 방향, angle = 전체 각도(도)
        public static BossBurnScar SpawnSector(BossBurnScar prefab, Vector3 position, Vector3 forward, float radius, float angle, float spreadSeconds)
        {
            BossBurnScar scar = Get(prefab);
            if (scar != null) scar.Begin(position, forward, ScarShape.Sector, radius, angle * 0.5f * Mathf.Deg2Rad, spreadSeconds);
            return scar;
        }

        // 직선 (공중 브레스) : position = 시작점, forward = 진행 방향
        //  [변경] density : 불꽃 · 연기 수 배율 (브레스처럼 여러 개가 겹칠 때 줄인다. 기본 1)
        public static BossBurnScar SpawnLine(BossBurnScar prefab, Vector3 position, Vector3 forward, float length, float width, float spreadSeconds, float density = 1f)
        {
            BossBurnScar scar = Get(prefab);
            if (scar == null) return null;
            scar.Begin(position, forward, ScarShape.Line, length, width * 0.5f, spreadSeconds);
            scar.density = density; // 새로 추가 (Begin이 1로 되돌린 뒤에 넣는다)
            return scar;
        }

        private static BossBurnScar Get(BossBurnScar prefab)
        {
            if (prefab == null || ObjectPoolManager.Instance == null) return null;
            return ObjectPoolManager.Instance.GetObjectOrNull(prefab.gameObject) as BossBurnScar;
        }

        #endregion

        #region UnityMethod

        private void Update()
        {
            float deltaTime = WorldClock.Instance.DeltaTime;
            timer += deltaTime;

            // 단계별 진행도 (시간 순서 : 번짐 → 타기 → 식기 → 유지 → 사라짐)
            float spread  = Mathf.Clamp01(timer / Mathf.Max(currentSpreadTime, 0.01f)) * spreadLimit; // [변경] × spreadLimit
            float ignite  = Mathf.Clamp01(timer / Mathf.Max(currentSpreadTime + igniteTime, 0.01f));
            float coolAt  = currentSpreadTime + burnTime;
            float cool    = Mathf.Clamp01((timer - coolAt) / Mathf.Max(coolTime, 0.01f));
            float fadeAt  = coolAt + coolTime + holdTime;
            float fade    = Mathf.Clamp01((timer - fadeAt) / Mathf.Max(fadeTime, 0.01f));

            SetProgress(spread, ignite, cool, fade);

            // 불꽃 : 타는 동안만 (식기 시작하면 줄어든다)
            float fire = ignite * (1f - cool);
            EmitFlames(spread, fire, deltaTime);

            if (fade >= 1f) ReturnToPool();
        }

        #endregion

        #region 외부 설정

        // 새로 추가 : 번짐을 지금 번진 자리에서 멈춘다 (돌진이 벽에 막히거나 끊겼을 때). 그 뒤 단계(타기 → 식기 → 사라짐)는 지금부터 이어서
        //  - 번짐 시간을 돌진 시간과 같게 꺼냈으므로 '지금 번진 자리' = 보스가 멈춘 자리
        // 새로 추가 : minY ~ maxY 높이 사이 바닥만 태운다 (꺼낸 바로 뒤에 부른다. 범위표시가 범위로 치는 높이와 맞춘다)
        //  상자 높이를 그 사이로 줄이고(셰이더는 상자 안 바닥만 그린다), 불꽃 · 연기도 그 사이 바닥에서만
        public void LimitHeight(float minY, float maxY)
        {
            LimitHeight(minY, maxY, minY, maxY); // [변경] 시작 · 끝 같은 높이
        }

        // 새로 추가 : 시작 → 끝으로 이어지는 높이 제한 (브레스 줄기 아래 직선 : 입 쪽은 높고 끝은 낮다)
        public void LimitHeight(float startMinY, float startMaxY, float endMinY, float endMaxY)
        {
            heightLimit = new Vector4(startMinY, startMaxY, endMinY, endMaxY);
            FitScarToBounds();
            scarRenderer.GetPropertyBlock(block);
            block.SetVector(HeightLimitId, heightLimit);
            scarRenderer.SetPropertyBlock(block);
        }

        public void StopSpread()
        {
            if (timer >= currentSpreadTime) return; // 이미 끝까지 번졌다
            spreadLimit *= timer / Mathf.Max(currentSpreadTime, 0.01f);
            currentSpreadTime = Mathf.Max(timer, 0.01f); // 번짐이 여기서 끝난 것으로
        }

        public void ReturnToPool()
        {
            if (ObjectPoolManager.Instance == null || string.IsNullOrEmpty(Key))
            {
                gameObject.SetActive(false);
                return;
            }
            ObjectPoolManager.Instance.ReturnToPool(this);
        }

        #endregion

        #region 내부 설정

        // 위치 · 방향 · 모양을 정하고 판 크기를 모양에 맞춘 뒤 켠다
        private void Begin(Vector3 position, Vector3 forward, ScarShape newShape, float a, float b, float spreadSeconds)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward.normalized)); // [변경] 띄우지 않는다 (상자가 바닥을 감싼다)

            shape = newShape;
            sizeA = a;
            sizeB = b;
            currentSpreadTime = Mathf.Max(spreadSeconds, 0.01f);
            timer = 0f;
            flameCount = 0f;
            smokeCount = 0f;
            density = 1f; // 새로 추가
            spreadLimit = 1f; // 새로 추가
            heightLimit = new Vector4(-NoLimit, NoLimit, -NoLimit, NoLimit); // 새로 추가 // [변경]

            CalculateBounds();
            MeasureGroundHeight(); // 새로 추가 : 경사 · 언덕 높이 범위
            FitScarToBounds();

            if (block == null) block = new MaterialPropertyBlock();
            scarRenderer.GetPropertyBlock(block);
            block.SetFloat(ShapeId, (float)shape);
            block.SetVector(ShapeSizeId, new Vector4(sizeA, sizeB, 0f, 0f));
            block.SetVector(BoundsId, new Vector4(boundsMin.x, boundsMin.y, boundsSize.x, boundsSize.y));
            block.SetFloat(MarginId, margin);
            block.SetVector(HeightLimitId, heightLimit); // 새로 추가
            scarRenderer.SetPropertyBlock(block);
            SetProgress(0f, 0f, 0f, 0f);

            gameObject.SetActive(true);
            if (flames != null) flames.Play(); // Emit으로만 뿜지만 재생 중이어야 입자가 움직인다 (비율 0 · 반복)
            if (smoke != null) smoke.Play();
        }

        // 모양을 감싸는 사각형 (+ margin). 내 기준 x 오른쪽 · y 앞
        private void CalculateBounds()
        {
            Vector2 min;
            Vector2 max;
            switch (shape)
            {
                case ScarShape.Sector:
                    float side = Mathf.Sin(Mathf.Min(sizeB, Mathf.PI * 0.5f)) * sizeA;
                    float back = sizeB > Mathf.PI * 0.5f ? -Mathf.Cos(sizeB) * sizeA : 0f; // 반각이 90도를 넘으면 뒤로도 벌어진다
                    min = new Vector2(-side, -back);
                    max = new Vector2(side, sizeA);
                    area = sizeA * sizeA * sizeB; // 부채꼴 넓이 = r² × 반각
                    break;
                case ScarShape.Line:
                    min = new Vector2(-sizeB, 0f);
                    max = new Vector2(sizeB, sizeA);
                    area = sizeA * sizeB * 2f;
                    break;
                default:
                    min = new Vector2(-sizeA, -sizeA);
                    max = new Vector2(sizeA, sizeA);
                    area = Mathf.PI * sizeA * sizeA;
                    break;
            }

            float extra = margin + 0.2f; // 들쭉날쭉한 가장자리 + 부드러운 경계
            boundsMin = min - Vector2.one * extra;
            boundsSize = (max - min) + Vector2.one * extra * 2f;
        }

        // ===== 새로 추가 : 범위 안 바닥 높이 범위 (긴 돌진 길 · 브레스처럼 경사를 지나는 범위도 상자가 덮게) =====
        //  범위 사각형을 heightSampleSpacing 간격으로 나눠 위에서 아래로 쏴 가장 낮은 · 높은 바닥을 찾는다
        private void MeasureGroundHeight()
        {
            float baseY = transform.position.y;
            groundMinY = baseY;
            groundMaxY = baseY;

            int countX = Mathf.Clamp(Mathf.CeilToInt(boundsSize.x / heightSampleSpacing), 1, 16);
            int countY = Mathf.Clamp(Mathf.CeilToInt(boundsSize.y / heightSampleSpacing), 1, 32);
            for (int i = 0; i <= countX; i++)
            {
                for (int j = 0; j <= countY; j++)
                {
                    Vector2 p = boundsMin + new Vector2(boundsSize.x * i / countX, boundsSize.y * j / countY);
                    Vector3 world = transform.TransformPoint(new Vector3(p.x, 0f, p.y));
                    if (Physics.Raycast(world + Vector3.up * heightSearch, Vector3.down, out RaycastHit hit, heightSearch * 2f, groundMask, QueryTriggerInteraction.Ignore) == false)
                        continue;
                    groundMinY = Mathf.Min(groundMinY, hit.point.y);
                    groundMaxY = Mathf.Max(groundMaxY, hit.point.y);
                }
            }
        }
        // ===== 새로 추가 끝 =====

        // [변경] 자식 상자(Cube, 한 변 1)를 범위 사각형 × 높이에 맞춘다 : 상자 안 x · z -0.5 ~ 0.5 = 범위 최소 ~ 최대
        //        [변경] 높이 = 범위 안 바닥 높이 범위 + projectHeight (경사를 따라 길게 이어져도 끝까지 덮는다)
        private void FitScarToBounds()
        {
            Transform scar = scarRenderer.transform;
            Vector2 center = boundsMin + boundsSize * 0.5f;
            float bottom = Mathf.Max(groundMinY - projectHeight * 0.5f, Mathf.Min(heightLimit.x, heightLimit.z)); // [변경] 높이 제한 안으로
            float top = Mathf.Min(groundMaxY + projectHeight * 0.5f, Mathf.Max(heightLimit.y, heightLimit.w));    // [변경]
            if (top <= bottom) top = bottom + 0.01f; // 새로 추가 : 제한 안에 바닥이 없으면 납작하게 (아무것도 안 그린다)
            scar.localPosition = new Vector3(center.x, (bottom + top) * 0.5f - transform.position.y, center.y);
            scar.localRotation = Quaternion.identity;
            scar.localScale = new Vector3(boundsSize.x, top - bottom, boundsSize.y);
        }

        private void SetProgress(float spread, float ignite, float cool, float fade)
        {
            scarRenderer.GetPropertyBlock(block);
            block.SetFloat(SpreadId, spread);
            block.SetFloat(StartId, ignite);
            block.SetFloat(StopId, cool);
            block.SetFloat(FadeId, fade);
            scarRenderer.SetPropertyBlock(block);
        }

        // 번짐이 닿은 모양 안 자리에서 불꽃 · 연기 (넓이 × 비율 × 타는 정도만큼)
        private void EmitFlames(float spread, float fire, float deltaTime)
        {
            if (fire <= 0f || deltaTime <= 0f) return;

            flameCount += area * flameRate * fire * density * deltaTime; // [변경] × density
            smokeCount += area * smokeRate * fire * density * deltaTime; // [변경] × density

            while (flameCount >= 1f)
            {
                flameCount -= 1f;
                if (TryPickPoint(spread, out Vector3 point)) Emit(flames, point);
            }
            while (smokeCount >= 1f)
            {
                smokeCount -= 1f;
                if (TryPickPoint(spread, out Vector3 point)) Emit(smoke, point);
            }
        }

        // 범위 사각형에서 몇 번 뽑아 모양 안(± margin) + 번짐이 닿은 자리를 찾는다
        private bool TryPickPoint(float spread, out Vector3 point)
        {
            float maxDistance = sizeA + margin;
            for (int i = 0; i < 6; i++)
            {
                Vector2 p = boundsMin + new Vector2(Random.value * boundsSize.x, Random.value * boundsSize.y);
                if (ShapeDistance(p) > margin * Random.Range(-1f, 1f)) continue;

                float along = shape == ScarShape.Line ? p.y : p.magnitude;
                if (along > spread * maxDistance) continue;

                point = transform.TransformPoint(new Vector3(p.x, 0f, p.y));
                point = SnapToGround(point); // [변경] 울퉁불퉁한 바닥 높이에 붙인다
                float limitT = Mathf.Clamp01(along / Mathf.Max(sizeA, 0.0001f));      // 새로 추가 : 시작 → 끝 비율
                float limitMin = Mathf.Lerp(heightLimit.x, heightLimit.z, limitT);
                float limitMax = Mathf.Lerp(heightLimit.y, heightLimit.w, limitT);
                if (point.y < limitMin || point.y > limitMax) continue; // 새로 추가 : 높이 제한 밖 바닥이면 다른 자리
                return true;
            }
            point = Vector3.zero;
            return false;
        }

        // 새로 추가 : 위에서 아래로 쏴서 바닥 높이 (못 찾으면 그대로)
        private Vector3 SnapToGround(Vector3 point)
        {
            // [변경] 범위 안 가장 높은 바닥 위에서 가장 낮은 바닥 아래까지 (경사 위에서도 바닥을 찾는다)
            float top = groundMaxY + projectHeight * 0.5f;
            float length = (groundMaxY - groundMinY) + projectHeight;
            if (Physics.Raycast(new Vector3(point.x, top, point.z), Vector3.down, out RaycastHit hit, length, groundMask, QueryTriggerInteraction.Ignore))
                return hit.point;
            return point;
        }

        // 셰이더 ShapeDistance와 같은 계산 (미터. 안쪽 음수)
        private float ShapeDistance(Vector2 p)
        {
            float r = p.magnitude;
            switch (shape)
            {
                case ScarShape.Sector:
                    float angle = Mathf.Abs(Mathf.Atan2(p.x, p.y));
                    return Mathf.Max(r - sizeA, (angle - sizeB) * r);
                case ScarShape.Line:
                    return Mathf.Max(Mathf.Abs(p.x) - sizeB, Mathf.Max(-p.y, p.y - sizeA));
                default:
                    return r - sizeA;
            }
        }

        private static void Emit(ParticleSystem particle, Vector3 position)
        {
            if (particle == null) return;
            ParticleSystem.EmitParams emitParams = new ParticleSystem.EmitParams();
            emitParams.position = position;
            emitParams.applyShapeToPosition = false;
            particle.Emit(emitParams, 1);
        }

        #endregion
    }
}
