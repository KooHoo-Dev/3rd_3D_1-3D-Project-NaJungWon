using System.Collections.Generic;
using UnityEngine;

namespace PROJECT3D
{
    // 카메라와 플레이어 사이를 가린 맵 오브젝트(Obstacle)를 반투명하게 한다 (메가봉크 방식)
    //  - 실제로 화면을 그리는 카메라(Camera.main = Cinemachine이 움직이는 카메라)에서 플레이어로 구를 쏜다
    //    → 평소 카메라 / 조준 카메라 / 둘 사이 전환 중 어디서든 지금 보이는 화면 기준
    //  - 이번 프레임에 맞은 FadeTarget만 투명, 지난 프레임에만 있던 것은 다시 불투명
    //  - Ground(땅 · 언덕)는 여기서 안 다룬다 → CameraController가 카메라를 당긴다
    //  - CameraController가 Awake에서 플레이어 루트에 붙인다 (플레이어 프리팹을 고치지 않게)
    public class CameraOccluder : MonoBehaviour
    {
        [Header("가림 검사 설정")]
        [SerializeField] private LayerMask fadeMask;            // 투명하게 할 레이어 (비우면 Obstacle)
        [SerializeField] private float     radius        = 0.6f; // 구 반지름 (플레이어 몸이 가려지는 폭)
        [SerializeField] private float     targetPadding = 0.6f; // 플레이어 바로 옆 물체는 빼려고 플레이어 앞에서 이만큼 일찍 멈춘다
        [SerializeField] private Vector3   targetOffset;         // 플레이어 위치에서 볼 곳 (플레이어 루트 = 몸 가운데라 기본 0)

        // 내부 설정
        private readonly RaycastHit[]       hits     = new RaycastHit[32];         // 미리 만든 버퍼 (GC 없음)
        private HashSet<FadeTarget>         current  = new HashSet<FadeTarget>();  // 이번 프레임에 가린 것
        private HashSet<FadeTarget>         previous = new HashSet<FadeTarget>();  // 지난 프레임에 가린 것
        private Transform                   cameraTransform;

        #region UnityMethod

        private void Awake()
        {
            if (fadeMask.value == 0) fadeMask = LayerMask.GetMask("Obstacle");
        }

        // 꺼지면 투명하던 것을 전부 되돌린다
        private void OnDisable()
        {
            foreach (FadeTarget fadeTarget in previous)
            {
                if (fadeTarget != null) fadeTarget.SetOccluded(false);
            }
            previous.Clear();
        }

        // 카메라가 움직인 뒤 (Cinemachine도 LateUpdate)
        private void LateUpdate()
        {
            if (cameraTransform == null)
            {
                Camera mainCamera = Camera.main;
                if (mainCamera == null) return;
                cameraTransform = mainCamera.transform;
            }

            FindOccluders();

            // 지난 프레임에만 있던 것 → 다시 불투명
            foreach (FadeTarget fadeTarget in previous)
            {
                if (fadeTarget != null && current.Contains(fadeTarget) == false) fadeTarget.SetOccluded(false);
            }

            // 이번 프레임 것 → 투명 (이미 투명하면 FadeTarget이 무시)
            foreach (FadeTarget fadeTarget in current) fadeTarget.SetOccluded(true);

            // 목록 바꾸기 (새로 만들지 않고 두 개를 번갈아 쓴다)
            HashSet<FadeTarget> temp = previous;
            previous = current;
            current = temp;
            current.Clear();
        }

        #endregion

        #region 내부 설정

        // 카메라 ↔ 플레이어 사이를 가린 FadeTarget을 current에 모은다
        // [변경] 한 방향 → 양방향 : 메쉬 콜라이더는 겉면만 있어서, 그 안에서 시작한 구 캐스트는 그 메쉬를 못 찾는다
        //  카메라가 바위 · 절벽 안으로 들어가면(Obstacle은 카메라를 안 당김) 카메라 → 플레이어로만 쏘면 그 바위가 안 잡혀서
        //  들어간 순간부터 투명이 풀렸다 → 플레이어 → 카메라로도 쏴서 카메라를 감싼 바위의 바깥면을 잡는다
        private void FindOccluders()
        {
            Vector3 cameraPosition = cameraTransform.position;
            Vector3 targetPosition = transform.position + targetOffset; // 플레이어 루트 (CameraController와 같은 오브젝트)
            Vector3 toTarget = targetPosition - cameraPosition;
            float length = toTarget.magnitude;
            float distance = length - targetPadding;
            if (distance <= 0f) return; // 카메라가 플레이어에 거의 붙어 있음
            Vector3 direction = toTarget / length;

            // 1. 카메라 → 플레이어 (플레이어 바로 앞 targetPadding은 빼서 옆에 붙은 물체는 안 잡는다)
            CollectHits(cameraPosition, direction, distance);

            // 2. 새로 추가 : 플레이어 앞 targetPadding 지점 → 카메라 (카메라를 감싼 물체)
            CollectHits(targetPosition - direction * targetPadding, -direction, distance);
        }

        // 새로 추가 : 구를 쏴서 맞은 FadeTarget을 current에 넣는다
        private void CollectHits(Vector3 from, Vector3 direction, float distance)
        {
            int count = Physics.SphereCastNonAlloc(from, radius, direction, hits, distance, fadeMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                FadeTarget fadeTarget = hits[i].collider.GetComponentInParent<FadeTarget>();
                if (fadeTarget != null) current.Add(fadeTarget); // 보이지 않는 경계 벽 등 FadeTarget이 없는 것은 무시
            }
        }

        #endregion
    }
}
