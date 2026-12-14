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
        [SerializeField] private float walkSpeed = 3f;         // 새로 추가 : 걷기 속도 (표의 Speed 대신 이 값)
        [SerializeField] private float runSpeedRate = 2f;      // 새로 추가 : 달리기 속도 = 걷기 속도 × 이 값
        [SerializeField] private float runDistance = 15f;      // 새로 추가 : 대상이 이 거리보다 멀면 달려서 쫓는다
        [SerializeField] private float switchMargin = 4f;      // 새로 추가 : 경계 여유. 달리기는 (runDistance - 이 값) 안까지 와야 걷기로, 멈춤은 (chaseStopDistance + 이 값) 밖으로 가야 다시 출발
        [SerializeField] private float turnDegreesPerSecond = 90f; // 새로 추가 : 쫓아갈 때 몸 도는 속도(초당 각도). 큰 몸이 휙 돌지 않게

        // ===== 새로 추가 : 보스 전용 이동 판정 (MapGrid 칸 데이터는 그대로, 판정 기준만 보스 몸집에 맞춤) =====
        [Header("보스 이동 판정")]
        [SerializeField] private float bodyRadius   = 4f;   // 몸 반경 (이 안의 칸이 전부 밟을 수 있어야 들어간다 → 좁은 골목은 못 들어감)
        [SerializeField] private float bossStepUp   = 4f;   // 이 높이까지는 턱 · 바위를 밟고 넘는다 (일반 몹 maxStepUp보다 크게)
        [SerializeField] private float bossDropDown = 8f;   // 이 높이까지는 뛰어내린다
        [SerializeField] private float directCheckInterval = 0.3f; // 대상까지 직선 길이 트였는지 다시 검사하는 간격 (게임 시간 초)
        [SerializeField] private float blockedTime  = 0.5f; // 이 시간 동안 한 걸음도 못 가면 '막힘' (원거리 패턴 비중 올림)

        private float nextDirectCheckTime; // 다음 직선 검사 시각 (WorldClock.ElapsedTime)
        private bool  isDirectClear;       // 마지막 검사 결과 : 직선 길이 트였는지
        private float blockedTimer;        // 연속으로 못 움직인 시간

        [SerializeField] private int recoverSearchRadius = 12; // 새로 추가 : 끼었을 때 빠져나갈 자리를 찾는 범위 (칸 수)
        private Vector3 recoverPoint;      // 새로 추가 : 빠져나갈 자리 (찾으면 도착할 때까지 유지)
        private bool    hasRecoverPoint;   // 새로 추가
        // ===== 새로 추가 끝 =====

        // 새로 추가 : 테스트용 대상. 하이어라키에서 끌어다 넣으면 이 대상을 노린다 (비우면 기본 = 로컬 플레이어)
        [Header("테스트")]
        [SerializeField] private CombatEntity testTarget;
        [SerializeField] private BossPhase phase = BossPhase.Ground; // 새로 추가 : 지금 페이즈. [변경] 실행 중 인스펙터에서 Air / Rage로 바꾸면 전환 연출(이륙 · 분노 포효 + 밀어내기)부터 한다 (Ground는 바로)
        private BossPhase appliedPhase; // 새로 추가 : 코드가 마지막으로 정한 페이즈 (phase와 다르면 인스펙터에서 바꾼 것)
        private BossPhase startPhase; // 새로 추가 : 시작 페이즈 (인스펙터 값). 풀에서 다시 나올 때 이 값으로 되돌린다
        [SerializeField] private bool testStagger; // 새로 추가 : 체크하면 바로 경직 (쿨타임 무시, 체크는 자동으로 꺼진다). 공중이면 추락 → 바닥 → 재이륙

        // ===== 새로 추가 : 비행 (떠 있기만. 공중 이동 · 공중 패턴은 다음 단계) =====
        [Header("비행")]
        [SerializeField] private float flyHeight = 4f; // 떠 있을 때 바닥(밟는 높이) 위 고도
        [SerializeField] [Range(0f, 1f)] private float flyUpTiming = 0.4f; // TakeOff 애니 진행률 : 이 순간부터 떠오른다 (날개를 내려치는 순간)

        [SerializeField] private HitUnit flyUpPushPrefab; // 새로 추가 : 재이륙 밀어내기 판정 (Hit_BossPush, 데미지 0). 경직 추락 뒤 이륙은 무적 없이 밀어내기만
        private float flyGroundY; // 맵이 없는 씬에서 쓸 바닥 높이 (떠오를 때 기억)

        [Header("공중 선회 (대상 주위를 원으로 돈다)")]
        [SerializeField] private float orbitRadius       = 14f;  // 선회 반경 (대상 머리 위가 아니라 둘레)
        [SerializeField] private float orbitRadiusWave   = 3f;   // 반경이 이만큼 늘었다 줄었다 (원이 단조롭지 않게)
        [SerializeField] private float orbitWavePeriod   = 6f;   // 반경이 한 번 늘었다 줄어드는 시간 (게임 시간 초)
        [SerializeField] private float flySpeedRate      = 1.5f; // [변경] orbitSpeed 삭제 → 나는 속도 = 달리기 속도(걷기 × runSpeedRate) × 이 값
        [SerializeField] private float orbitCatchUpRate  = 1.5f; // 원 위 목표 자리에서 멀 때 최대 속도 = 나는 속도 × 이 값 (원에서 멀면 빠르게 붙는다)
        [SerializeField] private float orbitLeadDistance = 4f;   // 새로 추가 : 원 위에서 이만큼 앞의 자리를 쫓는다 (항상 앞을 보고 날게)
        [SerializeField] private float flyTurnDegreesPerSecond = 120f; // 새로 추가 : 날 때 도는 속도 (초당 각도). 방향을 바꾸면 이 속도로 크게 돌아서 간다
        [SerializeField] private float orbitCenterFollow = 1.5f; // 원 중심이 대상을 따라가는 빠르기 (클수록 바로 따라감)

        private Vector3 orbitCenter;    // 원 중심 (대상 위치를 부드럽게 따라간다)
        private float   orbitAngle;     // 원 위 지금 각도 (라디안)
        private float   orbitDirection; // 1 = 반시계, -1 = 시계
        private float   orbitTime;      // 반경 흔들기용 시간
        private bool    isNewOrbit;     // 다음 선회를 새로 시작 (중심 다시 잡고 방향 무작위)
        // ===== 새로 추가 끝 =====

        private static readonly int IsRunHash = Animator.StringToHash("IsRun"); // 새로 추가 : 애니메이터 달리기 bool
        private bool isRunning; // 새로 추가 : 지금 달리는 중 (ChaseTarget이 거리로 정한다)

        // ===== 새로 추가 : 이동 애니메이션 (전이선 없이 코드에서 바로 재생) =====
        private static readonly int IdleHash = Animator.StringToHash("Idle"); // [변경] IdleBreathe → Idle (애니메이터 상태 이름에 맞춤)
        private static readonly int WalkHash = Animator.StringToHash("Walk");
        private static readonly int RunHash  = Animator.StringToHash("Run");
        private static readonly int FlyStationaryHash = Animator.StringToHash("FlyStationary"); // 새로 추가 : 공중 대기
        private static readonly int TakeOffHash = Animator.StringToHash("TakeOff");             // 새로 추가 : 재이륙
        private static readonly int FlyHash     = Animator.StringToHash("Fly");                 // 새로 추가 : 선회 (날갯짓하며 이동)
        [SerializeField] private float locomotionFade = 0.2f; // 대기 ↔ 걷기 ↔ 달리기 넘어가는 시간
        private int locomotionHash; // 지금 틀어 둔 이동 애니메이션 (바뀔 때만 다시 튼다)
        // ===== 새로 추가 끝 =====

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
        private Type  pendingPhaseChange; // 새로 추가 : 예약된 페이즈 전환 상태 (공격 중이면 공격이 끝난 뒤 시작)
        // ===== 새로 추가 끝 =====

        private CancellationTokenSource loopCts; // 지금 돌고 있는 상태 루프를 끊는 용도
        private bool isLoopStarted;              // 출현 연출이 끝나고 루프를 시작했는지

        public Boss      Boss         { get; private set; } // 새로 추가 : 보스 본체 (무적 등을 상태가 켠다)
        public override bool IsUnstoppable => isUnstoppable; // 새로 추가 : Enemy.Knockback이 확인한다
        public BossPhase Phase        { get => phase; set { phase = value; appliedPhase = value; } } // [변경] 인스펙터에서 보고 바꿀 수 있게 필드로. [변경] 인스펙터 변경 감지용으로 appliedPhase도 같이
        public BossState CurrentState { get; private set; }
        public bool      IgnoreWorldPause { get; set; } // 새로 추가 : true면 세계 시간이 멈춰도 애니메이션이 돈다 (보스 등장 연출)
        public float     AnimSpeed    { get; set; } = 1f; // 애니메이션 속도 배율 (발악 때 올림)
        public float     PatternAnimSpeedRate { get; set; } = 1f; // 새로 추가 : 패턴이 잠깐 애니를 빠르게 (착지 등). AnimSpeed에 곱한다. 패턴 Exit에서 1로
        public Animator  BossAnimator => Animator;        // 상태들이 쓰는 애니메이터 (부모의 Animator는 protected라 공개용)
        public CombatEntity Target => GetTargetOrNull(); // 새로 추가 : 패턴이 노릴 대상 (상태들이 쓴다)
        public bool IsManualRotation { get; set; }        // 새로 추가 : 켜면 패턴이 몸 회전을 직접 한다 (자동 회전 UpdateRotation 멈춤)
        public bool IsBlocked => blockedTimer >= blockedTime; // 새로 추가 : 쫓아가다 막혀서 못 다가가는 중 (좁은 골목 입구 등)
        public float BodyRadius => bodyRadius;           // 새로 추가 : 몸 반경 (화염구 생성 자리 등)
        public bool IsHeightLocked { get; set; }         // 새로 추가 : 켜면 바닥 높이 맞추기 멈춤 (점프 중에는 패턴이 높이를 직접 정한다)
        public bool IsAttacking { get; set; }            // 새로 추가 : 실제 공격 중 (범위표시가 다 찬 뒤 ~ 공격 끝). 켜져 있으면 경직 안 됨 · 페이즈 전환은 끝날 때까지 기다린다. 상태가 바뀌면 자동으로 꺼진다
        public bool IsFlying { get; private set; }       // 새로 추가 : 떠 있는 중 (켜면 바닥 + flyHeight까지 떠오른다). Phase가 Air여도 추락해 있으면 false
        public float PatternMoveSpeed { get; set; }      // 새로 추가 : 0보다 크면 이동 속도를 이 값으로 (돌진). 바닥 높이 따라가는 속도도 같이 빨라져서 경사를 따라간다

        // [변경] 걷기 / 달리기 / 날기 속도 (둔화 배율 포함). 패턴이 속도를 정했으면 그 값
        //  - 새로 추가 : 날고 있으면 달리기 속도 × flySpeedRate (고도 따라가는 속도도 같이 빨라진다)
        protected override float MoveSpeed => PatternMoveSpeed > 0f
            ? PatternMoveSpeed
            : IsFlying
                ? walkSpeed * runSpeedRate * flySpeedRate * Enemy.Status.SpeedRate
                : walkSpeed * (isRunning ? runSpeedRate : 1f) * Enemy.Status.SpeedRate;

        // 새로 추가 : 테스트 대상이 있으면 그 대상, 없으면 기본(로컬 플레이어)
        protected override CombatEntity GetTargetOrNull()
        {
            return testTarget != null ? testTarget : base.GetTargetOrNull();
        }

        // [변경] 추격 방향 : 직선 길이 트였으면 대상 쪽으로 곧장, 막혔으면 일반 몹 흐름장을 따라 돌아간다
        //  - 일반 몹이 갈 수 있는 길은 보스도 갈 수 있으므로 흐름장 길은 보스에게도 유효하다 (보스 전용 흐름장 없이)
        //  - 흐름장 길이 좁은 골목이면 몸이 안 들어가서 입구에서 멈춘다 → IsBlocked → 원거리 패턴 (BossPatternState.blockedWeightRate)
        //  - 맵 / 흐름장이 없는 씬(테스트)에서는 항상 직선
        protected override Vector3 GetChaseDirection()
        {
            Vector3 toTarget = GetTargetDirection();

            if (WorldClock.Instance.ElapsedTime >= nextDirectCheckTime)
            {
                nextDirectCheckTime = WorldClock.Instance.ElapsedTime + directCheckInterval;
                isDirectClear = IsDirectPathClear();
            }
            if (isDirectClear) return toTarget;

            FlowFieldManager flow = FlowFieldManager.Instance;
            if (flow == null || flow.Field == null) return toTarget;

            Vector3 flowDirection = base.GetChaseDirection();
            return flowDirection.sqrMagnitude > 0.01f ? flowDirection : toTarget; // 흐름장도 길이 없으면 직선 (벽 따라 미끄러짐)
        }

        // 새로 추가 : 한 걸음 이동 (일반 몹의 칸 중심 검사 대신 보스 판정 CanBossStand)
        //  막히면 x / z 한 축씩 미끄러지기. 연속으로 못 움직인 시간을 재서 IsBlocked를 정한다
        protected override bool ApplyMovement(Vector3 direction, float deltaTime)
        {
            // 새로 추가 : 이미 몸이 안 들어가는 자리에 끼어 있으면 먼저 빠져나온다 (일반 몹 TryRecoverFromBlocked의 보스판)
            if (TryRecoverFromStuck(deltaTime))
            {
                blockedTimer = 0f;
                return true;
            }

            Vector3 step = direction.normalized * (MoveSpeed * deltaTime);

            bool moved = TryBossStep(step)
                         || TryBossStep(new Vector3(step.x, 0f, 0f))
                         || TryBossStep(new Vector3(0f, 0f, step.z))
                         || TryBossStep(Quaternion.Euler(0f,  45f, 0f) * step) // [변경] 축 미끄러짐도 막히면 비스듬히 · 옆으로 더듬어 본다
                         || TryBossStep(Quaternion.Euler(0f, -45f, 0f) * step)
                         || TryBossStep(Quaternion.Euler(0f,  90f, 0f) * step)
                         || TryBossStep(Quaternion.Euler(0f, -90f, 0f) * step);

            blockedTimer = moved ? 0f : blockedTimer + deltaTime;
            return moved;
        }

        // 새로 추가 : 높이 = 밟고 선 칸의 보스 기준 높이 (걷는 칸은 기본 보간 높이, 바위 등 장애물 칸은 그 꼭대기)
        //  [변경] 날고 있으면 그 위 flyHeight
        protected override float GetTargetHeight()
        {
            if (IsFlying) return GetGroundHeightBelow() + flyHeight; // 새로 추가
            return GetGroundTargetHeight();
        }

        // [변경] 기존 GetTargetHeight 내용 (지상 높이)
        private float GetGroundTargetHeight()
        {
            MapGrid map = MapGrid.Instance;
            if (map == null || map.Grid == null) return base.GetTargetHeight();

            Tile tile = map.Grid.GetTileOrNull(transform.position);
            if (tile == null || tile.IsWalkable) return base.GetTargetHeight();
            return tile.SurfaceHeight + yOffset;
        }

        #region UnityMethod

        protected override void Awake()
        {
            base.Awake();

            // 새로 추가 : 보스 본체 + 기절 · 속박 무시 (대신 경직. 둔화 · 방어력 감소는 받는다)
            Boss = GetComponent<Boss>();
            startPhase = phase; // 새로 추가
            appliedPhase = phase; // 새로 추가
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
            Phase = startPhase; // [변경] Ground 고정 → 인스펙터에서 정한 시작 페이즈
            AnimSpeed = 1f;
            IgnoreWorldPause = false; // 새로 추가
            PatternAnimSpeedRate = 1f; // 새로 추가
            lastPattern = null; // 새로 추가
            nextStaggerTime = 0f;  // 새로 추가
            isUnstoppable = false; // 새로 추가
            isLoopStarted = false;
            IsManualRotation = false; // 새로 추가
            locomotionHash = 0;       // 새로 추가
            blockedTimer = 0f;        // 새로 추가
            isDirectClear = false;    // 새로 추가
            nextDirectCheckTime = 0f; // 새로 추가
            hasRecoverPoint = false;  // 새로 추가
            IsHeightLocked = false;   // 새로 추가
            PatternMoveSpeed = 0f;    // 새로 추가
            IsFlying = false;         // 새로 추가
            testStagger = false;      // 새로 추가
            IsAttacking = false;      // 새로 추가
            pendingPhaseChange = null; // 새로 추가
            isNewOrbit = true;        // 새로 추가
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

            if (IsHeightLocked == false) UpdateHeight(); // [변경] 점프 중에는 패턴이 높이를 직접 정한다
            if (IsFlying) FlattenBodyTilt(); // 새로 추가 : 날고 있으면 아래 지형 경사를 따라 기울지 않는다
            else UpdateBodyTilt(); // 새로 추가 : 보스 Update가 부모 Update를 안 써서 기울기가 빠져 있었다
            if (Enemy.BaseStat.IsDead) return;

            // 새로 추가 : 실행 중 인스펙터에서 페이즈를 바꿨으면 전환 연출부터
            if (phase != appliedPhase) StartTestPhaseChange();

            // 새로 추가 : 예약된 페이즈 전환 → 공격 중이 아니면 시작 (공격 중이면 공격이 끝나는 프레임에)
            if (pendingPhaseChange != null && IsAttacking == false) StartPendingPhaseChange();

            // 새로 추가 : 테스트 경직 (인스펙터 체크)
            if (testStagger)
            {
                testStagger = false;
                ForceStagger();
            }

            Enemy.Status.Tick(WorldClock.Instance.DeltaTime); // 새로 추가 : 둔화 · 방어력 감소 시간 흐르기 (없으면 영원히 안 풀린다)
            if (IsManualRotation == false) UpdateRotation(WorldClock.Instance.DeltaTime); // [변경] 패턴이 직접 돌리는 중이면 자동 회전 멈춤
            EnemyRegistry.UpdateCell(Enemy);
        }

        protected override void OnDisable()
        {
            StopLoop(); // 풀로 돌아가면 루프도 끝낸다
            base.OnDisable();
        }

        #endregion

        #region 상태 전이

        // 새로 추가 : 인스펙터에서 바꾼 페이즈로 전환 (Air → 이륙, Rage → 분노 포효. 페이즈 값은 전환 상태가 끝날 때 바뀐다)
        //  - 테스트용. 체력 경계로 넘어가는 전환(Boss.TryStartPhaseChange)과 같은 상태를 쓴다
        private void StartTestPhaseChange()
        {
            BossPhase target = phase;
            phase = appliedPhase; // 전환 연출이 끝날 때까지는 원래 페이즈

            if (target == BossPhase.Air) RequestPhaseChange(typeof(BossTakeOffState));       // [변경] ForceChange → 예약 (체력 경계와 같은 흐름)
            else if (target == BossPhase.Rage) RequestPhaseChange(typeof(BossRageRoarState)); // [변경]
            else Phase = target; // Ground는 연출 없이 바로
        }

        // ===== 새로 추가 : 페이즈 전환 예약 =====
        // 체력 경계에 닿으면 Boss가 부른다. 공격 중이면 공격이 끝날 때까지 기다렸다가, 하던 패턴을 끊고 전환 상태로
        //  (전환 상태가 경직 연출 → 전환 연출 순으로 한다. 무적은 Boss가 예약 순간 켠다)
        public void RequestPhaseChange(Type phaseChangeState)
        {
            if (Enemy.BaseStat.IsDead) return;
            pendingPhaseChange = phaseChangeState;
        }

        private void StartPendingPhaseChange()
        {
            Type next = pendingPhaseChange;
            pendingPhaseChange = null;
            ForceChange(next);
        }

        // 다른 상태가 가진 동작을 빌려 쓸 때 (페이즈 전환이 경직 연출을 빌린다)
        public T GetState<T>() where T : BossState
        {
            return stateDic.TryGetValue(typeof(T), out BossState state) ? state as T : null;
        }
        // ===== 새로 추가 끝 =====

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
            IsAttacking = false; // 새로 추가 : 끊긴 패턴의 공격 표시가 남지 않게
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
                IsAttacking = false; // 새로 추가 : 상태가 바뀌면 공격 표시는 꺼진 채로 시작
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
                if (pattern.IsReactive) continue; // 새로 추가 : 휴식 후 패턴(회전 밀어내기)은 Idle이 조건으로 따로 부른다
                if (pattern.CanPick() == false) continue; // 새로 추가 : 패턴별 사용 조건 (브레스 = 사거리 안)

                float patternWeight = pattern.GetWeight(distance);
                if (pattern == lastPattern) patternWeight *= repeatRate; // 방금 쓴 패턴은 덜 나오게
                if (IsBlocked) patternWeight *= pattern.BlockedWeightRate; // 새로 추가 : 막혀서 못 다가가면 원거리 패턴 위주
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
            isNewOrbit = true; // 새로 추가 : 패턴이 끝나면 선회를 새로 (방향이 바뀔 수 있다)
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

        // [변경] 멀면 쫓아가고, 가까우면 그 자리에 멈춘다 (플레이어 쪽으로 돌지 않음). Idle에서 매 프레임 호출
        //  [변경] 경계 떨림 방지 : 바뀌는 거리를 지금 상태에 따라 다르게 둔다 (경계 하나로 정하면 경계에서 걷기 ↔ 달리기가 매 프레임 뒤집힘)
        public void ChaseTarget(float deltaTime)
        {
            float stopDistance = IsMoving ? chaseStopDistance : chaseStopDistance + switchMargin; // 서 있으면 조금 더 멀어져야 출발
            if (IsTargetInRange(stopDistance))
            {
                IsMoving = false;
                isRunning = false; // 새로 추가
                blockedTimer = 0f; // 새로 추가 : 대상 가까이 왔으면 막힌 게 아니다
                // [변경] LookAtTarget() 삭제 : 쉬는 중에는 플레이어 쪽으로 돌지 않는다 (휴식이 끝나면 회전 밀어내기가 돌려준다)
            }
            else
            {
                float walkDistance = isRunning ? runDistance - switchMargin : runDistance; // [변경] 달리는 중이면 더 가까이 와야 걷기로
                isRunning = IsTargetInRange(walkDistance) == false; // 새로 추가 : 멀면 달리기
                Move(deltaTime);
            }

            UpdateAnimation();
        }

        public void StopMove()
        {
            IsMoving = false;
            isRunning = false; // 새로 추가
            UpdateAnimation();
        }

        // 새로 추가 : 걷기(IsMove) + 달리기(IsRun) 애니메이션
        //  보스 애니메이터는 전이선을 쓰지 않으므로 대기 / 걷기 / 달리기도 바뀔 때 코드에서 바로 튼다
        protected override void UpdateAnimation()
        {
            base.UpdateAnimation();
            if (Animator == null) return;
            Animator.SetBool(IsRunHash, IsMoving && isRunning);

            int want = IsMoving == false ? IdleHash : (isRunning ? RunHash : WalkHash);
            if (IsFlying) want = IsMoving ? FlyHash : FlyStationaryHash; // [변경] 떠 있으면 선회 중 = Fly, 멈춤 = 공중 대기
            if (want == locomotionHash) return;
            locomotionHash = want;
            Animator.CrossFadeInFixedTime(want, locomotionFade, 0, 0f);
        }

        // 새로 추가 : 보스는 일정한 속도로 천천히 돈다 (일반 몹은 거의 바로 돌아본다)
        protected override void UpdateRotation(float deltaTime)
        {
            Vector3 look = LookDirection;
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f) return;

            Quaternion targetRotation = Quaternion.LookRotation(look);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, turnDegreesPerSecond * deltaTime);
        }

        // 새로 추가 : 대기 상태에 들어올 때 (패턴 애니메이션에서 대기 애니로 되돌린다)
        public void StartLocomotion()
        {
            IsMoving = false;
            isRunning = false;
            locomotionHash = 0; // 다른 애니가 틀어져 있으므로 무조건 다시 튼다
            UpdateAnimation();
        }

        // ===== 새로 추가 : 공격 생성 (모든 보스 공격은 HitUnit 흐름) =====
        // 풀에서 꺼내기(꺼진 상태) → Launch → 보너스(보스는 1배) → 켜기. 일반 몹의 UnitAttack.FireHit과 같은 순서
        //  damageRate : 표의 Damage에 곱할 배율
        public HitUnit SpawnHit(HitUnit prefab, Vector3 from, Vector3 direction, float damageRate)
        {
            if (prefab == null) return null;

            HitUnit hit = ObjectPoolManager.Instance.GetObjectOrNull(prefab.gameObject) as HitUnit;
            if (hit == null) return null;

            int damage = Mathf.RoundToInt(Enemy.Unit.Damage * damageRate);
            hit.Launch(from, direction, damage, Enemy);
            hit.ApplyBonus(1f, 1f);
            hit.gameObject.SetActive(true);
            return hit;
        }

        // 대상까지 수평 방향 (대상이 없으면 zero)
        public Vector3 GetTargetDirection()
        {
            CombatEntity target = GetTargetOrNull();
            if (target == null) return Vector3.zero;

            Vector3 toTarget = target.transform.position - transform.position;
            toTarget.y = 0f;
            return toTarget;
        }

        // 몸 정면과 대상 방향 사이 각도 (오른쪽 +, 왼쪽 -). 대상이 없으면 0
        public float GetTargetAngle()
        {
            Vector3 toTarget = GetTargetDirection();
            if (toTarget.sqrMagnitude < 0.0001f) return 0f;
            return Vector3.SignedAngle(transform.forward, toTarget, Vector3.up);
        }

        // 패턴이 몸 회전을 끝냈을 때 : 자동 회전이 지금 방향을 유지하게 맞춘다
        public void EndManualRotation()
        {
            IsManualRotation = false;
            LookDirection = transform.forward;
        }

        // [변경] 휴식이 끝났을 때 먼저 실행할 패턴 (회전 밀어내기). 없으면 null
        public Type FindReactivePattern()
        {
            for (int i = 0; i < patterns.Count; i++)
            {
                BossPatternState pattern = patterns[i];
                if (pattern.IsReactive == false || pattern.CanUse(Phase) == false) continue;
                if (pattern.CanReact()) return pattern.GetType();
            }
            return null;
        }
        // ===== 새로 추가 끝 =====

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

        // ===== 새로 추가 : 보스 이동 판정 =====
        #region 보스 이동 판정

        // 칸의 보스 기준 높이 : 걷는 칸은 바닥, 막힌 칸(바위 · 벽 · 나무)은 그 꼭대기
        //  → 낮은 바위는 bossStepUp 안이라 밟고 넘고, 높은 벽은 차이가 커서 못 넘는다
        private static float GetBossHeight(Tile tile)
        {
            return tile.IsWalkable ? tile.GroundHeight : tile.SurfaceHeight;
        }

        // position에 보스 몸(반경 bodyRadius)이 들어가는지 : 반경 안 칸이 전부 가운데 칸보다 bossStepUp 이하로 높아야 한다
        //  → |_| 같은 좁은 골목은 양옆 벽 칸이 반경 안에 들어와서 못 들어간다
        private bool HasRoom(SquareGrid grid, Vector3 position)
        {
            Tile center = grid.GetTileOrNull(position);
            if (center == null) return false;

            float baseHeight = GetBossHeight(center);
            float cellRadius = bodyRadius / grid.CellSize;
            int range = Mathf.CeilToInt(cellRadius);

            for (int dz = -range; dz <= range; dz++)
            {
                for (int dx = -range; dx <= range; dx++)
                {
                    if (dx * dx + dz * dz > cellRadius * cellRadius) continue; // 원 밖 모서리 칸은 뺀다

                    Tile tile = grid.GetTileOrNull(center.Coord.x + dx, center.Coord.y + dz);
                    if (tile == null) return false; // 맵 밖
                    if (GetBossHeight(tile) - baseHeight > bossStepUp) return false; // 높은 벽
                }
            }
            return true;
        }

        // from → to 로 보스가 갈 수 있는지 (칸이 바뀔 때 턱 · 낙차, 그리고 몸이 들어가는지)
        private bool CanBossStand(SquareGrid grid, Vector3 from, Vector3 to)
        {
            Tile fromTile = grid.GetTileOrNull(from);
            Tile toTile = grid.GetTileOrNull(to);
            if (fromTile == null || toTile == null) return false;
            if (fromTile == toTile) return true; // 같은 칸 안에서는 항상 (몸 검사도 칸 기준이라 결과가 같다)

            float difference = GetBossHeight(toTile) - GetBossHeight(fromTile);
            if (difference > bossStepUp || -difference > bossDropDown) return false;

            // 지금 자리부터 몸이 안 들어가 있으면(밀려서 끼임 등) 빠져나오는 걸음은 허용
            if (HasRoom(grid, from) == false) return true;
            return HasRoom(grid, to);
        }

        // 끼임 탈출 : 지금 자리에 몸이 안 들어가면(맵 밖 · 좁은 틈 · 구덩이 등) 가장 가까운 '몸이 들어가는 칸'으로 판정 없이 걸어 나온다
        //  - 그 칸은 한 번 찾으면 도착할 때까지 기억한다 (매 프레임 다시 찾지 않게)
        private bool TryRecoverFromStuck(float deltaTime)
        {
            MapGrid map = MapGrid.Instance;
            if (map == null || map.Grid == null) return false;

            SquareGrid grid = map.Grid;
            if (HasRoom(grid, transform.position))
            {
                hasRecoverPoint = false; // 안 끼었으면 통과
                return false;
            }

            if (hasRecoverPoint == false)
            {
                if (TryFindRoomPoint(grid, out recoverPoint) == false) return false; // 주변에 빠져나갈 자리가 없음
                hasRecoverPoint = true;
            }

            Vector3 toPoint = recoverPoint - transform.position;
            toPoint.y = 0f;
            float stepLength = MoveSpeed * deltaTime;

            if (toPoint.magnitude <= stepLength)
            {
                transform.position += toPoint;
                hasRecoverPoint = false;
            }
            else
            {
                transform.position += toPoint.normalized * stepLength;
            }

            LookDirection = toPoint; // 걸어 나가는 방향을 바라본다
            return true;
        }

        // 지금 칸 주변(recoverSearchRadius 칸)에서 몸이 들어가는 가장 가까운 칸의 가운데
        private bool TryFindRoomPoint(SquareGrid grid, out Vector3 point)
        {
            point = transform.position;
            Vector2Int center = grid.WorldToCell(transform.position);
            int nearestDistance = int.MaxValue;
            bool found = false;

            for (int dz = -recoverSearchRadius; dz <= recoverSearchRadius; dz++)
            {
                for (int dx = -recoverSearchRadius; dx <= recoverSearchRadius; dx++)
                {
                    int distance = dx * dx + dz * dz;
                    if (distance >= nearestDistance) continue; // 이미 찾은 것보다 멀면 검사 안 함

                    Tile tile = grid.GetTileOrNull(center.x + dx, center.y + dz);
                    if (tile == null) continue;

                    Vector3 cellCenter = grid.CellToWorld(tile.Coord);
                    if (HasRoom(grid, cellCenter) == false) continue;

                    point = cellCenter;
                    nearestDistance = distance;
                    found = true;
                }
            }
            return found;
        }

        // 한 걸음 (갈 수 있을 때만). 맵이 없는 씬(테스트)에서는 막힘 없이 간다
        private bool TryBossStep(Vector3 step)
        {
            if (step.sqrMagnitude < 0.000001f) return false;
            Vector3 next = transform.position + step;

            MapGrid map = MapGrid.Instance;
            if (map != null && map.Grid != null && CanBossStand(map.Grid, transform.position, next) == false) return false;

            transform.position = next;
            return true;
        }

        // 대상까지 직선으로 걸어 보며 끝까지 갈 수 있는지 (멈춰 서는 거리 chaseStopDistance 앞까지만)
        //  - 돌진몹 GetReachableDistance와 같은 방식 (칸보다 잘게 걸으며 칸이 바뀔 때마다 검사)
        public bool IsDirectPathClear() // [변경] private → public (돌진 패턴이 갈래를 고를 때 쓴다)
        {
            MapGrid map = MapGrid.Instance;
            if (map == null || map.Grid == null) return true;

            Vector3 toTarget = GetTargetDirection();
            float length = toTarget.magnitude - chaseStopDistance;
            if (length <= 0f) return true;

            SquareGrid grid = map.Grid;
            Vector3 direction = toTarget.normalized;
            float step = grid.CellSize * 0.5f;
            Vector3 previous = transform.position;

            for (float distance = step; distance <= length; distance += step)
            {
                Vector3 next = transform.position + direction * distance;
                if (CanBossStand(grid, previous, next) == false) return false;
                previous = next;
            }
            return true;
        }

        // 새로 추가 : position에 보스 몸이 들어가는지 (점프 착지 자리 검사). 맵이 없는 씬에서는 항상 된다
        public bool CanStandAt(Vector3 position)
        {
            MapGrid map = MapGrid.Instance;
            if (map == null || map.Grid == null) return true;
            return HasRoom(map.Grid, position);
        }

        // 새로 추가 : 돌진 한 걸음 (미끄러지기 · 더듬기 없이 그 방향으로만. 막히면 false → 돌진 끝)
        public bool TryChargeStep(Vector3 step)
        {
            return TryBossStep(step);
        }

        // 새로 추가 : position 칸의 보스가 밟는 높이 (걷는 칸 = 바닥, 바위 등 = 꼭대기). 맵 밖이면 position.y
        //  - 점프 착지 높이 · 내려찍기 판정 높이 (포격몹 Artillery.GetSurfaceHeight와 같은 역할)
        public float GetStandHeight(Vector3 position)
        {
            MapGrid map = MapGrid.Instance;
            Tile tile = (map != null && map.Grid != null) ? map.Grid.GetTileOrNull(position) : null;
            return tile != null ? GetBossHeight(tile) : position.y;
        }

        // 새로 추가 : start에서 direction으로 length까지 칸마다 밟는 높이를 읽어 최저 / 최고 (돌진 범위표시 상자 높이)
        //  - 돌진몹 Dash.GetPathHeightRange와 같은 방식 (내리막 · 오르막 · 바위 위까지 상자가 덮게)
        public void GetPathHeightRange(Vector3 start, Vector3 direction, float length, out float minY, out float maxY)
        {
            minY = maxY = start.y;
            MapGrid map = MapGrid.Instance;
            if (map == null || map.Grid == null) return;

            SquareGrid grid = map.Grid;
            direction.y = 0f;
            direction.Normalize();
            float step = Mathf.Max(grid.CellSize * 0.5f, 0.25f);
            bool found = false;

            for (float distance = 0f; distance <= length + step; distance += step) // 끝(화살촉)까지 덮게 한 걸음 더
            {
                Tile tile = grid.GetTileOrNull(start + direction * Mathf.Min(distance, length));
                if (tile == null) continue;

                float height = GetBossHeight(tile);
                if (found == false) { minY = maxY = height; found = true; }
                else
                {
                    if (height < minY) minY = height;
                    if (height > maxY) maxY = height;
                }
            }
        }

        // 새로 추가 : 지금 자리에서 direction으로 실제로 갈 수 있는 거리 (최대 maxDistance). 돌진 범위표시 길이
        public float GetReachableDistance(Vector3 direction, float maxDistance)
        {
            MapGrid map = MapGrid.Instance;
            if (map == null || map.Grid == null) return maxDistance;

            SquareGrid grid = map.Grid;
            direction.y = 0f;
            direction.Normalize();
            float step = grid.CellSize * 0.5f;
            Vector3 previous = transform.position;

            for (float distance = step; distance <= maxDistance; distance += step)
            {
                Vector3 next = transform.position + direction * distance;
                if (CanBossStand(grid, previous, next) == false) return distance - step;
                previous = next;
            }
            return maxDistance;
        }

        #endregion
        // ===== 새로 추가 끝 =====

        // ===== 새로 추가 =====
        #region 비행

        // 새로 추가 : 떠오르기 / 내려앉기. 켜면 높이 맞추기(UpdateHeight)가 바닥 + flyHeight까지 천천히 올린다
        public void SetFlying(bool isOn)
        {
            if (isOn && IsFlying == false) flyGroundY = GetGroundTargetHeight(); // 맵 없는 씬용 바닥 기억
            IsFlying = isOn;
            locomotionHash = 0; // 대기 애니(지상 ↔ 공중)를 다시 틀게
            if (isOn) isNewOrbit = true; // 새로 추가 : 떠오르면 선회를 새로
        }

        // ===== 새로 추가 : 공중 선회 (Idle이 날고 있을 때 매 프레임 호출) =====
        //  - 대상 둘레를 원으로 돈다. 원 중심은 대상을 부드럽게 따라가고, 반경은 조금씩 늘었다 줄었다
        //  - 원 위 목표 자리를 매 프레임 앞으로 옮기고, 몸은 그 자리를 쫓아간다 (원에서 멀리 있으면 빠르게 붙는다)
        //  - [변경] 몸은 바라보는 방향(정면)으로만 난다. 목표 쪽으로 flyTurnDegreesPerSecond로 돌면서 → 옆 · 뒤로 미끄러지지 않는다
        //  - 공중이라 칸 · 몸 반경 이동 판정은 쓰지 않는다. 높이는 UpdateHeight가 바닥 + flyHeight로 맞춘다
        //  - 패턴이 끝나고 처음 돌 때 : 지금 자리에서 이어서 돌기 시작하고, 방향(시계 / 반시계)은 무작위
        public void Orbit(float deltaTime)
        {
            CombatEntity target = GetTargetOrNull();
            Vector3 targetPosition = target != null ? target.transform.position : orbitCenter;

            if (isNewOrbit)
            {
                isNewOrbit = false;
                orbitCenter = target != null ? targetPosition : transform.position;
                Vector3 fromCenter = transform.position - orbitCenter;
                orbitAngle = Mathf.Atan2(fromCenter.z, fromCenter.x); // 지금 자리에서 이어서
                orbitDirection = UnityEngine.Random.value < 0.5f ? 1f : -1f;
                orbitTime = 0f;
            }

            // 원 중심 : 대상을 부드럽게 따라간다 (대상이 움직여도 원이 끊기지 않게)
            float follow = 1f - Mathf.Exp(-orbitCenterFollow * deltaTime);
            orbitCenter = Vector3.Lerp(orbitCenter, targetPosition, follow);

            // 원 위 목표 자리를 앞으로 (각속도 = 선속도 / 반경)
            orbitTime += deltaTime;
            float radius = orbitRadius + orbitRadiusWave * Mathf.Sin(orbitTime * Mathf.PI * 2f / Mathf.Max(orbitWavePeriod, 0.1f));
            float speed = MoveSpeed; // [변경] orbitSpeed → 나는 속도
            orbitAngle += orbitDirection * speed / Mathf.Max(radius, 1f) * deltaTime;
            float goalAngle = orbitAngle + orbitDirection * orbitLeadDistance / Mathf.Max(radius, 1f); // [변경] 조금 앞의 자리
            Vector3 goal = orbitCenter + new Vector3(Mathf.Cos(goalAngle), 0f, Mathf.Sin(goalAngle)) * radius;

            Vector3 toGoal = goal - transform.position;
            toGoal.y = 0f;

            // [변경] 목표 쪽으로 몸을 돌리고 (수평만)
            if (toGoal.sqrMagnitude > 0.01f)
            {
                Quaternion goalRotation = Quaternion.LookRotation(toGoal);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, goalRotation, flyTurnDegreesPerSecond * deltaTime);
            }

            // [변경] 정면으로 난다. 목표가 멀면 빠르게(최대 orbitCatchUpRate배), 가까우면 느리게 (앞질러서 맴돌지 않게)
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();
            float rate = Mathf.Clamp(toGoal.magnitude / Mathf.Max(orbitLeadDistance, 0.1f), 0.5f, orbitCatchUpRate);
            transform.position += forward * (speed * rate * deltaTime);

            LookDirection = forward; // [변경] 회전은 여기서 직접 했으므로 자동 회전(UpdateRotation)이 다른 방향으로 돌리지 않게
            IsMoving = true;
            UpdateAnimation();
        }
        // ===== 새로 추가 끝 =====

        // 새로 추가 : 제자리 이륙 (TakeOff 애니 → flyUpTiming에 주변 밀어내기 + 떠오름 → 애니 끝). 경직 추락 뒤 · 공중 페이즈인데 바닥에 있을 때
        //  - [변경] 페이즈 전환 이륙(BossTakeOffState)과 달리 무적은 없다. 밀어내기 + 넉백 무시만
        public async UniTask FlyUpAsync(CancellationToken token)
        {
            StopMove();
            SetUnstoppable(true);
            try
            {
                await PlayAnimAsync(TakeOffHash, locomotionFade, token);
                await WaitAnimAsync(TakeOffHash, flyUpTiming, token);
                SpawnHit(flyUpPushPrefab, transform.position, transform.forward, 0f); // [변경] 날개 치는 순간 밀어내기 (데미지 0 판정)
                SetFlying(true);
                await WaitAnimAsync(TakeOffHash, 1f, token);
            }
            finally
            {
                SetUnstoppable(false); // 중간에 끊겨도 해제
            }
        }

        // 새로 추가 : 지금 자리 아래 바닥(보스가 밟는 높이). 맵 밖이면 떠오를 때 기억한 높이
        public float GetGroundHeightBelow()
        {
            MapGrid map = MapGrid.Instance;
            Tile tile = (map != null && map.Grid != null) ? map.Grid.GetTileOrNull(transform.position) : null;
            return tile != null ? GetBossHeight(tile) : flyGroundY;
        }

        #endregion

        #region 경직

        // 경직 시도 (Boss가 부른다. 무적 · 사망 확인은 Boss가 먼저 한다)
        //  - 쿨타임 중이면 무시 (멀티에서 큰 공격이 몰려도 계속 휘청이지 않게)
        //  - 대기(Idle) 중이거나, 경직 가능한 패턴 중일 때만 (페이즈 전환 · 경직 · 사망 중에는 안 됨)
        //  - [변경] 패턴은 범위표시 중에만 끊긴다 : 실제 공격 중(IsAttacking)에는 안 됨. 페이즈 전환이 예약돼 있어도 안 됨
        public void TryStagger()
        {
            if (WorldClock.Instance.ElapsedTime < nextStaggerTime) return;
            if (IsAttacking || pendingPhaseChange != null) return; // 새로 추가

            bool canStagger = CurrentState is BossIdleState
                              || (CurrentState is BossPatternState pattern && pattern.CanStagger);
            if (canStagger == false) return;

            nextStaggerTime = WorldClock.Instance.ElapsedTime + staggerCooldown;
            ForceChange(typeof(BossStaggerState));
        }

        // 새로 추가 : 테스트용 경직. 쿨타임 · 패턴 경직 가능 여부는 무시하고, 페이즈 전환 · 경직 · 사망 중에만 막는다
        private void ForceStagger()
        {
            if (CurrentState is BossStaggerState || CurrentState is BossDeadState || CurrentState is BossPhaseChangeState) return;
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

        // 새로 추가 : 보스를 선택하면 재이륙 밀어내기 범위(Hit_BossPush 반경)를 발밑 원으로 보여 준다
        //  (밀어내기 판정은 생기자마자 사라져서 판정 자체 기즈모로는 씬에서 볼 수 없다)
        protected override void OnDrawGizmosSelected()
        {
            base.OnDrawGizmosSelected(); // 공격 사거리
            if (flyUpPushPrefab == null) return;
            Gizmos.color = Color.cyan;
            HitGizmo.DrawCircle(transform.position, flyUpPushPrefab.HitRadius);
        }

        // 애니메이터는 실제 시간으로 돌기 때문에, 게임 배속(일시정지 0)에 맞춰 속도를 맞춘다
        //  - 안 맞추면 일시정지 중에도 모션이 진행돼서 WaitAnimAsync가 끝나 버린다
        private void UpdateAnimatorSpeed()
        {
            if (Animator == null) return;
            float worldScale = IgnoreWorldPause ? 1f : WorldClock.Instance.Scale; // 새로 추가 : 등장 연출 중에는 세계가 멈춰도 움직인다
            Animator.speed = worldScale * AnimSpeed * PatternAnimSpeedRate; // [변경] 패턴 배속 곱하기 · [변경] 등장 연출
        }

        #endregion
    }
}
