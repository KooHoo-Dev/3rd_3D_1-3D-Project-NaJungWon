// ===== 새로 추가 : 파일 전체 (화염구 패턴) =====
using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 화염구 (지상 2번 패턴) : 제자리에 멈춰 정신 집중 → 몸 위 공중에 화염구를 하나씩 만들어 날린다 (입에서 쏘지 않음. 입은 브레스 전용)
    //  화염구 하나 : 몸 반경 안 · 몸 위 (minHeight ~ maxHeight) 랜덤 자리에 생겨남(DoTween)
    //             → 그 순간 대상 발밑(착탄 지점)에 범위표시 → 다 차면 그 지점으로 날아가 폭발
    //  - count개를 spawnInterval 간격으로 순서대로 (앞 화염구가 날아가는 동안 다음 화염구가 생긴다)
    //  - 착탄 지점은 화염구마다 그 순간의 대상 위치 → 움직이는 플레이어를 따라가며 떨어진다
    //  - 좁은 골목에 숨었을 때 쓰는 원거리 패턴 → blockedWeightRate를 크게 (위에서 떨어지므로 골목 안까지 들어간다)
    //  - 판정 : Hit_BossFireball (BossFireballHit) → 착탄 때 Hit_BossFireballExplode (SummonHit) → 모두 HitUnit
    //  - 끊기면(경직 · 페이즈 전환) 아직 안 날아간 화염구는 사라지고, 날아가는 중인 것은 그대로 떨어진다
    //  - [변경] 발악 때는 멈추지 않는다 : 화염구 생성 → 발사를 뒤에서 따로 돌리고 패턴은 바로 끝 (그동안 이동 · 브레스 · 돌진 · 점프 등이 나온다)
    public class BossFireballState : BossPatternState
    {
        [Header("정신 집중 (애니메이션)")]
        [SerializeField] private string focusAnim = "Idle"; // 집중하는 동안 틀 애니메이터 상태 이름 (임시 : 대기)
        [SerializeField] private float  fadeTime  = 0.2f;
        [SerializeField] private float  turnSharpness = 6f;   // 새로 추가 : 시작할 때 대상 쪽으로 몸을 돌리는 빠르기 (급강하 조준과 같은 값)
        [SerializeField] private float  maxTurnTime   = 1f;   // 새로 추가 : 돌리는 최대 시간 (다 못 돌아도 이 시간이 지나면 쏘기 시작)

        [Header("화염구 생성")]
        [SerializeField] private int   count         = 5;    // 화염구 수
        [SerializeField] private int   rageCount     = 10;   // 발악 때 화염구 수 // [변경] 7 → 10
        [SerializeField] private float spawnInterval = 0.6f; // 화염구 사이 간격 (게임 시간 초)
        [SerializeField] private float minHeight     = 6f;   // 몸 위 생성 높이 (최소 ~ 최대 사이 랜덤)
        [SerializeField] private float maxHeight     = 9f;
        [SerializeField] private float warningTime   = 1.2f; // 생겨나서 착탄 지점 범위표시가 다 찰 때까지 (다 차면 날아간다)
        [SerializeField] private float endWaitLimit  = 5f;   // 마지막 화염구가 떨어질 때까지 기다리는 최대 시간 (안전장치)
        [SerializeField] private float groundOffset  = 0.01f; // 착탄 지점을 바닥에서 살짝 띄우기 (포격몹과 같음)

        // ===== 새로 추가 : 공중 (2페이즈) =====
        // 공중에서는 선회(Orbit)를 계속하면서 땅보다 많이 · 빠르게 생성 → 발사 ([변경] 제자리 → 선회)
        [Header("공중 (날고 있을 때)")]
        [SerializeField] private int    airCount           = 9;    // 공중 화염구 수
        [SerializeField] private float  airSpawnInterval   = 0.3f; // 공중 화염구 사이 간격 (땅 0.6의 2배 빠르게)
        [SerializeField] private float  airWarningTime     = 0.8f; // 공중 생성 → 발사까지 (범위표시가 더 빨리 찬다)
        // ===== 새로 추가 끝 =====

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit fireballPrefab;    // Hit_BossFireball (BossFireballHit)
        [SerializeField] private float   damageRate = 1.2f; // 표의 Damage × 이 값 (폭발 범위가 이 데미지를 그대로 받는다)

        private readonly List<BossFireballHit> fireballs = new List<BossFireballHit>(); // 이번 패턴에 만든 화염구

        // ===== 새로 추가 : 발악 화염구 (패턴과 따로 도는 생성 → 발사) =====
        private CancellationTokenSource rageCts;                                             // 돌고 있으면 null 아님
        private readonly List<BossFireballHit> rageFireballs = new List<BossFireballHit>(); // 발악 때 만든 화염구 (패턴 Exit가 건드리지 않게 따로)

        // 발악 화염구가 아직 돌고 있으면 다시 뽑지 않는다 (겹쳐서 두 줄로 쏘지 않게)
        public override bool CanPick() => rageCts == null;

        private void OnDisable()
        {
            StopRageBarrage(); // 보스가 꺼지거나 사라지면 같이 멈춘다
        }
        // ===== 새로 추가 끝 =====

        public override void Enter()
        {
            if (IsRage && Controller.IsFlying == false) return; // [변경] 발악 : 멈추지도, 몸을 고정하지도 않는다
            Controller.IsManualRotation = true; // [변경] 몸 방향은 이 패턴이 정한다 (시작할 때 대상 쪽으로 돌린 뒤 고정)
            Controller.StopMove();
            fireballs.Clear();
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            // [변경] 날고 있으면 공중 값 사용
            bool isAir = Controller.IsFlying;

            // [변경] 발악 : 생성 → 발사는 뒤에서 따로 돌리고 바로 Idle로 (이동 · 다른 패턴이 이어서 나온다)
            if (IsRage && isAir == false)
            {
                StartRageBarrage();
                return typeof(BossIdleState);
            }
            // [변경] 공중은 선회하며 쏘므로 집중 애니 · 대상 쪽 돌기 없음 (선회 중 Fly 애니는 이동 애니가 알아서 튼다)
            if (isAir == false)
            {
                await Controller.PlayAnimAsync(Animator.StringToHash(focusAnim), fadeTime, token);
                await TurnToTargetAsync(token); // 새로 추가 : 대상 쪽으로 돌린 다음 쏘기 시작 (쏘는 동안은 안 돈다)
            }

            int   total    = isAir ? airCount : (IsRage ? rageCount : count); // [변경] 발악 때는 날지 않으므로 공중 발악 수 삭제
            float interval = (isAir ? airSpawnInterval : spawnInterval) / PatternSpeed; // [변경] 발악 때 빨라진다
            float warning  = (isAir ? airWarningTime : warningTime) / PatternSpeed;
            for (int i = 0; i < total; i++)
            {
                BossFireballHit fireball = SpawnFireball(warning); // [변경] 만든 화염구를 돌려받아 목록에
                if (fireball != null) fireballs.Add(fireball);
                if (i < total - 1) await WaitAsync(interval, isAir, token); // [변경] 공중이면 기다리는 동안 선회
            }

            // 마지막 화염구까지 다 떨어질 때까지 집중 유지
            float waited = 0f;
            while (waited < endWaitLimit && HasFlyingFireball())
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
                if (isAir) Controller.Orbit(WorldClock.Instance.DeltaTime); // [변경] 공중이면 마지막 화염구가 떨어질 때까지 선회
            }
            return typeof(BossIdleState);
        }

        public override void Exit()
        {
            // 끊겼으면 아직 안 날아간 화염구는 없앤다 (정상 종료면 이미 다 떨어져서 아무것도 안 함)
            CancelUnlaunched(fireballs); // [변경] 발악 화염구와 같이 쓰려고 함수로
            fireballs.Clear();
            Controller.EndManualRotation();
        }

        // ===== 새로 추가 : 발악 화염구 =====
        private void StartRageBarrage()
        {
            StopRageBarrage();
            rageCts = new CancellationTokenSource();
            RageBarrageAsync(rageCts.Token).Forget();
        }

        // rageCount개를 spawnInterval 간격으로 (보스가 움직이면 생성 자리도 따라 움직인다)
        private async UniTaskVoid RageBarrageAsync(CancellationToken token)
        {
            rageFireballs.Clear();
            float interval = spawnInterval / PatternSpeed;
            float warning  = warningTime / PatternSpeed;
            try
            {
                for (int i = 0; i < rageCount; i++)
                {
                    if (IsBossDead()) break; // 죽으면 그만

                    BossFireballHit fireball = SpawnFireball(warning);
                    if (fireball != null) rageFireballs.Add(fireball);
                    if (i < rageCount - 1) await Controller.WaitSecondsAsync(interval, token);
                }
            }
            catch (OperationCanceledException)
            {
                return; // StopRageBarrage가 이미 정리했다
            }

            if (IsBossDead()) CancelUnlaunched(rageFireballs); // 죽었으면 아직 안 날아간 화염구는 없앤다
            rageFireballs.Clear();
            rageCts?.Dispose();
            rageCts = null; // 다 만들었으면 다시 뽑힐 수 있다 (날아가는 중인 것은 그대로 떨어진다)
        }

        // 도중에 멈추기 : 아직 안 날아간 화염구는 없앤다
        private void StopRageBarrage()
        {
            if (rageCts == null) return;
            rageCts.Cancel();
            rageCts.Dispose();
            rageCts = null;
            CancelUnlaunched(rageFireballs);
            rageFireballs.Clear();
        }

        private bool IsBossDead() => Controller.Boss != null && Controller.Boss.BaseStat.IsDead;

        private static void CancelUnlaunched(List<BossFireballHit> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                BossFireballHit fireball = list[i];
                if (fireball != null && fireball.gameObject.activeSelf && fireball.IsLaunched == false) fireball.Cancel();
            }
        }
        // ===== 새로 추가 끝 =====

        // ===== 새로 추가 : 화염구 사이 기다리기 (공중이면 그동안 선회) =====
        private async UniTask WaitAsync(float seconds, bool isAir, CancellationToken token)
        {
            if (isAir == false)
            {
                await Controller.WaitSecondsAsync(seconds, token);
                return;
            }

            float waited = 0f;
            while (waited < seconds)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                float deltaTime = WorldClock.Instance.DeltaTime;
                waited += deltaTime;
                Controller.Orbit(deltaTime);
            }
        }
        // ===== 새로 추가 끝 =====

        // ===== 새로 추가 : 시작할 때 몸을 대상 쪽으로 돌린다 (거의 다 돌았거나 maxTurnTime이 지나면 끝. 땅 · 공중 공통) =====
        private async UniTask TurnToTargetAsync(CancellationToken token)
        {
            Transform body = Controller.transform;
            float turned = 0f;
            while (turned < maxTurnTime)
            {
                Vector3 toTarget = Controller.GetTargetDirection();
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude < 0.01f) return;

                Quaternion look = Quaternion.LookRotation(toTarget);
                if (Quaternion.Angle(body.rotation, look) < 3f) return; // 거의 다 돌았다

                float deltaTime = WorldClock.Instance.DeltaTime;
                turned += deltaTime;
                body.rotation = Quaternion.Slerp(body.rotation, look, 1f - Mathf.Exp(-turnSharpness * deltaTime));
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }
        }
        // ===== 새로 추가 끝 =====

        // 몸 위 랜덤 자리에 화염구 하나 → 지금 대상 발밑을 착탄 지점으로
        private BossFireballHit SpawnFireball(float warning) // [변경] 범위표시 시간을 받음 (땅 / 공중) · 만든 화염구를 돌려준다 (목록은 부른 쪽이)
        {
            CombatEntity target = Controller.Target;
            if (target == null) return null;

            Vector2 circle = UnityEngine.Random.insideUnitCircle * Controller.BodyRadius;
            Vector3 spawnPoint = Controller.transform.position
                                 + new Vector3(circle.x, UnityEngine.Random.Range(minHeight, maxHeight), circle.y);

            Vector3 landPoint = target.transform.position;
            landPoint.y = Controller.GetStandHeight(landPoint) + groundOffset; // 그 칸의 밟는 높이 (바위 위면 그 위)

            BossFireballHit fireball = Controller.SpawnHit(fireballPrefab, spawnPoint, landPoint - spawnPoint, damageRate) as BossFireballHit;
            if (fireball == null) return null;

            fireball.Begin(landPoint, warning); // [변경]
            return fireball;
        }

        // 아직 풀로 안 돌아간(= 안 떨어진) 화염구가 있는지
        private bool HasFlyingFireball()
        {
            for (int i = 0; i < fireballs.Count; i++)
                if (fireballs[i] != null && fireballs[i].gameObject.activeSelf) return true;
            return false;
        }

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 화염구 프리팹 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            fireballPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossFireball.prefab");
        }
#endif
    }
}
