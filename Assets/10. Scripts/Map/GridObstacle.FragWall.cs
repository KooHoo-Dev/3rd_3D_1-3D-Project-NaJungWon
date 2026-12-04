using DG.Tweening;
using UnityEngine;
using UnluckSoftware;

namespace PROJECT3D
{
    // 바닥에서 솟아오르는 조각 벽 (벽 생성 스킬이 만든다)
    //  - 솟기 : 몹 출현처럼 땅속에서 올라온다. 칸 막기 · 밀어내기 · 다시 굽기는 부모(GridObstacle)가 한다
    //  - 부서짐 : 돌진몹이 막히면 Remove → 조각(FraggedController)을 전부 떨어뜨리고 fragDisableTime 뒤 비활성화
    //  - 유지 시간이 끝나면 땅속으로 내려가며 사라진다
    //  구성 : 루트(이 컴포넌트 + BoxCollider, Obstacle 레이어 = 격자가 막힌 칸으로 굽는다)
    //         └ 자식 : Fragmented Objects 패키지의 벽 프리팹 (Default 레이어 = 격자 굽기에 안 걸린다)
    //  풀을 쓰지 않는다 : FraggedChild가 처음 월드 위치를 기억해서 다른 자리에 다시 쓰면 조각이 엉뚱한 곳으로 돌아간다
    [RequireComponent(typeof(BoxCollider))]
    public class FragWallGridObstacle : GridObstacle
    {
        [Header("벽 설정")]
        [SerializeField] private float riseDepth        = 0.3f; // 벽 높이보다 이만큼 더 아래에서 올라온다 (꼭대기까지 땅에 묻히게)
        [SerializeField] private float sinkDuration     = 0.6f; // 유지 시간이 끝나 내려가는 시간
        [SerializeField] private float fragDisableTime  = 3f;   // 부서진 뒤 조각과 함께 비활성화되기까지 (초)
        [SerializeField] private bool  fitColliderToMesh = true; // 켜면 자식 메시 크기에 맞춰 BoxCollider 크기를 정한다

        // 내부 설정
        private BoxCollider       blockCollider;  // 칸을 막는 콜라이더 (Obstacle 레이어)
        private FraggedController fragController; // 패키지 벽 (조각 떨어뜨리기)
        private Bounds            standArea;      // 다 올라왔을 때 차지하는 영역 (월드 축 상자)
        private float             lifeTimer;      // 남은 유지 시간
        private bool              hasLifeTime;    // 유지 시간이 있는지 (없으면 부서질 때까지)
        private float             disableTimer;   // 부서진 뒤 비활성화까지 남은 시간
        private bool              isBroken;       // 부서졌는지
        private bool              isSinking;      // 내려가는 중인지

        // 칸 막기 / 밀어내기 / 다시 굽기 / 돌진몹 찾기 모두 다 올라온 자리 기준 (올라오는 중의 위치가 아니라)
        protected override Bounds Area => standArea;

        #region UnityMethod

        private void Awake()
        {
            blockCollider = GetComponent<BoxCollider>();
            fragController = GetComponentInChildren<FraggedController>();
            if (fitColliderToMesh) FitColliderToMesh();
            standArea = GetColliderWorldBounds(); // 씬에 직접 놓아 Rise를 안 부른 경우용 (스킬은 Rise에서 다시 잰다)
        }

        private void Update()
        {
            float deltaTime = WorldClock.Instance != null ? WorldClock.Instance.DeltaTime : Time.deltaTime;

            if (isBroken)
            {
                disableTimer -= deltaTime;
                if (disableTimer <= 0f) Disable();
                return;
            }

            if (isSinking || hasLifeTime == false) return;
            lifeTimer -= deltaTime;
            if (lifeTimer <= 0f) Sink();
        }

        private void OnDisable()
        {
            transform.DOKill();
        }

        #endregion

        #region 외부 설정

        // 만든 직후(Start 전에) 스킬이 부른다. standPosition = 다 올라왔을 때 위치(바닥), lifeTime 0 이하 = 부서질 때까지
        public void Rise(Vector3 standPosition, Quaternion rotation, float lifeTime)
        {
            transform.SetPositionAndRotation(standPosition, rotation);
            standArea = GetColliderWorldBounds(); // 다 올라온 자리에서 영역을 먼저 잰다

            hasLifeTime = lifeTime > 0f;
            lifeTimer = lifeTime;

            // 땅속에서 시작 → 부모의 riseTime 동안 올라온다 (부모는 그 시간이 지나면 다시 굽는다)
            transform.position = standPosition + Vector3.down * (standArea.size.y + riseDepth);
            transform.DOKill();
            transform.DOMoveY(standPosition.y, Mathf.Max(riseTime, 0.01f))
                .SetEase(Ease.OutCubic);
        }

        // 새로 추가 : 벽이 차지할 상자 (이 오브젝트 기준 좌표). 스킬이 프리팹에 불러 조준 미리보기 크기로 쓴다
        //  실제 BoxCollider와 같은 규칙 (fitColliderToMesh면 메시 크기, 아니면 콜라이더 값)
        public Bounds GetLocalBlockBounds()
        {
            if (fitColliderToMesh && TryGetLocalMeshBounds(out Bounds meshBounds)) return meshBounds;

            BoxCollider box = GetComponent<BoxCollider>();
            return new Bounds(box.center, box.size);
        }

        // 돌진몹이 막혔을 때 부른다 (EnemyController.Dash.BreakObstacleAhead) → 조각을 전부 떨어뜨린다
        public override void Remove()
        {
            if (isBroken) return;
            isBroken = true;
            isSinking = false;

            transform.DOKill();            // 올라오는 / 내려가는 중이면 그 자리에서 멈춤
            blockCollider.enabled = false; // 다시 굽기 전에 꺼야 칸이 열린다
            ReleaseArea();

            if (fragController != null) fragController.FragAll();
            disableTimer = fragDisableTime;
        }

        #endregion

        #region 내부 설정

        // 유지 시간이 끝나면 칸을 열고 땅속으로 내려간다
        private void Sink()
        {
            isSinking = true;
            blockCollider.enabled = false;
            ReleaseArea();

            float bottomY = transform.position.y - (standArea.size.y + riseDepth);
            transform.DOKill();
            transform.DOMoveY(bottomY, Mathf.Max(sinkDuration, 0.01f))
                .SetEase(Ease.InCubic)
                .OnComplete(Disable);
        }

        // 비활성화 후 정리 (풀을 쓰지 않으므로 지운다)
        private void Disable()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        // 자식 메시(조각 + 원본 메시)를 모두 감싸는 크기로 BoxCollider를 맞춘다 (이 오브젝트 기준 좌표)
        private void FitColliderToMesh()
        {
            if (TryGetLocalMeshBounds(out Bounds local) == false) return;
            blockCollider.center = local.center;
            blockCollider.size = local.size;
        }

        // [변경] FitColliderToMesh에서 분리 : 자식 메시를 모두 감싸는 상자 (이 오브젝트 기준 좌표). 메시가 없으면 false
        private bool TryGetLocalMeshBounds(out Bounds local)
        {
            MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(true);
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            local = default;
            bool found = false;

            foreach (MeshFilter filter in filters)
            {
                if (filter.sharedMesh == null) continue;

                Bounds meshBounds = filter.sharedMesh.bounds;
                Matrix4x4 meshToLocal = toLocal * filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = GetCorner(meshBounds.center, meshBounds.extents, i);
                    Vector3 point = meshToLocal.MultiplyPoint3x4(corner);
                    if (found == false) { local = new Bounds(point, Vector3.zero); found = true; }
                    else local.Encapsulate(point);
                }
            }
            return found;
        }

        // BoxCollider를 지금 위치 / 회전으로 월드 축 상자로 (물리 동기화 없이 직접 계산)
        private Bounds GetColliderWorldBounds()
        {
            Matrix4x4 toWorld = transform.localToWorldMatrix;
            Vector3 extents = blockCollider.size * 0.5f;
            Bounds world = new Bounds(toWorld.MultiplyPoint3x4(blockCollider.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                world.Encapsulate(toWorld.MultiplyPoint3x4(GetCorner(blockCollider.center, extents, i)));
            return world;
        }

        // 상자 꼭짓점 8개 중 index번째
        private static Vector3 GetCorner(Vector3 center, Vector3 extents, int index)
        {
            return center + new Vector3(
                (index & 1) == 0 ? -extents.x : extents.x,
                (index & 2) == 0 ? -extents.y : extents.y,
                (index & 4) == 0 ? -extents.z : extents.z);
        }

        #endregion
    }
}
