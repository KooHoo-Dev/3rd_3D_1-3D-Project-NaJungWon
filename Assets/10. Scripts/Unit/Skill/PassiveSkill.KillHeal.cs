using UnityEngine;

namespace PROJECT3D
{
    // 처치 회복 : [변경] 쿨타임이 아닐 때 몹을 killsToHeal마리 처치하면 최대 체력의 healRate만큼 회복 → 쿨타임 시작
    //  - 예전 : 처치 1번마다 고정 회복 → 몹이 많을수록 사실상 무한 회복이라 너무 셌다
    //  - 쿨타임은 스킬 표(skills.tsv)의 Cooldown, 쿨타임 동안의 처치는 세지 않는다
    //  - Player.OnKill(막타를 친 플레이어에게만 불린다)에 연결
    public class KillHealPassive : PassiveSkill
    {
        [Header("처치 회복 설정")]
        [SerializeField] private int   killsToHeal = 10;    // [변경] 이만큼 처치하면 회복 (예전 healPerKill 대신)
        [SerializeField] [Range(0f, 1f)] private float healRate = 0.06f; // 새로 추가 : 회복량 = 최대 체력 × 이 값 (500이면 30)

        // ===== 새로 추가 : 쿨타임 =====
        private float cooldownTimer; // 남은 쿨타임(초)
        private int   killCount;     // 쿨타임이 끝난 뒤 쌓은 처치 수

        public override float Cooldown       => Def != null ? Def.Cooldown : 0f; // 표의 쿨타임
        public override float CooldownRemain => cooldownTimer;                    // HUD 원형 덮개용
        public int KillCount   => killCount;   // 지금 쌓인 처치 수 (UI용)
        public int KillsToHeal => killsToHeal; // 회복에 필요한 처치 수 (UI용)
        // ===== 새로 추가 끝 =====

        #region UnityMethod

        // 새로 추가 : 쿨타임은 게임 시간으로 (일시정지 중에는 안 흐른다)
        private void Update()
        {
            if (cooldownTimer > 0f) cooldownTimer -= WorldClock.Instance.DeltaTime;
        }

        private void OnDestroy()
        {
            if (Owner != null) Owner.OnKill -= HandleKill;
        }

        #endregion

        #region 외부 설정

        protected override void OnInit()
        {
            Owner.OnKill += HandleKill;
        }

        #endregion

        #region 내부 설정

        // [변경] 처치마다 회복 → 처치 수를 모아서 한 번에 회복
        private void HandleKill()
        {
            if (Owner.Stat.IsDead) return;
            if (cooldownTimer > 0f) return; // 새로 추가 : 쿨타임 중 처치는 세지 않는다

            killCount++;
            if (killCount < killsToHeal) return;

            int heal = Mathf.Max(1, Mathf.RoundToInt(Owner.Stat.unitStat.MaxHp * healRate));
            Owner.Stat.ApplyHeal(heal);
            killCount = 0;
            cooldownTimer = Cooldown;
        }

        #endregion
    }
}
