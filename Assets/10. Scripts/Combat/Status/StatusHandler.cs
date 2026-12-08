using System.Collections.Generic;
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (상태이상 목록) =====
namespace PROJECT3D
{
    // 상태이상 종류
    public enum StatusType
    {
        Slow, // 둔화 : 이동 속도 감소 (value = 줄어드는 비율 0~1. 0.3 = 30% 느려짐)
        Root, // 속박 : 이동 불가, 공격은 가능
        Stun, // 기절 : 이동 · 공격 불가
        ArmorBreak, // 새로 추가 : 방어력 고정 감소 (value = 깎는 수치. 20 = 방어력 −20, 0 밑으로도 내려간다)
        ArmorShred, // 새로 추가 : 방어력 % 감소 (value = 비율 0~1. 0.3 = 30% 감소, 방어력이 양수일 때만)
    }

    // 전투 개체 하나가 가진 상태이상 목록 (CombatEntity.Status)
    //  - MonoBehaviour가 아닌 일반 클래스. 시간은 주인(몹 / 플레이어 컨트롤러)이 Tick으로 흘려준다
    //  - 컨트롤러는 CanMove / CanAct / SpeedRate만 물어본다 (어떤 효과가 걸렸는지 몰라도 된다)
    //  - 같은 Key가 다시 걸리면 : 처음부터 다시 센다 + 값은 더 센 쪽
    //  - 둔화가 여러 개면 가장 센 것 하나만 (곱해서 쌓이지 않는다) // [변경] 방어력 고정 / % 감소도 종류마다 가장 센 것 하나
    //  - 반복 : duration초 걸림을 interval초마다 count번 (BS 마법사 진화 : 0.5초 기절을 1초마다 3번)
    public class StatusHandler
    {
        private class StatusEntry
        {
            public string Key;
            public StatusType Type;
            public float Value;      // 둔화 비율 (기절 / 속박은 안 씀)
            public float Duration;   // 한 번 걸리는 시간
            public float Interval;   // 반복 사이 간격
            public int LeftCount;    // 남은 반복 횟수 (지금 걸린 것 제외)
            public float ActiveTimer; // 지금 걸림의 남은 시간
            public float NextTimer;   // 다음 반복까지 남은 시간

            public bool IsActive => ActiveTimer > 0f;
            public bool IsFinished => ActiveTimer <= 0f && LeftCount <= 0;
        }

        private readonly List<StatusEntry> entries = new List<StatusEntry>();
        private readonly Stack<StatusEntry> entryPool = new Stack<StatusEntry>(); // 걸릴 때마다 new 하지 않게 재사용

        // 걸리는 시간 배율 (보스 · 중간보스 = 0.5. Enemy.Init이 등급으로 정한다)
        public float DurationRate { get; set; } = 1f;

        // 컨트롤러가 물어보는 값 (Tick / Apply 때 다시 계산)
        public bool IsStunned { get; private set; }
        public bool IsRooted { get; private set; }
        public float SpeedRate { get; private set; } = 1f; // 이동 속도 배율 (둔화 없으면 1)
        public float DefenseFlatDown { get; private set; }    // 새로 추가 : 방어력 고정 감소 (가장 센 것 하나)
        public float DefensePercentDown { get; private set; } // 새로 추가 : 방어력 % 감소 0~1 (가장 센 것 하나)

        public bool CanMove => IsStunned == false && IsRooted == false; // 이동 가능
        public bool CanAct => IsStunned == false;                       // 공격 · 스킬 가능

        // 새로 추가 : 연속 CC 면역 (기절 · 속박이 끝난 뒤 이 시간 동안 새 기절 · 속박을 받지 않는다. 0 = 없음)
        //  플레이어만 1초 (Player.Init). 몹은 0. 둔화 · 방어력 감소는 막지 않는다
        //  이미 걸린 반복 기절(마법사 진화 등)의 다음 회차는 새로 거는 게 아니라 막지 않는다
        public float CcImmuneTime { get; set; }
        public bool IsCcImmune => ccImmuneTimer > 0f;
        private float ccImmuneTimer;
        private bool wasCrowdControlled; // 지난 계산 때 기절 · 속박 중이었는지 (끝나는 순간을 알기 위해)

        // 새로 추가 : 기절 · 속박을 아예 안 받는다 (보스. BossController가 켠다). 둔화 · 방어력 감소는 받는다
        //  Clear에서 지우지 않는다 (설정값)
        public bool IgnoreCc { get; set; }

        #region 외부 설정

        // 상태이상 걸기
        //  key      : 같은 효과끼리 묶는 이름 (같은 Key면 다시 센다. 다른 Key면 따로 걸린다)
        //  duration : 한 번 걸리는 시간 (DurationRate가 곱해진다)
        //  value    : 둔화 · % 감소 = 비율 (0~1), 고정 감소 = 깎는 수치
        //  count / interval : 반복 횟수 / 간격 (1이면 한 번만)
        public void Apply(string key, StatusType type, float duration, float value = 0f, int count = 1, float interval = 0f)
        {
            duration *= DurationRate;
            if (duration <= 0f || count <= 0) return;
            if (IsCcImmune && (type == StatusType.Stun || type == StatusType.Root)) return; // 새로 추가 : 연속 CC 면역
            if (IgnoreCc && (type == StatusType.Stun || type == StatusType.Root)) return;   // 새로 추가 : 보스는 기절 · 속박 무시 (대신 경직)

            StatusEntry entry = FindOrNull(key, type);
            if (entry == null)
            {
                entry = entryPool.Count > 0 ? entryPool.Pop() : new StatusEntry();
                entry.Key = key;
                entry.Type = type;
                entry.Value = 0f;
                entries.Add(entry);
            }

            // 처음부터 다시 센다 (지금 바로 첫 번째 걸림)
            // [변경] 비율 효과만 0~1로 자르고, 고정 감소는 0 이상
            value = type == StatusType.ArmorBreak ? Mathf.Max(0f, value) : Mathf.Clamp01(value);
            entry.Value = Mathf.Max(entry.Value, value); // 값은 더 센 쪽
            entry.Duration = duration;
            entry.Interval = interval;
            entry.ActiveTimer = duration;
            entry.NextTimer = interval;
            entry.LeftCount = count - 1;

            Refresh();
        }

        // 시간 흐르기 (주인 컨트롤러의 Update에서 WorldClock.DeltaTime으로)
        public void Tick(float deltaTime)
        {
            if (ccImmuneTimer > 0f) ccImmuneTimer -= deltaTime; // 새로 추가 : 효과가 없어도 면역 시간은 흐른다
            if (entries.Count == 0) return;

            for (int i = entries.Count - 1; i >= 0; i--)
            {
                StatusEntry entry = entries[i];
                entry.ActiveTimer -= deltaTime;

                // 반복 : 간격이 지나면 다음 걸림
                if (entry.LeftCount > 0)
                {
                    entry.NextTimer -= deltaTime;
                    if (entry.NextTimer <= 0f)
                    {
                        entry.ActiveTimer = entry.Duration;
                        entry.NextTimer = entry.Interval;
                        entry.LeftCount--;
                    }
                }

                if (entry.IsFinished) RemoveAt(i);
            }

            Refresh();
        }

        // 전부 지우기 (풀에서 다시 꺼낼 때 / 죽었을 때)
        public void Clear()
        {
            for (int i = entries.Count - 1; i >= 0; i--) RemoveAt(i);
            DurationRate = 1f;
            ccImmuneTimer = 0f;          // 새로 추가 (CcImmuneTime은 설정값이라 그대로)
            wasCrowdControlled = false;  // 새로 추가
            Refresh();
        }

        // 이 효과가 지금 걸려 있는지 (UI 아이콘 등)
        public bool Has(StatusType type)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Type == type && entries[i].IsActive) return true;
            }
            return false;
        }

        // 새로 추가 : 디버프가 하나라도 걸려 있는지 (빙결술사 "디버프 걸린 적 피해 증폭" 등)
        public bool HasAnyDebuff()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].IsActive) return true;
            }
            return false;
        }

        #endregion

        #region 내부 설정

        private StatusEntry FindOrNull(string key, StatusType type)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Type == type && entries[i].Key == key) return entries[i];
            }
            return null;
        }

        private void RemoveAt(int index)
        {
            entryPool.Push(entries[index]);
            entries.RemoveAt(index);
        }

        // 지금 걸려 있는 것들로 결과값 다시 계산
        private void Refresh()
        {
            bool stunned = false;
            bool rooted = false;
            float strongestSlow = 0f;
            float strongestFlat = 0f;    // 새로 추가
            float strongestPercent = 0f; // 새로 추가

            for (int i = 0; i < entries.Count; i++)
            {
                StatusEntry entry = entries[i];
                if (entry.IsActive == false) continue; // 반복 사이 쉬는 중

                switch (entry.Type)
                {
                    case StatusType.Stun: stunned = true; break;
                    case StatusType.Root: rooted = true; break;
                    case StatusType.Slow: strongestSlow = Mathf.Max(strongestSlow, entry.Value); break;
                    case StatusType.ArmorBreak: strongestFlat = Mathf.Max(strongestFlat, entry.Value); break;       // 새로 추가
                    case StatusType.ArmorShred: strongestPercent = Mathf.Max(strongestPercent, entry.Value); break; // 새로 추가
                }
            }

            IsStunned = stunned;
            IsRooted = rooted;
            SpeedRate = 1f - strongestSlow;
            DefenseFlatDown = strongestFlat;       // 새로 추가
            DefensePercentDown = strongestPercent; // 새로 추가

            // 새로 추가 : 기절 · 속박이 막 끝났으면 연속 CC 면역 시작
            bool isCrowdControlled = stunned || rooted;
            if (wasCrowdControlled && isCrowdControlled == false && CcImmuneTime > 0f) ccImmuneTimer = CcImmuneTime;
            wasCrowdControlled = isCrowdControlled;
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
