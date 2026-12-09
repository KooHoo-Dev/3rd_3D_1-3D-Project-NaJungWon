using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 체력 50% : 날개를 쳐서 주변 플레이어를 밀어내고 이륙 → 공중 페이즈
    //  - [변경] 날개를 내려치는 순간부터 떠오른다 (SetFlying). 공중 이동은 다음 단계
    public class BossTakeOffState : BossPhaseChangeState
    {
        private static readonly int TAKE_OFF = Animator.StringToHash("TakeOff");

        [Header("이륙 연출")]
        [SerializeField] private float fadeTime = 0.2f;
        [SerializeField] [Range(0f, 1f)] private float pushTiming = 0.4f; // 날개를 내려치는 순간 (TakeOff 진행률)

        protected override BossPhase NextPhase => BossPhase.Air;

        protected override async UniTask PlayChangeAsync(CancellationToken token)
        {
            await Controller.PlayAnimAsync(TAKE_OFF, fadeTime, token);
            await Controller.WaitAnimAsync(TAKE_OFF, pushTiming, token);
            PushPlayers();
            Controller.SetFlying(true); // 새로 추가
            await Controller.WaitAnimAsync(TAKE_OFF, 1f, token);
        }
    }
}
