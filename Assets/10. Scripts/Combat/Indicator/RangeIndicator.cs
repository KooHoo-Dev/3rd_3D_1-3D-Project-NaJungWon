using UnityEngine;

namespace PROJECT3D
{
    // 범위표시 공통 (돌진 / 포격)
    //  - 상자(Cube) + 범위표시 셰이더(박스 투영). 상자를 범위에 맞춰 놓으면 그 안의 지형 표면에 그려진다
    //  - 그릴 레이어(drawLayers)에 있는 물체에만 그린다. 기본 Ground, 다른 데도 그리려면 레이어를 추가
    //    (렌더러 Rendering Layer = GameObject 레이어 번호로 맞춰 두는 규칙 : DecalGroundLayer)
    //  - 머티리얼은 오브젝트마다 복사 (여러 개가 동시에 떠도 진행도가 따로)
    [RequireComponent(typeof(MeshRenderer))]
    public abstract class RangeIndicator : MonoBehaviour
    {
        [Header("그릴 레이어")]
        [SerializeField] private LayerMask drawLayers = 1 << 10; // 10 = Ground

        protected static readonly int FillId      = Shader.PropertyToID("_Fill");
        protected static readonly int LayerMaskId = Shader.PropertyToID("_LayerMask");

        protected Material Material { get; private set; }

        #region UnityMethod

        protected virtual void Awake()
        {
            Material = GetComponent<MeshRenderer>().material; // 인스턴스 복사
            Material.SetInteger(LayerMaskId, drawLayers.value);
        }

        protected virtual void OnDestroy()
        {
            if (Material != null) Destroy(Material);
        }

        // 컴포넌트를 새로 붙이면 기본값 Ground
        private void Reset()
        {
            drawLayers = LayerMask.GetMask("Ground");
        }

        #endregion

        #region 외부 설정

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
        }

        #endregion

        #region 내부 설정

        // 부모 크기를 되돌려 월드 크기를 맞춘다 (부모는 균일 크기 / Y축 회전만 있다고 본다)
        protected void SetWorldScale(Vector3 worldScale)
        {
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(worldScale.x / Mathf.Max(parentScale.x, 0.0001f),
                worldScale.y / Mathf.Max(parentScale.y, 0.0001f),
                worldScale.z / Mathf.Max(parentScale.z, 0.0001f));
        }

        #endregion
    }
}
