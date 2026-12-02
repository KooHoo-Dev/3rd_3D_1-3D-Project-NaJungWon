using UnityEngine;

namespace PROJECT3D
{
    // 포격 범위표시 (구 판정). 셰이더 : PROJECT3D/ArtilleryRangeIndicator
    //  - 상자를 판정 구에 딱 맞게 감싼다
    //  - 표면이 구 안이면 그 표면에(경사 / 장애물 위도 실제 판정 모양 그대로), 아니면 구 중심 높이 허공에 원으로 그린다
    public class ArtilleryRangeIndicator : RangeIndicator
    {
        private static readonly int CenterId = Shader.PropertyToID("_Center");
        private static readonly int RadiusId = Shader.PropertyToID("_Radius");

        #region 외부 설정

        // center : 구 중심, radius : 판정 반경, fill : 진행도 0 ~ 1
        public void Show(Vector3 center, float radius, float fill)
        {
            radius = Mathf.Max(radius, 0.01f);

            transform.SetPositionAndRotation(center, Quaternion.identity);
            SetWorldScale(Vector3.one * (radius * 2f * 1.02f)); // 구보다 살짝 크게 (경계가 상자 면에 잘리지 않게)

            Material.SetVector(CenterId, center);
            Material.SetFloat(RadiusId, radius);
            Material.SetFloat(FillId, Mathf.Clamp01(fill));
            SetVisible(true);
        }

        #endregion
    }
}
