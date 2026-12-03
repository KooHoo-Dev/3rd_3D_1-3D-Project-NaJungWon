using UnityEngine;

namespace PROJECT3D
{
    public enum WeaponTraitType
    {
        None,      // 없음
        Firepower,  // 화력
        Utility,    // 유틸
        Control     // 제어
    }
    
    public class WeaponTrait : MonoBehaviour
    {
        public ParticleEffect FirepowerEffect; // 화력 이펙트
        public ParticleEffect UtilityEffect;   // 유틸 이펙트
        public ParticleEffect ControlEffect;   // 제어 이펙트
        
        
        
    }
}