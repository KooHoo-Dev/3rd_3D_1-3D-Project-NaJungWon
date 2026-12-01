// ===== [변경] 파일 전체 : ExpOrb.cs → Pickup.Exp.cs, class ExpOrb → ExpPickup =====
// [임시] 검수 / 수정 전 코드
//  - 떨어지기 / 따라가기 / 자석 / 풀 반환은 부모(Pickup)로 올렸다
//  - .meta(GUID)는 그대로라 기존 Exp / BigExp 프리팹의 컴포넌트와 인스펙터 값은 유지된다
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
// ===== [변경] 끝 =====
