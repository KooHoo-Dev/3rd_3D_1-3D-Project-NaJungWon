using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace PROJECT3D
{
    public class EnemyStat : BaseStat
    {
        
    }
    
    // 몹 본체 : 스탯(표), 체력, 피격/사망 처리, 풀 귀환.
    // 이동 - EnemyControllerBase 자식, 공격 - EnemyAttack 자식, 사망 효과 - EnemyDeath 자식이 실행
    public class Enemy : CombatEntity, IObjectPoolItem
    {
        // BaseStat을 Player/Enemy를 나누는게 좋을듯?
        public EnemyStat Stat { get; set; } = new EnemyStat();

        public StatClass Unit => Stat.unitStat;
        public override BaseStat BaseStat => Stat;

        private EnemyDef enemyDef;
        public float Resist { get; private set; } // [변경] public 필드 resist → 읽기 전용 속성 (밀림 저항 0~1. 1 = 안 밀림, 보스)

        [Header("연출")]
        [SerializeField] private ParticleEffect deathParticle; // 몹 공통 사망 연출 (없으면 생략)

        private EnemyHitEffect hitEffect; // [변경] 피격 연출 (흰색 깜빡임 + 모델 움찔) → EnemyHitEffect로 분리

        [Header("무기상자 (중간보스만) 설정")]
        [SerializeField] private GameObject weaponChestMarker;        // 왕관 / 오라 등 표시
        [SerializeField] private float weaponChestHpMultiplier = 1.5f; // 무기상자를 가진 개체의 체력 배율
        public bool HasWeaponChest { get; private set; }               // 죽으면 무기상자를 떨어뜨린다 (DropManager가 확인)

        // 새로 추가
        [Header("상태이상 설정")]
        [SerializeField] private float bossStatusDurationRate = 0.5f; // 보스 · 중간보스가 둔화 / 속박 / 기절에 걸리는 시간 배율

        public EnemyControllerBase Controller { get; private set; }
        public bool Ready => enemyDef != null;
        public EnemyDef Def => enemyDef; // 새로 추가 : 드랍 표에서 몹 ID 확인용
        public Vector2Int RegistryCell { get; set; } // EnemyRegistry가 쓰는 '지금 들어 있는 칸' (Spartial Grid용)

        // 풀이 넣어 주는 값 (프리팹 이름)
        public string Key { get; set; }

        private EnemyDeath[] deathEffects; // 죽을 때 실행할 효과들

        public static event Action<Enemy> OnAnyDied; //킬카운트, 경험치 구슬 소환용
        public int Exp;
        public int Gold;

        #region UnityMethod

        public void Awake()
        {
            Controller = GetComponent<EnemyControllerBase>();
            deathEffects = GetComponents<EnemyDeath>(); // 여러 개면 전부 가져옴
            // [변경] 피격 연출 : 프리팹에 없으면 붙인다 (몹 프리팹마다 따로 붙이지 않게)
            hitEffect = GetComponent<EnemyHitEffect>();
            if (hitEffect == null) hitEffect = gameObject.AddComponent<EnemyHitEffect>();
        }

        #endregion

        #region 외부 설정

        #region 초기화

        public void Init(EnemyDef def, float hpRate, float damageRate)
        {
            Unit.MaxHp = Mathf.RoundToInt(def.MaxHp * hpRate);
            Unit.Damage = Mathf.RoundToInt(def.Damage * damageRate);
            Unit.AttackSpeed = def.AttackSpeed;
            Unit.Speed = def.Speed;
            Unit.Defense = def.Armor;
            Resist = Mathf.Clamp01(def.Resist); // [변경] resist → Resist
            Exp = def.Exp;
            Gold = def.Gold;
            Stat.ResetToFull();

            enemyDef = def;
            ClearWeaponChest(); // 새로 추가 : 풀 재사용 시 지난번 표시가 남지 않게

            // 새로 추가 : 상태이상 초기화 + 보스 · 중간보스는 걸리는 시간 감소
            Status.Clear();
            Push.Stop(); // 새로 추가 : 밀리던 중에 풀로 돌아갔어도 다시 나올 때는 멈춘 상태
            bool isBossGrade = def.EnemyGrade == EnemyGrade.MiniBoss || def.EnemyGrade == EnemyGrade.Boss;
            Status.DurationRate = isBossGrade ? bossStatusDurationRate : 1f;

            hitEffect.ResetPose(); // [변경] 움찔 중에 풀로 돌아갔어도 모델은 제자리
        }

        // 무기상자를 가진 개체로 지정 (Init 다음에 불러야 체력 배율이 덮어써지지 않는다)
        // 추가 효과는 여기 한 곳에만 둔다 (체력 배율, 표시)
        public void SetWeaponChest()
        {
            if (HasWeaponChest) return;
            HasWeaponChest = true;

            Unit.MaxHp = Mathf.RoundToInt(Unit.MaxHp * weaponChestHpMultiplier);
            Stat.ResetToFull();
            if (weaponChestMarker != null) weaponChestMarker.SetActive(true);
        }

        // 체력은 Init이 표에서 다시 계산하므로 표시만 끈다
        private void ClearWeaponChest()
        {
            HasWeaponChest = false;
            if (weaponChestMarker != null) weaponChestMarker.SetActive(false);
        }

        #endregion

        #region 피격

        public override void TakeDamage(CombatEvent combatEvent)
        {
            if (Stat.IsDead) return; // 이미 죽었으면 무시
            //Debug.Log($"[Enemy]: {combatEvent.Receiver.GameObject.name}가 {combatEvent.Sender.GameObject.name}에게 {combatEvent.Damage}를 입음!");
            int damage = CalculateFinalDamage(combatEvent.Damage); // 받는 쪽 보정 // [변경] 방어력 공식 (CombatEntity)
            damage = LimitDamage(damage); // 새로 추가 : 보스 체력 잠금 (일반 몹은 그대로)
            combatEvent.FinalDamage = damage; // 새로 추가 : 데미지 숫자가 실제 피해를 보여 주게
            bool isDead = Stat.ApplyDamage(damage); // [변경]
            hitEffect.Play(combatEvent.HitPosition, isDead == false); // [변경] 깜빡임은 항상, 움찔은 살아 있을 때만
            if (isDead) Die(combatEvent.Sender as Player); // [변경]
        }

        public override void TakeHeal(HealEvent healEvent)
        {

        }

        // 새로 추가 : 이번에 실제로 깎을 데미지를 자식이 줄일 수 있게 (보스 : 페이즈 경계에서 체력 멈추기)
        protected virtual int LimitDamage(int damage) => damage;

        // 새로 추가 : 몹은 수평으로만 밀린다 (위로 날지 않음). 저항만큼 거리 감소 (Resist 1 = 안 밀림)
        //  시간은 그대로 두고 거리만 줄인다 → 저항이 높을수록 천천히 조금 밀린다
        public override void Knockback(Vector3 direction, float distance, float duration, float upSpeed)
        {
            if (Stat.IsDead) return;
            if (Controller != null && Controller.IsUnstoppable) return; // 새로 추가 : 돌진 중 등은 넉백 무시
            float pushDistance = distance * (1f - Resist);
            if (pushDistance <= 0.01f) return;
            Push.Start(direction, pushDistance, duration);
        }

        #endregion

        #region 풀

        public void ReturnToPool()
        {
            // 풀에서 꺼낸 몹이 아니면(Instantiate로 만든 몹) 그냥 끈다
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

        // 사망 처리
        // [변경] private → protected virtual (보스는 사망 모션이 끝난 뒤에 풀로 돌아간다)
        protected virtual void Die(Player killer)
        {
            GiveDeathResult(killer); // [변경] 아래 내용을 함수로 분리 (보스도 같이 쓴다)

            Controller.StartDead();
            ReturnToPool();
        }

        // 새로 추가 : 사망 연출 · 사망 효과 · 킬 / 골드 · 사망 알림 (Die에 있던 내용 그대로)
        protected void GiveDeathResult(Player killer)
        {
            if (deathParticle != null) ObjectPoolManager.PlayEffect(deathParticle, transform.position);
            foreach (EnemyDeath effect in deathEffects) effect.Apply();

            // 막타 친 플레이어에게 킬 / 골드
            killer.AddKill();
            killer.AddGold(Gold);
            OnAnyDied?.Invoke(this); // 풀로 돌아가기 전에 알린다 (경험치 구슬 소환)
        }

        #endregion
    }
}