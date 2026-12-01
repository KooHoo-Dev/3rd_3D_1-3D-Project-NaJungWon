using DTT.AreaOfEffectRegions;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (Zone 방식 바닥 범위 표시) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // Zone 방식 대상의 바닥 범위 표시 (DTT Circle Region)
    //  - 상호작용 대상(구조물 / 상자) 프리팹에 같이 붙이고, 자식으로 둔 Circle Region을 연결
    //  - Zone 방식 + 상호작용 가능할 때만 켜지고, 반경 = InteractRange, Fill Progress = 게이지
    //  - Hold 방식이면 항상 꺼져 있다 (Hold 게이지는 화면 UI)
    public class InteractZoneIndicator : MonoBehaviour
    {
        [SerializeField] private CircleRegion region;          // 자식 Circle Region
        [SerializeField] private float heightOffset = 0.05f;   // 바닥에서 살짝 띄우기 (바닥과 겹쳐 깜빡이지 않게)

        private IInteractable target;

        #region UnityMethod

        // 범위표시 머티리얼을 대상마다 따로 (풀에서 처음 만들어질 때 한 번. 돌진 몹 범위표시와 같은 방식)
        private void Awake()
        {
            target = GetComponent<IInteractable>();
            if (target == null) Debug.LogWarning($"[InteractZoneIndicator] {name}에 IInteractable이 없습니다");
            RegionMaterialUtil.UseOwnMaterials(region);
        }

        private void LateUpdate()
        {
            if (region == null || target == null) return;

            bool show = target.InteractMode == InteractMode.Zone && target.CanInteract;
            if (region.gameObject.activeSelf != show) region.gameObject.SetActive(show);
            if (show == false) return;

            // 부모 크기를 되돌려 월드 크기 1로 맞추고, 반경은 월드 값 그대로
            Transform regionTransform = region.transform;
            Vector3 parentScale = regionTransform.parent != null ? regionTransform.parent.lossyScale : Vector3.one;
            regionTransform.localScale = new Vector3(1f / Mathf.Max(parentScale.x, 0.01f),
                1f / Mathf.Max(parentScale.y, 0.01f),
                1f / Mathf.Max(parentScale.z, 0.01f));
            regionTransform.SetPositionAndRotation(target.Position + Vector3.up * heightOffset, Quaternion.identity);

            region.Radius = target.InteractRange;
            region.FillProgress = Mathf.Clamp01(target.Progress);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
