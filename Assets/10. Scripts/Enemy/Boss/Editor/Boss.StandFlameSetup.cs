// ===== 새로 추가 : 파일 전체 (BurningShader의 StandFlamesSmall 불꽃으로 바꾸기) =====
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PROJECT3D
{
    // BurningShader 패키지 ps_firebuilding 안의 StandFlamesSmall(메시 표면에서 타오르는 불꽃)을 보스 불에 옮긴다
    //  1. 지면 불 : FX_BossBurnScar의 자식 Flames 값을 StandFlamesSmall 값으로 덮어쓴다 (BossBurnScar가 Emit으로 뿜는 방식은 그대로)
    //  2. [변경] 발악 몸 불꽃은 StandFlamesSmall이 어색해서 빼고, 이전 UNI 불꽃(FX_BossRageFlame)으로 되돌리는 메뉴만 둔다
    //  - 원본(ps_firebuilding)은 건물 크기라, 드래곤 크기에 맞게 불꽃 크기만 키운다
    public static class BossStandFlameSetup
    {
        private const string SourcePath  = "Assets/99. External Assets/BurningShader/Assets/Prefabs/Particles/ps_firebuilding.prefab";
        private const string SourceName  = "StandFlamesSmall";
        private const string ScarPath    = "Assets/00. 3D Game/Boss/Burn/FX_BossBurnScar.prefab";
        private const string OldBodyPath = "Assets/00. 3D Game/Boss/Burn/FX_BossRageFlame.prefab"; // [변경] 이전 몸 불꽃 (되돌리기용)

        private const float GroundSizeScale = 2f;    // 지면 불꽃 크기 배율 (원본 0.3 ~ 0.5)
        private const float GroundFlameRate = 3f;    // 지면 1제곱미터당 초당 불꽃 수 (원래 불꽃보다 작고 오래 살아서 더 많이)

        [MenuItem("PROJECT3D/Boss/지면 불꽃을 StandFlamesSmall로 바꾸기")] // [변경] 지면 불만
        public static void Apply()
        {
            GameObject sourceRoot = PrefabUtility.LoadPrefabContents(SourcePath);
            Transform sourceTransform = sourceRoot != null ? FindChild(sourceRoot.transform, SourceName) : null;
            if (sourceTransform == null)
            {
                Debug.LogError($"[BossStandFlameSetup] {SourcePath} 에서 '{SourceName}'을 찾지 못했습니다");
                if (sourceRoot != null) PrefabUtility.UnloadPrefabContents(sourceRoot);
                return;
            }

            ParticleSystem source = sourceTransform.GetComponent<ParticleSystem>();
            ApplyGround(source);
            PrefabUtility.UnloadPrefabContents(sourceRoot);
            AssetDatabase.SaveAssets();
        }

        // 1. 지면 불 : Flames 값만 바꾸고, Emit으로 뿜는 데 필요한 설정은 되돌린다
        private static void ApplyGround(ParticleSystem source)
        {
            GameObject scarRoot = PrefabUtility.LoadPrefabContents(ScarPath);
            Transform flamesTransform = scarRoot != null ? FindChild(scarRoot.transform, "Flames") : null;
            if (flamesTransform == null)
            {
                Debug.LogError($"[BossStandFlameSetup] {ScarPath} 에서 'Flames'를 찾지 못했습니다");
                if (scarRoot != null) PrefabUtility.UnloadPrefabContents(scarRoot);
                return;
            }

            ParticleSystem flames = flamesTransform.GetComponent<ParticleSystem>();
            bool playOnAwake = flames.main.playOnAwake; // Emit 방식에 맞춰 둔 값은 지킨다
            CopyParticle(source, flames);

            var main = flames.main;
            main.loop = true;
            main.playOnAwake = playOnAwake;
            main.simulationSpace = ParticleSystemSimulationSpace.World; // Emit 위치가 월드 좌표
            main.startSizeMultiplier *= GroundSizeScale;
            main.maxParticles = 2000;

            var emission = flames.emission;                            // 직접 뿜으니 자동 방출은 0
            emission.rateOverTime = 0f;
            var shape = flames.shape;
            shape.enabled = false;

            BossBurnScar scar = scarRoot.GetComponent<BossBurnScar>();
            if (scar != null)
            {
                SerializedObject so = new SerializedObject(scar);
                so.FindProperty("flameRate").floatValue = GroundFlameRate;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(scarRoot, ScarPath);
            PrefabUtility.UnloadPrefabContents(scarRoot);
            Debug.Log($"[BossStandFlameSetup] 지면 불꽃 변경 : {ScarPath}");
        }

        // [변경] 발악 몸 불꽃은 StandFlamesSmall이 어색해서 이전 UNI 불꽃으로 되돌린다
        //  열린 씬 BossRageGlow의 flamePrefab을 FX_BossRageFlame으로 다시 넣는다 (씬 저장은 직접)
        [MenuItem("PROJECT3D/Boss/발악 몸 불꽃을 이전 불꽃(FX_BossRageFlame)으로 되돌리기")]
        public static void RestoreBody()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(OldBodyPath);
            if (prefab == null)
            {
                Debug.LogError($"[BossStandFlameSetup] 이전 몸 불꽃 프리팹이 없습니다 : {OldBodyPath}");
                return;
            }

            foreach (BossRageGlow glow in Object.FindObjectsByType<BossRageGlow>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SerializedObject so = new SerializedObject(glow);
                SerializedProperty property = so.FindProperty("flamePrefab");
                if (property == null) continue;

                string before = property.objectReferenceValue != null ? property.objectReferenceValue.name : "없음";
                property.objectReferenceValue = prefab;
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(glow.gameObject.scene);
                Debug.Log($"[BossStandFlameSetup] {glow.name} 몸 불꽃 : {before} → {prefab.name} (씬 저장 필요)");
            }
        }

        // 파티클 모듈 값 · 렌더러(머티리얼 · 피벗 등)를 통째로 복사
        private static void CopyParticle(ParticleSystem source, ParticleSystem target)
        {
            EditorUtility.CopySerialized(source, target);
            ParticleSystemRenderer sourceRenderer = source.GetComponent<ParticleSystemRenderer>();
            ParticleSystemRenderer targetRenderer = target.GetComponent<ParticleSystemRenderer>();
            if (sourceRenderer != null && targetRenderer != null) EditorUtility.CopySerialized(sourceRenderer, targetRenderer);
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
