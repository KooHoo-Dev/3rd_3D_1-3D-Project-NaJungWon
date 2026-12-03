using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;

namespace PROJECT3D
{
    // 외부 파티클(MasterStylizedProjectiles) 셰이더 중 URP 17에서 컴파일 에러가 나는 것을 우리 복사본 셰이더로 바꾼다
    //  - 에러 원인 : 옛 URP용 코드가 EncodeMeshRenderingLayer(renderingLayers)를 부름 (URP 17은 인자 없음)
    //  - 복사본 셰이더 : Assets/00. 3D Game/Shader/Particle/ (이름 PROJECT3D/Particle/...)
    //  1. 우리 프리팹(외부 에셋 · Legacy 폴더 제외)의 모든 렌더러를 훑는다 (중첩된 외부 프리팹 포함, 파티클 트레일 머티리얼 포함)
    //  2. 에러 셰이더를 쓰는 머티리얼은 Material/Particle/에 복사본을 만들고, 복사본의 셰이더만 우리 셰이더로 바꾼다
    //  3. 렌더러가 복사본 머티리얼을 쓰게 바꿔 저장한다 (중첩 프리팹은 오버라이드로 저장됨)
    //  - 외부 에셋 원본(셰이더 · 머티리얼 · 프리팹)은 건드리지 않는다. 여러 번 눌러도 같은 결과
    public static class ParticleShaderMaterialFixer
    {
        private const string SourceShaderFolder = "Assets/99. External Assets/Particles/MasterStylizedProjectiles/Shaders/";
        private const string FixedShaderFolder = "Assets/00. 3D Game/Shader/Particle/";
        private const string MaterialParent = "Assets/00. 3D Game/Material";
        private const string MaterialFolder = MaterialParent + "/Particle";
        private const string ExternalRoot = "Assets/99. External Assets/";

        // 복사본을 만든 셰이더 (같은 파일 이름으로 두 폴더에 있음)
        private static readonly string[] ShaderNames = { "Blood", "Icicle", "PowDissolve", "SimpleEmissive", "SwordBeam", "Trail" };

        [MenuItem("PROJECT3D/Particle/Fix Particle Shaders (URP 17)")]
        public static void Run()
        {
            // 원본 셰이더 GUID → 복사본 셰이더 GUID
            var shaderGuidMap = new Dictionary<string, string>();
            foreach (string name in ShaderNames)
            {
                string src = AssetDatabase.AssetPathToGUID(SourceShaderFolder + name + ".shader");
                string dst = AssetDatabase.AssetPathToGUID(FixedShaderFolder + name + ".shader");
                if (string.IsNullOrEmpty(src) || string.IsNullOrEmpty(dst))
                {
                    Debug.LogError($"[ParticleShaderFix] 셰이더를 찾지 못함 : {name} (원본 또는 복사본)");
                    return;
                }
                shaderGuidMap[src] = dst;
            }

            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder(MaterialParent, "Particle");

            var materialMap = new Dictionary<Material, Material>(); // 원본 → 복사본
            int prefabCount = 0;

            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith(ExternalRoot) || path.Contains("/Legacy/")) continue;

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                bool changed = false;

                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    Material[] mats = renderer.sharedMaterials; // ParticleSystemRenderer는 [1]이 트레일 머티리얼
                    bool rendererChanged = false;

                    for (int i = 0; i < mats.Length; i++)
                    {
                        Material copy = GetFixedMaterial(mats[i], shaderGuidMap, materialMap);
                        if (copy == null) continue;
                        mats[i] = copy;
                        rendererChanged = true;
                    }

                    if (rendererChanged)
                    {
                        renderer.sharedMaterials = mats;
                        changed = true;
                    }
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    prefabCount++;
                    Debug.Log($"[ParticleShaderFix] 프리팹 교체 : {path}");
                }
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[ParticleShaderFix] 끝 : 머티리얼 복사본 {materialMap.Count}개, 프리팹 {prefabCount}개");
        }

        // 에러 셰이더를 쓰는 머티리얼이면 복사본을 돌려준다 (없으면 만든다). 아니면 null
        private static Material GetFixedMaterial(Material src, Dictionary<string, string> shaderGuidMap, Dictionary<Material, Material> materialMap)
        {
            if (src == null || src.shader == null) return null;

            string srcPath = AssetDatabase.GetAssetPath(src);
            if (!srcPath.StartsWith(ExternalRoot)) return null; // 이미 우리 머티리얼

            string shaderGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(src.shader));
            if (!shaderGuidMap.TryGetValue(shaderGuid, out string fixedGuid)) return null;

            if (materialMap.TryGetValue(src, out Material cached)) return cached;

            string copyPath = MaterialFolder + "/" + Path.GetFileName(srcPath);
            Material copy = AssetDatabase.LoadAssetAtPath<Material>(copyPath);
            if (copy == null)
            {
                AssetDatabase.CopyAsset(srcPath, copyPath);

                // 셰이더 참조 GUID만 바꾼다 (복사본 셰이더는 내용이 같아서 속성 · 키워드 · 렌더 큐가 그대로 유지됨)
                string text = File.ReadAllText(copyPath);
                text = text.Replace("guid: " + shaderGuid, "guid: " + fixedGuid);
                File.WriteAllText(copyPath, text);
                AssetDatabase.ImportAsset(copyPath, ImportAssetOptions.ForceUpdate);

                copy = AssetDatabase.LoadAssetAtPath<Material>(copyPath);
                Debug.Log($"[ParticleShaderFix] 머티리얼 복사 : {srcPath} → {copyPath}");
            }

            materialMap[src] = copy;
            return copy;
        }
    }
}
