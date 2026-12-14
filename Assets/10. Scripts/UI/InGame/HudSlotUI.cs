using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PROJECT3D
{
    // 인게임 하단 캐릭터 정보의 아이콘 칸 하나 (패시브 / 스킬 / 무기 / 능력치 공용)
    // [아이콘, 쿨타임 글자, 레벨 글자]
    // - 무기/능력치 : 레벨 숫자 (증강이 없으면 빈 글자)
    // - 스킬        : E / Q 고정
    // - 패시브      : 레벨 칸 없음 (levelText가 비어 있음)
    // [변경] levelRoot를 끄고 켜지 않고, 글자만 바꾼다
    public class HudSlotUI : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text cooldownText;
        [SerializeField] private TMP_Text levelText; // 레벨 칸이 없는 칸(패시브)은 비워둔다

        // ===== 새로 추가 : 쿨다운 연출 (UI Gallery "스킬 쿨다운" 기반. 없으면 글자만) =====
        [Header("쿨다운 연출")]
        [SerializeField] private Image cooldownMask; // 원형 덮개 (Filled · Radial 360 · Origin Top). 남은 비율만큼 덮는다
        [SerializeField] private Image readyRing;    // 준비 완료 고리 (한 번 번쩍이고 사라진다)
        [SerializeField] private float readyPopTime = 0.18f;  // 준비 완료 팝 (1 → 1.08 → 1)
        [SerializeField] private float readyRingTime = 0.35f; // 고리가 커지며 사라지는 시간

        private float lastRemain;        // 직전 남은 쿨다운 (0이 되는 순간 = 준비 완료)
        private int lastShownTenth = -1; // 직전에 쓴 글자 (0.1초 단위. 바뀔 때만 다시 쓴다)
        private float readyTimer;        // 준비 완료 연출 남은 시간
        // ===== 새로 추가 끝 =====

        #region UnityMethod

        // 새로 추가 : 준비 완료 연출 (실제 시간. 짧아서 일시정지와 상관없이 끝까지)
        private void Update()
        {
            if (readyTimer <= 0f) return;

            readyTimer -= Time.unscaledDeltaTime;
            float popRate = 1f - Mathf.Clamp01((readyTimer - (readyRingTime - readyPopTime)) / readyPopTime); // 0 → 1
            float scale = popRate < 1f ? 1f + 0.08f * Mathf.Sin(popRate * Mathf.PI) : 1f;
            transform.localScale = Vector3.one * scale;

            if (readyRing != null)
            {
                float ringRate = 1f - Mathf.Clamp01(readyTimer / readyRingTime); // 0 → 1
                readyRing.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.3f, ringRate);
                Color color = readyRing.color;
                color.a = 1f - ringRate;
                readyRing.color = color;
                if (readyTimer <= 0f) readyRing.enabled = false;
            }

            if (readyTimer <= 0f) transform.localScale = Vector3.one;
        }

        #endregion

        #region 외부 설정

        #region 아이콘

        // 빈 칸 : 아이콘 끄고 글자 지우기 (레벨 칸 자체는 그대로 보인다)
        public void SetEmpty()
        {
            icon.enabled = false;
            cooldownText.SetText("");
            SetLevelText(""); // [변경] HideLevel() → 빈 글자
        }

        public void SetIcon(Sprite sprite)
        {
            icon.sprite = sprite;
            icon.enabled = sprite != null;
        }

        #endregion

        #region 레벨

        // 무기/능력치 증강 레벨
        public void SetLevel(int level)
        {
            SetLevelText(level.ToString());
        }

        // ===== 새로 추가 : 레벨 칸 글자 (스킬은 "E" / "Q") =====
        public void SetLevelText(string text)
        {
            if (levelText == null) return; // 패시브처럼 레벨 칸이 없는 칸
            levelText.SetText(text);
        }
        // ===== 새로 추가 끝 =====

        #endregion

        #region 쿨타임

        // 남은 쿨타임(초). 0이면 글자를 지운다
        public void SetCooldown(float remain)
        {
            SetCooldown(remain, 0f); // [변경] 전체 시간을 모르면 덮개 없이 글자만
        }

        // ===== 새로 추가 : 남은 시간 + 전체 시간 → 원형 덮개 · 올림 글자 · 준비 완료 연출 =====
        //  글자 : 3초 이상은 정수, 3초 미만은 0.1초 단위. 둘 다 올림 (0.7초 남았는데 "0"이 보이면 눌렀다가 거부당한다)
        public void SetCooldown(float remain, float total)
        {
            if (cooldownMask != null)
            {
                float rate = (total > 0f && remain > 0f) ? Mathf.Clamp01(remain / total) : 0f;
                cooldownMask.fillAmount = rate;
                cooldownMask.enabled = rate > 0f;
            }

            int tenth = remain > 0f ? Mathf.CeilToInt(remain * 10f) : 0;
            if (tenth >= 30) tenth = Mathf.CeilToInt(remain) * 10; // 3초 이상은 초 단위로 올림
            if (tenth != lastShownTenth)
            {
                lastShownTenth = tenth;
                if (tenth <= 0) cooldownText.SetText("");
                else if (tenth >= 30) cooldownText.SetText((tenth / 10).ToString());
                else cooldownText.SetText((tenth / 10f).ToString("0.0"));
            }

            if (lastRemain > 0f && remain <= 0f && total > 0f) PlayReady(); // 방금 준비 완료
            lastRemain = remain;
        }

        // 준비 완료 : 슬롯이 살짝 튀고 고리가 한 번 번쩍인다
        private void PlayReady()
        {
            readyTimer = readyRingTime;
            if (readyRing != null) readyRing.enabled = true;
        }
        // ===== 새로 추가 끝 =====

        #endregion

        #endregion
    }
}
