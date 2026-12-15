using UnityEngine;
using UnityEngine.UI;

namespace PROJECT3D
{
    // 게시판 쪽지 배치 : GridLayoutGroup에 두 가지를 더한다
    // - 마지막 줄이 덜 차면 가운데로 모은다
    // - 손으로 꽂은 것처럼 쪽지를 조금씩 기울인다
    public class NoticeGridLayout : GridLayoutGroup
    {
        private static readonly float[] TiltAngles = { 0.6f, -0.5f, 0.3f, -0.7f, 0.5f, -0.4f, 0.7f };

        public override void SetLayoutVertical()
        {
            base.SetLayoutVertical();

            for (int i = 0; i < rectChildren.Count; i++)
            {
                rectChildren[i].localEulerAngles = new Vector3(0f, 0f, TiltAngles[i % TiltAngles.Length]);
            }

            // 한 줄도 다 못 채우면 GridLayoutGroup이 이미 가운데로 모아 준다
            int lastCount = rectChildren.Count % constraintCount;
            if (constraint != Constraint.FixedColumnCount || lastCount == 0 || rectChildren.Count < constraintCount) return;

            float shift = (constraintCount - lastCount) * (cellSize.x + spacing.x) * 0.5f;
            for (int i = rectChildren.Count - lastCount; i < rectChildren.Count; i++)
            {
                rectChildren[i].anchoredPosition += new Vector2(shift, 0f);
            }
        }
    }
}
