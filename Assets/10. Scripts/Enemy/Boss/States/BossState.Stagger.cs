using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 경직 : 큰 데미지 / 무기 스킬 스턴으로 패턴이 끊겼을 때 휘청이는 모션 → Idle
    //  - 들어올 수 있는지(쿨타임, 경직 가능한 패턴인지)는 BossController.TryStagger가 판단
    //  - [변경] 날고 있으면 : 맞고 → 바닥으로 추락 → 쿵 → 바닥에서 downTime 동안 무방비 → 다시 이륙 → Idle
    public class BossStaggerState : BossState
    {
        private static readonly int GET_HIT = Animator.StringToHash("GetHit1");
        // [변경] FLY_GET_HIT(FlyStationaryGetHit) 삭제 : 공중 경직은 추락으로

        // ===== 새로 추가 : 공중 경직 (추락) 애니메이션 =====
        private static readonly int FLY_HIT_FALL = Animator.StringToHash("FlyStationaryGetHitToFalling"); // 맞고 떨어지기 시작
        private static readonly int FALLING      = Animator.StringToHash("Falling");                      // 떨어지는 중 (반복)
        private static readonly int LAND_HIT     = Animator.StringToHash("GetHit2");                      // 바닥에 부딪혀 휘청
        private static readonly int IDLE         = Animator.StringToHash("Idle");                         // 바닥에서 무방비
        // ===== 새로 추가 끝 =====

        [SerializeField] private float fadeTime = 0.1f;

        // ===== 새로 추가 =====
        [Header("공중 경직 (추락)")]
        [SerializeField] private float fallGravity  = 30f; // 떨어지는 가속도 (초당 속도 증가)
        [SerializeField] private float fallMaxSpeed = 25f; // 최대 낙하 속도
        [SerializeField] private float downTime     = 3f;  // 바닥에 떨어진 뒤 무방비 시간 (게임 시간 초). 이후 다시 이륙
        // ===== 새로 추가 끝 =====

        public override void Enter()
        {
            Controller.StopMove();
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            if (Controller.IsFlying) return await FallAsync(token); // 새로 추가

            await PlayHitAsync(token); // [변경] 페이즈 전환도 같이 쓰게 분리
            return typeof(BossIdleState);
        }

        // 새로 추가 : 경직 모션만 (지상 = 휘청, 공중 = 추락 → 바닥에 쿵). 페이즈 전환 상태가 전환 연출 전에 빌려 쓴다
        //  - 공중이어도 바닥 무방비 · 재이륙은 하지 않는다 (그건 경직 상태 RunAsync에서만)
        public async UniTask PlayHitAsync(CancellationToken token)
        {
            if (Controller.IsFlying)
            {
                await FallToGroundAsync(token);
                return;
            }

            await Controller.PlayAnimAsync(GET_HIT, fadeTime, token);
            await Controller.WaitAnimAsync(GET_HIT, 1f, token);
        }

        // 새로 추가 : 끊겨도(사망 · 페이즈 전환) 높이 잠금이 남지 않게
        public override void Exit()
        {
            Controller.IsHeightLocked = false;
        }

        // ===== 새로 추가 : 공중 경직 =====
        private async UniTask<Type> FallAsync(CancellationToken token)
        {
            await FallToGroundAsync(token); // [변경] 추락 → 쿵 부분을 분리 (페이즈 전환도 같이 쓴다)

            // 무방비
            Controller.PlayAnim(IDLE, fadeTime);
            await Controller.WaitSecondsAsync(downTime, token);

            // 다시 이륙 (공중 페이즈일 때만. 그사이 페이즈가 바뀌었으면 그대로 바닥)
            if (Controller.Phase == BossPhase.Air) await Controller.FlyUpAsync(token);
            return typeof(BossIdleState);
        }

        // 새로 추가 : 맞고 바닥까지 추락 → 쿵 → 휘청 (FallAsync에서 분리)
        private async UniTask FallToGroundAsync(CancellationToken token)
        {
            Transform body = Controller.transform;

            // 추락 : 높이는 이 상태가 직접 (바닥 맞추기 잠금). 비행은 바로 끈다 → 이후 높이 기준은 바닥
            Controller.SetFlying(false);
            Controller.IsHeightLocked = true;
            await Controller.PlayAnimAsync(FLY_HIT_FALL, fadeTime, token);

            bool isFallingPlayed = false;
            float speed = 0f;
            float waited = 0f;
            while (waited < 10f) // 안전장치 : 바닥을 못 찾아도 영원히 떨어지지 않게
            {
                float deltaTime = WorldClock.Instance.DeltaTime;
                waited += deltaTime;

                // 맞는 모션이 끝났는데 아직 공중이면 떨어지는 모션으로
                if (isFallingPlayed == false && Controller.GetAnimTime(FLY_HIT_FALL) >= 1f)
                {
                    isFallingPlayed = true;
                    Controller.PlayAnim(FALLING, fadeTime);
                }

                speed = Mathf.Min(speed + fallGravity * deltaTime, fallMaxSpeed);
                Vector3 position = body.position;
                float groundY = Controller.GetGroundHeightBelow();
                position.y -= speed * deltaTime;
                if (position.y <= groundY)
                {
                    position.y = groundY;
                    body.position = position;
                    break;
                }
                body.position = position;

                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
            Controller.IsHeightLocked = false;

            // 쿵 → 휘청
            await Controller.PlayAnimAsync(LAND_HIT, fadeTime, token);
            await Controller.WaitAnimAsync(LAND_HIT, 1f, token);
        }
        // ===== 새로 추가 끝 =====
    }
}
