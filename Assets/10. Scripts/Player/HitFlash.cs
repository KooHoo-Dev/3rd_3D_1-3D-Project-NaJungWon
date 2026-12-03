using System.Collections.Generic;
using UnityEngine;

// 피격 시 모델이 빨갛게 물드는 연출
namespace PROJECT3D
{
    // 맞으면 캐릭터 모델 색이 빨갛게 물들었다가 원래대로 돌아온다
    //  - 모델 머티리얼(lilToon)의 메인 색(_Color)을 MaterialPropertyBlock으로만 바꾼다
    //    → 머티리얼 에셋 / 원래 셰이더는 건드리지 않음 (lilToon 외형 그대로)
    //  - 머티리얼이 여러 개인 렌더러도 머티리얼 칸마다 따로 원래 색 → 빨강으로 섞는다
    //  - Player.Init에서 모델을 만든 뒤 Init(모델)로 렌더러를 모아 두고, 맞을 때마다 Play
    //  - [변경] 몹도 같이 쓴다 : 몹은 Enemy.Awake가 SetColor(흰색, _EmissionColor)로 바꾼 뒤 Init (몹 머티리얼은 발광이 켜져 있고 검정)
    //           플레이어는 인스펙터 값 그대로 (_Color + 빨강. lilToon은 발광이 꺼져 있다)
    //  - [변경] 몹은 발광 맵(_EmissionMap)도 깜빡이는 동안 흰색으로 덮는다 (맵이 까만 부분은 색을 바꿔도 안 빛나서)
    public class HitFlash : MonoBehaviour
    {
        [Header("피격 연출 설정")]
        [SerializeField] private Color  hitColor      = new Color(1f, 0.15f, 0.15f, 1f); // 물드는 색
        [SerializeField] private float  flashTime     = 0.25f;                           // 빨강 → 원래 색으로 돌아오는 시간(초, 게임 시간)
        [SerializeField] private string colorProperty = "_Color";                        // 바꿀 색 속성 (lilToon 메인 색. URP Lit이면 _BaseColor)

        // 내부 설정
        private readonly List<Renderer> renderers      = new List<Renderer>(); // 모델의 렌더러들
        private readonly List<Color[]>  originalColors = new List<Color[]>();  // 렌더러마다 머티리얼 칸별 원래 색
        private MaterialPropertyBlock   block;                                 // 색을 덮어쓸 블록 (머티리얼을 복사하지 않게)
        private int                     colorId;                               // colorProperty 해시
        private float                   remainTime;                            // 남은 연출 시간 (0이면 연출 없음)
        private string                  textureProperty;                       // 새로 추가 : 깜빡이는 동안 흰 텍스처로 덮을 속성 (비우면 안 덮음)
        private int                     textureId = -1;                        // 새로 추가 : textureProperty 해시 (-1이면 안 덮음)

        #region UnityMethod

        private void Update()
        {
            if (remainTime <= 0f) return;
            if (WorldClock.Instance.IsPaused) return; // 일시정지 중에는 색도 멈춤

            remainTime -= WorldClock.Instance.DeltaTime;
            if (remainTime <= 0f)
            {
                ClearColor();
                return;
            }

            ApplyColor(remainTime / flashTime); // 1(빨강) → 0(원래 색)
        }

        // 새로 추가 : 깜빡이는 중에 꺼지면(몹이 풀로 돌아가면) 다시 나왔을 때 색이 남아 있지 않게
        private void OnDisable()
        {
            if (remainTime > 0f) ClearColor();
        }

        #endregion

        #region 외부 설정

        // 새로 추가 : 색 / 속성을 코드에서 정한다 (Init 전에 부른다. 몹 프리팹마다 인스펙터를 고치지 않게)
        // [변경] texture : 발광처럼 "텍스처 × 색"인 속성이면 텍스처 속성 이름을 넣는다 (예 : _EmissionMap)
        //        → 깜빡이는 동안 그 텍스처를 흰색으로 덮고, 색은 검정 → hitColor로 섞는다 (발광 맵이 까맣거나 원래 발광이 밝아도 온몸이 같은 세기로 빛남)
        public void SetColor(Color color, string property, string texture = null)
        {
            hitColor = color;
            colorProperty = property;
            textureProperty = texture; // 새로 추가
        }

        // 모델 아래의 렌더러와 원래 색을 모아 둔다 (모델을 만든 뒤 한 번)
        public void Init(GameObject model)
        {
            block = new MaterialPropertyBlock();
            colorId = Shader.PropertyToID(colorProperty);
            textureId = string.IsNullOrEmpty(textureProperty) ? -1 : Shader.PropertyToID(textureProperty); // 새로 추가
            renderers.Clear();
            originalColors.Clear();

            Renderer[] found = model.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < found.Length; i++)
            {
                // 모델 몸통만 (파티클 / 트레일 등은 제외)
                if (found[i] is SkinnedMeshRenderer == false && found[i] is MeshRenderer == false) continue;

                Material[] materials = found[i].sharedMaterials;
                Color[] colors = new Color[materials.Length];
                for (int j = 0; j < materials.Length; j++)
                {
                    bool hasColor = materials[j] != null && materials[j].HasProperty(colorId);
                    colors[j] = hasColor ? materials[j].GetColor(colorId) : Color.white;
                    if (textureId != -1) colors[j] = Color.black; // [변경] 텍스처를 흰색으로 덮으면 원래 색이 온몸에 퍼지므로 검정에서 시작
                }

                renderers.Add(found[i]);
                originalColors.Add(colors);
            }
        }

        // 맞았을 때 : 처음부터 다시 빨갛게
        public void Play()
        {
            if (renderers.Count == 0) return;

            remainTime = flashTime;
            ApplyColor(1f);
        }

        #endregion

        #region 내부 설정

        // amount 1 = hitColor, 0 = 원래 색
        private void ApplyColor(float amount)
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] == null) continue;

                Color[] colors = originalColors[i];
                for (int j = 0; j < colors.Length; j++)
                {
                    renderers[i].GetPropertyBlock(block, j);
                    block.SetColor(colorId, Color.Lerp(colors[j], hitColor, amount));
                    if (textureId != -1) block.SetTexture(textureId, Texture2D.whiteTexture); // 새로 추가 : 발광 맵을 흰색으로 (끝나면 ClearColor가 블록째 떼서 원래 맵으로)
                    renderers[i].SetPropertyBlock(block, j);
                }
            }
        }

        // 연출 끝 : 머티리얼 원래 값으로
        // [변경] 빈 블록을 넣던 것 → null (블록 자체를 떼어야 SRP Batcher 묶음으로 돌아간다. 빈 블록도 "블록 있음"으로 친다)
        private void ClearColor()
        {
            remainTime = 0f;
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] == null) continue;

                for (int j = 0; j < originalColors[i].Length; j++)
                {
                    renderers[i].SetPropertyBlock(null, j);
                }
            }
        }

        #endregion
    }
}