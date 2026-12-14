// ===== 새로 추가 : 파일 전체 (씬의 보스를 소환용 프리팹으로) =====
using Unity.Cinemachine; // 새로 추가 : 등장 연출 카메라
using UnityEditor;
using UnityEngine;

namespace PROJECT3D
{
    // 메뉴 'PROJECT3D/Boss/씬의 보스를 프리팹으로 (VolcanoDragon)'
    //  - 열린 씬(Test)의 보스(Boss가 붙은 오브젝트)를 복사해서 Resources/PROJECT3D/Prefabs/Enemy/Boss_VolcanoDragon 으로 저장한다
    //    (enemies.tsv 30번 줄의 PrefabKey. 몹 표는 Resources.Load로 읽는다)
    //  - 선택한 오브젝트에 Boss가 있으면 그것, 아니면 씬에서 처음 찾은 Boss
    //  - 씬의 오브젝트는 건드리지 않는다 (복사본을 저장하고 지운다)
    //  - 복사본에서 정리 : 테스트 대상(testTarget = 씬의 Player) 비우기, 위치 (0, 0, 0) · 회전 0 (크기는 그대로)
    //  - [변경] 등장 연출도 붙인다 : BossIntro + 자식 IntroCamera (CinemachineCamera + HardLookAt → 몸 중심을 본다)
    //  - 메뉴 'PROJECT3D/Boss/보스 프리팹에 등장 연출 붙이기' : 이미 만든 프리팹에 등장 연출만 붙인다 (있으면 그대로 둔다)
    public static class BossPrefabSetup
    {
        private const string PrefabPath = "Assets/Resources/PROJECT3D/Prefabs/Enemy/Boss_VolcanoDragon.prefab";
        private const string PushHitPath = "Assets/00. 3D Game/Boss/Hit_BossPush.prefab";
        private const string IntroCameraName = "IntroCamera";
        private static readonly Vector3 IntroCameraPosition = new Vector3(0f, 1.5f, 9f); // 보스 앞 · 조금 위 (보스 크기 2배라 월드로는 3m 위, 18m 앞)
        private const float IntroCameraFov = 45f;

        [MenuItem("PROJECT3D/Boss/씬의 보스를 프리팹으로 (VolcanoDragon)")]
        public static void Create()
        {
            Boss source = FindSourceBoss();
            if (source == null)
            {
                Debug.LogError("[BossPrefabSetup] 열린 씬에 Boss가 붙은 오브젝트가 없습니다 (Test 씬을 열고 실행)");
                return;
            }

            // 이미 있으면 덮어쓸지 묻는다 (직접 고친 프리팹을 날리지 않게)
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null
                && EditorUtility.DisplayDialog("보스 프리팹", $"{PrefabPath} 가 이미 있습니다.\n직접 고친 내용이 사라집니다. 덮어쓸까요?", "덮어쓰기", "취소") == false)
                return;

            // 1. 복사본 (씬 원본은 그대로)
            GameObject copy = Object.Instantiate(source.gameObject);
            copy.name = "Boss_VolcanoDragon";
            try
            {
                copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                copy.SetActive(true);

                // 2. 씬을 가리키던 테스트 대상 비우기 (비우면 로컬 플레이어를 노린다)
                BossController controller = copy.GetComponent<BossController>();
                if (controller != null)
                {
                    SerializedObject so = new SerializedObject(controller);
                    SerializedProperty testTarget = so.FindProperty("testTarget");
                    if (testTarget != null) testTarget.objectReferenceValue = null;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                AddIntro(copy); // 새로 추가 : 등장 연출

                // 3. 저장
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PrefabPath));
                PrefabUtility.SaveAsPrefabAsset(copy, PrefabPath);
                AssetDatabase.SaveAssets();
                Debug.Log($"[BossPrefabSetup] {source.name} → {PrefabPath} 저장", AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            }
            finally
            {
                Object.DestroyImmediate(copy);
            }
        }

        // ===== 새로 추가 : 등장 연출 =====
        [MenuItem("PROJECT3D/Boss/보스 프리팹에 등장 연출 붙이기")]
        public static void AddIntroToPrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            {
                Debug.LogError($"[BossPrefabSetup] {PrefabPath} 가 없습니다 (메뉴 '씬의 보스를 프리팹으로'를 먼저 실행)");
                return;
            }

            GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                AddIntro(contents);
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
                Debug.Log($"[BossPrefabSetup] {PrefabPath} 에 등장 연출(BossIntro + {IntroCameraName}) 붙임");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        // BossIntro + IntroCamera (이미 있으면 그대로 두고 빈 연결만 채운다)
        private static void AddIntro(GameObject root)
        {
            Transform cameraTransform = root.transform.Find(IntroCameraName);
            if (cameraTransform == null)
            {
                GameObject cameraObject = new GameObject(IntroCameraName);
                cameraTransform = cameraObject.transform;
                cameraTransform.SetParent(root.transform, false);
                cameraTransform.localPosition = IntroCameraPosition;
                cameraTransform.localRotation = Quaternion.Euler(0f, 180f, 0f); // 보스를 바라본다 (HardLookAt이 정확히 맞춘다)

                CinemachineCamera camera = cameraObject.AddComponent<CinemachineCamera>();
                cameraObject.AddComponent<CinemachineHardLookAt>();
                LensSettings lens = camera.Lens;
                lens.FieldOfView = IntroCameraFov;
                camera.Lens = lens;
                camera.Priority = -1;

                Boss boss = root.GetComponent<Boss>();
                camera.Target.TrackingTarget = boss != null && boss.HitPivot != null ? boss.HitPivot : root.transform; // 몸 중심을 본다
                cameraObject.SetActive(false); // 연출 때만 켠다
            }

            BossIntro intro = root.GetComponent<BossIntro>();
            if (intro == null) intro = root.AddComponent<BossIntro>();
            SerializedObject so = new SerializedObject(intro);
            SerializedProperty cameraProperty = so.FindProperty("introCamera");
            if (cameraProperty.objectReferenceValue == null) cameraProperty.objectReferenceValue = cameraTransform.GetComponent<CinemachineCamera>();
            SerializedProperty pushProperty = so.FindProperty("pushHitPrefab");
            if (pushProperty.objectReferenceValue == null) pushProperty.objectReferenceValue = AssetDatabase.LoadAssetAtPath<HitUnit>(PushHitPath);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        // ===== 새로 추가 끝 =====

        private static Boss FindSourceBoss()
        {
            if (Selection.activeGameObject != null && Selection.activeGameObject.TryGetComponent(out Boss selected)) return selected;
            return Object.FindFirstObjectByType<Boss>(FindObjectsInactive.Include);
        }
    }
}
// ===== 새로 추가 끝 =====
