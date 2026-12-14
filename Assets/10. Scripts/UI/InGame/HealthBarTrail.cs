using TMPro;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (체력 바 잔상. UI Gallery "체력 바: 잔상 + 저체력 화면 효과" 기반) =====
namespace PROJECT3D
{
    // 체력 바 세 겹 : 잔상(Trail) → 회복 미리보기(HealPreview) → 메인 바(Fill). 모두 Image Type = Filled, Horizontal
    //  - 피격 : 메인 바는 즉시 줄고, 잔상은 잠깐 기다렸다가 따라 내려온다 ("방금 얼마나 맞았나")
    //  - 연타 : 대기를 다시 채우지만 최대 maxHold까지만 (연타 중에 잔상이 영원히 안 줄어드는 것 방지)
    //  - 회복 : 미리보기가 먼저 늘어나고, 메인 바가 천천히 따라 채운다 (피격과 방향만 반대인 같은 문법)
    //  - 저체력 : 바 색이 바뀌고, 화면 테두리(vignette)가 맥박처럼 깜빡인다 (색만으로 알리지 않는다)
    //  - 시간은 실제 시간 : 보스 등장 연출처럼 세계가 멈춘 동안에도 바는 끝까지 움직인다
    // 쓰는 쪽은 매 프레임 SetValue(현재, 최대)만 부르면 된다 (값이 바뀐 걸 여기서 알아챈다)
    public class HealthBarTrail : MonoBehaviour
    {
        [Header("연결")]
        [SerializeField] private Image fill;               // 메인 바
        [SerializeField] private Image trail;              // 잔상 (메인 바 아래)
        [SerializeField] private Image healPreview;        // 회복 미리보기 (없어도 됨)
        [SerializeField] private TMP_Text label;           // "72 / 100" (없어도 됨)
        [SerializeField] private CanvasGroup lowVignette;  // 저체력 화면 테두리 (플레이어만. 없어도 됨)
        [SerializeField] private RectTransform shakeTarget; // 큰 피격 때 흔들 대상 (없어도 됨)

        [Header("잔상")]
        [SerializeField] private float trailDelay = 0.45f; // 잔상이 줄어들기 시작할 때까지 대기(초)
        [SerializeField] private float maxHold = 1.2f;     // 연타 중 잔상이 기다릴 수 있는 최대 시간(초)
        [SerializeField] private float trailSpeed = 0.55f; // 잔상 감소 속도 (최대 체력 대비 비율 / 초)
        [SerializeField] private float healSpeed = 0.6f;   // 회복 채움 속도 (비율 / 초)

        [Header("색")]
        [SerializeField] private bool useHpColor = true;   // 체력에 따라 색 바꾸기
        [SerializeField] private Color highColor = new Color(0.30f, 0.85f, 0.35f); // 많음
        [SerializeField] private Color midColor = new Color(0.95f, 0.80f, 0.25f);  // 중간
        [SerializeField] private Color lowColor = new Color(0.90f, 0.20f, 0.20f);  // 적음
        [SerializeField] [Range(0f, 1f)] private float lowThreshold = 0.3f;        // 이 아래면 위험 (테두리 시작)

        // ===== 새로 추가 : 저체력 / 큰 피격 경고 (UI Gallery "화면 테두리 세기 · 바도 경고") =====
        [Header("저체력 · 큰 피격")]
        [SerializeField] private bool lowPulse = true;                           // 저체력이면 바도 맥박처럼 밝아진다
        [SerializeField] [Range(0f, 1f)] private float vignetteStrength = 0.7f;  // 화면 테두리 세기
        [SerializeField] [Range(0f, 1f)] private float bigHitRate = 0.15f;       // 한 번에 최대 체력의 이만큼 맞으면 테두리 번쩍
        [SerializeField] private float flashTime = 0.3f;                         // 번쩍임이 사라지는 시간
        private const float FlashInterval = 0.34f;                               // 번쩍임은 초당 3회 이하 (광과민성 기준)
        // ===== 새로 추가 끝 =====

        // ===== 새로 추가 : 무적 (보스 페이즈 전환 중) =====
        [Header("무적")]
        [SerializeField] private Color lockedColor = new Color(0.75f, 0.75f, 0.78f); // 무적일 때 바 색 (회색)
        [SerializeField] private float lockFadeTime = 0.15f;                          // 색이 바뀌는 시간
        private bool isLocked;      // 지금 무적인지
        private float lockBlend;    // 0 = 원래 색, 1 = 무적 색
        private Color baseColor;    // 원래 바 색 (체력 색을 안 쓸 때)
        private bool hasBaseColor;
        // ===== 새로 추가 끝 =====

        [Header("흔들림")]
        [SerializeField] private float shakeTime = 0.25f;      // 흔들리는 시간
        [SerializeField] private float shakeMaxPixel = 8f;     // 최대 진폭 (한 번에 최대 체력의 30% 이상 맞으면 최대)

        private float health = 1f;     // 실제 체력 비율 (0~1)
        private float shownFill = 1f;  // 화면의 메인 바
        private float shownTrail = 1f; // 화면의 잔상
        private float holdTimer;       // 잔상 대기 남은 시간
        private float heldTime;        // 이번 잔상이 지금까지 기다린 시간
        private float beatPhase;       // 저체력 맥박
        private float shakeTimer;
        private float shakePower;
        private Vector2 shakeOrigin;
        private int lastHp = -1;
        private int lastMaxHp = -1;
        private float flashTimer;      // 새로 추가 : 큰 피격 번쩍임 남은 시간
        private float lastFlashTime = -1f; // 새로 추가 : 마지막 번쩍임 시각 (실제 시간)
        private float pulseWave;       // 새로 추가 : 저체력 맥박 (0~1, 바 밝기에도 쓴다)

        #region UnityMethod

        private void Awake()
        {
            if (shakeTarget != null) shakeOrigin = shakeTarget.anchoredPosition;
        }

        private void Update()
        {
            float deltaTime = Time.unscaledDeltaTime;

            // 회복 : 메인 바가 미리보기 구간을 천천히 채운다
            if (shownFill < health) shownFill = Mathf.MoveTowards(shownFill, health, healSpeed * deltaTime);

            // 잔상 : 대기 → 메인 바를 따라 감소
            if (holdTimer > 0f)
            {
                holdTimer -= deltaTime;
                heldTime += deltaTime;
            }
            else shownTrail = Mathf.MoveTowards(shownTrail, shownFill, trailSpeed * deltaTime);

            UpdateVignette(deltaTime);
            UpdateShake(deltaTime);
            lockBlend = Mathf.MoveTowards(lockBlend, isLocked ? 1f : 0f, deltaTime / Mathf.Max(0.01f, lockFadeTime)); // 새로 추가
            Refresh();
        }

        #endregion

        #region 외부 설정

        // 매 프레임 불러도 된다. 값이 바뀌었을 때만 피격 / 회복으로 처리한다
        public void SetValue(int hp, int maxHp)
        {
            if (maxHp <= 0) return;
            if (hp == lastHp && maxHp == lastMaxHp) return;

            bool isFirst = lastMaxHp < 0;
            lastHp = hp;
            lastMaxHp = maxHp;
            float next = Mathf.Clamp01((float)hp / maxHp);

            if (isFirst) ApplyInstant(next); // [변경] SetInstant → ApplyInstant : SetInstant는 lastHp를 -1로 되돌려서 매번 "처음"이 되어 잔상이 안 나왔다
            else if (next < health) TakeDamage(next);
            else Heal(next);

            if (label != null) label.SetText($"{hp} / {maxHp}");
        }

        // 잔상 없이 바로 맞춘다 (새 보스). 다음 SetValue도 바로 맞춘다
        public void SetInstant(float rate)
        {
            ApplyInstant(rate); // [변경]
            lastHp = -1;
            lastMaxHp = -1;
        }

        // 새로 추가 : 무적이면 바를 회색으로 (데미지가 안 들어가는 걸 한눈에)
        public void SetLocked(bool locked)
        {
            isLocked = locked;
        }

        #endregion

        #region 내부 설정

        // 새로 추가 : 잔상 · 미리보기 없이 바로 맞춘다
        private void ApplyInstant(float rate)
        {
            health = shownFill = shownTrail = Mathf.Clamp01(rate);
            holdTimer = 0f;
            heldTime = 0f;
            Refresh();
        }

        private void TakeDamage(float next)
        {
            float before = health;
            health = next;
            if (shownTrail <= shownFill + 0.0001f) heldTime = 0f; // 잔상이 다 따라잡았으면 새로 시작
            shownFill = health;                                   // 메인 바는 즉시
            shownTrail = Mathf.Max(shownTrail, before);           // 잔상은 맞기 전 위치에 남긴다
            holdTimer = Mathf.Min(trailDelay, Mathf.Max(0f, maxHold - heldTime)); // 연타해도 총 대기는 maxHold까지

            // 피해량에 비례한 흔들림 (최대 체력의 30%면 최대)
            shakePower = Mathf.Clamp01((before - next) / 0.3f);
            shakeTimer = shakeTime;

            // 새로 추가 : 큰 피격이면 화면 테두리 번쩍 (초당 3회 이하)
            float now = Time.unscaledTime;
            if (before - next >= bigHitRate && (lastFlashTime < 0f || now - lastFlashTime >= FlashInterval))
            {
                lastFlashTime = now;
                flashTimer = flashTime;
            }
        }

        private void Heal(float next)
        {
            health = next;
            // [변경] 잔상을 메인 바로 당기던 줄 삭제 : 처치 회복 같은 작은 회복에 방금 맞은 잔상이 사라졌다
            //        (잔상은 미리보기 · 메인 바 아래에 깔려서 위로 튀어 보이지 않는다)
        }

        // 저체력 맥박 : 체력이 낮을수록 1Hz → 2Hz
        private void UpdateVignette(float deltaTime)
        {
            float lowness = lowThreshold > 0f ? Mathf.Clamp01(1f - shownFill / lowThreshold) : 0f;
            beatPhase += deltaTime * Mathf.Lerp(1f, 2f, lowness) * Mathf.PI * 2f;
            float pulse = 0.75f + 0.25f * Mathf.Sin(beatPhase);
            bool isLow = shownFill > 0f && shownFill <= lowThreshold;
            pulseWave = isLow ? 0.5f + 0.5f * Mathf.Sin(beatPhase) : 0f; // 새로 추가 : 바 밝기용
            if (flashTimer > 0f) flashTimer -= deltaTime;                 // 새로 추가
            if (lowVignette == null) return; // [변경] 맥박 계산 뒤로 옮김 (테두리 없는 보스 바도 바는 깜빡인다)

            float lowAlpha = isLow ? (0.35f + 0.65f * lowness) * pulse : 0f;
            float flashAlpha = flashTimer > 0f ? flashTimer / flashTime : 0f;          // 새로 추가
            lowVignette.alpha = Mathf.Max(lowAlpha, flashAlpha) * vignetteStrength;   // [변경] 큰 피격 번쩍임 · 세기
        }

        // 감쇠 사인 흔들림
        private void UpdateShake(float deltaTime)
        {
            if (shakeTarget == null) return;
            if (shakeTimer <= 0f) return;

            shakeTimer -= deltaTime;
            float rate = Mathf.Clamp01(shakeTimer / shakeTime);
            float offset = Mathf.Sin((1f - rate) * Mathf.PI * 8f) * shakeMaxPixel * shakePower * rate;
            shakeTarget.anchoredPosition = shakeOrigin + new Vector2(offset, 0f);
            if (shakeTimer <= 0f) shakeTarget.anchoredPosition = shakeOrigin;
        }

        private void Refresh()
        {
            fill.fillAmount = shownFill;
            if (trail != null) trail.fillAmount = shownTrail;
            if (healPreview != null) healPreview.fillAmount = health; // 메인 바 아래에 깔려서 늘어날 구간만 보인다

            // 새로 추가 : 원래 바 색은 처음 한 번 기억 (Awake 전에 불릴 수 있어서 여기서)
            if (hasBaseColor == false)
            {
                baseColor = fill.color;
                hasBaseColor = true;
            }

            // [변경] 체력 색 · 저체력 맥박 → 무적 회색 순으로 섞는다
            Color color = useHpColor ? GetHpColor(shownFill) : baseColor;
            // 새로 추가 : 저체력이면 바도 맥박에 맞춰 밝아진다 (색만으로 알리지 않는다)
            if (lowPulse && useHpColor) color = Color.Lerp(color, Color.white, pulseWave * 0.45f);
            fill.color = Color.Lerp(color, lockedColor, lockBlend); // 새로 추가 : 무적이면 회색
        }

        // 초록 → 노랑 → 빨강 (저체력 기준 아래는 빨강)
        private Color GetHpColor(float rate)
        {
            if (rate <= lowThreshold) return lowColor;
            float t = Mathf.InverseLerp(lowThreshold, 1f, rate);
            return t < 0.5f ? Color.Lerp(lowColor, midColor, t * 2f) : Color.Lerp(midColor, highColor, (t - 0.5f) * 2f);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
