// ===== 새로 추가 : 파일 전체 (발악 페이즈 용암 빛 · 불티) =====
using UnityEngine;

namespace PROJECT3D
{
    // 발악 페이즈가 되면 드래곤 몸의 용암 틈이 더 붉게 빛나고, 검은 비늘이 옅게 달아오르며, 몸에서 불티가 튄다
    //  - 패턴(상태)이 아니라 따로 도는 컴포넌트 (BossRageEruption과 같은 방식) → 페이즈 · 사망만 보고 알아서 켜고 끈다
    //  - 빛 : 원래 머티리얼은 그대로 두고 빛만 더하는 머티리얼(M_BossRageGlow)을 한 겹 더 붙인다
    //         → 원래 모습이 남고, 피격 깜빡임(HitFlash, 0번 칸)과도 안 겹친다. 풀로 돌아가면 떼서 원래대로
    //  - 불티 : FX_BossRageEmbers를 몸에 붙여 스킨 메시 표면에서 작은 불티를 뿜는다
    //  - 몸 불꽃 : FX_BossRageFlame(불꽃 · 불씨 · 불똥 · 연기)을 보스에 붙여 몸 표면에서 타오르게 한다 // [변경]
    //  - 눈빛 : FX_BossRageEye를 머리 뼈의 양쪽 눈 위치에 붙여 눈이 빛나고 옆으로 빛줄기가 뻗는다 // [변경]
    //  - 사망하면 빛이 서서히 꺼지고 불티 · 불꽃 · 눈빛이 멈춘다
    //  - 보스(BossController가 있는 오브젝트)에 붙인다
    [RequireComponent(typeof(BossController))]
    public class BossRageGlow : MonoBehaviour
    {
        private static readonly int GLOW = Shader.PropertyToID("_Glow");

        [Header("몸 (비워 두면 자식에서 찾는다)")]
        [SerializeField] private SkinnedMeshRenderer bodyRenderer;
        [SerializeField] private Material glowMaterial;        // M_BossRageGlow (PROJECT3D/BossRageGlow)
        [SerializeField] private ParticleSystem embersPrefab;  // FX_BossRageEmbers (불티)
        [SerializeField] private GameObject flamePrefab;       // 새로 추가 : FX_BossRageFlame (몸 불꽃, 메뉴 '발악 몸 불꽃 프리팹 만들기')

        // ===== 새로 추가 : 눈빛 =====
        [Header("눈빛 (머리 뼈 기준, 왼쪽 눈 값 → 오른쪽은 Z를 뒤집는다)")]
        [SerializeField] private GameObject eyePrefab;                                   // FX_BossRageEye (메뉴 '발악 눈빛 프리팹 만들기')
        [SerializeField] private string headBoneName = "VolcanoDragon_ Head";
        [SerializeField] private Vector3 eyeOffset = new Vector3(-0.5f, -0.1f, 0.28f);   // 머리 뼈 축 : -X 앞, -Y 위, Z 좌우
        [SerializeField] private Vector3 beamDirection = new Vector3(0.3f, 0f, 1f);      // 빛줄기가 뻗는 방향 (옆 + 살짝 뒤)
        // ===== 새로 추가 끝 =====

        [Header("시간 (게임 시간 초)")]
        [SerializeField] private float glowInTime  = 2f; // 발악 진입 → 빛이 다 오를 때까지
        [SerializeField] private float glowOutTime = 2f; // 사망 → 빛이 꺼질 때까지

        private BossController controller;
        private MaterialPropertyBlock block;
        private Material[] originalMaterials;
        private ParticleSystem embers;
        private ParticleSystem[] flames; // 새로 추가 : 몸 불꽃 파티클들
        private ParticleSystem[] eyes;   // 새로 추가 : 눈빛 파티클들 (양쪽)
        private float glow;  // 0 → 1
        private bool isOn;   // 빛 머티리얼을 붙였는지
        private bool isIgnited; // [변경] 분노 포효가 밀어내는 순간 켠다 (Ignite). 처음부터 발악 페이즈로 시작했을 때는 페이즈만 보고 켠다
        private bool isStartChecked; // [변경] 나온 첫 프레임에 시작 페이즈를 봤는지 (이후로는 페이즈 값을 보지 않는다)
        // 새로 추가 : 등장 연출의 잠깐 발광 (실제 시간. 세계가 멈춰도 돈다)
        private bool isFlashing;
        private float flashTime;
        private float flashIn, flashHold, flashOut;

        private void Awake()
        {
            controller = GetComponent<BossController>();
            block = new MaterialPropertyBlock();
            if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>();
            if (bodyRenderer != null) originalMaterials = bodyRenderer.sharedMaterials;
        }

        private void OnDisable()
        {
            TurnOff(); // 풀 재사용 시 처음 모습으로
            isIgnited = false; // [변경]
            isStartChecked = false; // [변경]
            isFlashing = false; // 새로 추가
        }

        private void Update()
        {
            if (bodyRenderer == null || glowMaterial == null) return;
            // [변경] 페이즈 값은 나온 첫 프레임에만 본다 (처음부터 발악으로 시작한 경우).
            //        그 뒤에는 포효의 Ignite로만 켠다 → 인스펙터에서 페이즈를 바꾸는 테스트에서도 전환 연출(포효 + 밀어내기)과 함께 켜진다
            if (isStartChecked == false)
            {
                isStartChecked = true;
                if (controller.Phase == BossPhase.Rage) isIgnited = true;
            }
            if (isFlashing && isIgnited == false) // 새로 추가 : 등장 연출 발광 중 (끝나면 다시 끈다)
            {
                UpdateFlash();
                return;
            }
            if (isOn == false && isIgnited == false) return; // 아직 발악 전

            if (isOn == false) TurnOn();

            float deltaTime = WorldClock.Instance.DeltaTime;
            bool isDead = controller.Boss != null && controller.Boss.BaseStat.IsDead;
            if (isDead)
            {
                glow = Mathf.MoveTowards(glow, 0f, deltaTime / glowOutTime);
                if (embers != null && embers.isEmitting) embers.Stop(true, ParticleSystemStopBehavior.StopEmitting); // 남은 불티는 자연스럽게 사라진다
                StopFlames(ParticleSystemStopBehavior.StopEmitting); // 새로 추가 : 남은 불꽃도 자연스럽게 사라진다
            }
            else
            {
                glow = Mathf.MoveTowards(glow, 1f, deltaTime / glowInTime);
            }

            // 붙인 머티리얼 칸(마지막)에만 세기를 넣는다
            bodyRenderer.GetPropertyBlock(block, originalMaterials.Length);
            block.SetFloat(GLOW, glow);
            bodyRenderer.SetPropertyBlock(block, originalMaterials.Length);
        }

        // 빛 머티리얼을 한 겹 더 붙이고 불티를 켠다
        private void TurnOn()
        {
            isOn = true;
            glow = 0f;

            Material[] materials = new Material[originalMaterials.Length + 1];
            originalMaterials.CopyTo(materials, 0);
            materials[originalMaterials.Length] = glowMaterial;
            bodyRenderer.sharedMaterials = materials;

            PlayFlames(); // 새로 추가
            PlayEyes();   // 새로 추가

            if (embersPrefab == null) return;
            if (embers == null)
            {
                embers = Instantiate(embersPrefab, bodyRenderer.transform);
                ParticleSystem.ShapeModule shape = embers.shape; // 몸 표면에서 뿜는다
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
                shape.skinnedMeshRenderer = bodyRenderer;
            }
            embers.Play(true);
        }

        // [변경] 분노 포효 + 밀어내기 순간에 부른다 → 그때부터 빛이 오르고 불티가 튄다 (페이즈는 포효가 끝나야 바뀐다)
        public void Ignite()
        {
            isIgnited = true;
        }

        // ===== 새로 추가 : 등장 연출 발광 =====
        // 잠깐 발악처럼 빛나고(빛 · 불티 · 몸 불꽃 · 눈빛) 다시 꺼진다. 실제 시간으로 돈다 (세계 시간이 멈춘 등장 연출 중에 부른다)
        //  inTime 동안 오르고 → holdTime 유지 → outTime 동안 꺼진다
        public void Flash(float inTime, float holdTime, float outTime)
        {
            if (isIgnited || bodyRenderer == null || glowMaterial == null) return; // 이미 발악이면 그대로
            isFlashing = true;
            flashTime = 0f;
            flashIn = Mathf.Max(0.01f, inTime);
            flashHold = Mathf.Max(0f, holdTime);
            flashOut = Mathf.Max(0.01f, outTime);
        }

        private void UpdateFlash()
        {
            if (isOn == false) TurnOn();

            flashTime += Time.unscaledDeltaTime;
            if (flashTime < flashIn) glow = flashTime / flashIn;
            else if (flashTime < flashIn + flashHold) glow = 1f;
            else glow = 1f - (flashTime - flashIn - flashHold) / flashOut;

            if (glow <= 0f && flashTime >= flashIn + flashHold)
            {
                isFlashing = false;
                TurnOff();
                return;
            }

            bodyRenderer.GetPropertyBlock(block, originalMaterials.Length);
            block.SetFloat(GLOW, glow);
            bodyRenderer.SetPropertyBlock(block, originalMaterials.Length);
        }
        // ===== 새로 추가 끝 =====

        // 원래 머티리얼로 되돌리고 불티를 끈다
        private void TurnOff()
        {
            if (isOn == false) return;
            isOn = false;

            if (bodyRenderer != null)
            {
                bodyRenderer.SetPropertyBlock(null, originalMaterials.Length);
                bodyRenderer.sharedMaterials = originalMaterials;
            }
            if (embers != null) embers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            StopFlames(ParticleSystemStopBehavior.StopEmittingAndClear); // 새로 추가
        }

        // ===== 새로 추가 : 몸 불꽃 (FX_BossRageFlame) =====
        // 처음 켤 때 보스에 붙이고, 몸 표면에서 뿜는 파티클은 보스 몸(스킨 메시)을 넣어 준다
        private void PlayFlames()
        {
            if (flamePrefab == null) return;
            if (flames == null)
            {
                GameObject fx = Instantiate(flamePrefab, transform);
                fx.transform.localPosition = Vector3.zero;
                fx.transform.localRotation = Quaternion.identity;
                // 프리팹 값은 실제 크기(m) 기준 → 보스 크기 배율(스케일 2 등)이 곱해지지 않게 되돌린다
                Vector3 parentScale = transform.lossyScale;
                fx.transform.localScale = new Vector3(1f / parentScale.x, 1f / parentScale.y, 1f / parentScale.z);

                flames = fx.GetComponentsInChildren<ParticleSystem>(true);
                foreach (ParticleSystem flame in flames)
                {
                    ParticleSystem.ShapeModule shape = flame.shape;
                    if (shape.shapeType == ParticleSystemShapeType.SkinnedMeshRenderer) shape.skinnedMeshRenderer = bodyRenderer;
                }
            }

            foreach (ParticleSystem flame in flames) flame.Play(false);
        }

        // [변경] 눈빛도 같이 멈춘다
        private void StopFlames(ParticleSystemStopBehavior behavior)
        {
            StopAll(flames, behavior);
            StopAll(eyes, behavior);
        }

        private static void StopAll(ParticleSystem[] systems, ParticleSystemStopBehavior behavior)
        {
            if (systems == null) return;
            foreach (ParticleSystem system in systems)
                if (system.isEmitting || behavior == ParticleSystemStopBehavior.StopEmittingAndClear) system.Stop(false, behavior);
        }

        // 처음 켤 때 머리 뼈의 양쪽 눈 위치에 하나씩 붙인다 (빛줄기는 프리팹 앞(+Z) → beamDirection으로 돌린다)
        private void PlayEyes()
        {
            if (eyePrefab == null) return;
            if (eyes == null)
            {
                Transform head = FindBone(headBoneName);
                if (head == null)
                {
                    Debug.LogWarning($"[BossRageGlow] 머리 뼈를 찾지 못했습니다 : {headBoneName}");
                    return;
                }

                GameObject left = CreateEye(head, 1f);
                GameObject right = CreateEye(head, -1f);
                ParticleSystem[] leftSystems = left.GetComponentsInChildren<ParticleSystem>(true);
                ParticleSystem[] rightSystems = right.GetComponentsInChildren<ParticleSystem>(true);
                eyes = new ParticleSystem[leftSystems.Length + rightSystems.Length];
                leftSystems.CopyTo(eyes, 0);
                rightSystems.CopyTo(eyes, leftSystems.Length);
            }

            foreach (ParticleSystem eye in eyes) eye.Play(false);
        }

        // side : 1 = 왼쪽(값 그대로), -1 = 오른쪽(Z 뒤집기)
        private GameObject CreateEye(Transform head, float side)
        {
            GameObject eye = Instantiate(eyePrefab, head);
            eye.transform.localPosition = new Vector3(eyeOffset.x, eyeOffset.y, eyeOffset.z * side);
            eye.transform.localRotation = Quaternion.LookRotation(new Vector3(beamDirection.x, beamDirection.y, beamDirection.z * side));
            Vector3 headScale = head.lossyScale; // 프리팹 값은 실제 크기(m) 기준
            eye.transform.localScale = new Vector3(1f / headScale.x, 1f / headScale.y, 1f / headScale.z);
            return eye;
        }

        private Transform FindBone(string boneName)
        {
            foreach (Transform child in GetComponentsInChildren<Transform>(true))
                if (child.name == boneName) return child;
            return null;
        }

#if UNITY_EDITOR
        // 보스를 선택하면 눈 위치(공)와 빛줄기 방향(선)을 보여 준다 → 인스펙터에서 eyeOffset · beamDirection 맞추기용
        private void OnDrawGizmosSelected()
        {
            Transform head = FindBone(headBoneName);
            if (head == null) return;

            Gizmos.color = Color.red;
            for (float side = 1f; side >= -1f; side -= 2f)
            {
                Vector3 eye = head.TransformPoint(new Vector3(eyeOffset.x, eyeOffset.y, eyeOffset.z * side));
                Vector3 direction = head.TransformDirection(new Vector3(beamDirection.x, beamDirection.y, beamDirection.z * side)).normalized;
                Gizmos.DrawSphere(eye, 0.15f);
                Gizmos.DrawLine(eye, eye + direction * 1.5f);
            }
        }
#endif
        // ===== 새로 추가 끝 =====

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 에셋 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>();
            glowMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/00. 3D Game/Boss/Burn/M_BossRageGlow.mat");
            embersPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<ParticleSystem>("Assets/00. 3D Game/Boss/Burn/FX_BossRageEmbers.prefab");
            flamePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/00. 3D Game/Boss/Burn/FX_BossRageFlame.prefab"); // 새로 추가
            eyePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/00. 3D Game/Boss/Burn/FX_BossRageEye.prefab"); // 새로 추가
        }
#endif
    }
}
