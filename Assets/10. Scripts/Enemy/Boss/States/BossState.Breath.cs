// ===== 새로 추가 : 파일 전체 (브레스 패턴) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 브레스 (지상 1번 패턴) : 제자리에서 부채꼴 범위를 먼저 보여 주고 → 브레스 애니를 틀며 고개만 부채꼴 안을 왔다갔다 하며 불을 뿜는다
    //  - 패턴 내내 몸은 절대 이동 · 회전하지 않는다 (플레이어 쪽으로 고개를 따라 돌리지도 않음 → 부채꼴 밖으로 피하거나 고개가 지나간 뒤로 파고든다)
    //  - 부채꼴 : 패턴 시작 순간 보스 발밑 · 정면 기준 (range, angle). 범위표시 = SectorRangeIndicator (DTT Arc 구성)
    //  - 고개 : 애니메이션이 정한 자세 위에 목 · 머리 본(neckBones)을 수평으로 나눠 더 돌린다 (LateUpdate)
    //           가운데 → 한쪽 끝 → 가운데 → 반대쪽 끝 → 가운데 (sweepCount번 왕복의 절반씩. 처음 · 끝이 가운데라 튀지 않는다)
    //  - 불꽃 · 판정 : Hit_BossBreath (BossBreathHit). 입(FirePivot)에서 뿜고, 판정은 지금 고개 방향의 줄기
    //  - 좁은 골목에 숨었을 때 쓰는 원거리 패턴 → blockedWeightRate를 크게
    public class BossBreathState : BossPatternState
    {
        [Header("애니메이션")]
        [SerializeField] private string warningAnim = "Idle";           // 범위표시가 차오르는 동안 (임시 : 대기)
        [SerializeField] private string breathAnim  = "RoarSpreadFire"; // 브레스
        [SerializeField] private float  fadeTime    = 0.2f;
        [SerializeField] private float  breathStart = 0.2f;  // 브레스 애니 진행률 : 불 뿜기 시작
        [SerializeField] private float  breathEnd   = 0.85f; // 브레스 애니 진행률 : 불 뿜기 끝
        [SerializeField] private float  endTime     = 0.95f; // 브레스 애니 진행률 : 패턴 끝

        [Header("부채꼴 범위")]
        [SerializeField] private float range       = 18f;  // 반경 (보스 발밑부터)
        [SerializeField] private float angle       = 90f;  // 전체 각도 (도)
        [SerializeField] private float warningTime = 1.5f; // 범위표시가 다 찰 때까지 (다 차면 브레스 애니 시작)
        [SerializeField] private SectorRangeIndicator sectorWarning; // Prefab/RangeIndicator/SectorRangeIndicator
        [SerializeField] private float rageRange   = 24f;  // 새로 추가 : 발악 때 반경
        [SerializeField] private float rageAngle   = 140f; // 새로 추가 : 발악 때 전체 각도

        [Header("고개 돌리기")]
        [SerializeField] private Transform[] neckBones;     // 목 → 머리 순서 (돌릴 각도를 나눠 가진다). 비우면 고개는 안 돌고 판정 방향만 움직인다
        [SerializeField] private int sweepCount     = 2;    // 한쪽 끝까지 갔다 오는 횟수 (2 = 가운데 → 오른쪽 → 가운데 → 왼쪽 → 가운데)
        [SerializeField] private int rageSweepCount = 3;    // 발악 때

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit breathPrefab;      // Hit_BossBreath (BossBreathHit)
        [SerializeField] private float   damageRate = 0.3f; // 판정 한 틱의 데미지 = 표의 Damage × 이 값

        // 새로 추가 : 플레이어가 브레스 반경(range) 안에 있을 때만 후보에 든다 (밖이면 닿지도 않는 브레스를 쏘지 않게)
        public override bool CanPick() => Controller.Target != null && Controller.GetTargetDistance() <= Range; // [변경] range → Range (발악 때 넓어짐)

        // 새로 추가 : 지금 페이즈의 부채꼴 (발악 때 넓고 길다)
        private float Range => IsRage ? rageRange : range;
        private float Angle => IsRage ? rageAngle : angle;

        private Vector3 sectorOrigin;  // 부채꼴 꼭짓점 (패턴 시작 때 보스 발밑)
        private Vector3 sectorForward; // 부채꼴 가운데 방향 (패턴 시작 때 보스 정면)
        private BossBreathHit breathHit;
        private bool  isBreathing;     // 지금 불을 뿜는 중 (LateUpdate가 고개를 돌린다)
        private float headYaw;         // 지금 고개 각도 (가운데 0, 오른쪽 +)

        public override void Initialize(BossController controller)
        {
            base.Initialize(controller);

            // 범위표시는 프리팹 에셋을 연결하면 내 자식으로 하나 만든다
            if (sectorWarning != null && sectorWarning.gameObject.scene.IsValid() == false)
                sectorWarning = Instantiate(sectorWarning, transform);
            if (sectorWarning != null) sectorWarning.SetVisible(false);
        }

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 패턴 내내 몸을 돌리지 않는다
            Controller.StopMove();
            isBreathing = false;
            headYaw = 0f;
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            Transform body = Controller.transform;
            sectorOrigin = body.position;
            sectorForward = body.forward;
            sectorForward.y = 0f;
            sectorForward.Normalize();

            // 1. 범위표시가 차오른다 (제자리)
            Controller.PlayAnim(Animator.StringToHash(warningAnim), fadeTime);
            float waited = 0f;
            float warning = warningTime / PatternSpeed; // [변경] 발악 때 빨리 찬다
            while (waited < warning)
            {
                ShowSector(waited / warning);
                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }
            ShowSector(1f); // 브레스 동안 다 찬 채로 둔다
            Controller.IsAttacking = true; // 새로 추가 : 범위표시가 다 찼다 → 여기부터 공격 (경직으로 안 끊김)

            // 2. 브레스 애니 → breathStart ~ breathEnd 동안 고개를 왔다갔다 하며 불을 뿜는다
            int breathHash = Animator.StringToHash(breathAnim);
            await Controller.PlayAnimAsync(breathHash, fadeTime, token);

            int sweeps = IsRage ? rageSweepCount : sweepCount;
            waited = 0f;
            while (waited < 10f) // 안전장치 : 상태 이름이 틀렸을 때 영원히 기다리지 않게
            {
                float time = Controller.GetAnimTime(breathHash);
                if (time >= endTime) break;

                if (time >= breathStart && time < breathEnd)
                {
                    if (breathHit == null) StartBreath();
                    float progress = Mathf.InverseLerp(breathStart, breathEnd, time);
                    headYaw = Angle * 0.5f * Mathf.Sin(Mathf.PI * sweeps * progress); // 가운데에서 시작해 가운데에서 끝난다
                }
                else if (time >= breathEnd && breathHit != null)
                {
                    StopBreath();
                }

                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }

            StopBreath();
            Controller.IsAttacking = false; // 새로 추가
            return typeof(BossIdleState);
        }

        public override void Exit()
        {
            StopBreath(); // 끊겨도(경직 · 페이즈 전환) 불꽃 · 범위표시를 끈다
            Controller.EndManualRotation();
        }

        // 애니메이션이 자세를 정한 뒤 : 고개를 더 돌리고, 돌린 입 위치로 불꽃 · 판정을 맞춘다
        private void LateUpdate()
        {
            if (isBreathing == false) return;

            ApplyHeadYaw(headYaw);

            if (breathHit != null)
            {
                Vector3 direction = Quaternion.AngleAxis(headYaw, Vector3.up) * sectorForward;
                breathHit.SetBeam(GetFirePoint(), sectorOrigin + direction * Range); // [변경] 입 → 부채꼴 끝 (고개 방향)
            }
        }

        #region 내부 설정

        private void StartBreath()
        {
            isBreathing = true;
            breathHit = Controller.SpawnHit(breathPrefab, GetFirePoint(), sectorForward, damageRate) as BossBreathHit;
        }

        private void StopBreath()
        {
            isBreathing = false;
            headYaw = 0f;
            if (breathHit != null) breathHit.Stop(); // 남은 불꽃이 사라지면 스스로 풀로
            breathHit = null;
            if (sectorWarning != null) sectorWarning.SetVisible(false);
        }

        // 목 · 머리 본에 돌릴 각도를 나눠서 수평(월드 위쪽 축)으로 더 돌린다 → 부모가 돌면 자식도 따라 돌아서 머리는 전체 각도만큼
        private void ApplyHeadYaw(float yaw)
        {
            if (neckBones == null || neckBones.Length == 0) return;

            Quaternion step = Quaternion.AngleAxis(yaw / neckBones.Length, Vector3.up);
            for (int i = 0; i < neckBones.Length; i++)
            {
                Transform bone = neckBones[i];
                if (bone == null) continue;
                bone.rotation = step * bone.rotation;
            }
        }

        // 입 위치 : 보스의 FirePivot (머리 본 아래). 없으면 마지막 목 · 머리 본, 그것도 없으면 몸 앞 위
        private Vector3 GetFirePoint()
        {
            Transform firePivot = Controller.Boss != null ? Controller.Boss.FirePivot : null;
            if (firePivot != null) return firePivot.position;
            if (neckBones != null && neckBones.Length > 0 && neckBones[neckBones.Length - 1] != null)
                return neckBones[neckBones.Length - 1].position;
            return Controller.transform.position + Vector3.up * 4f + sectorForward * 4f;
        }

        // 부채꼴 범위표시 : 높이 범위는 부채꼴 안 몇 줄기의 바닥 높이로 (경사 · 바위 위까지 덮게)
        private void ShowSector(float fill)
        {
            if (sectorWarning == null) return;

            float minY = sectorOrigin.y;
            float maxY = sectorOrigin.y;
            for (int i = 0; i <= 4; i++)
            {
                float rayAngle = Mathf.Lerp(-Angle * 0.5f, Angle * 0.5f, i / 4f); // [변경] angle → Angle
                Vector3 direction = Quaternion.AngleAxis(rayAngle, Vector3.up) * sectorForward;
                Controller.GetPathHeightRange(sectorOrigin, direction, Range, out float rayMin, out float rayMax); // [변경] range → Range
                minY = Mathf.Min(minY, rayMin);
                maxY = Mathf.Max(maxY, rayMax);
            }
            sectorWarning.Show(sectorOrigin, sectorForward, Range, Angle, minY, maxY, fill); // [변경] 발악 때 넓은 부채꼴
        }

        #endregion

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 프리팹 · 범위표시 · 목 / 머리 본 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            breathPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossBreath.prefab");
            sectorWarning = UnityEditor.AssetDatabase.LoadAssetAtPath<SectorRangeIndicator>("Assets/00. 3D Game/Prefab/RangeIndicator/SectorRangeIndicator.prefab");

            BossController boss = GetComponentInParent<BossController>();
            if (boss == null) return;

            string[] boneNames = { "VolcanoDragon_ Neck", "VolcanoDragon_ Neck1", "VolcanoDragon_ Head" };
            neckBones = new Transform[boneNames.Length];
            Transform[] children = boss.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < boneNames.Length; i++)
            {
                for (int j = 0; j < children.Length; j++)
                {
                    if (children[j].name != boneNames[i]) continue;
                    neckBones[i] = children[j];
                    break;
                }
            }
        }
#endif
    }
}
