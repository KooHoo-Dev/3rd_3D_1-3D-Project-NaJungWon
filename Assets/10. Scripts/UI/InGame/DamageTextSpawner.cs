using System.Collections.Generic; // 새로 추가
using UnityEngine;

// ===== 새로 추가 : 파일 전체 (몹 피격 데미지 숫자. 3rd-3000 FPS 프로젝트 HitEffectController 기반) =====
namespace PROJECT3D
{
    // 몹이 맞을 때마다 머리 위에 데미지 숫자를 띄운다
    //  - CombatSystem.OnCombatEvent(실제로 데미지가 들어간 뒤 호출)를 구독. 공격 코드는 손대지 않는다
    //  - 위치 = 몹의 HeadUpPivot (없으면 피격 원통 꼭대기) // [변경]
    //  - 색 : 일반 주황 / 치명타 빨강 // [변경]
    //  - 인게임 UI 캔버스(Screen Space)에 이 컴포넌트를 붙인다. 숫자는 이 캔버스 밑에 생긴다
    //  - [변경] UI Gallery "데미지 숫자" : 범주를 크기 · 색 · 모양으로 구분 (일반 / 치명타 / 막힘)
    //           같은 몹에게 연달아 뜨면 이전 숫자를 위로 밀어 올려 겹치지 않게 한다
    [RequireComponent(typeof(Canvas))]
    public class DamageTextSpawner : MonoBehaviour
    {
        [SerializeField] private DamageText damageTextPrefab; // TMP 글자 하나짜리 UI 프리팹
        [SerializeField] private float duration = 0.9f;       // [변경] 0.6 → 0.9 : 떠 있는 시간 (팝 → 상승 → 마지막에 흐려짐)
        [SerializeField] private Color normalColor = new Color(1f, 0.5f, 0f); // [변경] 일반 데미지 : 주황
        [SerializeField] private Color criticalColor = Color.red;              // 새로 추가 : 치명타 : 빨강
        // ===== 새로 추가 : 범주 =====
        [SerializeField] private float criticalScale = 1.35f;                  // 치명타는 크게 + 흔들림
        [SerializeField] private Color blockedColor = new Color(0.7f, 0.7f, 0.75f); // 막힘 (보스 무적 · 체력 잠금) : 회색
        [SerializeField] private float blockedScale = 0.8f;                    // 막힘은 작게
        [SerializeField] private string blockedLabel = "막힘";
        [SerializeField] private float pushPixel = 34f;                        // 새 숫자가 나오면 이전 숫자가 올라가는 높이
        [SerializeField] private float blockedInterval = 0.25f;                // 막힘 글자는 이 간격보다 자주 띄우지 않는다 (연타 도배 방지)

        private readonly List<DamageText> alive = new List<DamageText>(); // 떠 있는 숫자 (밀어 올리기용)
        private float lastBlockedTime = -1f;
        // ===== 새로 추가 끝 =====

        private Canvas canvas;
        private bool isSubscribed;

        #region UnityMethod

        private void Awake()
        {
            canvas = GetComponent<Canvas>();
        }

        private void Start()
        {
            if (CombatSystem.Instance == null) return;
            CombatSystem.Instance.OnCombatEvent += OnHit;
            isSubscribed = true;
        }

        private void OnDestroy()
        {
            if (isSubscribed && CombatSystem.Instance != null)
                CombatSystem.Instance.OnCombatEvent -= OnHit;
        }

        #endregion

        #region 내부 설정

        private void OnHit(CombatEvent combatEvent)
        {
            if (damageTextPrefab == null) return;
            Enemy enemy = combatEvent.Receiver as Enemy;
            if (enemy == null) return; // 몹이 맞을 때만 (플레이어 피격은 HP바로 본다)
            // ===== [변경] 범주 정하기 =====
            //  - 0 이하 : 보스가 무적 · 체력 잠금으로 막은 피격은 "막힘", 이미 죽어서 무시된 피격은 숫자 없음
            bool isBlocked = combatEvent.FinalDamage <= 0;
            if (isBlocked)
            {
                Boss boss = enemy as Boss;
                if (boss == null || boss.Stat.IsDead) return;
                if (Time.unscaledTime - lastBlockedTime < blockedInterval) return;
                lastBlockedTime = Time.unscaledTime;
            }
            // ===== [변경] 끝 =====

            DamageText damageText = ObjectPoolManager.Instance.GetObjectOrNull(damageTextPrefab.gameObject) as DamageText;
            if (damageText == null) return;

            // 풀은 ObjectPoolManager 밑에 만들어지니까, 처음 한 번 캔버스 밑으로 옮긴다 (반납돼도 캔버스 밑에 그대로 남음)
            if (damageText.transform.parent != transform) damageText.transform.SetParent(transform, false);

            // [변경] 몹마다 정해둔 HeadUpPivot 위치 (HP바 등과 같은 기준). 안 넣은 몹은 피격 원통 꼭대기
            Vector3 headPosition = enemy.HitCenter + Vector3.up * enemy.HurtHalfHeight;
            if (enemy.HeadUpPivot != null) headPosition = enemy.HeadUpPivot.position;

            // [변경] 범주별 색 · 크기 · 흔들림 + 같은 몹의 이전 숫자 밀어 올리기
            PushUpAlive(enemy);
            if (isBlocked)
                damageText.Set(canvas, headPosition, blockedLabel, duration, blockedColor, blockedScale, false, enemy);
            else if (combatEvent.IsCritical)
                damageText.Set(canvas, headPosition, combatEvent.FinalDamage.ToString(), duration, criticalColor, criticalScale, true, enemy);
            else
                damageText.Set(canvas, headPosition, combatEvent.FinalDamage.ToString(), duration, normalColor, 1f, false, enemy);
            damageText.gameObject.SetActive(true);
            alive.Add(damageText); // 새로 추가
        }

        // 새로 추가 : 같은 몹 머리 위에 떠 있는 숫자들을 위로 (끝난 숫자는 목록에서 뺀다)
        private void PushUpAlive(object owner)
        {
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                if (alive[i] == null || alive[i].IsAlive == false)
                {
                    alive.RemoveAt(i);
                    continue;
                }
                if (alive[i].Owner == owner) alive[i].PushUp(pushPixel);
            }
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
