using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 체력 20% : (공중이면 착지) → 분노 포효로 주변 플레이어를 밀어냄 → 발악 페이즈
    //  - 그로기 없이 바로 발악으로 넘어간다
    public class BossRageRoarState : BossPhaseChangeState
    {
        private static readonly int LANDING = Animator.StringToHash("FlyStationaryToLanding");
        private static readonly int ROAR    = Animator.StringToHash("RoarSpreadFire");

        [Header("포효 연출")]
        [SerializeField] private float fadeTime = 0.2f;
        [SerializeField] [Range(0f, 1f)] private float pushTiming = 0.25f; // 포효가 터지는 순간 (RoarSpreadFire 진행률)
        [SerializeField] private float rageAnimSpeed = 1.3f;               // 발악 페이즈 애니메이션 속도

        protected override BossPhase NextPhase => BossPhase.Rage;

        protected override async UniTask PlayChangeAsync(CancellationToken token)
        {
            // 공중에 있었으면 먼저 착지
            //  [변경] Phase == Air → IsFlying : 경직 연출(추락)로 이미 바닥이면 착지 모션 없이 바로 포효
            if (Controller.IsFlying)
            {
                Controller.SetFlying(false); // 새로 추가 : 바닥 높이로 내려온다
                await Controller.PlayAnimAsync(LANDING, fadeTime, token);
                await Controller.WaitAnimAsync(LANDING, 1f, token);
            }

            await Controller.PlayAnimAsync(ROAR, fadeTime, token);
            await Controller.WaitAnimAsync(ROAR, pushTiming, token);
            PushPlayers();
            if (Controller.TryGetComponent(out BossRageGlow rageGlow)) rageGlow.Ignite(); // 새로 추가 : 포효 + 밀어내기와 함께 몸이 달아오르기 시작
            await Controller.WaitAnimAsync(ROAR, 1f, token);

            Controller.AnimSpeed = rageAnimSpeed; // 이후 모든 패턴이 빨라진다
        }
    }
}
