using System.Collections.Generic;
using System.IO;
using Jay.FileIO;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (몹 드랍 표 drops.tsv) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 경험치구는 지금처럼 몹의 Exp로 항상 드랍하고(DropManager), 이 표는 그 외 드랍(회복구 / 자석구 / 상자)
    public class DropTable
    {
        private const string TableName = "Table/PROJECT3D/drops.tsv";

        private readonly List<DropDef> dropDefs = new();

        public IReadOnlyList<DropDef> All => dropDefs;

        #region 외부 설정

        public void Load()
        {
            dropDefs.Clear();
            string filePath = Path.Combine(Application.streamingAssetsPath, TableName);
            List<DropDto> rows = TSVReader.ReadTable<DropDto>(filePath);
            if (rows == null) return; // 파일이 없으면 드랍 없이 진행 (TSVReader가 에러 로그)

            foreach (DropDto dto in rows)
            {
                // 프리팹을 비워 둔 줄(아직 안 만든 아이템)은 경고 없이 건너뛴다 (구조물 표와 같은 규칙)
                if (string.IsNullOrEmpty(dto.PrefabKey) || dto.PrefabKey == "\"\"") continue;

                GameObject prefab = Resources.Load<GameObject>(dto.PrefabKey);
                if (prefab == null)
                {
                    Debug.LogWarning($"[DropTable] {dto.PrefabKey} 경로에 파일 없음");
                    continue;
                }

                dropDefs.Add(new DropDef()
                {
                    ID = dto.ID,
                    Name = dto.Name,
                    EnemyID = dto.EnemyID,
                    Prefab = prefab,
                    Chance = dto.Chance,
                    Value = dto.Value,
                    Description = dto.Description,
                });
            }
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
