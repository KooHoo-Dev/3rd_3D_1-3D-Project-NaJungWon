using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // [변경] 대기 상태 : idleTime 동안 멀면 쫓고 가까우면 제자리에서 쉰 뒤(플레이어 쪽으로 돌지 않음),
    //  옆 / 뒤에 있으면 회전 밀어내기 → 아니면 지금 페이즈의 패턴을 무작위로 고른다
    //  - 2D EnemyController의 IdleStateCoroutine과 같은 역할
    public class BossIdleState : BossState
    {
        // [변경] 대기 애니 재생(IDLE 해시 · fadeTime)은 BossController.StartLocomotion으로 옮김 (대기 / 걷기 / 달리기를 컨트롤러가 직접 튼다)

        [Header("대기 설정")]
        [SerializeField] private float idleTime = 2f; // 패턴 사이 쉬는 시간 (게임 시간 초)
        [SerializeField] [Range(0f, 1f)] private float rageIdleRate = 0.5f; // 새로 추가 : 발악 때 쉬는 시간 배율

        // 새로 추가 : 패턴 · 경직이 다른 애니메이션을 틀어 놓았으므로 대기 애니로 되돌린다
        //  - 공중 대기(FlyStationary)는 4단계(공중 이동)에서 추가
        public override void Enter()
        {
            Controller.StartLocomotion(); // [변경] PlayAnim(IDLE) → 대기 / 걷기 / 달리기 자동
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            // 새로 추가 : 공중 페이즈인데 바닥에 있으면 (테스트로 Air 시작 등) 먼저 제자리 이륙
            if (Controller.Phase == BossPhase.Air && Controller.IsFlying == false)
            {
                await Controller.FlyUpAsync(token);
                return typeof(BossIdleState);
            }

            float waitTime = Controller.Phase == BossPhase.Rage ? idleTime * rageIdleRate : idleTime; // [변경] 발악 때 덜 쉰다

            float waited = 0f;
            while (waited < waitTime)
            {
                float deltaTime = WorldClock.Instance.DeltaTime;
                if (Controller.IsFlying) Controller.Orbit(deltaTime); // [변경] 떠 있으면 대상 둘레를 선회
                else Controller.ChaseTarget(deltaTime);
                waited += deltaTime;

                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            // 새로 추가 : 휴식이 끝나면 플레이어 위치를 보고, 옆 / 뒤면 회전 밀어내기 먼저 (끝나면 회전 밀어내기가 다음 패턴을 고른다)
            Type turn = Controller.FindReactivePattern();
            if (turn != null) return turn;

            return Controller.PickPattern();
        }

        public override void Exit()
        {
            Controller.StopMove();
        }
    }
}
