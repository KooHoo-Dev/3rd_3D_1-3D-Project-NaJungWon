using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 보스 상태의 공통 부모
    //  - 보스 프리팹 자식 오브젝트에 붙인다 (BossController가 Awake에서 찾아 등록)
    //  - RunAsync가 상태 하나를 처음부터 끝까지 실행하고, 다음 상태의 Type을 돌려준다 (null = 루프 종료)
    //  - await 할 때는 반드시 token을 넘긴다 (안 넘기면 상태가 끊겨도 계속 돈다)
    public abstract class BossState : MonoBehaviour
    {
        protected BossController Controller { get; private set; }
        protected Animator       Animator => Controller.BossAnimator;

        public virtual void Initialize(BossController controller)
        {
            Controller = controller;
        }

        // 상태에 들어올 때 한 번 (RunAsync 전)
        public virtual void Enter() { }

        // 상태 본체. 끝나면 다음 상태 Type을 돌려준다
        public abstract UniTask<Type> RunAsync(CancellationToken token);

        // 상태를 떠날 때 한 번 (끝까지 갔을 때 / 중간에 끊겼을 때 모두)
        public virtual void Exit() { }
    }

    // 공격 패턴 상태 : Idle이 지금 페이즈에 맞는 패턴 중에서 거리 가중치로 골라 실행한다
    public abstract class BossPatternState : BossState
    {
        // 페이즈 하나 → 여러 개 (지상 패턴을 발악에서도 쓰게. Dictionary가 Type 키라 같은 패턴을 두 번 붙일 수 없다)
        [Header("패턴 페이즈")]
        [SerializeField] private List<BossPhase> phases = new List<BossPhase> { BossPhase.Ground }; // 이 패턴을 쓰는 페이즈들
        
        [Header("패턴 선택 (거리 가중치)")]
        [SerializeField] private float weight = 1f;             // 기본 뽑힐 비중 (다른 패턴보다 2배 자주 = 2)
        [SerializeField] private float preferMinDistance = 0f;  // 플레이어가 이 거리 구간 안이면 weight 그대로
        [SerializeField] private float preferMaxDistance = 10f;
        [SerializeField] [Range(0f, 1f)] private float outOfRangeRate = 0.3f; // 구간 밖이면 weight에 곱하는 값 (0 = 구간 밖에서는 절대 안 나옴)
        [SerializeField] private float blockedWeightRate = 1f; // 보스가 막혀서 못 다가갈 때(좁은 골목 등) weight에 곱하는 값 (브레스 · 화염구는 크게, 근접은 0)

        public bool CanUse(BossPhase phase) => phases.Contains(phase);

        // 새로 추가 : 돌진 · 점프 내려찍기 공용 바람 이펙트 (보스에 BossRushWind가 없으면 null)
        private BossRushWind rushWind;
        protected BossRushWind RushWind => rushWind != null ? rushWind : (rushWind = Controller.GetComponent<BossRushWind>());
        public float BlockedWeightRate => blockedWeightRate; // 새로 추가

        // 지금 거리에서 뽑힐 비중
        public float GetWeight(float distance)
        {
            bool isInRange = preferMinDistance <= distance && distance <= preferMaxDistance;
            return isInRange ? weight : weight * outOfRangeRate;
        }

        [Header("경직")]
        [SerializeField] private bool canStagger = true; // 끄면 슈퍼아머 (돌진 · 발악 전용처럼 끊기면 어색한 패턴)

        public bool CanStagger => canStagger;

        // 발악 페이즈인지 (패턴 강화 분기용)
        protected bool IsRage => Controller.Phase == BossPhase.Rage;

        // 패턴 속도 배율 = 애니메이션 속도 배율 (평소 1, 발악 때 분노 포효가 올린다)
        //  → 애니 진행률로 도는 부분은 저절로 빨라지고, 초 단위 시간은 이 값으로 나누고 이동 속도는 곱한다
        protected float PatternSpeed => Mathf.Max(Controller.AnimSpeed, 0.01f);

        // 휴식 후 패턴 (가중치 랜덤으로 뽑지 않고, Idle 휴식이 끝났을 때 조건이 맞으면 먼저 실행. 회전 밀어내기)
        public virtual bool IsReactive => false;
        public virtual bool CanReact() => false; // 휴식 후 패턴일 때 지금 실행할 조건인지

        // 가중치 랜덤 후보에 넣을 조건 (기본 = 항상). 브레스처럼 사거리 밖이면 아예 안 쓰는 패턴이 덮어쓴다
        public virtual bool CanPick() => true;
    }
}
