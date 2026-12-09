// ===== 새로 추가 : 파일 전체 (돌진 패턴 2갈래) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 돌진 (지상 3번 패턴) : 시작 순간 지형을 보고 2갈래 중 하나
    //  ① 직선 돌진   : 대상까지 직선 길이 트였으면 → 준비(범위표시가 차오름) → 그 선 위를 빠르게 돌진 (대상을 지나 overshoot만큼 더)
    //  ② 점프 내려찍기 : 직선 길이 막혔거나(바위 · 언덕 너머) jumpRate 확률로 → 대상 자리로 포물선 점프 → 착지 순간 원형 판정
    //                  착지 자리에 보스 몸이 들어가야만 (좁은 골목 안으로는 못 뛴다)
    //  둘 다 안 되면 패턴을 쓰지 않고 Idle로 (쫓아가는 건 Idle의 기본 추적)
    //  - 판정은 모두 HitUnit (Assets/00. 3D Game/Boss/Hit_BossChargeDash · Hit_BossJumpSlam)
    //  - 애니메이션 : Idle(준비) · Run(돌진) / TakeOff → Glide → FlyToLanding(점프)
    public class BossChargeState : BossPatternState
    {
        private static readonly int IDLE     = Animator.StringToHash("Idle");
        private static readonly int RUN      = Animator.StringToHash("Run");
        private static readonly int TAKE_OFF = Animator.StringToHash("TakeOff");
        private static readonly int GLIDE    = Animator.StringToHash("Glide");
        private static readonly int LANDING  = Animator.StringToHash("FlyToLanding");

        [Header("갈래 고르기")]
        [SerializeField] [Range(0f, 1f)] private float jumpRate = 0.3f; // 직선 길이 트였어도 이 확률로 점프
        [SerializeField] private float jumpMinDistance = 10f;           // 점프는 이 거리 ~ jumpMaxDistance 사이에서만
        [SerializeField] private float jumpMaxDistance = 30f;
        [SerializeField] private float fadeTime = 0.15f;

        [Header("① 직선 돌진")]
        [SerializeField] private float readyTime       = 1f;   // 범위표시가 차오르는 시간 (이 동안 돌진 방향으로 몸을 돌린다)
        [SerializeField] private float dashSpeed       = 18f;
        [SerializeField] private float overshoot       = 6f;   // 대상을 지나 이만큼 더 달린다
        [SerializeField] private float maxDashDistance = 35f;
        [SerializeField] private float dashRestTime    = 0.8f; // 돌진이 끝나고 멈춰 있는 시간
        [SerializeField] private HitUnit dashHitPrefab;        // Hit_BossChargeDash (몸을 따라가는 원통, 한 명당 한 번, 밀어내기)
        [SerializeField] private float dashDamageRate  = 1.5f;
        [SerializeField] private DashRangeIndicator dashWarning; // Prefab/RangeIndicator/DashRangeIndicator (돌진할 길 미리 긋기)

        [Header("② 점프 내려찍기")]
        [SerializeField] private float takeOffTime  = 0.5f; // TakeOff 애니가 이 진행률이 되면 땅을 박찬다
        [SerializeField] private float airTime      = 1.2f; // 공중에 떠 있는 시간 (= 착지 범위표시가 차오르는 시간)
        [SerializeField] private float jumpHeight   = 8f;   // 포물선 꼭대기 높이
        [SerializeField] [Range(0f, 1f)] private float landingAnimAt = 0.6f; // 공중 진행률이 이 값이 되면 착지 애니
        [SerializeField] private float landingAnimSpeed = 3f; // 새로 추가 : 착지 애니 배속 (원본이 길어서 긴장감이 떨어짐)
        [SerializeField] private float landRestTime = 1f;   // 착지 후 멈춰 있는 시간 (플레이어 딜 타이밍)
        [SerializeField] private HitUnit slamHitPrefab;     // Hit_BossJumpSlam (착지 자리 원형, 범위표시 있음)
        [SerializeField] private float slamDamageRate = 2f;
        [SerializeField] private float groundOffset   = 0.01f; // 판정을 바닥에서 살짝 띄우기 (포격몹과 같음. 바닥과 딱 겹치면 범위표시가 안 보임)


        private SummonHit dashHit; // 지금 돌진 판정 (끊기면 Exit에서 끝낸다)

        public override void Initialize(BossController controller)
        {
            base.Initialize(controller);

            // 범위표시는 프리팹 에셋을 연결하면 내 자식으로 하나 만든다 (돌진몹 Dash와 같은 방식)
            if (dashWarning != null && dashWarning.gameObject.scene.IsValid() == false)
                dashWarning = Instantiate(dashWarning, transform);
            if (dashWarning != null) dashWarning.SetVisible(false);
        }

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 돌진 · 점프는 몸 방향을 이 패턴이 정한다
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            CombatEntity target = Controller.Target;
            Vector3 toTarget = Controller.GetTargetDirection();
            if (target == null || toTarget.sqrMagnitude < 0.01f) return typeof(BossIdleState);

            float distance = toTarget.magnitude;
            bool isClear = Controller.IsDirectPathClear();
            Vector3 landPoint = target.transform.position;
            landPoint.y = Controller.GetStandHeight(landPoint); // [변경] 대상 발 높이 → 그 칸의 밟는 높이 (포격몹처럼 바위 위도 그 위에)
            bool canJump = jumpMinDistance <= distance && distance <= jumpMaxDistance && Controller.CanStandAt(landPoint);

            if (canJump && (isClear == false || UnityEngine.Random.value < jumpRate))
                return await JumpSlamAsync(landPoint, token);
            if (isClear)
                return await DashAsync(toTarget.normalized, distance, token);
            return typeof(BossIdleState); // 둘 다 안 되면 쉬면서 기본 추적
        }

        // 끝까지 갔을 때 / 중간에 끊겼을 때(경직 · 페이즈 전환) 모두 원래대로
        public override void Exit()
        {
            if (dashWarning != null) dashWarning.SetVisible(false);
            EndDashHit();
            Controller.IsHeightLocked = false; // 공중에서 끊겨도 바닥 높이로 천천히 내려온다
            Controller.PatternMoveSpeed = 0f;
            Controller.PatternAnimSpeedRate = 1f; // 새로 추가 : 착지 중 끊겨도 배속이 남지 않게
            Controller.SetUnstoppable(false);
            Controller.StopMove();
            Controller.EndManualRotation();
        }

        #region ① 직선 돌진

        private async UniTask<Type> DashAsync(Vector3 direction, float distance, CancellationToken token)
        {
            Transform body = Controller.transform;
            float length = Controller.GetReachableDistance(direction, Mathf.Min(distance + overshoot, maxDashDistance));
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
            Controller.PatternMoveSpeed = speed; // [변경] dashSpeed → speed (발악 배율) 바닥 높이도 돌진 속도에 맞춰 따라간다 (안 하면 걷기 속도 기준이라 내리막에서 허공에 뜬다)
            await Controller.PlayAnimAsync(RUN, fadeTime, token);
            dashHit = Controller.SpawnHit(dashHitPrefab, body.position, direction, dashDamageRate) as SummonHit;
            if (dashHit != null) dashHit.SetDuration(length / Mathf.Max(speed, 0.01f)); // [변경] dashSpeed → speed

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

            EndDashHit();
            Controller.SetUnstoppable(false);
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
            if (dashHit != null) dashHit.Finish(); // 남은 이펙트는 멈춘 자리에서 마저 재생 후 풀로
            dashHit = null;
        }

        #endregion

        #region ② 점프 내려찍기

        private async UniTask<Type> JumpSlamAsync(Vector3 landPoint, CancellationToken token)
        {
            Transform body = Controller.transform;
            Vector3 start = body.position;
            Vector3 flat = landPoint - start;
            flat.y = 0f;
            Quaternion startRotation = body.rotation;
            Quaternion endRotation = Quaternion.LookRotation(flat);

            // 도약 준비 : TakeOff 애니가 takeOffTime이 될 때까지 착지 쪽으로 몸을 돌린다
            Controller.SetUnstoppable(true);
            await Controller.PlayAnimAsync(TAKE_OFF, fadeTime, token);
            float waited = 0f;
            while (waited < 5f) // 안전장치 : 상태 이름이 틀렸을 때 영원히 기다리지 않게
            {
                float time = Controller.GetAnimTime(TAKE_OFF);
                if (time >= takeOffTime) break;
                if (time >= 0f) body.rotation = Quaternion.Slerp(startRotation, endRotation, time / takeOffTime);

                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }
            body.rotation = endRotation;

            // 박차는 순간 착지 자리에 판정을 미리 깔고, 첫 판정 시각 = 착지 시각 (그동안 범위표시가 차오른다)
            SummonHit slam = Controller.SpawnHit(slamHitPrefab, landPoint + Vector3.up * groundOffset, Vector3.forward, slamDamageRate) as SummonHit; // [변경] 방향 정면 고정 (포격몹과 같음)
            float flyTime = airTime / PatternSpeed; // [변경] 발악 때 빨라진다 (공중 시간 = 착지 범위표시 시간)
            if (slam != null) slam.SetDelay(flyTime);

            // 포물선 비행 : 높이는 이 패턴이 직접 (바닥 맞추기 잠금)
            Controller.IsHeightLocked = true;
            Controller.PlayAnim(GLIDE, fadeTime);
            bool isLandingPlayed = false;
            float t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + WorldClock.Instance.DeltaTime / Mathf.Max(flyTime, 0.01f)); // [변경] airTime → flyTime
                Vector3 position = Vector3.Lerp(start, landPoint, t);
                position.y += 4f * jumpHeight * t * (1f - t); // 0 → 꼭대기(jumpHeight) → 0
                body.position = position;

                if (isLandingPlayed == false && t >= landingAnimAt)
                {
                    isLandingPlayed = true;
                    Controller.PatternAnimSpeedRate = landingAnimSpeed; // 새로 추가 : 착지 애니만 빠르게
                    Controller.PlayAnim(LANDING, fadeTime);
                }
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            Controller.IsHeightLocked = false;
            Controller.SetUnstoppable(false);

            // 새로 추가 : 빠르게 재생한 착지 애니가 끝나면 배속을 되돌리고 대기 자세로
            await Controller.WaitAnimAsync(LANDING, 1f, token);
            Controller.PatternAnimSpeedRate = 1f;
            Controller.PlayAnim(IDLE, fadeTime);

            await Controller.WaitSecondsAsync(landRestTime / PatternSpeed, token); // [변경] 발악 배율
            return typeof(BossIdleState);
        }

        #endregion

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 프리팹 · 범위표시를 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            const string folder = "Assets/00. 3D Game/Boss/";
            dashHitPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>(folder + "Hit_BossChargeDash.prefab");
            slamHitPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>(folder + "Hit_BossJumpSlam.prefab");
            dashWarning = UnityEditor.AssetDatabase.LoadAssetAtPath<DashRangeIndicator>("Assets/00. 3D Game/Prefab/RangeIndicator/DashRangeIndicator.prefab");
        }
#endif
    }
}
