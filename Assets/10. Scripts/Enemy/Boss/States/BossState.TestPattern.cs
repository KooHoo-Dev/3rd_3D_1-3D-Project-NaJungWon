using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace PROJECT3D
{
    // 1단계 확인용 더미 패턴 : 로그 → 대기 → Idle
    //  - 루프(Idle → 패턴 → Idle)가 도는지만 본다. 진짜 패턴이 생기면 지운다
    public class BossTestPatternState : BossPatternState
    {
        [SerializeField] private float duration = 1.5f; // 패턴 길이 (게임 시간 초)

        public override async UniTask<Type> RunAsync(CancellationToken token)
        {
            Debug.Log($"[Boss] 테스트 패턴 시작 (페이즈 : {Controller.Phase})");
            await Controller.WaitSecondsAsync(duration, token);
            Debug.Log("[Boss] 테스트 패턴 끝");

            return typeof(BossIdleState);
        }
    }
}
