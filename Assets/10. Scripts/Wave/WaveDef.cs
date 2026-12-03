using UnityEngine;

namespace PROJECT3D
{
    public class WaveDto
    {
        public int ID;
        public float SpawnTimer;
        public int EnemyID;
        public int Count;
        public int WeaponChest; // 새로 추가 : 1이면 중간보스 무리 중 한 마리가 무기상자 (열이 없으면 0)
    }
    
    [System.Serializable]
    public class WaveDef
    {
        public int ID;
        public float SpawnTimer;
        public EnemyDef EnemyDef;
        public int Count;
        public bool WeaponChest; // 새로 추가 : 중간보스 무리 중 한 마리가 무기상자를 갖는다
    }
}