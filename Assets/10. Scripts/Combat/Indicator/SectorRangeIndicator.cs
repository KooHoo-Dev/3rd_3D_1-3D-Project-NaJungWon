// ===== 새로 추가 : 파일 전체 (부채꼴 범위표시) =====
using UnityEngine;

namespace PROJECT3D
{
    // 부채꼴 범위표시 (브레스). 셰이더 : PROJECT3D/SectorRangeIndicator
    //  - 상자를 꼭짓점 중심 (반경 × 2) 정사각형으로 놓고, 높이는 부채꼴 안 바닥 높이 범위 + 여유로 덮는다
    //  - 셰이더가 꼭짓점 · 방향 · 반경 · 반각으로 부채꼴만 잘라서 그린다 (돌진 / 포격 범위표시와 같은 박스 투영)
    public class SectorRangeIndicator : RangeIndicator
    {
        [Header("높이")]
        [SerializeField] private float heightMargin = 4f; // 최고 / 최저 바닥 높이 차이에 더할 여유 (위아래 반씩)

        private static readonly int OriginId    = Shader.PropertyToID("_Origin");
        private static readonly int ForwardId   = Shader.PropertyToID("_Forward");
        private static readonly int RadiusId    = Shader.PropertyToID("_Radius");
        private static readonly int HalfAngleId = Shader.PropertyToID("_HalfAngle");

        #region 외부 설정

        // origin : 꼭짓점, forward : 가운데 방향(수평), radius : 반경, angle : 전체 각도(도)
        // minY / maxY : 부채꼴 안 바닥 높이 범위, fill : 진행도 0 ~ 1
        public void Show(Vector3 origin, Vector3 forward, float radius, float angle, float minY, float maxY, float fill)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return;
            forward.Normalize();
            radius = Mathf.Max(radius, 0.01f);

            Vector3 center = origin;
            center.y = (minY + maxY) * 0.5f;
            transform.SetPositionAndRotation(center, Quaternion.LookRotation(forward));
            SetWorldScale(new Vector3(radius * 2f, (maxY - minY) + heightMargin, radius * 2f));

            Material.SetVector(OriginId, origin);
            Material.SetVector(ForwardId, forward);
            Material.SetFloat(RadiusId, radius);
            Material.SetFloat(HalfAngleId, Mathf.Clamp(angle * 0.5f, 0f, 180f));
            Material.SetFloat(FillId, Mathf.Clamp01(fill));
            SetVisible(true);
        }

        #endregion
    }
}
