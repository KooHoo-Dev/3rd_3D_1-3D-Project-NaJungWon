using System; // 새로 추가 : 보스 이벤트
using UnityEngine;

namespace PROJECT3D
{
    // 보스 본체 : Enemy(체력 · 피격 · 풀)에 보스 규칙을 더한다
    //  - 무적       : 페이즈 전환 중에는 데미지를 받지 않는다
    //  - 체력 잠금   : 페이즈 경계(50% / 20%)에서 체력이 멈춘다 → 한 방에 페이즈를 건너뛰지 않는다
    //  - 페이즈 전환 : 경계에 닿으면 BossController에게 전환 상태를 시킨다
    //                  [변경] 바로 끊지 않고 예약 + 즉시 무적 → 공격 중이면 공격이 끝난 뒤 경직 연출 → 전환 연출
    //  - 경직       : 한 번에 최대 체력의 일정 % 이상 맞으면 경직 시도 (되는지는 BossController.TryStagger가 판단)
    //  - 사망       : 보상은 바로, 풀 반납은 사망 모션이 끝난 뒤 (BossDeadState)
    public class Boss : Enemy
    {
        [Header("보스 페이즈 (최대 체력 대비)")]
        [SerializeField] [Range(0f, 1f)] private float airPhaseHpRate  = 0.5f; // 이 체력 비율에서 이륙 (공중 페이즈)
        [SerializeField] [Range(0f, 1f)] private float ragePhaseHpRate = 0.2f; // 이 체력 비율에서 포효 (발악 페이즈)

        [Header("보스 경직")]
        [SerializeField] [Range(0f, 1f)] private float staggerDamageRate = 0.05f; // 한 번에 최대 체력의 이 비율 이상 맞으면 경직 시도

        // ===== 새로 추가 : UI용 (보스 체력 바 · 퀘스트 · 클리어) =====
        [Header("UI")]
        [SerializeField] private string displayName = "화산 드래곤"; // 보스 체력 바에 보이는 이름

        public static event Action<Boss> OnBossHpChanged; // 체력이 바뀜 (피격 / 등장)
        public static event Action<Boss> OnBossDied;      // 죽음 (보상 지급 직후. 게임 클리어)

        public string DisplayName => displayName;
        public float AirPhaseHpRate => airPhaseHpRate;   // 체력 바 눈금 (이륙)
        public float RagePhaseHpRate => ragePhaseHpRate; // 체력 바 눈금 (발악)
        public float HpRate => Unit.MaxHp > 0 ? (float)Stat.Hp / Unit.MaxHp : 0f; // 남은 체력 비율 (0~1)
        // ===== 새로 추가 끝 =====

        private bool isAirPhaseStarted;  // 이륙을 시작했는지 (한 번만)
        private bool isRagePhaseStarted; // 포효를 시작했는지 (한 번만)

        public bool IsInvincible { get; set; } // 무적 (페이즈 전환 상태가 켜고 끈다)

        // 새로 추가 : 보스전 시간 기록 (밸런스 조절용 로그). 등장 연출 중에는 세계 시간이 멈춰서 연출 시간은 빠진다
        [Header("밸런스 확인")]
        [SerializeField] private float targetFightTime = 120f; // 목표 보스전 시간(초). 로그에 권장 체력을 같이 찍는다
        private float fightStartTime; // 소환된 게임 시간

        private BossController BossController => Controller as BossController;

        #region UnityMethod

        // 풀에서 다시 나올 때 지난 판의 값을 지운다
        private void OnEnable()
        {
            isAirPhaseStarted = false;
            isRagePhaseStarted = false;
            IsInvincible = false;
            if (WorldClock.Instance != null) fightStartTime = WorldClock.Instance.ElapsedTime; // 새로 추가
        }

        #endregion

        #region 피격

        public override void TakeDamage(CombatEvent combatEvent)
        {
            if (IsInvincible) return; // 무적 중에는 판정만 맞고 아무 일도 없다

            base.TakeDamage(combatEvent); // 데미지 (체력 잠금은 LimitDamage에서)
            OnBossHpChanged?.Invoke(this); // 새로 추가 : 보스 체력 바
            if (Stat.IsDead) return;

            if (TryStartPhaseChange()) return; // 페이즈 전환이 시작됐으면 경직은 보지 않는다

            if (combatEvent.FinalDamage >= Unit.MaxHp * staggerDamageRate) TryStagger();
        }

        // 페이즈 경계 아래로는 깎이지 않게 데미지를 줄인다
        protected override int LimitDamage(int damage)
        {
            int lockHp = GetLockHp();
            if (lockHp <= 0) return damage; // 발악 페이즈 : 잠금 없음

            return Mathf.Min(damage, Mathf.Max(0, Stat.Hp - lockHp));
        }

        // 경직 시도 (큰 데미지 / 무기 스킬 스턴이 부른다)
        public void TryStagger()
        {
            if (IsInvincible || Stat.IsDead) return;
            if (BossController != null) BossController.TryStagger();
        }

        #endregion

        #region 사망

        // 보상 · 사망 알림은 바로, 풀 반납은 BossDeadState가 모션이 끝난 뒤에
        protected override void Die(Player killer)
        {
            GiveDeathResult(killer);
            LogFightTime("처치"); // 새로 추가 : 밸런스 확인용
            OnBossDied?.Invoke(this); // 새로 추가 : 게임 클리어 · 보스 체력 바 숨기기
            Controller.StartDead();
        }

        #endregion

        #region 내부 설정

        // 지금 체력이 멈춰야 하는 값 (0 = 잠금 없음)
        private int GetLockHp()
        {
            if (isAirPhaseStarted == false) return Mathf.CeilToInt(Unit.MaxHp * airPhaseHpRate);
            if (isRagePhaseStarted == false) return Mathf.CeilToInt(Unit.MaxHp * ragePhaseHpRate);
            return 0;
        }

        // 경계에 닿았으면 전환 상태로. 시작했으면 true
        private bool TryStartPhaseChange()
        {
            if (BossController == null) return false;

            if (isAirPhaseStarted == false && Stat.Hp <= Mathf.CeilToInt(Unit.MaxHp * airPhaseHpRate))
            {
                isAirPhaseStarted = true;
                LogFightTime("이륙(50%)"); // 새로 추가
                IsInvincible = true; // 새로 추가 : 예약 순간부터 무적 (전환 상태가 끝날 때 꺼진다)
                BossController.RequestPhaseChange(typeof(BossTakeOffState)); // [변경] ForceChange → 예약
                return true;
            }

            if (isRagePhaseStarted == false && Stat.Hp <= Mathf.CeilToInt(Unit.MaxHp * ragePhaseHpRate))
            {
                isRagePhaseStarted = true;
                LogFightTime("발악(20%)"); // 새로 추가
                IsInvincible = true; // 새로 추가
                BossController.RequestPhaseChange(typeof(BossRageRoarState)); // [변경] ForceChange → 예약
                return true;
            }

            return false;
        }

        // ===== 새로 추가 : 보스전 시간 로그 =====
        //  처치 때는 "표 체력 × 목표 시간 / 걸린 시간" = 목표 시간에 맞는 표 체력을 같이 찍는다
        //  (enemies.tsv MaxHp에 그대로 넣으면 된다. 제단 강화 배수는 빼고 계산)
        private void LogFightTime(string label)
        {
            if (WorldClock.Instance == null) return;

            float time = WorldClock.Instance.ElapsedTime - fightStartTime;
            if (label != "처치" || time <= 0f)
            {
                Debug.Log($"[Boss] {label} : 소환 후 {time:0.0}초");
                return;
            }

            float hpRate = BossAltarStructure.SummonedHpRate > 0f ? BossAltarStructure.SummonedHpRate : 1f;
            int tableHp = Mathf.RoundToInt(Unit.MaxHp / hpRate);
            int suggestHp = Mathf.RoundToInt(tableHp * targetFightTime / time / 100f) * 100;
            Debug.Log($"[Boss] {label} : 소환 후 {time:0.0}초 (목표 {targetFightTime:0}초) → 표 체력 {tableHp} 기준 권장 MaxHp ≈ {suggestHp}");
        }
        // ===== 새로 추가 끝 =====

        #endregion
    }
}
