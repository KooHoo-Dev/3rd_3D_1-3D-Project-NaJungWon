// ===== 새로 추가 : 파일 전체 (자석구) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 자석구 : 먹은 플레이어에게 맵의 경험치구가 전부 날아온다 (자석 구조물과 같은 효과)
    //  - 경험치구만 끌어당긴다 (회복구 / 다른 자석구까지 끌어오면 너무 좋아서)
    public class MagnetPickup : Pickup
    {
        public override PickupType Type => PickupType.Magnet;

        #region 내부 설정

        protected override void OnCollect(Player player)
        {
            AttractAll(player, PickupType.Exp);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
