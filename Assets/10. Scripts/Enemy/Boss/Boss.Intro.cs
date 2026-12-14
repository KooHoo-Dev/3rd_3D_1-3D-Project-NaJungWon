// ===== 새로 추가 : 파일 전체 (보스 등장 연출 : 시네머신) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using Unity.Cinemachine;
using UnityEngine;

namespace PROJECT3D
{
    // 보스 제단에서 소환될 때의 등장 연출 (일반 몹의 DoTween 올라오기 대신)
    //  1. 세계 시간 정지 + 플레이어 조작 잠금 → 보스 카메라(IntroCamera)로 넘어간다
    //  2. 보스가 땅속에서 천천히 올라온다 (보스만 실제 시간으로 움직인다)
    //  3. 포효 ([변경] 몸에 불붙는 발광은 빼고 발악 포효에서만 쓴다)
    //  4. 포효가 터지는 순간 세계 시간 재개 + 주변 플레이어 밀어내기 (페이즈 전환과 같은 Hit_BossPush 판정)
    //  5. [변경] 넉백이 시작되면 바로 조작 잠금 해제 → 카메라가 플레이어로 돌아오면 보스 행동 시작
    //  - 카메라 위치 · 화각은 보스 프리팹의 IntroCamera 자식(CinemachineCamera)에서 직접 조정한다 (보스 기준으로 따라다닌다)
    //  - 보스(BossController가 있는 오브젝트)에 붙인다. BossAltarStructure가 소환 직후 Play를 부른다
    [RequireComponent(typeof(BossController))]
    public class BossIntro : MonoBehaviour
    {
        private static readonly int ROAR = Animator.StringToHash("RoarSpreadFire");

        [Header("카메라")]
        [SerializeField] private CinemachineCamera introCamera; // 보스 자식 IntroCamera (평소에는 꺼 둔다)
        [SerializeField] private int activePriority = 100;      // 연출 중 Priority (플레이어 카메라보다 크게)
        [SerializeField] private float blendInTime = 1.2f;      // 플레이어 → 보스 카메라 (실제 시간 초)
        [SerializeField] private float blendOutTime = 1.5f;     // 보스 → 플레이어 카메라

        [Header("올라오기 (실제 시간)")]
        [SerializeField] private float riseDepth = 12f;     // 땅속 이만큼 아래에서 시작
        [SerializeField] private float riseDuration = 2.5f; // 올라오는 시간
        [SerializeField] private float riseShakeStrength = 0.15f; // 올라오는 동안 보스 카메라 떨림 (m, 보스 크기 배율 전)

        [Header("포효")] // [변경] 발광 시간 칸 삭제 (등장 연출은 하울링 + 밀어내기만)
        [SerializeField] private float roarFadeTime = 0.2f;
        [SerializeField] [Range(0f, 1f)] private float pushTiming = 0.25f; // 포효가 터지는 순간 (RoarSpreadFire 진행률)

        [Header("밀어내기")]
        [SerializeField] private HitUnit pushHitPrefab;          // Hit_BossPush (페이즈 전환과 같은 판정, 데미지 0)
        [SerializeField] private float pushShakeDuration = 0.6f;
        [SerializeField] private float pushShakeStrength = 0.5f;
        [SerializeField] private float unlockDelay = 0.1f; // 새로 추가 : 밀어내기 후 이만큼(실제 시간) 뒤 조작 해제. 밀리는 동안은 PlayerController가 알아서 이동을 막는다

        public static event Action<BossIntro> OnStarted;  // 연출 시작 (UI 숨기기 등)
        public static event Action<BossIntro> OnFinished; // 연출 끝 (게임 진행)
        public bool IsPlaying { get; private set; }

        private BossController controller;
        private CinemachineBrain brain;
        private CinemachineBlendDefinition originalBlend;
        private bool isWorldPausedByMe; // 내가 멈춘 세계를 아직 안 풀었는지

        private void Awake()
        {
            controller = GetComponent<BossController>();
            if (introCamera != null) introCamera.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            if (IsPlaying) Restore(); // 연출 중에 꺼져도 게임이 멈춘 채로 남지 않게
        }

        // 소환 직후(켜진 같은 프레임) 부른다
        public void Play()
        {
            if (IsPlaying) return;
            PlayAsync(destroyCancellationToken).Forget();
        }

        private async UniTaskVoid PlayAsync(CancellationToken token)
        {
            IsPlaying = true;
            OnStarted?.Invoke(this);

            // 1. 세계 정지 + 조작 잠금 + 보스만 움직이게
            PlayerController.IsInputLocked = true;
            if (WorldClock.Instance.IsPaused == false)
            {
                WorldClock.Instance.Pause();
                isWorldPausedByMe = true;
            }
            controller.IgnoreWorldPause = true;
            if (controller.Boss != null) controller.Boss.IsInvincible = true;

            // 일반 몹 올라오기(DoTween)를 끊고 직접 올린다
            transform.DOKill();
            float targetY = controller.GetSpawnTargetY();
            Vector3 position = transform.position;
            float startY = targetY - riseDepth;
            position.y = startY;
            transform.position = position;

            try
            {
                // 2. 보스 카메라로 + 올라오기 (같이 진행)
                StartCamera(blendInTime, activePriority);
                Vector3 cameraBase = introCamera != null ? introCamera.transform.localPosition : Vector3.zero;

                float time = 0f;
                while (time < riseDuration)
                {
                    time += Time.unscaledDeltaTime;
                    float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(time / riseDuration), 3f); // OutCubic
                    position.y = Mathf.Lerp(startY, targetY, t);
                    transform.position = position;
                    if (introCamera != null) introCamera.transform.localPosition = cameraBase + UnityEngine.Random.insideUnitSphere * (riseShakeStrength * (1f - t)); // 땅이 울리는 떨림 (올라올수록 약하게)
                    await UniTask.Yield(PlayerLoopTiming.Update, token);
                }
                position.y = targetY;
                transform.position = position;
                if (introCamera != null) introCamera.transform.localPosition = cameraBase;

                // 3. 포효 ([변경] 발광(rageGlow.Flash) 삭제 : 몸에 불붙는 연출은 발악 포효에서만)
                await controller.PlayAnimAsync(ROAR, roarFadeTime, token);
                await controller.WaitAnimAsync(ROAR, pushTiming, token);

                // 4. 세계 재개 + 밀어내기 + 카메라 복귀 시작
                ResumeWorld();
                controller.IgnoreWorldPause = false;
                if (pushHitPrefab != null) controller.SpawnHit(pushHitPrefab, transform.position, transform.forward, 0f);
                if (CameraController.Main != null) CameraController.Main.Shake(pushShakeDuration, pushShakeStrength);
                StartCamera(blendOutTime, -1);

                // 새로 추가 : 넉백이 시작되면 바로 조작 해제 (카메라 복귀 · 포효를 기다리지 않는다)
                //  밀어내기 판정이 다음 프레임에 들어가서 잠깐 기다린 뒤 푼다. 밀려나는 중에는 Player.Push.IsActive로 이동이 막혀 있다
                await UniTask.Delay(TimeSpan.FromSeconds(unlockDelay), DelayType.UnscaledDeltaTime, PlayerLoopTiming.Update, token);
                PlayerController.IsInputLocked = false;

                // 5. 카메라가 다 돌아올 때까지 (포효도 마저) // [변경] 조작은 이미 풀려 있다
                float restTime = Mathf.Max(0f, blendOutTime - unlockDelay); // [변경] 위에서 기다린 만큼 빼기
                await UniTask.Delay(TimeSpan.FromSeconds(restTime), DelayType.UnscaledDeltaTime, PlayerLoopTiming.Update, token);
                await controller.WaitAnimAsync(ROAR, 1f, token);
            }
            catch (OperationCanceledException)
            {
                // 보스가 사라짐 → Restore만
            }
            finally
            {
                Restore();
            }
        }

        // 카메라 전환 : 블렌드 시간을 정하고 Priority로 넘긴다 (priority < 0 = 보스 카메라 내리기)
        private void StartCamera(float blendTime, int priority)
        {
            if (introCamera == null) return;
            if (brain == null) brain = FindFirstObjectByType<CinemachineBrain>();
            if (brain != null)
            {
                if (priority >= 0) originalBlend = brain.DefaultBlend;
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendTime);
            }

            if (priority >= 0) introCamera.gameObject.SetActive(true);
            introCamera.Priority = priority;
        }

        private void ResumeWorld()
        {
            if (isWorldPausedByMe == false) return;
            isWorldPausedByMe = false;
            if (WorldClock.IsInitialized && WorldClock.Instance.IsPaused) WorldClock.Instance.Resume();
        }

        // 게임 상태 되돌리기 → 보스 행동 시작
        private void Restore()
        {
            if (IsPlaying == false) return;
            IsPlaying = false;

            ResumeWorld();
            PlayerController.IsInputLocked = false;
            controller.IgnoreWorldPause = false;
            if (controller.Boss != null) controller.Boss.IsInvincible = false;

            if (introCamera != null) introCamera.gameObject.SetActive(false);
            if (brain != null) brain.DefaultBlend = originalBlend;

            if (controller.SpawnRiseDone == false && gameObject.activeInHierarchy) controller.FinishSpawnRise(); // 이때부터 명부 등록 + 패턴 시작
            OnFinished?.Invoke(this);
        }

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 밀어내기 판정 자동 연결
        private void Reset()
        {
            pushHitPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossPush.prefab");
        }
#endif
    }
}
// ===== 새로 추가 끝 =====
