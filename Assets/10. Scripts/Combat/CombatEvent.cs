using UnityEngine;

namespace PROJECT3D
{
    public abstract class InGameEvent
    {
        public enum EventType
        {
            Unknown,
            Combat,
            Heal,
        }

        public IDamageable Sender { get; set; }
        public IDamageable Receiver { get; set; }
        public abstract EventType Type { get; }
    }

    public class CombatEvent : InGameEvent
    {
        public int Damage { get; set; }
        public Vector3 HitPosition { get; set; }
        public bool IsCritical { get; set; } // 치명타 여부 (데미지 숫자 색 구분용)
        public int FinalDamage { get; set; } // 새로 추가 : 방어력까지 반영해 실제로 들어간 피해 (TakeDamage가 넣는다. 데미지 숫자용)
        public override EventType Type => EventType.Combat;
    }

    public class HealEvent : InGameEvent
    {
        public int Heal { get; set; }
        public Vector3 Position { get; set; }
        public override EventType Type => EventType.Heal;
    }
}
