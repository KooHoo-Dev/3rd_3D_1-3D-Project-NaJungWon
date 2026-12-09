// ===== 새로 추가 : 파일 전체 (보스 테스트 씬 준비) =====
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 테스트 씬(Test)에서 보스를 바로 돌려 보기 위한 준비 (실제 게임은 GameManager · WaveManager가 한다)
    //  1. 씬에 MapGrid가 있으면 맵 굽기 → FlowFieldManager가 있으면 흐름장 준비 + 플레이어 등록
    //     (둘 다 없으면 건너뛴다. 보스는 맵이 없으면 막힘 없이 직선으로 움직인다)
    //  2. 보스에 표 데이터 대신 인스펙터 수치를 넣는다 (Enemy.Init. 안 하면 Ready가 false라 보스가 아무것도 안 한다)
    public class BossTester : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private Boss      boss;         // 씬에 놓인 보스
        [SerializeField] private Transform flowTarget;   // 흐름장이 향할 대상 (보통 테스트 플레이어)

        [Header("보스 수치 (enemies.tsv 대신)")]
        [SerializeField] private int   maxHp       = 5000;
        [SerializeField] private int   damage      = 30;
        [SerializeField] private float attackSpeed = 1f;
        [SerializeField] private int   armor       = 0;
        [SerializeField] [Range(0f, 1f)] private float resist = 1f; // 밀림 정도

        private void Start()
        {
            SetupAsync(destroyCancellationToken).Forget();
        }

        private async UniTaskVoid SetupAsync(CancellationToken token)
        {
            // 1. 맵 굽기 + 흐름장 (GameManager.BootAsync 2 ~ 3, 5번과 같은 순서)
            MapGrid map = MapGrid.Instance;
            if (map != null)
            {
                await map.BakeAllAsync(token);
                Debug.Log("[BossTester] 맵 굽기 완료");

                FlowFieldManager flow = FlowFieldManager.Instance;
                if (flow != null)
                {
                    flow.Init(map);
                    if (flowTarget != null) flow.AddPlayer(flowTarget);
                    Debug.Log("[BossTester] 흐름장 준비 완료");
                }
            }
            else
            {
                Debug.Log("[BossTester] 씬에 MapGrid가 없어 맵 없이 진행 (보스는 막힘 없이 직선 이동)");
            }

            // 2. 보스 데이터 넣기
            if (boss == null)
            {
                Debug.LogWarning("[BossTester] boss가 비어 있습니다");
                return;
            }

            EnemyDef def = new EnemyDef
            {
                ID          = 30,
                Name        = "TestBoss",
                EnemyGrade  = EnemyGrade.Boss,
                MaxHp       = maxHp,
                Damage      = damage,
                AttackSpeed = attackSpeed,
                Armor       = armor,
                Resist      = resist,
            };
            boss.Init(def, 1f, 1f);
            Debug.Log("[BossTester] 보스 준비 완료");
        }
    }
}
