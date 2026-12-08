using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 대기 상태 : idleTime 동안 플레이어를 쫓거나 바라본 뒤, 지금 페이즈의 패턴을 무작위로 고른다
    //  - 2D EnemyController의 IdleStateCoroutine과 같은 역할
    public class BossIdleState : BossState
    {
        // 새로 추가 : 대기 애니메이터 상태 (지상 Idle ↔ Walk는 애니메이터의 IsMove로 전환)
        private static readonly int IDLE = Animator.StringToHash("Idle");

        [Header("대기 설정")]
        [SerializeField] private float idleTime = 2f; // 패턴 사이 쉬는 시간 (게임 시간 초)
        [SerializeField] [Range(0f, 1f)] private float rageIdleRate = 0.5f; // 새로 추가 : 발악 때 쉬는 시간 배율
        [SerializeField] private float fadeTime = 0.2f; // 새로 추가 : 패턴 / 경직 애니에서 대기 애니로 넘어가는 시간

        // 새로 추가 : 패턴 · 경직이 다른 애니메이션을 틀어 놓았으므로 대기 애니로 되돌린다
        //  - 공중 대기(FlyStationary)는 4단계(공중 이동)에서 추가
        public override void Enter()
        {
            Controller.PlayAnim(IDLE, fadeTime);
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            float waitTime = Controller.Phase == BossPhase.Rage ? idleTime * rageIdleRate : idleTime; // [변경] 발악 때 덜 쉰다

            float waited = 0f;
            while (waited < waitTime)
            {
                float deltaTime = WorldClock.Instance.DeltaTime;
                Controller.ChaseTarget(deltaTime);
                waited += deltaTime;

                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            return Controller.PickPattern();
        }

        public override void Exit()
        {
            Controller.StopMove();
        }
    }
}
