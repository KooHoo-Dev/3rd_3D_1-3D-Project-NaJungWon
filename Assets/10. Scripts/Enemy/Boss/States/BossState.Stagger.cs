using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 경직 : 큰 데미지 / 무기 스킬 스턴으로 패턴이 끊겼을 때 휘청이는 모션 → Idle
    //  - 들어올 수 있는지(쿨타임, 경직 가능한 패턴인지)는 BossController.TryStagger가 판단
    public class BossStaggerState : BossState
    {
        private static readonly int GET_HIT     = Animator.StringToHash("GetHit1");
        private static readonly int FLY_GET_HIT = Animator.StringToHash("FlyStationaryGetHit");

        [SerializeField] private float fadeTime = 0.1f;

        public override void Enter()
        {
            Controller.StopMove();
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            int hitAnim = Controller.Phase == BossPhase.Air ? FLY_GET_HIT : GET_HIT;

            await Controller.PlayAnimAsync(hitAnim, fadeTime, token);
            await Controller.WaitAnimAsync(hitAnim, 1f, token);

            return typeof(BossIdleState);
        }
    }
}
