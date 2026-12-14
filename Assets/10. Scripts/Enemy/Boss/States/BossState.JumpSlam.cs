// ===== 새로 추가 : 파일 전체 (점프 내려찍기 : 돌진 패턴에서 분리) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 점프 내려찍기 (지상 패턴) : 대상이 멀 때 거리를 한 번에 좁히는 패턴
    //  - 대상 자리로 포물선 점프 → 착지 순간 원형 판정
    //  - [변경] 포물선 모양은 그대로, 정중앙(꼭대기)까지는 일정한 속도 → 정중앙부터 점점 빨라지며 내려찍는다 (fallSpeedRate). 멀수록 높이 뛰고, 높을수록 더 빠르게 내려찍는다 (maxFallSpeedRate)
    //  - 착지 자리에 보스 몸이 들어가야만 (좁은 골목 안으로는 못 뛴다)
    //  - 최대 거리 없음 : 멀수록 공중 시간이 길어진다 (jumpSpeed). [변경] 단 maxAirTime까지 (더 멀면 그 시간에 맞게 빨리 난다). 원거리 위주로 나오게 하려면 선호 거리를 멀리 (예 20 ~ 999), 구간 밖 비율은 작게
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
        [SerializeField] private float maxAirTime   = 2.5f; // 새로 추가 : 가장 긴 공중 시간. 아주 멀면 이 시간 안에 닿도록 수평 속도가 빨라진다
        [SerializeField] private float jumpSpeed    = 20f;  // 공중 수평 속도. 멀면 '거리 / 이 값'만큼 오래 난다 (airTime보다 짧아지지는 않음)
        [SerializeField] private float jumpHeight   = 8f;   // 꼭대기 높이 (가장 가까운 거리 jumpMinDistance일 때) // [변경]
        [SerializeField] private float heightPerMeter = 0.5f; // 새로 추가 : jumpMinDistance보다 1m 멀 때마다 꼭대기가 이만큼 높아진다
        [SerializeField] [Range(1f, 6f)] private float fallSpeedRate = 3f; // 새로 추가 : 착지 순간 속도 = 앞 절반 속도 × 이 값 (정중앙부터 일정하게 가속. 1 = 가속 없음) // [변경] 가장 낮게 뛸 때 (jumpHeight)
        [SerializeField] private float fallRatePerMeter = 0.15f; // 새로 추가 : 꼭대기가 jumpHeight보다 1m 높을 때마다 착지 속도 배율이 이만큼 커진다
        [SerializeField] [Range(1f, 8f)] private float maxFallSpeedRate = 5f; // 새로 추가 : 착지 속도 배율 상한 (너무 크면 앞에서 오래 떠 있다가 한순간에 떨어진다) // [변경] 최대 높이 삭제 → 배율 상한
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
            float flyTime = Mathf.Clamp(flat.magnitude / Mathf.Max(jumpSpeed, 0.01f), airTime, Mathf.Max(maxAirTime, airTime)) / PatternSpeed; // [변경] 최대 공중 시간 (넘으면 속도를 올린다) // 멀수록 오래 난다 · 발악 때 빨라진다 (공중 시간 = 착지 범위표시 시간)
            float height = jumpHeight + Mathf.Max(0f, flat.magnitude - jumpMinDistance) * heightPerMeter; // [변경] 오래 날수록 → 멀수록 높게 (최대 높이 삭제 : 먼 거리에서 높이만 멈추고 공중 시간은 늘어나 어색하던 것)
            float fallRate = Mathf.Min(fallSpeedRate + (height - jumpHeight) * fallRatePerMeter, Mathf.Max(maxFallSpeedRate, fallSpeedRate)); // 새로 추가 : 높을수록 더 빠르게 내려찍는다
            float landingLeadTime = airTime * (1f - landingAnimAt) / PatternSpeed; // 착지 이 시간 전에 착지 애니
            if (slam != null) slam.SetDelay(flyTime);
            if (slam != null && IsRage) slam.EnableBurnScar(); // 새로 추가 : 발악 페이즈면 착지 이펙트와 함께 착지 범위 바닥이 탄다 (화염구처럼 시간이 지나면 사라짐)

            // 포물선 비행 : 높이는 이 패턴이 직접 (바닥 맞추기 잠금)
            Controller.IsHeightLocked = true;
            if (RushWind != null) RushWind.Play(IsRage); // 새로 추가 : 날아가는 방향으로 바람이 뒤로 스친다 (발악 = 화염 폭풍)
            Controller.PlayAnim(GLIDE, fadeTime);
            bool isLandingPlayed = false;
            float t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + WorldClock.Instance.DeltaTime / Mathf.Max(flyTime, 0.01f));
                float s = GetJumpProgress(t, fallRate); // [변경] 시간 → 포물선 위 진행률 (정중앙부터 빨라진다)
                Vector3 position = Vector3.Lerp(start, landPoint, s);
                position.y += 4f * height * s * (1f - s); // 0 → 꼭대기(height) → 0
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
            if (RushWind != null) RushWind.Stop(); // 새로 추가 : 착지하면 바람도 멈춘다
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
            if (RushWind != null) RushWind.Stop(); // 새로 추가 : 공중에서 끊겨도 바람은 멈춘다
            Controller.PatternAnimSpeedRate = 1f; // 착지 중 끊겨도 배속이 남지 않게
            Controller.SetUnstoppable(false);
            Controller.StopMove();
            Controller.EndManualRotation();
        }

        // 새로 추가 : 시간 진행률 t(0 ~ 1) → 포물선 위 진행률 (0 ~ 1)
        //  앞 절반(시작 → 정중앙)은 일정한 속도, 뒤 절반(정중앙 → 착지)은 일정하게 가속해서 착지 순간 속도 = 앞 속도 × fallRate
        //  전체 시간은 그대로 (= 착지 범위표시 시간)
        private float GetJumpProgress(float t, float fallRate) // [변경] 배율을 받는다 (높이마다 다르다)
        {
            float rate = Mathf.Max(fallRate, 1f);
            float speed = 0.5f + 1f / (1f + rate);  // 앞 절반 속도 (전체 시간 1 기준)
            float halfTime = 0.5f / speed;          // 정중앙에 닿는 시간
            if (t <= halfTime) return speed * t;

            float fallTime = 1f - halfTime;         // 뒤 절반 시간
            float u = (t - halfTime) / fallTime;    // 뒤 절반 진행 0 ~ 1
            return 0.5f + speed * fallTime * (u + (rate - 1f) * 0.5f * u * u);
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
