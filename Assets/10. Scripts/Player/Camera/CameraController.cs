using DG.Tweening; // 새로 추가 : 카메라 흔들림
using Study.Utilities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PROJECT3D
{
    public class CameraController : MonoBehaviour
    {
        [Header("회전 설정")]
        [SerializeField] private float horizontalSensitivity = 1.0f; // 좌우 감도
        [SerializeField] private float verticalSensitivity   = 1.0f; // 위아래 감도
        [SerializeField] private float pitchAngleMin         = -60f; // 아래로 내려다보는 최대 각도
        [SerializeField] private float pitchAngleMax         = 60f;  // 위로 올려다보는 최대 각도
        [SerializeField] private float distance              = 4f;   // 캐릭터와 카메라의 거리(공전 반경)

        [Header("참조 설정")]
        [SerializeField] private Transform cameraPivot;        // 회전 중심
        [SerializeField] private Transform cameraTransform;    // 평소 카메라
        [SerializeField] private Transform aimCameraTransform; // 조준 카메라 (벽에 가리면 같이 당긴다. 비워 두면 안 함)

        // 벽 충돌 : 카메라와 캐릭터 사이에 벽이 있으면 캐릭터 쪽으로 붙는다
        // [변경] 땅 · 언덕(Ground)만 당긴다. 나무 · 바위 · 건물(Obstacle)은 안 당기고 CameraOccluder가 반투명하게 한다
        [Header("벽 충돌 설정")]
        [SerializeField] private LayerMask pullMask;                // 카메라를 당기는 레이어 (Ground만. 플레이어 / 몹 / Obstacle은 빼기) // [변경] obstacleMask → pullMask
        [SerializeField] private float     collisionRadius  = 0.3f; // 카메라 크기 (구로 쏴서 벽 모서리에 걸쳐도 안 파고들게)
        [SerializeField] private float     collisionPadding = 0.2f; // 벽에서 이만큼 띄운다
        [SerializeField] private float     minDistance      = 1f;   // 아무리 막혀도 캐릭터에서 이만큼은 떨어진다
        [SerializeField] private float     returnSpeed      = 6f;   // 벽이 없어졌을 때 원래 거리로 돌아가는 속도 (m/초)

        // 새로 추가 : 카메라 흔들림 (DoTween으로 오프셋 값만 흔들고, 벽 충돌로 정한 위치에 더한다)
        //  카메라 Transform에 직접 걸면 ApplyRotation / Cinemachine이 매 프레임 덮어써서 안 보인다
        [Header("흔들림 설정")]
        [SerializeField] private int shakeVibrato = 20; // 흔들리는 횟수 (클수록 잘게)

        // ===== 새로 추가 : 마우스 감도 배율 (설정 창에서 바꾸고 PlayerPrefs에 저장) =====
        //  마우스 1픽셀 = 감도(1) × 배율 도. 너무 민감하다는 피드백 → 기본 0.4
        public const float SensitivityMin = 0.05f;
        public const float SensitivityMax = 1f;
        public const float SensitivityDefault = 0.4f;
        private const string SensitivityKey = "MouseSensitivity";
        private static float sensitivityScale = -1f; // -1 : 아직 안 읽음

        public static float SensitivityScale
        {
            get
            {
                if (sensitivityScale < 0f) sensitivityScale = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, SensitivityDefault), SensitivityMin, SensitivityMax);
                return sensitivityScale;
            }
        }

        public static void SetSensitivityScale(float value)
        {
            sensitivityScale = Mathf.Clamp(value, SensitivityMin, SensitivityMax);
            PlayerPrefs.SetFloat(SensitivityKey, sensitivityScale);
            PlayerPrefs.Save();
        }
        // ===== 새로 추가 끝 =====

        // 외부 공개
        public static CameraController Main { get; private set; } // 새로 추가 : 내 카메라 (흔들림 요청용)
        public Quaternion YawRotation => Quaternion.Euler(0f, angleY, 0f); // 카메라 좌우 회전 (이동 방향 기준)

        // 내부 설정 : 회전
        private Vector2 mouseDelta = Vector2.zero; // 이번 프레임 마우스 이동량
        private float   angleX;                    // 위아래(pitch)
        private float   angleY;                    // 좌우(yaw)

        // 내부 설정 : 벽 충돌
        private float   currentDistance; // 지금 카메라 거리 (막히면 줄었다가 천천히 돌아간다)
        private Vector3 aimCameraOffset; // 조준 카메라의 원래 위치 (피벗 기준)

        // 새로 추가 : 내부 설정 : 흔들림
        private Vector3 shakeOffset;   // 지금 흔들림 (피벗 기준. z는 0)
        private Tween   shakeTween;
        private float   shakeStrength; // 지금 흔들림의 세기 (더 약한 요청은 무시)

        #region UnityMethod

        // 원래 거리 / 조준 카메라 위치 기억
        private void Awake()
        {
            Main = this; // 새로 추가
            currentDistance = distance;
            if (aimCameraTransform != null) aimCameraOffset = aimCameraTransform.localPosition;

            // 새로 추가 : 가린 나무 · 바위 반투명 (프리팹에 없으면 붙인다)
            if (GetComponent<CameraOccluder>() == null) gameObject.AddComponent<CameraOccluder>();
        }

        // 새로 추가
        private void OnDestroy()
        {
            shakeTween?.Kill();
            if (Main == this) Main = null;
        }

        private void LateUpdate()
        {
            UpdateAngle();
            mouseDelta = Vector2.zero;

            ApplyRotation();
        }

        #endregion

        #region 외부 설정

        public Vector3 GetAimDirection()
        {
            return Quaternion.Euler(angleX, angleY, 0f) * Vector3.forward;
        }

        public void SetMouseDelta(Vector2 mouseValue)
        {
            mouseDelta = mouseValue;
        }

        // 새로 추가 : 카메라 흔들림 (큰 공격 · 날아감 등). strength = 흔들리는 최대 거리(m)
        //  흔들리는 중에 더 센 요청만 새로 시작하고, 약한 요청은 무시한다 (작은 피격이 큰 흔들림을 끊지 않게)
        //  히트스톱 / 일시정지 중에도 흔들리게 실제 시간으로 돈다
        public void Shake(float duration, float strength)
        {
            if (duration <= 0f || strength <= 0f) return;
            if (shakeTween != null && shakeTween.IsActive() && strength < shakeStrength) return;

            shakeTween?.Kill();
            shakeOffset = Vector3.zero;
            shakeStrength = strength;
            shakeTween = DOTween.Shake(() => shakeOffset, x => shakeOffset = x, duration,
                    new Vector3(strength, strength, 0f), shakeVibrato, 90f, true) // 앞뒤(z)는 거의 안 보여서 흔들지 않는다
                .SetUpdate(true)
                .OnComplete(() =>
                {
                    shakeOffset = Vector3.zero;
                    shakeStrength = 0f;
                });
        }

        #endregion

        #region 내부 설정

        private void UpdateAngle()
        {
            angleX -= mouseDelta.y * verticalSensitivity * SensitivityScale;   // [변경] 설정 창 배율 곱하기
            angleY += mouseDelta.x * horizontalSensitivity * SensitivityScale; // [변경]
            angleX = Mathf.Clamp(angleX, pitchAngleMin, pitchAngleMax);
        }

        private void ApplyRotation()
        {
            cameraPivot.rotation = Quaternion.Euler(angleX, angleY, 0f);

            // 벽에 막히면 캐릭터 쪽으로 붙는다 : 막힐 때는 바로 당기고 (벽 뒤가 안 보이게), 풀리면 천천히 돌아간다
            float allowed = GetAllowedDistance(new Vector3(0f, 0f, -distance));
            if (allowed < currentDistance) currentDistance = allowed;
            else currentDistance = Mathf.MoveTowards(currentDistance, allowed, returnSpeed * Time.unscaledDeltaTime);
            cameraTransform.localPosition = new Vector3(0f, 0f, -currentDistance) + shakeOffset; // [변경] 흔들림 더하기

            // 조준 카메라도 막히면 같은 방향으로 당긴다 (조준은 정확해야 해서 바로 맞춘다)
            if (aimCameraTransform != null)
            {
                float aimDistance = GetAllowedDistance(aimCameraOffset);
                aimCameraTransform.localPosition = aimCameraOffset.normalized * aimDistance + shakeOffset; // [변경] 흔들림 더하기
            }
        }

        // 피벗에서 localOffset 쪽으로 구를 쏴서, 벽에 안 닿고 갈 수 있는 거리 (안 막히면 원래 거리)
        private float GetAllowedDistance(Vector3 localOffset)
        {
            float length = localOffset.magnitude;
            if (length <= 0.01f) return length;

            Vector3 direction = cameraPivot.rotation * (localOffset / length);
            if (Physics.SphereCast(cameraPivot.position, collisionRadius, direction, out RaycastHit hit, length, pullMask, QueryTriggerInteraction.Ignore)) // [변경] pullMask
                return Mathf.Max(minDistance, hit.distance - collisionPadding);

            return length;
        }

        #endregion
    }
}
