// ===== 새로 추가 : 파일 전체 (점프 내려찍기 : 돌진 패턴에서 분리) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 점프 내려찍기 (지상 패턴) : 대상이 멀 때 거리를 한 번에 좁히는 패턴
    //  - 대상 자리로 포물선 점프 → 착지 순간 원형 판정
    //  - [변경] 상승은 점점 느려지고, 하강은 점점 빨라진다 (꼭대기는 peakAt 지점, 하강 가속 = fallPower). 멀수록 높이 뛴다
    //  - 착지 자리에 보스 몸이 들어가야만 (좁은 골목 안으로는 못 뛴다)
    //  - 최대 거리 없음 : 멀수록 공중 시간이 길어진다 (jumpSpeed). 원거리 위주로 나오게 하려면 선호 거리를 멀리 (예 20 ~ 999), 구간 밖 비율은 작게
    //  - 판정은 HitUnit (Assets/00. 3D Game/Boss/Hit_BossJumpSlam)
    //  - 애니메이션 : TakeOff → Glide → FlyToLanding
    public class BossJumpSlamState : BossPatternState
    {
        private static readonly int IDLE     = Animator.StringToHash("Idle");
        private static readonly int TAKE_OFF = Animator.StringToHash("TakeOff");
        private static readonly int GLIDE    = Animator.StringToHash("Glide");
        private static readonly int LANDING  = Animator.StringToHash("FlyToLanding");

        [Header("점프 거리")]
        [SerializeField] private float jumpMinDistance = 10f; // 이 거리보다 멀 때만 후보에 든다 (최대 거리 없음 : 멀수록 오래 난다)
        [SerializeField] private float fadeTime = 0.15f;

        [Header("점프 내려찍기")]
        [SerializeField] private float takeOffTime  = 0.5f; // TakeOff 애니가 이 진행률이 되면 땅을 박찬다
        [SerializeField] private float airTime      = 1.2f; // 가장 짧은 공중 시간 (= 착지 범위표시가 차오르는 시간)
        [SerializeField] private float jumpSpeed    = 20f;  // 공중 수평 속도. 멀면 '거리 / 이 값'만큼 오래 난다 (airTime보다 짧아지지는 않음)
        [SerializeField] private float jumpHeight   = 8f;   // 꼭대기 높이 (가장 가까운 거리 jumpMinDistance일 때) // [변경]
        [SerializeField] private float heightPerMeter = 0.5f; // 새로 추가 : jumpMinDistance보다 1m 멀 때마다 꼭대기가 이만큼 높아진다
        [SerializeField] private float maxJumpHeight = 20f; // 멀수록 높이도 올라가는데, 이 높이까지만
        [SerializeField] [Range(0.2f, 0.9f)] private float peakAt = 0.6f; // 새로 추가 : 공중 시간 중 꼭대기에 닿는 지점 (뒤로 갈수록 하강이 짧고 빠르다)
        [SerializeField] [Range(1f, 5f)] private float fallPower = 3f;    // 새로 추가 : 하강 가속 (1 = 일정 속도, 2 = 중력처럼, 클수록 마지막에 빠르게 내려찍는다)
        [SerializeField] [Range(0f, 1f)] private float landingAnimAt = 0.6f; // airTime 기준 진행률. 착지 애니는 착지 '그만큼 전'에 튼다 (오래 날아도 같은 타이밍)
        [SerializeField] private float landingAnimSpeed = 3f; // 착지 애니 배속 (원본이 길어서 긴장감이 떨어짐)
        [SerializeField] private float landRestTime = 1f;   // 착지 후 멈춰 있는 시간 (플레이어 딜 타이밍)
        [SerializeField] private HitUnit slamHitPrefab;     // Hit_BossJumpSlam (착지 자리 원형, 범위표시 있음)
        [SerializeField] private float slamDamageRate = 2f;
        [SerializeField] private float groundOffset   = 0.01f; // 판정을 바닥에서 살짝 띄우기 (바닥과 딱 겹치면 범위표시가 안 보임)

        // 거리 구간 안이고, 대상 자리에 보스가 설 수 있을 때만 후보에 든다
        public override bool CanPick()
        {
            if (Controller.Target == null) return false;

            if (Controller.GetTargetDistance() < jumpMinDistance) return false;
            return Controller.CanStandAt(GetLandPoint());
        }

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 점프는 몸 방향을 이 패턴이 정한다
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            if (Controller.Target == null) return typeof(BossIdleState);

            Vector3 landPoint = GetLandPoint();
            if (Controller.CanStandAt(landPoint) == false) return typeof(BossIdleState); // 고른 사이 대상이 골목으로 들어갔으면 쉬면서 추적

            Transform body = Controller.transform;
            Vector3 start = body.position;
            Vector3 flat = landPoint - start;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.01f) return typeof(BossIdleState);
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

            Controller.IsAttacking = true; // 새로 추가 : 박차는 순간부터 착지까지는 경직으로 안 끊김 (공중에서 끊기면 어색하다). 도약 자세까지는 끊긴다
            // 박차는 순간 착지 자리에 판정을 미리 깔고, 첫 판정 시각 = 착지 시각 (그동안 범위표시가 차오른다)
            SummonHit slam = Controller.SpawnHit(slamHitPrefab, landPoint + Vector3.up * groundOffset, Vector3.forward, slamDamageRate) as SummonHit;
            float flyTime = Mathf.Max(airTime, flat.magnitude / Mathf.Max(jumpSpeed, 0.01f)) / PatternSpeed; // 멀수록 오래 난다 · 발악 때 빨라진다 (공중 시간 = 착지 범위표시 시간)
            float height = Mathf.Min(jumpHeight + Mathf.Max(0f, flat.magnitude - jumpMinDistance) * heightPerMeter, maxJumpHeight); // [변경] 오래 날수록 → 멀수록 높게
            float landingLeadTime = airTime * (1f - landingAnimAt) / PatternSpeed; // 착지 이 시간 전에 착지 애니
            if (slam != null) slam.SetDelay(flyTime);
            if (slam != null && IsRage) slam.EnableBurnScar(); // 새로 추가 : 발악 페이즈면 착지 이펙트와 함께 착지 범위 바닥이 탄다 (화염구처럼 시간이 지나면 사라짐)

            // 포물선 비행 : 높이는 이 패턴이 직접 (바닥 맞추기 잠금)
            Controller.IsHeightLocked = true;
            Controller.PlayAnim(GLIDE, fadeTime);
            bool isLandingPlayed = false;
            float t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + WorldClock.Instance.DeltaTime / Mathf.Max(flyTime, 0.01f));
                Vector3 position = Vector3.Lerp(start, landPoint, t);
                position.y += GetJumpHeight(t) * height; // [변경] 0 → 꼭대기(height) → 0 : 상승은 느려지고 하강은 빨라진다
                body.position = position;

                if (isLandingPlayed == false && (1f - t) * flyTime <= landingLeadTime)
                {
                    isLandingPlayed = true;
                    Controller.PatternAnimSpeedRate = landingAnimSpeed; // 착지 애니만 빠르게
                    Controller.PlayAnim(LANDING, fadeTime);
                }
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            Controller.IsHeightLocked = false;
            Controller.SetUnstoppable(false);
            Controller.IsAttacking = false; // 새로 추가 : 착지했다 → 착지 후 휴식(딜 타이밍)은 경직 가능

            // 빠르게 재생한 착지 애니가 끝나면 배속을 되돌리고 대기 자세로
            await Controller.WaitAnimAsync(LANDING, 1f, token);
            Controller.PatternAnimSpeedRate = 1f;
            Controller.PlayAnim(IDLE, fadeTime);

            await Controller.WaitSecondsAsync(landRestTime / PatternSpeed, token); // 발악 배율
            return typeof(BossIdleState);
        }

        // 끝까지 갔을 때 / 중간에 끊겼을 때(경직 · 페이즈 전환) 모두 원래대로
        public override void Exit()
        {
            Controller.IsHeightLocked = false; // 공중에서 끊겨도 바닥 높이로 천천히 내려온다
            Controller.PatternAnimSpeedRate = 1f; // 착지 중 끊겨도 배속이 남지 않게
            Controller.SetUnstoppable(false);
            Controller.StopMove();
            Controller.EndManualRotation();
        }

        // 새로 추가 : 진행률 t(0 ~ 1) → 높이 비율 (0 → 1 → 0)
        //  상승(0 ~ peakAt) : 점점 느려지며 꼭대기로 / 하강(peakAt ~ 1) : fallPower 제곱으로 점점 빨라지며 내려찍는다
        private float GetJumpHeight(float t)
        {
            if (t < peakAt)
            {
                float rise = 1f - t / peakAt;
                return 1f - rise * rise;
            }
            float fall = (t - peakAt) / Mathf.Max(1f - peakAt, 0.01f);
            return 1f - Mathf.Pow(fall, fallPower);
        }

        // 대상 자리의 밟는 높이 (바위 위에 있으면 그 위로)
        private Vector3 GetLandPoint()
        {
            Vector3 landPoint = Controller.Target.transform.position;
            landPoint.y = Controller.GetStandHeight(landPoint);
            return landPoint;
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
