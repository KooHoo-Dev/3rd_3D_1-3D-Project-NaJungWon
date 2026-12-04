using UnityEngine;

namespace PROJECT3D
{
    // 벽 생성 스킬 : 화면 중앙이 가리키는 바닥(사거리 밖이면 최대 사거리 지점의 바닥)에 벽을 솟아오르게 한다
    //  - 벽은 시전자를 바라보게 선다 (벽의 넓은 면이 시전자 쪽)
    //  - 솟기 / 칸 막기 / 부서짐(돌진몹) / 사라짐은 벽(FragWallGridObstacle)이 한다
    //  - 유지 시간 = wallDuration × 지속시간 증가 (0 이하 = 부서질 때까지)
    public class WallSkill : UnitSkill
    {
        [Header("벽 생성 설정")]
        [SerializeField] private FragWallGridObstacle wallPrefab;   // 솟아오를 벽
        [SerializeField] private float     maxRange     = 12f;      // 플레이어에서 최대 사거리 (수평 거리)
        [SerializeField] private LayerMask groundMask;              // 화면 중앙 Ray가 맞을 바닥 레이어
        [SerializeField] private float     wallDuration = 8f;       // 벽 유지 시간 (초. 0 이하 = 부서질 때까지)
        [SerializeField] private float     yawOffset    = 0f;       // 벽 모델 방향 보정 (넓은 면이 시전자를 안 보면 90 등)

        [Header("조준 중 예상 위치 설정 (없으면 표시 안 함)")]
        [SerializeField] private GameObject previewPrefab; // 처음 조준할 때 하나만 만들어 두고 켜고 끈다 (가운데 기준 1×1×1 상자. SkillRange_Box)

        // 내부 설정
        private GameObject preview;           // 만들어 둔 예상 위치 (조준 중에만 켠다)
        private Bounds     wallLocalBounds;   // 새로 추가 : 벽이 차지할 상자 (벽 기준 좌표. 미리보기 크기 / 위치)

        #region 외부 설정

        #region 조준 중 예상 위치

        // 조준 중 매 프레임 : 지금 카메라 기준으로 벽이 설 자리 / 방향
        public override void UpdateAim()
        {
            if (previewPrefab == null || wallPrefab == null) return;

            // [변경] 처음 한 번 : 미리보기를 만들고 벽 크기를 잰다 (벽 프리팹의 메시 / 콜라이더 기준)
            if (preview == null)
            {
                preview = Instantiate(previewPrefab);
                wallLocalBounds = wallPrefab.GetLocalBlockBounds();
                preview.transform.localScale = wallLocalBounds.size;
            }

            bool hasRay = MakeScreenCenterRay(out Ray ray); // 사용할 때와 같은 방식 (지금 카메라)
            Vector3 point = FindGroundPoint(hasRay, ray, Owner.transform.forward, maxRange, groundMask);
            Quaternion rotation = GetWallRotation(point, Owner.transform.forward);

            // [변경] 벽이 다 올라왔을 때 자리 그대로 (상자 가운데 = 바닥 지점 + 벽 기준 가운데를 돌린 것)
            preview.transform.SetPositionAndRotation(point + rotation * wallLocalBounds.center, rotation);
            if (preview.activeSelf == false) preview.SetActive(true);
        }

        public override void EndAim()
        {
            if (preview != null) preview.SetActive(false);
        }

        private void OnDestroy()
        {
            if (preview != null) Destroy(preview);
        }

        #endregion

        #region 스킬 사용

        protected override void Use(Vector3 aimDirection)
        {
            if (wallPrefab == null)
            {
                Debug.LogWarning("[WallSkill] 벽 프리팹이 없습니다.", this);
                return;
            }

            bool hasRay = TryGetScreenCenterRay(out Ray ray); // 사용한 순간 저장해 둔 Ray
            Vector3 point = FindGroundPoint(hasRay, ray, aimDirection, maxRange, groundMask);
            Quaternion rotation = GetWallRotation(point, aimDirection);

            // 몸을 시전 지점 쪽으로 돌린다 (수평만. 지점 폭발 스킬과 같은 방식)
            Vector3 flatDirection = point - Owner.transform.position;
            flatDirection.y = 0f;
            if (flatDirection.sqrMagnitude > 0.01f) Owner.transform.rotation = Quaternion.LookRotation(flatDirection);

            float lifeTime = wallDuration > 0f ? wallDuration * DurationRate : 0f;
            FragWallGridObstacle wall = Instantiate(wallPrefab); // 풀 X (벽 주석 참고)
            wall.Rise(point, rotation, lifeTime);
        }

        #endregion

        #endregion

        #region 내부 설정

        // 벽 방향 : 시전자 → 벽 자리 방향을 앞(Z)으로. 발밑에 쓰면 받은 방향
        private Quaternion GetWallRotation(Vector3 point, Vector3 aimDirection)
        {
            Vector3 forward = point - Owner.transform.position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
            {
                forward = aimDirection;
                forward.y = 0f;
            }
            if (forward.sqrMagnitude < 0.0001f) forward = Owner.transform.forward;

            return Quaternion.LookRotation(forward.normalized) * Quaternion.Euler(0f, yawOffset, 0f);
        }

        #endregion
    }
}
