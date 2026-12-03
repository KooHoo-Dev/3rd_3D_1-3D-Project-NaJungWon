using TMPro;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (보스 제단 안내) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 보스 제단이 열리면 안내 문구를 띄우고, 보스를 소환하면 끈다
    // 이 컴포넌트는 항상 켜져 있는 오브젝트(인게임 UI)에 붙이고, noticeRoot만 켜고 끈다
    public class BossAltarNoticeUI : MonoBehaviour
    {
        [SerializeField] private GameObject noticeRoot;            // 안내 묶음 (배경 + 글자)
        [SerializeField] private TMP_Text noticeText;
        [SerializeField] private string message = "보스 제단을 활성화하세요";

        #region UnityMethod

        private void Awake()
        {
            if (noticeRoot != null) noticeRoot.SetActive(false);
        }

        private void OnEnable()
        {
            BossAltarStructure.OnOpened += Show;
            BossAltarStructure.OnActivated += Hide;
        }

        private void OnDisable()
        {
            BossAltarStructure.OnOpened -= Show;
            BossAltarStructure.OnActivated -= Hide;
        }

        #endregion

        #region 내부 설정

        private void Show(BossAltarStructure altar)
        {
            if (noticeText != null) noticeText.SetText(message);
            if (noticeRoot != null) noticeRoot.SetActive(true);
        }

        private void Hide(BossAltarStructure altar)
        {
            if (noticeRoot != null) noticeRoot.SetActive(false);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
