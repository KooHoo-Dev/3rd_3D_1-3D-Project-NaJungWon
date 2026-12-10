// ===== 새로 추가 : 보스 패턴 에셋 준비 메뉴 (애니메이터 상태 · 파라미터 + 공격 프리팹) =====
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PROJECT3D
{
    // Volcano_Boss_Controller에 보스 코드가 쓰는 애니메이터 상태 · 파라미터를 넣고, 공격 프리팹을 만든다
    //  - 이미 있는 상태 / 파라미터 / 프리팹은 건드리지 않는다 (몇 번 실행해도 된다)
    //  - 상태는 전이선 없이 추가 (보스 코드가 CrossFade로 직접 튼다)
    //  - 클립 = Volcano Dragon/FBX Files/VolcanoDragon@{상태 이름}.FBX (RM 없는 제자리 버전)
    public static class BossPatternAssetSetup
    {
        private const string DragonFolder   = "Assets/99. External Assets/Model/HeroicFantasyCreaturesFullPackVol3/Elemental Dragons Pack/Volcano Dragon";
        private const string ControllerPath = DragonFolder + "/Volcano_Boss_Controller.controller";
        private const string FbxFormat      = DragonFolder + "/FBX Files/VolcanoDragon@{0}.FBX";
        private const string PrefabFolder   = "Assets/00. 3D Game/Boss";

        // 보스 코드가 재생하는 애니메이터 상태 이름 (= FBX 클립 이름)
        private static readonly string[] StateNames =
        {
            "Walk", "Run",                                        // [변경] 이동 (BossController). 대기 "Idle"은 애니메이터에 이미 있으므로 제외
            "Turn90L", "Turn90R",                                 // 회전 밀어내기
            "Glide",                                              // 새로 추가 : 돌진 점프 비행. Run · TakeOff · FlyToLanding은 위아래에 이미 있음
            "TakeOff", "FlyStationaryToLanding", "FlyToLanding",  // 이륙 · 착지 (페이즈 전환 · 점프 내려찍기)
            "RoarSpreadFire", "SpitFireBall",                     // 브레스 · 화염구
            "GetHit1", "FlyStationaryGetHit",                     // 경직
            "FlyStationary", "FlyStationaryGetHitToFalling", "Falling", "GetHit2", // 새로 추가 : 공중 대기 · 공중 경직 추락 · 착지 휘청
            "Fly",                                                // 새로 추가 : 공중 선회
            "Death",                                              // 사망
        };

        private static readonly string[] BoolParameters = { "IsMove", "IsRun" };

        [MenuItem("PROJECT3D/Boss/보스 패턴 에셋 준비 (애니메이터 · 공격 프리팹)")]
        public static void Setup()
        {
            SetupAnimator();
            SetupPrefabs();
            AssetDatabase.SaveAssets();
        }

        #region 애니메이터

        private static void SetupAnimator()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                Debug.LogError($"[BossPatternAssetSetup] 애니메이터를 찾지 못했습니다 : {ControllerPath}");
                return;
            }

            // 파라미터
            foreach (string parameter in BoolParameters)
            {
                if (HasParameter(controller, parameter)) continue;
                controller.AddParameter(parameter, AnimatorControllerParameterType.Bool);
                Debug.Log($"[BossPatternAssetSetup] 파라미터 추가 : {parameter}");
            }

            // 상태
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            int added = 0;
            for (int i = 0; i < StateNames.Length; i++)
            {
                string stateName = StateNames[i];
                if (FindState(machine, stateName) != null) continue;

                AnimationClip clip = LoadClip(stateName);
                if (clip == null)
                {
                    Debug.LogWarning($"[BossPatternAssetSetup] 클립을 찾지 못해 건너뜀 : {stateName}");
                    continue;
                }

                // 겹치지 않게 오른쪽 아래로 늘어놓는다
                AnimatorState state = machine.AddState(stateName, new Vector3(500f, 50f + added * 60f, 0f));
                state.motion = clip;
                added++;
            }

            // 기본 상태 = 대기
            AnimatorState idle = FindState(machine, "Idle"); // [변경] IdleBreathe → Idle (애니메이터 상태 이름)
            if (idle != null && machine.defaultState != idle) machine.defaultState = idle;

            EditorUtility.SetDirty(controller);
            Debug.Log($"[BossPatternAssetSetup] 애니메이터 상태 {added}개 추가");
        }

        private static bool HasParameter(AnimatorController controller, string parameterName)
        {
            foreach (AnimatorControllerParameter parameter in controller.parameters)
                if (parameter.name == parameterName) return true;
            return false;
        }

        private static AnimatorState FindState(AnimatorStateMachine machine, string stateName)
        {
            foreach (ChildAnimatorState child in machine.states)
                if (child.state.name == stateName) return child.state;
            return null;
        }

        // FBX 안의 애니메이션 클립 (미리보기용 __preview__ 클립 제외)
        private static AnimationClip LoadClip(string stateName)
        {
            string path = string.Format(FbxFormat, stateName);
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is AnimationClip clip && clip.name.StartsWith("__preview__") == false) return clip;
            return null;
        }

        #endregion

        #region 공격 프리팹

        private static void SetupPrefabs()
        {
            if (AssetDatabase.IsValidFolder(PrefabFolder) == false)
                AssetDatabase.CreateFolder("Assets/00. 3D Game", "Boss");

            CreateTurnSweepHit();
            CreateChargeHits(); // 새로 추가
            CreateFireballHits(); // 새로 추가
            BossBreathAssetSetup.Setup(); // 새로 추가 : 브레스 (부채꼴 범위표시 · 불꽃 판정)
            CreatePushHit(); // 새로 추가 : 이륙 · 포효 밀어내기 (데미지 0)
            BossLavaAssetSetup.Setup(); // 새로 추가 : 발악 용암 분출 (텍스처 · 머티리얼 · 이펙트 · 폭발 · 장판)
            BossBurnAssetSetup.Setup(); // 새로 추가 : 화염 공격 탄 자국 (용암 불 · 연기 머티리얼을 같이 쓰므로 용암 다음)
            BossImpactFxAssetSetup.Setup(); // 새로 추가 : 점프슬램 · 밀어내기 · 회전 밀어내기 범위 이펙트 (판정 프리팹을 만든 뒤에 연결)
        }

        // ===== 새로 추가 : 돌진 패턴 판정 2개 =====
        private const string ArtilleryHitPath = "Assets/Resources/PROJECT3D/Prefabs/Projectile/Enemy/Bullet_Artillery.prefab"; // 포격몹 판정 (범위표시 + 판정 구 모양 + 폭발 이펙트)

        private static void CreateChargeHits()
        {
            CreateDashHit();
            CreateJumpSlamHit();
        }

        // ① 직선 돌진 : 몸을 따라가는 원통, 한 명당 한 번, 밀어내기 (판정 시간은 코드가 돌진 거리로 정한다. 범위표시는 패턴의 DashRangeIndicator)
        private static void CreateDashHit()
        {
            string path = PrefabFolder + "/Hit_BossChargeDash.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;

            GameObject go = new GameObject("Hit_BossChargeDash");
            SummonHit hit = go.AddComponent<SummonHit>();

            SerializedObject hitSo = new SerializedObject(hit);
            hitSo.FindProperty("hitShape").enumValueIndex = (int)HitShape.Column;
            hitSo.FindProperty("hitRadius").floatValue = 5f;
            hitSo.FindProperty("hitHeight").floatValue = 3f;
            hitSo.FindProperty("delay").floatValue = 0f;
            hitSo.FindProperty("duration").floatValue = 1f;
            hitSo.FindProperty("tickInterval").floatValue = 0.05f;
            hitSo.FindProperty("lifeTime").floatValue = 0f;
            hitSo.FindProperty("followOwner").boolValue = true;
            hitSo.FindProperty("hitOncePerTarget").boolValue = true;
            hitSo.ApplyModifiedPropertiesWithoutUndo();

            AddKnockback(go, 5f);

            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            Debug.Log($"[BossPatternAssetSetup] 프리팹 생성 : {path}");
        }

        // ② 점프 내려찍기 : 포격몹 판정(Bullet_Artillery)을 그대로 복사해서 반경 · 밀어내기만 바꾼다
        //  → 범위표시(ArtilleryRangeIndicator) + 판정 구 모양(자식 Sphere, warningDome) + 폭발 이펙트가 포격몹과 똑같이 나온다
        //  - 첫 판정 시각(delay)은 코드가 착지 시각으로 SetDelay
        //  - 예전 버전(구 모양 없이 만든 것)이 있으면 같은 경로에 덮어쓴다 (GUID 유지 → 패턴에 연결한 참조 그대로)
        private static void CreateJumpSlamHit()
        {
            string path = PrefabFolder + "/Hit_BossJumpSlam.prefab";
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (existing != null && existing.GetComponentInChildren<MeshRenderer>(true) != null) return; // 이미 포격몹 방식

            if (AssetDatabase.LoadAssetAtPath<GameObject>(ArtilleryHitPath) == null)
            {
                Debug.LogError($"[BossPatternAssetSetup] 포격몹 판정을 찾지 못했습니다 : {ArtilleryHitPath}");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(ArtilleryHitPath);
            root.name = "Hit_BossJumpSlam";

            SerializedObject hitSo = new SerializedObject(root.GetComponent<SummonHit>());
            hitSo.FindProperty("hitShape").enumValueIndex = (int)HitShape.Sphere;
            hitSo.FindProperty("hitRadius").floatValue = 7f;
            hitSo.FindProperty("delay").floatValue = 1f;
            hitSo.ApplyModifiedPropertiesWithoutUndo();

            if (root.GetComponent<KnockbackOnHit>() == null) AddKnockback(root, 4f);

            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log($"[BossPatternAssetSetup] 프리팹 생성 (포격몹 판정 복사) : {path}");
        }

        // ===== 새로 추가 : 화염구 패턴 판정 2개 (마법사 화염구 모양 · FireBoom을 복사해서 보스용으로) =====
        //  - 판정 대상은 주인(owner)으로 정해지므로 플레이어용 프리팹을 복사해도 보스가 쏘면 플레이어를 맞힌다
        private const string FireballSourcePath = "Assets/Resources/PROJECT3D/Prefabs/Projectile/Skill/Wizard_FireBall.prefab";
        private const string ExplodeSourcePath  = "Assets/Resources/PROJECT3D/Prefabs/Projectile/Summon/Summon_FireBoom.prefab";
        private const string WarningSpherePath  = "Assets/00. 3D Game/Prefab/RangeIndicator/ArtilleryRangeIndicator.prefab"; // 착탄 지점 범위표시 (포격몹과 같은 것)

        private static void CreateFireballHits()
        {
            string explodePath = PrefabFolder + "/Hit_BossFireballExplode.prefab";
            string fireballPath = PrefabFolder + "/Hit_BossFireball.prefab";

            // 폭발 : 닿은 자리 구 (투사체가 SetDelay(0)으로 바로 터뜨린다)
            if (AssetDatabase.LoadAssetAtPath<GameObject>(explodePath) == null)
            {
                GameObject root = LoadSource(ExplodeSourcePath);
                if (root == null) return;
                root.name = "Hit_BossFireballExplode";

                SerializedObject hitSo = new SerializedObject(root.GetComponent<SummonHit>());
                hitSo.FindProperty("hitRadius").floatValue = 5f;
                hitSo.ApplyModifiedPropertiesWithoutUndo();
                if (root.GetComponent<KnockbackOnHit>() == null) AddKnockback(root, 3f);

                PrefabUtility.SaveAsPrefabAsset(root, explodePath);
                PrefabUtility.UnloadPrefabContents(root);
                Debug.Log($"[BossPatternAssetSetup] 프리팹 생성 (FireBoom 복사) : {explodePath}");
            }

            // [변경] 화염구 : 입에서 쏘는 직진탄(NonTargetHit) → 공중에 생겨나 착탄 지점으로 떨어지는 BossFireballHit
            //  모양 · 꼬리 이펙트는 마법사 화염구 그대로, 판정 컴포넌트만 바꾼다
            //  예전 버전(NonTargetHit)이 있으면 같은 경로에 덮어쓴다 (GUID 유지 → 패턴에 연결한 참조 그대로)
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(fireballPath);
            if (existing == null || existing.GetComponent<BossFireballHit>() == null)
            {
                GameObject root = LoadSource(FireballSourcePath);
                if (root == null) return;
                root.name = "Hit_BossFireball";
                root.transform.localScale = Vector3.one * 2.5f; // 보이는 크기 (보스용으로 크게)

                NonTargetHit oldHit = root.GetComponent<NonTargetHit>();
                if (oldHit != null) Object.DestroyImmediate(oldHit, true);
                BossFireballHit hit = root.AddComponent<BossFireballHit>();

                SerializedObject hitSo = new SerializedObject(hit);
                hitSo.FindProperty("hitShape").enumValueIndex = (int)HitShape.Sphere;
                hitSo.FindProperty("hitRadius").floatValue = 1f;
                hitSo.FindProperty("explodePrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<HitUnit>(explodePath);
                hitSo.FindProperty("warningSphere").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ArtilleryRangeIndicator>(WarningSpherePath);
                hitSo.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, fireballPath);
                PrefabUtility.UnloadPrefabContents(root);
                Debug.Log($"[BossPatternAssetSetup] 프리팹 생성 (마법사 화염구 모양 + BossFireballHit) : {fireballPath}");
            }
        }

        private static GameObject LoadSource(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return PrefabUtility.LoadPrefabContents(path);
            Debug.LogError($"[BossPatternAssetSetup] 원본 프리팹을 찾지 못했습니다 : {path}");
            return null;
        }
        // ===== 새로 추가 끝 =====

        // 맞은 대상을 바깥으로 밀어내기
        private static void AddKnockback(GameObject go, float distance)
        {
            KnockbackOnHit knockback = go.AddComponent<KnockbackOnHit>();
            SerializedObject knockSo = new SerializedObject(knockback);
            knockSo.FindProperty("defaultDistance").floatValue = distance;
            knockSo.FindProperty("defaultDuration").floatValue = 0.3f;
            knockSo.FindProperty("defaultUpSpeed").floatValue = 3f;
            knockSo.ApplyModifiedPropertiesWithoutUndo();
        }
        // ===== 새로 추가 끝 =====

        // 새로 추가 : 이륙(페이즈 전환 · 재이륙) · 분노 포효 밀어내기. 보스 중심 원통, 한 순간만 판정, 한 명당 한 번
        //  - 코드가 데미지 0으로 생성 → 피해 없이 넉백만 (HitUnit.Hit이 데미지 0이면 피해를 안 보낸다)
        private static void CreatePushHit()
        {
            string path = PrefabFolder + "/Hit_BossPush.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;

            GameObject go = new GameObject("Hit_BossPush");
            SummonHit hit = go.AddComponent<SummonHit>();

            SerializedObject hitSo = new SerializedObject(hit);
            hitSo.FindProperty("hitShape").enumValueIndex = (int)HitShape.Column;
            hitSo.FindProperty("hitRadius").floatValue = 10f; // 예전 pushRadius
            hitSo.FindProperty("hitHeight").floatValue = 4f;
            hitSo.FindProperty("delay").floatValue = 0f;
            hitSo.FindProperty("duration").floatValue = 0.1f;
            hitSo.FindProperty("tickInterval").floatValue = 0.05f;
            hitSo.FindProperty("lifeTime").floatValue = 0f;
            hitSo.FindProperty("followOwner").boolValue = false; // [변경] true → false : 따라가면 이륙할 때 밀어내기 이펙트가 보스를 따라 떠오른다 (판정은 0.1초뿐이라 제자리로 충분)
            hitSo.FindProperty("hitOncePerTarget").boolValue = true;
            hitSo.ApplyModifiedPropertiesWithoutUndo();

            KnockbackOnHit knockback = go.AddComponent<KnockbackOnHit>();
            SerializedObject knockSo = new SerializedObject(knockback);
            knockSo.FindProperty("defaultDistance").floatValue = 6f;   // 예전 pushDistance
            knockSo.FindProperty("defaultDuration").floatValue = 0.4f; // 예전 pushDuration
            knockSo.FindProperty("defaultUpSpeed").floatValue = 3f;    // 예전 pushUpSpeed
            knockSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            Debug.Log($"[BossPatternAssetSetup] 프리팹 생성 : {path}");
        }

        // 회전 밀어내기 : 보스 중심 원통, 몸을 따라가며 짧게 판정, 한 명당 한 번, 바깥으로 밀어내기
        private static void CreateTurnSweepHit()
        {
            string path = PrefabFolder + "/Hit_BossTurnSweep.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;

            GameObject go = new GameObject("Hit_BossTurnSweep");
            SummonHit hit = go.AddComponent<SummonHit>();
            KnockbackOnHit knockback = go.AddComponent<KnockbackOnHit>();

            SerializedObject hitSo = new SerializedObject(hit);
            hitSo.FindProperty("hitShape").enumValueIndex = (int)HitShape.Column;
            hitSo.FindProperty("hitRadius").floatValue = 6f;   // 몸 반경 + 약 3m (보스 크기에 맞게 조절)
            hitSo.FindProperty("hitHeight").floatValue = 2f;
            hitSo.FindProperty("delay").floatValue = 0f;
            hitSo.FindProperty("duration").floatValue = 0.4f;  // 회전하는 동안
            hitSo.FindProperty("tickInterval").floatValue = 0.1f;
            hitSo.FindProperty("lifeTime").floatValue = 0f;
            hitSo.FindProperty("followOwner").boolValue = true;
            hitSo.FindProperty("hitOncePerTarget").boolValue = true;
            hitSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject knockSo = new SerializedObject(knockback);
            knockSo.FindProperty("defaultDistance").floatValue = 3f;
            knockSo.FindProperty("defaultDuration").floatValue = 0.25f;
            knockSo.FindProperty("defaultUpSpeed").floatValue = 2f;
            knockSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            Debug.Log($"[BossPatternAssetSetup] 프리팹 생성 : {path}");
        }

        #endregion
    }
}
