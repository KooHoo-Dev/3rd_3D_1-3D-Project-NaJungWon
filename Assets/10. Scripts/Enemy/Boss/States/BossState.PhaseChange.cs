using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 페이즈 전환 상태의 공통 부모 (이륙 / 분노 포효)
    //  - 들어오면 무적 + 넉백 무시, 나가면 해제 (중간에 끊겨도 Exit에서 해제된다)
    //  - 자식은 PlayChangeAsync에서 연출을 하고, 원하는 시점에 PushPlayers()를 부른다
    //  - 연출이 끝나면 다음 페이즈로 바꾸고 Idle로
    public abstract class BossPhaseChangeState : BossState
    {
        [Header("밀어내기")]
        [SerializeField] private float pushRadius   = 10f;  // 이 반경 안 플레이어를 밀어낸다
        [SerializeField] private float pushDistance = 6f;   // 밀리는 거리
        [SerializeField] private float pushDuration = 0.4f; // 밀리는 시간
        [SerializeField] private float pushUpSpeed  = 3f;   // 위로 띄우는 속도

        protected abstract BossPhase NextPhase { get; }

        public override void Enter()
        {
            if (Controller.Boss != null) Controller.Boss.IsInvincible = true; // 체력이 안 깎인다
            Controller.SetUnstoppable(true);
            Controller.StopMove();
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            await PlayChangeAsync(token);
            Controller.Phase = NextPhase;
            return typeof(BossIdleState);
        }

        public override void Exit()
        {
            if (Controller.Boss != null) Controller.Boss.IsInvincible = false;
            Controller.SetUnstoppable(false);
        }

        // 자식 : 전환 연출 (애니메이션 재생, 밀어내기 시점)
        protected abstract UniTask PlayChangeAsync(CancellationToken token);

        // 주변 플레이어를 보스 바깥쪽으로 밀어낸다 (데미지 없음)
        //  - 대시 중(무적)인 플레이어는 Player.Knockback이 무시한다 → 대시로 피할 수 있다
        protected void PushPlayers()
        {
            Vector3 center = Controller.transform.position;
            IReadOnlyList<Player> players = PlayerRegistry.All;

            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player.Stat.IsDead) continue;

                Vector3 direction = player.transform.position - center;
                direction.y = 0f;
                if (direction.sqrMagnitude > pushRadius * pushRadius) continue;
                if (direction.sqrMagnitude < 0.01f) direction = Controller.transform.forward; // 보스와 겹쳐 있으면 정면으로

                player.Knockback(direction.normalized, pushDistance, pushDuration, pushUpSpeed);
            }
        }

        // 씬 화면에 밀어내기 반경 표시
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.magenta;
            HitGizmo.DrawCircle(transform.position, pushRadius);
        }
    }
}
