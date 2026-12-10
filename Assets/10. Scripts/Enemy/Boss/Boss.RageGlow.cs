// ===== 새로 추가 : 파일 전체 (발악 페이즈 용암 빛 · 불티) =====
using UnityEngine;

namespace PROJECT3D
{
    // 발악 페이즈가 되면 드래곤 몸의 용암 틈이 더 붉게 빛나고, 검은 비늘이 옅게 달아오르며, 몸에서 불티가 튄다
    //  - 패턴(상태)이 아니라 따로 도는 컴포넌트 (BossRageEruption과 같은 방식) → 페이즈 · 사망만 보고 알아서 켜고 끈다
    //  - 빛 : 원래 머티리얼은 그대로 두고 빛만 더하는 머티리얼(M_BossRageGlow)을 한 겹 더 붙인다
    //         → 원래 모습이 남고, 피격 깜빡임(HitFlash, 0번 칸)과도 안 겹친다. 풀로 돌아가면 떼서 원래대로
    //  - 불티 : FX_BossRageEmbers를 몸에 붙여 스킨 메시 표면에서 작은 불티를 뿜는다
    //  - 사망하면 빛이 서서히 꺼지고 불티가 멈춘다
    //  - 보스(BossController가 있는 오브젝트)에 붙인다
    [RequireComponent(typeof(BossController))]
    public class BossRageGlow : MonoBehaviour
    {
        private static readonly int GLOW = Shader.PropertyToID("_Glow");

        [Header("몸 (비워 두면 자식에서 찾는다)")]
        [SerializeField] private SkinnedMeshRenderer bodyRenderer;
        [SerializeField] private Material glowMaterial;        // M_BossRageGlow (PROJECT3D/BossRageGlow)
        [SerializeField] private ParticleSystem embersPrefab;  // FX_BossRageEmbers (불티)

        [Header("시간 (게임 시간 초)")]
        [SerializeField] private float glowInTime  = 2f; // 발악 진입 → 빛이 다 오를 때까지
        [SerializeField] private float glowOutTime = 2f; // 사망 → 빛이 꺼질 때까지

        private BossController controller;
        private MaterialPropertyBlock block;
        private Material[] originalMaterials;
        private ParticleSystem embers;
        private float glow;  // 0 → 1
        private bool isOn;   // 빛 머티리얼을 붙였는지
        private bool isIgnited; // [변경] 분노 포효가 밀어내는 순간 켠다 (Ignite). 처음부터 발악 페이즈로 시작했을 때는 페이즈만 보고 켠다
        private bool isStartChecked; // [변경] 나온 첫 프레임에 시작 페이즈를 봤는지 (이후로는 페이즈 값을 보지 않는다)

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
            if (isOn == false && isIgnited == false) return; // 아직 발악 전

            if (isOn == false) TurnOn();

            float deltaTime = WorldClock.Instance.DeltaTime;
            bool isDead = controller.Boss != null && controller.Boss.BaseStat.IsDead;
            if (isDead)
            {
                glow = Mathf.MoveTowards(glow, 0f, deltaTime / glowOutTime);
                if (embers != null && embers.isEmitting) embers.Stop(true, ParticleSystemStopBehavior.StopEmitting); // 남은 불티는 자연스럽게 사라진다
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
        }

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 에셋 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>();
            glowMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/00. 3D Game/Boss/Burn/M_BossRageGlow.mat");
            embersPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<ParticleSystem>("Assets/00. 3D Game/Boss/Burn/FX_BossRageEmbers.prefab");
        }
#endif
    }
}
