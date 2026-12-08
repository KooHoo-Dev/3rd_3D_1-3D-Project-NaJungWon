using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 사망 상태 : 사망 모션 → 잠깐 쓰러져 있기 → 풀로 반납 → 루프 종료 (null 반환)
    //  - 보상 · 사망 알림은 Boss.Die에서 이미 처리했다
    //  - 공중에서 죽을 때 추락 연출은 4단계(공중 이동)에서 추가
    public class BossDeadState : BossState
    {
        private static readonly int DEATH = Animator.StringToHash("Death"); // [변경] Die 트리거 → 상태를 직접 재생

        [SerializeField] private float fadeTime = 0.2f;   // 새로 추가
        [SerializeField] private float corpseTime = 2f;   // 새로 추가 : 모션이 끝나고 쓰러져 있는 시간 (게임 시간 초)

        public override void Enter()
        {
            Controller.StopMove();
        }

        // [변경] 바로 null 반환 → 모션 · 대기 후 풀 반납
        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            await Controller.PlayAnimAsync(DEATH, fadeTime, token);
            await Controller.WaitAnimAsync(DEATH, 1f, token);
            await Controller.WaitSecondsAsync(corpseTime, token);

            // 반납하면 꺼지면서(OnDisable) 루프 토큰이 취소된다. 이 뒤로는 await 없이 끝낸다
            if (Controller.Boss != null) Controller.Boss.ReturnToPool();
            return null;
        }
    }
}
