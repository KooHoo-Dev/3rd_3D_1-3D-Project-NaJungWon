using System;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (게임 클리어 결과창. UI Gallery "결과 · 보상 정산 화면" 기반) =====
namespace PROJECT3D
{
    // 보스를 쓰러뜨리면 GameManager가 Open으로 기록을 넘겨 연다 (GameClear UI 캔버스에 붙인다)
    //  [변경] 연출은 ResultTally가 한다 (패배창과 같은 정산 연출) : 배너 → 패널 → 줄 하나씩 → 숫자 카운트 → 확정 맥동 → 버튼
    //  기록 줄 : 처치 수 / 획득 골드 / 클리어 시간 / 보스 강화
    public class GameClearPanel : MonoBehaviour
    {
        [Header("연결")]
        [SerializeField] private GameObject panel;          // 결과창 전체 (처음엔 꺼둠)
        [SerializeField] private ResultTally tally;         // [변경] 정산 연출
        [SerializeField] private Button lobbyButton;        // 로비로

        #region UnityMethod

        private void Awake()
        {
            panel.SetActive(false);
            lobbyButton.onClick.AddListener(GoLobby);
        }

        #endregion

        #region 외부 설정

        public void Open(int killCount, int gold, float clearTime, float hpRate, float damageRate)
        {
            panel.SetActive(true);
            // [변경] 줄마다 "올라간 비율 → 글자" (숫자는 고정폭)
            tally.Play(new Func<float, string>[]
            {
                rate => ResultTally.Mono(Mathf.RoundToInt(killCount * rate).ToString("N0")),
                rate => ResultTally.Mono(Mathf.RoundToInt(gold * rate).ToString("N0")),
                rate => ResultTally.Mono(FormatTime(clearTime * rate)),
                rate => $"체력 ×{Mathf.Lerp(1f, hpRate, rate):0.00}  공격 ×{Mathf.Lerp(1f, damageRate, rate):0.00}",
            });
        }

        #endregion

        #region 내부 설정

        private static string FormatTime(float time)
        {
            int totalSecond = Mathf.RoundToInt(time);
            return $"{totalSecond / 60:00}:{totalSecond % 60:00}";
        }

        private void GoLobby()
        {
            lobbyButton.interactable = false; // 두 번 눌러서 씬을 두 번 부르지 않게
            SceneLoader.LoadLobby();
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
