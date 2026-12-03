using UnityEngine;

// ===== 새로 추가 : 파일 전체 (둔화) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 맞은 대상 둔화 (이동 속도 감소)
    //  - 공격 프리팹에 붙인다. 몹 공격 / 플레이어 공격 모두 같은 컴포넌트 (HitUnit을 같이 쓰므로)
    //  - 인스펙터 값이 기본. 무기 · 스킬이 레벨 / 진화에 따라 바꾸려면 FireHit 뒤에 Set
    //  - 둔화는 여러 개가 걸려도 가장 센 것 하나만 (StatusHandler)
    public class SlowOnHit : MonoBehaviour, IHitEffect
    {
        [SerializeField] private string statusKey;            // 같은 Key끼리는 다시 맞으면 시간을 새로 센다. 비워 두면 오브젝트 이름
        [SerializeField] [Range(0f, 1f)] private float defaultSlowRate = 0.3f; // 줄어드는 비율 (0.3 = 30% 느려짐)
        [SerializeField] private float defaultDuration = 0f;   // 걸리는 시간 (0이면 Set으로 켤 때만)

        private float slowRate;
        private float duration;

        private string Key => string.IsNullOrEmpty(statusKey) ? gameObject.name : statusKey;

        #region 외부 설정

        // FireHit 뒤에 부른다 (인스펙터 값 대신 이번 공격 값)
        public void Set(float rate, float time)
        {
            slowRate = rate;
            duration = time;
        }

        // 풀에서 다시 꺼낼 때 인스펙터 값으로 되돌린다
        public void ResetEffect()
        {
            slowRate = defaultSlowRate;
            duration = defaultDuration;
        }

        public void Apply(CombatEntity target)
        {
            if (duration <= 0f || slowRate <= 0f || target == null) return;
            target.Status.Apply(Key, StatusType.Slow, duration, slowRate);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
