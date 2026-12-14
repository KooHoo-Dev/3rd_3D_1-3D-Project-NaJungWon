// ===== 새로 추가 : 파일 전체 (돌진 · 점프 내려찍기 공용 바람 이펙트) =====
using UnityEngine;

namespace PROJECT3D
{
    // 보스가 한 방향으로 빠르게 움직일 때(돌진 · 점프 내려찍기) 몸에서 바람이 뒤로 스쳐 지나가는 이펙트
    //  - FX_BossRushWind (메뉴 'PROJECT3D/Boss/돌진 바람 이펙트 만들기' → 직접 다듬은 프리팹)를 하나 만들어 두고 Play / Stop으로 켜고 끈다
    //      ShockWave : 몸을 감싸는 원형 바람이 뒤로 넘어간다 (화염구 ShockWave 복제)
    //      CoreWind  : 몸을 감싸는 흐르는 바람막이 껍질 (화염구 CoreDark를 회색으로)
    //      Thrust    : 돌진 · 점프 시작할 때 한 번 터지는 바람 (검사 돌진 이펙트를 바람색으로). 나머지는 루프
    //      Streaks   : 가는 바람 줄기가 빠르게 뒤로 스친다
    //      RageFire  : 발악일 때만. 불꽃 덩어리가 뒤로 흩날린다 (바닥 불과 이어지게)
    //  - [변경] 색 · 투명도는 프리팹에서 정한 그대로. 발악일 때만 파트마다 원래 색에 rageColor를 곱한다 (알파는 그대로)
    //           (전에는 켤 때마다 모든 파트 색을 windColor로 덮어써서 프리팹에서 정한 투명도가 사라졌다)
    //  - [변경] 위치 · 크기 = 프리팹을 보스 자식으로 (0, 0, 0)에 붙였을 때와 같다 (프리팹 루트 위치 · 크기가 보스 크기를 따라간다)
    //  - [변경] 켜고 끄기는 프리팹 루트 바로 아래 파트 전부 (이름으로 하나씩 찾던 것 → 같은 이름 파트를 더 넣어도 같이 켜지고 꺼진다)
    //           Thrust = 한 번만 (끄지 않고 끝까지), RageFire = 발악일 때만, 나머지 = 루프 (Stop으로 끈다)
    //  - 방향은 실제로 움직이는 방향 (점프 포물선을 따라 위 → 아래로 기운다)
    //  - 파티클은 월드 공간이라 지나온 자리에 남아 뒤로 흘러간다
    //  - 보스(BossController가 있는 오브젝트)에 붙인다
    [RequireComponent(typeof(BossController))]
    public class BossRushWind : MonoBehaviour
    {
        [Header("이펙트")]
        [SerializeField] private GameObject windPrefab;   // FX_BossRushWind
        [SerializeField] private float fxScale = 1f;      // 프리팹 크기에 곱하는 배율
        [SerializeField] private Vector3 offset = Vector3.zero; // 프리팹 루트 위치에 더 어긋나게 (보스 로컬 기준)

        [Header("발악 (붉은 화염 폭풍)")]
        [SerializeField] private Color rageColor = new Color(1f, 0.35f, 0.08f, 1f); // 원래 색에 곱한다 (알파는 안 쓴다)
        [SerializeField] private Material fireMaterial;   // 발악일 때 바람 줄기(Streaks) 머티리얼 (더하기). 평소는 프리팹 머티리얼

        [Header("방향")]
        [SerializeField] private float turnSpeed = 12f;   // 움직이는 방향을 따라 도는 빠르기
        [SerializeField] private float minSpeed  = 1f;    // 이보다 느리면 방향을 바꾸지 않는다

        private BossController controller;
        private Transform fx;
        private ParticleSystem[] topParts;                // [변경] 루트 바로 아래 파트들 (켜고 끄는 단위. shockWave · coreWind · thrust · rageFire 따로 찾던 것)
        private ParticleSystem streaks;
        private ParticleSystemRenderer streakRenderer;
        private Material streakMaterial;                  // 새로 추가 : 프리팹 바람 줄기 머티리얼 (평소)
        private ParticleSystem[] parts;                   // 새로 추가 : 모든 파트
        private ParticleSystem.MinMaxGradient[] partColors; // 새로 추가 : 파트마다 프리팹 색 (발악 색을 곱할 바탕)
        private bool isPlaying;
        private const string ThrustName   = "Thrust";   // 새로 추가 : 한 번만 터지는 파트 (Stop에서 끄지 않는다)
        private const string RageFireName = "RageFire"; // 새로 추가 : 발악일 때만 켜는 파트
        private Vector3 lastPosition;

        private void Awake()
        {
            controller = GetComponent<BossController>();
        }

        private void OnDisable()
        {
            Stop(); // 풀 재사용 시 꺼진 상태로
        }

        // 바람을 켠다 (isRage : 발악이면 붉은 화염 폭풍)
        public void Play(bool isRage)
        {
            if (CreateFx() == false) return;

            Vector3 position = GetCenter();
            fx.SetPositionAndRotation(position, Quaternion.LookRotation(controller.transform.forward));
            fx.localScale = GetScale();
            lastPosition = position;

            ApplyColor(isRage); // [변경] 평소 = 프리팹 색 그대로, 발악 = × rageColor
            if (streakRenderer != null)
                streakRenderer.sharedMaterial = isRage && fireMaterial != null ? fireMaterial : streakMaterial;

            foreach (ParticleSystem part in topParts) // [변경] 루트 바로 아래 파트 전부
            {
                if (part.name == RageFireName && isRage == false)
                {
                    part.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // 발악 불꽃은 발악일 때만
                    continue;
                }
                part.Play(true); // Thrust는 한 번만 터진다 (루프 꺼짐)
            }
            isPlaying = true;
        }

        // 바람을 멈춘다 (이미 나온 바람은 마저 흘러가고 사라진다)
        public void Stop()
        {
            if (isPlaying == false) return;
            isPlaying = false;
            foreach (ParticleSystem part in topParts) // [변경] 루트 바로 아래 파트 전부 (Thrust는 끝까지 재생)
            {
                if (part.name == ThrustName) continue;
                part.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        // 보스를 따라가고, 실제로 움직이는 방향을 바라본다
        //  [변경] 멈춘 뒤에도 남은 파티클이 다 사라질 때까지는 따라간다 (로컬 공간 파트가 멈춘 자리에 떠 있던 것)
        private void LateUpdate()
        {
            if (fx == null) return;
            if (isPlaying == false && IsAnyAlive() == false) return;

            Vector3 position = GetCenter();
            float deltaTime = WorldClock.Instance != null ? WorldClock.Instance.DeltaTime : Time.deltaTime;
            if (deltaTime > 0f)
            {
                Vector3 velocity = (position - lastPosition) / deltaTime;
                if (velocity.magnitude > minSpeed)
                {
                    Quaternion look = Quaternion.LookRotation(velocity.normalized);
                    fx.rotation = Quaternion.Slerp(fx.rotation, look, 1f - Mathf.Exp(-turnSpeed * deltaTime));
                }
            }
            fx.position = position;
            lastPosition = position;
        }

        // 새로 추가 : 아직 남은 파티클이 있는지 (Thrust · 월드 공간 파트 포함)
        private bool IsAnyAlive()
        {
            foreach (ParticleSystem part in topParts)
                if (part.IsAlive(true)) return true;
            return false;
        }

        // 처음 한 번 이펙트를 만든다 (보스 밖에 둔다 : 몸 기울기를 안 따라가게)
        private bool CreateFx()
        {
            if (fx != null) return true;
            if (windPrefab == null) return false;

            GameObject instance = Instantiate(windPrefab);
            instance.name = windPrefab.name;
            fx = instance.transform;

            // [변경] 루트 바로 아래 파티클 전부
            System.Collections.Generic.List<ParticleSystem> list = new System.Collections.Generic.List<ParticleSystem>();
            foreach (Transform child in fx)
                if (child.TryGetComponent(out ParticleSystem part)) list.Add(part);
            topParts = list.ToArray();

            streaks = FindParticle("Streaks");
            if (streaks != null)
            {
                streakRenderer = streaks.GetComponent<ParticleSystemRenderer>();
                streakMaterial = streakRenderer != null ? streakRenderer.sharedMaterial : null;
            }

            parts = fx.GetComponentsInChildren<ParticleSystem>(true);
            partColors = new ParticleSystem.MinMaxGradient[parts.Length];
            for (int i = 0; i < parts.Length; i++) partColors[i] = parts[i].main.startColor;
            return true;
        }

        private void OnDestroy()
        {
            if (fx != null) Destroy(fx.gameObject);
        }

        // [변경] 프리팹을 보스 자식으로 (0, 0, 0)에 붙였을 때의 위치 (루트 위치 + offset이 보스 크기 · 방향을 따른다)
        private Vector3 GetCenter()
        {
            return controller.transform.TransformPoint(windPrefab.transform.localPosition + offset);
        }

        // 새로 추가 : 보스 자식으로 붙였을 때의 크기 (프리팹 루트 크기 × 보스 크기) × 배율
        private Vector3 GetScale()
        {
            return Vector3.Scale(windPrefab.transform.localScale, controller.transform.lossyScale) * fxScale;
        }

        // 새로 추가 : 평소 = 프리팹 색 그대로 / 발악 = 원래 색 × rageColor (알파 유지. 그라데이션 색은 그대로)
        private void ApplyColor(bool isRage)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                ParticleSystem.MinMaxGradient color = partColors[i];
                if (isRage)
                {
                    if (color.mode == ParticleSystemGradientMode.Color)
                        color = new ParticleSystem.MinMaxGradient(Multiply(color.color, rageColor));
                    else if (color.mode == ParticleSystemGradientMode.TwoColors)
                        color = new ParticleSystem.MinMaxGradient(Multiply(color.colorMin, rageColor), Multiply(color.colorMax, rageColor));
                }

                ParticleSystem.MainModule main = parts[i].main;
                main.startColor = color;
            }
        }

        private static Color Multiply(Color color, Color tint)
        {
            return new Color(color.r * tint.r, color.g * tint.g, color.b * tint.b, color.a);
        }

        private ParticleSystem FindParticle(string childName)
        {
            Transform child = fx.Find(childName);
            return child != null ? child.GetComponent<ParticleSystem>() : null;
        }
    }
}
// ===== 새로 추가 끝 =====
