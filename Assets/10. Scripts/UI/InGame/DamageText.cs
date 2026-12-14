using TMPro;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (몹 머리 위 데미지 숫자. 3rd-3000 FPS 프로젝트 FloatingText 기반) =====
namespace PROJECT3D
{
    // 월드 좌표(몹 머리 위)를 매 프레임 화면 좌표로 바꿔서, 캔버스 위에서 떠오르는 숫자 UI
    //  - DamageTextSpawner가 풀에서 꺼내 캔버스 밑으로 옮긴 뒤 Set으로 내용을 넣는다
    //  - 시간은 WorldClock 기준 (일시정지 / 증강 선택 중에는 멈춘다)
    //  - [변경] UI Gallery "데미지 숫자" 기반 연출 : 팝(커졌다 제자리) → 화면 위로 감속 상승 → 마지막에만 흐려짐
    //           같은 몹의 이전 숫자는 새 숫자 높이만큼 위로 밀려서 겹치지 않는다 (PushUp)
    public class DamageText : MonoBehaviour, IObjectPoolItem
    {
        [SerializeField] private float riseSpeed = 0f; // [변경] 2 → 0 : 월드 상승 대신 화면 상승(risePixel)을 쓴다
        // ===== 새로 추가 : 연출 값 =====
        [SerializeField] private float popTime = 0.14f;   // 등장 팝 (0.6 → 1.15 → 1)
        [SerializeField] private float risePixel = 70f;   // 사는 동안 화면에서 올라가는 거리 (easeOutCubic)
        [SerializeField] private float fadeTime = 0.25f;  // 마지막 이 시간 동안만 흐려진다
        [SerializeField] private float pushSpeed = 18f;   // 밀어 올림을 따라가는 속도 (지수 감쇠)
        [SerializeField] private float shakePixel = 5f;   // 치명타 흔들림 진폭
        [SerializeField] private float shakeTime = 0.12f; // 치명타 흔들림 시간
        // ===== 새로 추가 끝 =====

        private TMP_Text text;
        private RectTransform rectTransform;
        private RectTransform canvasRect;   // 좌표 변환 기준 캔버스
        private Camera uiCamera;            // Overlay 캔버스면 null, Camera 캔버스면 그 카메라
        private Camera mainCamera;          // 월드 → 화면 변환용

        private Vector3 worldPosition;
        private float remainTime;
        // ===== 새로 추가 =====
        private float lifeTime;      // 전체 수명
        private float baseScale = 1f; // 범주 크기 배율 (치명타는 크게)
        private bool isShake;        // 치명타 흔들림
        private float pushTarget;    // 밀려 올라가야 할 높이(픽셀)
        private float pushOffset;    // 지금 밀린 높이
        private Color baseColor;
        public object Owner { get; private set; } // 누구 머리 위 숫자인지 (같은 주인끼리 밀어 올린다)
        public bool IsAlive => gameObject.activeSelf && remainTime > 0f;
        // ===== 새로 추가 끝 =====

        public string Key { get; set; }
        public GameObject GameObject => gameObject;

        #region UnityMethod

        private void Awake()
        {
            text = GetComponent<TMP_Text>();
            rectTransform = GetComponent<RectTransform>();
        }

        private void Update()
        {
            remainTime -= WorldClock.Instance.DeltaTime;
            if (remainTime <= 0f)
            {
                ReturnToPool();
                return;
            }

            worldPosition += Vector3.up * (riseSpeed * WorldClock.Instance.DeltaTime); // 월드 기준으로 떠오른다
            pushOffset = Mathf.Lerp(pushOffset, pushTarget, 1f - Mathf.Exp(-pushSpeed * WorldClock.Instance.DeltaTime)); // 새로 추가
            UpdateLook(); // 새로 추가 : 팝 · 흐려짐
            UpdatePosition();
        }

        #endregion

        #region 외부 설정

        // 출력할 내용 넣기. canvas = 이 글자가 올라갈 캔버스
        public void Set(Canvas canvas, Vector3 position, string content, float duration, Color color)
        {
            Set(canvas, position, content, duration, color, 1f, false, null); // [변경] 범주 없이 부르면 일반 숫자
        }

        // 새로 추가 : 범주 크기 배율 · 치명타 흔들림 · 주인(밀어 올리기 기준)까지
        public void Set(Canvas canvas, Vector3 position, string content, float duration, Color color, float scale, bool shake, object owner)
        {
            lifeTime = duration;
            baseScale = scale;
            isShake = shake;
            Owner = owner;
            pushTarget = 0f;
            pushOffset = 0f;
            baseColor = color;

            canvasRect = canvas.transform as RectTransform;
            uiCamera = (canvas.renderMode == RenderMode.ScreenSpaceOverlay) ? null : canvas.worldCamera;
            mainCamera = Camera.main;

            worldPosition = position;
            remainTime = duration;
            text.SetText(content);
            text.color = color;

            UpdateLook();     // 새로 추가
            UpdatePosition(); // 켜지는 첫 프레임부터 제자리에 보이게
        }

        // 새로 추가 : 새 숫자가 나왔으니 그 높이만큼 위로 비켜 준다
        public void PushUp(float pixel)
        {
            pushTarget += pixel;
        }

        public void ReturnToPool()
        {
            ObjectPoolManager.Instance.ReturnToPool(this);
        }

        #endregion

        #region 내부 설정

        // 월드 좌표 → 화면 좌표 → 캔버스 좌표
        private void UpdatePosition()
        {
            if (mainCamera == null || canvasRect == null) return;

            Vector3 screenPoint = mainCamera.WorldToScreenPoint(worldPosition);
            text.enabled = (screenPoint.z > 0f); // z < 0 = 카메라 뒤 → 안 그린다

            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, uiCamera, out Vector2 localPoint);

            // 새로 추가 : 화면 위로 감속 상승 + 밀려 올라간 높이 + 치명타 흔들림
            float age = lifeTime - remainTime;
            float t = lifeTime > 0f ? Mathf.Clamp01(age / lifeTime) : 1f;
            float rise = risePixel * (1f - (1f - t) * (1f - t) * (1f - t)); // easeOutCubic
            float shake = (isShake && age < shakeTime) ? Mathf.Sin(age / shakeTime * Mathf.PI * 6f) * shakePixel * (1f - age / shakeTime) : 0f;
            rectTransform.anchoredPosition = localPoint + new Vector2(shake, rise + pushOffset);
        }

        // ===== 새로 추가 : 팝 크기 · 마지막 흐려짐 =====
        private void UpdateLook()
        {
            float age = lifeTime - remainTime;

            // 팝 : 앞 절반 0.6 → 1.15 (easeOutCubic), 뒤 절반 1.15 → 1 (easeInOutSine)
            float pop = 1f;
            if (age < popTime)
            {
                float t = age / popTime;
                if (t < 0.5f)
                {
                    float a = t * 2f;
                    pop = Mathf.Lerp(0.6f, 1.15f, 1f - (1f - a) * (1f - a) * (1f - a));
                }
                else
                {
                    float b = (t - 0.5f) * 2f;
                    pop = Mathf.Lerp(1.15f, 1f, 0.5f - 0.5f * Mathf.Cos(b * Mathf.PI));
                }
            }
            rectTransform.localScale = Vector3.one * (pop * baseScale);

            // 마지막 fadeTime 동안만 흐려진다 (easeInQuad). 처음부터 흐려지면 읽을 시간이 줄어든다
            Color color = baseColor;
            if (remainTime < fadeTime)
            {
                float f = 1f - Mathf.Clamp01(remainTime / fadeTime);
                color.a = baseColor.a * (1f - f * f);
            }
            text.color = color;
        }
        // ===== 새로 추가 끝 =====

        #endregion
    }
}
// ===== 새로 추가 끝 =====
