using System;
using System.Collections.Generic;
using DG.Tweening; // 새로 추가 : 피격 움찔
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

        // 새로 추가 : 피격 연출 (흰색 깜빡임 + 모델만 움찔. 판정 위치는 그대로)
        [Header("피격 연출 설정")]
        [SerializeField] private Transform hitModel;                     // 움찔할 모델 (비우면 Animator가 붙은 자식. 몹 본체(루트)면 움찔 안 함)
        [SerializeField] private Color flashColor = Color.white;         // 깜빡임 색
        [SerializeField] private string flashProperty = "_EmissionColor"; // 깜빡일 속성 (몹 머티리얼은 발광이 켜져 있고 검정)
        [SerializeField] private float flinchDistance = 0.15f;          // 뒤로 밀리는 거리
        [SerializeField] private float flinchDuration = 0.08f;          // 밀렸다 돌아오는 전체 시간
        private HitFlash hitFlash;
        private Vector3 hitModelOrigin; // 모델의 원래 localPosition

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
            SetupHitEffect(); // 새로 추가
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

            // 새로 추가 : 움찔 중에 풀로 돌아갔어도 모델은 제자리
            if (hitModel != null)
            {
                hitModel.DOKill();
                hitModel.localPosition = hitModelOrigin;
            }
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
            combatEvent.FinalDamage = damage; // 새로 추가 : 데미지 숫자가 실제 피해를 보여 주게
            if (hitFlash != null) hitFlash.Play(); // 새로 추가 : 흰색 깜빡임
            if (Stat.ApplyDamage(damage)) Die(combatEvent.Sender as Player);
            else PlayFlinch(combatEvent.HitPosition); // 새로 추가 : 살아 있을 때만 움찔 (사망 모션과 겹치지 않게)
        }

        // ===== 새로 추가 : 피격 연출 =====

        // 깜빡임 준비 + 움찔할 모델 찾기 (Awake 한 번)
        private void SetupHitEffect()
        {
            if (hitModel == null)
            {
                Animator animator = GetComponentInChildren<Animator>();
                if (animator != null) hitModel = animator.transform;
            }
            if (hitModel == transform) hitModel = null; // 본체를 움직이면 판정 위치가 바뀐다 → 움찔 안 함
            if (hitModel != null) hitModelOrigin = hitModel.localPosition;

            // 깜빡임 : 프리팹에 없으면 붙인다 (몹 프리팹마다 따로 설정하지 않게)
            hitFlash = GetComponent<HitFlash>();
            if (hitFlash == null) hitFlash = gameObject.AddComponent<HitFlash>();
            hitFlash.SetColor(flashColor, flashProperty);
            hitFlash.Init(hitModel != null ? hitModel.gameObject : gameObject);
        }

        // 맞은 쪽 반대로 모델만 짧게 밀렸다가 돌아온다 (본체 위치 · 피격 판정은 그대로)
        private void PlayFlinch(Vector3 hitPosition)
        {
            if (hitModel == null || flinchDistance <= 0f || flinchDuration <= 0f) return;

            Vector3 away = transform.position - hitPosition;
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = -transform.forward; // 정중앙에 맞으면 뒤로
            Vector3 localAway = hitModel.parent != null ? hitModel.parent.InverseTransformDirection(away.normalized) : away.normalized;

            hitModel.DOKill();
            hitModel.localPosition = hitModelOrigin; // 연달아 맞아도 원래 자리 기준
            hitModel.DOLocalMove(hitModelOrigin + localAway * flinchDistance, flinchDuration * 0.5f)
                .SetEase(Ease.OutQuad)
                .SetLoops(2, LoopType.Yoyo); // 갔다가 그대로 돌아온다
        }

        // ===== 새로 추가 끝 =====

        public override void TakeHeal(HealEvent healEvent)
        {

        }

        // 새로 추가 : 몹은 수평으로만 밀린다 (위로 날지 않음). 저항만큼 거리 감소 (Resist 1 = 안 밀림)
        //  시간은 그대로 두고 거리만 줄인다 → 저항이 높을수록 천천히 조금 밀린다
        public override void Knockback(Vector3 direction, float distance, float duration, float upSpeed)
        {
            if (Stat.IsDead) return;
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
        private void Die(Player killer)
        {
            if (deathParticle != null) ObjectPoolManager.PlayEffect(deathParticle, transform.position);
            foreach (EnemyDeath effect in deathEffects) effect.Apply();

            // 막타 친 플레이어에게 킬 / 골드
            killer.AddKill();
            killer.AddGold(Gold);
            OnAnyDied?.Invoke(this); // 풀로 돌아가기 전에 알린다 (경험치 구슬 소환)

            Controller.StartDead();
            ReturnToPool();
        }

        #endregion
    }
}