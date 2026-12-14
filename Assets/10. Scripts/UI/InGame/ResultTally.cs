using System;
using Study.Utilities;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (결과 정산 연출. UI Gallery "결과 · 보상 정산 화면" 기반. 승리 / 패배 창이 같이 쓴다) =====
namespace PROJECT3D
{
    // 결과창 캔버스에 붙인다 (PROJECT3D → UI → 4. 결과창 정산 효과 붙이기 가 연결한다)
    //  순서 : 배너(1.6배 → 1배, 살짝 넘쳤다 돌아옴) → 기록 패널(아래에서 밀려 올라옴)
    //        → 기록 줄이 0.25초 간격으로 하나씩(왼쪽에서 들어옴) → 숫자는 줄마다 0.9초 동안 올라간다 → 확정되면 숫자 맥동
    //        → 다 끝나면 버튼이 나타난다
    //  - 숫자는 값이 크든 작든 같은 시간에 끝난다 (easeOutExpo : 빠르게 오르다 목표 근처에서 느려져 "도착"이 느껴진다)
    //  - 확인 입력(화면 클릭 / Enter / Space) 한 번 = 남은 연출을 모두 최종값으로 확정 (멈추기가 아니라 확정)
    //  - 열린 직후 0.3초는 입력을 버린다 (전투 중 연타가 결과를 날리지 않게)
    //  - 세계가 멈춘 뒤에 열리므로 시간은 실제 시간
    public class ResultTally : MonoBehaviour
    {
        [Header("연결")]
        [SerializeField] private RectTransform banner;      // "승 리" / "패 배" 띠
        [SerializeField] private CanvasGroup bannerGroup;
        [SerializeField] private RectTransform list;        // 기록 패널
        [SerializeField] private CanvasGroup listGroup;
        [SerializeField] private CanvasGroup[] rows;        // 기록 줄 (줄 안의 글자만 움직인다. 줄은 LayoutGroup 자리)
        [SerializeField] private TMP_Text[] values;         // 줄마다 값 글자 (rows와 같은 순서)
        [SerializeField] private CanvasGroup buttonGroup;   // 마지막에 나타나는 버튼
        [SerializeField] private Button button;             // 연출이 끝나야 눌린다
        [SerializeField] private Button skipButton;         // 화면 전체 (누르면 확정)

        [Header("연출 (초)")]
        [SerializeField] private float bannerTime = 0.45f;    // 배너 등장 (easeOutBack 1.6 → 1)
        [SerializeField] private float listTime = 0.3f;       // 패널 밀려 들어옴 (easeOutCubic)
        [SerializeField] private float listDistance = 140f;   // 패널 이동 거리(픽셀)
        [SerializeField] private float rowInterval = 0.25f;   // 줄 등장 간격
        [SerializeField] private float rowTime = 0.2f;        // 줄 하나가 들어오는 시간
        [SerializeField] private float rowDistance = 48f;     // 줄 이동 거리(픽셀)
        [SerializeField] private float countTime = 0.9f;      // 숫자 올라가는 시간 (값 크기와 상관없이 고정)
        [SerializeField] private float pulseTime = 0.15f;     // 확정 맥동 (1 → 1.12 → 1)
        [SerializeField] private float buttonTime = 0.25f;    // 버튼 나타나는 시간
        [SerializeField] private float inputLockTime = 0.3f;  // 열린 직후 입력 잠금

        private Func<float, string>[] formats; // 줄마다 "올라간 비율(0~1) → 글자"
        private string[] shownTexts;           // 바뀔 때만 글자를 다시 쓴다
        private RectTransform[][] rowChildren; // 줄마다 움직일 글자들
        private Vector2[][] rowOrigins;        // 그 글자들의 원래 자리
        private Vector2 listOrigin;
        private float timer;
        private float openedTime;
        private bool isPlaying;

        public bool IsPlaying => isPlaying;

        #region UnityMethod

        private void Awake()
        {
            if (skipButton != null) skipButton.onClick.AddListener(RequestFinish);
            CacheRows();
        }

        private void Update()
        {
            if (isPlaying == false) return;

            if (SimpleInput.GetKeyDown(Key.Enter) || SimpleInput.GetKeyDown(Key.Space)) RequestFinish();

            timer += Time.unscaledDeltaTime;
            Refresh(timer);
            if (timer >= TotalTime) Finish();
        }

        #endregion

        #region 외부 설정

        // formats[i] : i번 줄 값 글자 (rate 0 = 시작, 1 = 최종). 줄 수와 같아야 한다
        public void Play(Func<float, string>[] formats)
        {
            this.formats = formats;
            shownTexts = new string[values.Length];
            if (list != null) listOrigin = list.anchoredPosition;

            timer = 0f;
            openedTime = Time.unscaledTime;
            isPlaying = true;
            if (button != null) button.interactable = false;
            if (buttonGroup != null) buttonGroup.alpha = 0f;
            Refresh(0f);
        }

        // 숫자를 고정폭으로 (카운트 중에 1과 8 폭이 달라 글자가 좌우로 떨리지 않게)
        public static string Mono(string text) => $"<mspace=0.58em>{text}</mspace>";

        #endregion

        #region 내부 설정

        private float ListStart => bannerTime * 0.6f;                                 // 배너가 거의 자리 잡으면 패널
        private float RowStart(int index) => ListStart + listTime * 0.5f + rowInterval * index;
        private float TotalTime => RowStart(Mathf.Max(0, rows.Length - 1)) + countTime + pulseTime;

        // 확인 입력 : 잠금 중이면 버린다. 아니면 남은 연출을 모두 확정
        private void RequestFinish()
        {
            if (isPlaying == false) return;
            if (Time.unscaledTime - openedTime < inputLockTime) return;
            Finish();
        }

        private void Finish()
        {
            isPlaying = false;
            Refresh(TotalTime + 10f); // 모든 줄 · 값 · 맥동이 끝난 시점 = 최종값
            if (buttonGroup != null) buttonGroup.alpha = 1f;
            if (button != null) button.interactable = true;
        }

        // time 시점의 화면
        private void Refresh(float time)
        {
            // 배너 : 1.6배 → 1배 (살짝 넘쳤다 돌아옴) + 진해짐
            float bannerRate = Mathf.Clamp01(time / bannerTime);
            if (banner != null) banner.localScale = Vector3.one * Mathf.LerpUnclamped(1.6f, 1f, EaseOutBack(bannerRate));
            if (bannerGroup != null) bannerGroup.alpha = EaseOutCubic(bannerRate);

            // 패널 : 아래에서 밀려 올라옴
            float listRate = EaseOutCubic(Mathf.Clamp01((time - ListStart) / listTime));
            if (list != null) list.anchoredPosition = listOrigin + Vector2.down * (listDistance * (1f - listRate));
            if (listGroup != null) listGroup.alpha = listRate;

            // 줄 : 하나씩 왼쪽에서 들어오고, 숫자가 올라가고, 확정되면 맥동
            for (int i = 0; i < rows.Length; i++)
            {
                float rowElapsed = time - RowStart(i);
                float enterRate = EaseOutCubic(Mathf.Clamp01(rowElapsed / rowTime));
                if (rows[i] != null) rows[i].alpha = enterRate;
                MoveRow(i, -rowDistance * (1f - enterRate));

                float countRate = Mathf.Clamp01(rowElapsed / countTime);
                SetValue(i, countRate >= 1f ? 1f : EaseOutExpo(countRate));

                float pulseRate = Mathf.Clamp01((rowElapsed - countTime) / pulseTime);
                float pulse = pulseRate > 0f && pulseRate < 1f ? Mathf.Sin(pulseRate * Mathf.PI) * 0.12f : 0f;
                if (i < values.Length && values[i] != null) values[i].rectTransform.localScale = Vector3.one * (1f + pulse);
            }

            // 버튼 : 마지막 줄이 확정된 뒤
            if (buttonGroup != null) buttonGroup.alpha = Mathf.Clamp01((time - TotalTime) / buttonTime);
        }

        private void SetValue(int index, float rate)
        {
            if (formats == null || index >= formats.Length || formats[index] == null) return;
            if (index >= values.Length || values[index] == null) return;

            string text = formats[index](rate);
            if (text == shownTexts[index]) return; // 바뀔 때만 다시 쓴다
            shownTexts[index] = text;
            values[index].SetText(text);
        }

        // 줄은 LayoutGroup이 자리를 잡으므로, 줄 안의 글자들만 옆으로 민다
        private void CacheRows()
        {
            rowChildren = new RectTransform[rows.Length][];
            rowOrigins = new Vector2[rows.Length][];
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] == null) continue;
                Transform row = rows[i].transform;
                rowChildren[i] = new RectTransform[row.childCount];
                rowOrigins[i] = new Vector2[row.childCount];
                for (int j = 0; j < row.childCount; j++)
                {
                    rowChildren[i][j] = row.GetChild(j) as RectTransform;
                    if (rowChildren[i][j] != null) rowOrigins[i][j] = rowChildren[i][j].anchoredPosition;
                }
            }
        }

        private void MoveRow(int index, float offsetX)
        {
            if (rowChildren == null || rowChildren[index] == null) return;
            for (int j = 0; j < rowChildren[index].Length; j++)
            {
                if (rowChildren[index][j] == null) continue;
                rowChildren[index][j].anchoredPosition = rowOrigins[index][j] + new Vector2(offsetX, 0f);
            }
        }

        private static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
        private static float EaseOutExpo(float t) => t >= 1f ? 1f : 1f - Mathf.Pow(2f, -10f * t);

        // 살짝 넘쳤다 돌아옴 (1을 넘었다가 1로)
        private static float EaseOutBack(float t)
        {
            const float C1 = 1.70158f;
            const float C3 = C1 + 1f;
            return 1f + C3 * Mathf.Pow(t - 1f, 3f) + C1 * Mathf.Pow(t - 1f, 2f);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
