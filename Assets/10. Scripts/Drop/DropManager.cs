using UnityEngine;

// ===== [변경] 파일 전체 : ExpOrbSpawner.cs → Drop/DropManager.cs, class ExpOrbSpawner → DropManager =====
//  - .meta(GUID)는 그대로라 씬에 붙어 있던 ExpOrbSpawner 컴포넌트와 인스펙터 값(구슬 프리팹 등)은 유지된다
//  - 경험치구 드랍은 기존 그대로, drops.tsv 드랍(회복구 / 자석구 / 상자)과 외부 생성 함수를 새로 추가
namespace PROJECT3D
{
    // 몹이 죽으면(Enemy.OnAnyDied) 그 자리에 드랍 아이템을 풀에서 꺼내 놓는다
    // 인게임 씬에 하나 두고 경험치구 프리팹을 넣는다
    //  1. 경험치구 : 항상. 일정 확률(ExpManager.BigOrbChance)로 경험치가 많은 큰 구슬
    //  2. 새로 추가 : drops.tsv의 줄마다 확률로 (회복구 / 자석구)
    //  3. 새로 추가 : 구조물 이벤트 등 몹 밖에서도 SpawnPickup / SpawnChest로 같은 방식으로 생성
    //  4. 새로 추가 : 등급별 상자 (엘리트 / 중간보스. 무기상자는 Enemy.HasWeaponChest 개체만)
    // 공중몹이 죽으면 공중에서 생겨서 그 칸의 바닥까지 떨어진다 (상자는 바로 바닥에)
    public class DropManager : MonoBehaviour
    {
        [SerializeField] private ExpPickup orbPrefab;        // [변경] ExpOrb → ExpPickup : 기본 구슬
        [SerializeField] private ExpPickup bigOrbPrefab;     // [변경] ExpOrb → ExpPickup : 큰 구슬 (색/크기만 다른 프리팹)
        [SerializeField] private float bigOrbMultiplier = 5f; // 큰 구슬 경험치 배수
        [SerializeField] private float spawnHeight = 0.5f;    // 떨어진 뒤 바닥에서 띄울 높이
        [SerializeField] private float scatterRadius = 0.8f;  // 새로 추가 : 표 드랍은 경험치구와 겹치지 않게 이 반경 안에 흩뿌린다

        // ===== 새로 추가 : 등급별 상자 =====
        [Header("상자 (엘리트 / 중간보스)")]
        [SerializeField] private Chest augmentChest;     // 엘리트 / 중간보스 기본 상자
        [SerializeField] private Chest weaponChest;      // 무기상자를 가진 중간보스 (Enemy.HasWeaponChest, waves.tsv의 WeaponChest 줄에서 한 마리)
        // ===== 새로 추가 끝 =====

        public static DropManager Instance { get; private set; } // 새로 추가 : 구조물 이벤트 등에서 생성 요청용

        #region UnityMethod

        // 새로 추가
        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(this);
        }

        private void OnEnable()
        {
            Enemy.OnAnyDied += HandleEnemyDied;
        }

        private void OnDisable()
        {
            Enemy.OnAnyDied -= HandleEnemyDied;
        }

        // 새로 추가
        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        #endregion

        #region 외부 설정

        // ===== 새로 추가 : 몹 밖에서 생성 (구조물 이벤트 등) =====

        // 자동 흡수 아이템 생성 (position 높이에서 바닥까지 떨어진다)
        public Pickup SpawnPickup(Pickup prefab, Vector3 position, float value)
        {
            if (prefab == null) return null;

            Pickup pickup = ObjectPoolManager.Instance.GetObjectOrNull(prefab.gameObject) as Pickup;
            if (pickup == null) return null;

            // [변경] 바닥 + spawnHeight보다 낮으면(지상몹 발밑 · 땅속 출현 중) 그 높이로 올려서 생성 → 구슬이 땅에 박히지 않게
            float landY = GetLandY(position);
            if (position.y < landY) position.y = landY;

            pickup.transform.position = position;
            pickup.Init(value, landY);
            pickup.gameObject.SetActive(true);
            return pickup;
        }

        // 상자 생성 (바로 그 칸의 바닥에)
        public Chest SpawnChest(Chest prefab, Vector3 position)
        {
            if (prefab == null) return null;

            Chest chest = ObjectPoolManager.Instance.GetObjectOrNull(prefab.gameObject) as Chest;
            if (chest == null) return null;

            chest.gameObject.SetActive(true); // 켠 뒤에 연출 시작 (꺼진 상태에서는 DoTween이 안 돈다)
            chest.Spawn(GetGroundPosition(position));
            return chest;
        }

        // ===== 새로 추가 끝 =====

        #endregion

        #region 내부 설정

        private void HandleEnemyDied(Enemy enemy)
        {
            DropExp(enemy);       // [변경] 기존 내용을 함수로 분리
            DropFromTable(enemy); // 새로 추가
            DropChest(enemy);     // 새로 추가 : 등급별 상자
        }

        // ===== 새로 추가 : 등급별 상자 =====
        // 일반 : 없음 / 엘리트 : 증강상자 / 중간보스 : 증강상자 (무기상자 개체면 무기상자) / 보스 : 없음 (잡으면 끝)
        private void DropChest(Enemy enemy)
        {
            if (enemy.Def == null) return;

            switch (enemy.Def.EnemyGrade)
            {
                case EnemyGrade.Elite:
                    SpawnChest(augmentChest, enemy.transform.position);
                    break;

                case EnemyGrade.MiniBoss:
                    // 무기상자를 줄지는 소환할 때 정해진다 (waves.tsv의 WeaponChest 줄 → 무리 중 한 마리)
                    SpawnChest(enemy.HasWeaponChest ? weaponChest : augmentChest, enemy.transform.position);
                    break;
            }
        }
        // ===== 새로 추가 끝 =====

        // [변경] 기존 HandleEnemyDied 내용 그대로 (경험치구)
        private void DropExp(Enemy enemy)
        {
            if (enemy.Exp <= 0) return; // 경험치 없는 몹 (더미 등)

            bool isBig = Random.value < ExpManager.Instance.GetBigOrbChance();

            ExpPickup prefab = orbPrefab;
            float exp = enemy.Exp;
            if (isBig && bigOrbPrefab != null) // 큰 구슬 프리팹을 아직 안 넣었으면 기본 구슬로
            {
                prefab = bigOrbPrefab;
                exp = enemy.Exp * bigOrbMultiplier;
            }

            SpawnPickup(prefab, enemy.transform.position, exp); // [변경] 생성 부분은 SpawnPickup으로 (몹이 죽은 자리, 공중몹이면 공중)
        }

        // ===== 새로 추가 : drops.tsv 드랍 =====
        private void DropFromTable(Enemy enemy)
        {
            DropTable table = TableLoader.Instance.DropTable;
            if (table == null || enemy.Def == null) return;

            for (int i = 0; i < table.All.Count; i++)
            {
                DropDef def = table.All[i];
                if (def.IsFor(enemy.Def.ID) == false) continue;
                if (Random.value >= def.Chance) continue;

                Vector3 position = enemy.transform.position + GetScatterOffset();

                // 프리팹에 붙은 컴포넌트로 자동 흡수 / 상호작용을 구분한다
                if (def.Prefab.TryGetComponent(out Pickup pickup)) SpawnPickup(pickup, position, def.Value);
                else if (def.Prefab.TryGetComponent(out Chest chest)) SpawnChest(chest, position);
                else Debug.LogWarning($"[DropManager] {def.Name} 프리팹에 Pickup / Chest가 없습니다");
            }
        }

        private Vector3 GetScatterOffset()
        {
            Vector2 circle = Random.insideUnitCircle * scatterRadius;
            return new Vector3(circle.x, 0f, circle.y);
        }

        // 그 칸의 바닥 위치 (맵 밖이면 그대로)
        private Vector3 GetGroundPosition(Vector3 position)
        {
            Tile tile = MapGrid.Instance.Grid.GetTileOrNull(position);
            if (tile != null) position.y = tile.GroundHeight;
            return position;
        }
        // ===== 새로 추가 끝 =====

        // 떨어질 높이 = 이 칸의 바닥 높이 + spawnHeight (맵 밖이면 그대로)
        // [변경] 지금 위치보다 높아도 그 높이를 돌려준다 (전에는 지금 위치를 돌려줘서 발밑에서 죽은 지상몹의 구슬이 바닥 높이에 박혔다)
        private float GetLandY(Vector3 position)
        {
            Tile tile = MapGrid.Instance.Grid.GetTileOrNull(position);
            if (tile == null) return position.y;

            return tile.GroundHeight + spawnHeight;
        }

        #endregion
    }
}
// ===== [변경] 끝 =====
