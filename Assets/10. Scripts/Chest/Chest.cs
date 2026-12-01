using DG.Tweening;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (무기상자 / 증강상자) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 상자 종류
    public enum ChestType
    {
        Weapon,  // 무기상자 (중간보스 특화 보상 자리. 특화 시스템 전까지는 증강상자와 같은 카드)
        Augment, // 증강상자 : 진화할 무기가 있으면 진화 카드, 없으면 일반 레벨업과 같은 카드
    }

    // 상호작용으로 여는 상자 (풀링)
    //  - 생성 : DropManager(몹 드랍) 또는 구조물 이벤트가 Spawn을 부른다
    //  - 게이지(Hold / Zone)가 다 차면 Activate → ExpManager에 선택창 요청 → 풀로 돌아간다
    //  - 선택창이 이미 열려 있으면(레벨업 중) 닫힌 뒤 차례대로 연다 (ExpManager 대기열)
    public class Chest : MonoBehaviour, IObjectPoolItem, IInteractable
    {
        [Header("상자 설정")]
        [SerializeField] private ChestType chestType = ChestType.Augment;
        [SerializeField] private string displayName = "증강 상자"; // 게이지 UI에 보일 이름

        [Header("상호작용")]
        [SerializeField] private InteractMode interactMode = InteractMode.Hold; // Hold = F키 / Zone = 범위 안에 머물기
        [SerializeField] private float interactRange = 2.5f;                    // 상호작용 거리 (수평)
        [SerializeField] private float interactTime = 1f;                       // 게이지가 다 차는 시간(초)
        [SerializeField] private bool drawRangeGizmo = true;                    // 씬 뷰에 상호작용 범위 표시

        [Header("등장 연출")]
        [SerializeField] private float appearDuration = 0.4f; // 커지면서 나타나는 시간

        // 외부 공개 : IObjectPoolItem
        public string Key { get; set; }
        public GameObject GameObject => gameObject;

        // 외부 공개 : IInteractable
        public Vector3 Position => transform.position;
        public InteractMode InteractMode => interactMode;
        public float InteractRange => interactRange;
        public float InteractTime => interactTime;
        public bool CanInteract { get; private set; }
        public string DisplayName => displayName;
        public float Progress { get; set; }

        public ChestType ChestType => chestType;

        // 내부 설정
        private Vector3 baseScale; // 프리팹 원래 크기

        #region UnityMethod

        private void Awake()
        {
            baseScale = transform.localScale;
        }

        private void OnDisable()
        {
            transform.DOKill();
            CanInteract = false;
            InteractableRegistry.Remove(this);
        }

        private void OnDrawGizmos()
        {
            if (drawRangeGizmo == false || interactRange <= 0f) return;

            Gizmos.color = (Application.isPlaying && CanInteract == false) ? Color.yellow : Color.cyan;
            HitGizmo.DrawCircle(transform.position, interactRange);
        }

        #endregion

        #region 외부 설정

        // 풀에서 꺼내 켠 뒤 호출 (position = 바닥 위치)
        public void Spawn(Vector3 position)
        {
            transform.DOKill();
            transform.position = position;
            transform.localScale = Vector3.zero;
            transform.DOScale(baseScale, appearDuration).SetEase(Ease.OutBack);

            Progress = 0f;
            CanInteract = true;
            InteractableRegistry.Add(this);
        }

        // 게이지가 다 찼을 때 (한 번만)
        public void Activate(Player player)
        {
            if (CanInteract == false) return;
            CanInteract = false;
            InteractableRegistry.Remove(this);

            if (ExpManager.Instance != null) ExpManager.Instance.RequestChest(chestType);
            ReturnToPool();
        }

        public void ReturnToPool()
        {
            // 풀 없이 씬에 직접 놓은 상자라면 그냥 끈다
            if (ObjectPoolManager.Instance == null || string.IsNullOrEmpty(Key))
            {
                gameObject.SetActive(false);
                return;
            }

            ObjectPoolManager.Instance.ReturnToPool(this);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
