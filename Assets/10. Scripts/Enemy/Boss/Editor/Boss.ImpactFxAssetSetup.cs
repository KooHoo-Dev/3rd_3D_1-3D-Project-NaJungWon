// ===== 새로 추가 : 파일 전체 (보스 밀어내기 · 점프슬램 범위 이펙트 에셋 준비) =====
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PROJECT3D
{
    // Eric VFX 'Ground Crack & Explosion' 이펙트 3개로 보스 전용 이펙트 프리팹을 만들고 판정 프리팹에 연결한다 ('보스 패턴 에셋 준비' 메뉴가 부른다)
    //  - 원본 패키지를 지워도 쓸 수 있게 : 이펙트가 쓰는 머티리얼 · 텍스처 · 메시 · 쉐이더를 Boss/Impact 아래로 복사하고 프리팹이 복사본을 보게 바꾼다
    //    (원본 프리팹은 펼쳐서(Unpack) 복사 → 원본과 연결이 없는 새 프리팹. 원본 파일은 그대로)
    //  - 한 번 나오고 끝나는 이펙트 : 반복 재생을 전부 끄고, 빈 묶음 파티클(렌더러 꺼짐)은 안 뿜게 → 파티클이 다 끝나면 ParticleEffect가 풀로 반납
    //  - 크기 : 만들 때 한 번, 판정 반경 ÷ 이펙트 원래 반경으로 루트 크기를 정한다 (이후 실행 중에는 안 바꾼다)
    //      FX_BossJumpSlamImpact : Lava 전체 + DecalShock의 충격파 부분(bomb · ring · decal · wm-g03 · stone) → Hit_BossJumpSlam
    //      FX_BossPushShock      : DecalShock 그대로                                                   → Hit_BossPush (이륙 · 발악 포효)
    //      FX_BossSweepAir       : Air (aura (1) · aura (2) · ray 삭제), aura_dust는 도는 방향을 따라 회전 → Hit_BossTurnSweep
    //  - 이미 있는 프리팹은 건드리지 않는다 (다시 만들려면 지우고 메뉴 실행)
    public static class BossImpactFxAssetSetup
    {
        private const string Folder       = "Assets/00. 3D Game/Boss/Impact";
        private const string SourceFolder = "Assets/99. External Assets/Particles/Eric VFX Studio/";
        private const string SourcePrefabs = SourceFolder + "Game VFX - Ground Crack & Explosion/Prefabs/URP/";
        private const string LavaSource       = SourcePrefabs + "FX_Crack_Lava.prefab";
        private const string DecalShockSource = SourcePrefabs + "FX_Crack_DecalShock.prefab";
        private const string AirSource        = SourcePrefabs + "FX_Crack_Air.prefab";

        private const string JumpSlamFxPath = Folder + "/FX_BossJumpSlamImpact.prefab";
        private const string PushFxPath     = Folder + "/FX_BossPushShock.prefab";
        private const string SweepFxPath    = Folder + "/FX_BossSweepAir.prefab";

        private const string JumpSlamHitPath = "Assets/00. 3D Game/Boss/Hit_BossJumpSlam.prefab";
        private const string PushHitPath     = "Assets/00. 3D Game/Boss/Hit_BossPush.prefab";
        private const string SweepHitPath    = "Assets/00. 3D Game/Boss/Hit_BossTurnSweep.prefab";

        // 이펙트 원래 반경 (미터, 크기 1일 때 눈으로 보이는 대략의 범위). 판정 반경 ÷ 이 값 = 루트 크기
        private const float LavaRadius       = 14f;
        private const float DecalShockRadius = 12f;
        private const float AirRadius        = 10f;

        private static readonly string[] JumpSlamShockParts = { "ring", "decal", "wm-g03", "stone" }; // DecalShock에서 가져올 충격파 부분 (bomb의 자식)
        private static readonly string[] AirRemoveParts     = { "aura (1)", "aura (2)", "ray" };       // Air에서 지울 것 (ground의 자식)

        public static void Setup()
        {
            if (File.Exists(JumpSlamFxPath) && File.Exists(PushFxPath) && File.Exists(SweepFxPath))
            {
                LinkAll();
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(LavaSource) == null
                || AssetDatabase.LoadAssetAtPath<GameObject>(DecalShockSource) == null
                || AssetDatabase.LoadAssetAtPath<GameObject>(AirSource) == null)
            {
                Debug.LogError($"[BossImpactFxAssetSetup] 원본 이펙트를 찾지 못했습니다 (Ground Crack & Explosion 패키지 필요) : {SourcePrefabs}");
                return;
            }

            if (AssetDatabase.IsValidFolder(Folder) == false)
                AssetDatabase.CreateFolder("Assets/00. 3D Game/Boss", "Impact");

            Dictionary<string, string> guidMap = CopyDependencies(new[] { LavaSource, DecalShockSource, AirSource });

            CreateJumpSlamFx(guidMap);
            CreatePushFx(guidMap);
            CreateSweepFx(guidMap);
            LinkAll();
        }

        #region 의존 에셋 복사

        // 원본 이펙트가 쓰는 머티리얼 · 텍스처 · 메시 · 쉐이더를 종류별 폴더로 복사. 원본 guid → 복사본 guid 표를 돌려준다
        private static Dictionary<string, string> CopyDependencies(string[] sources)
        {
            Dictionary<string, string> guidMap = new Dictionary<string, string>();
            Dictionary<string, string> usedPaths = new Dictionary<string, string>(); // 복사 경로 → 원본 경로 (이름이 겹치면 다른 이름으로)
            List<string> copiedMaterials = new List<string>();

            foreach (string path in AssetDatabase.GetDependencies(sources, true))
            {
                if (path.StartsWith(SourceFolder) == false) continue; // URP 기본 에셋 등은 그대로 쓴다
                string extension = Path.GetExtension(path).ToLower();
                if (extension == ".prefab" || extension == ".cs") continue;

                string subFolder = GetSubFolder(extension);
                if (AssetDatabase.IsValidFolder(Folder + "/" + subFolder) == false)
                    AssetDatabase.CreateFolder(Folder, subFolder);

                string destination = Folder + "/" + subFolder + "/" + Path.GetFileName(path);
                if (usedPaths.TryGetValue(destination, out string usedBy) && usedBy != path)
                    destination = AssetDatabase.GenerateUniqueAssetPath(destination); // 다른 폴더의 같은 이름
                usedPaths[destination] = path;

                if (File.Exists(destination) == false)
                {
                    AssetDatabase.CopyAsset(path, destination);
                    if (extension == ".shader") RenameShader(destination);
                }
                if (extension == ".mat") copiedMaterials.Add(destination);

                guidMap[AssetDatabase.AssetPathToGUID(path)] = AssetDatabase.AssetPathToGUID(destination);
            }

            // 복사한 머티리얼이 복사한 텍스처 · 쉐이더를 보게
            foreach (string material in copiedMaterials) RemapGuids(material, guidMap);

            Debug.Log($"[BossImpactFxAssetSetup] 이펙트 에셋 {guidMap.Count}개 복사 : {Folder}");
            return guidMap;
        }

        private static string GetSubFolder(string extension)
        {
            switch (extension)
            {
                case ".mat":    return "Materials";
                case ".shader":
                case ".cginc":
                case ".hlsl":   return "Shaders";
                case ".fbx":
                case ".obj":    return "Meshes";
                default:        return "Textures";
            }
        }

        // 복사한 쉐이더 이름이 원본과 겹치지 않게 (Eric/... → PROJECT3D/BossFx/...)
        private static void RenameShader(string path)
        {
            string text = File.ReadAllText(path);
            int index = text.IndexOf("Shader \"Eric/");
            if (index < 0) return;
            text = text.Substring(0, index) + "Shader \"PROJECT3D/BossFx/" + text.Substring(index + "Shader \"Eric/".Length);
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        // 파일 안의 원본 guid를 복사본 guid로 바꾼다 (머티리얼 · 프리팹)
        private static void RemapGuids(string path, Dictionary<string, string> guidMap)
        {
            string text = File.ReadAllText(path);
            string changed = text;
            foreach (KeyValuePair<string, string> pair in guidMap)
                changed = changed.Replace("guid: " + pair.Key, "guid: " + pair.Value);
            if (changed == text) return;

            File.WriteAllText(path, changed);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        #endregion

        #region 프리팹

        // Lava 전체 + DecalShock의 충격파 부분
        private static void CreateJumpSlamFx(Dictionary<string, string> guidMap)
        {
            if (File.Exists(JumpSlamFxPath)) return;

            GameObject root = new GameObject("FX_BossJumpSlamImpact");
            AddEmptyParticle(root); // 자식 파티클을 묶어서 같이 재생 · 끝났는지 확인

            GameObject lava = InstantiateUnpacked(LavaSource);
            lava.transform.SetParent(root.transform, false);

            GameObject shock = InstantiateUnpacked(DecalShockSource);
            Transform bomb = shock.transform.Find("bomb");
            if (bomb != null)
            {
                for (int i = bomb.childCount - 1; i >= 0; i--)
                {
                    Transform child = bomb.GetChild(i);
                    if (System.Array.IndexOf(JumpSlamShockParts, child.name) < 0) Object.DestroyImmediate(child.gameObject);
                }
                bomb.SetParent(root.transform, false);
            }
            Object.DestroyImmediate(shock);

            SavePrefab(root, JumpSlamFxPath, JumpSlamHitPath, LavaRadius, guidMap);
        }

        // DecalShock 그대로
        private static void CreatePushFx(Dictionary<string, string> guidMap)
        {
            if (File.Exists(PushFxPath)) return;

            GameObject root = InstantiateUnpacked(DecalShockSource);
            root.name = "FX_BossPushShock";
            SavePrefab(root, PushFxPath, PushHitPath, DecalShockRadius, guidMap);
        }

        // Air에서 aura (1) · aura (2) · ray를 지우고, aura_dust는 도는 방향에 맞춰 회전
        private static void CreateSweepFx(Dictionary<string, string> guidMap)
        {
            if (File.Exists(SweepFxPath)) return;

            GameObject root = InstantiateUnpacked(AirSource);
            root.name = "FX_BossSweepAir";

            Transform ground = root.transform.Find("ground");
            if (ground != null)
            {
                foreach (string part in AirRemoveParts)
                {
                    Transform child = ground.Find(part);
                    if (child != null) Object.DestroyImmediate(child.gameObject);
                }
            }

            Transform dust = ground != null ? ground.Find("aura_dust") : null;
            ParticleSpinDirection spin = root.AddComponent<ParticleSpinDirection>();
            SerializedObject spinSo = new SerializedObject(spin);
            SerializedProperty particles = spinSo.FindProperty("spinParticles");
            particles.arraySize = dust != null ? 1 : 0;
            if (dust != null) particles.GetArrayElementAtIndex(0).objectReferenceValue = dust.GetComponent<ParticleSystem>();
            spinSo.ApplyModifiedPropertiesWithoutUndo();

            SavePrefab(root, SweepFxPath, SweepHitPath, AirRadius, guidMap);
        }

        private static GameObject InstantiateUnpacked(string path)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            return instance;
        }

        // 아무것도 안 뿜는 묶음용 파티클 (렌더러 꺼짐)
        private static void AddEmptyParticle(GameObject go)
        {
            go.AddComponent<ParticleSystem>();
            go.GetComponent<ParticleSystemRenderer>().enabled = false;
        }

        // 한 번만 재생 · 크기 맞추기 · ParticleEffect 붙이기 → 저장 → 복사본 에셋을 보게
        private static void SavePrefab(GameObject root, string path, string hitPath, float effectRadius, Dictionary<string, string> guidMap)
        {
            MakeOneShot(root);

            // 크기 : 판정 반경 ÷ 이펙트 원래 반경 (만들 때 한 번만)
            HitUnit hit = AssetDatabase.LoadAssetAtPath<HitUnit>(hitPath);
            float scale = hit != null ? hit.HitRadius / effectRadius : 1f;
            root.transform.localScale = Vector3.one * scale;

            ParticleEffect effect = root.AddComponent<ParticleEffect>();
            SerializedObject effectSo = new SerializedObject(effect);
            effectSo.FindProperty("particle").objectReferenceValue = root.GetComponent<ParticleSystem>();
            effectSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            RemapGuids(path, guidMap);
            Debug.Log($"[BossImpactFxAssetSetup] 프리팹 생성 : {path} (크기 {scale:0.##})");
        }

        // 반복 재생을 전부 끄고, 렌더러가 꺼진 묶음 파티클은 안 뿜게 (자식이 다 끝나면 IsAlive가 false → 풀로 반납)
        private static void MakeOneShot(GameObject root)
        {
            foreach (ParticleSystem particle in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particle.main;
                main.loop = false;
                main.playOnAwake = true;

                ParticleSystemRenderer renderer = particle.GetComponent<ParticleSystemRenderer>();
                if (renderer != null && renderer.enabled == false)
                {
                    ParticleSystem.EmissionModule emission = particle.emission;
                    emission.enabled = false;
                    main.duration = 0.1f;
                }
            }
        }

        #endregion

        #region 판정 연결

        private static void LinkAll()
        {
            Link(JumpSlamHitPath, JumpSlamFxPath);
            Link(PushHitPath, PushFxPath);
            Link(SweepHitPath, SweepFxPath);
        }

        // 판정 프리팹(SummonHit)의 폭발 이펙트를 보스 이펙트로
        private static void Link(string hitPath, string fxPath)
        {
            SummonHit hit = AssetDatabase.LoadAssetAtPath<SummonHit>(hitPath);
            ParticleEffect fx = AssetDatabase.LoadAssetAtPath<ParticleEffect>(fxPath);
            if (hit == null || fx == null) return;

            SerializedObject so = new SerializedObject(hit);
            SerializedProperty property = so.FindProperty("explodeEffect");
            if (property.objectReferenceValue == fx) return;

            property.objectReferenceValue = fx;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hit);
            Debug.Log($"[BossImpactFxAssetSetup] 이펙트 연결 : {hitPath} → {fxPath}");
        }

        #endregion
    }
}
