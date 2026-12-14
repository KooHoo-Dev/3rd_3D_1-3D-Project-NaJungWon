using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization; // 새로 추가 : 필드 이름 변경 (FormerlySerializedAs)

namespace PROJECT3D
{
    // 구조물 관리
    //  1. 소환 : [변경] 종류마다 자기 주기(표의 SpawnInterval)로 맵의 걸을 수 있는 칸 중 랜덤 자리에 하나
    //           종류별 최대 수(표의 MaxCount)와 맵 전체 최대 수(maxCount)를 둘 다 넘지 않을 때만 소환
    //  2. [변경] 상호작용(F키 게이지 / 게이지 UI)은 InteractionSystem으로 옮겼다
    //           → 이 클래스는 소환만 담당
    //  - GameManager가 게임 시작 때 StartSpawn을 부른다 (씬에 없으면 GameManager가 만든다)
    public class StructureManager : MonoBehaviour
    {
        [Header("소환")]
        [SerializeField] private int maxCount = 4;               // 맵 전체에 동시에 있을 수 있는 구조물 수 (모든 종류 합)
        [SerializeField] private float firstSpawnDelay = 5f;     // 게임 시작 후 첫 소환까지(초) // [변경] 소환 간격은 표의 SpawnInterval (종류마다)
        [SerializeField] private float minPlayerDistance = 10f;  // 플레이어 바로 옆에는 안 나오게
        [SerializeField] private float minStructureGap = 10f;    // 구조물끼리 최소 간격
        [SerializeField] private int maxTryCount = 30;           // 자리 찾기 최대 시도 횟수

        // [변경] [Header("상호작용")] interactTime 삭제 → 구조물 프리팹 / structures.tsv의 InteractTime

        // 새로 추가 : 보스 제단 (프리팹은 structures.tsv의 Boss 줄)
        [Header("보스 제단")]
        [FormerlySerializedAs("bossAltarPoint")] // [변경] bossAltarPoint → bossSpawnPosition (씬의 BossSpawnPosition 오브젝트)
        [SerializeField] private Transform bossSpawnPosition;       // 제단을 생성할 자리 (씬의 BossSpawnPosition. 높이는 그 칸의 바닥)
        [SerializeField] private float bossAltarOpenTime = 300f;    // [변경] 900 → 300 : 제단을 생성할 게임 시간(초). 300 = 5:00
        private StructureDef bossAltarDef;                          // structures.tsv의 Boss 줄 (없거나 프리팹이 없으면 생성 안 함)
        private bool isBossAltarSpawned;
        public float BossAltarOpenTime => bossAltarOpenTime; // 새로 추가 : 퀘스트 UI가 제단까지 남은 시간을 보여 준다

        private readonly List<StructureDef> spawnableDefs = new List<StructureDef>(); // 소환할 수 있는 구조물 (프리팹 있는 줄)
        private readonly List<Structure> spawned = new List<Structure>();             // 내가 소환한 구조물 (올라오는 / 사라지는 중 포함)
        private readonly List<float> spawnTimers = new List<float>(); // [변경] 종류마다 다음 소환까지 남은 시간 (spawnableDefs와 같은 순서)
        private bool isRunning;
        // [변경] gaugeUI / interactTarget / holdTime 삭제 → InteractionSystem

        #region UnityMethod

        private void Update()
        {
            if (isRunning == false || LocalPlayer.Instance == null) return;
            if (WorldClock.Instance.IsPaused) return; // 일시정지 중에는 소환 멈춤

            float deltaTime = WorldClock.Instance.DeltaTime;
            UpdateSpawn(deltaTime);
            UpdateBossAltar(); // 새로 추가
            // [변경] UpdateInteract 삭제 → InteractionSystem.Update
        }

        #endregion

        #region 외부 설정

        public void StartSpawn()
        {
            spawnableDefs.Clear();
            spawnTimers.Clear(); // [변경]
            StructureTable table = TableLoader.Instance.StructureTable;
            bossAltarDef = null;         // 새로 추가
            isBossAltarSpawned = false;  // 새로 추가
            for (int i = 0; i < table.Count; i++)
            {
                StructureDef def = table.Get(i);
                if (def.Type == StructureType.Boss) bossAltarDef = def; // 새로 추가 : 보스 제단은 주기 소환이 아니라 시간 + 지정 자리 (MaxCount 0이라 아래에서 건너뛴다)
                if (def.Prefab == null || def.MaxCount <= 0) continue; // 보스처럼 프리팹이 없거나 최대 수가 0인 줄은 건너뛴다 // [변경]
                spawnableDefs.Add(def);
                spawnTimers.Add(firstSpawnDelay); // [변경] 모든 종류가 첫 소환은 firstSpawnDelay 뒤에
            }

            // [변경] 게이지 UI 생성 → InteractionSystem.Init

            spawned.Clear();
            isRunning = true;
            Debug.Log($"[StructureManager] 소환할 수 있는 구조물 {spawnableDefs.Count}종");
        }

        #endregion

        #region 내부 설정

        #region 소환

        private void UpdateSpawn(float deltaTime)
        {
            // 풀로 돌아간(꺼진) 구조물은 목록에서 뺀다
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i].gameObject.activeSelf == false) spawned.RemoveAt(i);
            }

            // 종류마다 자기 주기로 (주기가 되면 최대 수를 넘지 않을 때만 하나)
            for (int i = 0; i < spawnableDefs.Count; i++)
            {
                spawnTimers[i] -= deltaTime;
                if (spawnTimers[i] > 0f) continue;
                spawnTimers[i] = spawnableDefs[i].SpawnInterval;

                if (spawned.Count >= maxCount) continue;                              // 맵 전체 최대 수
                if (CountSpawned(spawnableDefs[i]) >= spawnableDefs[i].MaxCount) continue; // 이 종류의 최대 수
                Spawn(spawnableDefs[i]);
            }
        }

        // SpawnRandom → Spawn(def) : 종류를 정해서 소환
        private void Spawn(StructureDef def)
        {
            if (TryFindSpawnPosition(out Vector3 position) == false) return; // 자리를 못 찾으면 다음 주기에

            Structure structure = ObjectPoolManager.Instance.GetObjectOrNull(def.Prefab.gameObject) as Structure;
            if (structure == null) return;

            structure.gameObject.SetActive(true);
            structure.Spawn(def, position); // 켠 뒤에 연출 시작 (꺼진 상태에서는 DoTween이 안 돈다)
            spawned.Add(structure);
        }

        // 새로 추가 : bossAltarOpenTime이 되면 bossSpawnPosition에 보스 제단을 한 번 생성
        private void UpdateBossAltar()
        {
            if (isBossAltarSpawned) return;
            if (WorldClock.Instance.ElapsedTime < bossAltarOpenTime) return;
            isBossAltarSpawned = true; // 실패해도 다시 시도하지 않는다 (경고만)

            if (bossSpawnPosition == null || bossAltarDef == null || bossAltarDef.Prefab == null)
            {
                Debug.LogWarning("[StructureManager] 보스 제단 자리(bossSpawnPosition) 또는 structures.tsv Boss 줄의 프리팹이 없어 제단을 생성하지 않습니다");
                return;
            }

            BossAltarStructure altar = ObjectPoolManager.Instance.GetObjectOrNull(bossAltarDef.Prefab.gameObject) as BossAltarStructure;
            if (altar == null)
            {
                Debug.LogWarning("[StructureManager] Boss 줄의 프리팹에 BossAltarStructure가 없습니다");
                return;
            }

            // 지정한 자리의 칸 바닥 높이 (맵 밖이면 지정한 높이 그대로)
            Vector3 position = bossSpawnPosition.position;
            Tile tile = MapGrid.Instance.Grid.GetTileOrNull(position);
            if (tile != null) position.y = tile.GroundHeight;

            altar.gameObject.SetActive(true);
            altar.Open(bossAltarDef, position); // 켠 뒤에 연출 시작
        }

        // 맵 전체에서 걸을 수 있는 칸을 랜덤으로 (플레이어 / 다른 구조물과 너무 가까우면 다시)
        private bool TryFindSpawnPosition(out Vector3 position)
        {
            SquareGrid grid = MapGrid.Instance.Grid;
            Vector3 playerPosition = LocalPlayer.Instance.transform.position;

            for (int i = 0; i < maxTryCount; i++)
            {
                Vector2Int coord = new Vector2Int(Random.Range(0, grid.Width), Random.Range(0, grid.Depth));
                Tile tile = grid.GetTileOrNull(coord);
                if (tile == null || tile.IsWalkable == false) continue;

                Vector3 candidate = grid.CellToWorld(coord);
                candidate.y = tile.GroundHeight;

                if (FlatDistanceSqr(candidate, playerPosition) < minPlayerDistance * minPlayerDistance) continue;
                if (IsNearOtherStructure(candidate)) continue;

                position = candidate;
                return true;
            }

            position = default;
            return false;
        }

        // 맵에 있는 이 종류 구조물 수 (올라오는 / 사라지는 중 포함)
        private int CountSpawned(StructureDef def)
        {
            int count = 0;
            for (int i = 0; i < spawned.Count; i++)
            {
                if (spawned[i].Def == def) count++;
            }
            return count;
        }

        private bool IsNearOtherStructure(Vector3 position)
        {
            for (int i = 0; i < spawned.Count; i++)
            {
                if (FlatDistanceSqr(spawned[i].transform.position, position) < minStructureGap * minStructureGap) return true;
            }
            return false;
        }

        #endregion

        // [변경] #region 상호작용 (UpdateInteract / ResetInteract / FindNearestStructure) 삭제
        //        → InteractionSystem.UpdateHold / ResetHold / FindNearestHold 로 옮김

        #region 도우미

        // 높이를 뺀 거리의 제곱
        private float FlatDistanceSqr(Vector3 a, Vector3 b)
        {
            Vector3 offset = a - b;
            offset.y = 0f;
            return offset.sqrMagnitude;
        }

        #endregion

        #endregion
    }
}