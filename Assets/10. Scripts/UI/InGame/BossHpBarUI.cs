using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (상단 중앙 보스 체력 바) =====
namespace PROJECT3D
{
    // 타이머 바로 아래 보스 체력 바 (플레이어 체력 바와 같은 HealthBarTrail 잔상 기법)
    //  - 보스 등장 연출이 끝나면(BossIntro.OnFinished) 위에서 내려오며 나타난다. 연출이 없는 보스는 처음 맞을 때
    //  - 페이즈 눈금 : 이륙(50%) / 발악(20%) 자리에 세로 선. 지나간 눈금은 흐려진다
    //  - 무적(페이즈 전환 중)이면 테두리가 회색 → "지금은 안 들어간다"
    //  - 보스가 죽으면 흐려지며 사라진다
    public class BossHpBarUI : MonoBehaviour
    {
        [Header("연결")]
        [SerializeField] private RectTransform root;      // 바 전체 (내려오는 대상)
        [SerializeField] private CanvasGroup canvasGroup; // 바 전체 투명도
        [SerializeField] private HealthBarTrail bar;      // 잔상 바
        [SerializeField] private TMP_Text nameText;       // 보스 이름
        [SerializeField] private TMP_Text rateText;       // 남은 체력 %
        [SerializeField] private Image frame;             // 테두리 (무적이면 회색)
        [SerializeField] private RectTransform airMark;   // 이륙 눈금
        [SerializeField] private RectTransform rageMark;  // 발악 눈금

        [Header("연출")]
        [SerializeField] private float showTime = 0.35f;  // 내려오는 시간
        [SerializeField] private float hideTime = 0.6f;   // 사라지는 시간
        [SerializeField] private float slideDistance = 40f; // 위에서 내려오는 거리(픽셀)
        [SerializeField] private Color frameColor = new Color(0.95f, 0.75f, 0.35f);
        [SerializeField] private Color invincibleColor = new Color(0.55f, 0.55f, 0.55f);

        private Boss boss;
        private Vector2 shownPosition; // 다 내려온 자리
        private float showTimer;       // 0 → showTime
        private float hideTimer;       // hideTime → 0
        private bool isShowing;
        private int lastPercent = -1;

        #region UnityMethod

        private void Awake()
        {
            shownPosition = root.anchoredPosition;
            canvasGroup.alpha = 0f;
            root.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            BossIntro.OnFinished += HandleIntroFinished;
            Boss.OnBossHpChanged += HandleHpChanged;
            Boss.OnBossDied += HandleBossDied;
        }

        private void OnDisable()
        {
            BossIntro.OnFinished -= HandleIntroFinished;
            Boss.OnBossHpChanged -= HandleHpChanged;
            Boss.OnBossDied -= HandleBossDied;
        }

        private void Update()
        {
            float deltaTime = Time.unscaledDeltaTime;
            UpdateShowHide(deltaTime);
            if (isShowing == false || boss == null) return;

            // 보스가 풀로 돌아갔으면 (다른 이유로 꺼짐) 숨긴다
            if (boss.gameObject.activeInHierarchy == false)
            {
                Hide();
                return;
            }

            bar.SetValue(boss.Stat.Hp, boss.Unit.MaxHp);
            frame.color = boss.IsInvincible ? invincibleColor : frameColor;
            bar.SetLocked(boss.IsInvincible); // 새로 추가 : 무적이면 바 자체도 회색

            int percent = Mathf.CeilToInt(boss.HpRate * 100f);
            if (percent != lastPercent)
            {
                lastPercent = percent;
                rateText.SetText($"{percent}%");
                SetMarkPassed(airMark, boss.HpRate <= boss.AirPhaseHpRate);
                SetMarkPassed(rageMark, boss.HpRate <= boss.RagePhaseHpRate);
            }
        }

        #endregion

        #region 내부 설정

        private void HandleIntroFinished(BossIntro intro)
        {
            if (intro.TryGetComponent(out Boss target)) Show(target);
        }

        // 등장 연출 없이 나온 보스(테스트 씬)는 처음 맞을 때 나타난다
        private void HandleHpChanged(Boss target)
        {
            if (isShowing == false && target.Stat.IsDead == false) Show(target);
        }

        private void HandleBossDied(Boss target)
        {
            if (target == boss) Hide();
        }

        private void Show(Boss target)
        {
            boss = target;
            isShowing = true;
            showTimer = 0f;
            hideTimer = 0f;
            lastPercent = -1;

            nameText.SetText(boss.DisplayName);
            bar.SetInstant(boss.HpRate);
            PlaceMark(airMark, boss.AirPhaseHpRate);
            PlaceMark(rageMark, boss.RagePhaseHpRate);
            root.gameObject.SetActive(true);
        }

        private void Hide()
        {
            if (isShowing == false) return;
            isShowing = false;
            hideTimer = hideTime;
        }

        // 나타날 때 : 위에서 내려오며 진해진다 (ease-out) / 사라질 때 : 흐려진다
        private void UpdateShowHide(float deltaTime)
        {
            if (isShowing && showTimer < showTime)
            {
                showTimer = Mathf.Min(showTime, showTimer + deltaTime);
                float t = showTimer / showTime;
                float ease = 1f - (1f - t) * (1f - t) * (1f - t); // easeOutCubic
                canvasGroup.alpha = ease;
                root.anchoredPosition = shownPosition + Vector2.up * (slideDistance * (1f - ease));
            }

            if (isShowing == false && hideTimer > 0f)
            {
                hideTimer -= deltaTime;
                canvasGroup.alpha = Mathf.Clamp01(hideTimer / hideTime);
                if (hideTimer <= 0f)
                {
                    root.gameObject.SetActive(false);
                    boss = null;
                }
            }
        }

        // 눈금을 바의 rate 자리에 (눈금은 바 안에 앵커 x = rate)
        private void PlaceMark(RectTransform mark, float rate)
        {
            if (mark == null) return;
            mark.anchorMin = new Vector2(rate, 0f);
            mark.anchorMax = new Vector2(rate, 1f);
            mark.anchoredPosition = Vector2.zero;
            SetMarkPassed(mark, false);
        }

        private void SetMarkPassed(RectTransform mark, bool isPassed)
        {
            if (mark == null) return;
            if (mark.TryGetComponent(out Image image))
            {
                Color color = image.color;
                color.a = isPassed ? 0.25f : 0.9f;
                image.color = color;
            }
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
