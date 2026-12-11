// ===== 새로 추가 : 파일 전체 (발악 몸 불꽃 프리팹 만들기) =====
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PROJECT3D
{
    // ParticleTest 씬에서 정리해 둔 'Flame Particle FX'(Flames · Embers · Sparks · Smoke)를 보스용 프리팹으로 만든다
    //  - 씬의 오브젝트를 복제 → 재생기(UniVfxPlayer) 제거 → 보스 크기에 맞게 키움 → FX_BossRageFlame 프리팹으로 저장
    //  - 몸(스킨 메시) 연결은 비워 두고, BossRageGlow가 몸에 붙일 때 보스 몸으로 넣는다
    //  - 열려 있는 씬에 BossRageGlow가 있으면 flamePrefab 칸에 자동 연결한다 (연결 후 씬 저장은 직접)
    //  - ParticleTest 씬에서 값을 다시 고쳤으면 이 메뉴를 다시 실행하면 된다
    public static class BossRageFlameAssetSetup
    {
        private const string ScenePath  = "Assets/00. 3D Game/Scene/ParticleTest.unity";
        private const string SourceName = "Flame Particle FX";
        private const string PrefabPath = "Assets/00. 3D Game/Boss/Burn/FX_BossRageFlame.prefab";

        // 원본은 사람(Ellen, 약 1.7m) 크기 → 드래곤 크기로 키우는 배율 (크기 · 속도 · 힘 · 범위에 곱한다)
        private const float Scale = 5f;

        [MenuItem("PROJECT3D/Boss/발악 몸 불꽃 프리팹 만들기 (ParticleTest 씬의 Flame Particle FX)")]
        public static void Create()
        {
            // ParticleTest 씬이 안 열려 있으면 잠깐 같이 연다
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool openedHere = scene.isLoaded == false;
            if (openedHere) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

            Transform source = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                source = FindChild(root.transform, SourceName);
                if (source != null) break;
            }

            if (source == null)
            {
                Debug.LogError($"[BossRageFlameAssetSetup] {ScenePath} 에서 '{SourceName}'을 찾지 못했습니다");
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
                return;
            }

            GameObject clone = Object.Instantiate(source.gameObject);
            clone.name = "FX_BossRageFlame";
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = Vector3.one;

            UniVfxPlayer player = clone.GetComponent<UniVfxPlayer>(); // 재생은 BossRageGlow가 한다
            if (player != null) Object.DestroyImmediate(player);

            foreach (ParticleSystem ps in clone.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.playOnAwake = false;

                var shape = ps.shape;
                if (shape.shapeType == ParticleSystemShapeType.SkinnedMeshRenderer) shape.skinnedMeshRenderer = null; // Ellen 몸 연결 끊기

                ScaleUp(ps, Scale);
            }

            PrefabUtility.SaveAsPrefabAsset(clone, PrefabPath);
            Object.DestroyImmediate(clone);
            if (openedHere) EditorSceneManager.CloseScene(scene, true);
            AssetDatabase.SaveAssets();
            Debug.Log($"[BossRageFlameAssetSetup] 프리팹 생성 : {PrefabPath}");

            LinkToBoss();
        }

        // 크기 · 속도 · 힘 · 노이즈 · 모양 범위 · 위치를 scale배 (눈빛 메뉴도 같이 쓴다)
        public static void ScaleUp(ParticleSystem ps, float scale) // [변경] 배율을 받는다
        {
            ps.transform.localPosition *= scale;

            var main = ps.main;
            if (main.startSize3D)
            {
                main.startSizeXMultiplier *= scale;
                main.startSizeYMultiplier *= scale;
                main.startSizeZMultiplier *= scale;
            }
            else
            {
                main.startSizeMultiplier *= scale;
            }

            var velocity = ps.velocityOverLifetime;
            velocity.xMultiplier *= scale;
            velocity.yMultiplier *= scale;
            velocity.zMultiplier *= scale;

            var force = ps.forceOverLifetime;
            force.xMultiplier *= scale;
            force.yMultiplier *= scale;
            force.zMultiplier *= scale;

            var noise = ps.noise;               // 흔들림 폭은 키우고, 무늬도 커지게 주파수는 낮춘다
            noise.strengthMultiplier *= scale;
            noise.frequency /= scale;

            var shape = ps.shape;               // 연기 원기둥 (반지름 · 높이)
            shape.radius *= scale;
            shape.length *= scale;
        }

        // 열린 씬의 보스에 연결 (비어 있을 때만)
        private static void LinkToBoss()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            foreach (BossRageGlow glow in Object.FindObjectsByType<BossRageGlow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SerializedObject so = new SerializedObject(glow);
                SerializedProperty property = so.FindProperty("flamePrefab");
                if (property == null || property.objectReferenceValue != null) continue;

                property.objectReferenceValue = prefab;
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(glow.gameObject.scene);
                Debug.Log($"[BossRageFlameAssetSetup] {glow.name} 에 몸 불꽃 연결 (씬 저장 필요)");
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
