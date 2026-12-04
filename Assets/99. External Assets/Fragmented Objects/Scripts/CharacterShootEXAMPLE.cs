using UnityEngine;
using Study.Utilities;

namespace UnluckSoftware
{
    // 화면 가운데로 광선을 쏴서 맞은 조각(FraggedChild)에 피해를 준다. 왼쪽 버튼을 누르고 있으면 연사
    public class CharacterShootEXAMPLE : MonoBehaviour
    {
        // [변경] InvokeRepeating + 누름/뗌 깃발 → Update에서 "누르고 있는지"를 직접 보고 타이머로 연사
        //  - 누름(Down) 신호를 놓치면(게임 창 첫 클릭 등) 깃발이 안 켜져서 발사가 안 되던 문제
        //  - 짧게 클릭하면 0.05초 반복 사이에 떼어 버려 한 발도 안 나가던 문제 → 누른 순간 바로 한 발
        [SerializeField] private float fireInterval = 0.05f;   // 새로 추가 : 연사 간격 (초)
        [SerializeField] private float damage = 1f;            // 새로 추가 : 한 발 피해 (조각 hitPoints는 hitPointDecrease × 이 값만큼 준다)
        [SerializeField] private float maxDistance = 500f;     // 새로 추가 : 사거리
        [SerializeField] private LayerMask hitMask = Physics.DefaultRaycastLayers; // 새로 추가 : 맞출 레이어
        [SerializeField] private bool drawDebugRay = true;     // 새로 추가 : Scene 창에 광선 표시

        private float fireTimer;                                // 새로 추가 : 다음 발사까지 남은 시간
        private Camera aimCamera;                               // 새로 추가 : 조준 카메라 (자식 카메라 우선)
        private readonly RaycastHit[] hitBuffer = new RaycastHit[16]; // 새로 추가 : 광선 결과 (재사용)

        public void Start()
        {
            // [변경] Camera.main 매번 찾기 → 시작할 때 한 번 (자식 카메라가 없으면 Camera.main)
            aimCamera = GetComponentInChildren<Camera>();
            if (aimCamera == null) aimCamera = Camera.main;
            if (aimCamera == null) Debug.LogError("[CharacterShootEXAMPLE] 조준할 카메라가 없습니다.", this);
        }

        public void Update()
        {
            if (fireTimer > 0f) fireTimer -= Time.deltaTime;

            // [변경] GetMouseButtonDown/Up 깃발 → 누르고 있는 동안 간격마다 발사
            if (SimpleInput.GetMouseButton(SimpleInput.MouseButton.Left) == false) return;
            if (fireTimer > 0f) return;

            fireTimer = fireInterval;
            Shoot();
        }

        public void Shoot()
        {
            if (aimCamera == null) return;

            Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (TryGetHit(ray, out RaycastHit hit) == false)
            {
                if (drawDebugRay) Debug.DrawRay(ray.origin, ray.direction * maxDistance, Color.red, 0.2f);
                return;
            }
            if (drawDebugRay) Debug.DrawLine(ray.origin, hit.point, Color.green, 0.2f);

            // [변경] SendMessage만 → 조각이면 바로 Damage 호출, 아니면 기존처럼 SendMessage
            FraggedChild frag = hit.collider.GetComponent<FraggedChild>();
            if (frag != null) frag.Damage(damage);
            else hit.collider.gameObject.SendMessage("Damage", damage, SendMessageOptions.DontRequireReceiver);
        }

        // 새로 추가 : 가장 가까운 맞은 대상 (내 몸 콜라이더 · 트리거는 건너뜀)
        //  - 플레이어 CharacterController나 트리거에 먼저 맞아 조각까지 못 가는 경우 방지
        private bool TryGetHit(Ray ray, out RaycastHit result)
        {
            result = default;
            int count = Physics.RaycastNonAlloc(ray, hitBuffer, maxDistance, hitMask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.collider.transform.IsChildOf(transform.root)) continue;
                if (hit.distance >= nearest) continue;
                nearest = hit.distance;
                result = hit;
                found = true;
            }
            return found;
        }
    }
}
