// 몹 피격 연출 : 흰색 깜빡임(공용 HitFlash에 몹 값 설정) + 모델만 움찔 (판정 위치는 그대로)
//  - Enemy.Awake가 없으면 붙인다 (몹 프리팹마다 따로 붙이지 않게). 값을 다르게 줄 몹만 프리팹에 미리 붙인다
using DG.Tweening;
using UnityEngine;

namespace PROJECT3D
{
    public class EnemyHitEffect : MonoBehaviour
    {
        [Header("깜빡임 설정")]
        [SerializeField] private Color  flashColor           = Color.white;      // 깜빡임 색
        [SerializeField] private string flashProperty        = "_EmissionColor"; // 깜빡일 속성 (몹 머티리얼은 발광이 켜져 있음)
        [SerializeField] private string flashTextureProperty = "_EmissionMap";   // 깜빡이는 동안 흰 텍스처로 덮을 속성 (발광 맵이 까만 몹도 온몸이 빛나게)

        [Header("움찔 설정")]
        [SerializeField] private Transform hitModel;               // 움찔할 모델 (비우면 BodyTilt가 붙은 BodyPivot → 없으면 Animator가 붙은 자식. 몹 본체(루트)면 움찔 안 함)
        [SerializeField] private float     flinchDistance = 0.15f; // 뒤로 밀리는 거리 (월드 m. 루트 스케일과 상관없음)
        [SerializeField] private float     flinchDuration = 0.08f; // 밀렸다 돌아오는 전체 시간

        private HitFlash hitFlash;
        private Vector3  hitModelOrigin; // 모델의 원래 localPosition

        #region UnityMethod

        private void Awake()
        {
            // 몸체 = BodyTilt가 붙은 BodyPivot 우선 (지금 몹 프리팹은 Animator가 루트에 있어서 Animator로는 못 찾음)
            if (hitModel == null)
            {
                BodyTilt bodyTilt = GetComponentInChildren<BodyTilt>(true);
                if (bodyTilt != null) hitModel = bodyTilt.transform;
            }
            if (hitModel == null)
            {
                Animator animator = GetComponentInChildren<Animator>();
                if (animator != null) hitModel = animator.transform;
            }
            if (hitModel == transform) hitModel = null; // 본체를 움직이면 판정 위치가 바뀐다 → 움찔 안 함
            if (hitModel != null) hitModelOrigin = hitModel.localPosition;

            // 깜빡임 : 프리팹에 없으면 붙인다
            hitFlash = GetComponent<HitFlash>();
            if (hitFlash == null) hitFlash = gameObject.AddComponent<HitFlash>();
            hitFlash.SetColor(flashColor, flashProperty, flashTextureProperty);
            hitFlash.Init(hitModel != null ? hitModel.gameObject : gameObject);
        }

        #endregion

        #region 외부 설정

        // 맞았을 때 : 깜빡임은 항상, 움찔은 살아 있을 때만 (사망 모션과 겹치지 않게)
        public void Play(Vector3 hitPosition, bool isAlive)
        {
            hitFlash.Play();
            if (isAlive) PlayFlinch(hitPosition);
        }

        // 풀 재사용 : 움찔 중에 풀로 돌아갔어도 모델은 제자리
        public void ResetPose()
        {
            if (hitModel == null) return;
            hitModel.DOKill();
            hitModel.localPosition = hitModelOrigin;
        }

        #endregion

        #region 내부 설정

        // 맞은 쪽 반대로 모델만 짧게 밀렸다가 돌아온다 (본체 위치 · 피격 판정은 그대로)
        private void PlayFlinch(Vector3 hitPosition)
        {
            if (hitModel == null || flinchDistance <= 0f || flinchDuration <= 0f) return;

            Vector3 away = transform.position - hitPosition;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = -transform.forward; // 정중앙에 맞으면 뒤로

            // 월드 거리 → 부모 기준 로컬 (InverseTransformVector는 스케일까지 반영 → 루트 스케일 0.3~0.6이어도 월드 flinchDistance m 그대로)
            Vector3 worldOffset = away.normalized * flinchDistance;
            Vector3 localOffset = hitModel.parent != null ? hitModel.parent.InverseTransformVector(worldOffset) : worldOffset;

            hitModel.DOKill();
            hitModel.localPosition = hitModelOrigin; // 연달아 맞아도 원래 자리 기준
            hitModel.DOLocalMove(hitModelOrigin + localOffset, flinchDuration * 0.5f)
                .SetEase(Ease.OutQuad)
                .SetLoops(2, LoopType.Yoyo); // 갔다가 그대로 돌아온다
        }

        #endregion
    }
}
