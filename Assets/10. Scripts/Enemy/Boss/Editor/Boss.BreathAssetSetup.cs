// ===== 새로 추가 : 파일 전체 (브레스 에셋 준비 : 부채꼴 범위표시 + 브레스 불꽃 · 판정 프리팹) =====
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PROJECT3D
{
    // 메뉴 '보스 패턴 에셋 준비'가 같이 부른다. 이미 있는 에셋은 건드리지 않는다 (몇 번 실행해도 된다)
    //  1. 부채꼴 범위표시 : DTT Arc 텍스처(변) 복사 → 머티리얼(SectorRangeIndicator 셰이더 + 원 텍스처) → 프리팹(상자 + 스크립트)
    //     돌진 / 포격 범위표시와 같은 폴더 · 같은 구성 (Prefab/RangeIndicator)
    //  2. 브레스 : 불꽃 파티클(코드로 설정)을 자식으로 가진 Hit_BossBreath (BossBreathHit)
    public static class BossBreathAssetSetup
    {
        private const string IndicatorFolder = "Assets/00. 3D Game/Prefab/RangeIndicator";
        private const string DttTextureFolder = "Assets/99. External Assets/DTT/Area of Effect Regions/Demo/Mesh Indicators/Textures";
        private const string BossFolder = "Assets/00. 3D Game/Boss";

        public static void Setup()
        {
            CreateSectorIndicator();
            CreateBreathHit();
        }

        #region 부채꼴 범위표시

        private static void CreateSectorIndicator()
        {
            string prefabPath = IndicatorFolder + "/SectorRangeIndicator.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null) return;

            // 변 텍스처 : DTT 원본은 건드리지 않고 복사해서 쓴다 (원 / 선 텍스처도 같은 방식으로 복사해 둔 것)
            Texture2D edge = CopyTexture(DttTextureFolder + "/Arc 1.png", IndicatorFolder + "/Textures/RangeArc.png");
            Texture2D edgeMirror = CopyTexture(DttTextureFolder + "/Arc 1 Mirrored.png", IndicatorFolder + "/Textures/RangeArcMirrored.png");
            Texture2D circle = AssetDatabase.LoadAssetAtPath<Texture2D>(IndicatorFolder + "/Textures/RangeCircle.png");

            Shader shader = Shader.Find("PROJECT3D/SectorRangeIndicator");
            if (shader == null)
            {
                Debug.LogError("[BossBreathAssetSetup] 셰이더 PROJECT3D/SectorRangeIndicator를 찾지 못했습니다 (컴파일 오류 확인)");
                return;
            }

            string materialPath = IndicatorFolder + "/SectorRangeIndicator.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader);
                material.SetTexture("_CircleTex", circle);
                material.SetTexture("_EdgeTex", edge);
                material.SetTexture("_EdgeMirrorTex", edgeMirror);
                AssetDatabase.CreateAsset(material, materialPath);
            }

            // 상자 (Cube 메시) + 머티리얼 + 스크립트. 콜라이더 · 그림자는 뺀다
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "SectorRangeIndicator";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.AddComponent<SectorRangeIndicator>();

            PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            Debug.Log($"[BossBreathAssetSetup] 부채꼴 범위표시 생성 : {prefabPath}");
        }

        // 텍스처 복사 + 범위표시용 설정 (가장자리 반복 없음 · 밉맵 없음 · 알파 투명)
        private static Texture2D CopyTexture(string from, string to)
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(to) == null)
            {
                if (AssetDatabase.CopyAsset(from, to) == false)
                {
                    Debug.LogError($"[BossBreathAssetSetup] 텍스처 복사 실패 : {from}");
                    return null;
                }

                TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(to);
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(to);
        }

        #endregion

        #region 브레스 불꽃 · 판정

        private static void CreateBreathHit()
        {
            string prefabPath = BossFolder + "/Hit_BossBreath.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null) return;

            GameObject root = new GameObject("Hit_BossBreath");
            root.AddComponent<BossBreathHit>();

            GameObject fire = new GameObject("BreathFire");
            fire.transform.SetParent(root.transform, false);
            SetupFireParticle(fire.AddComponent<ParticleSystem>(), GetBreathMaterial());

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[BossBreathAssetSetup] 브레스 생성 : {prefabPath}");
        }

        // 불꽃 머티리얼 : 렌더 파이프라인 기본 파티클 머티리얼(부드러운 원)을 복사 → 색은 파티클 색으로
        private static Material GetBreathMaterial()
        {
            string path = BossFolder + "/Mat_BossBreath.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            Material baseMaterial = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultParticleMaterial : null;
            material = baseMaterial != null ? new Material(baseMaterial) : new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        // 브레스 불꽃 : 앞(Z)으로 좁은 원뿔로 빠르게 뿜고, 날아가며 커지고 노랑 → 주황 → 검붉은 연기로 사라진다
        //  - 월드 기준 시뮬레이션 : 고개를 돌리면 이미 뿜은 불길은 그 자리에 남아 휘어 보인다
        //  - 바닥(Ground)에 닿으면 퍼진다 (충돌)
        private static void SetupFireParticle(ParticleSystem particle, Material material)
        {
            ParticleSystem.MainModule main = particle.main;
            main.duration = 1f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(26f, 32f); // 속도 × 수명 ≈ 브레스 반경
            main.startSize = new ParticleSystem.MinMaxCurve(1f, 1.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.5f), new Color(1f, 0.55f, 0.15f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 1000;

            ParticleSystem.EmissionModule emission = particle.emission;
            emission.rateOverTime = 150f;

            ParticleSystem.ShapeModule shape = particle.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 7f;
            shape.radius = 0.3f;

            ParticleSystem.SizeOverLifetimeModule size = particle.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 4.5f));

            ParticleSystem.RotationOverLifetimeModule rotation = particle.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-Mathf.PI * 0.5f, Mathf.PI * 0.5f);

            ParticleSystem.ColorOverLifetimeModule color = particle.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.7f), 0f),
                    new GradientColorKey(new Color(1f, 0.55f, 0.1f), 0.3f),
                    new GradientColorKey(new Color(0.7f, 0.15f, 0.05f), 0.7f),
                    new GradientColorKey(new Color(0.2f, 0.15f, 0.15f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.05f),
                    new GradientAlphaKey(0.8f, 0.6f),
                    new GradientAlphaKey(0f, 1f),
                });
            color.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.CollisionModule collision = particle.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.collidesWith = 1 << 10; // Ground
            collision.dampen = 0.6f;
            collision.bounce = 0.1f;
            collision.quality = ParticleSystemCollisionQuality.Medium;

            ParticleSystemRenderer renderer = particle.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        #endregion
    }
}
