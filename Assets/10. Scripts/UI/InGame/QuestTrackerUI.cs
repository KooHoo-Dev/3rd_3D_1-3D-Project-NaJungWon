using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (왼쪽 퀘스트 목록. UI Gallery "퀘스트 트래커" 기반) =====
namespace PROJECT3D
{
    // QuestInfo(Quest_1 ~ 2)에 붙인다. 보스 흐름에 맞춰 퀘스트가 하나씩 열리고 체크된다
    //  [변경] "버텨라" 퀘스트 삭제 : 처음부터 소환하라 → 쓰러뜨려라 두 개만
    //  1. 보스를 소환하라! : [변경] 제단이 생길 때 나타난다. 옆에 "지금 소환하면" 강화 배수 (시간이 지날수록 커진다)
    //  2. 보스를 쓰러뜨려라 : 옆에 보스 남은 체력 %
    //  - 새 퀘스트는 옆에서 밀려 들어오며 나타나고, 완료한 줄은 체크 + 흐려진다
    //  - 배수가 1분마다 한 단계 오르면 그 줄만 잠깐 번쩍여서 "더 세졌다"를 알린다 (숫자만 바꾸지 않는다)
    public class QuestTrackerUI : MonoBehaviour
    {
        [Serializable]
        private class QuestRow
        {
            public GameObject Root;      // Quest_n
            public CanvasGroup Group;    // 줄 투명도 (등장 · 완료)
            public Image Background;     // BG (번쩍임)
            public GameObject CheckIcon; // 완료 체크
            public TMP_Text Text;        // 퀘스트 글
            public TMP_Text SideText;    // 옆 글 (배수 / 체력 %. 없어도 됨)
        }

        [Header("연결")]
        [SerializeField] private QuestRow[] rows = new QuestRow[2]; // [변경] 0 : 소환하라, 1 : 쓰러뜨려라

        [Header("글")]
        [SerializeField] private string summonText = "보스를 소환하라!";
        [SerializeField] private string killText = "보스를 쓰러뜨려라";

        [Header("연출")]
        [SerializeField] private float appearTime = 0.25f;    // 밀려 들어오는 시간
        [SerializeField] private float appearDistance = 60f;  // 왼쪽에서 들어오는 거리(픽셀)
        [SerializeField] private float flashTime = 0.6f;      // 바뀐 줄 번쩍임
        [SerializeField] private Color flashColor = new Color(1f, 0.75f, 0.3f, 1f);
        [SerializeField] private Color rateColor = new Color(1f, 0.55f, 0.25f); // 강화 배수 글자색
        [SerializeField] [Range(0f, 1f)] private float doneAlpha = 0.45f;      // 완료한 줄 투명도

        private enum Step { Summon, Kill, Clear } // [변경] Survive 삭제
        private const int SummonRow = 0; // 새로 추가 : 줄 번호
        private const int KillRow = 1;   // 새로 추가

        private Step step;
        private BossAltarStructure altar;
        private float altarOpenedTime;     // 제단이 열린 게임 시간
        private Boss boss;
        private Color[] backgroundColors;  // BG 원래 색
        private float[] appearTimers;      // 줄마다 등장 연출 남은 시간
        private float[] flashTimers;       // 줄마다 번쩍임 남은 시간
        private Vector2[] rowOrigins;      // 줄마다 원래 자리 (Text 기준)
        private int lastRateStep = -1;     // 배수 한 단계 (1분)
        private string lastSideText;
        private int lastPercent = -1;

        #region UnityMethod

        private void Awake()
        {
            int count = rows.Length;
            backgroundColors = new Color[count];
            appearTimers = new float[count];
            flashTimers = new float[count];
            rowOrigins = new Vector2[count];

            for (int i = 0; i < count; i++)
            {
                QuestRow row = rows[i];
                if (row.Background != null) backgroundColors[i] = row.Background.color;
                if (row.Text != null) rowOrigins[i] = row.Text.rectTransform.anchoredPosition;
                if (row.Root != null) row.Root.SetActive(false);
                if (row.CheckIcon != null) row.CheckIcon.SetActive(false);
                if (row.SideText != null) row.SideText.SetText("");
            }
        }

        private void OnEnable()
        {
            BossAltarStructure.OnOpened += HandleAltarOpened;
            BossAltarStructure.OnActivated += HandleAltarActivated;
            BossIntro.OnFinished += HandleIntroFinished;
            Boss.OnBossHpChanged += HandleBossHpChanged;
            Boss.OnBossDied += HandleBossDied;
        }

        private void OnDisable()
        {
            BossAltarStructure.OnOpened -= HandleAltarOpened;
            BossAltarStructure.OnActivated -= HandleAltarActivated;
            BossIntro.OnFinished -= HandleIntroFinished;
            Boss.OnBossHpChanged -= HandleBossHpChanged;
            Boss.OnBossDied -= HandleBossDied;
        }

        private void Start()
        {
            step = Step.Summon; // [변경] 소환하라 줄은 제단이 생길 때 연다 (HandleAltarOpened)
        }

        private void Update()
        {
            if (WorldClock.IsInitialized == false) return;

            if (step == Step.Summon) UpdateSummon(); // [변경] Survive 삭제
            else if (step == Step.Kill) UpdateKill();

            UpdateEffects(Time.unscaledDeltaTime);
        }

        #endregion

        #region 내부 설정

        #region 단계별 글

        // 1. 지금 소환하면 몇 배인지
        private void UpdateSummon()
        {
            if (altar == null) return; // [변경] 제단 전에는 줄이 없다 (남은 시간 표시 삭제)

            float hpRate = altar.CurrentHpRate;
            float damageRate = altar.CurrentDamageRate;
            string text = $"체력 ×{hpRate:0.00}  공격 ×{damageRate:0.00}";
            if (text != lastSideText)
            {
                lastSideText = text;
                SetSide(SummonRow, text, rateColor); // [변경] 1 → SummonRow
            }

            // 제단이 열린 뒤 1분이 지날 때마다 번쩍 (배수가 한 단계 커졌다)
            int rateStep = Mathf.FloorToInt((WorldClock.Instance.ElapsedTime - altarOpenedTime) / 60f);
            if (rateStep != lastRateStep)
            {
                if (lastRateStep >= 0) Flash(SummonRow); // [변경]
                lastRateStep = rateStep;
            }
        }

        // 2. 보스 남은 체력
        private void UpdateKill()
        {
            if (boss == null) return;
            int percent = Mathf.CeilToInt(boss.HpRate * 100f);
            if (percent == lastPercent) return;

            lastPercent = percent;
            SetSide(KillRow, $"{percent}%", Color.white); // [변경]
        }

        #endregion

        #region 이벤트

        private void HandleAltarOpened(BossAltarStructure opened)
        {
            altar = opened;
            altarOpenedTime = WorldClock.Instance.ElapsedTime;
            lastSideText = null;
            lastRateStep = -1;
            OpenRow(SummonRow, summonText); // [변경] 제단이 생길 때 소환하라 줄이 밀려 들어온다
        }

        private void HandleAltarActivated(BossAltarStructure activated)
        {
            CompleteRow(SummonRow); // [변경]
            step = Step.Kill;
            lastPercent = -1;
            OpenRow(KillRow, killText); // [변경]
        }

        private void HandleIntroFinished(BossIntro intro)
        {
            if (intro.TryGetComponent(out Boss target)) boss = target;
        }

        private void HandleBossHpChanged(Boss target)
        {
            if (boss == null) boss = target;
        }

        private void HandleBossDied(Boss target)
        {
            if (step == Step.Clear) return;
            if (boss == null) boss = target;
            SetSide(KillRow, "0%", Color.white); // [변경]
            CompleteRow(KillRow);
            step = Step.Clear;
        }

        #endregion

        #region 줄 연출

        private void OpenRow(int index, string text)
        {
            if (index >= rows.Length || rows[index].Root == null) return;
            QuestRow row = rows[index];
            row.Root.SetActive(true);
            if (row.Text != null) row.Text.SetText(text);
            if (row.CheckIcon != null) row.CheckIcon.SetActive(false);
            if (row.Group != null) row.Group.alpha = 0f;
            appearTimers[index] = appearTime;
            Flash(index);
        }

        private void CompleteRow(int index)
        {
            if (index >= rows.Length || rows[index].Root == null) return;
            QuestRow row = rows[index];
            if (row.CheckIcon != null) row.CheckIcon.SetActive(true);
            if (row.SideText != null && index != KillRow) row.SideText.SetText(""); // [변경] 지난 배수는 지운다
            if (row.Group != null) row.Group.alpha = doneAlpha;
        }

        private void SetSide(int index, string text, Color color)
        {
            if (index >= rows.Length || rows[index].SideText == null) return;
            rows[index].SideText.SetText(text);
            rows[index].SideText.color = color;
        }

        private void Flash(int index)
        {
            if (index < flashTimers.Length) flashTimers[index] = flashTime;
        }

        // 등장 : 왼쪽에서 밀려 들어오며 진해진다 / 번쩍임 : 배경색이 강조색에서 원래 색으로
        private void UpdateEffects(float deltaTime)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                QuestRow row = rows[i];
                if (row.Root == null || row.Root.activeSelf == false) continue;

                if (appearTimers[i] > 0f)
                {
                    appearTimers[i] -= deltaTime;
                    float t = 1f - Mathf.Clamp01(appearTimers[i] / appearTime);
                    float ease = 1f - (1f - t) * (1f - t) * (1f - t); // easeOutCubic
                    if (row.Group != null) row.Group.alpha = ease;
                    if (row.Text != null) row.Text.rectTransform.anchoredPosition = rowOrigins[i] - new Vector2(appearDistance * (1f - ease), 0f);
                }

                if (flashTimers[i] > 0f && row.Background != null)
                {
                    flashTimers[i] -= deltaTime;
                    float t = Mathf.Clamp01(flashTimers[i] / flashTime);
                    row.Background.color = Color.Lerp(backgroundColors[i], flashColor, t);
                }
            }
        }

        #endregion

        #endregion
    }
}
// ===== 새로 추가 끝 =====
