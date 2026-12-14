// ===== 새로 추가 : 파일 전체 (돌진 · 점프 내려찍기 공용 바람 이펙트 만들기) =====
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PROJECT3D
{
    // 돌진 · 점프 내려찍기 때 몸 중심에서 바람이 뒤로 스쳐 지나가는 이펙트(FX_BossRushWind)를 만든다
    //  - ShockWave : 화염구(FX_BossFireballOrb)의 ShockWave(반구 모양 원형 바람)를 복제 → 계속 뿜고 뒤로 흘러가게
    //  - CoreWind  : 화염구 CoreDark(몸을 감싸는 흐르는 껍질)를 복제 → 회색 바람막이가 몸을 감싸고 빠르게 흘러간다
    //  - Thrust    : 검사 돌진 이펙트(Warrior_DashThrust)를 복제 → 바람색으로 다시 칠하고 전기 불똥 · 정면을 찌르는 파트를 뺀다. 돌진 · 점프 시작할 때 한 번만 터진다 (원본은 그대로)
    //  - Streaks   : 가는 바람 줄기 (늘인 빌보드, 빠르게 뒤로)
    //  - RageFire  : 발악 때만 켜는 불꽃 덩어리 (용암 불 머티리얼, 뒤로 흩날린다)
    //  - 색은 BossRushWind가 켤 때 정한다 (평소 회색 / 발악 붉은색). 여기서는 흰색으로 만든다
    //  - 열려 있는 씬의 보스에 BossRushWind를 붙이고 프리팹 · 머티리얼을 연결한다 (씬 저장은 직접)
    //  - 값을 고쳐 다시 만들고 싶으면 이 메뉴를 다시 실행 (프리팹을 덮어쓴다)
    public static class BossRushWindAssetSetup
    {
        private const string Folder       = "Assets/00. 3D Game/Boss/RushWind";
        private const string PrefabPath   = Folder + "/FX_BossRushWind.prefab";
        private const string WindMatPath  = Folder + "/M_BossRushWind.mat";
        private const string OrbPath      = "Assets/00. 3D Game/Boss/Fireball/FX_BossFireballOrb.prefab";
        private const string CircleTexPath = "Assets/00. 3D Game/Boss/Lava/T_BossSoftCircle.png";
        private const string ThrustPath   = "Assets/Resources/PROJECT3D/Prefabs/Projectile/Skill/Warrior_DashThrust.prefab"; // 검사 돌진 이펙트

        private const float ShockScale = 9f;   // 화염구 ShockWave 크기 → 보스 몸을 감싸는 크기 (원본 (3, 3, 1)에 곱한다)
        private const float CoreScale  = 6.5f; // 화염구 CoreDark 크기 → 보스 몸을 감싸는 크기
        private const float ThrustScale = 9f;  // 검사 돌진 이펙트 크기 (원본 루트 2 = 사람 크기 → 보스 크기)

        private static readonly Color WindTint = new Color(0.88f, 0.92f, 0.95f); // 검사 이펙트를 다시 칠할 바람색 (밝기는 원본을 따른다)
        // 검사 이펙트에서 뺄 파트 : 주황 · 전기 불똥 + 정면을 날카롭게 찌르는 칼날 · 가시 · 빛기둥 (바람이 터지며 출발하는 느낌만 남긴다)
        private static readonly string[] RemoveParts = { "SubSparks", "SparksCore", "Prick 1", "Cut", "Cut2", "Prick", "LightCone1", "FlashCore" };
        private const float FlashAlphaRate = 0.4f; // 남는 섬광(Flash)은 옅게 (정면 번쩍임 줄이기)
        private static readonly Vector3 BodySize = new Vector3(6f, 5f, 3f); // 바람 줄기 · 불꽃이 나오는 몸 둘레 상자 (가로 · 세로 · 앞뒤)

        [MenuItem("PROJECT3D/Boss/돌진 바람 이펙트 만들기 (돌진 · 점프 내려찍기)")]
        public static void Create()
        {
            // 새로 추가 : 이미 있으면 덮어쓸지 묻는다 (직접 고친 프리팹을 날리지 않게)
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null
                && EditorUtility.DisplayDialog("돌진 바람 이펙트", $"{PrefabPath} 가 이미 있습니다.\n직접 고친 내용이 사라집니다. 덮어쓸까요?", "덮어쓰기", "취소") == false)
                return;

            if (AssetDatabase.IsValidFolder(Folder) == false) AssetDatabase.CreateFolder("Assets/00. 3D Game/Boss", "RushWind");

            Material windMaterial = CreateWindMaterial();
            Material fireMaterial = AssetDatabase.LoadAssetAtPath<Material>(BossLavaAssetSetup.FireMatPath);
            if (fireMaterial == null) Debug.LogWarning($"[BossRushWindAssetSetup] 용암 불 머티리얼이 없습니다 ({BossLavaAssetSetup.FireMatPath}). 용암 메뉴를 먼저 실행하세요");

            GameObject root = new GameObject("FX_BossRushWind");
            if (CreateShockWave(root.transform) == false)
            {
                Object.DestroyImmediate(root);
                return;
            }
            CreateCoreWind(root.transform);
            CreateThrust(root.transform);
            CreateStreaks(root.transform, windMaterial);
            CreateRageFire(root.transform, fireMaterial);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[BossRushWindAssetSetup] 프리팹 생성 : {PrefabPath}");

            LinkToBoss(windMaterial, fireMaterial);
        }

        #region 머티리얼

        // 회색 바람 줄기 (알파 혼합, 부드러운 원 텍스처를 늘여서 줄기로)
        private static Material CreateWindMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(WindMatPath);
            if (material != null) return material;

            material = new Material(Shader.Find("PROJECT3D/BossLavaParticle"));
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(CircleTexPath));
            material.SetFloat("_Intensity", 1f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            AssetDatabase.CreateAsset(material, WindMatPath);
            return material;
        }

        #endregion

        #region 파트

        // 원형 바람 : 화염구 ShockWave(반구 메시, 뒤로 열린 방향)를 복제해서 계속 뿜는다
        private static bool CreateShockWave(Transform root)
        {
            GameObject shock = CopyOrbPart("ShockWave", root, "ShockWave"); // 원본처럼 반구가 뒤로 열리게 (Y 180)
            if (shock == null) return false;
            shock.transform.localScale = new Vector3(3f, 3f, 1f) * ShockScale;

            ParticleSystem particle = shock.GetComponent<ParticleSystem>();
            var main = particle.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World; // 지나온 자리에 남아 뒤로 흘러간다
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = 0.6f;
            main.startColor = Color.white;

            var emission = particle.emission;
            emission.rateOverTime = 7f;
            emission.SetBursts(new ParticleSystem.Burst[0]);

            // 뒤로 흘러간다 (이 오브젝트는 Y 180 돌아 있어서 로컬 +Z = 보스 뒤쪽)
            var velocity = particle.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0f);
            velocity.z = new ParticleSystem.MinMaxCurve(6f);

            // 퍼지면서 사라진다
            var color = particle.colorOverLifetime;
            color.enabled = true;
            color.color = FadeGradient(0.15f, 0.5f);
            return true;
        }

        // 화염구 파트를 복제해서 root 아래에 (위치 0, 회전은 원본 그대로)
        private static GameObject CopyOrbPart(string partName, Transform root, string newName)
        {
            GameObject orb = AssetDatabase.LoadAssetAtPath<GameObject>(OrbPath);
            Transform source = null;
            if (orb != null)
                foreach (Transform child in orb.GetComponentsInChildren<Transform>(true))
                    if (child.name == partName) { source = child; break; }
            if (source == null)
            {
                Debug.LogError($"[BossRushWindAssetSetup] {OrbPath} 에서 {partName}을 찾지 못했습니다");
                return null;
            }

            GameObject copy = Object.Instantiate(source.gameObject, root);
            copy.name = newName;
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = source.localRotation;
            return copy;
        }

        // 바람막이 껍질 : 화염구 CoreDark(흐르는 무늬 껍질)를 회색으로. 몸을 따라다니며(로컬) 겹겹이 생겨 흘러간다
        private static void CreateCoreWind(Transform root)
        {
            GameObject core = CopyOrbPart("CoreDark", root, "CoreWind");
            if (core == null) return;
            core.transform.localScale = Vector3.one * CoreScale;

            ParticleSystem particle = core.GetComponent<ParticleSystem>();
            var main = particle.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; // 몸을 감싸고 따라간다
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startLifetime = 0.5f;
            main.startColor = new Color(0.75f, 0.75f, 0.75f, 0.55f); // 검붉은색 → 회색 (켤 때 BossRushWind가 다시 정한다)

            var emission = particle.emission;
            emission.rateOverTime = 6f; // 겹겹이
            emission.SetBursts(new ParticleSystem.Burst[0]);

            var color = particle.colorOverLifetime;
            color.enabled = true;
            color.color = FadeGradient(0.2f, 0.5f);

            var size = particle.sizeOverLifetime; // 살짝 커지며 뒤로 벗겨진다
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.9f, 1f, 1.25f));
        }

        // 출발 바람 : 검사 돌진 이펙트(파랑 · 금색 전기 찌르기)를 바람색으로
        //  [변경] 시작할 때 한 번만 터진다 (루프 끔. 이어지는 바람은 ShockWave · CoreWind · Streaks 루프가 맡는다). 월드 공간이라 출발 자리에 남는다
        //  - 파트 색은 머티리얼이 아니라 파티클 색에서 나온다 → 파티클 색만 다시 칠한다 (Hovl 머티리얼은 공용이라 안 건드림)
        //  - 발악 색은 BossRushWind가 켤 때 곱한다
        private static void CreateThrust(Transform root)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(ThrustPath);
            if (source == null)
            {
                Debug.LogWarning($"[BossRushWindAssetSetup] 검사 돌진 이펙트가 없습니다 : {ThrustPath}");
                return;
            }

            GameObject thrust = Object.Instantiate(source, root);
            thrust.name = "Thrust";
            thrust.transform.localPosition = Vector3.zero;
            thrust.transform.localRotation = Quaternion.identity;
            thrust.transform.localScale = Vector3.one * ThrustScale;

            ParticleEffect effect = thrust.GetComponent<ParticleEffect>(); // 풀 귀환은 필요 없다 (보스 이펙트의 한 파트)
            if (effect != null) Object.DestroyImmediate(effect);

            // [변경] 뺄 파트 : 자식이 있는 파트(묶음 "Prick" · "Prick 1"은 나머지 파트의 부모)는 지우지 않고 자기 파티클만 끈다
            //        (통째로 지워서 출발 바람이 텅 비었던 것)
            foreach (Transform child in thrust.GetComponentsInChildren<Transform>(true))
            {
                if (child == null || System.Array.IndexOf(RemoveParts, child.name) < 0) continue;
                if (child.childCount == 0)
                {
                    Object.DestroyImmediate(child.gameObject);
                    continue;
                }
                if (child.TryGetComponent(out ParticleSystem own))
                {
                    var ownEmission = own.emission;
                    ownEmission.enabled = false;
                }
                if (child.TryGetComponent(out ParticleSystemRenderer ownRenderer)) ownRenderer.enabled = false;
            }

            // 지운 파트를 서브 이미터로 쓰던 파트는 빈 칸을 정리한다
            foreach (ParticleSystem particle in thrust.GetComponentsInChildren<ParticleSystem>(true))
            {
                var sub = particle.subEmitters;
                for (int i = sub.subEmittersCount - 1; i >= 0; i--)
                    if (sub.GetSubEmitterSystem(i) == null) sub.RemoveSubEmitter(i);
            }

            // Thrust에 빈 파티클 하나 : Play(true) 한 번으로 자식 전부 재생
            ParticleSystem rootParticle = thrust.AddComponent<ParticleSystem>();
            var rootMain = rootParticle.main;
            rootMain.loop = false; // 한 번만
            rootMain.playOnAwake = false;
            var rootEmission = rootParticle.emission;
            rootEmission.enabled = false;
            var rootShape = rootParticle.shape;
            rootShape.enabled = false;
            thrust.GetComponent<ParticleSystemRenderer>().enabled = false;

            foreach (ParticleSystem particle in thrust.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = particle.main;
                main.playOnAwake = false;
                main.loop = false;                                             // [변경] 한 번만 (원본 타이밍 그대로)
                main.simulationSpace = ParticleSystemSimulationSpace.World;     // 출발 자리에 남아 뒤로 흘러간다
                if (particle.name == "Sparks" || particle.name == "LongSparks") main.gravityModifier = 0f; // 남는 불똥은 바람에 날리는 조각처럼

                main.startColor = Tint(main.startColor);
                if (particle.name == "Flash") main.startColor = FadeAlpha(main.startColor, FlashAlphaRate);
                var color = particle.colorOverLifetime;
                if (color.enabled) color.color = Tint(color.color);
                var trails = particle.trails;
                if (trails.enabled)
                {
                    trails.colorOverLifetime = Tint(trails.colorOverLifetime);
                    trails.colorOverTrail = Tint(trails.colorOverTrail);
                }
            }
        }

        // 알파만 rate배 (단색 · 두 색일 때)
        private static ParticleSystem.MinMaxGradient FadeAlpha(ParticleSystem.MinMaxGradient gradient, float rate)
        {
            if (gradient.mode == ParticleSystemGradientMode.Color)
            {
                Color color = gradient.color;
                color.a *= rate;
                return new ParticleSystem.MinMaxGradient(color);
            }
            if (gradient.mode == ParticleSystemGradientMode.TwoColors)
            {
                Color min = gradient.colorMin;
                Color max = gradient.colorMax;
                min.a *= rate;
                max.a *= rate;
                return new ParticleSystem.MinMaxGradient(min, max);
            }
            return gradient;
        }

        // 바람색으로 다시 칠하기 (가장 밝은 채널 = 밝기 → 바람색 × 밝기, 알파 유지)
        private static ParticleSystem.MinMaxGradient Tint(ParticleSystem.MinMaxGradient gradient)
        {
            switch (gradient.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(Tint(gradient.color));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(Tint(gradient.colorMin), Tint(gradient.colorMax));
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(Tint(gradient.gradient));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(Tint(gradient.gradientMin), Tint(gradient.gradientMax));
                case ParticleSystemGradientMode.RandomColor:
                    ParticleSystem.MinMaxGradient random = new ParticleSystem.MinMaxGradient(Tint(gradient.gradient));
                    random.mode = ParticleSystemGradientMode.RandomColor;
                    return random;
            }
            return gradient;
        }

        private static Gradient Tint(Gradient gradient)
        {
            if (gradient == null) return null;
            GradientColorKey[] keys = gradient.colorKeys;
            for (int i = 0; i < keys.Length; i++) keys[i].color = Tint(keys[i].color);
            Gradient result = new Gradient();
            result.mode = gradient.mode;
            result.SetKeys(keys, gradient.alphaKeys);
            return result;
        }

        private static Color Tint(Color color)
        {
            float brightness = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            return new Color(WindTint.r * brightness, WindTint.g * brightness, WindTint.b * brightness, color.a);
        }

        // 바람 줄기 : 몸 둘레 상자에서 나와 빠르게 뒤로 스친다 (늘인 빌보드)
        private static void CreateStreaks(Transform root, Material material)
        {
            ParticleSystem particle = CreateParticle(root, "Streaks", material, 400);
            var main = particle.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);

            var emission = particle.emission;
            emission.rateOverTime = 70f;

            var shape = particle.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = BodySize;

            var velocity = particle.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f); // [변경] 세 축 모두 '두 값 사이' 모드로 (모드가 다르면 속도가 안 먹어서 제자리에 생겼다)
            velocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.z = new ParticleSystem.MinMaxCurve(-40f, -28f); // 뒤로

            var color = particle.colorOverLifetime;
            color.enabled = true;
            color.color = FadeGradient(0.15f, 0.6f);

            ParticleSystemRenderer renderer = particle.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.1f; // 빠를수록 길게 (35m/s → 약 3.5m)
            renderer.lengthScale = 1.5f;
        }

        // 발악 불꽃 : 몸 둘레에서 불꽃 덩어리가 뒤로 흩날리며 꺼진다 (바닥 불과 이어지게)
        private static void CreateRageFire(Transform root, Material material)
        {
            ParticleSystem particle = CreateParticle(root, "RageFire", material, 300);
            var main = particle.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;

            var emission = particle.emission;
            emission.rateOverTime = 35f;

            var shape = particle.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = BodySize * 0.8f;

            var velocity = particle.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f); // [변경] 세 축 모두 '두 값 사이' 모드로 (모드가 다르면 속도가 안 먹어서 제자리에 생겼다)
            velocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.z = new ParticleSystem.MinMaxCurve(-12f, -6f); // 뒤로 (줄기보다 느리게)

            // 노랑 → 주황 → 검붉게 꺼진다
            var color = particle.colorOverLifetime;
            color.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.8f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.05f), 0.4f), new GradientColorKey(new Color(0.4f, 0.05f, 0f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var size = particle.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.4f));

            var noise = particle.noise;
            noise.enabled = true;
            noise.strength = 1.5f;
            noise.frequency = 0.5f;
        }

        // 공용 : 월드 공간, 직접 켤 때만 재생, 전체 크기를 루트 크기로
        private static ParticleSystem CreateParticle(Transform root, string name, Material material, int maxParticles)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(root, false);
            ParticleSystem particle = go.AddComponent<ParticleSystem>();

            var main = particle.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startSpeed = 0f;
            main.maxParticles = maxParticles;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return particle;
        }

        // 흰색 그대로, 알파만 0 → 1 → 0 (fadeIn 지점까지 오르고 fadeOut 지점부터 내린다)
        private static Gradient FadeGradient(float fadeIn, float fadeOut)
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(1f, fadeOut), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        #endregion

        #region 보스 연결

        // 열린 씬의 보스에 BossRushWind를 붙이고 프리팹 · 머티리얼 연결 (씬 저장은 직접)
        private static void LinkToBoss(Material windMaterial, Material fireMaterial)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            foreach (BossController boss in Object.FindObjectsByType<BossController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                BossRushWind wind = boss.GetComponent<BossRushWind>();
                if (wind == null) wind = Undo.AddComponent<BossRushWind>(boss.gameObject);

                SerializedObject so = new SerializedObject(wind);
                so.FindProperty("windPrefab").objectReferenceValue = prefab;
                so.FindProperty("fireMaterial").objectReferenceValue = fireMaterial;
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(boss.gameObject.scene);
                Debug.Log($"[BossRushWindAssetSetup] {boss.name} 에 돌진 바람 연결 (씬 저장 필요)");
            }
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
