using System.Collections.Generic;
using Jay;
using UnityEngine;

namespace PROJECT3D
{
    // 몹 소환 담당
    // - 상시 소환(spawnRules.tsv) : 구간 동안 일정 주기로 조금씩 계속. 몹이 적으면 바로 채움 (무한런의 기본 흐름)
    // - 이벤트 소환(waves.tsv)    : 정해진 시간에 한 번 몰아서 (떼거리 + 엘리트 + 중간보스). [변경] 보스는 제단(BossAltarStructure)으로만
    // - [변경] 상시 소환은 일반 몹만. 표를 읽을 때 등급이 맞지 않는 줄은 경고 후 건너뛴다 (IsAllowedGrade)
    // 소환 시점의 시간에 맞춰 체력 / 공격력이 강해짐
    public class WaveManager : SingletonBase<WaveManager>
    {
        [Header("참조 설정")]
        public MapGrid mapGrid; // 소환 자리 검사용 (Init에서 넣는다)

        [Header("상시 소환 설정 (spawnRules.tsv)")]
        [SerializeField] private int maxAliveEnemies = 300; // 이벤트 포함 전체 최대 몹 수 (상시 소환은 표의 MaxAlive로 시간대별 제한)

        [Header("시간 비례 강화 설정 (1분마다 곱해지는 비율)")]
        [SerializeField] private float hpGrowthPerMinute     = 0.2f;  // 1분마다 체력 x1.2 (5분 약 2.5배, 10분 약 6.2배)
        [SerializeField] private float damageGrowthPerMinute = 0.15f; // 1분마다 공격력 x1.15 (10분이면 약 4배)

        // ===== 새로 추가 : 보스전 중 몹 줄이기 (보스에 집중할 여유. 아예 없애지는 않는다) =====
        [Header("보스전 소환 설정 (제단 작동 ~ 보스 사망)")]
        [SerializeField] [Range(0f, 1f)] private float bossFightAliveRate    = 0.3f; // 상시 소환 MaxAlive / MinAlive × 이 값 (180 → 54)
        [SerializeField] private float                 bossFightIntervalRate = 2.5f; // 상시 소환 주기 × 이 값 (1초 → 2.5초)
        [SerializeField] private bool                  stopWavesInBossFight  = true; // 이벤트 소환(waves.tsv)은 보스전 동안 건너뛴다

        public bool IsBossFight { get; private set; } // 보스전 중인지
        // ===== 새로 추가 끝 =====

        [Header("스폰 위치 설정")]
        [SerializeField] private float minSpawnDistance     = 8f;   // 이벤트 소환 : 플레이어와의 최소거리
        [SerializeField] private float maxSpawnDistance     = 30f;  // 이벤트 소환 : 플레이어와의 최대거리
        [SerializeField] private float ruleMinSpawnDistance = 12f;  // 상시 소환 : 플레이어와의 최소거리 (가까운 링에 쌓여 몰리지 않게 더 멀리)
        [SerializeField] private float ruleMaxSpawnDistance = 30f;  // 상시 소환 : 플레이어와의 최대거리
        [SerializeField] private float minEnemyGap          = 2f;   // 몹끼리 최소 간격
        [SerializeField] private int   maxTryCount          = 20;   // 자리 찾기 최대 시도 횟수
        [SerializeField] private float recentSpawnKeepTime  = 1.5f; // 방금 소환한 자리를 기억하는 시간(초) (몹 riseDuration보다 길게)

        // 외부 공개
        public bool IsWaveActive { get; private set; } // 웨이브 진행 중인지

        // 내부 설정 : 이벤트 소환 (waves.tsv)
        private readonly List<WaveDef> waveDefs = new(); // ID 순서대로 정렬된 웨이브 리스트
        private int                    nextWaveIndex;    // 다음에 시작할 웨이브 번호
        private float                  elapsed;          // 웨이브 시작 후 누적 시간(초)

        // 내부 설정 : 상시 소환 (spawnRules.tsv)
        private readonly List<SpawnRuleDef> spawnRules = new();          // 상시 소환 규칙
        private float[]                     ruleTimers = new float[0];   // 규칙마다 다음 소환까지 남은 시간 (규칙과 같은 순서)

        // 내부 설정 : 소환 자리 겹침 검사
        //  몹은 출현 연출(riseDuration)이 끝나야 EnemyRegistry에 등록돼서, 그 전에는 명부 검사로 안 보인다
        //  → 한 번에 여러 마리를 소환하면 같은 자리에 겹쳐 나오던 문제. 최근 소환 자리를 따로 기억해서 같이 검사
        private List<Enemy>   nearEnemies          = new List<Enemy>();   // 주변 몹 (재사용)
        private List<Vector3> recentSpawnPositions = new List<Vector3>(); // 방금 소환한 자리
        private List<float>   recentSpawnTimes     = new List<float>();   // 각 자리를 소환한 시각 (elapsed 기준)

        #region UnityMethod

        // ===== 새로 추가 : 보스전 시작 / 끝 알림 받기 =====
        private void OnEnable()
        {
            BossAltarStructure.OnActivated += HandleBossSummoned;
            Boss.OnBossDied += HandleBossDied;
        }

        private void OnDisable()
        {
            BossAltarStructure.OnActivated -= HandleBossSummoned;
            Boss.OnBossDied -= HandleBossDied;
        }
        // ===== 새로 추가 끝 =====

        private void Update()
        {
            if (IsWaveActive == false || LocalPlayer.Instance == null) return;

            float deltaTime = WorldClock.Instance.DeltaTime;
            if (deltaTime <= 0f) return; // 일시정지 중에는 소환 안 함

            elapsed += deltaTime;
            UpdateSpawnRules(deltaTime); //상시 소환 - 테스트 중이라 임시로 막음 // [변경]
            StartWave();                 // 이벤트 소환
        }

        #endregion

        #region 외부 설정

        // 테이블/맵/흐름장이 준비된 뒤 GameManager가 호출
        public void Init(MapGrid map) // [변경] 안 쓰던 FlowField 매개변수 삭제
        {
            mapGrid = map;
            WaveTable waveTable = TableLoader.Instance.WaveTable; // [변경] 필드 → 지역 변수

            waveDefs.Clear();
            for (int i = 0; i < waveTable.Count; i++)
            {
                WaveDef wave = waveTable.Get(i);
                if (IsAllowedGrade(wave.EnemyDef, false, "waves", wave.ID) == false) continue; // [변경] 보스는 제단으로만
                waveDefs.Add(wave);
            }

            // 상시 소환 규칙
            SpawnRuleTable ruleTable = TableLoader.Instance.SpawnRuleTable;
            spawnRules.Clear();
            for (int i = 0; i < ruleTable.Count; i++)
            {
                SpawnRuleDef rule = ruleTable.Get(i);
                if (IsAllowedGrade(rule.EnemyDef, true, "spawnRules", rule.ID) == false) continue; // [변경] 상시 소환은 일반 몹만
                spawnRules.Add(rule);
            }
            ruleTimers = new float[spawnRules.Count];

            Debug.Log($"[WaveManager] 이벤트 소환 {waveDefs.Count}개, 상시 소환 규칙 {spawnRules.Count}개");
        }

        public void StartWaves()
        {
            elapsed = 0f;
            nextWaveIndex = 0;
            recentSpawnPositions.Clear();
            recentSpawnTimes.Clear();
            for (int i = 0; i < ruleTimers.Length; i++) ruleTimers[i] = 0f; // 시작하자마자 첫 소환
            IsWaveActive = true;
            IsBossFight = false; // 새로 추가
        }

        // 새로 추가 : 지정한 자리 주변에 소환 (보스 제단 등)
        //  - center 주변 minDistance ~ maxDistance 링 위의 빈 칸에 count마리
        //  - weaponChest : 중간보스 무리 중 한 마리가 무기상자를 갖는다
        //  - [변경] hpRate / damageRate : 부르는 쪽이 정한 강화 배율 (보스 제단 = 제단이 열린 뒤 지난 시간 기준, 1 = 표 그대로)
        public void SpawnAround(EnemyDef def, int count, Vector3 center, float minDistance, float maxDistance, bool weaponChest, float hpRate, float damageRate)
        {
            SpawnEnemies(def, count, center, minDistance, maxDistance, weaponChest, hpRate, damageRate);
        }

        // 새로 추가 : 정한 자리 · 방향에 한 마리 소환 (보스 제단 : 제단 중앙에서 플레이어를 바라보며). 소환한 몹을 돌려준다
        public Enemy SpawnAt(EnemyDef def, Vector3 position, Quaternion rotation, float hpRate, float damageRate)
        {
            if (def == null || def.Enemy == null) return null;

            Enemy enemy = ObjectPoolManager.Instance.GetObjectOrNull(def.Enemy.gameObject) as Enemy;
            if (enemy == null)
            {
                Debug.LogWarning("[WaveManager] 생성하려는 enemy가 존재하지 않습니다.");
                return null;
            }

            enemy.transform.SetPositionAndRotation(position, rotation);
            enemy.Init(def, hpRate, damageRate);
            enemy.gameObject.SetActive(true);
            return enemy;
        }

        // 새로 추가 : 시간 강화 배율 (1분마다 복리로 곱해진다). 보스 제단도 같은 계산에 자기 증가율을 넣어 쓴다
        public static float GetGrowthRate(float growthPerMinute, float minutes)
        {
            return Mathf.Pow(1f + growthPerMinute, Mathf.Max(0f, minutes));
        }

        #endregion

        #region 내부 설정

        #region 이벤트 소환

        // 정해진 시간이 지난 웨이브를 한 번씩 소환 (끝까지 나오면 더 안 나온다)
        private void StartWave()
        {
            while (true)
            {
                if (nextWaveIndex == waveDefs.Count) return;
                WaveDef def = waveDefs[nextWaveIndex];
                if (elapsed <= def.SpawnTimer) return;

                // 새로 추가 : 보스전 중에는 떼거리 소환을 건너뛴다 (시간이 지난 줄은 버림)
                if (IsBossFight && stopWavesInBossFight)
                {
                    nextWaveIndex++;
                    continue;
                }

                // [변경] 플레이어 주변 + 무기상자 여부 (중간보스 줄만 의미 있음)
                bool weaponChest = def.WeaponChest && def.EnemyDef != null && def.EnemyDef.EnemyGrade == EnemyGrade.MiniBoss;
                SpawnEnemies(def.EnemyDef, def.Count, LocalPlayer.Instance.transform.position, minSpawnDistance, maxSpawnDistance, weaponChest); // 이벤트 소환 거리
                nextWaveIndex++;
            }
        }

        #endregion

        #region 상시 소환

        // 지금 시간에 해당하는 규칙만, 주기가 되면(또는 몹이 너무 적으면) 소환
        private void UpdateSpawnRules(float deltaTime)
        {
            for (int i = 0; i < spawnRules.Count; i++)
            {
                SpawnRuleDef rule = spawnRules[i];
                if (elapsed < rule.StartTime || elapsed >= rule.EndTime) continue; // 이 규칙의 구간이 아님

                // 새로 추가 : 보스전이면 몹 수 · 주기를 줄인다 (보스도 AliveCount에 들어가지만 1마리라 무시)
                float aliveRate = IsBossFight ? bossFightAliveRate : 1f;
                float intervalRate = IsBossFight ? bossFightIntervalRate : 1f;
                int maxAlive = Mathf.RoundToInt(rule.MaxAlive * aliveRate);
                int minAlive = Mathf.RoundToInt(rule.MinAlive * aliveRate);

                ruleTimers[i] -= deltaTime;
                if (rule.MaxAlive > 0 && EnemyRegistry.AliveCount >= maxAlive) continue; // [변경] 이 시간대 상시 최대 몹 수에 닿으면 대기 (줄어들면 바로 소환)

                bool isTooFew = EnemyRegistry.AliveCount < minAlive; // [변경] 맵에 몹이 너무 적으면 주기를 안 기다리고 소환
                if (ruleTimers[i] > 0f && isTooFew == false) continue;

                ruleTimers[i] = rule.Interval * intervalRate; // [변경]
                SpawnEnemies(rule.EnemyDef, rule.Count, LocalPlayer.Instance.transform.position, ruleMinSpawnDistance, ruleMaxSpawnDistance, false); // [변경] 상시 소환은 멀리, 무기상자 없음
            }
        }

        #endregion

        #region 보스전

        // ===== 새로 추가 : 제단 작동 = 보스전 시작, 보스 사망 = 끝 =====
        private void HandleBossSummoned(BossAltarStructure altar)
        {
            IsBossFight = true;
            Debug.Log("[WaveManager] 보스전 시작 : 상시 소환 줄임, 이벤트 소환 멈춤");
        }

        private void HandleBossDied(Boss boss)
        {
            IsBossFight = false;
        }
        // ===== 새로 추가 끝 =====

        #endregion

        #region 표 검사

        // 새로 추가 : 소환 방식별 등급 규칙
        //  상시 소환(spawnRules) = 일반만 / 이벤트 소환(waves) = 일반 · 엘리트 · 중간보스 / 보스 = 제단(BossAltarStructure)으로만
        private bool IsAllowedGrade(EnemyDef def, bool normalOnly, string tableName, int id)
        {
            if (def == null) return true; // 몹이 없는 줄은 소환할 때 그냥 건너뛴다 (기존 동작)

            bool allowed = normalOnly ? def.EnemyGrade == EnemyGrade.Normal : def.EnemyGrade != EnemyGrade.Boss;
            if (allowed == false) Debug.LogWarning($"[WaveManager] {tableName}.tsv ID {id} : {def.Name}({def.EnemyGrade})는 이 소환 방식에 넣을 수 없어 건너뜁니다");
            return allowed;
        }

        #endregion

        #region 공용 소환

        // minDistance / maxDistance 추가 : 이벤트 / 상시 소환이 다른 거리를 쓴다
        // [변경] center : 소환 중심 (플레이어 / 보스 제단), weaponChest : 무리 중 한 마리가 무기상자
        private void SpawnEnemies(EnemyDef def, int count, Vector3 center, float minDistance, float maxDistance, bool weaponChest)
        {
            // 지금 시간 기준 강화 배율 (1분마다 복리로 곱해진다)
            float minutes = elapsed / 60f;
            float hpRate = GetGrowthRate(hpGrowthPerMinute, minutes);         // [변경] 계산을 GetGrowthRate로
            float damageRate = GetGrowthRate(damageGrowthPerMinute, minutes); // [변경]
            SpawnEnemies(def, count, center, minDistance, maxDistance, weaponChest, hpRate, damageRate);
        }

        // [변경] 강화 배율을 받아서 소환 (웨이브 / 상시 = 게임 시간 기준, 보스 제단 = 제단이 열린 뒤 시간 기준)
        private void SpawnEnemies(EnemyDef def, int count, Vector3 center, float minDistance, float maxDistance, bool weaponChest, float hpRate, float damageRate)
        {
            if (def == null) return;

            RemoveOldSpawnPositions(); // 연출이 끝나 명부에 올라간 몹의 자리는 지운다
            int skipCount = 0;         // 자리를 못 찾아 건너뛴 수 (로그용)

            // 새로 추가 : 무리 중 한 마리만 무기상자를 갖는다 (waves.tsv의 WeaponChest 줄)
            // 번호를 미리 정하면 그 몹이 자리를 못 찾아 생략될 수 있어서, 처음 생성에 성공한 몹에게 준다 (위치가 무작위라 결과도 무작위)
            bool needWeaponChest = weaponChest;

            // 새로 추가 : 중간보스 / 보스는 최대 몹 수에 막히지 않고, 빈 자리가 없으면 몹과 겹쳐서라도 나온다 (보상 / 게임 진행이 걸려 있음)
            bool isImportant = def.EnemyGrade == EnemyGrade.MiniBoss || def.EnemyGrade == EnemyGrade.Boss;

            for (int i = 0; i < count; i++)
            {
                if (isImportant == false && EnemyRegistry.AliveCount >= maxAliveEnemies) return; // [변경] 몹이 너무 많으면 나머지는 생략 (중간보스 / 보스 제외)

                // 자리를 못 찾으면 이번 몹은 건너뛰기 (원래는 (0,0,0)에 생성되던 문제)
                // [변경] 중심 / 거리 전달, 중요한 몹은 겹침 검사 없이 한 번 더 찾는다
                if (TrySpawnPosition(center, minDistance, maxDistance, false, out Vector3 spawnPosition) == false
                    && (isImportant == false || TrySpawnPosition(center, minDistance, maxDistance, true, out spawnPosition) == false))
                {
                    skipCount++; // 새로 추가
                    continue;
                }

                // 풀에서 꺼내기 → 위치/데이터 넣기 → 켜기
                Enemy enemy = ObjectPoolManager.Instance.GetObjectOrNull(def.Enemy.gameObject) as Enemy;
                if (enemy == null)
                {
                    Debug.LogWarning("[WaveManager] 생성하려는 enemy가 존재하지 않습니다.");
                    continue;
                }

                enemy.transform.position = spawnPosition;
                enemy.Init(def, hpRate, damageRate); // 시간 비례 강화

                // 새로 추가 : 무기상자 개체 지정 (Init 다음, 켜기 전)
                if (needWeaponChest)
                {
                    enemy.SetWeaponChest();
                    needWeaponChest = false;
                }
                enemy.gameObject.SetActive(true);

                // 이 자리를 기억 (같은 소환 / 바로 다음 소환의 몹이 겹치지 않게)
                recentSpawnPositions.Add(spawnPosition);
                recentSpawnTimes.Add(elapsed);
            }

            // 플레이어 주변 링(min ~ maxSpawnDistance)이 좁아 자리가 모자라면 여기 찍힌다
            if (skipCount > 0) Debug.Log($"[WaveManager] {def.Name} {count}마리 중 {skipCount}마리는 빈 자리를 못 찾아 생략");
        }

        // recentSpawnKeepTime이 지난 자리 지우기
        private void RemoveOldSpawnPositions()
        {
            for (int i = recentSpawnTimes.Count - 1; i >= 0; i--)
            {
                if (elapsed - recentSpawnTimes[i] < recentSpawnKeepTime) continue;
                recentSpawnTimes.RemoveAt(i);
                recentSpawnPositions.RemoveAt(i);
            }
        }

        #endregion

        #region 스폰 위치

        // 스폰 좌표 지정
        // 거리 범위를 매개변수로 (이벤트 = min/maxSpawnDistance, 상시 = ruleMin/ruleMaxSpawnDistance)
        // [변경] center 추가 : 플레이어 주변(웨이브) / 제단 주변(보스)
        // [변경] ignoreOverlap 추가 : true면 몹 겹침 검사를 건너뛴다 (중간보스 / 보스가 자리를 못 찾을 때)
        private bool TrySpawnPosition(Vector3 center, float minDistance, float maxDistance, bool ignoreOverlap, out Vector3 position)
        {
            for (int i = 0; i < maxTryCount; i++)
            {
                // 1. 중심 주변 일정 범위에서 후보 위치를 뽑기
                float angle = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float distance = Random.Range(minDistance, maxDistance);

                // 멀티가 아닌 싱글기준코드라 수정해야할듯 (웨이브 중심이 LocalPlayer)
                Vector3 candidate = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance; // [변경]

                // 2. 이동 가능한 칸인지 확인
                Tile tile = mapGrid.Grid.GetTileOrNull(candidate);
                if (tile == null || tile.IsWalkable == false) continue;

                candidate.y = tile.GroundHeight;

                // 3. 이미 생성된 몹과 겹치는지 확인
                if (ignoreOverlap == false && IsOverlappingEnemies(candidate)) // [변경]
                    continue;

                position = candidate;
                return true;
            }

            position = default;
            return false;
        }

        // 주변에 살아 있는 몹이 있는지 (공간 격자 명부로 주변 칸만 검사)
        private bool IsOverlappingEnemies(Vector3 position)
        {
            EnemyRegistry.FindInRange(position, minEnemyGap, ref nearEnemies);
            if (nearEnemies.Count > 0) return true;

            // 아직 명부에 없는(출현 연출 중인) 방금 소환한 자리와도 비교 (높이는 무시)
            float gapSqr = minEnemyGap * minEnemyGap;
            for (int i = 0; i < recentSpawnPositions.Count; i++)
            {
                Vector3 offset = recentSpawnPositions[i] - position;
                offset.y = 0f;
                if (offset.sqrMagnitude < gapSqr) return true;
            }
            return false;
        }

        #endregion

        #endregion
    }
}
