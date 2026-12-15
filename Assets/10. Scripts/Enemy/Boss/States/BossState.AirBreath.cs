using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 공중 브레스 (공중 패턴) : 지상 돌진의 ① 직선 돌진처럼 길을 먼저 긋고 → 그 위를 브레스를 뿜으며 빠르게 날아간다
    //  1. 정지 비행 : 선회를 멈추고 제자리에서 대상 쪽으로 몸을 돌린다
    //  2. 예고     : 방향을 고정하고 보스 아래 바닥부터 (대상 거리 + overshoot)까지 직선 범위를 그린다 (차오름)
    //               [변경] 차오르는 동안 뒤 + 위 대각선으로 물러난다 (입 앞 대각선 브레스가 선 시작에 닿는 자리까지)
    //  3. 화염 비행 : 다 차면 앞으로 날며 입 앞 대각선 아래로 브레스를 뿜는다. 닿는 자리가 선 시작 → 끝으로 (방향은 고정, 대상을 따라 꺾지 않음)
    //               [변경] 높이 잠금을 풀어 비행 높이로 내려오며 날아간다 (뒤 · 위로 물러났다가 덮치듯)
    //               [변경] 불은 브레스가 닿는 자리만 탄다 (지상 브레스는 줄기 아래 전부)
    //  4. 끝      : 선 끝에서 불을 끄고 Idle (다시 선회)
    //  - 불꽃 · 판정 : 지상 브레스와 같은 Hit_BossBreath (입 → 바닥 원통, 장애물에 막힘)
    //  - 범위표시 : 돌진과 같은 DashRangeIndicator
    //  - 공중이라 길 막힘(벽 · 바위) 검사는 하지 않는다. 높이는 비행 높이 맞추기(바닥 + flyHeight)가 따라간다
    //  - 인스펙터에서 Phases = Air 로 둘 것
    public class BossAirBreathState : BossPatternState
    {
        [Header("애니메이션")]
        [SerializeField] private string hoverAnim  = "FlyStationary"; // 노리기 · 예고 동안
        [SerializeField] private string strafeAnim = "Glide";         // 화염 비행 (날개 펴고 활공)
        [SerializeField] private float  fadeTime   = 0.2f;

        [Header("1. 노리기")]
        [SerializeField] private float aimTime = 0.8f; // 제자리에서 대상 쪽으로 몸을 돌리는 시간

        [Header("2. 직선 범위")]
        [SerializeField] private float warningTime       = 1.2f; // 범위표시가 다 찰 때까지
        [SerializeField] private float overshoot         = 8f;   // 대상을 지나 이만큼 더 (돌진 추가 범위)
        [SerializeField] private float maxLength         = 40f;  // 선 최대 길이
        [SerializeField] private float width             = 7f;   // 범위 폭 (브레스 판정 끝 굵기 × 2 정도)
        [SerializeField] private float maxTargetDistance = 30f;  // 대상이 이 거리 안일 때만 이 패턴을 쓴다
        [SerializeField] private DashRangeIndicator lineWarning; // Prefab/RangeIndicator/DashRangeIndicator

        [Header("3. 화염 비행")]
        [SerializeField] private float strafeSpeed = 20f; // 나는 속도
        [SerializeField] private float particleReachRate = 3.5f; // 새로 추가 : 공중 브레스 파티클 거리 배율 (줄기 길이 × 이 값. 지상 브레스는 Hit_BossBreath 값) // [변경] 3 → 3.5
        [SerializeField] private float particleSpeedRate = 3.5f; // 새로 추가 : 공중 브레스 파티클 속도 배율 // [변경] 3 → 3.5
        [SerializeField] private float particleEmissionRate = 3.5f; // 새로 추가 : 공중 브레스 초당 뿜는 수 배율 (빨라진 만큼 늘려야 불길이 성기지 않다)
        [SerializeField] private float beamAhead   = 8f;  // [변경] 브레스가 닿는 자리 = 입 바로 아래 바닥에서 이만큼 앞 (클수록 비스듬히. 보스 아래 기준 5 → 입 아래 기준 8)

        // ===== 새로 추가 : 예고 동안 물러나기 =====
        [Header("2-1. 물러나기 (예고 동안)")]
        [SerializeField] private float retreatHeight = 3f; // 물러나며 이만큼 위로 (뒤로는 입 앞 대각선이 선 시작에 닿는 자리까지 자동)
        [SerializeField] [Range(0.1f, 1f)] private float retreatTimeRate = 0.7f; // 예고 시간 중 물러나는 데 쓰는 비율 (나머지는 그 자리에서 정지 비행)
        // ===== 새로 추가 끝 =====

        // ===== 새로 추가 : 입 벌리기 (공중 애니에는 입 벌림이 없어서 턱 뼈를 직접 돌린다) =====
        [Header("입 벌리기")]
        [SerializeField] private string jawBoneName  = "VolcanoDragon_ Ponytail1"; // 턱 뼈 (이 모델은 Ponytail1이 턱. 자식이 혀)
        [SerializeField] private float  jawOpenAngle = -25f;  // 벌리는 각도 (턱 뼈 Z축, 도). 반대로 닫히면 부호를 바꾼다
        [SerializeField] private float  jawOpenTime  = 0.15f; // 벌어지고 닫히는 시간
        // ===== 새로 추가 끝 =====

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit breathPrefab;      // Hit_BossBreath (BossBreathHit)
        [SerializeField] private float   damageRate = 1.12f; // [변경] 0.3 → 1.12 (공격력 45 기준 한 틱 50. 한 번에 큰 피해 방지가 있어 연속으로는 안 맞는다) 판정 한 틱의 데미지 = 표의 Damage × 이 값

        private BossBreathHit breathHit;
        private Vector3 lineStart;     // 선 시작 (예고 순간 보스 아래 바닥)
        private Vector3 lineDirection; // 선 방향 (수평)
        private float   lineLength;
        private float   moved;         // 선을 따라 날아간 거리
        private float   lineMinY;      // [변경] 선 위 최저 / 최고 밟는 높이 (방향을 고정할 때 한 번만 잰다)
        private float   lineMaxY;
        private Transform jawBone;     // 새로 추가 : 턱 뼈
        private float     jawOpen;     // 새로 추가 : 0 닫힘 → 1 다 벌림
        private bool      isMouthOpen; // 새로 추가 : 입을 벌릴 차례인지 (불꽃보다 먼저 벌린다)

        // 대상이 maxTargetDistance 안일 때만 후보에 든다
        public override bool CanPick() => Controller.Target != null && Controller.GetTargetDistance() <= maxTargetDistance;

        public override void Initialize(BossController controller)
        {
            base.Initialize(controller);

            // 범위표시는 프리팹 에셋을 연결하면 내 자식으로 하나 만든다
            if (lineWarning != null && lineWarning.gameObject.scene.IsValid() == false)
                lineWarning = Instantiate(lineWarning, transform);
            if (lineWarning != null) lineWarning.SetVisible(false);

            // 새로 추가 : 턱 뼈 찾기
            foreach (Transform child in controller.GetComponentsInChildren<Transform>(true))
            {
                if (child.name != jawBoneName) continue;
                jawBone = child;
                break;
            }
            if (jawBone == null) Debug.LogWarning($"[BossAirBreathState] 턱 뼈를 찾지 못했습니다 : {jawBoneName}");
        }

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 몸 방향은 이 패턴이 정한다
            Controller.StopMove();              // 선회를 멈추고 제자리 정지 비행
            breathHit = null;
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            if (Controller.Target == null || Controller.IsFlying == false) return typeof(BossIdleState);

            Transform body = Controller.transform;

            // 1. 노리기 : 제자리에서 대상 쪽으로 몸을 돌린다
            Controller.PlayAnim(Animator.StringToHash(hoverAnim), fadeTime);
            float waited = 0f;
            while (waited < aimTime)
            {
                float deltaTime = WorldClock.Instance.DeltaTime;
                waited += deltaTime;

                Vector3 toTarget = Controller.GetTargetDirection();
                if (toTarget.sqrMagnitude > 0.01f)
                    body.rotation = Quaternion.Slerp(body.rotation, Quaternion.LookRotation(toTarget), 1f - Mathf.Exp(-6f * deltaTime));
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            // 2. 방향 고정 → 보스 아래 바닥부터 (대상 거리 + overshoot)까지 직선
            Vector3 flat = Controller.GetTargetDirection();
            if (flat.sqrMagnitude < 0.01f) flat = body.forward;
            flat.y = 0f;
            lineDirection = flat.normalized;
            lineLength = Mathf.Min(flat.magnitude + overshoot, maxLength);
            lineStart = body.position;
            lineStart.y = Controller.GetGroundHeightBelow();
            body.rotation = Quaternion.LookRotation(lineDirection);
            Controller.GetPathHeightRange(lineStart, lineDirection, lineLength, out lineMinY, out lineMaxY); // [변경] 한 번만

            // 새로 추가 : 물러날 자리 = 입 앞 대각선(입 아래 + beamAhead)이 선 시작에 닿는 자리 + 위로 retreatHeight
            float mouthAhead = Vector3.Dot(GetFirePoint() - body.position, lineDirection); // 입이 몸보다 앞에 있는 거리
            Vector3 retreatFrom = body.position;
            Vector3 retreatTo = body.position - lineDirection * (mouthAhead + beamAhead) + Vector3.up * retreatHeight;
            Controller.IsHeightLocked = true; // 물러나는 동안 높이는 이 패턴이 정한다

            waited = 0f;
            while (waited < warningTime)
            {
                ShowLine(waited / warningTime);
                float retreat = Mathf.Clamp01(waited / (warningTime * retreatTimeRate)); // 새로 추가
                body.position = Vector3.Lerp(retreatFrom, retreatTo, Mathf.SmoothStep(0f, 1f, retreat)); // 새로 추가 : 부드럽게 뒤 + 위로
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }
            body.position = retreatTo; // 새로 추가
            ShowLine(1f); // 날아가는 동안 다 찬 채로 둔다

            // 3. 화염 비행 : 선 위를 빠르게 날며 바로 앞 바닥에 브레스
            Controller.SetUnstoppable(true);
            Controller.IsAttacking = true; // 새로 추가 : 범위표시가 다 찼다 → 화염 비행 동안은 경직으로 안 끊김
            Controller.PlayAnim(Animator.StringToHash(strafeAnim), fadeTime);

            // [변경] 순서 고정 : ① 바닥 조준(활공 자세로 바뀔 때까지) → ② 입 벌림 → ③ 불꽃 재생 → ④ 출발
            //        (전에는 정면으로 불꽃을 켠 뒤 다음 프레임에 바닥으로 꺾어서, 처음 불꽃이 곧게 나가다 휘어 보였다)
            moved = 0f;
            isMouthOpen = true; // ① ~ ② : 자세가 바뀌는 동안 입을 벌린다
            waited = 0f;
            while (waited < fadeTime || jawOpen < 1f)
            {
                if (jawBone == null && waited >= fadeTime) break; // 턱 뼈가 없으면 자세만 기다린다
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }

            // ③ 불꽃 : 처음부터 바닥(선 시작)을 향해 만들고, 배율 · 줄기를 다 넣은 뒤 다시 재생
            Vector3 firePoint = GetFirePoint();
            breathHit = Controller.SpawnHit(breathPrefab, firePoint, GetBeamTarget() - firePoint, damageRate) as BossBreathHit;
            if (breathHit != null)
            {
                breathHit.UseHitPointBurn(); // 새로 추가 : 공중 브레스는 닿는 자리만 탄다
                breathHit.SetParticleBoost(particleReachRate, particleSpeedRate, particleEmissionRate); // 새로 추가 : 공중 브레스는 불길이 길고 빠르게
                breathHit.SetBeam(firePoint, GetBeamTarget());
                breathHit.RestartParticles(); // 새로 추가 : 바뀐 방향 · 수명 · 속도로 처음부터
            }

            // ④ 출발
            Controller.PatternMoveSpeed = strafeSpeed; // 높이 맞추기도 이 속도에 맞춰 빨라진다 (언덕 위를 지날 때)
            Controller.IsHeightLocked = false; // 새로 추가 : 날아가며 비행 높이로 내려온다 (덮치듯)

            while (moved < lineLength)
            {
                float step = Mathf.Min(strafeSpeed * WorldClock.Instance.DeltaTime, lineLength - moved);
                body.position += lineDirection * step;
                moved += step;
                ShowLine(1f); // [변경] 범위표시가 보스 자식이라 보스를 따라 움직이므로, 매 프레임 월드 자리에 다시 고정
                await UniTask.Yield(PlayerLoopTiming.Update, token);
            }

            // 4. 끝
            EndStrafe();
            Controller.IsAttacking = false; // 새로 추가
            return typeof(BossIdleState);
        }

        // 끝까지 갔을 때 / 중간에 끊겼을 때(경직 · 페이즈 전환) 모두 원래대로
        public override void Exit()
        {
            Controller.IsHeightLocked = false; // 새로 추가 : 물러나다 끊겨도 높이 맞추기를 되살린다
            EndStrafe();
            Controller.EndManualRotation();
        }

        // 애니메이션이 자세를 정한 뒤 : 입 위치에서 바로 앞 바닥으로 불꽃 · 판정을 맞춘다
        private void LateUpdate()
        {
            UpdateJaw(); // 새로 추가 : 뿜는 동안 입을 벌린다 (입 위치가 바뀌므로 불꽃보다 먼저)
            if (breathHit == null) return;

            breathHit.SetBeam(GetFirePoint(), GetBeamTarget()); // [변경] 닿는 자리 계산은 GetBeamTarget으로
        }

        #region 내부 설정

        // [변경] 닿는 자리 = 선 시작 + 날아간 거리 (물러난 만큼 입 앞 대각선이 선 시작부터 닿는다)
        private Vector3 GetBeamTarget()
        {
            float along = Mathf.Min(moved, lineLength);
            Vector3 groundPoint = lineStart + lineDirection * along;
            groundPoint.y = Controller.GetStandHeight(groundPoint);
            return groundPoint;
        }

        // 새로 추가 : 뿜는 동안 벌리고, 끝나면 닫는다. 애니메이션 자세 위에 턱 뼈를 Z축으로 더 돌린다 (매 프레임 애니가 덮어쓰므로 누적되지 않는다)
        private void UpdateJaw()
        {
            if (jawBone == null) return;
            float target = isMouthOpen ? 1f : 0f; // [변경] 불꽃보다 먼저 벌린다
            jawOpen = Mathf.MoveTowards(jawOpen, target, WorldClock.Instance.DeltaTime / Mathf.Max(jawOpenTime, 0.01f));
            if (jawOpen <= 0f) return;
            jawBone.localRotation *= Quaternion.Euler(0f, 0f, jawOpenAngle * Mathf.SmoothStep(0f, 1f, jawOpen));
        }

        private void EndStrafe()
        {
            if (breathHit != null) breathHit.Stop(); // 남은 불꽃이 사라지면 스스로 풀로
            breathHit = null;
            isMouthOpen = false; // 새로 추가 : 입을 닫는다
            if (lineWarning != null) lineWarning.SetVisible(false);
            Controller.PatternMoveSpeed = 0f;
            Controller.SetUnstoppable(false);
        }

        // 직선 범위표시 : 상자 높이 = 선 위 최저 ~ 최고 밟는 높이 (돌진과 같은 방식)
        //  [변경] 높이는 방향을 고정할 때 잰 값 (매 프레임 다시 놓기만)
        private void ShowLine(float fill)
        {
            if (lineWarning == null) return;
            lineWarning.Show(lineStart, lineDirection, lineLength, width, lineMinY, lineMaxY, fill);
        }

        // 입 위치 : 보스의 FirePivot. 없으면 몸 앞 아래
        private Vector3 GetFirePoint()
        {
            Transform firePivot = Controller.Boss != null ? Controller.Boss.FirePivot : null;
            if (firePivot != null) return firePivot.position;
            return Controller.transform.position + Controller.transform.forward * 4f;
        }

        #endregion

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 프리팹 · 범위표시 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            breathPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossBreath.prefab");
            lineWarning = UnityEditor.AssetDatabase.LoadAssetAtPath<DashRangeIndicator>("Assets/00. 3D Game/Prefab/RangeIndicator/DashRangeIndicator.prefab");
        }
#endif
    }
}
