// ===== 새로 추가 : 파일 전체 (UNI VFX 파티클 변환본 재생기) =====
using System.Collections;
using UnityEngine;

namespace PROJECT3D
{
    // VFX Graph의 이벤트(create / end)를 파티클 Play / Stop으로 바꾼 재생기
    //  - Play() : 시작 버스트(startBursts)를 한 번 터뜨리고 반복 파티클(loopSystems)을 켠다 (= create 이벤트)
    //  - Stop() : 반복 파티클은 새로 안 뿜고 남은 것만 사라지게 두고, 종료 버스트(endBursts)를 터뜨린다 (= end 이벤트)
    //  - 파티클은 전부 Play On Awake를 끄고 이 컴포넌트가 켠다
    //  - demoCycle > 0 이면 비교용으로 "Play → demoCycle초 → Stop → 1.5초 쉬고 다시" 를 반복한다
    public class UniVfxPlayer : MonoBehaviour
    {
        [SerializeField] private ParticleSystem[] loopSystems;
        [SerializeField] private ParticleSystem[] startBursts;
        [SerializeField] private ParticleSystem[] endBursts;
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private float demoCycle = 3f; // 0 = 반복 안 함

        public bool IsPlaying { get; private set; }

        private void OnEnable()
        {
            if (demoCycle > 0f)
                StartCoroutine(DemoLoop());
            else if (playOnEnable)
                Play();
        }

        private void OnDisable()
        {
            IsPlaying = false;
        }

        [ContextMenu("Play (create)")]
        public void Play()
        {
            IsPlaying = true;
            foreach (ParticleSystem system in startBursts)
                system.Play(false);
            foreach (ParticleSystem system in loopSystems)
                system.Play(false);
        }

        [ContextMenu("Stop (end)")]
        public void Stop()
        {
            if (IsPlaying == false) return;
            IsPlaying = false;

            foreach (ParticleSystem system in loopSystems)
                system.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            foreach (ParticleSystem system in endBursts)
                system.Play(false);
        }

        private IEnumerator DemoLoop()
        {
            while (true)
            {
                Play();
                yield return new WaitForSeconds(demoCycle);
                Stop();
                yield return new WaitForSeconds(1.5f);
            }
        }
    }
}
// ===== 새로 추가 끝 =====
