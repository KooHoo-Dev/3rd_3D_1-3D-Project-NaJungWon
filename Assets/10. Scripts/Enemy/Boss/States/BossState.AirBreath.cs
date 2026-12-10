// ===== 새로 추가 : 파일 전체 (공중 브레스 : 일직선 화염 비행) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 공중 브레스 (공중 패턴) : 지상 돌진의 ① 직선 돌진처럼 길을 먼저 긋고 → 그 위를 브레스를 뿜으며 빠르게 날아간다
    //  1. 정지 비행 : 선회를 멈추고 제자리에서 대상 쪽으로 몸을 돌린다
    //  2. 예고     : 방향을 고정하고 보스 아래 바닥부터 (대상 거리 + overshoot)까지 직선 범위를 그린다 (차오름)
    //  3. 화염 비행 : 다 차면 그 선 위를 strafeSpeed로 날며 바로 앞 바닥에 브레스를 뿜는다 (방향은 고정, 대상을 따라 꺾지 않음)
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
        [SerializeField] private float beamAhead   = 5f;  // 브레스가 닿는 자리 = 보스 아래 바닥에서 이만큼 앞

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit breathPrefab;      // Hit_BossBreath (BossBreathHit)
        [SerializeField] private float   damageRate = 0.3f; // 판정 한 틱의 데미지 = 표의 Damage × 이 값

        private BossBreathHit breathHit;
        private Vector3 lineStart;     // 선 시작 (예고 순간 보스 아래 바닥)
        private Vector3 lineDirection; // 선 방향 (수평)
        private float   lineLength;
        private float   moved;         // 선을 따라 날아간 거리
        private float   lineMinY;      // [변경] 선 위 최저 / 최고 밟는 높이 (방향을 고정할 때 한 번만 잰다)
        private float   lineMaxY;

        // 대상이 maxTargetDistance 안일 때만 후보에 든다
        public override bool CanPick() => Controller.Target != null && Controller.GetTargetDistance() <= maxTargetDistance;

        public override void Initialize(BossController controller)
        {
            base.Initialize(controller);

            // 범위표시는 프리팹 에셋을 연결하면 내 자식으로 하나 만든다
            if (lineWarning != null && lineWarning.gameObject.scene.IsValid() == false)
                lineWarning = Instantiate(lineWarning, transform);
            if (lineWarning != null) lineWarning.SetVisible(false);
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

            waited = 0f;
            while (waited < warningTime)
            {
                ShowLine(waited / warningTime);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }
            ShowLine(1f); // 날아가는 동안 다 찬 채로 둔다

            // 3. 화염 비행 : 선 위를 빠르게 날며 바로 앞 바닥에 브레스
            Controller.SetUnstoppable(true);
            Controller.IsAttacking = true; // 새로 추가 : 범위표시가 다 찼다 → 화염 비행 동안은 경직으로 안 끊김
            Controller.PatternMoveSpeed = strafeSpeed; // 높이 맞추기도 이 속도에 맞춰 빨라진다 (언덕 위를 지날 때)
            Controller.PlayAnim(Animator.StringToHash(strafeAnim), fadeTime);
            breathHit = Controller.SpawnHit(breathPrefab, GetFirePoint(), lineDirection, damageRate) as BossBreathHit;

            moved = 0f;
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
            EndStrafe();
            Controller.EndManualRotation();
        }

        // 애니메이션이 자세를 정한 뒤 : 입 위치에서 바로 앞 바닥으로 불꽃 · 판정을 맞춘다
        private void LateUpdate()
        {
            if (breathHit == null) return;

            float along = Mathf.Min(moved + beamAhead, lineLength); // 선 끝을 넘어가지 않게
            Vector3 groundPoint = lineStart + lineDirection * along;
            groundPoint.y = Controller.GetStandHeight(groundPoint);
            breathHit.SetBeam(GetFirePoint(), groundPoint);
        }

        #region 내부 설정

        private void EndStrafe()
        {
            if (breathHit != null) breathHit.Stop(); // 남은 불꽃이 사라지면 스스로 풀로
            breathHit = null;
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
