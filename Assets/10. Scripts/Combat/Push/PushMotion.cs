using UnityEngine;

// ===== 새로 추가 : 파일 전체 (진짜 밀림) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 수평으로 밀리는 움직임 계산만 하는 일반 클래스 (CombatEntity.Push)
    //  - 실제로 옮기는 건 주인 : 몹 = EnemyControllerBase (격자 검사), 플레이어 = CharacterController3D (충돌)
    //  - 처음 속도 2 × 거리 ÷ 시간에서 일정하게 줄어들어, duration초 뒤 정확히 distance만큼 가서 멈춘다
    //  - 밀리는 중에 또 밀리면 남은 거리가 더 긴 쪽만 남긴다 (약한 밀림이 센 밀림을 끊지 않게)
    public class PushMotion
    {
        private Vector3 direction;   // 수평 방향 (길이 1)
        private float speed;         // 지금 속도
        private float deceleration;  // 1초마다 줄어드는 속도

        public bool IsActive => speed > 0f;

        // 목표 지점 방식 (지형이 솟을 때 밖으로 밀어내기) : 이미 막힌 칸 안에서 출발하므로 격자 검사를 하지 않는다
        //  목표 칸은 GridObstacle이 갈 수 있는 칸으로 골라 준다
        public bool IgnoreBlock { get; private set; }

        // 남은 거리 (속도가 일정하게 줄어들 때 : v² / 2a)
        public float RemainingDistance => IsActive && deceleration > 0f ? speed * speed / (2f * deceleration) : 0f;

        #region 외부 설정

        public void Start(Vector3 pushDirection, float distance, float duration)
        {
            pushDirection.y = 0f;
            if (pushDirection.sqrMagnitude < 0.0001f || distance <= 0f || duration <= 0f) return;
            if (IsActive && IgnoreBlock) return;                     // 지형 밖으로 빠져나가는 중에는 덮어쓰지 않는다
            if (IsActive && RemainingDistance >= distance) return; // 지금 밀림이 더 멀리 간다

            direction = pushDirection.normalized;
            speed = 2f * distance / duration;
            deceleration = speed / duration;
            IgnoreBlock = false;
        }

        // 목표 지점 방식 : from → target까지 duration초에 정확히 간다 (저항 / 다른 밀림보다 우선)
        public void StartTo(Vector3 from, Vector3 target, float duration)
        {
            Vector3 offset = target - from;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance <= 0.01f || duration <= 0f) return;

            direction = offset / distance;
            speed = 2f * distance / duration;
            deceleration = speed / duration;
            IgnoreBlock = true;
        }

        // 이번 프레임에 움직일 양 (속도는 이 안에서 줄어든다)
        public Vector3 Step(float deltaTime)
        {
            if (IsActive == false || deltaTime <= 0f) return Vector3.zero;

            float nextSpeed = Mathf.Max(0f, speed - deceleration * deltaTime);
            float moved = (speed + nextSpeed) * 0.5f * deltaTime; // 평균 속도 × 시간 (프레임이 달라도 총 거리가 같게)
            speed = nextSpeed;
            if (speed <= 0f) IgnoreBlock = false;
            return direction * moved;
        }

        // 벽에 막혔을 때 / 풀로 돌아갈 때
        public void Stop()
        {
            speed = 0f;
            IgnoreBlock = false;
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
