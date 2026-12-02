using UnityEngine;
// [변경] 삭제 : using DTT.AreaOfEffectRegions (DTT 범위표시를 안 쓴다 → ArtilleryRangeIndicator)

// ===== 새로 추가 : 파일 전체 (Zone 방식 바닥 범위 표시) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // Zone 방식 대상의 바닥 범위 표시
    //  - 상호작용 대상(구조물 / 상자) 프리팹에 같이 붙이고, Prefab/RangeIndicator/ArtilleryRangeIndicator를 연결
    //    (상호작용 범위 = 대상 위치 중심 구. 평지에서는 반경 InteractRange 원으로 보이고, 경사 / 장애물 위도 지형에 맞게 그려진다)
    //  - Zone 방식 + 상호작용 가능할 때만 켜지고, 반경 = InteractRange, 진행도 = 게이지
    //  - Hold 방식이면 항상 꺼져 있다 (Hold 게이지는 화면 UI)
    public class InteractZoneIndicator : MonoBehaviour
    {
        // [변경] CircleRegion region(DTT 자식) → ArtilleryRangeIndicator region (프리팹 에셋이면 내 자식으로 생성)
        // [변경] 삭제 : heightOffset (지형 위에 그려지므로 띄울 필요 없음)
        [SerializeField] private ArtilleryRangeIndicator region;

        private IInteractable target;

        #region UnityMethod

        // [변경] RegionMaterialUtil.UseOwnMaterials(region) → 프리팹 에셋이면 자식으로 생성 (머티리얼 복사는 ArtilleryRangeIndicator가 한다)
        private void Awake()
        {
            target = GetComponent<IInteractable>();
            if (target == null) Debug.LogWarning($"[InteractZoneIndicator] {name}에 IInteractable이 없습니다");

            if (region != null && region.gameObject.scene.IsValid() == false)
                region = Instantiate(region, transform);
            if (region != null) region.SetVisible(false);
        }

        private void LateUpdate()
        {
            if (region == null || target == null) return;

            bool show = target.InteractMode == InteractMode.Zone && target.CanInteract;
            region.SetVisible(show); // [변경] gameObject.SetActive 직접 비교 → SetVisible
            if (show == false) return;

            // [변경] 부모 크기 보정 / 위치 / Radius / FillProgress를 따로 넣던 것 → Show 한 번으로 (크기 보정은 ArtilleryRangeIndicator가 한다)
            region.Show(target.Position, target.InteractRange, Mathf.Clamp01(target.Progress));
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
