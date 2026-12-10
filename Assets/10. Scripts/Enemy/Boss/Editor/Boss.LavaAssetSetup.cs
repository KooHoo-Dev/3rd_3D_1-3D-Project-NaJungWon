// ===== 새로 추가 : 파일 전체 (발악 용암 분출 에셋 준비) =====
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PROJECT3D
{
    // 발악 용암 분출에 쓰는 텍스처 · 머티리얼 · 이펙트 · 판정 프리팹을 만든다 ('보스 패턴 에셋 준비' 메뉴가 부른다)
    //  - 텍스처 3장 (코드로 그려서 PNG 저장) : 부드러운 원 · 연기 뭉치 · 반복 노이즈
    //  - 머티리얼 4개 : 용암 장판(BossLavaPool 셰이더) · 불 더하기 · 연기 알파 (BossLavaParticle 셰이더)
    //  - FX_BossLavaEruption : 바닥에서 용암이 솟구쳐 터지는 이펙트 (ParticleEffect. 폭발 판정의 explodeEffect)
    //  - Hit_BossLavaPool    : 용암 장판 (지속 데미지 SummonHit + 장판 · 기포 · 불씨 · 열기 파티클)
    //  - Hit_BossLavaExplode : 범위표시가 차면 폭발 데미지 → 그 자리에 Hit_BossLavaPool (포격몹 판정 복사)
    //  - 이미 있는 에셋은 건드리지 않는다 (다시 만들려면 지우고 메뉴 실행)
    public static class BossLavaAssetSetup
    {
        private const string Folder           = "Assets/00. 3D Game/Boss/Lava";
        private const string PrefabFolder     = "Assets/00. 3D Game/Boss";
        private const string ArtilleryHitPath = "Assets/Resources/PROJECT3D/Prefabs/Projectile/Enemy/Bullet_Artillery.prefab";

        private const string CircleTexPath = Folder + "/T_BossSoftCircle.png";
        private const string SmokeTexPath  = Folder + "/T_BossSmoke.png";
        private const string NoiseTexPath  = Folder + "/T_BossLavaNoise.png";

        private const string PoolMatPath  = Folder + "/M_BossLavaPool.mat";
        public const string FireMatPath  = Folder + "/M_BossLavaFire.mat";  // [변경] private → public (탄 자국 불꽃이 같이 쓴다)
        public const string SmokeMatPath = Folder + "/M_BossLavaSmoke.mat"; // [변경]

        private const string EruptionFxPath = Folder + "/FX_BossLavaEruption.prefab";
        private const string PoolHitPath    = PrefabFolder + "/Hit_BossLavaPool.prefab";
        private const string ExplodeHitPath = PrefabFolder + "/Hit_BossLavaExplode.prefab";

        private const float PoolRadius   = 3.5f; // 장판 판정 반경
        private const float PoolDuration = 5f;   // 장판 지속시간 (이 시간 동안 틱 데미지)

        public static void Setup()
        {
            if (AssetDatabase.IsValidFolder(Folder) == false)
                AssetDatabase.CreateFolder(PrefabFolder, "Lava");

            CreateTextures();
            CreateMaterials();
            CreateEruptionFx();
            CreatePoolHit();
            CreateExplodeHit();
        }

        #region 텍스처

        private static void CreateTextures()
        {
            // 부드러운 원 : 가운데 1 → 가장자리 0 (불 덩어리 · 섬광 · 불씨)
            if (File.Exists(CircleTexPath) == false)
                SaveTexture(CircleTexPath, 128, (u, v) =>
                {
                    float r = Mathf.Clamp01(new Vector2(u - 0.5f, v - 0.5f).magnitude * 2f);
                    float a = Mathf.Pow(1f - r, 2f);
                    return new Color(1f, 1f, 1f, a);
                }, true, TextureWrapMode.Clamp);

            // 연기 뭉치 : 부드러운 원 × 노이즈 (가장자리가 울퉁불퉁)
            if (File.Exists(SmokeTexPath) == false)
                SaveTexture(SmokeTexPath, 128, (u, v) =>
                {
                    float r = Mathf.Clamp01(new Vector2(u - 0.5f, v - 0.5f).magnitude * 2f);
                    float n = Fbm(u * 4f, v * 4f, 4);
                    float a = Mathf.Clamp01((1f - r) * 1.6f * (0.4f + n));
                    float shade = 0.7f + 0.3f * n;
                    return new Color(shade, shade, shade, a * a);
                }, true, TextureWrapMode.Clamp);

            // 반복 노이즈 : 용암 장판이 흘려 쓴다 (데이터라 sRGB 끔, Repeat)
            if (File.Exists(NoiseTexPath) == false)
                SaveTexture(NoiseTexPath, 256, (u, v) =>
                {
                    float n = Fbm(u * 8f, v * 8f, 8);
                    return new Color(n, n, n, 1f);
                }, false, TextureWrapMode.Repeat);
        }

        // 픽셀마다 color(u, v)로 칠해 PNG로 저장 → 가져오기 설정
        private static void SaveTexture(string path, int size, System.Func<float, float, Color> color, bool isSRGB, TextureWrapMode wrap)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, color((x + 0.5f) / size, (y + 0.5f) / size));
            texture.Apply();

            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = isSRGB;
            importer.alphaIsTransparency = isSRGB;
            importer.wrapMode = wrap;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            Debug.Log($"[BossLavaAssetSetup] 텍스처 생성 : {path}");
        }

        // 반복되는 값 노이즈 여러 겹 (period 칸마다 이어진다 → 텍스처를 붙여도 이음새가 없다)
        private static float Fbm(float x, float y, int period)
        {
            float sum = 0f;
            float amplitude = 0.5f;
            float total = 0f;
            for (int octave = 0; octave < 4; octave++)
            {
                sum += ValueNoise(x, y, period) * amplitude;
                total += amplitude;
                x *= 2f;
                y *= 2f;
                period *= 2;
                amplitude *= 0.5f;
            }
            return sum / total;
        }

        private static float ValueNoise(float x, float y, int period)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            float a = Hash(x0, y0, period);
            float b = Hash(x0 + 1, y0, period);
            float c = Hash(x0, y0 + 1, period);
            float d = Hash(x0 + 1, y0 + 1, period);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Hash(int x, int y, int period)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            int h = x * 374761393 + y * 668265263;
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xffff) / 65535f;
        }

        #endregion

        #region 머티리얼

        private static void CreateMaterials()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(PoolMatPath) == null)
            {
                Material pool = new Material(Shader.Find("PROJECT3D/BossLavaPool"));
                pool.SetTexture("_NoiseTex", AssetDatabase.LoadAssetAtPath<Texture2D>(NoiseTexPath));
                CreateAsset(pool, PoolMatPath);
            }

            // 불 (더하기) : 분출 덩어리 · 섬광 · 기포 · 불씨
            if (AssetDatabase.LoadAssetAtPath<Material>(FireMatPath) == null)
            {
                Material fire = new Material(Shader.Find("PROJECT3D/BossLavaParticle"));
                fire.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(CircleTexPath));
                fire.SetFloat("_Intensity", 2f);
                fire.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                fire.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                CreateAsset(fire, FireMatPath);
            }

            // 연기 (알파)
            if (AssetDatabase.LoadAssetAtPath<Material>(SmokeMatPath) == null)
            {
                Material smoke = new Material(Shader.Find("PROJECT3D/BossLavaParticle"));
                smoke.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexPath));
                smoke.SetFloat("_Intensity", 1f);
                smoke.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                smoke.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                smoke.renderQueue = 3000; // 불보다 먼저 (불이 연기 위에 더해지게)
                CreateAsset(smoke, SmokeMatPath);
            }
        }

        private static void CreateAsset(Object asset, string path)
        {
            AssetDatabase.CreateAsset(asset, path);
            Debug.Log($"[BossLavaAssetSetup] 에셋 생성 : {path}");
        }

        #endregion

        #region 분출 이펙트

        // 바닥에서 용암이 솟구쳐 터진다 : 섬광 → 용암 기둥(위로 솟았다 떨어지는 덩어리) · 사방 튀김 · 불씨 · 검은 연기
        private static void CreateEruptionFx()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(EruptionFxPath) != null) return;

            Material fire = AssetDatabase.LoadAssetAtPath<Material>(FireMatPath);
            Material smoke = AssetDatabase.LoadAssetAtPath<Material>(SmokeMatPath);

            GameObject root = new GameObject("FX_BossLavaEruption");

            // 용암 기둥 (루트) : 좁은 원뿔로 위로 솟구쳐 중력으로 떨어지는 덩어리
            ParticleSystem column = root.AddComponent<ParticleSystem>();
            SetupMain(column, 1.6f, new Vector2(0.9f, 1.4f), new Vector2(10f, 17f), new Vector2(0.6f, 1.3f), 2.5f);
            SetBurst(column, 28);
            SetCone(column, 12f, 0.6f);
            SetColorOverLifetime(column, new Color(1f, 0.85f, 0.4f), new Color(1f, 0.35f, 0.05f), new Color(0.4f, 0.05f, 0.02f), 0.2f);
            SetSizeOverLifetime(column, 1f, 0.4f);
            SetRenderer(column, fire, ParticleSystemRenderMode.Stretch, 0.1f);

            // 섬광 : 바닥에서 한 번 번쩍
            ParticleSystem flash = CreateChild(root, "Flash");
            SetupMain(flash, 0.4f, new Vector2(0.25f, 0.3f), Vector2.zero, new Vector2(7f, 8f), 0f);
            SetBurst(flash, 1);
            SetShapeOff(flash);
            SetColorOverLifetime(flash, new Color(1f, 0.9f, 0.6f), new Color(1f, 0.45f, 0.1f), new Color(1f, 0.2f, 0.05f), 0.3f);
            SetRenderer(flash, fire, ParticleSystemRenderMode.Billboard, 0f);

            // 사방 튀김 : 넓은 원뿔로 낮게 튀는 작은 덩어리
            ParticleSystem splash = CreateChild(root, "Splash");
            SetupMain(splash, 1.2f, new Vector2(0.6f, 1f), new Vector2(5f, 9f), new Vector2(0.3f, 0.6f), 2f);
            SetBurst(splash, 30);
            SetCone(splash, 65f, 0.8f);
            SetColorOverLifetime(splash, new Color(1f, 0.7f, 0.25f), new Color(1f, 0.3f, 0.05f), new Color(0.3f, 0.04f, 0.02f), 0.2f);
            SetSizeOverLifetime(splash, 1f, 0.3f);
            SetRenderer(splash, fire, ParticleSystemRenderMode.Stretch, 0.08f);

            // 불씨 : 높이 날아올라 천천히 떨어지는 작은 점
            ParticleSystem embers = CreateChild(root, "Embers");
            SetupMain(embers, 2.5f, new Vector2(1.5f, 2.5f), new Vector2(4f, 11f), new Vector2(0.1f, 0.22f), 0.4f);
            SetBurst(embers, 25);
            SetCone(embers, 35f, 0.8f);
            SetColorOverLifetime(embers, new Color(1f, 0.8f, 0.3f), new Color(1f, 0.4f, 0.05f), new Color(0.8f, 0.1f, 0.02f), 0.3f);
            SetRenderer(embers, fire, ParticleSystemRenderMode.Billboard, 0f);

            // 연기 : 검붉은 연기가 솟아 퍼진다
            ParticleSystem smokeFx = CreateChild(root, "Smoke");
            SetupMain(smokeFx, 3f, new Vector2(1.8f, 2.6f), new Vector2(2f, 4.5f), new Vector2(2.5f, 4f), -0.1f);
            SetBurst(smokeFx, 10);
            SetCone(smokeFx, 25f, 1f);
            SetColorOverLifetime(smokeFx, new Color(0.35f, 0.12f, 0.06f), new Color(0.15f, 0.12f, 0.11f), new Color(0.1f, 0.1f, 0.1f), 0.55f);
            SetSizeOverLifetime(smokeFx, 0.6f, 1.6f);
            SetRenderer(smokeFx, smoke, ParticleSystemRenderMode.Billboard, 0f);

            ParticleEffect effect = root.AddComponent<ParticleEffect>();
            SerializedObject effectSo = new SerializedObject(effect);
            effectSo.FindProperty("particle").objectReferenceValue = column; // 루트 → 자식까지 다 끝나면 풀로
            effectSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, EruptionFxPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[BossLavaAssetSetup] 프리팹 생성 : {EruptionFxPath}");
        }

        #endregion

        #region 용암 장판

        // 지속 데미지 장판 : 판정(SummonHit) + 장판 표면 · 기포 · 불씨 · 열기 파티클
        //  - 판정은 PoolDuration 동안 0.5초마다, 파티클은 PoolDuration 동안 뿜고 lifeTime(+1초) 동안 사라진다
        private static void CreatePoolHit()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PoolHitPath) != null)
            {
                UpgradeSurfaceToBox(); // [변경] 예전(눕힌 파티클)으로 만든 장판이면 바닥 투영 상자로 바꾼다
                return;
            }

            Material poolMat = AssetDatabase.LoadAssetAtPath<Material>(PoolMatPath);
            Material fire = AssetDatabase.LoadAssetAtPath<Material>(FireMatPath);
            Material smoke = AssetDatabase.LoadAssetAtPath<Material>(SmokeMatPath);

            GameObject go = new GameObject("Hit_BossLavaPool");
            SummonHit hit = go.AddComponent<SummonHit>();

            SerializedObject hitSo = new SerializedObject(hit);
            hitSo.FindProperty("hitShape").enumValueIndex = (int)HitShape.Column;
            hitSo.FindProperty("hitRadius").floatValue = PoolRadius;
            hitSo.FindProperty("hitHeight").floatValue = 2f;
            hitSo.FindProperty("delay").floatValue = 0f;
            hitSo.FindProperty("duration").floatValue = PoolDuration;
            hitSo.FindProperty("tickInterval").floatValue = 0.5f;
            hitSo.FindProperty("lifeTime").floatValue = PoolDuration + 1f; // 판정이 끝나고 장판이 식어 사라질 시간
            hitSo.FindProperty("followOwner").boolValue = false;
            hitSo.FindProperty("hitOncePerTarget").boolValue = false;
            hitSo.ApplyModifiedPropertiesWithoutUndo();

            // [변경] 장판 표면 : 눕힌 파티클 → 바닥 투영 상자 (울퉁불퉁한 바닥에 붙는다). 나타났다 → 유지 → 식으며 사라짐
            CreateSurfaceBox(go, poolMat);

            // 기포 : 용암 위에서 부풀었다 터지는 작은 덩어리
            ParticleSystem bubbles = CreateChild(go, "Bubbles");
            SetupMain(bubbles, PoolDuration, new Vector2(0.4f, 0.7f), new Vector2(0.5f, 1.5f), new Vector2(0.3f, 0.7f), 0f);
            SetRate(bubbles, 10f);
            SetCircle(bubbles, PoolRadius * 0.6f);
            SetColorOverLifetime(bubbles, new Color(1f, 0.8f, 0.35f), new Color(1f, 0.4f, 0.05f), new Color(0.6f, 0.08f, 0.02f), 0.3f);
            SetSizeOverLifetime(bubbles, 0.4f, 1.2f);
            SetRenderer(bubbles, fire, ParticleSystemRenderMode.Billboard, 0f);

            // 불씨 : 천천히 피어오르는 작은 점
            ParticleSystem embers = CreateChild(go, "Embers");
            SetupMain(embers, PoolDuration, new Vector2(1.2f, 2f), new Vector2(1.5f, 3f), new Vector2(0.08f, 0.16f), -0.05f);
            SetRate(embers, 8f);
            SetCircle(embers, PoolRadius * 0.8f);
            SetColorOverLifetime(embers, new Color(1f, 0.75f, 0.3f), new Color(1f, 0.35f, 0.05f), new Color(0.7f, 0.08f, 0.02f), 0.3f);
            SetRenderer(embers, fire, ParticleSystemRenderMode.Billboard, 0f);

            // 열기 : 옅은 검붉은 연기
            ParticleSystem heat = CreateChild(go, "HeatSmoke");
            SetupMain(heat, PoolDuration, new Vector2(2f, 3f), new Vector2(0.8f, 1.5f), new Vector2(1.5f, 2.5f), -0.05f);
            SetRate(heat, 2.5f);
            SetCircle(heat, PoolRadius * 0.6f);
            SetColorOverLifetime(heat, new Color(0.3f, 0.1f, 0.05f), new Color(0.15f, 0.12f, 0.1f), new Color(0.1f, 0.1f, 0.1f), 0.3f);
            SetSizeOverLifetime(heat, 0.7f, 1.5f);
            SetRenderer(heat, smoke, ParticleSystemRenderMode.Billboard, 0f);

            PrefabUtility.SaveAsPrefabAsset(go, PoolHitPath);
            Object.DestroyImmediate(go);
            Debug.Log($"[BossLavaAssetSetup] 프리팹 생성 : {PoolHitPath}");
        }

        #endregion

        // ===== 새로 추가 : 장판 표면 = 바닥 투영 상자 =====
        private const float SurfaceHeight = 8f; // 상자 높이 (울퉁불퉁한 바닥을 위아래 절반씩 덮는다)

        // 자식 LavaSurface : Cube (지름 PoolRadius × 2.4, 높이 SurfaceHeight) + BossLavaSurface (나타남 · 사라짐 · 무작위 회전)
        private static void CreateSurfaceBox(GameObject parent, Material poolMat)
        {
            GameObject surface = new GameObject("LavaSurface");
            surface.transform.SetParent(parent.transform, false);
            surface.transform.localScale = new Vector3(PoolRadius * 2.4f, SurfaceHeight, PoolRadius * 2.4f);
            surface.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            MeshRenderer renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = poolMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            BossLavaSurface lava = surface.AddComponent<BossLavaSurface>();
            SerializedObject so = new SerializedObject(lava);
            so.FindProperty("surfaceRenderer").objectReferenceValue = renderer;
            so.FindProperty("lifeTime").floatValue = PoolDuration + 1f; // 판정 lifeTime과 같게
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 이미 있는 장판 프리팹의 LavaSurface가 파티클이면 상자로 바꾼다 (guid 유지 → 폭발 판정의 연결이 그대로)
        private static void UpgradeSurfaceToBox()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PoolHitPath);
            Transform old = root.transform.Find("LavaSurface");
            if (old != null && old.GetComponent<ParticleSystem>() != null)
            {
                Object.DestroyImmediate(old.gameObject);
                CreateSurfaceBox(root, AssetDatabase.LoadAssetAtPath<Material>(PoolMatPath));
                root.transform.Find("LavaSurface").SetAsFirstSibling();
                PrefabUtility.SaveAsPrefabAsset(root, PoolHitPath);
                Debug.Log($"[BossLavaAssetSetup] 용암 장판 표면을 바닥 투영 상자로 바꿈 : {PoolHitPath}");
            }
            PrefabUtility.UnloadPrefabContents(root);
        }
        // ===== 새로 추가 끝 =====

        #region 용암 폭발 판정

        // 포격몹 판정을 복사 (범위표시 + 판정 구 모양) → 반경 · 예고 시간 · 폭발 이펙트 · 이어서 만들 장판만 바꾼다
        private static void CreateExplodeHit()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ExplodeHitPath) != null) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ArtilleryHitPath) == null)
            {
                Debug.LogError($"[BossLavaAssetSetup] 포격몹 판정을 찾지 못했습니다 : {ArtilleryHitPath}");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(ArtilleryHitPath);
            root.name = "Hit_BossLavaExplode";

            SerializedObject hitSo = new SerializedObject(root.GetComponent<SummonHit>());
            hitSo.FindProperty("hitShape").enumValueIndex = (int)HitShape.Sphere;
            hitSo.FindProperty("hitRadius").floatValue = 4f;
            hitSo.FindProperty("delay").floatValue = 1.2f; // 범위표시가 차는 시간
            hitSo.FindProperty("explodeEffect").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ParticleEffect>(EruptionFxPath);
            hitSo.FindProperty("afterHitPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<HitUnit>(PoolHitPath);
            hitSo.FindProperty("afterHitDamageRate").floatValue = 0.2f;
            hitSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, ExplodeHitPath);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log($"[BossLavaAssetSetup] 프리팹 생성 (포격몹 판정 복사) : {ExplodeHitPath}");
        }

        #endregion

        #region 파티클 설정 도우미 ([변경] 탄 자국 에셋 준비도 같이 쓰도록 public)

        public static ParticleSystem CreateChild(GameObject parent, string name)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent.transform, false);
            return child.AddComponent<ParticleSystem>();
        }

        // 공통 : 한 번 재생(반복 없음) · 켜질 때 재생 · 월드 기준 · 게임 시간
        public static void SetupMain(ParticleSystem particle, float duration, Vector2 lifetime, Vector2 speed, Vector2 size, float gravity)
        {
            particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particle.main;
            main.duration = duration;
            main.loop = false;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startColor = Color.white;
            main.maxParticles = 200;
        }

        private static void SetBurst(ParticleSystem particle, int count)
        {
            ParticleSystem.EmissionModule emission = particle.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        }

        public static void SetRate(ParticleSystem particle, float rate)
        {
            ParticleSystem.EmissionModule emission = particle.emission;
            emission.rateOverTime = rate;
        }

        // 위로 향하는 원뿔 (이펙트가 어느 방향을 보든 항상 위로)
        private static void SetCone(ParticleSystem particle, float angle, float radius)
        {
            ParticleSystem.ShapeModule shape = particle.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);
        }

        // 바닥에 눕힌 원 안에서 위로 (기포 · 불씨 · 열기)
        private static void SetCircle(ParticleSystem particle, float radius)
        {
            ParticleSystem.ShapeModule shape = particle.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f; // 각도 0 원뿔 = 원판에서 똑바로 위로
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);
        }

        public static void SetShapeOff(ParticleSystem particle)
        {
            ParticleSystem.ShapeModule shape = particle.shape;
            shape.enabled = false;
        }

        // 색 세 단계 + 알파 (처음 조금 커졌다가 → fadeStart부터 사라짐)
        public static void SetColorOverLifetime(ParticleSystem particle, Color start, Color middle, Color end, float fadeStart)
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(start, 0f), new GradientColorKey(middle, 0.4f), new GradientColorKey(end, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(1f, fadeStart), new GradientAlphaKey(0f, 1f) });

            ParticleSystem.ColorOverLifetimeModule color = particle.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        // 흰색 유지 · 알파만 (장판 : 빨리 나타나고 fadeStart부터 식어 사라짐)
        private static void SetAlphaFade(ParticleSystem particle, float fadeIn, float fadeStart)
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(1f, fadeStart), new GradientAlphaKey(0f, 1f) });

            ParticleSystem.ColorOverLifetimeModule color = particle.colorOverLifetime;
            color.enabled = true;
            color.color = gradient;
        }

        public static void SetSizeOverLifetime(ParticleSystem particle, float start, float end)
        {
            ParticleSystem.SizeOverLifetimeModule size = particle.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, start, 1f, end));
        }

        // Stretch(꼬리 늘이기)면 velocityScale만큼 진행 방향으로 늘린다 (솟구치는 용암 줄기)
        public static void SetRenderer(ParticleSystem particle, Material material, ParticleSystemRenderMode mode, float velocityScale)
        {
            ParticleSystemRenderer renderer = particle.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = mode;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (mode == ParticleSystemRenderMode.Stretch)
            {
                renderer.velocityScale = velocityScale;
                renderer.lengthScale = 1f;
            }
        }

        #endregion
    }
}
