using System;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (보스 제단) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 보스 제단 : StructureManager가 정해진 시간(bossAltarOpenTime)에 지정한 자리(bossAltarPoint)에 생성한다
    //  1. 생성 : 바닥 아래에서 올라오고, 다 올라오면 상호작용 가능 + OnOpened (UI 안내)
    //  2. 게이지가 다 차면 : 제단 주변에 보스 소환 + OnActivated (UI 안내 끄기) → 바닥 아래로 내려가며 풀로
    // 프리팹 / 표시 이름 / 상호작용 방식 / 시간은 structures.tsv의 Boss 줄
    public class BossAltarStructure : Structure
    {
        [Header("보스 제단")]
        [SerializeField] private int bossEnemyId = 30;       // 소환할 몹 ID (enemies.tsv, 보스 = 30~39)
        [SerializeField] private int bossCount = 1;          // 소환 수
        [SerializeField] private float spawnMinDistance = 4f; // 제단에서 이 거리 ~
        [SerializeField] private float spawnMaxDistance = 7f; // 이 거리 사이에 소환

        [Header("늦게 활성화할수록 강해짐 (제단이 열린 뒤 1분마다 복리)")]
        [SerializeField] private float bossHpGrowthPerMinute     = 0.4f;  // 1분마다 체력 x1.4 (일반 몹 0.2보다 크게. 2분 늦으면 약 2배, 5분 약 5.4배)
        [SerializeField] private float bossDamageGrowthPerMinute = 0.3f;  // 1분마다 공격력 x1.3 (일반 몹 0.15보다 크게)

        public static event Action<BossAltarStructure> OnOpened;    // 제단이 생김 (UI 안내 켜기)
        public static event Action<BossAltarStructure> OnActivated; // 보스 소환함 (UI 안내 끄기)

        private float openedTime; // 제단이 생긴 게임 시간 (늦은 만큼 보스 강화)

        #region 외부 설정

        // StructureManager가 풀에서 꺼내 켠 뒤 호출 (Spawn 대신)
        public void Open(StructureDef def, Vector3 standPosition)
        {
            openedTime = WorldClock.Instance.ElapsedTime;
            Spawn(def, standPosition); // 부모의 올라오기 연출 → 다 올라오면 상호작용 등록
            OnOpened?.Invoke(this);
        }

        protected override void ApplyEffect(Player player)
        {
            OnActivated?.Invoke(this);

            if (WaveManager.Instance == null || TableLoader.Instance == null) return;
            if (TableLoader.Instance.EnemyTable.TryGet(bossEnemyId, out EnemyDef def) == false)
            {
                Debug.LogWarning($"[BossAltar] enemies.tsv에 ID {bossEnemyId} 몹이 없어 보스를 소환하지 않습니다");
                return;
            }

            // 생기자마자 누르면 배율 1 (표 값 그대로), 늦을수록 일반 몹보다 빠르게 강해진다
            float lateMinutes = (WorldClock.Instance.ElapsedTime - openedTime) / 60f;
            float hpRate = WaveManager.GetGrowthRate(bossHpGrowthPerMinute, lateMinutes);
            float damageRate = WaveManager.GetGrowthRate(bossDamageGrowthPerMinute, lateMinutes);
            WaveManager.Instance.SpawnAround(def, bossCount, transform.position, spawnMinDistance, spawnMaxDistance, false, hpRate, damageRate);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
