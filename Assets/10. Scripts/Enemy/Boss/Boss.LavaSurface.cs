// ===== 새로 추가 : 파일 전체 (용암 장판 표면 : 바닥 투영 상자의 나타남 · 사라짐) =====
using UnityEngine;

namespace PROJECT3D
{
    // 용암 장판(Hit_BossLavaPool)의 자식 LavaSurface에 붙는다
    //  - 예전에는 눕힌 파티클 한 장이라 울퉁불퉁한 바닥에서 허공에 떴다 → 장판을 감싸는 상자(Cube) + 박스 투영 셰이더(BossLavaPool)
    //  - 켜질 때마다 : 무늬가 장판마다 다르게 무작위로 돌리고, lifeTime 동안 빨리 나타났다 → 유지 → 식으며 사라진다 (_Alpha)
    public class BossLavaSurface : MonoBehaviour
    {
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

        [SerializeField] private Renderer surfaceRenderer; // 이 오브젝트의 MeshRenderer (Cube)
        [SerializeField] private float lifeTime    = 6f;    // 장판 전체 시간 (SummonHit lifeTime과 같게)
        [SerializeField] private float fadeInTime  = 0.25f;
        [SerializeField] private float fadeOutTime = 1.2f;  // 끝나기 전 이 시간 동안 식으며 사라진다

        private MaterialPropertyBlock block;
        private float timer;

        private void OnEnable()
        {
            timer = 0f;
            transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            SetAlpha(0f);
        }

        private void Update()
        {
            timer += WorldClock.Instance.DeltaTime;
            float fadeIn = Mathf.Clamp01(timer / Mathf.Max(fadeInTime, 0.01f));
            float fadeOut = Mathf.Clamp01((lifeTime - timer) / Mathf.Max(fadeOutTime, 0.01f));
            SetAlpha(Mathf.Min(fadeIn, fadeOut));
        }

        private void SetAlpha(float alpha)
        {
            if (surfaceRenderer == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            surfaceRenderer.GetPropertyBlock(block);
            block.SetFloat(AlphaId, alpha);
            surfaceRenderer.SetPropertyBlock(block);
        }
    }
}
