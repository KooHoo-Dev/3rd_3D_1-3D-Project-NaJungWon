using System.Collections.Generic;
using Study.Utilities;
using UnityEngine;
using UnityEngine.InputSystem;

// ===== 새로 추가 : 파일 전체 (StructureManager의 상호작용 부분을 옮기고 Zone 방식 추가) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 상호작용 처리 (구조물 / 상자 공용)
    //  1. Hold : 로컬 플레이어 기준, 범위 안의 가장 가까운 Hold 대상 하나만
    //           F키를 누르고 있는 동안 게이지가 차고, 떼면 0 (기존 StructureManager 동작 그대로)
    //  2. Zone : 범위 안에 살아 있는 플레이어가 있으면 대상마다 각자 게이지가 차고,
    //           아무도 없으면 zoneDecayRate 속도로 천천히 줄어든다
    //  - 게이지가 다 차면 IInteractable.Activate(player)
    //  - Hold 게이지는 StructureGaugeUI(Resources 프리팹), Zone 게이지는 대상의 InteractZoneIndicator가 표시
    //  - GameManager가 게임 시작 때 Init을 부른다 (씬에 없으면 GameManager가 만든다)
    public class InteractionSystem : MonoBehaviour
    {
        private const string GaugeUIKey = "PROJECT3D/Prefabs/UI/StructureGauge"; // 게이지 UI 프리팹 (Resources)

        [Header("Zone 설정")]
        [SerializeField] private float zoneDecayRate = 0.5f; // 범위를 벗어났을 때 줄어드는 속도 (차는 속도 대비 배율. 0 = 안 줄어듦)

        // 내부 설정
        private readonly List<IInteractable> buffer = new List<IInteractable>(); // 순회 중 Activate로 목록이 바뀌어도 안전하게 복사해서 돈다
        private StructureGaugeUI gaugeUI;
        private IInteractable holdTarget; // 지금 F키 게이지를 채우는 대상
        private bool isRunning;

        #region UnityMethod

        private void Update()
        {
            if (isRunning == false) return;
            if (WorldClock.Instance.IsPaused) return; // 일시정지 중에는 게이지 멈춤

            float deltaTime = WorldClock.Instance.DeltaTime;

            buffer.Clear();
            buffer.AddRange(InteractableRegistry.All);

            UpdateHold(LocalPlayer.Instance, deltaTime);
            UpdateZone(deltaTime);
        }

        #endregion

        #region 외부 설정

        public void Init()
        {
            if (gaugeUI == null)
            {
                StructureGaugeUI prefab = Resources.Load<StructureGaugeUI>(GaugeUIKey);
                if (prefab != null) gaugeUI = Instantiate(prefab);
                else Debug.LogWarning($"[InteractionSystem] {GaugeUIKey} 경로에 게이지 UI 없음");
            }

            ResetHold();
            isRunning = true;
        }

        #endregion

        #region 내부 설정

        #region Hold

        private void UpdateHold(Player player, float deltaTime)
        {
            if (player == null || player.Stat.IsDead)
            {
                ResetHold();
                return;
            }

            IInteractable nearest = FindNearestHold(player.transform.position);
            if (nearest != holdTarget)
            {
                if (holdTarget != null) holdTarget.Progress = 0f; // 다른 대상으로 바뀌면 처음부터
                holdTarget = nearest;
            }

            if (holdTarget == null)
            {
                if (gaugeUI != null) gaugeUI.Hide();
                return;
            }

            // 누르고 있는 동안만 차고, 떼면 처음부터
            if (SimpleInput.GetKey(Key.F)) holdTarget.Progress += deltaTime / Mathf.Max(holdTarget.InteractTime, 0.01f);
            else holdTarget.Progress = 0f;

            if (gaugeUI != null) gaugeUI.Show(holdTarget.DisplayName, holdTarget.Progress);

            if (holdTarget.Progress < 1f) return;

            IInteractable target = holdTarget;
            ResetHold();
            target.Activate(player);
        }

        private void ResetHold()
        {
            if (holdTarget != null) holdTarget.Progress = 0f;
            holdTarget = null;
            if (gaugeUI != null) gaugeUI.Hide();
        }

        // 각 대상의 상호작용 거리(수평) 안에 들어온 Hold 대상 중 가장 가까운 것
        private IInteractable FindNearestHold(Vector3 position)
        {
            IInteractable nearest = null;
            float nearestDistance = float.MaxValue;

            for (int i = 0; i < buffer.Count; i++)
            {
                IInteractable target = buffer[i];
                if (target.InteractMode != InteractMode.Hold || target.CanInteract == false) continue;

                float distance = FlatDistanceSqr(target.Position, position);
                float range = target.InteractRange;
                if (distance > range * range) continue;    // 이 대상의 상호작용 거리 밖
                if (distance >= nearestDistance) continue; // 더 가까운 대상이 이미 있음

                nearestDistance = distance;
                nearest = target;
            }
            return nearest;
        }

        #endregion

        #region Zone

        private void UpdateZone(float deltaTime)
        {
            for (int i = 0; i < buffer.Count; i++)
            {
                IInteractable target = buffer[i];
                if (target.InteractMode != InteractMode.Zone || target.CanInteract == false) continue;

                float fillSpeed = deltaTime / Mathf.Max(target.InteractTime, 0.01f);
                Player inside = FindPlayerInRange(target);

                if (inside == null)
                {
                    target.Progress = Mathf.Max(0f, target.Progress - fillSpeed * zoneDecayRate); // 나가면 천천히 줄어든다
                    continue;
                }

                target.Progress += fillSpeed;
                if (target.Progress < 1f) continue;

                target.Progress = 0f;
                target.Activate(inside); // 범위 안의 첫 번째 플레이어에게 효과
            }
        }

        // 범위 안에 있는 살아 있는 플레이어 (멀티 대비 PlayerRegistry 사용)
        private Player FindPlayerInRange(IInteractable target)
        {
            float range = target.InteractRange;
            for (int i = 0; i < PlayerRegistry.All.Count; i++)
            {
                Player player = PlayerRegistry.All[i];
                if (player.Stat.IsDead) continue;
                if (FlatDistanceSqr(target.Position, player.transform.position) <= range * range) return player;
            }
            return null;
        }

        #endregion

        #region 도우미

        // 높이를 뺀 거리의 제곱
        private float FlatDistanceSqr(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }

        #endregion

        #endregion
    }
}
// ===== 새로 추가 끝 =====
