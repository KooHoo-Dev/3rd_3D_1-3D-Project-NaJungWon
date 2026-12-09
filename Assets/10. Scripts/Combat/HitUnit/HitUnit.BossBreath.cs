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

        private ParticleSystem[] particles;
        private readonly HashSet<CombatEntity> tickHits = new HashSet<CombatEntity>(); // 이번 틱에 맞은 대상

        private Vector3 beamOrigin;    // [변경] 원통 시작 (입)
        private Vector3 beamDirection; // [변경] 원통 방향 (입 → 줄기 끝, 아래로 기운 방향)
        private float   beamLength;    // 원통 길이 (장애물에 막히면 거기까지)
        private float   fullLength;    // 새로 추가 : 막히지 않았을 때 길이 (반경을 이 길이 기준으로 넓힌다 → 막혀도 굵기는 같은 자리 그대로)
        private float   tickTimer;
        private float   stopTimer;
        private bool    isStopped;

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
            if (Physics.Raycast(firePoint, beamDirection, out RaycastHit hit, fullLength, blockMask, QueryTriggerInteraction.Ignore))
                beamLength = hit.distance;

            transform.position = firePoint;
            transform.rotation = Quaternion.LookRotation(beamDirection); // 파티클 정면(Z) = 원통 방향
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
