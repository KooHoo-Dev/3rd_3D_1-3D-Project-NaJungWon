using UnityEngine;

namespace PROJECT3D
{
    // 자석 구조물 : 맵에 있는 경험치 구슬이 전부 활성화한 플레이어에게 날아간다
    //  - 이미 다른 플레이어를 따라가는 구슬은 그대로 (Pickup.AttractAll 재사용)
    public class MagnetStructure : Structure
    {
        #region 외부 설정

        protected override void ApplyEffect(Player player)
        {
            Pickup.AttractAll(player, PickupType.Exp); // [변경] (임시) ExpOrb.AttractAll → Pickup.AttractAll (경험치구만)
        }

        #endregion
    }
}
