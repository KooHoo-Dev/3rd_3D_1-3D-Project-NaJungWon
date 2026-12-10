// ===== 새로 추가 : 파일 전체 (화염 공격 탄 자국 에셋 준비) =====
using UnityEditor;
using UnityEngine;

namespace PROJECT3D
{
    // 보스 화염 공격이 지나간 바닥(BossBurnScar)에 쓰는 텍스처 · 머티리얼 · 프리팹을 만든다 ('보스 패턴 에셋 준비' 메뉴가 부른다)
    //  - 텍스처 : BurningShader 패키지의 숯 마스크(masks.tga)를 우리 폴더로 복사 (원본은 그대로. 패키지를 지워도 남는다)
    //  - 머티리얼 : M_BossBurnScar (PROJECT3D/BossBurnScar)
    //  - 프리팹 FX_BossBurnScar : 바닥 판 + 불꽃 · 연기 파티클 (불꽃은 BossBurnScar가 Emit으로 뿜는다)
    //  - 화염구(Hit_BossFireball)의 burnScarPrefab이 비어 있으면 연결
    //  - 용암 에셋(BossLavaAssetSetup)의 불 · 연기 머티리얼과 파티클 도우미를 같이 쓴다 → 용암 준비 뒤에 부른다
    //  - 이미 있는 에셋은 건드리지 않는다 (다시 만들려면 지우고 메뉴 실행)
    public static class BossBurnAssetSetup
    {
        private const string Folder        = "Assets/00. 3D Game/Boss/Burn";
        private const string SourceMask    = "Assets/BurningShader/Assets/Textures/Special/masks.tga";
        private const string MaskPath      = Folder + "/T_BossBurnMask.tga";
        private const string ScarMatPath   = Folder + "/M_BossBurnScar.mat";
        private const string ScarFxPath    = Folder + "/FX_BossBurnScar.prefab";
        private const string FireballPath  = "Assets/00. 3D Game/Boss/Hit_BossFireball.prefab";
        private const string GlowMatPath   = Folder + "/M_BossRageGlow.mat";       // 새로 추가 : 발악 용암 빛
        private const string EmbersPath    = Folder + "/FX_BossRageEmbers.prefab"; // 새로 추가 : 발악 불티
        private const string DragonEmissivePath = "Assets/99. External Assets/Model/HeroicFantasyCreaturesFullPackVol3/Elemental Dragons Pack/Volcano Dragon/Textures/T_VolcanoDragon_Emissive.tga"; // 새로 추가 : 읽기만 한다

        public static void Setup()
        {
            if (AssetDatabase.IsValidFolder(Folder) == false)
                AssetDatabase.CreateFolder("Assets/00. 3D Game/Boss", "Burn");

            CopyMask();
            CreateMaterial();
            CreateScarFx();
            LinkFireball();
            CreateGlowMaterial(); // 새로 추가 : 발악 용암 빛 (BossRageGlow)
            CreateEmbers();       // 새로 추가 : 발악 불티
        }

        // 숯 마스크 복사 : 데이터 텍스처라 sRGB 끔, 바닥에 반복해서 깔므로 Repeat
        private static void CopyMask()
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath) != null) return;
            if (AssetDatabase.CopyAsset(SourceMask, MaskPath) == false)
            {
                Debug.LogError($"[BossBurnAssetSetup] 숯 마스크를 찾지 못했습니다 (BurningShader 패키지 필요) : {SourceMask}");
                return;
            }

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(MaskPath);
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.SaveAndReimport();
            Debug.Log($"[BossBurnAssetSetup] 텍스처 복사 : {MaskPath}");
        }

        private static void CreateMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(ScarMatPath) != null) return;

            Material scar = new Material(Shader.Find("PROJECT3D/BossBurnScar"));
            scar.SetTexture("_MaskTex", AssetDatabase.LoadAssetAtPath<Texture2D>(MaskPath));
            AssetDatabase.CreateAsset(scar, ScarMatPath);
            Debug.Log($"[BossBurnAssetSetup] 머티리얼 생성 : {ScarMatPath}");
        }

        // 루트(BossBurnScar) + Scar(눕힌 Quad) + Flames · Smoke (반복 재생 · 비율 0 → 스크립트가 Emit)
        private static void CreateScarFx()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ScarFxPath) != null)
            {
                UpgradeScarToBox(); // [변경] 예전(눕힌 Quad)으로 만든 프리팹이면 상자로 바꾼다
                return;
            }

            Material fire = AssetDatabase.LoadAssetAtPath<Material>(BossLavaAssetSetup.FireMatPath);
            Material smokeMat = AssetDatabase.LoadAssetAtPath<Material>(BossLavaAssetSetup.SmokeMatPath);

            GameObject root = new GameObject("FX_BossBurnScar");
            BossBurnScar scar = root.AddComponent<BossBurnScar>();

            // [변경] 바닥 판(눕힌 Quad) → 범위를 감싸는 상자 (박스 투영. 크기 · 위치는 BossBurnScar가 모양에 맞춘다)
            GameObject plate = new GameObject("Scar");
            plate.transform.SetParent(root.transform, false);
            plate.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            MeshRenderer plateRenderer = plate.AddComponent<MeshRenderer>();
            plateRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(ScarMatPath);
            plateRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            plateRenderer.receiveShadows = false;

            // 불꽃 : 바닥에서 피어올라 짧게 타오르는 불
            ParticleSystem flames = BossLavaAssetSetup.CreateChild(root, "Flames");
            BossLavaAssetSetup.SetupMain(flames, 5f, new Vector2(0.5f, 0.9f), new Vector2(1.5f, 3f), new Vector2(0.6f, 1.3f), -0.1f);
            SetLoopForEmit(flames, 600);
            BossLavaAssetSetup.SetShapeOff(flames);
            BossLavaAssetSetup.SetColorOverLifetime(flames, new Color(1f, 0.85f, 0.4f), new Color(1f, 0.4f, 0.05f), new Color(0.5f, 0.06f, 0.02f), 0.35f);
            BossLavaAssetSetup.SetSizeOverLifetime(flames, 1f, 0.3f);
            BossLavaAssetSetup.SetRenderer(flames, fire, ParticleSystemRenderMode.Billboard, 0f);

            // 연기 : 옅은 검은 연기
            ParticleSystem smoke = BossLavaAssetSetup.CreateChild(root, "Smoke");
            BossLavaAssetSetup.SetupMain(smoke, 5f, new Vector2(1.5f, 2.5f), new Vector2(0.8f, 1.6f), new Vector2(1.2f, 2.2f), -0.05f);
            SetLoopForEmit(smoke, 150);
            BossLavaAssetSetup.SetShapeOff(smoke);
            BossLavaAssetSetup.SetColorOverLifetime(smoke, new Color(0.25f, 0.12f, 0.08f), new Color(0.12f, 0.11f, 0.1f), new Color(0.08f, 0.08f, 0.08f), 0.4f);
            BossLavaAssetSetup.SetSizeOverLifetime(smoke, 0.6f, 1.5f);
            BossLavaAssetSetup.SetRenderer(smoke, smokeMat, ParticleSystemRenderMode.Billboard, 0f);

            SerializedObject scarSo = new SerializedObject(scar);
            scarSo.FindProperty("scarRenderer").objectReferenceValue = plateRenderer;
            scarSo.FindProperty("flames").objectReferenceValue = flames;
            scarSo.FindProperty("smoke").objectReferenceValue = smoke;
            scarSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, ScarFxPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[BossBurnAssetSetup] 프리팹 생성 : {ScarFxPath}");
        }

        // 새로 추가 : 자식 Scar의 메시가 Quad면 Cube로 (guid 유지 → 화염구 연결이 그대로)
        private static void UpgradeScarToBox()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ScarFxPath);
            Transform plate = root.transform.Find("Scar");
            MeshFilter filter = plate != null ? plate.GetComponent<MeshFilter>() : null;
            Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (filter != null && filter.sharedMesh != cube)
            {
                filter.sharedMesh = cube;
                plate.localRotation = Quaternion.identity;
                PrefabUtility.SaveAsPrefabAsset(root, ScarFxPath);
                Debug.Log($"[BossBurnAssetSetup] 탄 자국을 상자(바닥 투영)로 바꿈 : {ScarFxPath}");
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        // 스스로는 안 뿜고(비율 0) 계속 재생 중으로 둔다 → 스크립트가 Emit한 입자만 움직인다
        private static void SetLoopForEmit(ParticleSystem particle, int maxParticles)
        {
            ParticleSystem.MainModule main = particle.main;
            main.loop = true;
            main.maxParticles = maxParticles;
            BossLavaAssetSetup.SetRate(particle, 0f);
        }

        // ===== 새로 추가 : 발악 용암 빛 · 불티 (BossRageGlow) =====
        // 드래곤 원래 발광 맵을 넣어 용암 틈 자리를 안다 (텍스처는 읽기만, 원본 그대로)
        private static void CreateGlowMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(GlowMatPath) != null) return;

            Material glow = new Material(Shader.Find("PROJECT3D/BossRageGlow"));
            glow.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(DragonEmissivePath));
            AssetDatabase.CreateAsset(glow, GlowMatPath);
            Debug.Log($"[BossBurnAssetSetup] 머티리얼 생성 : {GlowMatPath}");
        }

        // 작은 불티 : 몸 표면에서 튀어 올라 일렁이며 날아가다 꺼진다. 모양(스킨 메시 표면)은 BossRageGlow가 몸에 붙일 때 정한다
        private static void CreateEmbers()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(EmbersPath) != null) return;

            GameObject root = new GameObject("FX_BossRageEmbers");
            ParticleSystem embers = root.AddComponent<ParticleSystem>();
            BossLavaAssetSetup.SetupMain(embers, 5f, new Vector2(0.6f, 1.4f), new Vector2(1f, 3f), new Vector2(0.06f, 0.16f), -0.15f);

            ParticleSystem.MainModule main = embers.main;
            main.loop = true;
            main.playOnAwake = false;                               // BossRageGlow가 켠다
            main.maxParticles = 300;
            main.scalingMode = ParticleSystemScalingMode.Shape;     // 몸(FBX) 크기의 영향을 안 받게
            BossLavaAssetSetup.SetRate(embers, 35f);

            ParticleSystem.NoiseModule noise = embers.noise;        // 바람에 날리듯 일렁임
            noise.enabled = true;
            noise.strength = 1.2f;
            noise.frequency = 0.6f;

            BossLavaAssetSetup.SetColorOverLifetime(embers, new Color(1f, 0.9f, 0.5f), new Color(1f, 0.45f, 0.08f), new Color(0.6f, 0.08f, 0.02f), 0.5f);
            BossLavaAssetSetup.SetSizeOverLifetime(embers, 1f, 0.2f);
            BossLavaAssetSetup.SetRenderer(embers, AssetDatabase.LoadAssetAtPath<Material>(BossLavaAssetSetup.FireMatPath), ParticleSystemRenderMode.Stretch, 0.08f);

            PrefabUtility.SaveAsPrefabAsset(root, EmbersPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[BossBurnAssetSetup] 프리팹 생성 : {EmbersPath}");
        }
        // ===== 새로 추가 끝 =====

        // 화염구의 탄 자국이 비어 있으면 연결
        private static void LinkFireball()
        {
            BossFireballHit fireball = AssetDatabase.LoadAssetAtPath<BossFireballHit>(FireballPath);
            BossBurnScar scar = AssetDatabase.LoadAssetAtPath<BossBurnScar>(ScarFxPath);
            if (fireball == null || scar == null) return;

            SerializedObject so = new SerializedObject(fireball);
            SerializedProperty property = so.FindProperty("burnScarPrefab");
            if (property == null || property.objectReferenceValue != null) return;

            property.objectReferenceValue = scar;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fireball);
            AssetDatabase.SaveAssets();
            Debug.Log($"[BossBurnAssetSetup] 화염구에 탄 자국 연결 : {FireballPath}");
        }
    }
}
