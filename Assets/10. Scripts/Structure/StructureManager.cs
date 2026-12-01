using System.Collections.Generic;
using UnityEngine;

namespace PROJECT3D
{
    // 구조물 관리
    //  1. 소환 : [변경] 종류마다 자기 주기(표의 SpawnInterval)로 맵의 걸을 수 있는 칸 중 랜덤 자리에 하나
    //           종류별 최대 수(표의 MaxCount)와 맵 전체 최대 수(maxCount)를 둘 다 넘지 않을 때만 소환
    //  2. [변경] (임시 : 검수 / 수정 전) 상호작용(F키 게이지 / 게이지 UI)은 InteractionSystem으로 옮겼다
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

        // [변경] (임시) [Header("상호작용")] interactTime 삭제 → 구조물 프리팹 / structures.tsv의 InteractTime

        private readonly List<StructureDef> spawnableDefs = new List<StructureDef>(); // 소환할 수 있는 구조물 (프리팹 있는 줄)
        private readonly List<Structure> spawned = new List<Structure>();             // 내가 소환한 구조물 (올라오는 / 사라지는 중 포함)
        private readonly List<float> spawnTimers = new List<float>(); // [변경] 종류마다 다음 소환까지 남은 시간 (spawnableDefs와 같은 순서)
        private bool isRunning;
        // [변경] (임시) gaugeUI / interactTarget / holdTime 삭제 → InteractionSystem

        #region UnityMethod

        private void Update()
        {
            if (isRunning == false || LocalPlayer.Instance == null) return;
            if (WorldClock.Instance.IsPaused) return; // 일시정지 중에는 소환 멈춤

            float deltaTime = WorldClock.Instance.DeltaTime;
            UpdateSpawn(deltaTime);
            // [변경] (임시) UpdateInteract 삭제 → InteractionSystem.Update
        }

        #endregion

        #region 외부 설정

        public void StartSpawn()
        {
            spawnableDefs.Clear();
            spawnTimers.Clear(); // [변경]
            StructureTable table = TableLoader.Instance.StructureTable;
            for (int i = 0; i < table.Count; i++)
            {
                StructureDef def = table.Get(i);
                if (def.Prefab == null || def.MaxCount <= 0) continue; // 보스처럼 프리팹이 없거나 최대 수가 0인 줄은 건너뛴다 // [변경]
                spawnableDefs.Add(def);
                spawnTimers.Add(firstSpawnDelay); // [변경] 모든 종류가 첫 소환은 firstSpawnDelay 뒤에
            }

            // [변경] (임시) 게이지 UI 생성 → InteractionSystem.Init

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

        // [변경] (임시) #region 상호작용 (UpdateInteract / ResetInteract / FindNearestStructure) 삭제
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