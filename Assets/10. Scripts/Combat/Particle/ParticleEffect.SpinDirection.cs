// ===== 새로 추가 : 파일 전체 (이펙트 회전 방향 바꾸기) =====
using UnityEngine;

namespace PROJECT3D
{
    // 이펙트 안 소용돌이 파티클이 도는 방향을 바꾼다 (보스 회전 밀어내기 : 왼쪽 / 오른쪽으로 돌 때 소용돌이도 같은 쪽으로)
    //  - 이펙트(ParticleEffect) 루트에 붙이고, 돌릴 파티클을 spinParticles에 넣는다
    //  - SummonHit이 폭발 이펙트를 띄울 때 SetDirection(1 그대로 · -1 반대)을 부른다
    //  - 파티클의 Rotation over Lifetime(Z) 배율 부호만 바꾼다 (원래 세기는 그대로)
    public class ParticleSpinDirection : MonoBehaviour
    {
        [SerializeField] private ParticleSystem[] spinParticles; // 방향을 바꿀 파티클 (Rotation over Lifetime이 켜진 것)

        private float[] baseSpins; // 원래 Z 회전 배율 (부호 포함)

        // 처음 한 번 원래 배율을 기억한다 (풀에서 처음 꺼낸 비활성 상태에서도 부를 수 있게 Awake 대신)
        private void Init()
        {
            if (baseSpins != null) return;
            baseSpins = new float[spinParticles.Length];
            for (int i = 0; i < spinParticles.Length; i++)
            {
                if (spinParticles[i] == null) continue;
                baseSpins[i] = spinParticles[i].rotationOverLifetime.zMultiplier;
            }
        }

        // 1 = 원래 방향, -1 = 반대 방향 (켜지기 전에 부른다)
        public void SetDirection(float sign)
        {
            Init();
            for (int i = 0; i < spinParticles.Length; i++)
            {
                if (spinParticles[i] == null) continue;
                ParticleSystem.RotationOverLifetimeModule rotation = spinParticles[i].rotationOverLifetime;
                rotation.zMultiplier = baseSpins[i] * (sign < 0f ? -1f : 1f);
            }
        }
    }
}
