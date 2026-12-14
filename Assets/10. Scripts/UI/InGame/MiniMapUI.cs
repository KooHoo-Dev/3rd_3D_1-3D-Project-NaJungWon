using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (회전 미니맵, 메가봉크 방식) =====
namespace PROJECT3D
{
    // 미니맵 (MiniMap 오브젝트에 붙인다)
    //  - 내 위치는 항상 정가운데 (PlayerIcon은 가운데에 고정해 두기만 한다)
    //  - 카메라가 바라보는 쪽이 항상 위 : 카메라를 돌리면 아이콘 / 동서남북이 같이 돈다
    //  - 회복 / 자석 제단(Structure.Actives)을 내 위치 기준 방향 / 거리로 표시. 범위 밖이면 가장자리에 붙인다
    //  - BS Project는 위에서 찍는 카메라 + RenderTexture였지만, 아이콘만 그리면 돼서 UI 좌표 계산으로 그린다
    //    (카메라 / 레이어가 따로 필요 없고, 범위 밖 제단도 가장자리에 보여줄 수 있다)
    //  - [변경] 맵 : 에디터에서 위에서 한 번 찍어 둔 사진(MapImage)을 아이콘과 같은 계산으로 옮기고 돌린다 (게임 중 카메라 없음)
    //  - [변경] UI Gallery "원형 미니맵" 효과
    //    · 아이콘 위계 : 보스는 가장 크고 다른 모양(마름모), 제단은 보통
    //    · 범위 밖 : 가장자리에 붙으면서 작아지고, 바깥쪽을 가리키는 쐐기가 붙는다
    //    · 새 아이콘 : 살짝 튀어나오며 생긴다 (0 → 1.15 → 1)
    //    · 보스 제단이 생기거나 보스가 나오면 그 자리에서 파동이 한 번 퍼진다
    public class MiniMapUI : MonoBehaviour
    {
        [Header("연결")]
        [SerializeField] private RectTransform iconRoot;          // 아이콘 부모 (마스크 안. 크기의 절반 = 미니맵 반지름)
        [SerializeField] private RectTransform directionRoot;     // 동서남북 묶음 (통째로 돈다)
        [SerializeField] private RectTransform[] directionTexts;  // 동서남북 글자 (글자는 똑바로 세운다)
        [SerializeField] private Image structureIconTemplate;     // 제단 아이콘 원본 (꺼 둔다. 필요한 만큼 복사해서 쓴다)

        // ===== 새로 추가 : 맵 사진 (PROJECT3D → UI → 5. 미니맵 맵 사진 찍기 가 위에서 찍어 연결한다) =====
        [Header("맵 사진")]
        [SerializeField] private RectTransform mapImage; // 위에서 찍은 맵 (아이콘 아래. 내 위치 · 카메라 방향에 맞춰 옮기고 돌린다)
        [SerializeField] private Vector2 mapCenter;      // 사진 가운데의 월드 x, z
        [SerializeField] private float mapWorldSize;     // 사진 한 변이 덮는 월드 길이(m)
        // ===== 새로 추가 끝 =====

        [Header("표시")]
        [SerializeField] private float mapRange = 60f;            // 미니맵 가장자리까지의 월드 거리(m)
        [SerializeField] private float edgePadding = 12f;         // 범위 밖 아이콘을 가장자리에서 이만큼 안쪽에 둔다(픽셀)
        [SerializeField] private Color healColor = new Color(0.3f, 1f, 0.3f);   // 회복 제단
        [SerializeField] private Color magnetColor = new Color(0.8f, 0.4f, 1f); // 자석 제단
        [SerializeField] private Color bossColor = new Color(1f, 0.25f, 0.25f); // 새로 추가 : 보스 제단

        // ===== 새로 추가 : 효과 =====
        [Header("효과")]
        [SerializeField] private Color bossEnemyColor = new Color(1f, 0.1f, 0.35f); // 보스 몹
        [SerializeField] private float bossIconScale = 1.6f;   // 보스 아이콘 크기 (위계 1단계)
        [SerializeField] private float edgeIconScale = 0.8f;   // 범위 밖 아이콘 크기
        [SerializeField] private float edgeWedgeSize = 9f;     // 범위 밖 쐐기 크기(픽셀)
        [SerializeField] private float appearTime = 0.3f;      // 새 아이콘 팝 시간
        [SerializeField] private float pingTime = 0.6f;        // 파동 시간
        [SerializeField] private float pingSize = 70f;         // 파동 최대 지름(픽셀)
        [SerializeField] private Sprite pingSprite;            // 파동 모양 (비우면 미니맵 배경 원 모양)

        // 아이콘 하나 = 아이콘 + 범위 밖 쐐기 + 등장 시간
        private class Marker
        {
            public Image Icon;
            public RectTransform Wedge;
            public float Age;
        }

        private readonly List<Marker> markers = new List<Marker>(); // [변경] structureIcons 대신 (제단 아이콘)
        private Marker bossMarker;  // 보스 몹 아이콘
        private Boss trackedBoss;   // 미니맵에 그리는 보스
        private Image ping;         // 파동 (하나를 다시 쓴다)
        private float pingTimer;
        private Vector3 pingWorldPosition;
        // ===== 새로 추가 끝 =====

        // [변경] structureIcons → markers (아이콘 + 쐐기 + 등장 시간)

        #region UnityMethod

        // ===== 새로 추가 : 보스 / 제단 알림 구독 =====
        private void OnEnable()
        {
            BossIntro.OnFinished += HandleIntroFinished;
            Boss.OnBossHpChanged += HandleBossHpChanged;
            Boss.OnBossDied += HandleBossDied;
            BossAltarStructure.OnOpened += HandleAltarOpened;
        }

        private void OnDisable()
        {
            BossIntro.OnFinished -= HandleIntroFinished;
            Boss.OnBossHpChanged -= HandleBossHpChanged;
            Boss.OnBossDied -= HandleBossDied;
            BossAltarStructure.OnOpened -= HandleAltarOpened;
        }
        // ===== 새로 추가 끝 =====

        private void LateUpdate()
        {
            Player player = LocalPlayer.Instance;
            Camera mainCamera = Camera.main;
            if (player == null || mainCamera == null) return;

            // 카메라가 바라보는 방향(수평 각도)이 미니맵의 위쪽
            float yaw = mainCamera.transform.eulerAngles.y;
            UpdateDirection(yaw);
            UpdateMapImage(player.transform.position, yaw); // 새로 추가
            UpdateStructureIcons(player.transform.position, yaw);
            UpdateBossIcon(player.transform.position, yaw); // 새로 추가
            UpdatePing(player.transform.position, yaw);     // 새로 추가
        }

        #endregion

        #region 내부 설정

        // 동서남북 묶음을 카메라 각도만큼 돌리고, 글자는 반대로 돌려 똑바로 세운다
        private void UpdateDirection(float yaw)
        {
            directionRoot.localEulerAngles = new Vector3(0f, 0f, yaw);
            for (int i = 0; i < directionTexts.Length; i++)
            {
                directionTexts[i].localEulerAngles = new Vector3(0f, 0f, -yaw);
            }
        }

        // 새로 추가 : 맵 사진을 내 위치 기준으로 옮기고 카메라 각도만큼 돌린다 (아이콘과 같은 계산 ToMap)
        private void UpdateMapImage(Vector3 center, float yaw)
        {
            if (mapImage == null || mapWorldSize <= 0f) return;

            float pixelPerMeter = iconRoot.rect.width * 0.5f / mapRange;
            mapImage.sizeDelta = Vector2.one * (mapWorldSize * pixelPerMeter);
            mapImage.anchoredPosition = ToMap(new Vector3(mapCenter.x, 0f, mapCenter.y), center, yaw);
            mapImage.localEulerAngles = new Vector3(0f, 0f, yaw);
        }

        // 제단마다 아이콘 하나씩 (남는 아이콘은 끈다)
        private void UpdateStructureIcons(Vector3 center, float yaw)
        {
            int count = Structure.Actives.Count;
            for (int i = 0; i < count; i++)
            {
                Structure structure = Structure.Actives[i];
                Marker marker = GetMarker(i);
                Color color = structure.Def != null ? GetColor(structure.Def.Type) : Color.white; // [변경] 표 줄이 없는 구조물(보스 제단)도 안전하게
                PlaceMarker(marker, structure.transform.position, center, yaw, color, 1f); // [변경] 위치 · 범위 밖 · 팝을 PlaceMarker로
            }

            for (int i = count; i < markers.Count; i++)
            {
                if (markers[i].Icon.gameObject.activeSelf) markers[i].Icon.gameObject.SetActive(false);
                if (markers[i].Wedge.gameObject.activeSelf) markers[i].Wedge.gameObject.SetActive(false);
            }
        }

        // ===== 새로 추가 : 아이콘 놓기 · 보스 아이콘 · 파동 =====

        // 월드 위치 → 미니맵 좌표. 범위 밖이면 가장자리 + 쐐기, 처음 켜지면 팝
        private void PlaceMarker(Marker marker, Vector3 worldPosition, Vector3 center, float yaw, Color color, float scale)
        {
            float radius = iconRoot.rect.width * 0.5f;
            Vector2 position = ToMap(worldPosition, center, yaw);

            float maxDistance = radius - edgePadding;
            bool isOutside = position.magnitude > maxDistance;
            if (isOutside) position = position.normalized * maxDistance; // 범위 밖이면 그 방향의 가장자리에

            if (marker.Icon.gameObject.activeSelf == false)
            {
                marker.Icon.gameObject.SetActive(true);
                marker.Age = 0f; // 새로 생김 → 팝
            }
            marker.Age += Time.unscaledDeltaTime;

            marker.Icon.rectTransform.anchoredPosition = position;
            marker.Icon.rectTransform.localScale = Vector3.one * (scale * GetAppearScale(marker.Age) * (isOutside ? edgeIconScale : 1f));
            marker.Icon.color = color;

            // 쐐기 : 아이콘보다 바깥쪽, 바깥을 가리키게
            if (marker.Wedge.gameObject.activeSelf != isOutside) marker.Wedge.gameObject.SetActive(isOutside);
            if (isOutside)
            {
                Vector2 direction = position.normalized;
                marker.Wedge.anchoredPosition = position + direction * (edgeWedgeSize + 2f);
                marker.Wedge.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 45f);
                marker.Wedge.GetComponent<Image>().color = color;
            }
        }

        // 지금 보스가 있으면 큰 마름모 아이콘
        private void UpdateBossIcon(Vector3 center, float yaw)
        {
            bool hasBoss = trackedBoss != null && trackedBoss.gameObject.activeInHierarchy && trackedBoss.Stat.IsDead == false;
            if (hasBoss == false)
            {
                if (bossMarker != null)
                {
                    bossMarker.Icon.gameObject.SetActive(false);
                    bossMarker.Wedge.gameObject.SetActive(false);
                }
                return;
            }

            if (bossMarker == null)
            {
                bossMarker = CreateMarker();
                bossMarker.Icon.transform.localEulerAngles = new Vector3(0f, 0f, 45f); // 마름모 (제단 아이콘과 모양으로 구분)
                bossMarker.Icon.transform.SetAsLastSibling(); // 가장 위에 그린다
            }
            PlaceMarker(bossMarker, trackedBoss.transform.position, center, yaw, bossEnemyColor, bossIconScale);
        }

        // 파동 : 0.4 → 1.6배로 커지며 흐려진다 (한 번만)
        private void UpdatePing(Vector3 center, float yaw)
        {
            if (ping == null || pingTimer <= 0f) return;

            pingTimer -= Time.unscaledDeltaTime;
            float t = 1f - Mathf.Clamp01(pingTimer / pingTime);
            float ease = 1f - (1f - t) * (1f - t); // easeOutQuad

            float radius = iconRoot.rect.width * 0.5f;
            Vector2 position = ToMap(pingWorldPosition, center, yaw);
            if (position.magnitude > radius - edgePadding) position = position.normalized * (radius - edgePadding);

            ping.rectTransform.anchoredPosition = position;
            ping.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.6f, ease);
            Color color = ping.color;
            color.a = 1f - ease;
            ping.color = color;
            if (pingTimer <= 0f) ping.gameObject.SetActive(false);
        }

        private void PlayPing(Vector3 worldPosition, Color color)
        {
            if (ping == null)
            {
                GameObject go = new GameObject("Ping", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(iconRoot, false);
                ping = go.GetComponent<Image>();
                ping.raycastTarget = false;
                ping.sprite = pingSprite != null ? pingSprite : GetBackgroundSprite();
                ping.rectTransform.sizeDelta = new Vector2(pingSize, pingSize);
            }
            ping.transform.SetSiblingIndex(mapImage != null ? mapImage.GetSiblingIndex() + 1 : 0); // [변경] 맵 사진 위, 아이콘보다 아래
            ping.color = color;
            ping.gameObject.SetActive(true);
            pingWorldPosition = worldPosition;
            pingTimer = pingTime;
        }

        // 월드 → 카메라 기준 방향 → 픽셀
        private Vector2 ToMap(Vector3 worldPosition, Vector3 center, float yaw)
        {
            float radius = iconRoot.rect.width * 0.5f;
            float pixelPerMeter = radius / mapRange;
            Vector3 offset = worldPosition - center;
            offset.y = 0f;
            Vector3 local = Quaternion.Euler(0f, -yaw, 0f) * offset;
            return new Vector2(local.x, local.z) * pixelPerMeter;
        }

        // 등장 팝 : 0 → 1.15 → 1 (ease-out-back 느낌)
        private float GetAppearScale(float age)
        {
            if (age >= appearTime) return 1f;
            float t = age / appearTime;
            if (t < 0.6f) return Mathf.Lerp(0f, 1.15f, 1f - (1f - t / 0.6f) * (1f - t / 0.6f));
            return Mathf.Lerp(1.15f, 1f, (t - 0.6f) / 0.4f);
        }

        // [변경] GetIcon → GetMarker : index번 아이콘 (모자라면 원본을 복사해서 늘린다)
        private Marker GetMarker(int index)
        {
            while (markers.Count <= index) markers.Add(CreateMarker());
            return markers[index];
        }

        private Marker CreateMarker()
        {
            Image icon = Instantiate(structureIconTemplate, iconRoot);
            icon.transform.SetSiblingIndex(structureIconTemplate.transform.GetSiblingIndex()); // 내 위치 아이콘보다 아래에 그리도록
            icon.gameObject.SetActive(false);

            // 쐐기 : 작은 사각형을 45도 돌려 바깥쪽 모서리가 방향을 가리키게
            GameObject wedge = new GameObject("Wedge", typeof(RectTransform), typeof(Image));
            wedge.transform.SetParent(iconRoot, false);
            wedge.GetComponent<Image>().raycastTarget = false;
            RectTransform wedgeRect = wedge.GetComponent<RectTransform>();
            wedgeRect.sizeDelta = new Vector2(edgeWedgeSize, edgeWedgeSize);
            wedge.SetActive(false);

            return new Marker { Icon = icon, Wedge = wedgeRect };
        }

        private Sprite GetBackgroundSprite()
        {
            Image background = iconRoot.parent != null ? iconRoot.parent.GetComponent<Image>() : null;
            return background != null ? background.sprite : null;
        }

        private void HandleIntroFinished(BossIntro intro)
        {
            if (intro.TryGetComponent(out Boss boss) == false) return;
            trackedBoss = boss;
            PlayPing(boss.transform.position, bossEnemyColor);
        }

        private void HandleBossHpChanged(Boss boss)
        {
            if (trackedBoss == null && boss.Stat.IsDead == false) trackedBoss = boss; // 등장 연출 없이 나온 보스
        }

        private void HandleBossDied(Boss boss)
        {
            if (trackedBoss == boss) trackedBoss = null;
        }

        private void HandleAltarOpened(BossAltarStructure altar)
        {
            PlayPing(altar.transform.position, bossColor);
        }

        // ===== 새로 추가 끝 =====

        private Color GetColor(StructureType type)
        {
            if (type == StructureType.Heal) return healColor;
            if (type == StructureType.Magnet) return magnetColor;
            if (type == StructureType.Boss) return bossColor; // 새로 추가
            return Color.white;
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
