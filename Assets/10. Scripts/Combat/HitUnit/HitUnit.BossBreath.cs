// ===== 새로 추가 : 파일 전체 (보스 브레스) =====
using System.Collections.Generic;
using UnityEngine;

namespace PROJECT3D
{
    // 보스 브레스 : 불꽃 파티클(자식) + 줄기 판정. 보스 브레스 패턴(BossBreathState)이 매 프레임 SetBeam으로 위치 · 방향을 넣는다
    //  - 보이는 것 : 입(FirePivot)에서 줄기 끝(바닥)을 향해 불꽃을 뿜는다 (파티클은 월드 기준이라 고개를 돌리면 불길이 휘어 남는다)
    //  - [변경] 판정 : 입(FirePivot)에 붙은 원통. 입 → 줄기 끝(바닥) 방향으로 뻗고 고개를 따라 같이 돈다 (보이는 불꽃 = 판정)
    //           원통 축을 따라 구를 촘촘히 놓아 tickInterval마다 검사 (입 쪽은 가늘고 끝은 굵게). 한 틱에 한 대상은 한 번만 맞는다
    //           입에서 지형 · 장애물(blockMask)에 Raycast → 닿은 곳까지만 원통이 뻗는다 (장애물 뒤는 안전)
    //  - Stop : 불꽃 뿜기를 멈추고, 남은 불꽃이 사라질 시간(fadeOutTime) 뒤에 풀로
    public class BossBreathHit : HitUnit
    {
        [Header("브레스 판정")]
        [SerializeField] private float tickInterval    = 0.2f; // 판정 간격 (게임 시간 초)
        [SerializeField] private float beamStartRadius = 1f;   // [변경] 원통 시작(입)의 판정 반경
        [SerializeField] private float beamEndRadius   = 3.5f; // 원통 끝의 판정 반경
        [SerializeField] private float sampleSpacing   = 1f;   // [변경] 원통 축을 따라 판정 구를 놓는 간격 (시작 반경보다 작게 → 틈 없음)
        [SerializeField] private LayerMask blockMask = (1 << 10) | (1 << 11); // 새로 추가 : 지형 + 장애물. 원통이 여기서 끊긴다 (화염구와 같은 값)

        [Header("연출")]
        [SerializeField] private float fadeOutTime = 1.2f; // Stop 뒤 남은 불꽃이 사라질 때까지 기다리는 시간
        [SerializeField] private Transform impactPoint;   // 새로 추가 : 바닥 착탄 이펙트 묶음 (BreathImpact). 매 프레임 줄기 끝(막힌 곳)으로 옮긴다
        [SerializeField] private float particleReachExtra = 1f; // 새로 추가 : 줄기 파티클이 줄기 끝보다 이만큼 더 날아간다 (바닥에 부딪혀 퍼지게)
        [SerializeField] private float particleReachRate  = 2f; // 새로 추가 : 파티클 계산 거리 배율. 끝부분은 작고 흐려서 눈에 보이는 길이가 계산의 절반쯤 → 2배로 맞춘다
        [SerializeField] private float particleSpeedRate    = 2f; // 새로 추가 : 지상 브레스 파티클 속도 배율 (공중 브레스는 BossAirBreathState 값)
        [SerializeField] private float particleEmissionRate = 2f; // 새로 추가 : 지상 브레스 초당 뿜는 수 배율 (빨라진 만큼 늘려야 불길이 성기지 않다)

        // ===== 새로 추가 : 브레스 줄기 아래 땅이 전부 탄다 (화염구 폭발과 같은 탄 자국. 시간이 지나면 알아서 식고 사라진다) =====
        //  [변경] 닿은 한 점에 원 → 줄기(입 → 줄기 끝, 막히면 거기까지) 아래 땅에 줄기 굵기만큼 직선 탄 자국
        //         고개를 돌려 줄기 방향이 burnAngleStep만큼 바뀔 때마다 새로 (같은 방향은 burnRepeatTime마다 다시)
        [Header("줄기 아래 불 (없으면 생략)")]
        [SerializeField] private BossBurnScar burnScarPrefab;     // Boss/Burn/FX_BossBurnScar
        [SerializeField] private float burnAngleStep   = 10f;     // 줄기 방향이 이 각도(도)만큼 바뀌면 새 탄 자국
        [SerializeField] private float burnRepeatTime  = 2.5f;    // 같은 방향에 계속 뿜고 있으면 이 시간마다 새 탄 자국 (앞 것이 식기 전에)
        [SerializeField] private float burnSpreadTime  = 0.25f;   // 입 쪽에서 줄기 끝까지 번지는 시간
        [SerializeField] [Range(0.05f, 1f)] private float burnDensity = 0.35f; // 불꽃 수 배율 (탄 자국이 겹치므로 줄인다)

        [Header("닿은 자리 불 (공중 브레스 : UseHitPointBurn)")]
        [SerializeField] private float burnRadius      = 2.5f;   // 닿은 자리 탄 자국 하나의 반경
        [SerializeField] private float burnSpacing     = 2f;     // 닿은 자리가 이만큼 움직이면 새 탄 자국
        [SerializeField] private float burnGroundCheck = 1f;     // 줄기 끝에서 이만큼 더 쏴서 바닥을 찾는다 (줄기 끝이 바닥 바로 위에서 끝나는 경우)
        // ===== 새로 추가 끝 =====

        private ParticleSystem[] particles;
        // ===== 새로 추가 : 줄기 파티클 (입에서 앞으로 날아가는 것들) 길이 맞추기 =====
        private readonly List<ParticleSystem> streamParticles = new List<ParticleSystem>();
        private readonly List<Vector2> streamLifetimes = new List<Vector2>(); // 프리팹 수명 (x 최소 · y 최대)
        private readonly List<float> streamReach = new List<float>();         // 프리팹 값으로 가장 멀리 가는 거리 (평균 속도 × 최대 수명)
        private readonly List<Vector2> streamSpeeds = new List<Vector2>();    // 프리팹 속도 (x 최소 · y 최대)
        private readonly List<float> streamRates = new List<float>();         // 새로 추가 : 프리팹 초당 뿜는 수
        private float currentReachRate; // 이번 브레스의 거리 배율 (기본 particleReachRate. 공중 브레스는 SetParticleBoost로)
        private float currentSpeedRate; // 이번 브레스의 속도 배율 (기본 1)
        // ===== 새로 추가 끝 =====
        private readonly HashSet<CombatEntity> tickHits = new HashSet<CombatEntity>(); // 이번 틱에 맞은 대상

        private Vector3 beamOrigin;    // [변경] 원통 시작 (입)
        private Vector3 beamDirection; // [변경] 원통 방향 (입 → 줄기 끝, 아래로 기운 방향)
        private float   beamLength;    // 원통 길이 (장애물에 막히면 거기까지)
        private float   fullLength;    // 새로 추가 : 막히지 않았을 때 길이 (반경을 이 길이 기준으로 넓힌다 → 막혀도 굵기는 같은 자리 그대로)
        private float   tickTimer;
        private float   stopTimer;
        private bool    isStopped;
        private readonly List<Vector3> burnDirections = new List<Vector3>(); // 새로 추가 : 이번 브레스에서 태운 방향들 (수평)
        private readonly List<float>   burnTimes      = new List<float>();   // 새로 추가 : 그 방향을 태운 시각 (burnClock 기준)
        private float   burnClock;     // 새로 추가 : 브레스가 켜지고 지난 시간
        private bool    isHitPointBurn; // 새로 추가 : 켜면 줄기 아래 전부 대신 닿은 자리만 탄다 (공중 브레스)
        // 새로 추가 : 부채꼴 범위의 줄기 모양 높이 범위 (그 안 바닥만 탄다). SetBurnBand로 정한다
        private bool    hasBurnBand;
        private Vector3 burnBandOrigin;     // 부채꼴 꼭짓점
        private float   burnBandRadius;     // 부채꼴 반경
        private float   burnBandMouth;      // 꼭짓점 → 입 수평 거리
        private float   burnBandStartY;
        private float   burnBandStartHalf;
        private float   burnBandEndY;
        private float   burnBandEndHalf;
        private Vector2 burnBandTilt;       // 새로 추가 : 보스가 선 경사 기울기

        public float BeamStartRadius => beamStartRadius; // 새로 추가 : 줄기 원뿔 시작 반경 (부채꼴 높이 범위)
        public float BeamEndRadius   => beamEndRadius;   // 새로 추가 : 줄기 원뿔 끝 반경
        private bool    hasHitBurned;   // 새로 추가 : 닿은 자리 탄 자국을 남긴 적이 있는지
        private Vector3 lastBurnPoint;  // 새로 추가 : 마지막 닿은 자리 탄 자국
        private float   lastBurnTime;   // 새로 추가 : 그 시각 (burnClock 기준)

        #region UnityMethod

        protected override void Awake()
        {
            base.Awake();
            particles = GetComponentsInChildren<ParticleSystem>(true);

            // 새로 추가 : 불꽃도 판정처럼 장애물에서 막혀 퍼지게 (프리팹은 지형만 충돌로 만들어져 있음)
            for (int i = 0; i < particles.Length; i++)
            {
                ParticleSystem.CollisionModule collision = particles[i].collision;
                collision.collidesWith = blockMask;
                AddStreamParticle(particles[i]); // 새로 추가
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            for (int i = 0; i < particles.Length; i++)
            {
                particles[i].Clear(true);
                particles[i].Play(true);
            }
        }

        private void Update()
        {
            float deltaTime = WorldClock.Instance.DeltaTime;

            if (isStopped)
            {
                stopTimer += deltaTime;
                if (stopTimer >= fadeOutTime) ReturnToPool();
                return;
            }

            burnClock += deltaTime; // 새로 추가

            tickTimer -= deltaTime;
            if (tickTimer > 0f) return;
            tickTimer = tickInterval;
            HitAlongBeam();
        }

        // 새로 추가 : 판정 원통 기즈모 (기본 HitUnit 기즈모는 한 점 기준이라 원통이 안 보인다)
        //  - 실행 중 판정이 켜져 있을 때만 : 원통 축(선) + 판정 구 + 막힌 지점(빨강)
        protected override void OnDrawGizmos()
        {
            if (Application.isPlaying == false || isStopped || beamLength <= 0f) return;

            Vector3 end = beamOrigin + beamDirection * beamLength;
            Gizmos.color = new Color(1f, 0.5f, 0f);
            Gizmos.DrawLine(beamOrigin, end);
            for (float along = 0f; along <= beamLength; along += sampleSpacing)
            {
                float radius = Mathf.Lerp(beamStartRadius, beamEndRadius, along / fullLength);
                Gizmos.DrawWireSphere(beamOrigin + beamDirection * along, radius);
            }

            if (beamLength < fullLength) // 장애물에 막힌 곳 · 막혀서 안 닿는 나머지 구간
            {
                Gizmos.color = Color.red;
                Gizmos.DrawSphere(end, 0.4f);
                Gizmos.DrawLine(end, beamOrigin + beamDirection * fullLength);
            }
        }

        #endregion

        #region 외부 설정

        public override void Launch(Vector3 from, Vector3 direction, int damage, CombatEntity owner)
        {
            base.Launch(from, direction, damage, owner);
            beamOrigin = from;
            beamDirection = direction;
            beamLength = 0f;
            fullLength = 0f;
            tickTimer = 0f; // 켜자마자 첫 판정
            stopTimer = 0f;
            isStopped = false;
            burnDirections.Clear(); // 새로 추가
            burnTimes.Clear();      // 새로 추가
            burnClock = 0f;         // 새로 추가
            isHitPointBurn = false; // 새로 추가 : 기본은 줄기 아래 전부 (지상 브레스)
            hasBurnBand = false; // 새로 추가 : 기본은 높이 제한 없음
            SetParticleBoost(particleReachRate, particleSpeedRate, particleEmissionRate); // 새로 추가 : 기본 거리 · 속도 · 뿜는 수 (지상 브레스) // [변경] 속도 · 뿜는 수 1 → 배율 칸
            hasHitBurned = false;   // 새로 추가
        }

        // [변경] 매 프레임 : 원통을 입(firePoint)에 붙이고 줄기 끝(endPoint)을 향하게. 지형 · 장애물에 닿으면 거기까지만
        public void SetBeam(Vector3 firePoint, Vector3 endPoint)
        {
            Vector3 toEnd = endPoint - firePoint;
            if (toEnd.sqrMagnitude < 0.0001f) return;

            beamOrigin = firePoint;
            beamDirection = toEnd.normalized;
            fullLength = toEnd.magnitude;
            beamLength = fullLength;
            // [변경] 줄기 끝보다 burnGroundCheck만큼 더 쏜다 : 판정 길이는 줄기 끝까지만, 닿은 자리(공중 브레스 불)는 그 너머 바닥까지 찾는다
            bool isTouching = Physics.Raycast(firePoint, beamDirection, out RaycastHit hit, fullLength + burnGroundCheck, blockMask, QueryTriggerInteraction.Ignore);
            if (isTouching) beamLength = Mathf.Min(hit.distance, fullLength);
            if (isStopped == false) // 새로 추가 : 지상 = 줄기 아래 땅 전부 · 공중 = 닿은 자리만
            {
                if (isHitPointBurn == false) TryBurnUnderBeam();
                else if (isTouching) TryBurnHitPoint(hit.point);
            }

            transform.position = firePoint;
            transform.rotation = Quaternion.LookRotation(beamDirection); // 파티클 정면(Z) = 원통 방향
            FitStreamToBeam(beamLength * currentReachRate + particleReachExtra); // 새로 추가 : 눈에 보이는 불길이 실제 줄기 끝까지 닿게 // [변경] × 이번 브레스 거리 배율

            // 새로 추가 : 착탄 이펙트를 줄기 끝(바닥 · 막힌 곳)으로. 회전은 월드 기준 똑바로 (연기가 위로 피어오르게)
            if (impactPoint != null)
                impactPoint.SetPositionAndRotation(firePoint + beamDirection * beamLength, Quaternion.identity);
        }

        // 새로 추가 : 이번 브레스는 부채꼴 범위의 줄기 모양 높이 범위 안 바닥만 태운다 (Launch 뒤에 부른다. 값은 SectorRangeIndicator.SetBeamBand와 같다)
        public void SetBurnBand(Vector3 origin, float radius, float mouthDistance, float startY, float startHalf, float endY, float endHalf, Vector2 tilt)
        {
            burnBandTilt = tilt; // 새로 추가
            hasBurnBand = true;
            burnBandOrigin = origin;
            burnBandRadius = radius;
            burnBandMouth = mouthDistance;
            burnBandStartY = startY;
            burnBandStartHalf = startHalf;
            burnBandEndY = endY;
            burnBandEndHalf = endHalf;
        }

        // 새로 추가 : 이번 브레스는 닿은 자리만 태운다 (공중 브레스. Launch 뒤에 부른다)
        public void UseHitPointBurn()
        {
            isHitPointBurn = true;
        }

        // 새로 추가 : 이번 브레스의 파티클 거리 · 속도 배율 (공중 브레스는 길고 빠르게. Launch 뒤에 부른다)
        //  거리 = 줄기 길이 × reachRate, 속도 = 프리팹 속도 × speedRate (수명은 FitStreamToBeam이 거리에 맞춰 줄인다)
        //  [변경] emissionRate : 초당 뿜는 수 배율 (빨라지면 파티클 사이가 벌어져 성겨 보이므로 그만큼 늘린다)
        public void SetParticleBoost(float reachRate, float speedRate, float emissionRate)
        {
            currentReachRate = reachRate;
            currentSpeedRate = Mathf.Max(speedRate, 0.01f);
            for (int i = 0; i < streamParticles.Count; i++)
            {
                ParticleSystem.MainModule main = streamParticles[i].main;
                main.startSpeed = new ParticleSystem.MinMaxCurve(streamSpeeds[i].x * currentSpeedRate, streamSpeeds[i].y * currentSpeedRate);
                ParticleSystem.EmissionModule emission = streamParticles[i].emission; // 새로 추가
                emission.rateOverTimeMultiplier = streamRates[i] * emissionRate;
            }
        }

        // 새로 추가 : 불꽃을 지우고 처음부터 다시 (방향 · 배율을 다 넣은 뒤 부른다 → 처음 불꽃부터 바른 방향으로)
        public void RestartParticles()
        {
            for (int i = 0; i < particles.Length; i++)
            {
                particles[i].Clear(true);
                particles[i].Play(true);
            }
        }

        // 불꽃 뿜기 멈춤 → 남은 불꽃이 사라지면 풀로 (판정도 멈춘다)
        public void Stop()
        {
            if (isStopped || gameObject.activeSelf == false) return;
            isStopped = true;
            stopTimer = 0f;
            for (int i = 0; i < particles.Length; i++)
                particles[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        #endregion

        #region 내부 설정

        // ===== 새로 추가 : 줄기 파티클 길이 맞추기 =====
        // 앞으로 날아가는 파티클(모양 켜짐 · 속도 있음)만 모아 프리팹 수명과 최대 거리를 기억한다 (속도가 상수 · 두 상수일 때만)
        private void AddStreamParticle(ParticleSystem particle)
        {
            ParticleSystem.MainModule main = particle.main;
            if (particle.shape.enabled == false) return;
            if (TryGetRange(main.startSpeed, out Vector2 speed) == false) return;
            if (TryGetRange(main.startLifetime, out Vector2 life) == false) return;

            float averageSpeed = (speed.x + speed.y) * 0.5f;
            if (averageSpeed < 1f || life.y <= 0f) return; // 제자리 파티클 (착탄 연기 등)

            streamParticles.Add(particle);
            streamLifetimes.Add(life);
            streamReach.Add(averageSpeed * life.y);
            streamSpeeds.Add(speed);
            streamRates.Add(particle.emission.rateOverTimeMultiplier); // 새로 추가
        }

        // 가장 멀리 가는 파티클이 줄기 끝(length)에 닿도록 수명을 같은 비율로 줄이거나 늘린다 (속도 · 최소 / 최대 비율은 그대로)
        //  새로 뿜는 파티클부터 적용된다 → 고개를 돌려 길이가 바뀌어도 자연스럽게 따라간다
        private void FitStreamToBeam(float length)
        {
            for (int i = 0; i < streamParticles.Count; i++)
            {
                float rate = length / (streamReach[i] * currentSpeedRate); // [변경] 빨라진 만큼 수명을 줄인다
                ParticleSystem.MainModule main = streamParticles[i].main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(streamLifetimes[i].x * rate, streamLifetimes[i].y * rate);
            }
        }

        private static bool TryGetRange(ParticleSystem.MinMaxCurve curve, out Vector2 range)
        {
            if (curve.mode == ParticleSystemCurveMode.Constant) { range = new Vector2(curve.constant, curve.constant); return true; }
            if (curve.mode == ParticleSystemCurveMode.TwoConstants) { range = new Vector2(curve.constantMin, curve.constantMax); return true; }
            range = Vector2.zero;
            return false;
        }
        // ===== 새로 추가 끝 =====

        // 새로 추가 : 닿은 자리에 원 탄 자국 (처음 · 자리가 burnSpacing 이상 움직였을 때 · 같은 자리에 burnRepeatTime 이상 닿고 있을 때)
        private void TryBurnHitPoint(Vector3 point)
        {
            if (burnScarPrefab == null) return;
            if (hasHitBurned && Vector3.Distance(point, lastBurnPoint) < burnSpacing && burnClock - lastBurnTime < burnRepeatTime) return;

            BossBurnScar.SpawnCircle(burnScarPrefab, point, burnRadius);
            hasHitBurned = true;
            lastBurnPoint = point;
            lastBurnTime = burnClock;
        }

        // 새로 추가 : 줄기 아래 땅에 직선 탄 자국 (입 바로 아래 → 줄기 끝 · 막힌 곳, 폭 = 줄기 평균 굵기)
        //  지금 방향 근처(burnAngleStep 절반 안)를 최근(burnRepeatTime 안)에 태웠으면 생략 → 고개를 돌린 만큼만 새로 탄다
        private void TryBurnUnderBeam()
        {
            if (burnScarPrefab == null) return;

            Vector3 end = beamOrigin + beamDirection * beamLength;
            Vector3 flat = end - beamOrigin;
            flat.y = 0f;
            float length = flat.magnitude;
            if (length < 0.5f) return; // 거의 바로 아래로 뿜는 중
            Vector3 direction = flat / length;

            for (int i = 0; i < burnDirections.Count; i++)
            {
                if (burnClock - burnTimes[i] >= burnRepeatTime) continue; // 오래돼서 식는 중
                if (Vector3.Angle(burnDirections[i], direction) < burnAngleStep * 0.5f) return; // 이미 타고 있다
            }

            Vector3 start = new Vector3(beamOrigin.x, end.y, beamOrigin.z); // 입 바로 아래 (높이는 줄기 끝 바닥. 경사는 탄 자국이 직접 잰다)
            float width = beamStartRadius + beamEndRadius; // 시작 · 끝 반경의 평균 × 2
            BossBurnScar lineScar = BossBurnScar.SpawnLine(burnScarPrefab, start, direction, length, width, burnSpreadTime, burnDensity);
            if (lineScar != null && hasBurnBand) // 새로 추가 : 직선 시작 · 끝 자리의 높이 범위 안 바닥만 (그 사이는 이어진다)
            {
                Vector2 startOffset = new Vector2(start.x - burnBandOrigin.x, start.z - burnBandOrigin.z);      // [변경] 거리 → 꼭짓점 기준 오프셋 (기울기)
                Vector2 endOffset = startOffset + new Vector2(direction.x, direction.z) * length;
                SectorRangeIndicator.GetBandAt(startOffset, burnBandRadius, burnBandMouth, burnBandStartY, burnBandStartHalf, burnBandEndY, burnBandEndHalf, burnBandTilt, out float startMin, out float startMax);
                SectorRangeIndicator.GetBandAt(endOffset, burnBandRadius, burnBandMouth, burnBandStartY, burnBandStartHalf, burnBandEndY, burnBandEndHalf, burnBandTilt, out float endMin, out float endMax);
                lineScar.LimitHeight(startMin, startMax, endMin, endMax);
            }

            burnDirections.Add(direction);
            burnTimes.Add(burnClock);
        }

        // [변경] 원통 축을 따라 구를 놓아 닿은 플레이어를 한 번씩 때린다 (브레스는 보스만 쓴다 → 대상 = 플레이어)
        private void HitAlongBeam()
        {
            if (beamLength <= 0f) return;
            tickHits.Clear();

            IReadOnlyList<Player> players = PlayerRegistry.All;
            for (float along = 0f; along <= beamLength; along += sampleSpacing)
            {
                Vector3 point = beamOrigin + beamDirection * along;
                float radius = Mathf.Lerp(beamStartRadius, beamEndRadius, along / fullLength);

                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player.Stat.IsDead || tickHits.Contains(player)) continue;
                    if (player.IsHitBy(point, radius, HitShape.Sphere, 0f) == false) continue; // [변경] 기둥 → 구 (원통 축을 따라)

                    tickHits.Add(player);
                    Hit(player);
                }
            }
        }

        #endregion
    }
}
