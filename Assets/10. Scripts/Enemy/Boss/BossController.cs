using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 보스 페이즈 : 지상 → (50%) 공중 → (20%) 발악
    public enum BossPhase
    {
        Ground,
        Air,
        Rage,
    }

    // 보스 컨트롤러 : 상태(BossState)들을 Dictionary로 들고, UniTask 루프로 하나씩 실행한다
    //  - 상태 등록 방식 : 자식 오브젝트에 붙은 BossState 컴포넌트를 찾아 Type을 키로 저장
    //  - 밖에서 끼어드는 전이(피격으로 페이즈 변경, 사망)는 ForceChange : 토큰 취소 → 새 루프
    public class BossController : EnemyControllerBase
    {
        [Header("보스 이동 설정")]
        [SerializeField] private float chaseStopDistance = 6f; // Idle 중 플레이어가 이 거리 안이면 멈춰서 바라보기만

        [Header("보스 애니메이션 설정")]
        [SerializeField] private float animWaitLimit = 10f; // WaitAnimAsync 최대 대기(게임 시간 초). 상태 이름 오타 등으로 영원히 기다리지 않게

        private readonly Dictionary<Type, BossState> stateDic = new Dictionary<Type, BossState>();
        private readonly List<BossPatternState> patterns = new List<BossPatternState>();
        private readonly List<BossPatternState> pickList = new List<BossPatternState>(); // PickPattern에서 재사용
        private readonly List<float> pickWeights = new List<float>();                    // 새로 추가 : pickList와 같은 순서의 비중
        private BossPatternState lastPattern;                                              // 새로 추가 : 바로 전에 쓴 패턴 (연속으로 같은 패턴 줄이기)

        [Header("패턴 선택 설정")] // 새로 추가
        [SerializeField] [Range(0f, 1f)] private float repeatRate = 0.3f; // 바로 전 패턴의 비중에 곱하는 값 (0 = 연속 금지)

        // ===== 새로 추가 =====
        [Header("경직 설정")]
        [SerializeField] private float staggerCooldown = 15f; // 경직 후 이 시간(게임 시간 초) 동안은 다시 경직되지 않는다

        private float nextStaggerTime; // 이 시각(WorldClock.ElapsedTime) 이후부터 다시 경직 가능
        private bool  isUnstoppable;   // 넉백 · 지형 밀어내기 무시 중 (페이즈 전환 등)
        // ===== 새로 추가 끝 =====

        private CancellationTokenSource loopCts; // 지금 돌고 있는 상태 루프를 끊는 용도
        private bool isLoopStarted;              // 출현 연출이 끝나고 루프를 시작했는지

        public Boss      Boss         { get; private set; } // 새로 추가 : 보스 본체 (무적 등을 상태가 켠다)
        public override bool IsUnstoppable => isUnstoppable; // 새로 추가 : Enemy.Knockback이 확인한다
        public BossPhase Phase        { get; set; } = BossPhase.Ground;
        public BossState CurrentState { get; private set; }
        public float     AnimSpeed    { get; set; } = 1f; // 애니메이션 속도 배율 (발악 때 올림)
        public Animator  BossAnimator => Animator;        // 상태들이 쓰는 애니메이터 (부모의 Animator는 protected라 공개용)

        #region UnityMethod

        protected override void Awake()
        {
            base.Awake();

            // 새로 추가 : 보스 본체 + 기절 · 속박 무시 (대신 경직. 둔화 · 방어력 감소는 받는다)
            Boss = GetComponent<Boss>();
            if (Boss == null) Debug.LogWarning($"[BossController] {name}에 Boss 컴포넌트가 없습니다 (Enemy 대신 Boss를 붙이세요)");
            Enemy.Status.IgnoreCc = true;

            // 자식에 붙은 상태들을 모두 찾아 등록 (비활성 오브젝트 포함)
            BossState[] states = GetComponentsInChildren<BossState>(true);
            for (int i = 0; i < states.Length; i++)
            {
                BossState state = states[i];
                stateDic.Add(state.GetType(), state);
                if (state is BossPatternState pattern) patterns.Add(pattern);
                state.Initialize(this);
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable(); // 출현 연출(땅에서 올라오기) 시작
            Phase = BossPhase.Ground;
            AnimSpeed = 1f;
            lastPattern = null; // 새로 추가
            nextStaggerTime = 0f;  // 새로 추가
            isUnstoppable = false; // 새로 추가
            isLoopStarted = false;
        }

        // 일반 몹의 Update(추격 / 공격 타이밍)는 쓰지 않는다. 이동 · 공격은 상태가 정한다
        protected override void Update()
        {
            if (Enemy.Ready == false) return;
            UpdateAnimatorSpeed();
            if (SpawnRiseDone == false) return;

            // 출현 연출이 끝난 첫 프레임에 상태 루프 시작
            if (isLoopStarted == false)
            {
                isLoopStarted = true;
                ForceChange(typeof(BossIdleState));
            }

            UpdateHeight();
            if (Enemy.BaseStat.IsDead) return;

            Enemy.Status.Tick(WorldClock.Instance.DeltaTime); // 새로 추가 : 둔화 · 방어력 감소 시간 흐르기 (없으면 영원히 안 풀린다)
            UpdateRotation(WorldClock.Instance.DeltaTime);
            EnemyRegistry.UpdateCell(Enemy);
        }

        protected override void OnDisable()
        {
            StopLoop(); // 풀로 돌아가면 루프도 끝낸다
            base.OnDisable();
        }

        #endregion

        #region 상태 전이

        // 밖에서 상태를 강제로 바꾼다 (지금 상태는 즉시 끊긴다)
        public void ForceChange(Type stateType)
        {
            StopLoop();
            loopCts = new CancellationTokenSource();
            StateLoopAsync(stateType, loopCts.Token).Forget();
        }

        // 지금 루프를 끊고, 끊긴 상태의 정리(Exit)를 바로 부른다
        //  - 취소된 루프는 다음 프레임에야 깨어나므로, 거기서 Exit를 부르면 새 상태의 Enter보다 늦게 불릴 수 있다
        private void StopLoop()
        {
            if (loopCts == null) return;

            loopCts.Cancel();
            loopCts.Dispose();
            loopCts = null;

            if (CurrentState != null) CurrentState.Exit();
            CurrentState = null;
        }

        // 상태 루프 : 상태 하나를 끝까지 실행 → 돌려준 Type의 상태로 → 반복
        //  - 상태가 null을 돌려주면 루프 종료 (사망 등)
        private async UniTask StateLoopAsync(Type startState, CancellationToken token)
        {
            Type next = startState;

            while (next != null)
            {
                if (stateDic.TryGetValue(next, out BossState state) == false)
                {
                    Debug.LogError($"[BossController] 등록되지 않은 상태입니다 : {next.Name}");
                    return;
                }

                CurrentState = state;
                state.Enter();

                try
                {
                    next = await state.RunAsync(token);
                }
                catch (OperationCanceledException)
                {
                    return; // ForceChange / 비활성화로 끊김. Exit는 StopLoop가 이미 불렀다
                }

                state.Exit();
                CurrentState = null;
            }
        }

        // [변경] 지금 페이즈의 패턴 중 하나를 '거리 가중치'로 고른다 (없으면 다시 Idle)
        //  - 각 패턴이 거리에 따라 비중을 돌려주고(GetWeight), 비중이 클수록 잘 뽑힌다 (가중치 랜덤)
        //  - 예) 물기 3 / 화염구 1 이면 물기가 75%, 화염구가 25%
        public Type PickPattern()
        {
            float distance = GetTargetDistance();

            pickList.Clear();
            pickWeights.Clear();
            float total = 0f;

            for (int i = 0; i < patterns.Count; i++)
            {
                BossPatternState pattern = patterns[i];
                if (pattern.CanUse(Phase) == false) continue;

                float patternWeight = pattern.GetWeight(distance);
                if (pattern == lastPattern) patternWeight *= repeatRate; // 방금 쓴 패턴은 덜 나오게
                if (patternWeight <= 0f) continue;

                pickList.Add(pattern);
                pickWeights.Add(patternWeight);
                total += patternWeight;
            }

            if (pickList.Count == 0) return typeof(BossIdleState);

            // 0 ~ total 사이 숫자를 하나 뽑고, 비중만큼 빼 나가다 0 이하가 되는 패턴이 당첨
            float random = UnityEngine.Random.Range(0f, total);
            BossPatternState picked = pickList[pickList.Count - 1]; // 소수점 오차로 끝까지 가면 마지막 패턴
            for (int i = 0; i < pickList.Count; i++)
            {
                random -= pickWeights[i];
                if (random <= 0f)
                {
                    picked = pickList[i];
                    break;
                }
            }

            lastPattern = picked;
            return picked.GetType();
        }

        // 새로 추가 : 플레이어까지 바닥 평면 거리 (대상이 없으면 아주 먼 값)
        //  - 4인 멀티가 되면 GetTargetOrNull이 '가장 가까운 플레이어'를 돌려주게 바뀌므로 여기는 그대로
        public float GetTargetDistance()
        {
            CombatEntity target = GetTargetOrNull();
            if (target == null) return float.MaxValue;

            Vector3 toTarget = target.transform.position - transform.position;
            toTarget.y = 0f;
            return toTarget.magnitude;
        }

        #endregion

        #region 상태들이 쓰는 기능

        // 멀면 쫓아가고, 가까우면 멈춰서 플레이어를 바라본다 (Idle에서 매 프레임 호출)
        public void ChaseTarget(float deltaTime)
        {
            if (IsTargetInRange(chaseStopDistance))
            {
                IsMoving = false;
                LookAtTarget();
            }
            else
            {
                Move(deltaTime);
            }

            UpdateAnimation();
        }

        public void StopMove()
        {
            IsMoving = false;
            UpdateAnimation();
        }

        // 새로 추가 : 넉백 · 지형 밀어내기 무시 켜기 / 끄기 (페이즈 전환 상태가 쓴다)
        public void SetUnstoppable(bool isOn)
        {
            isUnstoppable = isOn;
        }

        // 새로 추가 : 기다리지 않고 애니메이션만 바로 튼다 (Idle로 돌아갈 때 등)
        public void PlayAnim(int stateHash, float fadeTime)
        {
            Animator.CrossFadeInFixedTime(stateHash, fadeTime, 0, 0f);
        }

        // 게임 시간(WorldClock) 기준으로 기다린다 → 일시정지 / 증강 선택 중에는 시간이 안 흐른다
        public async UniTask WaitSecondsAsync(float seconds, CancellationToken token)
        {
            float waited = 0f;
            while (waited < seconds)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }
        }

        // ===== 새로 추가 =====
        // 애니메이션 시작 : 애니메이터 상태를 코드에서 바로 재생한다 (트리거 / 전이선 없이)
        //  - 같은 애니메이션을 연속으로 틀어도 처음(0)부터 다시 시작한다
        //  - CrossFade는 다음 애니메이터 갱신 때 적용되므로 한 프레임 기다려서, 이 함수가 끝나면 '새로 시작된 상태'가 보장된다
        public async UniTask PlayAnimAsync(int stateHash, float fadeTime, CancellationToken token)
        {
            Animator.CrossFadeInFixedTime(stateHash, fadeTime, 0, 0f);
            await UniTask.Yield(PlayerLoopTiming.Update, token);
        }

        // 애니메이션 진행률(0 ~ 1)을 읽는다. 그 상태가 아니면 -1
        //  - 2D PlatformPlayer의 UpdateState(stateInfo)처럼 '진행률 구간'에서 매 프레임 할 일이 있을 때 쓴다
        //    예) 0.3 ~ 0.8 사이에만 브레스 판정 켜기, 0.5 이전까지만 플레이어 쪽으로 고개 돌리기
        public float GetAnimTime(int stateHash)
        {
            AnimatorStateInfo info = GetPlayingStateInfo();
            if (info.shortNameHash != stateHash) return -1f;
            return info.normalizedTime;
        }

        // 지금 재생 중인 상태 정보. 넘어가는 중(CrossFade)이면 '넘어갈 상태'를 본다
        //  - 넘어가는 동안 GetCurrent는 아직 이전 상태를 돌려주기 때문
        private AnimatorStateInfo GetPlayingStateInfo()
        {
            if (Animator.IsInTransition(0)) return Animator.GetNextAnimatorStateInfo(0);
            return Animator.GetCurrentAnimatorStateInfo(0);
        }
        // ===== 새로 추가 끝 =====

        // 애니메이터가 stateHash 상태에 들어가서 진행률(normalizedTime)이 time 이상이 될 때까지 기다린다
        //  - FPS 보스의 exitTime 방식을 await로 옮긴 것
        //  - Loop Time이 켜진 클립은 1을 넘어 계속 커지므로, 한 번 재생할 클립은 임포트 설정에서 Loop Time을 끈다
        public async UniTask WaitAnimAsync(int stateHash, float time, CancellationToken token)
        {
            float waited = 0f;
            while (true)
            {
                if (GetAnimTime(stateHash) >= time) return; // [변경] GetCurrentAnimatorStateInfo 직접 읽기 → GetAnimTime (넘어가는 중도 봄)

                if (waited > animWaitLimit)
                {
                    Debug.LogWarning($"[BossController] 애니메이션 상태를 {animWaitLimit}초 동안 못 찾았습니다. 애니메이터 상태 이름을 확인하세요");
                    return;
                }

                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime; // 일시정지 중에는 안 센다
            }
        }

        #endregion

        // ===== 새로 추가 =====
        #region 경직

        // 경직 시도 (Boss가 부른다. 무적 · 사망 확인은 Boss가 먼저 한다)
        //  - 쿨타임 중이면 무시 (멀티에서 큰 공격이 몰려도 계속 휘청이지 않게)
        //  - 대기(Idle) 중이거나, 경직 가능한 패턴 중일 때만 (페이즈 전환 · 경직 · 사망 중에는 안 됨)
        public void TryStagger()
        {
            if (WorldClock.Instance.ElapsedTime < nextStaggerTime) return;

            bool canStagger = CurrentState is BossIdleState
                              || (CurrentState is BossPatternState pattern && pattern.CanStagger);
            if (canStagger == false) return;

            nextStaggerTime = WorldClock.Instance.ElapsedTime + staggerCooldown;
            ForceChange(typeof(BossStaggerState));
        }

        #endregion
        // ===== 새로 추가 끝 =====

        #region 사망

        // Enemy.Die가 부른다
        public override void StartDead()
        {
            ForceChange(typeof(BossDeadState));
        }

        #endregion

        #region 내부 설정

        // 애니메이터는 실제 시간으로 돌기 때문에, 게임 배속(일시정지 0)에 맞춰 속도를 맞춘다
        //  - 안 맞추면 일시정지 중에도 모션이 진행돼서 WaitAnimAsync가 끝나 버린다
        private void UpdateAnimatorSpeed()
        {
            if (Animator == null) return;
            Animator.speed = WorldClock.Instance.Scale * AnimSpeed;
        }

        #endregion
    }
}
