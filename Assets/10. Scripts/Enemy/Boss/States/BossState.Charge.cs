// ===== 새로 추가 : 파일 전체 (직선 돌진) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 돌진 (지상 패턴, 중거리) : 대상까지 직선 길이 트였으면 → 준비(범위표시가 차오름) → 그 선 위를 빠르게 돌진 ([변경] 대상 방향으로 고정 거리 dashRange)
    //  [변경] 점프 내려찍기는 BossJumpSlamState로 분리 (거리 구간 · 비중을 따로 쓰게)
    //  - 직선 길이 막혀 있으면 후보에 들지 않는다 (CanPick)
    //  - 판정은 HitUnit (Assets/00. 3D Game/Boss/Hit_BossChargeDash)
    //  - 애니메이션 : Idle(준비) · Run(돌진)
    public class BossChargeState : BossPatternState
    {
        private static readonly int IDLE     = Animator.StringToHash("Idle");
        private static readonly int RUN      = Animator.StringToHash("Run");

        [SerializeField] private float fadeTime = 0.15f; // [변경] 갈래 고르기 값(jumpRate · 점프 거리)은 BossJumpSlamState로

        [Header("직선 돌진")]
        [SerializeField] private float readyTime       = 1f;   // 범위표시가 차오르는 시간 (이 동안 돌진 방향으로 몸을 돌린다)
        [SerializeField] private float dashSpeed       = 18f;
        [SerializeField] private float dashRange       = 30f;  // [변경] 돌진 거리 고정 (브레스 범위처럼. 플레이어 거리와 상관없이 항상 이만큼 달린다)
        [SerializeField] private float rageDashRange   = 36f;  // 새로 추가 : 발악 때 돌진 거리
        [SerializeField] private float overshoot       = 6f;   // [변경] 플레이어를 적어도 이만큼은 지나도록 → 플레이어가 (돌진 거리 - 이 값) 안에 있을 때만 후보에 든다
        // [변경] 삭제 : maxDashDistance (돌진 거리 = dashRange로 고정)
        [SerializeField] private float dashRestTime    = 0.8f; // 돌진이 끝나고 멈춰 있는 시간
        [SerializeField] private HitUnit dashHitPrefab;        // Hit_BossChargeDash (몸을 따라가는 원통, 한 명당 한 번, 밀어내기)
        [SerializeField] private float dashDamageRate  = 1.5f;
        [SerializeField] private DashRangeIndicator dashWarning; // Prefab/RangeIndicator/DashRangeIndicator (돌진할 길 미리 긋기)

        // [변경] ② 점프 내려찍기 값들은 BossJumpSlamState로 옮김

        private SummonHit dashHit; // 지금 돌진 판정 (끊기면 Exit에서 끝낸다)
        private BossBurnScar dashBurnScar; // 새로 추가 : 발악 돌진이 태우는 길 (멈추거나 끊기면 번짐을 멈춘다)

        public override void Initialize(BossController controller)
        {
            base.Initialize(controller);

            // 범위표시는 프리팹 에셋을 연결하면 내 자식으로 하나 만든다 (돌진몹 Dash와 같은 방식)
            if (dashWarning != null && dashWarning.gameObject.scene.IsValid() == false)
                dashWarning = Instantiate(dashWarning, transform);
            if (dashWarning != null) dashWarning.SetVisible(false);
        }

        // [변경] 직선 길이 트였고, 플레이어가 돌진 범위 안(끝에서 overshoot 앞)일 때만 후보에 든다 (막혔거나 멀면 점프 내려찍기 · 원거리 패턴이 대신)
        public override bool CanPick() => Controller.Target != null
            && Controller.GetTargetDistance() <= DashRange - overshoot
            && Controller.IsDirectPathClear();

        private float DashRange => IsRage ? rageDashRange : dashRange; // 새로 추가 : 지금 페이즈의 돌진 거리

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 돌진은 몸 방향을 이 패턴이 정한다
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            CombatEntity target = Controller.Target;
            Vector3 toTarget = Controller.GetTargetDirection();
            if (target == null || toTarget.sqrMagnitude < 0.01f) return typeof(BossIdleState);

            // [변경] 점프 갈래 삭제 (BossJumpSlamState로 분리)
            if (Controller.IsDirectPathClear() == false) return typeof(BossIdleState); // 막혔으면 쉬면서 기본 추적
            return await DashAsync(toTarget.normalized, token); // [변경] 거리는 고정 (DashRange)
        }

        // 끝까지 갔을 때 / 중간에 끊겼을 때(경직 · 페이즈 전환) 모두 원래대로
        public override void Exit()
        {
            if (dashWarning != null) dashWarning.SetVisible(false);
            EndDashHit();
            Controller.PatternMoveSpeed = 0f;
            Controller.SetUnstoppable(false);
            Controller.StopMove();
            Controller.EndManualRotation();
        }

        #region 직선 돌진

        private async UniTask<Type> DashAsync(Vector3 direction, CancellationToken token) // [변경] distance 매개변수 삭제
        {
            Transform body = Controller.transform;
            float length = Controller.GetReachableDistance(direction, DashRange); // [변경] 플레이어 거리 + overshoot → 고정 거리 (벽에 막히면 거기까지)
            Quaternion startRotation = body.rotation;
            Quaternion endRotation = Quaternion.LookRotation(direction);

            // 준비 : 범위표시가 차오르는 동안 돌진 방향으로 몸을 돌린다 (앞 절반 동안)
            Controller.PlayAnim(IDLE, fadeTime);
            float ready = readyTime / PatternSpeed; // [변경] 발악 때 빨라진다
            float speed = dashSpeed * PatternSpeed; // [변경]
            float waited = 0f;
            while (waited < ready)
            {
                float fill = waited / ready;
                body.rotation = Quaternion.Slerp(startRotation, endRotation, fill * 2f);
                ShowDashWarning(direction, length, fill);

                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }
            if (dashWarning != null) dashWarning.SetVisible(false);
            body.rotation = endRotation;

            // 돌진 : 그 선 위로만 (막히면 그 자리에서 끝). 넉백 · 밀어내기 무시
            Controller.SetUnstoppable(true);
            Controller.IsAttacking = true; // 새로 추가 : 준비(범위표시)가 끝났다 → 돌진 동안은 경직으로 안 끊김
            Controller.PatternMoveSpeed = speed; // [변경] dashSpeed → speed (발악 배율) 바닥 높이도 돌진 속도에 맞춰 따라간다 (안 하면 걷기 속도 기준이라 내리막에서 허공에 뜬다)
            await Controller.PlayAnimAsync(RUN, fadeTime, token);
            dashHit = Controller.SpawnHit(dashHitPrefab, body.position, direction, dashDamageRate) as SummonHit;
            if (RushWind != null) RushWind.Play(IsRage); // 새로 추가 : 몸 중심에서 바람이 뒤로 스친다 (발악 = 화염 폭풍)
            if (dashHit != null) dashHit.SetDuration(length / Mathf.Max(speed, 0.01f)); // [변경] dashSpeed → speed
            if (dashHit != null && IsRage) // 새로 추가 : 발악 페이즈면 지나가는 바닥이 보스를 따라 타오른다 (화염구처럼 시간이 지나면 사라짐)
                dashBurnScar = BossBurnScar.SpawnLine(dashHit.BurnScarPrefab, body.position, direction, length, dashHit.HitRadius * 2f, length / Mathf.Max(speed, 0.01f));

            float moved = 0f;
            while (moved < length)
            {
                float stepLength = Mathf.Min(speed * WorldClock.Instance.DeltaTime, length - moved); // [변경] dashSpeed → speed
                if (stepLength > 0f) // 일시정지 중(DeltaTime 0)에는 걸음 검사를 하지 않는다 (0 걸음은 '막힘'으로 나와서)
                {
                    if (Controller.TryChargeStep(direction * stepLength) == false) break; // 벽 · 턱 · 좁은 길목
                    moved += stepLength;
                }
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            EndDashHit(); // [변경] 벽 등에 막혀 일찍 멈추면 불도 거기서 멈춘다 (EndDashHit 안에서)
            Controller.SetUnstoppable(false);
            Controller.IsAttacking = false; // 새로 추가 : 돌진 뒤 쉬는 동안은 다시 경직 가능
            Controller.PatternMoveSpeed = 0f;
            Controller.PlayAnim(IDLE, fadeTime);
            await Controller.WaitSecondsAsync(dashRestTime / PatternSpeed, token); // [변경] 발악 배율
            return typeof(BossIdleState);
        }

        // 내 발밑에서 돌진 방향으로 실제로 갈 수 있는 거리까지, 판정과 같은 폭으로
        //  [변경] 상자 높이 = 경로의 최저 ~ 최고 밟는 높이 (돌진몹과 같은 방식. 내리막 · 오르막도 덮는다)
        private void ShowDashWarning(Vector3 direction, float length, float fill)
        {
            if (dashWarning == null) return;

            Vector3 start = Controller.transform.position;
            float width = dashHitPrefab != null ? dashHitPrefab.HitRadius * 2f : 6f;
            dashWarning.SetVisible(true);
            Controller.GetPathHeightRange(start, direction, length, out float minY, out float maxY);
            dashWarning.Show(start, direction, length, width, minY, maxY, fill);
        }

        private void EndDashHit()
        {
            if (RushWind != null) RushWind.Stop(); // 새로 추가 : 멈추면(끝 · 막힘 · 끊김) 바람도 멈춘다
            if (dashHit != null) dashHit.Finish(); // 남은 이펙트는 멈춘 자리에서 마저 재생 후 풀로
            dashHit = null;
            if (dashBurnScar != null) dashBurnScar.StopSpread(); // 새로 추가 : 불이 보스가 멈춘 자리까지만 (끝까지 달렸으면 그대로)
            dashBurnScar = null;
        }

        #endregion

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 프리팹 · 범위표시를 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            const string folder = "Assets/00. 3D Game/Boss/";
            dashHitPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>(folder + "Hit_BossChargeDash.prefab");
            dashWarning = UnityEditor.AssetDatabase.LoadAssetAtPath<DashRangeIndicator>("Assets/00. 3D Game/Prefab/RangeIndicator/DashRangeIndicator.prefab");
        }
#endif
    }
}
