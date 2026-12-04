using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PROJECT3D
{
    // 카메라와 플레이어 사이를 가리면 디더로 반투명해지는 맵 오브젝트 (Obstacle 레이어 holder에 붙인다)
    //  - CameraOccluder가 매 프레임 SetOccluded로 가림 여부를 알려 주고, 여기서 _OccluderFade를 부드럽게 올리고 내린다
    //  - EnvLit 셰이더 렌더러 : MaterialPropertyBlock으로 _OccluderFade (머티리얼 에셋은 그대로)
    //    완전히 보이게 돌아오면 블록을 떼서(null) SRP Batcher 묶음으로 돌아간다 (HitFlash와 같은 방식)
    //  - 아직 EnvLit으로 못 바꾼 렌더러(풀 · 빌보드 · TFF 셰이더 등, C5에서 통일) : 디더가 안 되므로
    //    많이 투명해지면 그림자만 남기고 숨긴다 → 가린 오브젝트의 일부만 남아 있지 않게
    //  - 그림자는 항상 남는다 (EnvLit은 ShadowCaster를 디더하지 않음)
    public class FadeTarget : MonoBehaviour
    {
        // [변경] 디더(_OccluderFade)를 지원하는 셰이더 : EnvLit + 지형(WorldTerrain. 절벽이 Obstacle로 쓴다)
        private static readonly string[] DitherShaderNames = { "PROJECT3D/EnvLit", "PROJECT3D/WorldTerrain", "PROJECT3D/EnvToonOutline", "PROJECT3D/EnvToonVegetation" }; // [변경] TFF 나무 · 잎 디더 복사본 추가
        private static readonly int FadeId = Shader.PropertyToID("_OccluderFade");

        [Header("투명 설정")]
        [SerializeField] private float maxFade   = 0.7f; // 가렸을 때 사라지는 정도 (0 = 그대로, 1 = 다 사라짐. 조금 남겨야 무엇이 가렸는지 보인다)
        [SerializeField] private float fadeSpeed = 4f;   // 1초에 바뀌는 양 (실제 시간. 일시정지 · 히트스톱 중에도 움직임)

        // 내부 설정
        private readonly List<Renderer> envRenderers   = new List<Renderer>(); // EnvLit 렌더러 (디더)
        private readonly List<Renderer> otherRenderers = new List<Renderer>(); // 다른 셰이더 렌더러 (숨기기)
        private ShadowCastingMode[]     otherShadowModes;                      // 다른 셰이더 렌더러의 원래 그림자 설정
        private MaterialPropertyBlock   block;
        private float                   currentFade; // 지금 값
        private float                   targetFade;  // 목표 값
        private bool                    otherHidden; // 다른 셰이더 렌더러를 숨겼는지

        #region UnityMethod

        // 자식 렌더러를 셰이더별로 나눠 기억해 둔다
        private void Awake()
        {
            block = new MaterialPropertyBlock();

            Renderer[] found = GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < found.Length; i++)
            {
                // 모델만 (파티클 / 트레일 등은 제외)
                if (found[i] is MeshRenderer == false && found[i] is SkinnedMeshRenderer == false) continue;

                if (IsEnvRenderer(found[i])) envRenderers.Add(found[i]);
                else otherRenderers.Add(found[i]);
            }

            otherShadowModes = new ShadowCastingMode[otherRenderers.Count];
            for (int i = 0; i < otherRenderers.Count; i++) otherShadowModes[i] = otherRenderers[i].shadowCastingMode;

            enabled = false; // 값이 바뀌는 동안만 Update
        }

        // 목표 값까지 부드럽게
        private void Update()
        {
            currentFade = Mathf.MoveTowards(currentFade, targetFade, fadeSpeed * Time.unscaledDeltaTime);
            ApplyFade();

            if (Mathf.Approximately(currentFade, targetFade)) enabled = false; // 다 바뀌면 Update 멈춤
        }

        #endregion

        #region 외부 설정

        // 가렸으면 true (CameraOccluder가 부른다. 같은 값이면 아무것도 안 함)
        public void SetOccluded(bool occluded)
        {
            float target = occluded ? maxFade : 0f;
            if (Mathf.Approximately(targetFade, target)) return;

            targetFade = target;
            enabled = true;
        }

        #endregion

        #region 내부 설정

        // 렌더러의 머티리얼이 전부 디더 셰이더인지 (하나라도 아니면 디더가 안 되는 칸이 생긴다)
        private static bool IsEnvRenderer(Renderer renderer)
        {
            Material[] materials = renderer.sharedMaterials;
            if (materials.Length == 0) return false;

            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] == null || materials[i].shader == null) return false;
                if (System.Array.IndexOf(DitherShaderNames, materials[i].shader.name) == -1) return false; // [변경] EnvLit만 → 디더 셰이더 목록
            }
            return true;
        }

        private void ApplyFade()
        {
            // 1. EnvLit : 디더 값. 0이면 블록을 떼서 원래대로 (SRP Batcher 복귀)
            for (int i = 0; i < envRenderers.Count; i++)
            {
                if (envRenderers[i] == null) continue;

                if (currentFade <= 0f)
                {
                    envRenderers[i].SetPropertyBlock(null);
                    continue;
                }

                envRenderers[i].GetPropertyBlock(block);
                block.SetFloat(FadeId, currentFade);
                envRenderers[i].SetPropertyBlock(block);
            }

            // 2. 다른 셰이더 : 절반 넘게 투명해지면 그림자만 남기고 숨긴다
            bool hide = currentFade >= maxFade * 0.5f && currentFade > 0f;
            if (hide == otherHidden) return;

            otherHidden = hide;
            for (int i = 0; i < otherRenderers.Count; i++)
            {
                if (otherRenderers[i] == null) continue;

                // 원래 그림자가 없던 것은 그림자만 남기면 없던 그림자가 생기므로 통째로 숨긴다
                if (otherShadowModes[i] == ShadowCastingMode.Off) otherRenderers[i].forceRenderingOff = hide;
                else otherRenderers[i].shadowCastingMode = hide ? ShadowCastingMode.ShadowsOnly : otherShadowModes[i];
            }
        }

        #endregion
    }
}
