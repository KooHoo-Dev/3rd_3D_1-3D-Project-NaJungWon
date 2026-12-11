// ===== 새로 추가 : 파일 전체 (보스 화염구) =====
using DG.Tweening;
using UnityEngine;

namespace PROJECT3D
{
    // 보스 화염구 : 공중에 생겨나서(DoTween) → 착탄 지점에 범위표시가 다 차면 → 그 지점으로 날아가 → 폭발 범위(explodePrefab)
    //  - 보스 화염구 패턴(BossFireballState)이 SpawnHit으로 공중 자리에 만들고, Begin으로 착탄 지점 · 예고 시간을 넘긴다
    //  - [변경] 날아가다 지형 · 장애물(blockMask)에 닿으면 그 자리에서 폭발 (논타겟처럼. 장애물 뒤에 숨으면 막아 준다). 데미지는 폭발 범위가 준다
    //  - 범위표시 = 포격몹과 같은 ArtilleryRangeIndicator (반경 = 폭발 범위 반경)
    public class BossFireballHit : HitUnit
    {
        private enum FireballState
        {
            Warning, // 생겨나서 제자리에 떠 있음 + 착탄 지점 범위표시가 차오름
            Fly,     // 착탄 지점으로 날아감
        }

        [Header("화염구 설정")]
        [SerializeField] private float spawnTime = 0.3f; // 생겨나는 연출 시간 (크기 0 → 원래 크기)
        [SerializeField] private float speed     = 25f;  // 날아가는 속도
        [SerializeField] private LayerMask blockMask = (1 << 10) | (1 << 11); // [변경] 지형 + 장애물 레이어 (적 화염탄 Bullet_EnemyFire와 같은 값). 닿으면 그 자리에서 폭발

        [Header("폭발 / 범위표시")]
        [SerializeField] private HitUnit explodePrefab;                  // 착탄 자리에 만들 폭발 범위 (SummonHit)
        [SerializeField] private ArtilleryRangeIndicator warningSphere; // Prefab/RangeIndicator/ArtilleryRangeIndicator (프리팹 에셋이면 내 자식으로 생성)
        [SerializeField] private BossBurnScar burnScarPrefab;            // 새로 추가 : 폭발 자리에 남길 탄 자국 (Boss/Burn/FX_BossBurnScar. 없으면 생략)

        private FireballState state;
        private Vector3 landPoint;    // 착탄 지점
        private float   warningTime;  // 범위표시가 다 차는 시간
        private float   timer;        // 지금 상태에서 지난 시간
        private bool    isBegun;      // Begin을 받았는지 (받기 전에는 제자리에 떠 있기만)

        public bool IsLaunched => isBegun && state == FireballState.Fly; // 이미 날아가는 중 (패턴이 끊겨도 그대로 떨어진다)

        #region UnityMethod

        protected override void Awake()
        {
            base.Awake();

            if (warningSphere == null) return;
            if (warningSphere.gameObject.scene.IsValid() == false)
                warningSphere = Instantiate(warningSphere, transform);
            warningSphere.SetVisible(false);
        }

        private void Update()
        {
            if (isBegun == false) return;

            float deltaTime = WorldClock.Instance.DeltaTime;
            timer += deltaTime;

            switch (state)
            {
                case FireballState.Warning:
                    ShowWarning(timer / Mathf.Max(warningTime, 0.01f));
                    if (timer >= warningTime)
                    {
                        if (warningSphere != null) warningSphere.SetVisible(false);
                        state = FireballState.Fly;
                        timer = 0f;
                    }
                    break;

                case FireballState.Fly:
                    Vector3 toLand = landPoint - transform.position;
                    float step = speed * deltaTime;
                    if (toLand.magnitude <= step)
                    {
                        Explode(landPoint);
                        return;
                    }

                    // [변경] 이번 프레임에 지나갈 구간에 지형 / 장애물이 있으면 거기서 폭발 (논타겟 NonTargetHit과 같은 방식)
                    if (Physics.Raycast(transform.position, toLand.normalized, out RaycastHit hit, step, blockMask, QueryTriggerInteraction.Ignore))
                    {
                        Explode(hit.point);
                        return;
                    }
                    transform.position += toLand.normalized * step;
                    transform.rotation = Quaternion.LookRotation(toLand); // 진행 방향을 본다 (꼬리 이펙트)
                    break;
            }
        }

        private void OnDisable()
        {
            transform.DOKill(); // 풀로 돌아갈 때 생겨나는 연출이 남아 있으면 끊는다
            if (warningSphere != null) warningSphere.SetVisible(false);
        }

        #endregion

        #region 외부 설정

        public override void Launch(Vector3 from, Vector3 direction, int damage, CombatEntity owner)
        {
            base.Launch(from, direction, damage, owner);
            isBegun = false;
            state = FireballState.Warning;
            timer = 0f;
        }

        // 생겨나는 연출 시작 + 착탄 지점 / 예고 시간 정하기 (SpawnHit 뒤에 부른다)
        //  - 예고 시간은 생겨나는 연출이 끝난 뒤부터가 아니라 지금부터 잰다 (연출 중에도 범위표시가 차오른다)
        public void Begin(Vector3 landPoint, float warningTime)
        {
            this.landPoint = landPoint;
            this.warningTime = warningTime;
            isBegun = true;
            state = FireballState.Warning;
            timer = 0f;

            Vector3 scale = transform.localScale; // 범위 증가가 적용된 크기
            transform.DOKill();
            transform.localScale = Vector3.zero;
            transform.DOScale(scale, spawnTime).SetEase(Ease.OutBack);
            ShowWarning(0f);
        }

        // 아직 안 날아간 화염구 없애기 (패턴이 경직 등으로 끊겼을 때)
        public void Cancel()
        {
            if (gameObject.activeSelf == false) return;
            ReturnToPool();
        }

        #endregion

        #region 내부 설정

        // 착탄 지점에 폭발 범위 반경으로 범위표시 (진행도 0 ~ 1)
        private void ShowWarning(float fill)
        {
            if (warningSphere == null) return;
            float radius = explodePrefab != null ? explodePrefab.HitRadius : currentHitRadius;
            warningSphere.Show(landPoint, radius, fill);
        }

        // [변경] 착탄 : position(착탄 지점 또는 부딪힌 장애물)에 폭발 범위를 바로 터뜨리고(예고 없음, 범위표시는 이미 보여 줬다) 풀로
        private void Explode(Vector3 position)
        {
            transform.position = position;
            HitUnit explosion = SpawnHit(explodePrefab, position, Vector3.forward);
            if (explosion is SummonHit summon) summon.SetDelay(0f);
            if (explodePrefab != null) // [변경] 허공이면 안 태우던 것 → 구 높이(중심 ± 반경) 안 바닥만 태운다 (범위표시가 범위로 치는 곳)
            {
                BossBurnScar scar = BossBurnScar.SpawnCircle(burnScarPrefab, position, explodePrefab.HitRadius); // 새로 추가 : 폭발 범위만큼 바닥이 타오른다
                if (scar != null) scar.LimitHeight(position.y - explodePrefab.HitRadius, position.y + explodePrefab.HitRadius);
            }
            ReturnToPool();
        }

        #endregion
    }
}
