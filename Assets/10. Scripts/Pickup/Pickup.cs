using System.Collections.Generic;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (ExpOrb의 공통 로직을 부모로 올림) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 자동 흡수 아이템 종류 (자석이 골라서 끌어당길 때 사용)
    public enum PickupType
    {
        Exp,    // 경험치구
        Heal,   // 회복구
        Magnet, // 자석구
    }

    // 지나가면 자동으로 흡수되는 드랍 아이템의 부모 (풀에서 꺼내 쓴다)
    //  1. 바닥까지 떨어진 뒤 가만히 있다가, 플레이어 획득 반경 안에 들어오면 그 플레이어를 따라간다
    //  2. 점점 빨라지면서 따라가고, 충분히 가까워지면(sqrMagnitude) OnCollect(효과) 후 풀로 돌아간다
    //  3. 자석(구조물 / 자석구)은 AttractAll로 켜져 있는 같은 종류를 한 번에 끌어당긴다
    //  - [변경] 아래 내용은 ExpOrb에 있던 그대로 (경험치를 주던 부분만 OnCollect로 분리)
    public abstract class Pickup : MonoBehaviour, IObjectPoolItem
    {
        // 지금 켜져 있는 아이템 목록 (자석용)
        private static readonly List<Pickup> activePickups = new List<Pickup>();

        [SerializeField] private float startSpeed = 5f;     // 빨려 들어가기 시작할 때 속도
        [SerializeField] private float acceleration = 30f;  // 초당 속도 증가량 (점점 빨라져서 결국 따라잡는다)
        [SerializeField] private float collectHeight = 1f;  // 플레이어 발밑이 아니라 몸통 쪽으로 빨려 들어가게
        [SerializeField] private float fallSpeed = 10f;     // 바닥까지 떨어지는 속도
        private const float CollectDistance = 0.1f;         // 이 거리(sqrMagnitude)보다 가까우면 획득

        public string Key { get; set; }
        public GameObject GameObject => gameObject;

        public abstract PickupType Type { get; } // 새로 추가 : 자식이 정한다

        protected float Value { get; private set; } // [변경] exp → Value (경험치량 / 회복 % 등 자식마다 뜻이 다름)
        private Player target; // 따라가는 플레이어 (null = 바닥에 가만히 있음)
        private float speed;
        private float landY;   // 떨어져서 멈출 높이

        #region UnityMethod

        private void OnEnable()
        {
            activePickups.Add(this);
        }

        private void Update()
        {
            if (WorldClock.Instance.IsPaused) return;

            // 따라가던 플레이어가 죽었거나 사라졌으면 다시 바닥에 둔다
            if (target != null && target.Stat.IsDead) target = null;

            if (target == null)
            {
                Fall(); // 따라가기 전에는 바닥까지 떨어진다
                target = FindPlayerInRange();
                if (target == null) return;
            }

            MoveToTarget();
        }

        private void OnDisable()
        {
            activePickups.Remove(this);
        }

        #endregion

        #region 외부 설정

        #region 초기화

        // 풀에서 꺼낸 직후 호출 (value = 아이템마다 쓰는 값, landY = 떨어져서 멈출 높이)
        public void Init(float value, float landY)
        {
            Value = value;
            this.landY = landY;
            target = null;
            speed = startSpeed;
        }

        #endregion

        #region 자석

        // 자석 : 아직 아무도 안 따라가는 아이템이면 이 플레이어를 따라가게 한다
        public void Attract(Player player)
        {
            if (target == null) target = player;
        }

        // [변경] 자석에서 호출 : 켜져 있는 type 종류 아이템 전부 끌어당기기 (ExpOrb.AttractAll → 종류 지정)
        public static void AttractAll(Player player, PickupType type)
        {
            for (int i = 0; i < activePickups.Count; i++)
            {
                if (activePickups[i].Type != type) continue;
                activePickups[i].Attract(player);
            }
        }

        #endregion

        #region 풀

        public void ReturnToPool()
        {
            // 풀 없이 씬에 직접 놓은 아이템이라면 그냥 끈다
            if (ObjectPoolManager.Instance == null || string.IsNullOrEmpty(Key))
            {
                gameObject.SetActive(false);
                return;
            }

            ObjectPoolManager.Instance.ReturnToPool(this);
        }

        #endregion

        #endregion

        #region 내부 설정

        // 새로 추가 : 획득 효과. 자식이 반드시 재정의
        protected abstract void OnCollect(Player player);

        // landY까지 일정 속도로 떨어지기 (이미 바닥이면 그대로)
        private void Fall()
        {
            Vector3 position = transform.position;
            position.y = Mathf.MoveTowards(position.y, landY, fallSpeed * WorldClock.Instance.DeltaTime);
            transform.position = position;
        }

        // 획득 반경 안에 들어온 플레이어 찾기 (반경은 플레이어마다 다르다)
        private Player FindPlayerInRange()
        {
            for (int i = 0; i < PlayerRegistry.All.Count; i++)
            {
                Player player = PlayerRegistry.All[i];
                if (player.Stat.IsDead) continue;

                float range = player.GetPickupRange();
                float distance = (player.transform.position - transform.position).sqrMagnitude;
                if (distance <= range * range) return player;
            }
            return null;
        }

        private void MoveToTarget()
        {
            float delta = WorldClock.Instance.DeltaTime;
            speed += acceleration * delta;

            Vector3 goal = target.transform.position + Vector3.up * collectHeight;
            transform.position = Vector3.MoveTowards(transform.position, goal, speed * delta);

            if ((goal - transform.position).sqrMagnitude <= CollectDistance)
            {
                OnCollect(target); // [변경] ExpManager.AddExp → OnCollect (자식마다 효과)
                ReturnToPool();
            }
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
