// ===== 새로 추가 : 파일 전체 (발악 눈빛 프리팹 만들기) =====
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PROJECT3D
{
    // Rage Red 샘플의 눈빛(Eye Glow L)과 눈 빔(Eye Beam L)을 보스용 눈 하나짜리 프리팹으로 만든다
    //  - 눈빛은 프리팹 원점, 빔은 원점에서 앞(+Z)으로 뻗게 다시 놓는다
    //    → BossRageGlow가 이 프리팹을 머리 뼈의 양쪽 눈 위치에 하나씩 붙이고, 빔 방향으로 돌린다
    //  - 사람 크기 값을 드래곤에 맞게 키운다 (몸 불꽃 메뉴와 같은 배율)
    //  - 열린 씬에 BossRageGlow가 있으면 eyePrefab 칸에 자동 연결한다 (연결 후 씬 저장은 직접)
    public static class BossRageEyeAssetSetup
    {
        private const string SourcePath = "Assets/99. External Assets/Particles/UNI VFX/Change/Rage Red Particle.prefab"; // [변경] 폴더 이동
        private const string PrefabPath = "Assets/00. 3D Game/Boss/Burn/FX_BossRageEye.prefab";
        private const float Scale = 5f;

        [MenuItem("PROJECT3D/Boss/발악 눈빛 프리팹 만들기 (Rage Red 샘플의 Eye Glow · Eye Beam)")]
        public static void Create()
        {
            GameObject source = PrefabUtility.LoadPrefabContents(SourcePath);
            if (source == null)
            {
                Debug.LogError($"[BossRageEyeAssetSetup] 원본 프리팹이 없습니다 : {SourcePath}");
                return;
            }

            Transform glowSource = FindChild(source.transform, "Eye Glow L");
            Transform beamSource = FindChild(source.transform, "Eye Beam L");
            if (glowSource == null || beamSource == null)
            {
                Debug.LogError("[BossRageEyeAssetSetup] Rage Red 샘플에서 'Eye Glow L' / 'Eye Beam L'을 찾지 못했습니다");
                PrefabUtility.UnloadPrefabContents(source);
                return;
            }

            GameObject root = new GameObject("FX_BossRageEye");
            ParticleSystem glow = CopySystem(glowSource, root.transform, "Eye Glow");
            ParticleSystem beam = CopySystem(beamSource, root.transform, "Eye Beam");
            PrefabUtility.UnloadPrefabContents(source);

            // 빔 : 앞(+Z)으로 뻗게. 늘이는 방향은 아주 느린 속도로 정한다 (원본과 같은 방식)
            var velocity = beam.velocityOverLifetime;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.z = new ParticleSystem.MinMaxCurve(0.01f, 0.01f);
            float length = beam.main.startSizeY.constantMax;           // 빔 길이 (키운 뒤)
            beam.transform.localPosition = new Vector3(0f, 0f, length * 0.5f);
            glow.transform.localPosition = Vector3.zero;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[BossRageEyeAssetSetup] 프리팹 생성 : {PrefabPath}");

            LinkToBoss();
        }

        private static ParticleSystem CopySystem(Transform source, Transform parent, string name)
        {
            GameObject copy = Object.Instantiate(source.gameObject, parent);
            copy.name = name;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one;

            ParticleSystem ps = copy.GetComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; // 머리를 따라간다
            BossRageFlameAssetSetup.ScaleUp(ps, Scale);
            return ps;
        }

        // 열린 씬의 보스에 연결 (비어 있을 때만)
        private static void LinkToBoss()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            foreach (BossRageGlow glow in Object.FindObjectsByType<BossRageGlow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SerializedObject so = new SerializedObject(glow);
                SerializedProperty property = so.FindProperty("eyePrefab");
                if (property == null || property.objectReferenceValue != null) continue;

                property.objectReferenceValue = prefab;
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(glow.gameObject.scene);
                Debug.Log($"[BossRageEyeAssetSetup] {glow.name} 에 눈빛 연결 (씬 저장 필요)");
            }
        }

        private static Transform FindChild(Transform parent, string name)
        {
            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }
    }
}
// ===== 새로 추가 끝 =====
