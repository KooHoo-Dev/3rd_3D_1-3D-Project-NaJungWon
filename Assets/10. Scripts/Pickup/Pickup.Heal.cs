// ===== 새로 추가 : 파일 전체 (회복구) =====
// [임시] 검수 / 수정 전 코드
namespace PROJECT3D
{
    // 회복구 : 먹은 플레이어가 최대 체력의 Value% 회복 (Value는 drops.tsv)
    public class HealPickup : Pickup
    {
        public override PickupType Type => PickupType.Heal;

        #region 내부 설정

        protected override void OnCollect(Player player)
        {
            int healAmount = (int)(player.Stat.unitStat.MaxHp * Value / 100f); // 회복 구조물 / 회복 카드와 같은 계산
            player.Stat.ApplyHeal(healAmount);
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
