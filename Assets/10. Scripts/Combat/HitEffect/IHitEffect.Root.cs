using UnityEngine;

// ===== 새로 추가 : 파일 전체 (속박) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 맞은 대상 속박 (이동 · 점프 불가, 공격 · 스킬은 가능)
    //  - 공격 프리팹에 붙인다. 몹 공격 / 플레이어 공격 모두 같은 컴포넌트
    //  - 인스펙터 값이 기본. 무기 · 스킬이 레벨 / 진화에 따라 바꾸려면 FireHit 뒤에 Set
    //  - 플레이어는 기절 · 속박이 끝난 뒤 1초 면역 / 보스 · 중간보스는 시간 절반 (StatusHandler)
    public class RootOnHit : MonoBehaviour, IHitEffect
    {
        [SerializeField] private string statusKey;           // 같은 Key끼리는 다시 맞으면 시간을 새로 센다. 비워 두면 오브젝트 이름
        [SerializeField] private float defaultDuration = 0f; // 걸리는 시간 (0이면 Set으로 켤 때만)

        private float duration;

        private string Key => string.IsNullOrEmpty(statusKey) ? gameObject.name : statusKey;

        #region 외부 설정

        // FireHit 뒤에 부른다 (인스펙터 값 대신 이번 공격 값)
        public void Set(float time)
        {
            duration = time;
        }

        // 풀에서 다시 꺼낼 때 인스펙터 값으로 되돌린다
        public void ResetEffect()
        {
            duration = defaultDuration;
        }

        public void Apply(CombatEntity target)
        {
            if (duration <= 0f || target == null) return;
            target.Status.Apply(Key, StatusType.Root, duration);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
