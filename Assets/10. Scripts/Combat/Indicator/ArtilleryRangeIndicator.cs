using UnityEngine;

namespace PROJECT3D
{
    // 포격 범위표시 (구 판정). 셰이더 : PROJECT3D/ArtilleryRangeIndicator
    //  - 상자를 판정 구에 딱 맞게 감싼다
    //  - 표면이 구 안이면 그 표면에(경사 / 장애물 위도 실제 판정 모양 그대로), 아니면 구 중심 높이 허공에 원으로 그린다
    //  - [변경] 바닥 / 허공 중 하나만 그린다 (픽셀마다 따로 고르다 보니 내리막에서 둘이 겹쳐 두 겹으로 보이던 것)
    //      범위 안 여러 점에서 바닥을 재서, 바닥이 구 높이 범위(중심 ± 반경) 밖인 점(더 높거나 낮음)이 airRatio 이상이면
    //      구 안 바닥 + 그 밖은 허공 원, 아니면 구 안 바닥만 (구 안 바닥은 언제나 바닥에 그린다)
    public class ArtilleryRangeIndicator : RangeIndicator
    {
        private static readonly int CenterId  = Shader.PropertyToID("_Center");
        private static readonly int RadiusId  = Shader.PropertyToID("_Radius");
        private static readonly int AirModeId = Shader.PropertyToID("_AirMode"); // 새로 추가

        // ===== 새로 추가 : 바닥 / 허공 고르기 =====
        [Header("바닥 / 허공 고르기")]
        [SerializeField] private LayerMask groundMask = (1 << 10) | (1 << 11); // 바닥으로 볼 레이어 (Ground · Obstacle)
        [SerializeField] [Range(0f, 1f)] private float airRatio = 0.3f;       // 바닥이 구 높이 범위 밖(위 / 아래)인 점이 이 비율 이상이면 허공에 그린다
        [SerializeField] private int sampleCount = 7;                         // 범위를 가로 · 세로 이만큼 나눠 바닥을 잰다 (원 밖 점은 뺀다)
        [SerializeField] private float heightSearch = 20f;                    // 구 위쪽보다 이만큼 위에서부터 바닥을 찾는다 (구보다 높은 바닥도 재려고)

        private Vector3 lastCenter = new Vector3(float.NaN, 0f, 0f); // 같은 자리 · 반경이면 다시 재지 않는다 (Show는 매 프레임 불린다)
        private float   lastRadius;
        private bool    isAir;
        // ===== 새로 추가 끝 =====

        #region 외부 설정

        // center : 구 중심, radius : 판정 반경, fill : 진행도 0 ~ 1
        public void Show(Vector3 center, float radius, float fill)
        {
            radius = Mathf.Max(radius, 0.01f);

            // 새로 추가 : 자리 · 반경이 바뀌었을 때만 바닥을 다시 재서 바닥 / 허공 고르기
            if (center != lastCenter || Mathf.Abs(radius - lastRadius) > 0.01f)
                isAir = MeasureIsAir(center, radius);

            transform.SetPositionAndRotation(center, Quaternion.identity);
            SetWorldScale(Vector3.one * (radius * 2f * 1.02f)); // 구보다 살짝 크게 (경계가 상자 면에 잘리지 않게)

            Material.SetVector(CenterId, center);
            Material.SetFloat(RadiusId, radius);
            Material.SetFloat(AirModeId, isAir ? 1f : 0f); // 새로 추가 : 0 = 구 안 표면에만, 1 = 허공 원만
            Material.SetFloat(FillId, Mathf.Clamp01(fill));
            SetVisible(true);
        }

        #endregion

        #region 내부 설정

        // ===== 새로 추가 : 범위 안 여러 점에서 바닥을 재서, 바닥이 구 높이 범위 밖인 점의 비율로 허공인지 고른다 =====
        private bool MeasureIsAir(Vector3 center, float radius)
        {
            lastCenter = center;
            lastRadius = radius;

            float sphereBottom = center.y - radius;
            float sphereTop = center.y + radius;
            int count = Mathf.Max(sampleCount, 2);
            int total = 0;
            int outside = 0; // 바닥이 구 높이 범위 밖인 점 수

            for (int x = 0; x < count; x++)
            {
                for (int z = 0; z < count; z++)
                {
                    // -1 ~ 1 격자 → 원 안 점만
                    float u = x / (count - 1f) * 2f - 1f;
                    float v = z / (count - 1f) * 2f - 1f;
                    if (u * u + v * v > 1f) continue;
                    total++;

                    // 구 위쪽보다 heightSearch 위에서 구 바닥까지 쏜다
                    //  - 안 맞음 : 바닥이 구 바닥보다 낮다 (또는 없다) / 구 위쪽보다 높게 맞음 : 바닥이 구보다 높다 → 둘 다 밖
                    Vector3 from = new Vector3(center.x + u * radius, sphereTop + heightSearch, center.z + v * radius);
                    float length = sphereTop + heightSearch - sphereBottom;
                    if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, length, groundMask, QueryTriggerInteraction.Ignore) == false || hit.point.y > sphereTop)
                        outside++;
                }
            }

            return total > 0 && outside >= total * airRatio;
        }
        // ===== 새로 추가 끝 =====

        #endregion
    }
}
