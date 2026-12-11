// ===== 새로 추가 : 파일 전체 (회전 밀어내기) =====
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 회전 밀어내기 (휴식 후 패턴) : 휴식이 끝났을 때 대상이 옆 / 뒤에 있으면 그쪽으로 급선회하며 몸 주변을 휩쓴다
    //  - 보스는 패턴 · 휴식 중에 플레이어 쪽으로 돌지 않는다 → 다음 패턴 전에 이 패턴이 방향을 맞춰 준다
    //  - 가중치 랜덤으로 뽑지 않는다. Idle 휴식 끝에 CanReact를 보고 먼저 실행 → 끝나면 바로 다음 패턴
    //  - 애니메이션 : Turn90L / Turn90R (RM 없이 제자리). 실제 회전은 코드가 진행률에 맞춰 목표 각도까지 돌린다
    //  - 판정 : sweepHitPrefab(SummonHit, Column, followOwner, hitOncePerTarget + KnockbackOnHit)을 보스 위치에 생성
    //      → 데미지는 약하게, 바깥으로 밀어낸다 (붙어서 패턴 피하며 계속 때리는 것 방지)
    public class BossTurnSweepState : BossPatternState
    {
        private static readonly int TURN_L = Animator.StringToHash("Turn90L");
        private static readonly int TURN_R = Animator.StringToHash("Turn90R");

        [Header("발동 조건")]
        [SerializeField] private float triggerAngle = 60f; // 정면에서 이 각도 넘게 벗어나면 (옆 / 뒤). [변경] 쿨타임 조건 삭제 (휴식마다 한 번 검사)
        [SerializeField] private float triggerDistance = 10f; // [변경] 다시 추가 : 이 거리 안에 붙어 있을 때만 (멀면 회전 공격 없이 다음 패턴)

        [Header("회전")]
        [SerializeField] private float fadeTime  = 0.1f;
        [SerializeField] private float turnStart = 0.1f; // 이 진행률부터 돌기 시작
        [SerializeField] private float turnEnd   = 0.7f; // 이 진행률에 목표 각도 도착
        [SerializeField] private float endTime   = 0.95f; // 이 진행률에 패턴 끝 (Idle로)

        [Header("공격 (HitUnit)")]
        [SerializeField] private HitUnit sweepHitPrefab;     // Assets/00. 3D Game/Boss/Hit_BossTurnSweep
        [SerializeField] private float   damageRate = 0.5f;  // 표의 Damage × 이 값 (약하게)
        [SerializeField] private float   hitTime    = 0.25f; // 이 진행률에 판정 생성
        [SerializeField] private bool    invertEffectSpin = false; // 새로 추가 : 이펙트(aura_dust) 소용돌이가 도는 방향과 반대로 돌면 켠다

        public override bool IsReactive => true;

        // [변경] 대상이 가까이 붙어서(triggerDistance 안) 옆 / 뒤에 있을 때만
        public override bool CanReact()
        {
            if (Controller.Target == null) return false;
            if (Controller.GetTargetDistance() > triggerDistance) return false;
            return Mathf.Abs(Controller.GetTargetAngle()) >= triggerAngle;
        }

        public override void Enter()
        {
            Controller.IsManualRotation = true; // 몸 회전은 이 패턴이 직접
            Controller.IsAttacking = true;      // 새로 추가 : 범위표시 없이 바로 휩쓰는 짧은 패턴 → 전체가 공격 (경직으로 안 끊김)
        }

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            // 시작 순간 대상 쪽 각도로 회전 방향 · 목표 고정 (도는 중에 대상이 움직여도 그대로)
            float angle = Controller.GetTargetAngle();
            int turnHash = angle >= 0f ? TURN_R : TURN_L;
            Quaternion startRotation = Controller.transform.rotation;
            Quaternion endRotation = startRotation * Quaternion.Euler(0f, angle, 0f);

            await Controller.PlayAnimAsync(turnHash, fadeTime, token);

            bool isHitSpawned = false;
            float waited = 0f;
            while (true)
            {
                float time = Controller.GetAnimTime(turnHash);
                if (time >= endTime) break;
                if (waited > 5f) break; // 안전장치 : 애니메이터 상태 이름이 틀렸을 때 영원히 돌지 않게

                // 진행률 구간에 맞춰 목표 각도까지 회전
                if (time >= 0f)
                {
                    float t = Mathf.InverseLerp(turnStart, turnEnd, time);
                    Controller.transform.rotation = Quaternion.Slerp(startRotation, endRotation, t);
                }

                // 판정 생성 (한 번만). 보스 위치에, 원형이라 방향은 정면
                if (isHitSpawned == false && time >= hitTime)
                {
                    isHitSpawned = true;
                    HitUnit sweep = Controller.SpawnHit(sweepHitPrefab, Controller.transform.position, Controller.transform.forward, damageRate); // [변경] 이펙트 회전 방향을 넣으려고 받아 둔다
                    float spin = (angle >= 0f ? 1f : -1f) * (invertEffectSpin ? -1f : 1f); // 새로 추가 : 오른쪽으로 돌면 1, 왼쪽이면 -1
                    if (sweep is SummonHit summon) summon.SetEffectSpin(spin);           // 새로 추가
                    if (sweep is SummonHit burnSweep && IsRage) burnSweep.EnableBurnScar(); // 새로 추가 : 발악 페이즈면 밀어내는 범위 바닥이 탄다 (돌진 · 내려찍기와 같은 불탄 자국)
                }

                await UniTask.Yield(PlayerLoopTiming.Update, token);
                waited += WorldClock.Instance.DeltaTime;
            }

            Controller.transform.rotation = endRotation;
            return Controller.PickPattern(); // [변경] Idle로 돌아가지 않고 바로 다음 패턴
        }

        public override void Exit()
        {
            Controller.EndManualRotation(); // 끊겨도(경직 · 페이즈 전환) 자동 회전을 되돌린다
        }
    }
}
