using UnityEngine;

namespace PROJECT3D
{
    // 일정 시간마다 돌진하는 지상 몹
    //  추격 → (쿨타임이 차고 attackRange 안이면) 준비(멈춤 + 범위표시) → 돌진(방향 고정, 빠르게) → 휴식(멈춤) → 추격 ...
    //      범위 프리팹 설정 : followOwner 켬, hitOncePerTarget 켬(한 번만 맞힘), 반경 = 몸 반경 + 명중 여유
    //  준비 동안 돌진할 길을 범위표시(DashRangeIndicator)로 지형 위에 먼저 긋고, 진행도가 1이 되면 그 선 위를 그대로 돌진
    //      - 돌진 거리 = attackRange × 2 (플레이어를 지나 반대편 같은 거리까지)
    //      - 범위표시 길이 = 실제로 갈 수 있는 거리 (낭떠러지 / 장애물 앞까지. 화살촉 끝 = 멈추는 지점), 폭 = 명중 판정과 같은 폭 // [변경] 돌진 거리 → 실제로 갈 수 있는 거리
    public class Dash : GroundNormal
    {
        private enum DashState
        {
            Chase, // 기본 추격 (쿨타임 도는 중)
            Ready, // 멈춰서 돌진 준비 (플레이어에게 보여주는 예고 시간)
            Dash,  // 돌진
            Rest,  // 돌진 후 멈춤
        }

        [Header("돌진 설정")]
        [SerializeField] private float dashCooldown = 5f;  // 돌진 쿨타임
        [SerializeField] private float readyTime    = 1f;  // 범위표시가 차오르는 시간 (Fill Progress 0 → 1)
        [SerializeField] private float dashSpeed    = 20f; // 돌진 속도
        [SerializeField] private float restTime     = 1f;  // 돌진 후 멈춰 있는 시간

        [Header("돌진 데미지 설정")]
        [SerializeField] private HitUnit dashHitPrefab;         // 돌진하는 동안 몸을 따라가는 범위 공격
        [SerializeField] private float   damageMultiplier = 2f; // 표의 Damage에 곱할 배율 (BS: 돌진 중 2배)
        
        [Header("범위표시 설정")]
        [SerializeField] private DashRangeIndicator dashWarning; //범위 표시 프리팹

        // 내부 설정
        private DashState state;         // 지금 상태
        private Vector3   dashDirection; // 준비 시작 때 정한 돌진 방향 (돌진 중에는 안 바뀐다)
        private Vector3   dashStart;     // 돌진 시작 위치 (간 거리 재기용)
        private float     stateTimer;    // 지금 상태에서 남은 시간
        private SummonHit dashHit;       // 이번 돌진에 띄운 범위 공격
        private float     warningLength; // 새로 추가 : 범위표시 길이 = 준비 시작 때 계산한 실제로 갈 수 있는 거리 (낭떠러지 / 장애물 앞까지)

        private float DashDistance => attackRange * 2f; // 돌진 거리 (플레이어를 지나 반대편 같은 거리까지)
        private float MaxDashTime  => DashDistance / Mathf.Max(dashSpeed, 0.01f) * 1.5f; // 돌진 최대 시간 (안전장치)

        // 돌진 중일 때만 속도를 변경
        protected override float MoveSpeed => state == DashState.Dash ? dashSpeed : base.MoveSpeed;

        // 새로 추가 : 돌진 중에는 넉백 · 지형 밀어내기를 받지 않는다 (생성 지형은 부수고 멈춘다)
        public override bool IsUnstoppable => state == DashState.Dash;

        #region UnityMethod

        // 범위표시를 몹마다 하나씩 (풀에서 처음 만들어질 때 한 번. 머티리얼 복사는 DashRangeIndicator가 한다)
        protected override void Awake()
        {
            base.Awake();
            
            if (dashWarning != null && dashWarning.gameObject.scene.IsValid() == false)
                dashWarning = Instantiate(dashWarning, transform);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            ChangeState(DashState.Chase, dashCooldown); // 풀에서 다시 나와도 처음 상태로
            SetWarningActive(false);
            dashHit = null;          // 범위공격 초기화
        }

        // 돌진 거리(보라 원. 멈추는 거리 attackRange는 부모의 빨간 원) + 돌진 명중 범위(몸 + hitRadius) Gizmo
        protected override void OnDrawGizmosSelected()
        {
            base.OnDrawGizmosSelected(); // 공격 사거리 / 접촉 범위

            Gizmos.color = Color.magenta;
            HitGizmo.DrawCircle(transform.position, attackRange * 2f);  // 돌진 거리 (멈추는 거리 attackRange 원은 부모가 그린다)
        }

        #endregion

        #region 외부 설정

        protected override void Move(float deltaTime)
        {
            stateTimer -= deltaTime;

            switch (state)
            {
                case DashState.Chase:
                    // attackRange 안이면 멈춰서 돌진 준비
                    if (IsTargetInRange(attackRange))
                    {
                        IsMoving = false;
                        LookAtTarget();
                        if (stateTimer <= 0f) StartReady();
                    }
                    else
                    {
                        base.Move(deltaTime); // 멀면 기본 추격 (흐름장 + 분리)
                    }
                    break;

                case DashState.Ready:
                    IsMoving = false; // 제자리에서 준비
                    LookDirection = dashDirection; // 돌진할 쪽을 바라본다
                    UpdateWarning();               // 범위표시가 차오른다
                    if (stateTimer <= 0f)
                    {
                        SetWarningActive(false);   // 다 차면 끄고 그 선 위로 돌진
                        dashStart = transform.position;
                        ChangeState(DashState.Dash, 0f);
                        StartDashHit();            // 돌진 판정 / 이펙트 시작
                    }
                    break;

                case DashState.Dash:
                    // 정해 둔 방향으로만 빠르게 이동
                    //  ApplyMovement는 막히면 추격 방향 / 벽 미끄러짐으로 우회해서 계속 true를 돌려준다
                    //  → 벽·절벽에서 멈추지 않고 플레이어 주변을 돌진 속도로 맴도는 버그. 돌진은 직선 한 걸음만 시도한다
                    IsMoving = TryStep(dashDirection, deltaTime);
                    if (IsMoving == false) BreakObstacleAhead(); // 새로 추가 : 생성 지형에 막혔으면 부수고 멈춘다

                    // 돌진 거리만큼 갔거나, 벽에 막혔거나, 시간이 넘었으면(안전장치) 돌진 종료
                    if (GetDashMoved() >= DashDistance || IsMoving == false || stateTimer <= -MaxDashTime)
                    {
                        EndDashHit();
                        ChangeState(DashState.Rest, restTime);
                    }
                    break;

                case DashState.Rest:
                    IsMoving = false;
                    if (stateTimer <= 0f)
                        ChangeState(DashState.Chase, dashCooldown);
                    break;
            }
        }

        // 죽으면 범위표시도 끈다
        public override void StartDead()
        {
            base.StartDead();
            SetWarningActive(false);
            EndDashHit(); // 돌진 중에 죽으면 판정도 끝
        }

        protected override void UpdateAnimation()
        {
            base.UpdateAnimation();
            bool isDash = state == DashState.Dash;
            Animator.SetBool(AnimatorKeys.IsDash, isDash);
            if (isDash) Animator.SetBool(AnimatorKeys.IsMove, false);
        }

        #endregion

        #region 내부 설정

        #region 돌진

        private void ChangeState(DashState next, float time)
        {
            state = next;
            stateTimer = time;
        }

        // 돌진 준비 시작 : 이 순간 플레이어 쪽으로 방향 고정
        private void StartReady()
        {
            CombatEntity target = GetTargetOrNull();
            if (target == null) return;

            Vector3 toTarget = target.transform.position - transform.position;
            toTarget.y = 0f;
            dashDirection = toTarget.normalized;
            warningLength = GetReachableDistance(transform.position, dashDirection, DashDistance); // 범위표시 길이. 준비 중엔 제자리라 한 번만

            // hasHit 초기화 (범위 공격이 새로 생길 때 맞힌 기록이 비워진다)
            ChangeState(DashState.Ready, readyTime);
            SetWarningActive(true);
            UpdateWarning();
        }

        // 돌진 시작 위치에서 수평으로 간 거리
        private float GetDashMoved()
        {
            Vector3 moved = transform.position - dashStart;
            moved.y = 0f;
            return moved.magnitude;
        }

        //  TryHitTarget(몸이 닿으면 직접 데미지) → 범위 공격 띄우기
        //  발밑에 돌진 방향을 바라보는 범위 공격을 띄운다. 판정 시간 = 끝까지 갔을 때 걸리는 시간
        private void StartDashHit()
        {
            dashHit = null;
            if (dashHitPrefab == null) return;

            dashHit = ObjectPoolManager.Instance.GetObjectOrNull(dashHitPrefab.gameObject) as SummonHit;
            if (dashHit == null) return;

            int damage = Mathf.RoundToInt(Enemy.Unit.Damage * damageMultiplier);
            dashHit.Launch(transform.position, dashDirection, damage, Enemy); // Launch → 켜기 (FireHit과 같은 순서)
            dashHit.SetDuration(DashDistance / Mathf.Max(dashSpeed, 0.01f));
            dashHit.gameObject.SetActive(true);
        }

        // 새로 추가 : 돌진이 막혔을 때 그 원인이 생성 지형(GridObstacle)이면 부순다 (돌진은 그 자리에서 멈춤)
        //  - 발밑 : 돌진 중에 지형이 솟아 내 칸이 막힌 경우 (밀어내기를 받지 않으므로)
        //  - 바로 앞 조각 : 달리다가 지형에 부딪힌 경우
        //  벽 · 절벽처럼 원래 있던 지형은 GridObstacle이 아니라서 그대로 멈추기만 한다
        private void BreakObstacleAhead()
        {
            GridObstacle obstacle = GridObstacle.FindAt(transform.position);
            if (obstacle == null)
            {
                float ahead = MapGrid.Instance != null ? MapGrid.Instance.Grid.CellSize * 0.4f : 0.4f; // TryStep 한 조각 크기
                obstacle = GridObstacle.FindAt(transform.position + dashDirection * ahead);
            }
            if (obstacle != null) obstacle.Remove();
        }

        // 돌진이 끝나면 판정 끝 (남은 이펙트는 멈춘 자리에서 마저 재생 후 풀로)
        private void EndDashHit()
        {
            if (dashHit != null) dashHit.Finish();
            dashHit = null;
        }

        #endregion

        #region 범위표시

        // 범위표시
        private void SetWarningActive(bool active)
        {
            if (dashWarning != null) dashWarning.SetVisible(active); // [변경] gameObject.SetActive 직접 비교 → SetVisible
        }

        // 위치 / 회전 / 부모 크기 보정 / Angle / Length / Width / FillProgress를 따로 넣던 것 → Show 한 번으로
        //        길이 : DashDistance → warningLength (실제로 갈 수 있는 거리)
        //        높이 : 발밑 칸 높이 + warningHeight → 경로 전체의 최저 / 최고 바닥 높이 (경사 / 언덕까지 덮게)
        // 내 발밑에서 돌진 방향으로, 실제로 갈 수 있는 거리까지 지형 위에 그린다. 진행도 = 준비 시간이 지난 비율
        //  - 경로(화살촉 끝까지)의 최저 / 최고 바닥 높이를 넘겨서 범위표시 상자가 경사 / 언덕까지 덮게 한다
        private void UpdateWarning()
        {
            if (dashWarning == null) return;

            float hitRadius = dashHitPrefab != null ? dashHitPrefab.HitRadius : Enemy.HurtRadius; // 범위 공격 프리팹의 반경
            Vector3 start = transform.position;
            GetPathHeightRange(start, dashDirection, warningLength, out float minY, out float maxY);

            float fill = (readyTime > 0f) ? 1f - stateTimer / readyTime : 1f;
            dashWarning.Show(start, dashDirection, warningLength, hitRadius * 2f, minY, maxY, fill); // 폭 = 명중 판정(범위 공격)과 같은 폭
        }

        //  시작점에서 방향으로 실제 돌진이 갈 수 있는 거리
        //  돌진 이동(TryStep → CanMoveTo)과 같은 판정 : 다른 칸으로 넘어갈 때 MapGrid.CanMove(턱 / 낙차 / 코너)가 막으면 거기서 멈춘다
        private float GetReachableDistance(Vector3 start, Vector3 direction, float maxDistance)
        {
            MapGrid map = MapGrid.Instance;
            if (map == null || map.Grid == null) return maxDistance;

            Tile from = map.Grid.GetTileOrNull(start);
            if (from == null) return 0f;

            float step = map.Grid.CellSize * 0.25f; // 칸보다 잘게 걸어 보며 칸 경계를 찾는다
            for (float d = step; d < maxDistance; d += step)
            {
                Tile to = map.Grid.GetTileOrNull(start + direction * d);
                if (to == null) return d - step; // 맵 밖
                if (to.Coord == from.Coord) continue;

                if (map.CanMove(from, to) == false) return d - step; // 이 칸으로 못 넘어감 → 바로 앞에서 멈춘다
                from = to;
            }
            return maxDistance;
        }

        // 시작점에서 방향으로 length까지 한 칸씩 바닥 높이를 읽어 최저 / 최고 높이를 구한다 (Grid 밖이면 시작점 높이)
        private void GetPathHeightRange(Vector3 start, Vector3 direction, float length, out float minY, out float maxY)
        {
            minY = maxY = start.y;
            SquareGrid grid = MapGrid.Instance.Grid;
            float step = Mathf.Max(grid.CellSize, 0.25f);
            bool found = false;

            for (float d = 0f; d <= length; d += step)
            {
                Tile tile = grid.GetTileOrNull(start + direction * d);
                if (tile == null) continue;

                float height = tile.GroundHeight;
                if (found == false) { minY = maxY = height; found = true; }
                else
                {
                    if (height < minY) minY = height;
                    if (height > maxY) maxY = height;
                }
            }
        }

        #endregion

        #endregion
    }
}
