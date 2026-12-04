using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PROJECT3D
{
    // 맵의 Obstacle 오브젝트(나무 · 바위 · 건물)에 카메라 가림 반투명을 적용한다
    //  1. Obstacle 레이어 holder(맨 위 Obstacle 오브젝트)에 FadeTarget을 붙인다
    //  2. 그 아래 렌더러의 머티리얼을 EnvLit 복사본으로 바꾼다
    //     - 복사본은 우리 폴더(Material/Env)에 만든다. 원본 머티리얼 · 외부 에셋은 그대로
    //     - 셰이더마다 속성 이름이 달라서(URP Lit / Polyart 셰이더그래프 / Standard) 후보 이름을 순서대로 찾아 옮긴다
    //       옮기는 것 : 메인 텍스처(+타일링) · 색 · 노멀 · 알파 클립 · 부드러움 · 금속
    //     - 이미 만든 복사본이 있으면 다시 쓴다 (다시 만들려면 Material/Env의 그 파일을 지우고 실행)
    //  3. 풀 · 잎 · 빌보드 셰이더는 건너뛰고 로그에 목록만 남긴다 (C5 Env_Foliage에서 통일)
    //     [변경] TFF 나무 · 잎(외곽선 / 식물) → 디더 복사본 셰이더(EnvToonOutline / EnvToonVegetation)로 셰이더만 바꾼 복사본, 소나무 줄기(Trunk) → EnvLit
    //     → 이런 렌더러는 FadeTarget이 디더 대신 "그림자만 남기고 숨기기"로 처리한다
    //  - DragonNestMapBuilder가 맵을 만든 끝에 자동으로 부른다. 이미 만든 맵은 메뉴로 실행
    public static class EnvMaterialMapBuilder
    {
        private const string EnvShaderName  = "PROJECT3D/EnvLit";
        private const string MaterialFolder = "Assets/00. 3D Game/Material/Env";
        private const string MapRootName    = "Map_DragonNest_Art";

        // 셰이더마다 다른 속성 이름 후보 (앞에서부터 찾는다 : URP Lit → Polyart 셰이더그래프 → 옛 Standard)
        private static readonly string[] BaseMapNames     = { "_BaseMap", "_ColorMap", "_Color_Map", "_MainTex", "_AlbedoTexture" };
        private static readonly string[] BaseColorNames   = { "_BaseColor", "_ColorTint", "_Color_Tint", "_Color" };
        private static readonly string[] NormalMapNames   = { "_BumpMap", "_NormalMap", "_Normal_Map" };
        private static readonly string[] NormalScaleNames = { "_BumpScale", "_NormalIntensity", "_Normal_Intensity" };
        private static readonly string[] CutoffNames      = { "_Cutoff", "_AlphaClipThreshold" };

        // 디더를 붙이지 않는 셰이더 (셰이더 이름에 이 단어가 있으면 건너뜀) → C5
        private static readonly string[] SkipShaderWords = { "Leaves", "Foliage", "Billboard", "Grass", "TFF", "Vegetation", "Outline", "Particle" };

        // 새로 추가 : 셰이더에 디더가 이미 있어서 바꾸지 않는 셰이더 (지형 : 월드 좌표 · 세 방향 투영이라 EnvLit으로 바꾸면 텍스처가 사라진다)
        private static readonly string[] KeepShaderNames = { "PROJECT3D/WorldTerrain" };

        // 새로 추가 : EnvLit 대신 디더를 넣은 복사본 셰이더로 바꾸는 셰이더 (원본 → 복사본. 속성 이름이 같아서 셰이더만 바꾼다)
        //  TFF 나무 · 잎 : 툰 램프 · 외곽선 · 바람이 있어서 EnvLit으로 바꾸면 모양이 달라진다
        private static readonly Dictionary<string, string> DitherCopyShaders = new Dictionary<string, string>
        {
            { "Toon/TFF_CustomToonOutline",    "PROJECT3D/EnvToonOutline" },
            { "Toon/TFF_CustomToonVegetation", "PROJECT3D/EnvToonVegetation" },
        };

        // 새로 추가 : SkipShaderWords에 걸려도 EnvLit으로 바꾸는 셰이더 (소나무 줄기 : 바람 흔들림만 빠지고 모양은 같다)
        private static readonly string[] ForceEnvShaderWords = { "Trunk" };

        private const float DefaultSmoothness = 0.2f; // 부드러움 값이 없는 셰이더(셰이더그래프 ORM 맵 등)는 거칠게 (URP 기본 0.5는 번들거림)

        #region 메뉴

        [MenuItem("PROJECT3D/Map/드래곤 둥지 (에셋)/4. 가림 반투명 적용 (EnvLit + FadeTarget)")]
        public static void ApplyToScene()
        {
            GameObject root = GameObject.Find(MapRootName);
            if (root == null)
            {
                Debug.LogError($"[EnvMaterialMapBuilder] 씬에 {MapRootName}가 없습니다. 맵을 먼저 만드세요.");
                return;
            }

            Apply(root);
            EditorSceneManager.MarkSceneDirty(root.scene);
        }

        #endregion

        #region 외부 설정

        // root 아래 Obstacle 오브젝트 전부에 적용 (DragonNestMapBuilder.Build 끝에서도 부른다)
        public static void Apply(GameObject root)
        {
            int obstacleLayer = LayerMask.NameToLayer("Obstacle");
            Shader envShader = Shader.Find(EnvShaderName);
            if (obstacleLayer == -1 || envShader == null)
            {
                Debug.LogError($"[EnvMaterialMapBuilder] Obstacle 레이어 또는 {EnvShaderName} 셰이더가 없습니다.");
                return;
            }

            if (AssetDatabase.IsValidFolder(MaterialFolder) == false)
                AssetDatabase.CreateFolder("Assets/00. 3D Game/Material", "Env");

            Dictionary<Material, Material> converted = new Dictionary<Material, Material>(); // 원본 → 복사본 (같은 원본은 한 번만)
            HashSet<string> skipped = new HashSet<string>();                                 // 건너뛴 셰이더 (머티리얼)
            int holderCount = 0;
            int rendererCount = 0;

            // 새로 추가 : 예전에 지형 머티리얼(M_Terrain)을 EnvLit으로 바꿔 만든 복사본(텍스처가 없어 흰 절벽)은 원래 지형 머티리얼로 되돌린다
            Material terrainMaterial = AssetDatabase.LoadAssetAtPath<Material>(TerrainTextureGenerator.MaterialPath);
            string wrongTerrainPath = terrainMaterial != null ? $"{MaterialFolder}/{terrainMaterial.name}_Env.mat" : null;
            Material wrongTerrainCopy = wrongTerrainPath != null ? AssetDatabase.LoadAssetAtPath<Material>(wrongTerrainPath) : null;
            if (wrongTerrainCopy != null) converted.Add(wrongTerrainCopy, terrainMaterial);

            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                // holder = 맨 위의 Obstacle 오브젝트 (빌더가 holder부터 아래로 레이어를 한꺼번에 정한다)
                GameObject holder = all[i].gameObject;
                if (holder.layer != obstacleLayer) continue;
                if (all[i].parent != null && all[i].parent.gameObject.layer == obstacleLayer) continue;

                // 보이지 않는 경계 벽처럼 렌더러가 없으면 건너뜀
                Renderer[] renderers = holder.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) continue;

                // 1. FadeTarget
                if (holder.GetComponent<FadeTarget>() == null)
                {
                    Undo.AddComponent<FadeTarget>(holder);
                    holderCount++;
                }

                // 2. 머티리얼 교체
                for (int j = 0; j < renderers.Length; j++)
                {
                    if (renderers[j] is MeshRenderer == false && renderers[j] is SkinnedMeshRenderer == false) continue;

                    Material[] materials = renderers[j].sharedMaterials;
                    bool changed = false;
                    for (int k = 0; k < materials.Length; k++)
                    {
                        Material envMaterial = GetEnvMaterial(materials[k], envShader, converted, skipped);
                        if (envMaterial == null || envMaterial == materials[k]) continue;

                        materials[k] = envMaterial;
                        changed = true;
                    }

                    if (changed == false) continue;
                    Undo.RecordObject(renderers[j], "Apply EnvLit");
                    renderers[j].sharedMaterials = materials;
                    rendererCount++;
                }
            }

            // 새로 추가 : 되돌린 뒤 흰 지형 복사본 파일은 지운다 (이제 아무도 안 씀)
            if (wrongTerrainCopy != null)
            {
                converted.Remove(wrongTerrainCopy);
                AssetDatabase.DeleteAsset(wrongTerrainPath);
                Debug.Log($"[EnvMaterialMapBuilder] 흰 지형 복사본 {wrongTerrainPath}을 원래 지형 머티리얼로 되돌리고 지웠습니다.");
            }

            AssetDatabase.SaveAssets();

            string skippedText = skipped.Count == 0 ? "없음" : "\n  - " + string.Join("\n  - ", skipped);
            Debug.Log($"[EnvMaterialMapBuilder] 완료 : FadeTarget 새로 붙임 {holderCount}, 머티리얼 바꾼 렌더러 {rendererCount}, 복사본 {converted.Count}개 ({MaterialFolder})\n"
                + $"건너뛴 셰이더 {skipped.Count}종 (C5에서 통일. 가리면 그림자만 남기고 숨김) : {skippedText}");
        }

        #endregion

        #region 내부 설정

        // 원본에 맞는 EnvLit 복사본 (못 바꾸면 null)
        private static Material GetEnvMaterial(Material source, Shader envShader, Dictionary<Material, Material> converted, HashSet<string> skipped)
        {
            if (source == null || source.shader == null) return null;
            if (converted.TryGetValue(source, out Material cached)) return cached; // [변경] 먼저 확인 (흰 지형 복사본 → 원래 지형 머티리얼)
            if (source.shader == envShader) return source; // 이미 바꾼 것

            string shaderName = source.shader.name;
            if (System.Array.IndexOf(KeepShaderNames, shaderName) != -1) return source; // 새로 추가 : 디더가 있는 자체 셰이더는 그대로
            if (DitherCopyShaders.ContainsValue(shaderName)) return source;             // 새로 추가 : 이미 디더 복사본 셰이더

            // 새로 추가 : 디더 복사본 셰이더가 있으면 그 셰이더로 (셰이더를 못 찾으면 건너뜀)
            Shader copyShader = null;
            if (DitherCopyShaders.TryGetValue(shaderName, out string copyShaderName))
            {
                copyShader = Shader.Find(copyShaderName);
                if (copyShader == null)
                {
                    skipped.Add($"{shaderName} ({source.name}, {copyShaderName} 셰이더 없음)");
                    return null;
                }
            }
            else if (ContainsAny(shaderName, ForceEnvShaderWords) == false) // [변경] 줄기 등은 건너뛰지 않음
            {
                for (int i = 0; i < SkipShaderWords.Length; i++)
                {
                    if (shaderName.Contains(SkipShaderWords[i]) == false) continue;
                    skipped.Add($"{shaderName} ({source.name})");
                    return null;
                }
            }

            // 씬에만 있는 머티리얼(에셋 파일이 없는 것)은 복사본 이름을 정할 수 없어서 건너뛴다
            if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(source)))
            {
                skipped.Add($"{shaderName} ({source.name}, 에셋 파일 없음)");
                return null;
            }

            // 이미 만든 복사본이 있으면 다시 쓴다
            string path = $"{MaterialFolder}/{source.name}_Env.mat";
            Material envMaterial = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (envMaterial == null)
            {
                if (copyShader != null)
                {
                    // [변경] 디더 복사본 셰이더 : 원본 머티리얼을 그대로 복사하고 셰이더만 바꾼다 (속성 이름 같음)
                    envMaterial = new Material(source) { name = source.name + "_Env" };
                    envMaterial.shader = copyShader;
                }
                else
                {
                    envMaterial = new Material(envShader) { name = source.name + "_Env" };
                    CopyProperties(source, envMaterial);
                }
                AssetDatabase.CreateAsset(envMaterial, path);
            }

            converted.Add(source, envMaterial);
            return envMaterial;
        }

        // 원본 → EnvLit (URP Lit 속성 이름)
        private static void CopyProperties(Material source, Material target)
        {
            // 메인 텍스처 + 타일링
            string baseMapName = FindTexture(source, BaseMapNames);
            if (baseMapName != null)
            {
                target.SetTexture("_BaseMap", source.GetTexture(baseMapName));
                target.SetTextureScale("_BaseMap", source.GetTextureScale(baseMapName));
                target.SetTextureOffset("_BaseMap", source.GetTextureOffset(baseMapName));
            }

            // 색 (셰이더그래프 틴트는 알파 0이 "안 씀"이라 흰색으로)
            string colorName = FindProperty(source, BaseColorNames);
            Color color = colorName != null ? source.GetColor(colorName) : Color.white;
            if (color.a <= 0f) color = Color.white;
            color.a = 1f;
            target.SetColor("_BaseColor", color);

            // 노멀
            string normalName = FindTexture(source, NormalMapNames);
            if (normalName != null)
            {
                target.SetTexture("_BumpMap", source.GetTexture(normalName));
                target.EnableKeyword("_NORMALMAP");

                string normalScaleName = FindProperty(source, NormalScaleNames);
                if (normalScaleName != null) target.SetFloat("_BumpScale", source.GetFloat(normalScaleName));
            }

            // 알파 클립
            bool alphaClip = source.IsKeywordEnabled("_ALPHATEST_ON") || (source.HasProperty("_AlphaClip") && source.GetFloat("_AlphaClip") > 0.5f);
            if (alphaClip)
            {
                string cutoffName = FindProperty(source, CutoffNames);
                target.SetFloat("_AlphaClip", 1f);
                target.SetFloat("_Cutoff", cutoffName != null ? source.GetFloat(cutoffName) : 0.5f);
                target.EnableKeyword("_ALPHATEST_ON");
                target.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }

            // 부드러움 · 금속 (없으면 거칠고 금속 아님)
            target.SetFloat("_Smoothness", source.HasProperty("_Smoothness") ? source.GetFloat("_Smoothness") : DefaultSmoothness);
            target.SetFloat("_Metallic", source.HasProperty("_Metallic") ? source.GetFloat("_Metallic") : 0f);

            // 양면 등 컬링 (URP Lit 계열만 같은 이름)
            if (source.HasProperty("_Cull")) target.SetFloat("_Cull", source.GetFloat("_Cull"));
        }

        // 셰이더에 있고 텍스처가 들어 있는 첫 후보
        private static string FindTexture(Material material, string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (material.HasTexture(names[i]) && material.GetTexture(names[i]) != null) return names[i];
            }
            return null;
        }

        // 새로 추가 : text에 words 중 하나라도 들어 있는지
        private static bool ContainsAny(string text, string[] words)
        {
            for (int i = 0; i < words.Length; i++)
            {
                if (text.Contains(words[i])) return true;
            }
            return false;
        }

        // 셰이더에 있는 첫 후보
        private static string FindProperty(Material material, string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (material.HasProperty(names[i])) return names[i];
            }
            return null;
        }

        #endregion
    }
}
