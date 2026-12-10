using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 페이즈 전환 상태의 공통 부모 (이륙 / 분노 포효)
    //  - [변경] 체력 경계에서 바로 오지 않고 예약 → 공격이 끝난 뒤 들어온다 (BossController.RequestPhaseChange)
    //  - [변경] 순서 : 경직 연출(지상 휘청 · 공중 추락) → 전환 연출 → 다음 페이즈
    //  - 들어오면 무적 + 넉백 무시, 나가면 해제 (중간에 끊겨도 Exit에서 해제된다)
    //  - 자식은 PlayChangeAsync에서 연출을 하고, 원하는 시점에 PushPlayers()를 부른다
    //  - 연출이 끝나면 다음 페이즈로 바꾸고 Idle로
    public abstract class BossPhaseChangeState : BossState
    {
        [Header("밀어내기")]
        // [변경] 반경 · 거리 값 → 판정 프리팹 (Hit_BossPush : SummonHit + KnockbackOnHit). 데미지 0으로 생성 → 밀어내기만
        [SerializeField] private HitUnit pushHitPrefab;

        protected abstract BossPhase NextPhase { get; }

        public override void Enter()
        {
            if (Controller.Boss != null) Controller.Boss.IsInvincible = true; // 체력이 안 깎인다
            Controller.SetUnstoppable(true);
            Controller.StopMove();
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            // 새로 추가 : 먼저 경직 연출 (하던 패턴은 이미 끊겼다)
            BossStaggerState stagger = Controller.GetState<BossStaggerState>();
            if (stagger != null) await stagger.PlayHitAsync(token);

            await PlayChangeAsync(token);
            Controller.Phase = NextPhase;
            return typeof(BossIdleState);
        }

        public override void Exit()
        {
            if (Controller.Boss != null) Controller.Boss.IsInvincible = false;
            Controller.SetUnstoppable(false);
            Controller.IsHeightLocked = false; // 새로 추가 : 추락 중에 끊겨도 높이 잠금이 남지 않게
        }

        // 자식 : 전환 연출 (애니메이션 재생, 밀어내기 시점)
        protected abstract UniTask PlayChangeAsync(CancellationToken token);

        // 주변 플레이어를 보스 바깥쪽으로 밀어낸다 (데미지 없음)
        //  - [변경] 밀어내기 판정(HitUnit)을 데미지 0으로 생성. 대시 중(무적)인 플레이어는 Player.Knockback이 무시한다
        protected void PushPlayers()
        {
            Controller.SpawnHit(pushHitPrefab, Controller.transform.position, Controller.transform.forward, 0f);
        }

#if UNITY_EDITOR
        // 새로 추가 : 컴포넌트를 붙이는 순간 밀어내기 판정 자동 연결 (메뉴 '보스 패턴 에셋 준비'를 먼저 실행해 둘 것)
        private void Reset()
        {
            pushHitPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<HitUnit>("Assets/00. 3D Game/Boss/Hit_BossPush.prefab");
        }
#endif

        // [변경] 밀어내기 반경 기즈모 삭제 : 반경은 판정 프리팹(Hit_BossPush)에서 보고 바꾼다
    }
}
