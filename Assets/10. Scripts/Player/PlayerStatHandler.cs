using System.Collections.Generic;
using UnityEngine;

namespace PROJECT3D
{
    // 시간제 버프 하나. 값은 % (예 : 공격력 20 = 공격력 +20%. 대가가 있는 버프는 음수도 같이 : 이동 속도 -20)
    // [변경] Key / Caster 추가 : 같은 사람이 같은 버프를 다시 걸면 새로 쌓지 않고 갱신
    public class StatBuff
    {
        public string Key;          // 새로 추가 : 버프 종류
        public CombatEntity Caster; // 새로 추가 : 건 사람 (나 / 팀원 / 구조물이면 null)
        public StatClass Percent;  // 스탯별 증감 %
        public float RemainTime;   // 남은 시간 (0 이하가 되면 사라짐)

        public StatBuff(string key, CombatEntity caster, StatClass percent, float duration) // [변경] key, caster
        {
            Key = key;
            Caster = caster;
            Percent = percent;
            RemainTime = duration;
        }
    }

    // 플레이어 스탯 총합 계산기 (플레이어 프리팹에 붙인다. 플레이어마다 하나)
    // [변경] 최종 = (캐릭터 + 능력증강 + 스킬) × (1 + 상점%) × (1 + 패시브%) × (1 + 버프%)
    // - 재료 스탯이 바뀔 때마다 Recalculate()로 처음부터 다시 계산한다 (빼기를 하지 않는다)
    // - 결과는 player.Stat.unitStat에 "값만" 덮어쓴다 (다른 스크립트가 들고 있는 참조가 그대로 유지됨)
    // - [변경] 역할 : 내 빌드 · 내 효과 · 아군이 거는 스탯 변화 전부 (음수 허용. 예 : 패시브 체력 -10%)
    //          적이 거는 약화 · CC(둔화 / 속박 / 기절 / 방어력 감소)는 StatusHandler(CombatEntity.Status)
    //          → 이동 속도 · 방어력은 이 스탯(버프 포함) 위에 Status 디버프가 한 번 더 적용된다
    public class PlayerStatHandler : MonoBehaviour
    {
        public StatClass ChrStat = new StatClass();     // 캐릭터 기본 스탯 (테이블 값 복사본)
        public StatClass AbilityStat = new StatClass(); // 능력치 증강 스탯 (합)
        public StatClass SkillStat = new StatClass();   // 스킬/패시브로 인한 상승치 (합)
        public StatClass ShopStat = new StatClass();    // 상점 구매 스탯 (%)
        public StatClass PercentStat = new StatClass(); // 새로 추가 : 패시브 · 증강의 영구 % (합. 음수 허용)
        public StatClass BuffStat = new StatClass();    // 지금 걸린 시간제 버프 % 합 (확인용) // [변경] 주석

        private Player player;
        private List<StatBuff> buffs = new List<StatBuff>();

        #region UnityMethod

        private void Update()
        {
            if (buffs.Count == 0) return;

            bool removed = false;
            float delta = WorldClock.Instance.DeltaTime;

            // 뒤에서부터 돌아야 지우면서 돌아도 안전하다
            for (int i = buffs.Count - 1; i >= 0; i--)
            {
                buffs[i].RemainTime -= delta;
                if (buffs[i].RemainTime <= 0f)
                {
                    buffs.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed) Recalculate();
        }

        #endregion

        #region 외부 설정

        #region 초기화

        // 플레이어 생성 직후 Player.Init에서 호출
        public void Init(Player player, StatClass chrStat, StatClass shopStat)
        {
            this.player = player;
            ChrStat.CopyFrom(chrStat);   // 캐릭터 기본 스탯
            ShopStat.CopyFrom(shopStat); // 로비에서 산 상점 스탯
            Recalculate();
            player.Stat.ResetToFull();
        }

        #endregion

        #region 재료 스탯 바꾸기 (바꾼 뒤 항상 다시 계산)

        public void SetAbilityStat(StatClass total)
        {
            AbilityStat.CopyFrom(total);
            Recalculate();
        }

        // 새로 추가 : 패시브 · 증강의 영구 % 합을 통째로 바꾼다 (얻거나 잃을 때 합을 다시 만들어 넣기)
        public void SetPercentStat(StatClass total)
        {
            PercentStat.CopyFrom(total);
            Recalculate();
        }

        // [변경] 시간제 버프 추가 (key, caster 추가)
        //  - 같은 key + 같은 caster가 이미 있으면 : 새로 쌓지 않고 값을 바꾸고 시간을 새로 센다 (내 스킬 재사용 / 같은 서포터의 재시전)
        //  - 다른 caster끼리는 같은 key라도 따로 쌓인다 (서포터 여럿이 몰아주는 조합 허용)
        public void AddBuff(string key, CombatEntity caster, StatClass percent, float duration)
        {
            if (percent == null || duration <= 0f) return;

            StatBuff existing = FindBuffOrNull(key, caster);
            if (existing != null)
            {
                existing.Percent = percent;
                existing.RemainTime = duration;
            }
            else
            {
                buffs.Add(new StatBuff(key, caster, percent, duration));
            }
            Recalculate();
        }

        #endregion

        #region 계산

        public void Recalculate()
        {
            if (player == null) return;

            // 1. 버프 % 합
            BuffStat.Clear();
            for (int i = 0; i < buffs.Count; i++)
            {
                BuffStat.Add(buffs[i].Percent);
            }

            // 2. 더하기 단계 : 캐릭터 + 능력증강 + 스킬
            StatClass sum = new StatClass();
            sum.Add(ChrStat);
            sum.Add(AbilityStat);
            sum.Add(SkillStat);

            StatClass final = player.Stat.unitStat;
            // 3. 스탯마다 곱할지 더할지 정해서 계산
            for (int i = 1; i < (int)StatType.Count; i++)
            {
                StatType type = (StatType)i;
                float baseValue = sum.Get(type);
                float shop = ShopStat.Get(type);
                float passive = PercentStat.Get(type); // 새로 추가
                float buff = BuffStat.Get(type);
                // [변경] 수치형 : 기본값 × (1 + 상점%) × (1 + 패시브%) × (1 + 버프%)
                if (IsMultiplyStat(type)) final.Set(type, baseValue * Rate(shop) * Rate(passive) * Rate(buff));
                else final.Set(type, baseValue + shop + passive + buff); // %형/개수 : 그냥 더한다 // [변경] passive
            }
        }

        #endregion

        #endregion

        #region 내부 설정

        // 상점/버프를 곱하는 스탯인지 체크
        private bool IsMultiplyStat(StatType type)
        {
            return type switch
            {
                StatType.MaxHp
                    or StatType.Damage
                    or StatType.AttackSpeed
                    or StatType.Defense
                    or StatType.Speed => true,
                _ => false
            };
        }

        // 새로 추가 : 같은 key + 같은 caster 버프 찾기
        private StatBuff FindBuffOrNull(string key, CombatEntity caster)
        {
            for (int i = 0; i < buffs.Count; i++)
            {
                if (buffs[i].Key == key && buffs[i].Caster == caster) return buffs[i];
            }
            return null;
        }

        // % → 배율 (20 → 1.2, -30 → 0.7). 음수가 겹쳐 0 이하가 되지 않게 최소 0.1배 // [변경] 주석
        private float Rate(float percent)
        {
            return Mathf.Max(0.1f, 1f + percent / 100f);
        }

        #endregion
    }
}