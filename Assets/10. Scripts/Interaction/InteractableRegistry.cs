using System.Collections.Generic;

// ===== 새로 추가 : 파일 전체 (상호작용 대상 목록) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 지금 맵에 있는 상호작용 대상 목록 (EnemyRegistry / PlayerRegistry와 같은 방식)
    //  - 상호작용 가능해질 때 Add, 쓰거나 꺼질 때 Remove
    public static class InteractableRegistry
    {
        private static readonly List<IInteractable> all = new List<IInteractable>();

        public static IReadOnlyList<IInteractable> All => all;

        #region 외부 설정

        public static void Add(IInteractable target)
        {
            if (target == null || all.Contains(target)) return;
            all.Add(target);
        }

        public static void Remove(IInteractable target)
        {
            all.Remove(target);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
