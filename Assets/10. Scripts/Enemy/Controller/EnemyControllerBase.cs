using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

namespace PROJECT3D
{
    // 모든 몹 컨트롤러의 공통 부분(출현 연출, 추격, 분리, 높이, 공격 타이밍, 애니메이션)을 담당
    // - 공격 내용은 프리팹에 붙은 EnemyAttack 컴포넌트가 실행 (없으면 추격 전용 몹)
    public abstract class EnemyControllerBase : MonoBehaviour
    {
        [Header("분리(Separate) 설정")]
        [SerializeField] protected float separationDistance = 1.5f; // 몹끼리 멀어지는 거리

        [Header("공격 설정")]
        [SerializeField] private   EnemyAttack attack;             // 프리팹에 붙은 공격 컴포넌트 (없으면 추격 전용 몹)
        [SerializeField] protected float       attackRange = 1.5f; // 공격을 시작하는 거리

        [Header("접촉 데미지 설정")]
        [SerializeField] private float contactInterval   = 1f; // 같은 몹이 다시 접촉 데미지를 주기까지 (초)
        [SerializeField] private float contactDamageRate = 1f; // 공격력의 몇 배 (1 = 공격력 그대로, 0 = 접촉 데미지 없음)

        [Header("이동 설정")]
        [SerializeField] private float moveSmooth = 8f; // 방향 전환 보간 속도 (클수록 빨리 꺾는다)

        [Header("회전 설정")]
        [SerializeField] private float turnSpeed = 10f; // 회전 보간 속도 (클수록 빨리 돈다)

        [Header("접지 설정")]
        [SerializeField] protected float    yOffset          = 0f; // 바닥에서 띄우는 높이 (몹 좌표 offset)
        [SerializeField] protected float    heightSpeedRatio = 2f; // 오르내리는 속도 = 이동속도의 몇 배
        [SerializeField] private   BodyTilt bodyTilt;              // 모델 기울기 연출 (공중몹은 비워 둔다)

        [Header("연출 설정")]
        [SerializeField] private float riseDuration = 1f; // 바닥 -> 자기 높이 상승 시간
        [SerializeField] private float riseDepth = 2f;    // 새로 추가 : 목표 높이보다 몇 m 아래에서 올라오기 시작할지 (월드 m. 몸 전체가 땅에 묻히게)

        // 외부 공개
        public    bool     SpawnRiseDone = false;             // 출현 연출 종료 여부
        protected Enemy    Enemy         { get; private set; } // 이 몹
        protected Animator Animator      { get; private set; } // 몹 애니메이터
        protected bool     IsMoving      { get; set; }         // 추격 중인지 여부
        protected Vector3  LookDirection { get; set; }         // 바라볼 수평 방향 (Vector3.zero면 회전 안 함)
        protected virtual float MoveSpeed => Enemy.Unit.Speed * Enemy.Status.SpeedRate; // 이동 속도 (돌진 몹 등은 재정의) // [변경] 둔화 배율
        public    virtual bool  IsUnstoppable => false; // 새로 추가 : 넉백 · 지형 밀어내기를 받지 않는 중인지 (돌진 중 등. 재정의)

        // 내부 설정 : 참조
        private MapGrid   MapGrid => MapGrid.Instance;                 // 이동 가능 / 높이 판정
        private FlowField Field   => FlowFieldManager.Instance.Field;  // 추격 방향

        // 내부 설정 : 이동 / 공격
        private List<Enemy> nearMonsters = new List<Enemy>(); // 분리 계산 때 주변 몹 (매 프레임 새로 만들지 않고 재사용)
        private Vector3     smoothChase;                       // 보간된 추격 방향 (칸마다 바뀌는 흐름장 방향을 부드럽게)
        private Vector3     groundNormal = Vector3.up;         // 발밑 바닥 방향 (MapGrid 보간값)
        private float       attackTimer;                       // 공격 쿨타임 재기용
        private float       contactTimer;                      // 다음 접촉 데미지까지 남은 시간

        // [변경] 내부 설정 : 정지(스턴) 변수 삭제 → Enemy.Status (StatusHandler)

        #region UnityMethod

        protected virtual void Awake()
        {
            Enemy = GetComponent<Enemy>();
            Animator = GetComponentInChildren<Animator>();
        }

        protected virtual void OnEnable()
        {
            EnemyRegistry.AddRising(); // 명부 등록은 출현 연출이 끝난 뒤(FinishSpawnRise)로 미룸.
            // 풀에서 다시 나온 몹이 이전 값을 들고 오지 않게 초기화
            LookDirection = Vector3.zero;
            groundNormal = Vector3.up;
            smoothChase = Vector3.zero;
            attackTimer = 0f;
            contactTimer = 0f;
            // [변경] stunTimer / stunLeftCount 초기화 삭제 → Enemy.Init의 Status.Clear
            IsMoving = false;

            // 출현 연출 : 스폰 위치에서 자기 높이(GetSpawnTargetY)까지 상승
            SpawnRiseDone = false;
            transform.DOKill();

            float targetY = GetSpawnTargetY(); // 지상 = 바닥 + yOffset, 공중 = 바닥 + hoverHeight

            // 새로 추가 : 땅속에서 시작 (스폰 위치 = 바닥 높이라, 지상몹은 그대로면 올라올 거리가 0 → 허공에서 생기는 것처럼 보였다)
            //  공중몹은 이미 목표보다 훨씬 아래(바닥)에서 시작하므로 더 낮은 쪽을 고른다
            Vector3 startPosition = transform.position;
            startPosition.y = Mathf.Min(startPosition.y, targetY - riseDepth);
            transform.position = startPosition;

            transform.DOMoveY(targetY, riseDuration)
                .SetEase(Ease.OutCubic)
                .OnComplete(FinishSpawnRise); // 끝나야 명부 등록 + 추격 시작
        }

        protected virtual void Update()
        {
            if (Enemy.Ready == false) return;   // 표 데이터가 들어오기 전에는 대기
            if (SpawnRiseDone == false) return; // 출현 연출(DoTween) 중에는 대기
            
            UpdateHeight(); //공중몹의 추락 연출을 위해 사망후에도 y이동 가능
            UpdateBodyTilt(); // [변경] 보스도 같이 쓰도록 함수로 뺌

            if (Enemy.BaseStat.IsDead) return; //죽었으면 이동불가

            UpdateContactDamage(WorldClock.Instance.DeltaTime); // 몸이 닿아 있으면 접촉 데미지

            // [변경] 상태이상 시간 진행 → 기절 중이면 이동 / 공격을 하지 않음 (UpdateStun → Status)
            Enemy.Status.Tick(WorldClock.Instance.DeltaTime);

            // 새로 추가 : 밀리는 중이면 밀림만 (이동 / 공격 안 함)
            if (Enemy.Push.IsActive)
            {
                UpdatePush(WorldClock.Instance.DeltaTime);
                IsMoving = false;
                EnemyRegistry.UpdateCell(Enemy);
                UpdateAnimation();
                return;
            }

            if (Enemy.Status.CanAct == false)
            {
                IsMoving = false;
                UpdateAnimation();
                return;
            }

            // 공격 컴포넌트가 있는 몹이 사거리 안에 들어오면 멈춰서 공격
            if (attack != null && Enemy.Unit.AttackSpeed > 0f && IsTargetInRange(attackRange))
            {
                IsMoving = false;

                attackTimer -= WorldClock.Instance.DeltaTime;
                if (attackTimer <= 0f)
                {
                    attackTimer = 1f / Enemy.Unit.AttackSpeed; // 초당 공격 횟수
                    LookAtTarget();
                    ProcessAttack();
                }
            }
            else
            {
                Move(WorldClock.Instance.DeltaTime);
            }

            UpdateRotation(WorldClock.Instance.DeltaTime);
            EnemyRegistry.UpdateCell(Enemy); // 움직인 뒤 칸이 바뀌었으면 명부의 칸도 업데이트
            UpdateAnimation();
        }

        protected virtual void OnDisable()
        {
            transform.DOKill(); // 올라오는 중에 꺼지면 FinishSpawnRise는 불리지 않는다

            // 올라오는 중이었으면 그 수만 빼고, 아니면 명부에서 빼기
            if (SpawnRiseDone) EnemyRegistry.Unregister(Enemy);
            else EnemyRegistry.RemoveRising();
        }

        // 몹은 수가 많아서 선택했을 때만 그린다
        protected virtual void OnDrawGizmosSelected()
        {
            // 1. 공격 사거리 : 바닥 평면 거리라 높이 없는 원으로
            if (attackRange > 0f)
            {
                Gizmos.color = Color.red;
                HitGizmo.DrawCircle(transform.position, attackRange);
            }
        }

        #endregion

        #region 외부 설정

        #region 높이 설정

        // 출현 연출(DoTween)의 목표 높이. 지상 = 바닥 + yOffset, 공중 = 바닥 + hoverHeight.
        public float GetSpawnTargetY() => GetTargetHeight();

        //  MapGrid에 구워 둔 바닥 높이 / 경사를 주변 4칸 보간
        //  - 절벽처럼 넘을 수 없는 칸은 섞지 않는다. 절벽을 오르내리는 것 자체는 지금처럼 MapGrid.CanMove가 막는다
        //  - 1층 / 2층이 겹치는 터널 구조는 한 칸에 높이 하나라 표현할 수 없다
        protected bool TryGetGroundHeight(out float groundY)
        {
            if (MapGrid != null && MapGrid.TryGetGroundHeight(transform.position, out groundY, out groundNormal))
                return true;

            groundY = transform.position.y; // 맵 밖이면 지금 고도를 그대로 돌려준다
            groundNormal = Vector3.up;
            return false;
        }

        // 목표 고도만 계산한다. 기본 = 바닥 + yOffset. 몹 종류별로 다르면 override.
        protected virtual float GetTargetHeight()
        {
            if (TryGetGroundHeight(out float groundY) == false) return transform.position.y;
            return groundY + yOffset;
        }

        // 새로 추가 : 모델이 실제로 기울어진 위쪽 방향 (경사에 선 몸. 기울기 연출이 없으면 똑바로 위)
        public Vector3 BodyUp => bodyTilt != null ? bodyTilt.transform.up : Vector3.up;

        // 새로 추가 : 높이 레이 결과(groundNormal)로 몸 기울기. UpdateHeight 다음에 부른다 (Update를 따로 쓰는 보스도 호출)
        protected void UpdateBodyTilt()
        {
            if (bodyTilt != null) bodyTilt.SetGroundNormal(groundNormal);
        }

        // 새로 추가 : 기울기를 평평하게 (날고 있는 보스 : 아래 지형 경사를 따라 몸이 기울지 않게)
        protected void FlattenBodyTilt()
        {
            groundNormal = Vector3.up;
            UpdateBodyTilt();
        }

        // 기본 접지
        protected virtual void UpdateHeight()
        {
            // 목표 고도까지 일정 속도로 오르고/내린다 (지상/공중 공통)
            Vector3 position = transform.position;
            float heightSpeed = MoveSpeed * heightSpeedRatio;
            position.y = Mathf.MoveTowards(position.y, GetTargetHeight(), heightSpeed * WorldClock.Instance.DeltaTime);
            transform.position = position;
        }

        #endregion

        #region 이동 설정

        protected virtual void Move(float deltaTime)
        {
            // 새로 추가 : 속박 중이면 제자리 (공격은 Update에서 따로 가능)
            if (Enemy.Status.CanMove == false)
            {
                IsMoving = false;
                return;
            }

            Vector3 chase = GetChaseDirection();

            // 칸마다 딱딱 바뀌는 흐름장 방향을 보간해서 부드럽게 꺾는다
            float t = 1f - Mathf.Exp(-moveSmooth * deltaTime);
            smoothChase = Vector3.Lerp(smoothChase, chase.normalized, t);
            if (smoothChase.sqrMagnitude > 0.01f) LookDirection = smoothChase; // 추격 방향을 바라본다. 분리로 밀리는 방향은 무시

            Vector3 direction = smoothChase + GetSeparationDirection();
            if (direction.sqrMagnitude < 0.1f)
            {
                IsMoving = false;
                return;
            }

            IsMoving = ApplyMovement(direction, deltaTime);
        }

        // 계산한 방향으로 실제 위치를 옮기는 부분. 이번 프레임에 실제로 움직였으면 true.
        protected virtual bool ApplyMovement(Vector3 direction, float deltaTime)
        {
            // 1. 이미 이동 불가 칸에 끼어 있으면 먼저 빠져나온다
            if (TryRecoverFromBlocked(deltaTime)) return true;

            // 2. 막힌 칸으로 들어가는 이동은 미리 차단한다 (Separate에 밀려 낑기는 걸 예방)
            Vector3 step = direction.normalized * (MoveSpeed * deltaTime);
            if (CanMoveTo(transform.position + step))
            {
                transform.position += step;
                return true;
            }

            // 3. 여기 걸리는 대부분은 분리 방향이 막힌 방향일 때다.
            //    분리를 버리고 추격 방향만으로 다시 검사한다.
            Vector3 chase = GetChaseDirection();
            if (chase.sqrMagnitude > 0.01f)
            {
                Vector3 chaseStep = chase.normalized * (MoveSpeed * deltaTime);
                if (CanMoveTo(transform.position + chaseStep))
                {
                    transform.position += chaseStep;
                    return true;
                }
            }
            
            // 4. 칸 가장자리에서 옆 칸(턱)에 걸린 경우 → 흐름장이 가리키는 다음 칸 가운데를 향해 걷는다
            if (Field.TryGetNextPoint(transform.position, out Vector3 nextPoint))
            {
                Vector3 toNext = nextPoint - transform.position;
                toNext.y = 0f;
                if (TryStep(toNext, deltaTime)) return true;
            }

            // 5. 벽에 비스듬히 막혔으면 벽을 따라 미끄러진다 (좌우 / 앞뒤 한 축씩)
            Vector3 slide = chase.sqrMagnitude > 0.01f ? chase : direction;
            if (TryStep(new Vector3(slide.x, 0f, 0f), deltaTime)) return true;
            if (TryStep(new Vector3(0f, 0f, slide.z), deltaTime)) return true;

            // 6. 그래도 막혀 있으면 이번 프레임은 제자리 (걷는 애니메이션도 꺼진다)
            return false;
        }

        // move 방향으로 한 걸음 (그 칸으로 갈 수 있을 때만)
        // 우회(추격 방향 / 벽 미끄러짐) 없이 그 방향 그대로만 간다 → 돌진처럼 직선 이동에 사용
        protected bool TryStep(Vector3 move, float deltaTime)
        {
            if (move.sqrMagnitude < 0.0001f) return false;
            if (Enemy.Status.CanMove == false) return false; // 새로 추가 : 속박 중이면 한 걸음도 안 간다 (돌진도 끊긴다)

            Vector3 step = move.normalized * (MoveSpeed * deltaTime);

            // [변경] 한 번에 옮기던 것 → 칸 크기의 0.4배 이하 조각으로 나눠 조각마다 검사
            //  빠른 돌진(20m/s)은 프레임이 튀면(0.05초 이상) 한 걸음이 1칸을 넘어, CanMove가 "두 칸 건너뛰기"로 보고 막아 돌진이 끊겼다
            //  막히면 그 직전 조각까지만 간다 (한 조각도 못 가면 false)
            float maxPiece = MapGrid.Grid.CellSize * 0.4f;
            int pieceCount = Mathf.Max(1, Mathf.CeilToInt(step.magnitude / maxPiece));
            Vector3 piece = step / pieceCount;

            bool moved = false;
            for (int i = 0; i < pieceCount; i++)
            {
                Vector3 next = transform.position + piece;
                if (CanMoveTo(next) == false) break;
                transform.position = next;
                moved = true;
            }
            return moved;
        }

        // 흐름장에서 지금 서 있는 칸의 추격 방향을 가져오기
        protected virtual Vector3 GetChaseDirection()
        {
            Vector3 chase = Field.GetDirection(transform.position);
            chase.y = 0f; // 좌우 이동만 하고, 높이는 UpdateHeight에서 몹 종류별로 맞춘다
            return chase;
        }

        // 주변 몹에게서 멀어지는 방향. 가까이 있을수록 세게 밀어낸다 (Separate 패턴)
        protected Vector3 GetSeparationDirection()
        {
            Vector3 sum = Vector3.zero;

            // 전체 몹이 아니라 내 주변 칸에 있는 몹만 가져온다 (EnemyRegistry 공간 격자)
            EnemyRegistry.FindInRange(transform.position, separationDistance, ref nearMonsters);

            foreach (Enemy other in nearMonsters)
            {
                if (other == Enemy) continue; //본인은 포함x

                Vector3 toOther = transform.position - other.transform.position;
                toOther.y = 0f;

                float distance = toOther.magnitude;
                if (distance > 0f && distance < separationDistance)
                    sum += toOther * (1f - distance / separationDistance);
            }

            return sum;
        }

        #endregion

        #region 회전 설정

        // 대상 쪽을 바라볼 방향으로 저장 (공격 중)
        protected void LookAtTarget()
        {
            CombatEntity target = GetTargetOrNull();
            if (target == null) return;

            Vector3 toTarget = target.transform.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.1f) LookDirection = toTarget;
        }

        // 바라볼 방향으로 부드럽게 돌린다 (turnSpeed가 클수록 빨리 돈다)
        protected virtual void UpdateRotation(float deltaTime)
        {
            Vector3 look = LookDirection;
            look.y = 0f; // 몸이 기울지 않게 수평만
            if (look.sqrMagnitude < 0.01f) return; // 방향이 없으면 회전 안 함

            // 방향 벡터 Slerp → 회전값(Quaternion) Slerp
            Quaternion targetRotation = Quaternion.LookRotation(look);
            float t = 1f - Mathf.Exp(-turnSpeed * deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);
        }

        #endregion

        #region 대상 판정

        // 공격/돌진 대상. 지금은 로컬 플레이어 하나.
        // 4인 멀티가 되면 여기만 '가장 가까운 플레이어'를 찾도록 수정할 것
        protected virtual CombatEntity GetTargetOrNull() // [변경] virtual (보스가 테스트 대상을 직접 지정)
        {
            return LocalPlayer.Instance;
        }

        // 대상이 range 안에 있는지 판정 (높이는 무시하고 바닥 평면 거리)
        protected bool IsTargetInRange(float range)
        {
            CombatEntity target = GetTargetOrNull();
            if (target == null) return false;

            Vector3 toTarget = target.transform.position - transform.position;
            toTarget.y = 0f;
            return toTarget.sqrMagnitude <= range * range;
        }

        // 내 피격 범위 기준 접촉 판정
        protected bool IsTouchingTarget(CombatEntity target, float extraRadius)
        {
            float bodyRadius = Enemy.HurtRadius + extraRadius;
            return target.IsHitBy(Enemy.HitCenter, bodyRadius, HitShape.Column, Enemy.HurtHalfHeight);
        }

        #endregion

        #region 공격 설정

        // 공격 실행 : 애니메이션 + 공격 컴포넌트에게 "쏴라"만 전한다.
        protected virtual void ProcessAttack()
        {
            CombatEntity target = GetTargetOrNull();
            if (target == null) return;
            if (Animator == null) Debug.LogWarning($"[EnemyControllerBase] Animator가 null임");
            Animator.SetTrigger(AnimatorKeys.Attack);
            attack.StartFire(target); // (애니메이션 / 딜레이 후 발사)
        }

        #endregion

        #region 애니메이션

        // 공통 애니메이션 : 이동/정지 상태를 애니메이터에 넘긴다.
        protected virtual void UpdateAnimation()
        {
            if (Animator == null) return;

            Animator.SetBool(AnimatorKeys.IsMove, IsMoving);
        }

        public virtual void StartDead()
        {
            Animator.SetTrigger(AnimatorKeys.Die);
        }

        #endregion

        // [변경] #region 스턴 설정 Stun() 삭제 → StunOnHit이 target.Status.Apply로 건다

        #endregion

        #region 내부 설정

        #region 출현 연출

        // 출현 연출 끝 → 이때부터 조준 / 피격 / 분리 대상 (올라오는 동안은 무적)
        //  [변경] private → public : 보스 등장 연출(BossIntro)이 DoTween 상승 대신 직접 올리고 끝에 부른다
        public void FinishSpawnRise()
        {
            EnemyRegistry.RemoveRising();
            EnemyRegistry.Register(Enemy);
            SpawnRiseDone = true;
        }

        #endregion

        #region 이동 설정

        // 다음 위치로 이동해도 되는지 MapGrid 기준으로 검사
        // 같은 칸 안에서의 움직임은 칸 이동이 아니므로 항상 허용.
        private bool CanMoveTo(Vector3 next)
        {
            Tile from = MapGrid.Grid.GetTileOrNull(transform.position);
            Tile to = MapGrid.Grid.GetTileOrNull(next);
            if (from == null || to == null) return false;
            if (to.Coord == from.Coord) return true; // 같은 칸끼리는 항상 허용

            return MapGrid.CanMove(from, to); // 턱·낙차·코너까지 맵에서 판정
        }

        // 새로 추가 : 진짜 밀림 (수평만). 한 번에 칸을 건너뛰지 않게 잘게 나눠서 칸마다 MapGrid.CanPush로 검사
        //  벽 / 오를 수 없는 턱에 막히면 그 자리에서 멈춤, 낭떠러지는 떨어짐 (높이는 UpdateHeight가 따라간다)
        private void UpdatePush(float deltaTime)
        {
            bool ignoreBlock = Enemy.Push.IgnoreBlock; // Step 안에서 끝나면 꺼지므로 먼저 읽는다
            Vector3 step = Enemy.Push.Step(deltaTime);
            float length = step.magnitude;
            if (length <= 0f) return;

            // 지형 밖으로 밀려나는 중 (목표 칸은 GridObstacle이 골랐다) → 격자 검사 없이 그대로
            if (ignoreBlock)
            {
                transform.position += step;
                return;
            }

            float maxPiece = MapGrid.Grid.CellSize * 0.4f; // 한 조각은 칸 크기의 절반보다 작게
            int pieceCount = Mathf.CeilToInt(length / maxPiece);
            Vector3 piece = step / pieceCount;

            for (int i = 0; i < pieceCount; i++)
            {
                Vector3 next = transform.position + piece;
                if (CanPushTo(next) == false)
                {
                    Enemy.Push.Stop();
                    return;
                }
                transform.position = next;
            }
        }

        // 새로 추가 : 밀려서 next로 가도 되는지 (같은 칸이면 허용)
        private bool CanPushTo(Vector3 next)
        {
            Tile from = MapGrid.Grid.GetTileOrNull(transform.position);
            Tile to = MapGrid.Grid.GetTileOrNull(next);
            if (from == null || to == null) return false; // 맵 밖으로는 안 밀린다
            if (to.Coord == from.Coord) return true;

            return MapGrid.CanPush(from, to);
        }

        // 이동 불가 칸에 끼었을 때, 가장 가까운 이동 가능 칸을 향해 걸어 나온다
        private bool TryRecoverFromBlocked(float deltaTime)
        {
            Tile tile = MapGrid.Grid.GetTileOrNull(transform.position);
            if (tile != null && tile.IsWalkable) return false; // 안 끼었으면 통과

            // 끼였다 -> 가장 가까운 이동 가능 칸을 찾아서 그쪽으로 걸어 나온다
            // (여긴 from이 막힌 칸이라 CanMove를 쓸 수 없다)
            Vector2Int coord = tile != null
                ? tile.Coord
                : MapGrid.Grid.WorldToCell(transform.position);
            Tile nearest = MapGrid.Grid.FindNearestWalkable(coord, 5);
            if (nearest == null) return false;

            Vector3 target = MapGrid.Grid.CellToWorld(nearest.Coord);
            Vector2 toTarget = new Vector2(target.x - transform.position.x, target.z - transform.position.z);
            if (toTarget.sqrMagnitude < 0.0001f) return false;

            Vector3 position = transform.position;
            position += new Vector3(toTarget.x, 0f, toTarget.y).normalized * (MoveSpeed * deltaTime);
            transform.position = position;
            return true;
        }

        #endregion

        #region 접촉 데미지

        // 몸이 대상에 닿아 있으면 contactInterval마다 접촉 데미지
        private void UpdateContactDamage(float deltaTime)
        {
            if (deltaTime <= 0f) return; // 일시정지 중(증강 선택, 사망 연출)에는 안 때린다

            contactTimer -= deltaTime;
            if (contactTimer > 0f) return;

            CombatEntity target = GetTargetOrNull();
            if (target == null || CombatSystem.Instance == null) return;

            if (IsTouchingTarget(target, 0f) == false) return;

            int damage = Mathf.RoundToInt(Enemy.Unit.Damage * contactDamageRate);
            if (damage <= 0) return;

            CombatSystem.Instance.SendDamage(Enemy, target, damage, target.HitCenter);
            contactTimer = contactInterval; // 닿았을 때만 쿨타임 (안 닿아 있다가 닿으면 바로 때린다)
        }

        #endregion

        // [변경] #region 스턴 설정 UpdateStun() 삭제 → Status.Tick / Status.CanAct

        #endregion
    }
}