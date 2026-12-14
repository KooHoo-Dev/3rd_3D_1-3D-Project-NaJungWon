// ===== 새로 추가 : 파일 전체 (브레스 패턴) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 브레스 (지상 1번 패턴) : 제자리에서 부채꼴 범위를 먼저 보여 주고 → 브레스 애니를 틀며 고개만 부채꼴 안을 왔다갔다 하며 불을 뿜는다
    //  - 패턴 내내 몸은 절대 이동 · 회전하지 않는다 (플레이어 쪽으로 고개를 따라 돌리지도 않음 → 부채꼴 밖으로 피하거나 고개가 지나간 뒤로 파고든다)
    //  - 부채꼴 : 패턴 시작 순간 보스 발밑 · 정면 기준 (range, angle). 범위표시 = SectorRangeIndicator (DTT Arc 구성)
    //  - 고개 : 애니메이션이 정한 자세 위에 목 · 머리 본(neckBones)을 수평으로 나눠 더 돌린다 (LateUpdate)
    //           가운데 → 한쪽 끝 → 가운데 → 반대쪽 끝 → 가운데 (sweepCount번 왕복의 절반씩. 처음 · 끝이 가운데라 튀지 않는다)
    //  - 불꽃 · 판정 : Hit_BossBreath (BossBreathHit). 입(FirePivot)에서 뿜고, 판정은 지금 고개 방향의 줄기
    //  - 좁은 골목에 숨었을 때 쓰는 원거리 패턴 → blockedWeightRate를 크게
    public class BossBreathState : BossPatternState
    {
        [Header("애니메이션")]
        [SerializeField] private string warningAnim = "Idle";           // 범위표시가 차오르는 동안 (임시 : 대기)
        [SerializeField] private string breathAnim  = "RoarSpreadFire"; // 브레스
        [SerializeField] private float  fadeTime    = 0.2f;
        [SerializeField] private float  breathStart = 0.2f;  // 브레스 애니 진행률 : 불 뿜기 시작
        [SerializeField] private float  breathEnd   = 0.85f; // 브레스 애니 진행률 : 불 뿜기 끝
        [SerializeField] private float  endTime     = 0.95f; // 브레스 애니 진행률 : 패턴 끝

        [Header("부채꼴 범위")]
        [SerializeField] private float range       = 18f;  // 반경 (보스 발밑부터)
        [SerializeField] private float angle       = 90f;  // 전체 각도 (도)
        [SerializeField] private float warningTime = 1.5f; // 범위표시가 다 찰 때까지 (다 차면 브레스 애니 시작)
        [SerializeField] private SectorRangeIndicator sectorWarning; // Prefab/RangeIndicator/SectorRangeIndicator
        [SerializeField] private float rageRange   = 24f;  // 새로 추가 : 발악 때 반경
        [SerializeField] private float rageAngle   = 140f; // 새로 추가 : 발악 때 전체 각도
        [SerializeField] private float bandHeightRate = 1.5f; // 새로 추가 : 높이 범위 배율 (줄기 선 높이 ± 그 거리 줄기 반경 × 이 값). 범위가 좁아 경사가 비면 키운다

        [Header("고개 돌리기")]
        [SerializeField] private Transform[] neckBones;     // 목 → 머리 순서 (돌릴 각도를 나눠 가진다). 비우면 고개는 안 돌고 판정 방향만 움직인다
        [SerializeField] private int sweepCount     = 2;    // 한쪽 끝까지 갔다 오는 횟수 (2 = 가운데 → 오른쪽 → 가운데 → 왼쪽 → 가운데)
        [SerializeField] private int rageSweepCount = 3;    // 발악 때

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit breathPrefab;      // Hit_BossBreath (BossBreathHit)
        [SerializeField] private float   damageRate = 1.12f; // [변경] 0.3 → 1.12 (공격력 45 기준 한 틱 50. 한 번에 큰 피해 방지가 있어 연속으로는 안 맞는다) 판정 한 틱의 데미지 = 표의 Damage × 이 값

        // 새로 추가 : 플레이어가 브레스 반경(range) 안에 있을 때만 후보에 든다 (밖이면 닿지도 않는 브레스를 쏘지 않게)
        public override bool CanPick() => Controller.Target != null && Controller.GetTargetDistance() <= Range; // [변경] range → Range (발악 때 넓어짐)

        // 새로 추가 : 지금 페이즈의 부채꼴 (발악 때 넓고 길다)
        private float Range => IsRage ? rageRange : range;
        private float Angle => IsRage ? rageAngle : angle;

        private Vector3 sectorOrigin;  // 부채꼴 꼭짓점 (패턴 시작 때 보스 발밑)
        private Vector3 sectorForward; // 부채꼴 가운데 방향 (패턴 시작 때 보스 정면)
        // 새로 추가 : 부채꼴 범위의 줄기 모양 높이 범위 (패턴 시작 때 정한다. 입 쪽 → 끝으로 중심 · 절반이 이어진다)
        private float   bandMouth;      // 꼭짓점 → 입 수평 거리
        private float   bandStartY;     // 입 쪽 중심 (입 높이)
        private float   bandStartHalf;  // 입 쪽 절반 (줄기 시작 반경 × 배율)
        private float   bandEndY;       // 끝 중심 (줄기 끝 = 발밑 높이)
        private float   bandEndHalf;    // 끝 절반 (줄기 끝 반경 × 배율)
        private Vector2 bandTilt;       // 새로 추가 : 보스가 선 경사 기울기 (끝 높이 · 줄기 끝이 이 기울기를 따른다)
        private BossBreathHit breathHit;
        private bool  isBreathing;     // 지금 불을 뿜는 중 (LateUpdate가 고개를 돌린다)
        private float headYaw;         // 지금 고개 각도 (가운데 0, 오른쪽 +)

        public override void Initialize(BossController controller)
        {
            base.Initialize(controller);

            // 범위표시는 프리팹 에셋을 연결하면 내 자식으로 하나 만든다
            if (sectorWarning != null && sectorWarning.gameObject.scene.IsValid() == false)
                sectorWarning = Instantiate(sectorWarning, transform);
            if (sectorWarning != null) sectorWarning.SetVisible(false);
        }

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 패턴 내내 몸을 돌리지 않는다
            Controller.StopMove();
            isBreathing = false;
            headYaw = 0f;
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            Transform body = Controller.transform;
            sectorOrigin = body.position;
            sectorForward = body.forward;
            GetBeamBand(sectorOrigin, GetFirePoint(), out bandMouth, out bandStartY, out bandStartHalf, out bandEndY, out bandEndHalf); // 새로 추가 : 줄기 원뿔 모양 높이 범위
            bandTilt = SectorRangeIndicator.GetTilt(Controller.BodyUp); // 새로 추가 : 몸이 기울어진 경사 (평지 = 0)
            if (sectorWarning != null) sectorWarning.SetBeamBand(bandMouth, bandStartY, bandStartHalf, bandEndY, bandEndHalf, bandTilt); // 새로 추가 : 이 안 바닥에만 그린다 // [변경] + 기울기
            sectorForward.y = 0f;
            sectorForward.Normalize();

            // 1. 범위표시가 차오른다 (제자리)
            Controller.PlayAnim(Animator.StringToHash(warningAnim), fadeTime);
            float waited = 0f;
            float warning = warningTime / PatternSpeed; // [변경] 발악 때 빨리 찬다
            while (waited < warning)
            {
                ShowSector(waited / warning);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }
            ShowSector(1f); // 브레스 동안 다 찬 채로 둔다
            Controller.IsAttacking = true; // 새로 추가 : 범위표시가 다 찼다 → 여기부터 공격 (경직으로 안 끊김)

            // 2. 브레스 애니 → breathStart ~ breathEnd 동안 고개를 왔다갔다 하며 불을 뿜는다
            int breathHash = Animator.StringToHash(breathAnim);
            await Controller.PlayAnimAsync(breathHash, fadeTime, token);

            int sweeps = IsRage ? rageSweepCount : sweepCount;
            waited = 0f;
            while (waited < 10f) // 안전장치 : 상태 이름이 틀렸을 때 영원히 기다리지 않게
            {
                float time = Controller.GetAnimTime(breathHash);
                if (time >= endTime) break;

                if (time >= breathStart && time < breathEnd)
                {
                    if (breathHit == null) StartBreath();
                    float progress = Mathf.InverseLerp(breathStart, breathEnd, time);
                    headYaw = Angle * 0.5f * Mathf.Sin(Mathf.PI * sweeps * progress); // 가운데에서 시작해 가운데에서 끝난다
                }
                else if (time >= breathEnd && breathHit != null)
                {
                    StopBreath();
                }

                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }

            StopBreath();
            Controller.IsAttacking = false; // 새로 추가
            return typeof(BossIdleState);
        }

        public override void Exit()
        {
            StopBreath(); // 끊겨도(경직 · 페이즈 전환) 불꽃 · 범위표시를 끈다
            Controller.EndManualRotation();
        }

        // 애니메이션이 자세를 정한 뒤 : 고개를 더 돌리고, 돌린 입 위치로 불꽃 · 판정을 맞춘다
        private void LateUpdate()
        {
            if (isBreathing == false) return;

            ApplyHeadYaw(headYaw);

            if (breathHit != null)
            {
                Vector3 direction = Quaternion.AngleAxis(headYaw, Vector3.up) * sectorForward;
                Vector3 end = sectorOrigin + direction * Range;
                end.y += (bandTilt.x * direction.x + bandTilt.y * direction.z) * Range; // 새로 추가 : 끝 높이도 보스가 선 경사를 따른다
                breathHit.SetBeam(GetFirePoint(), end); // [변경] 입 → 부채꼴 끝 (고개 방향)
            }
        }

        #region 내부 설정

        private void StartBreath()
        {
            isBreathing = true;
            breathHit = Controller.SpawnHit(breathPrefab, GetFirePoint(), sectorForward, damageRate) as BossBreathHit;
            if (breathHit != null) // 새로 추가 : 브레스 줄기 아래 바닥이면서 부채꼴 범위의 높이 범위(줄기 원뿔 모양) 안인 바닥만 태운다 (범위표시가 그리는 곳과 같다)
                breathHit.SetBurnBand(sectorOrigin, Range, bandMouth, bandStartY, bandStartHalf, bandEndY, bandEndHalf, bandTilt); // [변경] + 기울기
        }

        private void StopBreath()
        {
            isBreathing = false;
            headYaw = 0f;
            if (breathHit != null) breathHit.Stop(); // 남은 불꽃이 사라지면 스스로 풀로
            breathHit = null;
            if (sectorWarning != null) sectorWarning.SetVisible(false);
        }

        // 목 · 머리 본에 돌릴 각도를 나눠서 수평(월드 위쪽 축)으로 더 돌린다 → 부모가 돌면 자식도 따라 돌아서 머리는 전체 각도만큼
        private void ApplyHeadYaw(float yaw)
        {
            if (neckBones == null || neckBones.Length == 0) return;

            Quaternion step = Quaternion.AngleAxis(yaw / neckBones.Length, Vector3.up);
            for (int i = 0; i < neckBones.Length; i++)
            {
                Transform bone = neckBones[i];
                if (bone == null) continue;
                bone.rotation = step * bone.rotation;
            }
        }

        // 입 위치 : 보스의 FirePivot (머리 본 아래). 없으면 마지막 목 · 머리 본, 그것도 없으면 몸 앞 위
        private Vector3 GetFirePoint()
        {
            Transform firePivot = Controller.Boss != null ? Controller.Boss.FirePivot : null;
            if (firePivot != null) return firePivot.position;
            if (neckBones != null && neckBones.Length > 0 && neckBones[neckBones.Length - 1] != null)
                return neckBones[neckBones.Length - 1].position;
            return Controller.transform.position + Vector3.up * 4f + sectorForward * 4f;
        }

        // 새로 추가 : 부채꼴 범위의 줄기 모양 높이 범위 (브레스 판정 = 입 → 부채꼴 끝(발밑 높이)으로 굵어지는 원뿔)
        //  입 쪽 : 입 높이 ± 시작 반경 × 배율 → 끝 : 발밑 높이 ± 끝 반경 × 배율 (그 사이는 거리에 따라 이어진다)
        //  [변경] 몸통 높이로 한 칸 높이 범위를 쓰던 것 → 거리마다 줄기 높이 · 굵기에 맞춘다
        private void GetBeamBand(Vector3 origin, Vector3 firePoint, out float mouthDistance, out float startY, out float startHalf, out float endY, out float endHalf)
        {
            Vector3 toMouth = firePoint - origin;
            toMouth.y = 0f;
            mouthDistance = toMouth.magnitude;

            BossBreathHit beam = breathPrefab as BossBreathHit;
            float startRadius = beam != null ? beam.BeamStartRadius : 1.5f;
            float endRadius = beam != null ? beam.BeamEndRadius : 3.5f;

            startY = firePoint.y;
            startHalf = startRadius * bandHeightRate;
            endY = origin.y;
            endHalf = endRadius * bandHeightRate;
        }

        // 부채꼴 범위표시 // [변경] 높이는 패턴 시작 때 정한 줄기 모양 높이 범위(SetBeamBand)로 그린다 (부채꼴 안 바닥 높이를 재던 것 삭제)
        private void ShowSector(float fill)
        {
            if (sectorWarning == null) return;
            sectorWarning.Show(sectorOrigin, sectorForward, Range, Angle, fill); // [변경] 발악 때 넓은 부채꼴
        }

        #endregion

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 프리팹 · 범위표시 · 목 / 머리 본 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            breathPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossBreath.prefab");
            sectorWarning = UnityEditor.AssetDatabase.LoadAssetAtPath<SectorRangeIndicator>("Assets/00. 3D Game/Prefab/RangeIndicator/SectorRangeIndicator.prefab");

            BossController boss = GetComponentInParent<BossController>();
            if (boss == null) return;

            string[] boneNames = { "VolcanoDragon_ Neck", "VolcanoDragon_ Neck1", "VolcanoDragon_ Head" };
            neckBones = new Transform[boneNames.Length];
            Transform[] children = boss.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < boneNames.Length; i++)
            {
                for (int j = 0; j < children.Length; j++)
                {
                    if (children[j].name != boneNames[i]) continue;
                    neckBones[i] = children[j];
                    break;
                }
            }
        }

        // ===== 새로 추가 : 부채꼴 높이 범위 기즈모 =====
        //  - [변경] 줄기 모양 높이 범위 (이 안 바닥 = 범위표시가 그리고 불이 붙는 곳) : 양 끝 · 가운데 줄기를 따라 위 · 아래 선 + 끝 호 + 세로선
        //  - 노랑 = 패턴 중 (실제 부채꼴) / 흰색 = 패턴 밖 (보스 지금 자리 · 정면 · 입 위치, 기본 페이즈 반경 · 각도)
        //  - 패턴 중에는 선택하지 않아도 그린다, 패턴 밖에서는 이 상태 오브젝트를 선택했을 때만
        private void OnDrawGizmos()
        {
            if (Application.isPlaying == false || sectorWarning == null || sectorWarning.gameObject.activeInHierarchy == false) return;
            Gizmos.color = Color.yellow;
            DrawSectorGizmo(sectorOrigin, sectorForward, Range, Angle, bandMouth, bandStartY, bandStartHalf, bandEndY, bandEndHalf, bandTilt); // [변경] 줄기 모양 · 기울기
        }

        private void OnDrawGizmosSelected()
        {
            if (Application.isPlaying) return;
            BossController boss = GetComponentInParent<BossController>();
            Boss body = GetComponentInParent<Boss>();
            if (boss == null) return;
            Vector3 origin = boss.transform.position;
            Vector3 firePoint = body != null && body.FirePivot != null ? body.FirePivot.position : origin + Vector3.up * 4f + boss.transform.forward * 4f;
            GetBeamBand(origin, firePoint, out float mouth, out float startY, out float startHalf, out float endY, out float endHalf); // [변경] 지금 입 위치
            Gizmos.color = Color.white;
            DrawSectorGizmo(origin, boss.transform.forward, range, angle, mouth, startY, startHalf, endY, endHalf, SectorRangeIndicator.GetTilt(boss.BodyUp)); // [변경] + 기울기
        }

        // [변경] 줄기 모양 높이 범위 받음
        private void DrawSectorGizmo(Vector3 origin, Vector3 forward, float radius, float fullAngle, float mouth, float startY, float startHalf, float endY, float endHalf, Vector2 tilt)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return;
            forward.Normalize();

            const int arcSegments = 24;
            const int lineSegments = 12;

            // 양 끝 · 가운데 방향으로 꼭짓점 → 끝까지 위 · 아래 선 (거리마다 높이 범위)
            for (int side = 0; side < 3; side++)
            {
                float rayAngle = (side - 1) * fullAngle * 0.5f;
                Vector3 direction = Quaternion.AngleAxis(rayAngle, Vector3.up) * forward;
                Vector3 prevTop = Vector3.zero;
                Vector3 prevBottom = Vector3.zero;
                for (int i = 0; i <= lineSegments; i++)
                {
                    float distance = radius * i / lineSegments;
                    SectorRangeIndicator.GetBandAt(new Vector2(direction.x, direction.z) * distance, radius, mouth, startY, startHalf, endY, endHalf, tilt, out float minY, out float maxY);
                    Vector3 flat = origin + direction * distance;
                    Vector3 top = new Vector3(flat.x, maxY, flat.z);
                    Vector3 bottom = new Vector3(flat.x, minY, flat.z);
                    if (i > 0)
                    {
                        Gizmos.DrawLine(prevTop, top);
                        Gizmos.DrawLine(prevBottom, bottom);
                    }
                    if (i == 0 || i == lineSegments) Gizmos.DrawLine(top, bottom); // 꼭짓점 · 끝 세로선
                    prevTop = top;
                    prevBottom = bottom;
                }
            }

            // 끝 호 (위 · 아래) // [변경] 방향마다 기울기로 높이가 다르다
            Vector3 prevArcTop = Vector3.zero;
            Vector3 prevArcBottom = Vector3.zero;
            for (int i = 0; i <= arcSegments; i++)
            {
                float rayAngle = Mathf.Lerp(-fullAngle * 0.5f, fullAngle * 0.5f, i / (float)arcSegments);
                Vector3 edgeDirection = Quaternion.AngleAxis(rayAngle, Vector3.up) * forward;
                Vector3 edge = origin + edgeDirection * radius;
                SectorRangeIndicator.GetBandAt(new Vector2(edgeDirection.x, edgeDirection.z) * radius, radius, mouth, startY, startHalf, endY, endHalf, tilt, out float endMin, out float endMax);
                Vector3 arcTop = new Vector3(edge.x, endMax, edge.z);
                Vector3 arcBottom = new Vector3(edge.x, endMin, edge.z);
                if (i > 0)
                {
                    Gizmos.DrawLine(prevArcTop, arcTop);
                    Gizmos.DrawLine(prevArcBottom, arcBottom);
                }
                prevArcTop = arcTop;
                prevArcBottom = arcBottom;
            }
        }
        // ===== 새로 추가 끝 =====
#endif
    }
}
