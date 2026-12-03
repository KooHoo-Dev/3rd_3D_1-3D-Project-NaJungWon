using UnityEngine;

// ===== 새로 추가 : 파일 전체 (넉백) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 맞은 대상 밀어내기
    //  - 공격 프리팹에 붙인다. 몹 공격 / 플레이어 공격 모두 같은 컴포넌트
    //  - 방향 : 공격 위치(이 오브젝트) → 맞은 대상 (수평)
    //  - 몹 : 수평으로만, 저항(Resist)만큼 거리 감소 / 플레이어 : upSpeed로 위로 떠서 진짜 날아감
    //  - 인스펙터 값이 기본. 무기 · 스킬이 바꾸려면 FireHit 뒤에 Set
    public class KnockbackOnHit : MonoBehaviour, IHitEffect
    {
        [SerializeField] private float defaultDistance = 0f;    // 수평으로 밀리는 거리 (0이면 Set으로 켤 때만)
        [SerializeField] private float defaultDuration = 0.25f; // 밀리는 시간 (짧을수록 세게 튕겨 나간다)
        [SerializeField] private float defaultUpSpeed = 0f;     // 위로 띄우는 속도 (플레이어만. 5 ≈ 1.3m 높이)

        private float distance;
        private float duration;
        private float upSpeed;

        #region 외부 설정

        // FireHit 뒤에 부른다 (인스펙터 값 대신 이번 공격 값)
        public void Set(float pushDistance, float pushDuration, float pushUpSpeed)
        {
            distance = pushDistance;
            duration = pushDuration;
            upSpeed = pushUpSpeed;
        }

        // 풀에서 다시 꺼낼 때 인스펙터 값으로 되돌린다
        public void ResetEffect()
        {
            distance = defaultDistance;
            duration = defaultDuration;
            upSpeed = defaultUpSpeed;
        }

        public void Apply(CombatEntity target)
        {
            if (target == null || distance <= 0f || duration <= 0f) return;

            Vector3 direction = target.transform.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) direction = transform.forward; // 정중앙에 맞으면 공격 정면으로
            target.Knockback(direction, distance, duration, upSpeed);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
