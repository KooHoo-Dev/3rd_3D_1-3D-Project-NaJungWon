// ===== 새로 추가 : 파일 전체 (공중 급강하 내려찍기) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 급강하 내려찍기 (공중 패턴) : 지상 돌진의 ② 점프 내려찍기와 같은 방식
    //  1. 정지 비행 : 선회를 멈추고 제자리에서 대상 쪽으로 몸을 돌린다
    //  2. 노리기   : 그 순간 대상 자리를 착지 지점으로 고정 → 착지 자리에 판정을 미리 깔고(범위표시가 차오름) 살짝 솟구친다
    //  3. 급강하   : 착지 지점으로 내리꽂는다 (수평은 일정하게, 높이는 갈수록 빠르게) → 착지 순간 원형 판정
    //  4. 착지 후  : landRestTime 동안 바닥에 머문다 (플레이어 딜 타이밍) → 제자리 이륙(밀어내기) → Idle(다시 선회)
    //  - 착지 자리에 보스 몸이 들어가야만 (좁은 골목 안으로는 못 내려간다). 안 되면 패턴을 쓰지 않고 Idle
    //  - 판정 : Hit_BossJumpSlam (점프 내려찍기와 같은 것)
    //  - 애니메이션 : FlyStationary(정지 비행 · 솟구치기) → Falling(급강하) → FlyToLanding(착지, landingAnimSpeed배속)
    //  - 인스펙터에서 Phases = Air 로 둘 것
    public class BossDiveSlamState : BossPatternState
    {
        private static readonly int FLY_STATIONARY = Animator.StringToHash("FlyStationary");
        private static readonly int FALLING        = Animator.StringToHash("Falling"); // [변경] Glide → Falling (내리꽂는 느낌)
        private static readonly int LANDING        = Animator.StringToHash("FlyToLanding");
        private static readonly int IDLE           = Animator.StringToHash("Idle");

        [SerializeField] private float fadeTime = 0.2f;

        [Header("1. 정지 비행 (노리기 전)")]
        [SerializeField] private float aimTime = 1f; // 제자리에서 대상 쪽으로 몸을 돌리는 시간

        [Header("2. 솟구치기 (착지 지점 고정 뒤)")]
        [SerializeField] private float riseTime   = 0.5f; // 솟구치는 시간
        [SerializeField] private float riseHeight = 3f;   // 솟구치는 높이

        [Header("3. 급강하")]
        [SerializeField] private float diveTime = 0.7f; // 내리꽂는 시간 (솟구치기 + 이 시간 = 착지 범위표시가 차오르는 시간)
        [SerializeField] [Range(0f, 1f)] private float landingAnimAt = 0.85f; // [변경] 0.7 → 0.85 : 급강하 진행률이 이 값이 되면 착지 애니 (떨어지는 모션을 길게)
        [SerializeField] private float landingAnimSpeed = 3f;   // 새로 추가 : 착지 애니 배속 (원본이 길어서 늘어짐). [변경] 2.5 → 3

        [Header("4. 착지 후")]
        [SerializeField] private float landRestTime = 3f; // 바닥에 머무는 시간 (플레이어 딜 타이밍). 이후 제자리 이륙

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit slamHitPrefab;        // Hit_BossJumpSlam (착지 자리 원형, 범위표시 있음)
        [SerializeField] private float   slamDamageRate = 2f;
        [SerializeField] private float   groundOffset   = 0.01f; // 판정을 바닥에서 살짝 띄우기 (바닥과 딱 겹치면 범위표시가 안 보임)

        private SummonHit slamHit; // 깔아 둔 착지 판정 (착지 전에 끊기면 Exit에서 거둔다)
        private bool isLanded;

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 몸 방향은 이 패턴이 정한다
            Controller.StopMove();              // 선회를 멈추고 제자리 정지 비행
            slamHit = null;
            isLanded = false;
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            CombatEntity target = Controller.Target;
            if (target == null || Controller.IsFlying == false) return typeof(BossIdleState);

            Transform body = Controller.transform;

            // 1. 정지 비행 : 대상 쪽으로 몸을 돌린다 (대상을 계속 따라 돈다)
            Controller.PlayAnim(FLY_STATIONARY, fadeTime);
            float aimed = 0f;
            while (aimed < aimTime)
            {
                float deltaTime = WorldClock.Instance.DeltaTime;
                aimed += deltaTime;

                Vector3 toTarget = Controller.GetTargetDirection();
                if (toTarget.sqrMagnitude > 0.01f)
                {
                    Quaternion look = Quaternion.LookRotation(toTarget);
                    body.rotation = Quaternion.Slerp(body.rotation, look, 1f - Mathf.Exp(-6f * deltaTime));
                }
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            // 2. 착지 지점 고정 : 이 순간 대상 자리 (그 칸의 밟는 높이). 몸이 안 들어가면 그만둔다
            Vector3 landPoint = target.transform.position;
            landPoint.y = Controller.GetStandHeight(landPoint);
            if (Controller.CanStandAt(landPoint) == false) return typeof(BossIdleState);

            Vector3 flat = landPoint - body.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f) body.rotation = Quaternion.LookRotation(flat);

            // 착지 자리에 판정을 미리 깔고, 첫 판정 시각 = 착지 시각 (그동안 범위표시가 차오른다)
            slamHit = Controller.SpawnHit(slamHitPrefab, landPoint + Vector3.up * groundOffset, Vector3.forward, slamDamageRate) as SummonHit;
            if (slamHit != null) slamHit.SetDelay(riseTime + diveTime);

            // 솟구치기 : 높이는 이 패턴이 직접 (바닥 맞추기 잠금)
            Controller.SetUnstoppable(true);
            Controller.IsHeightLocked = true;
            Vector3 riseStart = body.position;
            float t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + WorldClock.Instance.DeltaTime / Mathf.Max(riseTime, 0.01f));
                float ease = 1f - (1f - t) * (1f - t); // 처음 빠르게, 끝에 멈칫
                body.position = riseStart + Vector3.up * (riseHeight * ease);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            // 3. 급강하 : 수평은 일정하게, 높이는 갈수록 빠르게 (t²) → 내리꽂는 느낌
            Controller.IsAttacking = true; // 새로 추가 : 급강하부터 착지까지는 경직으로 안 끊김 (정지 비행 · 솟구치기까지는 끊긴다 → 공중 경직 추락)
            Controller.PlayAnim(FALLING, fadeTime); // [변경]
            Vector3 diveStart = body.position;
            bool isLandingPlayed = false;
            t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + WorldClock.Instance.DeltaTime / Mathf.Max(diveTime, 0.01f));
                Vector3 position = Vector3.Lerp(diveStart, landPoint, t);
                position.y = Mathf.Lerp(diveStart.y, landPoint.y, t * t);
                body.position = position;

                if (isLandingPlayed == false && t >= landingAnimAt)
                {
                    isLandingPlayed = true;
                    Controller.PatternAnimSpeedRate = landingAnimSpeed; // 새로 추가 : 착지 애니만 빠르게
                    Controller.PlayAnim(LANDING, fadeTime);
                }
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            // 착지 : 이제 지상 (높이 기준 = 바닥)
            isLanded = true;
            slamHit = null; // 판정은 스스로 터지고 풀로
            Controller.SetFlying(false);
            Controller.IsHeightLocked = false;
            Controller.SetUnstoppable(false);
            Controller.IsAttacking = false; // 새로 추가 : 착지했다 → 바닥에 머무는 동안(딜 타이밍)은 경직 가능

            // 4. 바닥에 머문다 (딜 타이밍) → 제자리 이륙 (밀어내기)
            await Controller.WaitAnimAsync(LANDING, 1f, token);
            Controller.PatternAnimSpeedRate = 1f; // 새로 추가 : 배속 끝
            Controller.PlayAnim(IDLE, fadeTime);
            await Controller.WaitSecondsAsync(landRestTime, token);
            if (Controller.Phase == BossPhase.Air) await Controller.FlyUpAsync(token);

            return typeof(BossIdleState);
        }

        // 끝까지 갔을 때 / 중간에 끊겼을 때(경직 · 페이즈 전환) 모두 원래대로
        public override void Exit()
        {
            // 착지 전에 끊기면 깔아 둔 판정을 거둔다 (보스는 안 내려왔는데 그 자리만 터지지 않게)
            if (isLanded == false && slamHit != null && slamHit.gameObject.activeSelf) slamHit.ReturnToPool();
            slamHit = null;

            Controller.PatternAnimSpeedRate = 1f; // 새로 추가 : 착지 중 끊겨도 배속이 남지 않게
            Controller.IsHeightLocked = false; // 공중에서 끊겨도 비행 / 바닥 높이로 천천히 맞춘다
            Controller.SetUnstoppable(false);
            Controller.EndManualRotation();
        }

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 판정 프리팹 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            slamHitPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossJumpSlam.prefab");
        }
#endif
    }
}
