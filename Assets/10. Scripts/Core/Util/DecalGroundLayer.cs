using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PROJECT3D
{
    // 범위표시(RangeIndicator 셰이더 / Decal)를 어느 물체에 그릴지 정하기 위해 렌더러의 Rendering Layer를 맞춘다
    //  규칙 : 렌더러의 Rendering Layer = Default(0번, 조명용) + 자기 GameObject 레이어와 같은 번호
    //      예) Ground 레이어(10) 바닥 → Rendering Layer 0번 + 10번
    //  → 범위표시(RangeIndicator)의 그릴 레이어(LayerMask)를 GameObject 레이어로 고르면 그 레이어 물체에만 그려진다
    //      기본은 Ground만. 다른 데도 그리고 싶으면 범위표시 프리팹 Inspector의 그릴 레이어(drawLayers)에 레이어를 추가하면 된다
    //  외부 모델(FreeDragons 등) 프리팹은 Rendering Layer가 Everything이라, 이 규칙으로 덮어써야 다른 몹 범위표시가 몸에 안 칠해진다
    //  적용 시점
    //      1. 프리팹 : 임포트될 때 자동 (아래 Postprocessor). 풀에서 나중에 생기는 몹도 이미 맞춰진 상태로 나온다
    //      2. 씬     : 맵 굽기 시작 때 한 번 (MapGrid.BakeAllAsync → Apply). 씬에 직접 놓인 바닥 / 오브젝트용
    //  주의 : 실행 중에 gameObject.layer를 바꾸면 Rendering Layer는 자동으로 안 따라간다 (Apply(renderer)로 다시 맞춘다)
    //        Project Settings > Tags and Layers > Rendering Layers 이름이 GameObject 레이어와 같은 순서로 있어야 한다
    //        (정의된 개수만큼만 비트가 쓰이므로, 쓰는 레이어 번호까지는 이름이 있어야 함)
    public static class DecalGroundLayer
    {
        private const uint DefaultBit = 1u; // Rendering Layer 0번 (조명 / 그림자 기본값. 항상 유지)

        #region 외부 설정

        // 지금 씬에 있는 렌더러를 전부 맞춘다 (맵이 다 생긴 뒤 한 번)
        public static void Apply()
        {
            Renderer[] renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Apply(renderers[i]);
            }
        }

        // 렌더러 하나를 자기 GameObject 레이어에 맞춘다
        public static void Apply(Renderer renderer)
        {
            renderer.renderingLayerMask = DefaultBit | (1u << renderer.gameObject.layer);
        }

        #endregion

#if UNITY_EDITOR
        // 프리팹 임포트 후처리 : 모든 프리팹의 렌더러를 위 규칙으로 맞춘다
        //  - 원본 프리팹 파일은 그대로 두고 임포트 결과(게임 / 빌드에서 쓰는 것)만 바뀐다
        //    → 프리팹 Inspector에는 원래 값(Everything 등)으로 보일 수 있지만 실제 실행에서는 맞춰진 값이 쓰인다
        //  - 규칙을 바꾸면 GetVersion 숫자를 올린다 (모든 프리팹이 다시 임포트되어 적용된다)
        internal class Postprocessor : AssetPostprocessor
        {
            public override uint GetVersion() => 2;

            private void OnPostprocessPrefab(GameObject root)
            {
                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Apply(renderers[i]);
                }
            }
        }
#endif
    }
}
