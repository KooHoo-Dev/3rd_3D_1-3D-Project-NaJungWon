// ===== 새로 추가 : 파일 전체 (발악 용암 분출) =====
using UnityEngine;

namespace PROJECT3D
{
    // 발악 용암 분출 : 발악 페이즈 동안 패턴과 상관없이 보스 주변 랜덤 자리에 계속 용암 폭발을 일으킨다
    //  - 패턴(상태)이 아니라 따로 도는 컴포넌트 → 다른 패턴을 쓰는 중에도 계속 터진다
    //  - 폭발 : Hit_BossLavaExplode (범위표시가 차면 폭발 데미지 한 번) → 그 자리에 Hit_BossLavaPool (용암 장판, 지속 데미지 후 사라짐)
    //  - 보스(BossController가 있는 오브젝트)에 붙인다
    [RequireComponent(typeof(BossController))]
    public class BossRageEruption : MonoBehaviour
    {
        [Header("분출 간격 · 자리")]
        [SerializeField] private float interval    = 1.5f; // 폭발 사이 간격 (게임 시간 초)
        [SerializeField] private float minRadius   = 6f;   // 보스 중심에서 이 거리 ~ maxRadius 사이 랜덤
        [SerializeField] private float maxRadius   = 20f;
        [SerializeField] [Range(0f, 1f)] private float targetRate = 0.3f; // 이 확률로 대상 근처를 노린다
        [SerializeField] private float targetSpread = 3f;   // 대상 근처를 노릴 때 흩어지는 거리
        [SerializeField] private float groundOffset = 0.05f; // 바닥에서 살짝 띄우기 (범위표시 · 장판이 바닥에 묻히지 않게)

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit explodePrefab;    // Hit_BossLavaExplode (장판은 이 프리팹의 '이어서 만들기'에 연결돼 있다)
        [SerializeField] private float   damageRate = 1f;  // 표의 Damage × 이 값 (장판 틱 데미지는 폭발 데미지 × 장판 배율)

        private BossController controller;
        private float timer;

        private void Awake()
        {
            controller = GetComponent<BossController>();
        }

        private void OnEnable()
        {
            timer = 0f; // 풀 재사용 시 처음부터
        }

        private void Update()
        {
            if (controller.Phase != BossPhase.Rage) { timer = 0f; return; }
            if (controller.Boss != null && controller.Boss.BaseStat.IsDead) return;

            timer += WorldClock.Instance.DeltaTime;
            if (timer < interval) return;
            timer -= interval;

            Erupt();
        }

        // 랜덤 자리 하나에 용암 폭발
        private void Erupt()
        {
            Vector3 point;
            CombatEntity target = controller.Target;
            if (target != null && Random.value < targetRate)
            {
                Vector2 spread = Random.insideUnitCircle * targetSpread;
                point = target.transform.position + new Vector3(spread.x, 0f, spread.y);
            }
            else
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                float distance = Random.Range(minRadius, maxRadius);
                point = transform.position + new Vector3(direction.x, 0f, direction.y) * distance;
            }

            point.y = controller.GetStandHeight(point) + groundOffset; // 그 칸의 밟는 높이 (맵 밖이면 보스 높이 그대로)
            controller.SpawnHit(explodePrefab, point, Vector3.forward, damageRate);
        }

#if UNITY_EDITOR
        // 컴포넌트를 붙이는 순간 폭발 프리팹 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            explodePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossLavaExplode.prefab");
        }
#endif
    }
}
