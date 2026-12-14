// ===== 새로 추가 : 파일 전체 (보스 제단 프리팹 만들기 + 씬 연결) =====
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PROJECT3D
{
    // 메뉴 'PROJECT3D/Structure/보스 제단 만들기 (Ritual)'
    //  1. Ritual 프리팹(오각형 바닥 + 오벨리스크 · 돌)을 자식으로 넣은 Structure_BossAltar 프리팹을 만든다
    //     - 루트 = BossAltarStructure. 오각형 중심이 루트 (0, 0, 0)에 오게 Ritual을 옮긴다 (Ritual은 프리팹 그대로 연결 → Ritual을 고치면 같이 바뀐다)
    //     - 저장 위치 : Resources/PROJECT3D/Prefabs/Structure (structures.tsv의 Boss 줄 PrefabKey)
    //  2. 열린 씬의 StructureManager.bossSpawnPosition에 씬의 BossSpawnPosition 오브젝트를 연결한다 (씬 저장은 직접)
    public static class BossAltarSetup
    {
        private const string RitualPath = "Assets/00. 3D Game/Map/BossAltar/Ritual.prefab";
        private const string PrefabPath = "Assets/Resources/PROJECT3D/Prefabs/Structure/Structure_BossAltar.prefab";
        private const string CenterName = "SM_Env_Tiles_Pentagram_01"; // 제단 중심 (오각형 바닥)
        private const string SpawnPositionName = "BossSpawnPosition";   // 씬의 제단 자리

        private const float InteractRange = 6f;  // 오각형 위 어디서든 F키 (오벨리스크 반지름 약 4.5m)
        private const float HideDepth = 6f;      // 오벨리스크까지 다 숨도록 깊게
        private const float RiseDuration = 2f;   // 천천히 올라온다

        [MenuItem("PROJECT3D/Structure/보스 제단 만들기 (Ritual)")]
        public static void Create()
        {
            GameObject ritual = AssetDatabase.LoadAssetAtPath<GameObject>(RitualPath);
            if (ritual == null)
            {
                Debug.LogError($"[BossAltarSetup] {RitualPath} 가 없습니다");
                return;
            }

            // 이미 있으면 덮어쓸지 묻는다 (직접 고친 프리팹을 날리지 않게)
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null
                && EditorUtility.DisplayDialog("보스 제단", $"{PrefabPath} 가 이미 있습니다.\n직접 고친 내용이 사라집니다. 덮어쓸까요?", "덮어쓰기", "취소") == false)
                return;

            // 1. 루트 + 구조물 스크립트
            GameObject root = new GameObject("Structure_BossAltar");
            BossAltarStructure altar = root.AddComponent<BossAltarStructure>();
            SerializedObject so = new SerializedObject(altar);
            so.FindProperty("interactRange").floatValue = InteractRange;
            so.FindProperty("hideDepth").floatValue = HideDepth;
            so.FindProperty("riseDuration").floatValue = RiseDuration;
            so.ApplyModifiedPropertiesWithoutUndo();

            // 2. Ritual (프리팹 연결 유지) → 오각형 중심이 루트 (0, 0, 0)
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(ritual, root.transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            Transform center = FindChild(visual.transform, CenterName);
            if (center != null) visual.transform.localPosition = -root.transform.InverseTransformPoint(center.position);
            else Debug.LogWarning($"[BossAltarSetup] Ritual 안에 {CenterName} 가 없어 Ritual 루트 기준으로 놓습니다");

            // 3. 저장
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[BossAltarSetup] {PrefabPath} 생성");

            LinkSpawnPosition();
        }

        // 열린 씬의 StructureManager에 BossSpawnPosition 연결
        private static void LinkSpawnPosition()
        {
            StructureManager manager = Object.FindFirstObjectByType<StructureManager>(FindObjectsInactive.Include);
            GameObject point = GameObject.Find(SpawnPositionName);
            if (manager == null || point == null)
            {
                Debug.LogWarning($"[BossAltarSetup] 열린 씬에 StructureManager 또는 {SpawnPositionName} 가 없어 연결하지 않았습니다 (3D Game 씬을 열고 다시 실행)");
                return;
            }

            SerializedObject so = new SerializedObject(manager);
            so.FindProperty("bossSpawnPosition").objectReferenceValue = point.transform;
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            Debug.Log($"[BossAltarSetup] StructureManager.bossSpawnPosition = {SpawnPositionName} 연결 (씬을 저장하세요)");
        }

        private static Transform FindChild(Transform parent, string childName)
        {
            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == childName) return child;
            }
            return null;
        }
    }
}
// ===== 새로 추가 끝 =====
