// ===== 새로 추가 : 파일 전체 (보스 화염구 이펙트를 AAA Projectiles 기반으로 다시 만들기) =====
using UnityEditor;
using UnityEngine;

namespace PROJECT3D
{
    // 보스 화염구 이펙트를 Hovl Studio AAA Projectiles(Vol 1 · Vol 2)의 화염 계열을 섞어 다시 만든다
    //  1. 날아가는 구체 FX_BossFireballOrb
    //     - 바탕 : Vol 2 Projectile 20(붉은 · 검은 구체)의 Visuals. 번개(Lightning · Spiral)는 뺀다
    //     - 검붉은 색 희석 : 검은 파트(Darkness · CoreDark)는 옅게 / 주황으로, 붉은 파트는 주황 쪽으로
    //     - 불꽃 일렁임 : Vol 1 25번(일렁이는 주황 구체 + 불똥) · 18번 광채(Shine) · 3번 불꽃 고리(Circles) · Vol 2 4번 불꽃(Fire) · 불티(Glow)
    //  2. 폭발 FX_BossFireballHit
    //     - 바탕 : Vol 2 Hit 20. 번개(Lightning)는 빼고 붉은 · 검은 파트를 주황 쪽으로 / 옅게
    //     - 불길 : Vol 2 Hit 4의 불꽃 · 바닥 섬광, Vol 1 Hit 25의 주황 연기 · 불똥
    //     - ParticleEffect를 붙여 풀에서 쓴다
    //  3. Hit_BossFireball의 예전 파란 이펙트(EnergyExplosionBullet)를 1로 바꾸고 주황 구체 메시를 끈다
    //     Hit_BossFireballExplode의 폭발 이펙트(explodeEffect)를 2로 바꾼다
    //  - Hovl 이펙트는 스케일 모드가 Hierarchy라 오브젝트 크기만 키우면 전체가 같이 커진다 (생겨날 때 DoTween 크기 연출도 그대로 먹는다)
    //  - 원본 패키지 프리팹은 건드리지 않는다 (복제해서 만든다). 예전 화염구 프리팹은 git으로 되돌릴 수 있다
    public static class BossFireballFxSetup
    {
        private const string Vol1 = "Assets/Hovl Studio/AAA Projectiles Vol 1/Prefabs/";
        private const string Vol2 = "Assets/99. External Assets/Particles/Hovl Studio/AAA Projectiles Vol 2/Prefabs/";

        private const string Folder       = "Assets/00. 3D Game/Boss/Fireball";
        private const string OrbPath      = Folder + "/FX_BossFireballOrb.prefab";
        private const string HitPath      = Folder + "/FX_BossFireballHit.prefab";
        private const string FireballPath = "Assets/00. 3D Game/Boss/Hit_BossFireball.prefab";
        private const string ExplodePath  = "Assets/00. 3D Game/Boss/Hit_BossFireballExplode.prefab";

        private const float OrbScale = 2f;   // 원본 구체(약 1m) → 화염구 구체 크기
        private const float HitScale = 2.5f; // 원본 폭발(약 4m) → 폭발 판정 반경 5m에 맞춤

        // 희석 색 (주황 계열)
        private static readonly Color Orange     = new Color(1f, 0.38f, 0.06f);
        private static readonly Color DeepOrange = new Color(1f, 0.25f, 0.03f);
        private static readonly Color Ember      = new Color(0.55f, 0.12f, 0f);

        [MenuItem("PROJECT3D/Boss/화염구 이펙트 다시 만들기 (AAA Projectiles 화염 계열 섞기)")]
        public static void Create()
        {
            if (AssetDatabase.IsValidFolder(Folder) == false) AssetDatabase.CreateFolder("Assets/00. 3D Game/Boss", "Fireball");

            GameObject orb = CreateOrb();
            ParticleEffect hit = CreateHit();
            if (orb == null || hit == null) return;

            LinkFireball(orb);
            LinkExplode(hit);
            AssetDatabase.SaveAssets();
        }

        // 1. 날아가는 구체
        private static GameObject CreateOrb()
        {
            GameObject root = CopyFrom(Vol2 + "Projectile 20 black.prefab", "Visuals", null, "FX_BossFireballOrb");
            if (root == null) return null;
            root.transform.localScale = Vector3.one * OrbScale;

            RemoveChild(root, "Lightning"); // 번개
            RemoveChild(root, "Spiral");    // 번개 트레일 감기

            // 검붉은 색 희석
            Tint(root, "Projectile", DeepOrange);  // 바깥 물결 (검붉은 → 진한 주황)
            Tint(root, "CenterGlow", Orange);      // 가운데 빛
            Tint(root, "CoreDark", Ember);         // 검은 핵 → 어두운 숯불색
            FadeAlpha(root, "Darkness", 0.35f);    // 검은 그림자 옅게

            // 불꽃 일렁임 (다른 화염 투사체에서 가져온다)
            Transform body = FindChild(root.transform, "Projectile");
            Transform bodyParent = body != null ? body : root.transform;
            AddPart(Vol1 + "Projectile VFX loop/Projectile 25 orange explosion.prefab", null, root.transform, "FireShell", 0.6f); // 일렁이는 주황 구체 + 불똥
            AddPart(Vol1 + "Projectile VFX loop/Projectile 18 nova orange.prefab", "Shine", root.transform, "Shine", 0.6f);        // 주황 광채
            AddPart(Vol1 + "Projectile VFX loop/Projectile 3 black fire.prefab", "Circles", root.transform, "FireCircles", 1f);    // 불꽃 고리 · 불티 · 연기
            AddPart(Vol2 + "Projectile 4 fire.prefab", "Fire", bodyParent, "Fire", 1f);                                            // 일렁이는 불꽃
            AddPart(Vol2 + "Projectile 4 fire.prefab", "Glow", root.transform, "Glow", 1f);                                        // 흩날리는 불티
            KeepAlive(root);

            // 구체 빛 (붉은 → 주황)
            Light light = CopyLight(Vol2 + "Projectile 20 black.prefab", root);
            if (light != null) light.color = Orange;

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, OrbPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[BossFireballFxSetup] 구체 생성 : {OrbPath}");
            return saved;
        }

        // 2. 폭발
        private static ParticleEffect CreateHit()
        {
            GameObject root = CopyFrom(Vol2 + "Hit 20.prefab", null, null, "FX_BossFireballHit");
            if (root == null) return null;
            root.transform.localScale = Vector3.one * HitScale;

            RemoveChild(root, "Lightning"); // 번개

            // 검붉은 색 희석
            Tint(root, "FX_BossFireballHit", DeepOrange); // 루트 물결
            Tint(root, "Core", Orange);
            Tint(root, "ShockWave", DeepOrange);
            Tint(root, "Sparks", Orange);
            FadeAlpha(root, "SubSmoke", 0.5f);

            // 불길
            AddPart(Vol2 + "Hit 4.prefab", "Fire", root.transform, "OrangeFire", 1f);
            AddPart(Vol2 + "Hit 4.prefab", "Flash", root.transform, "GroundFlash", 1f);
            AddPart(Vol1 + "Flash and hits/Hit 25 orange explosion.prefab", "Smoke", root.transform, "FireSmoke", 1f);
            AddPart(Vol1 + "Flash and hits/Hit 25 orange explosion.prefab", "SparksUp", root.transform, "SparksUp", 1f);

            // 풀에서 꺼내 쓰는 이펙트 (파티클이 다 끝나면 스스로 돌아간다)
            ParticleEffect effect = root.AddComponent<ParticleEffect>();
            SerializedObject so = new SerializedObject(effect);
            so.FindProperty("particle").objectReferenceValue = root.GetComponent<ParticleSystem>();
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, HitPath);
            Object.DestroyImmediate(root);
            Debug.Log($"[BossFireballFxSetup] 폭발 생성 : {HitPath}");
            return saved.GetComponent<ParticleEffect>();
        }

        // 3-1. 화염구 : 예전 파란 이펙트 → 새 구체, 주황 구체 메시는 끈다
        private static void LinkFireball(GameObject orb)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(FireballPath);
            RemoveChild(root, "EnergyExplosionBullet");
            Transform old = root.transform.Find(orb.name);
            if (old != null) Object.DestroyImmediate(old.gameObject); // 다시 실행할 때 예전 구체 제거

            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(orb, root.transform);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;

            MeshRenderer meshRenderer = root.GetComponent<MeshRenderer>();
            if (meshRenderer != null) meshRenderer.enabled = false;

            PrefabUtility.SaveAsPrefabAsset(root, FireballPath);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log($"[BossFireballFxSetup] 화염구 이펙트 변경 : {FireballPath}");
        }

        // 3-2. 폭발 범위 : 폭발 이펙트 교체
        private static void LinkExplode(ParticleEffect hit)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ExplodePath);
            SummonHit summon = root.GetComponent<SummonHit>();
            if (summon != null)
            {
                SerializedObject so = new SerializedObject(summon);
                so.FindProperty("explodeEffect").objectReferenceValue = hit;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, ExplodePath);
                Debug.Log($"[BossFireballFxSetup] 폭발 이펙트 변경 : {ExplodePath}");
            }
            PrefabUtility.UnloadPrefabContents(root);
        }

        #region 복사 · 색

        // 패키지 프리팹에서 오브젝트(childName, 비우면 루트)를 복제해 새 루트로 꺼낸다
        private static GameObject CopyFrom(string path, string childName, Transform parent, string newName)
        {
            GameObject source = PrefabUtility.LoadPrefabContents(path);
            Transform target = source == null ? null : (string.IsNullOrEmpty(childName) ? source.transform : FindChild(source.transform, childName));
            if (target == null)
            {
                Debug.LogError($"[BossFireballFxSetup] {path} 에서 '{childName}'을 찾지 못했습니다");
                if (source != null) PrefabUtility.UnloadPrefabContents(source);
                return null;
            }

            GameObject copy = parent != null ? Object.Instantiate(target.gameObject, parent, false) : Object.Instantiate(target.gameObject);
            copy.name = newName;
            if (parent == null)
            {
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
            }
            PrefabUtility.UnloadPrefabContents(source);
            return copy;
        }

        // 다른 투사체의 파트를 붙인다 (scale = 원본 대비 크기)
        private static void AddPart(string path, string childName, Transform parent, string newName, float scale)
        {
            GameObject part = CopyFrom(path, childName, parent, newName);
            if (part == null) return;
            part.transform.localPosition = Vector3.zero;
            part.transform.localScale *= scale;
        }

        // 원래 한 번만 뿜고 몇 초 뒤 사라지는 파트(투사체용)는 반복으로 바꿔서, 오래 떠 있어도 꺼지지 않게 한다
        private static void KeepAlive(GameObject root)
        {
            foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                if (main.loop) continue;
                main.duration = Mathf.Max(main.startLifetime.constantMax, 0.1f); // 하나가 사라질 때 다음 것이 나온다
                main.loop = true;
            }
        }

        // 시작 색을 바꾼다 (알파는 원래 값 유지)
        private static void Tint(GameObject root, string name, Color color)
        {
            Tint(root, FindSystem(root, name), color);
        }

        private static void Tint(GameObject root, ParticleSystem ps, Color color)
        {
            if (ps == null) return;

            var main = ps.main;
            ParticleSystem.MinMaxGradient start = main.startColor;
            if (start.mode == ParticleSystemGradientMode.TwoColors)
                main.startColor = new ParticleSystem.MinMaxGradient(WithAlpha(color, start.colorMin.a), WithAlpha(color, start.colorMax.a));
            else
                main.startColor = WithAlpha(color, start.color.a);
        }

        // 시작 색 알파만 줄인다 (검은 그림자 · 연기 옅게)
        private static void FadeAlpha(GameObject root, string name, float multiplier)
        {
            ParticleSystem ps = FindSystem(root, name);
            if (ps == null) return;

            var main = ps.main;
            ParticleSystem.MinMaxGradient start = main.startColor;
            if (start.mode == ParticleSystemGradientMode.TwoColors)
            {
                Color min = start.colorMin;
                Color max = start.colorMax;
                min.a *= multiplier;
                max.a *= multiplier;
                main.startColor = new ParticleSystem.MinMaxGradient(min, max);
            }
            else
            {
                Color color = start.color;
                color.a *= multiplier;
                main.startColor = color;
            }
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static Light CopyLight(string path, GameObject target)
        {
            GameObject source = PrefabUtility.LoadPrefabContents(path);
            Light sourceLight = source.GetComponent<Light>();
            Light light = null;
            if (sourceLight != null)
            {
                light = target.AddComponent<Light>();
                EditorUtility.CopySerialized(sourceLight, light);
            }
            PrefabUtility.UnloadPrefabContents(source);
            return light;
        }

        #endregion

        // 이름으로 자식을 찾아 지운다 (다른 파티클의 서브 이미터로 걸려 있으면 그 연결도 뺀다)
        private static void RemoveChild(GameObject root, string name)
        {
            Transform child = FindChild(root.transform, name);
            if (child == null) return;

            ParticleSystem removed = child.GetComponent<ParticleSystem>();
            if (removed != null)
            {
                foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var sub = ps.subEmitters;
                    for (int i = sub.subEmittersCount - 1; i >= 0; i--)
                        if (sub.GetSubEmitterSystem(i) == removed) sub.RemoveSubEmitter(i);
                }
            }
            Object.DestroyImmediate(child.gameObject);
        }

        private static ParticleSystem FindSystem(GameObject root, string name)
        {
            Transform child = FindChild(root.transform, name);
            return child != null ? child.GetComponent<ParticleSystem>() : null;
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
