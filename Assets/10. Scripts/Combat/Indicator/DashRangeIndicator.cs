using UnityEngine;

namespace PROJECT3D
{
    // 돌진 범위표시 (직사각형 몸통 + 화살촉). 셰이더 : PROJECT3D/DashRangeIndicator
    //  - 상자를 돌진 경로(시작점 ~ 끝점)에 맞춰 놓고, 높이는 경로의 최저 ~ 최고 바닥 높이 + 여유로 덮는다
    //  - 화살촉 크기는 폭 기준 고정, 화살촉 끝 = length
    public class DashRangeIndicator : RangeIndicator
    {
        [Header("높이")]
        [SerializeField] private float heightMargin = 4f; // 경로 최고 / 최저 바닥 높이 차이에 더할 여유 (위아래 반씩)

        private static readonly int LengthId = Shader.PropertyToID("_Length");
        private static readonly int WidthId  = Shader.PropertyToID("_Width");

        #region 외부 설정

        // start : 시작점, direction : 방향(수평), length : 화살촉 끝까지 길이, width : 폭
        // minY / maxY : 경로의 바닥 높이 범위, fill : 진행도 0 ~ 1
        public void Show(Vector3 start, Vector3 direction, float length, float width, float minY, float maxY, float fill)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            direction.Normalize();

            length = Mathf.Max(length, 0.01f);
            width = Mathf.Max(width, 0.01f);

            Vector3 center = start + direction * (length * 0.5f);
            center.y = (minY + maxY) * 0.5f;
            transform.SetPositionAndRotation(center, Quaternion.LookRotation(direction));
            SetWorldScale(new Vector3(width, (maxY - minY) + heightMargin, length));

            Material.SetFloat(LengthId, length);
            Material.SetFloat(WidthId, width);
            Material.SetFloat(FillId, Mathf.Clamp01(fill));
            SetVisible(true);
        }

        #endregion
    }
}
