using UnityEngine;

namespace PROJECT3D
{
    // 맞은 대상 정지 (스턴)
    // [변경] 몹 컨트롤러의 Stun() → 대상의 Status(StatusHandler)에 기절로 건다 (플레이어도 맞으면 걸린다)
    public class StunOnHit : MonoBehaviour, IHitEffect
    {
        // 새로 추가 : 같은 Key끼리는 다시 맞으면 처음부터 다시 센다 / 다른 Key는 따로 걸린다
        //  비워 두면 오브젝트 이름 (풀 복제본도 이름이 같으니 같은 공격끼리 묶인다)
        [SerializeField] private string statusKey;

        private float stunTime;     // 한 번 멈추는 시간 (0이면 정지 효과 없음)
        private int stunCount;      // 몇 번 멈추는지
        private float stunInterval; // 멈춤 사이 간격

        private string Key => string.IsNullOrEmpty(statusKey) ? gameObject.name : statusKey; // 새로 추가

        #region 외부 설정

        // FireHit 뒤에 부른다
        public void Set(float time, int count, float interval)
        {
            stunTime = time;
            stunCount = count;
            stunInterval = interval;
        }

        public void ResetEffect()
        {
            stunTime = 0f; // 정지 효과는 쓰는 공격만 Set으로 켜기
        }

        public void Apply(CombatEntity target)
        {
            if (stunTime <= 0f || target == null) return;
            target.Status.Apply(Key, StatusType.Stun, stunTime, 0f, stunCount, stunInterval); // [변경] enemy.Controller.Stun → target.Status.Apply
        }

        #endregion
    }
}
