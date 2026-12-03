namespace PROJECT3D
{
    // 경험치구 : 먹으면 Value만큼 경험치
    public class ExpPickup : Pickup
    {
        public override PickupType Type => PickupType.Exp;

        #region 내부 설정

        protected override void OnCollect(Player player)
        {
            ExpManager.Instance.AddExp(Value, player);
        }

        #endregion
    }
}