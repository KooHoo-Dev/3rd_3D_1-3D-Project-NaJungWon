// ===== 새로 추가 : 파일 전체 (보스 테스트 씬 준비 메뉴) =====
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PROJECT3D
{
    // 3D Game 씬의 맵(Map_DragonNest_Art) · 맵 격자(MapGrid) · 흐름장(FlowFieldManager) · 오브젝트 풀(ObjectPoolManager)을
    // Test 씬으로 옮기고, 보스 테스트 준비(BossTester)까지 붙인다
    //  - 3D Game 씬을 잠깐 같이 열어 오브젝트를 Test 씬으로 '옮긴' 뒤, 3D Game 씬은 저장하지 않고 닫는다 → 3D Game 씬은 그대로
    //  - 옮기기 때문에 맵 프리팹 연결 · 인스펙터 설정값이 그대로 유지된다
    //  - Test 씬에 이미 MapGrid가 있으면 아무것도 안 한다 (두 번 눌러도 안전)
    public static class BossTestSceneSetup
    {
        private const string GameScenePath = "Assets/00. 3D Game/Scene/3D Game.unity";
        private const string TestScenePath = "Assets/00. 3D Game/Scene/Test.unity";

        [MenuItem("PROJECT3D/Boss/Test 씬에 맵 · 맵 격자 · 흐름장 가져오기")]
        public static void Setup()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[BossTestSceneSetup] 플레이 중에는 실행할 수 없습니다");
                return;
            }

            // 3D Game 씬이 열려 있으면 작업 중인 내용이 섞일 수 있으므로 멈춘다
            if (SceneManager.GetSceneByPath(GameScenePath).isLoaded)
            {
                Debug.LogWarning("[BossTestSceneSetup] 3D Game 씬을 닫고(Test 씬만 열고) 다시 실행하세요");
                return;
            }

            // 1. Test 씬 열기
            Scene test = SceneManager.GetSceneByPath(TestScenePath);
            if (test.isLoaded == false)
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() == false) return;
                test = EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Single);
            }

            if (FindRoot(test, "MapGrid") != null)
            {
                Debug.LogWarning("[BossTestSceneSetup] Test 씬에 이미 MapGrid가 있습니다");
                return;
            }

            // 2. 3D Game 씬을 같이 열어서 필요한 오브젝트만 Test 씬으로 옮긴다
            Scene game = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
            int moved = 0;
            try
            {
                moved += MoveRoot(game, test, "Map_DragonNest_Art");
                moved += MoveRoot(game, test, "MapGrid");

                // 흐름장 · 오브젝트 풀은 GameManager 자식 → Test 씬의 TestManagers 아래로
                GameObject gameManager = FindRoot(game, "GameManager");
                GameObject managers = new GameObject("TestManagers");
                SceneManager.MoveGameObjectToScene(managers, test);
                moved += MoveChild(gameManager, "FlowFieldManager", test, managers.transform);
                moved += MoveChild(gameManager, "ObjectPoolManager", test, managers.transform);

                // 3. 보스 테스트 준비 (맵 굽기 · 흐름장 · 보스 Init)
                AddBossTester(test, managers.transform);
            }
            finally
            {
                EditorSceneManager.CloseScene(game, true); // 저장하지 않고 닫기 → 3D Game 씬은 바뀌지 않는다
            }

            EditorSceneManager.MarkSceneDirty(test);
            EditorSceneManager.SaveScene(test);
            Debug.Log($"[BossTestSceneSetup] {moved}개 옮김 + BossTester 추가, Test 씬 저장 완료. 보스 · 플레이어를 맵 위로 옮겨 주세요");
        }

        // 씬 최상위 오브젝트를 이름으로 찾기
        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root;
            }
            return null;
        }

        private static int MoveRoot(Scene from, Scene to, string name)
        {
            GameObject target = FindRoot(from, name);
            if (target == null)
            {
                Debug.LogWarning($"[BossTestSceneSetup] 3D Game 씬에서 {name}을 못 찾았습니다");
                return 0;
            }

            SceneManager.MoveGameObjectToScene(target, to);
            return 1;
        }

        // 자식은 바로 다른 씬으로 못 옮기므로 부모에서 떼고 → 옮기고 → 새 부모 아래로
        private static int MoveChild(GameObject parent, string name, Scene to, Transform newParent)
        {
            Transform child = parent != null ? parent.transform.Find(name) : null;
            if (child == null)
            {
                Debug.LogWarning($"[BossTestSceneSetup] 3D Game 씬의 GameManager 아래에서 {name}을 못 찾았습니다");
                return 0;
            }

            child.SetParent(null, true);
            SceneManager.MoveGameObjectToScene(child.gameObject, to);
            child.SetParent(newParent, true);
            return 1;
        }

        // BossTester를 붙이고 보스 · 흐름장 대상(테스트 플레이어)을 연결
        private static void AddBossTester(Scene scene, Transform parent)
        {
            Boss boss = null;
            PlayerTester player = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (boss == null) boss = root.GetComponentInChildren<Boss>(true);
                if (player == null) player = root.GetComponentInChildren<PlayerTester>(true);
            }

            GameObject testerObject = new GameObject("BossTester");
            testerObject.transform.SetParent(parent, false);
            BossTester tester = testerObject.AddComponent<BossTester>();

            SerializedObject serialized = new SerializedObject(tester);
            serialized.FindProperty("boss").objectReferenceValue = boss;
            serialized.FindProperty("flowTarget").objectReferenceValue = player != null ? player.transform : null;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            if (boss == null) Debug.LogWarning("[BossTestSceneSetup] Test 씬에서 Boss를 못 찾았습니다. BossTester.boss를 직접 넣어 주세요");
            if (player == null) Debug.LogWarning("[BossTestSceneSetup] Test 씬에서 PlayerTester를 못 찾았습니다. BossTester.flowTarget을 직접 넣어 주세요");
        }
    }
}
