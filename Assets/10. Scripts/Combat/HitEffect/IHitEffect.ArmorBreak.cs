using UnityEngine;

// ===== 새로 추가 : 파일 전체 (방어력 감소) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 맞은 대상 방어력 감소 (고정 / %)
    //  - StunOnHit처럼 공격 프리팹에 붙여 두고, 무기 · 스킬 코드가 FireHit 뒤에 Set으로 켠다 (안 켜면 효과 없음)
    //  - 광역 무기 진화 : 공격 간격보다 조금 긴 시간으로 매번 다시 걸면 "범위 안에 있을 때만" 유지된다
    //  - 고정 감소는 0 밑으로 내려가 받는 피해가 늘어난다 / % 감소는 방어력이 양수일 때만
    public class ArmorBreakOnHit : MonoBehaviour, IHitEffect
    {
        // 같은 Key끼리는 다시 맞으면 시간을 새로 센다 / 다른 Key는 따로 걸리고 가장 센 것 하나만 적용
        //  비워 두면 오브젝트 이름 (풀 복제본도 이름이 같으니 같은 공격끼리 묶인다)
        [SerializeField] private string statusKey;

        private float flatDown;    // 고정 감소 수치 (0이면 없음)
        private float percentDown; // % 감소 비율 0~1 (0이면 없음)
        private float duration;    // 걸리는 시간

        private string Key => string.IsNullOrEmpty(statusKey) ? gameObject.name : statusKey;

        #region 외부 설정

        // FireHit 뒤에 부른다
        public void Set(float flat, float percent, float time)
        {
            flatDown = flat;
            percentDown = percent;
            duration = time;
        }

        public void ResetEffect()
        {
            duration = 0f; // 쓰는 공격만 Set으로 켜기
        }

        public void Apply(CombatEntity target)
        {
            if (duration <= 0f || target == null) return;

            if (flatDown > 0f) target.Status.Apply(Key, StatusType.ArmorBreak, duration, flatDown);
            if (percentDown > 0f) target.Status.Apply(Key, StatusType.ArmorShred, duration, percentDown);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
