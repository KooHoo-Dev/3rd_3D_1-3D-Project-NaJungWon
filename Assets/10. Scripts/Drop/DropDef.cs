using UnityEngine;

// ===== 새로 추가 : 파일 전체 (몹 드랍 표 한 줄) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    public class DropDto
    {
        public int ID;
        public string Name;
        public int EnemyID;      // 이 몹이 죽을 때만 (-1 = 모든 몹)
        public string PrefabKey; // Resources 경로 (Pickup 또는 Chest 프리팹). 비우면("") 아직 안 만든 줄 → 건너뜀
        public float Chance;     // 드랍 확률 (0 ~ 1)
        public float Value;      // 아이템마다 쓰는 값 (회복구 = 최대 체력 %, 상자 = 안 씀)
        public string Description;
    }

    [System.Serializable]
    public class DropDef
    {
        public int ID;
        public string Name;
        public int EnemyID;
        public GameObject Prefab; // Pickup 또는 Chest가 붙은 프리팹
        public float Chance;
        public float Value;
        public string Description;

        // 이 몹이 죽었을 때 쓰는 줄인지
        public bool IsFor(int enemyID) => EnemyID < 0 || EnemyID == enemyID;
    }
}
// ===== 새로 추가 끝 =====
