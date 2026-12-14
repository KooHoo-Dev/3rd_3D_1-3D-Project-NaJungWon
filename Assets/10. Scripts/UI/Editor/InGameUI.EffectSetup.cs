using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (인게임 UI 효과를 씬에 만들고 연결하는 에디터 메뉴) =====
namespace PROJECT3D
{
    // 3D Game 씬을 열고 PROJECT3D → UI → 1. 인게임 UI 효과 붙이기 → 씬 저장
    //  - 이미 만든 오브젝트는 이름으로 찾아 다시 쓴다 (여러 번 실행해도 겹치지 않는다)
    //  - 만드는 것 :
    //    1. 플레이어 체력 바 : 잔상 · 회복 미리보기 Image + HealthBarTrail + 저체력 화면 테두리
    //    2. 보스 체력 바    : 타이머 바로 아래 (BossHpBarUI)
    //    3. 데미지 숫자     : 떠 있는 시간 0.9초
    //    4. 스킬 칸         : 원형 쿨다운 덮개 + 준비 완료 고리
    //    5. 퀘스트          : QuestInfo에 QuestTrackerUI + 옆 글(배수 · 남은 시간 · 체력 %)
    //    6. 미니맵          : 파동 모양
    //  - 원형 / 테두리 그림은 코드로 만들어 00. 3D Game/UI/Generated 에 저장한다
    public static class InGameUIEffectSetup
    {
        public const string GeneratedFolder = "Assets/00. 3D Game/UI/Generated";
        private const string VignettePath = GeneratedFolder + "/UI_Vignette.png";
        private const string RingPath = GeneratedFolder + "/UI_Ring.png";
        private const string CirclePath = GeneratedFolder + "/UI_Circle.png";
        private const string KoreanFontPath = "Assets/99. External Assets/Font/Noto_Sans_KR/static/NotoSansKR-Regular SDF.asset"; // 새로 추가 : 추가한 UI 글자 폰트

        private static readonly Color TrailColor = new Color(1f, 1f, 1f, 1f);                // [변경] 잔상 : 흰색 (갤러리처럼 순백, 메인 바와 확실히 구분)
        private static readonly Color HealPreviewColor = new Color(0.55f, 1f, 0.6f, 0.55f);  // 회복 미리보기
        private static readonly Color VignetteColor = new Color(0.85f, 0.05f, 0.05f, 1f);    // 저체력 테두리
        private static readonly Color BossBarBgColor = new Color(0.08f, 0.05f, 0.05f, 0.85f);
        private static readonly Color BossFillColor = new Color(0.85f, 0.18f, 0.15f);
        private static readonly Color BossFrameColor = new Color(0.95f, 0.75f, 0.35f);
        private static readonly Color CooldownMaskColor = new Color(0f, 0f, 0f, 0.65f);

        #region 메뉴

        [MenuItem("PROJECT3D/UI/1. 인게임 UI 효과 붙이기")]
        public static void Setup()
        {
            InGameUI inGameUI = Object.FindAnyObjectByType<InGameUI>(FindObjectsInactive.Include);
            if (inGameUI == null)
            {
                Debug.LogError("[InGameUIEffectSetup] 열린 씬에 InGameUI가 없습니다 (3D Game 씬을 여세요)");
                return;
            }

            Sprite vignette = GetOrCreateSprite(VignettePath, CreateVignetteTexture());
            Sprite ring = GetOrCreateSprite(RingPath, CreateRingTexture());
            Sprite circle = GetOrCreateSprite(CirclePath, CreateCircleTexture());
            Transform canvas = inGameUI.transform;

            SetupPlayerHp(canvas, vignette);
            SetupBossHpBar(canvas);
            SetupDamageText();
            SetupSkillSlots(canvas, ring);
            SetupQuest(canvas);
            SetupMiniMap(circle);

            EditorSceneManager.MarkSceneDirty(inGameUI.gameObject.scene);
            Debug.Log("[InGameUIEffectSetup] 인게임 UI 효과 연결 완료 (씬을 저장하세요)");
        }

        #endregion

        #region 1. 플레이어 체력 바

        private static void SetupPlayerHp(Transform canvas, Sprite vignetteSprite)
        {
            Transform hpRoot = canvas.Find("UserInfo/PlayerInfo/PlayerHp");
            Image hpBar = hpRoot != null ? FindComponent<Image>(hpRoot, "Hp_Bar") : null;
            if (hpBar == null)
            {
                Debug.LogError("[InGameUIEffectSetup] UserInfo/PlayerInfo/PlayerHp/Hp_Bar 가 없습니다");
                return;
            }

            // 잔상 → 회복 미리보기 → 메인 바 순서로 겹친다 (메인 바 바로 아래)
            Image trail = GetOrCreateBarCopy(hpBar, "Hp_Trail", TrailColor);
            Image healPreview = GetOrCreateBarCopy(hpBar, "Hp_HealPreview", HealPreviewColor);
            // [변경] 그리는 순서를 이름으로 다시 맞춘다 (아래 → 위) : BG → 잔상 → 회복 미리보기 → 메인 바 → 테두리 → 글자
            string[] order = { "BG", "Hp_Trail", "Hp_HealPreview", "Hp_Bar", "OutLine", "Hp_Text" };
            int index = 0;
            foreach (string childName in order)
            {
                Transform child = hpRoot.Find(childName);
                if (child == null) continue;
                child.SetSiblingIndex(index++);
            }

            // 저체력 화면 테두리 : 클릭 막지 않음
            Transform vignetteTransform = canvas.Find("LowHpVignette");
            if (vignetteTransform == null)
            {
                GameObject go = NewUI("LowHpVignette", canvas);
                Image image = go.AddComponent<Image>();
                image.sprite = vignetteSprite;
                image.color = VignetteColor;
                image.raycastTarget = false;
                go.AddComponent<CanvasGroup>().alpha = 0f;
                Stretch(go.GetComponent<RectTransform>());
                go.transform.SetAsFirstSibling();
                vignetteTransform = go.transform;
            }
            CanvasGroup vignetteGroup = vignetteTransform.GetComponent<CanvasGroup>();
            vignetteGroup.blocksRaycasts = false;
            vignetteGroup.interactable = false;

            // [변경] 캔버스 맨 뒤 → HUD(GameInfo · UserInfo) 바로 위 : 갤러리처럼 HUD 위에 덮어야 보인다
            //        (카드 선택 · 게임 오버 · 옵션 창보다는 아래)
            Transform userInfo = canvas.Find("UserInfo");
            if (userInfo != null)
            {
                int target = userInfo.GetSiblingIndex();
                if (vignetteTransform.GetSiblingIndex() > target) target++; // UserInfo보다 앞이면 빠지면서 UserInfo가 당겨지므로 그대로, 뒤면 +1
                vignetteTransform.SetSiblingIndex(target);
            }

            HealthBarTrail bar = GetOrAdd<HealthBarTrail>(hpRoot.gameObject);
            SerializedObject so = new SerializedObject(bar);
            SetField(so, "fill", hpBar);
            SetField(so, "trail", trail);
            SetField(so, "healPreview", healPreview);
            SetField(so, "lowVignette", vignetteGroup);
            SetField(so, "shakeTarget", hpRoot as RectTransform);
            so.FindProperty("highColor").colorValue = hpBar.color; // [변경] 체력 많을 때 색 = 원래 바 색 (게임 중 바뀐 색은 씬에 저장되지 않는다)
            so.ApplyModifiedProperties();

            PlayerInfoUI playerInfo = canvas.GetComponentInChildren<PlayerInfoUI>(true);
            if (playerInfo != null)
            {
                SerializedObject info = new SerializedObject(playerInfo);
                SetField(info, "hpTrail", bar);
                info.ApplyModifiedProperties();
            }
        }

        // 메인 바와 같은 자리 · 같은 그림의 Filled 바 하나 더
        private static Image GetOrCreateBarCopy(Image source, string name, Color color)
        {
            Transform found = source.transform.parent.Find(name);
            Image image = found != null ? found.GetComponent<Image>() : null;
            if (image == null)
            {
                GameObject go = NewUI(name, source.transform.parent);
                image = go.AddComponent<Image>();
                CopyRect(source.rectTransform, image.rectTransform);
            }

            image.sprite = source.sprite;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = (int)Image.OriginHorizontal.Left;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        #endregion

        #region 2. 보스 체력 바

        // GameInfo/BossHpBar (BossHpBarUI) / Bar (CanvasGroup)
        //   ├─ NameText · RateText
        //   └─ Frame ─ Background / Trail / Fill / AirMark / RageMark
        private static void SetupBossHpBar(Transform canvas)
        {
            Transform gameInfo = canvas.Find("GameInfo");
            TMP_Text timerText = gameInfo != null ? FindComponent<TMP_Text>(gameInfo, "Timer/TimerText") : null;
            if (timerText == null)
            {
                Debug.LogError("[InGameUIEffectSetup] GameInfo/Timer/TimerText 가 없습니다");
                return;
            }

            Transform old = gameInfo.Find("BossHpBar");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject); // 모양을 바꿨을 수 있어 새로 만든다

            // 타이머 글자 아래 (GameInfo 위쪽 가운데 기준)
            RectTransform gameInfoRect = gameInfo as RectTransform;
            Vector3[] corners = new Vector3[4];
            timerText.rectTransform.GetWorldCorners(corners);
            float timerBottom = gameInfoRect.InverseTransformPoint(corners[0]).y - gameInfoRect.rect.yMax;

            GameObject container = NewUI("BossHpBar", gameInfo);
            RectTransform containerRect = container.GetComponent<RectTransform>();
            SetTopCenter(containerRect, new Vector2(0f, timerBottom - 8f), new Vector2(720f, 70f));
            Undo.RegisterCreatedObjectUndo(container, "Boss HP Bar");

            GameObject barRoot = NewUI("Bar", container.transform);
            RectTransform barRootRect = barRoot.GetComponent<RectTransform>();
            Stretch(barRootRect);
            CanvasGroup group = barRoot.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            TMP_FontAsset font = timerText.font; // 한글 폰트 (타이머와 같은 폰트)
            TMP_Text nameText = NewText("NameText", barRoot.transform, "보스", 26, TextAlignmentOptions.Left, font);
            SetRect(nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, 0f), new Vector2(400f, 32f));
            TMP_Text rateText = NewText("RateText", barRoot.transform, "100%", 22, TextAlignmentOptions.Right, font);
            SetRect(rateText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-10f, -4f), new Vector2(200f, 28f));

            // [변경] 플레이어 체력 바(PlayerHp)와 같은 그림 : BG / Hp_Bar / OutLine 스프라이트를 그대로 쓴다
            //  BarArea ─ Background(BG) → Trail(Hp_Bar) → Fill(Hp_Bar) → 눈금 → Frame(OutLine, 맨 위. 무적이면 회색)
            Transform playerHp = canvas.Find("UserInfo/PlayerInfo/PlayerHp");
            Image playerBg = playerHp != null ? FindComponent<Image>(playerHp, "BG") : null;
            Image playerBar = playerHp != null ? FindComponent<Image>(playerHp, "Hp_Bar") : null;
            Image playerOutline = playerHp != null ? FindComponent<Image>(playerHp, "OutLine") : null;
            float barHeight = playerBar != null ? playerBar.rectTransform.rect.height : 20f; // 높이도 플레이어 바와 같게

            GameObject barArea = NewUI("BarArea", barRoot.transform);
            SetRect(barArea.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(0f, barHeight));

            Image background = NewBarImage("Background", barArea.transform, playerBg, BossBarBgColor, false);
            Image trail = NewBarImage("Trail", barArea.transform, playerBar, TrailColor, true);
            Image fill = NewBarImage("Fill", barArea.transform, playerBar, BossFillColor, true);
            RectTransform airMark = NewMark("AirMark", barArea.transform);
            RectTransform rageMark = NewMark("RageMark", barArea.transform);
            Image frameImage = NewBarImage("Frame", barArea.transform, playerOutline, BossFrameColor, false);
            Color frameColor = playerOutline != null ? playerOutline.color : BossFrameColor; // 평소 테두리 색 = 플레이어 테두리 색

            // 새로 추가 : 바 가운데 "현재 / 최대" 체력 (플레이어 Hp_Text와 같은 크기 · 색, 테두리 위)
            TMP_Text playerHpText = playerHp != null ? FindComponent<TMP_Text>(playerHp, "Hp_Text") : null;
            TMP_Text hpText = NewText("HpText", barArea.transform, "0 / 0", playerHpText != null ? playerHpText.fontSize : 18f, TextAlignmentOptions.Center, font);
            if (playerHpText != null) hpText.color = playerHpText.color;
            Stretch(hpText.rectTransform);

            HealthBarTrail bar = barRoot.AddComponent<HealthBarTrail>();
            SerializedObject barSo = new SerializedObject(bar);
            SetField(barSo, "fill", fill);
            SetField(barSo, "trail", trail);
            SetField(barSo, "label", hpText); // 새로 추가 : SetValue가 "현재 / 최대"를 쓴다
            SetField(barSo, "shakeTarget", barRootRect);
            barSo.FindProperty("useHpColor").boolValue = false; // 보스는 빨강 고정 (페이즈 눈금으로 위험을 본다)
            barSo.FindProperty("shakeMaxPixel").floatValue = 4f;
            barSo.ApplyModifiedProperties();

            BossHpBarUI ui = container.AddComponent<BossHpBarUI>();
            SerializedObject so = new SerializedObject(ui);
            SetField(so, "root", barRootRect);
            SetField(so, "canvasGroup", group);
            SetField(so, "bar", bar);
            SetField(so, "nameText", nameText);
            SetField(so, "rateText", rateText);
            SetField(so, "frame", frameImage);
            SetField(so, "airMark", airMark);
            SetField(so, "rageMark", rageMark);
            so.FindProperty("frameColor").colorValue = frameColor; // [변경]
            so.ApplyModifiedProperties();
        }

        // [변경] 플레이어 바의 Image(look)와 같은 스프라이트 · 그리기 방식으로, 부모에 꽉 차게 (플레이어 바처럼 겹쳐 놓는다)
        //  look이 없으면 흰 사각형. 바(isFilled)는 Filled · 가로 · 왼쪽 기준
        private static Image NewBarImage(string name, Transform parent, Image look, Color color, bool isFilled)
        {
            GameObject go = NewUI(name, parent);
            Image image = go.AddComponent<Image>();
            image.color = look != null && isFilled == false ? look.color : color;
            image.raycastTarget = false;
            image.sprite = look != null ? look.sprite : GetWhiteSprite();
            if (look != null)
            {
                image.type = look.type;
                image.pixelsPerUnitMultiplier = look.pixelsPerUnitMultiplier;
                image.preserveAspect = look.preserveAspect;
                image.fillCenter = look.fillCenter;
            }
            if (isFilled)
            {
                image.type = Image.Type.Filled;
                image.fillMethod = Image.FillMethod.Horizontal;
                image.fillOrigin = (int)Image.OriginHorizontal.Left;
            }
            Stretch(go.GetComponent<RectTransform>());
            return image;
        }

        // 페이즈 눈금 : 세로 선 (위치는 BossHpBarUI가 체력 비율로 놓는다)
        private static RectTransform NewMark(string name, Transform parent)
        {
            GameObject go = NewUI(name, parent);
            Image image = go.AddComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0.9f);
            image.raycastTarget = false;
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(3f, 6f); // 바보다 위아래로 3픽셀씩 길게
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        #endregion

        #region 3. 데미지 숫자

        private static void SetupDamageText()
        {
            DamageTextSpawner spawner = Object.FindAnyObjectByType<DamageTextSpawner>(FindObjectsInactive.Include);
            if (spawner == null)
            {
                Debug.LogWarning("[InGameUIEffectSetup] 씬에 DamageTextSpawner가 없습니다");
                return;
            }

            SerializedObject so = new SerializedObject(spawner);
            so.FindProperty("duration").floatValue = 0.9f; // 팝 → 상승 → 마지막 0.25초 흐려짐
            so.ApplyModifiedProperties();
        }

        #endregion

        #region 4. 스킬 칸

        private static void SetupSkillSlots(Transform canvas, Sprite ringSprite)
        {
            Transform skillInfo = canvas.Find("UserInfo/PlayerInfo/SkillInfo");
            if (skillInfo == null)
            {
                Debug.LogError("[InGameUIEffectSetup] UserInfo/PlayerInfo/SkillInfo 가 없습니다");
                return;
            }

            for (int i = 0; i < skillInfo.childCount; i++)
            {
                Transform slot = skillInfo.GetChild(i);
                Image icon = FindComponent<Image>(slot, "Icon");
                HudSlotUI hudSlot = slot.GetComponent<HudSlotUI>();
                if (icon == null || hudSlot == null) continue;

                // 원형 덮개 : 아이콘 바로 위 (글자 아래). 위에서 시작해 반시계로 걷힌다
                Transform maskTransform = slot.Find("CooldownMask");
                Image mask = maskTransform != null ? maskTransform.GetComponent<Image>() : null;
                if (mask == null)
                {
                    GameObject go = NewUI("CooldownMask", slot);
                    mask = go.AddComponent<Image>();
                    CopyRect(icon.rectTransform, mask.rectTransform);
                }
                mask.transform.SetSiblingIndex(icon.transform.GetSiblingIndex() + 1);
                mask.sprite = GetWhiteSprite();
                mask.color = CooldownMaskColor;
                mask.type = Image.Type.Filled;
                mask.fillMethod = Image.FillMethod.Radial360;
                mask.fillOrigin = (int)Image.Origin360.Top;
                mask.fillClockwise = false;
                mask.fillAmount = 0f;
                mask.raycastTarget = false;
                mask.enabled = false;

                // 준비 완료 고리 : 칸보다 살짝 큰 고리, 맨 위
                Transform ringTransform = slot.Find("ReadyRing");
                Image ring = ringTransform != null ? ringTransform.GetComponent<Image>() : null;
                if (ring == null)
                {
                    GameObject go = NewUI("ReadyRing", slot);
                    ring = go.AddComponent<Image>();
                    RectTransform rect = ring.rectTransform;
                    CopyRect(icon.rectTransform, rect);
                    rect.sizeDelta = icon.rectTransform.sizeDelta + new Vector2(14f, 14f);
                }
                ring.transform.SetAsLastSibling();
                ring.sprite = ringSprite;
                ring.color = new Color(1f, 0.95f, 0.6f, 1f);
                ring.raycastTarget = false;
                ring.enabled = false;

                SerializedObject so = new SerializedObject(hudSlot);
                SetField(so, "cooldownMask", mask);
                SetField(so, "readyRing", ring);
                so.ApplyModifiedProperties();
            }
        }

        #endregion

        #region 5. 퀘스트

        private static void SetupQuest(Transform canvas)
        {
            Transform questInfo = canvas.Find("GameInfo/QuestInfo");
            if (questInfo == null)
            {
                Debug.LogError("[InGameUIEffectSetup] GameInfo/QuestInfo 가 없습니다");
                return;
            }

            const float TextWidth = 250f; // 가장 긴 글 "보스를 쓰러뜨려라"가 한 줄에 들어가게
            string[] rowNames = { "Quest_1", "Quest_2" }; // [변경] 버텨라 삭제 : 소환하라 · 쓰러뜨려라 두 줄만

            // [변경] 남는 Quest_3은 끈다
            Transform unusedRow = questInfo.Find("Quest_3");
            if (unusedRow != null) unusedRow.gameObject.SetActive(false);

            QuestTrackerUI tracker = GetOrAdd<QuestTrackerUI>(questInfo.gameObject);
            SerializedObject so = new SerializedObject(tracker);
            SerializedProperty rows = so.FindProperty("rows");
            rows.arraySize = rowNames.Length;

            for (int i = 0; i < rowNames.Length; i++)
            {
                Transform row = questInfo.Find(rowNames[i]);
                if (row == null)
                {
                    Debug.LogError($"[InGameUIEffectSetup] QuestInfo/{rowNames[i]} 가 없습니다");
                    continue;
                }

                Image background = FindComponent<Image>(row, "BG");
                TMP_Text text = FindComponent<TMP_Text>(row, "QuestText");
                Transform check = row.Find("CheckIcon");

                // 글이 길어져도 한 줄 : 글 칸과 배경을 넓힌다 (왼쪽 끝은 그대로)
                if (text != null)
                {
                    RectTransform rect = text.rectTransform;
                    float left = rect.anchoredPosition.x - rect.sizeDelta.x * rect.pivot.x;
                    rect.sizeDelta = new Vector2(TextWidth, rect.sizeDelta.y);
                    rect.anchoredPosition = new Vector2(left + TextWidth * rect.pivot.x, rect.anchoredPosition.y);
                    text.textWrappingMode = TextWrappingModes.NoWrap;
                }
                float rowRight = text != null ? text.rectTransform.anchoredPosition.x + TextWidth * (1f - text.rectTransform.pivot.x) : TextWidth;
                if (background != null)
                {
                    RectTransform rect = background.rectTransform;
                    float width = rowRight + 10f;
                    rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
                    rect.anchoredPosition = new Vector2(width * rect.pivot.x, rect.anchoredPosition.y);
                }

                // 옆 글 : 배경 오른쪽 바깥
                Transform sideTransform = row.Find("SideText");
                TMP_Text side = sideTransform != null ? sideTransform.GetComponent<TMP_Text>() : null;
                if (side == null)
                {
                    side = NewText("SideText", row, "", text != null ? text.fontSize * 0.9f : 24f, TextAlignmentOptions.Left,
                        text != null ? text.font : null);
                }
                TMP_FontAsset korean = GetKoreanFont(); // [변경] 이미 만든 옆 글도 NotoSansKR로
                if (korean != null) side.font = korean;
                SetRect(side.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(rowRight + 20f, 0f), new Vector2(320f, 40f));
                side.textWrappingMode = TextWrappingModes.NoWrap;

                SerializedProperty element = rows.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("Root").objectReferenceValue = row.gameObject;
                element.FindPropertyRelative("Group").objectReferenceValue = GetOrAdd<CanvasGroup>(row.gameObject);
                element.FindPropertyRelative("Background").objectReferenceValue = background;
                element.FindPropertyRelative("CheckIcon").objectReferenceValue = check != null ? check.gameObject : null;
                element.FindPropertyRelative("Text").objectReferenceValue = text;
                element.FindPropertyRelative("SideText").objectReferenceValue = side;
            }

            // [변경] structureManager 연결 삭제 : 퀘스트가 제단 남은 시간을 더 이상 보여 주지 않는다
            so.ApplyModifiedProperties();
        }

        #endregion

        #region 6. 미니맵

        private static void SetupMiniMap(Sprite circleSprite)
        {
            MiniMapUI miniMap = Object.FindAnyObjectByType<MiniMapUI>(FindObjectsInactive.Include);
            if (miniMap == null) return;

            SerializedObject so = new SerializedObject(miniMap);
            SetField(so, "pingSprite", circleSprite);
            so.ApplyModifiedProperties();
        }

        #endregion

        #region 그림 만들기

        // 가장자리만 진한 화면 테두리
        private static Texture2D CreateVignetteTexture()
        {
            const int Size = 256;
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size * 2f - 1f;
                    float v = (y + 0.5f) / Size * 2f - 1f;
                    float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)) * 0.6f + new Vector2(u, v).magnitude * 0.4f;
                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 1.05f, edge));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            texture.Apply();
            return texture;
        }

        // 가는 고리 (준비 완료)
        private static Texture2D CreateRingTexture()
        {
            const int Size = 128;
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float distance = new Vector2(x + 0.5f - Size * 0.5f, y + 0.5f - Size * 0.5f).magnitude / (Size * 0.5f);
                    float alpha = Mathf.Clamp01(1f - Mathf.Abs(distance - 0.9f) / 0.07f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            texture.Apply();
            return texture;
        }

        // 가운데가 옅은 원 (미니맵 파동)
        private static Texture2D CreateCircleTexture()
        {
            const int Size = 128;
            Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float distance = new Vector2(x + 0.5f - Size * 0.5f, y + 0.5f - Size * 0.5f).magnitude / (Size * 0.5f);
                    float alpha = distance > 1f ? 0f : Mathf.Lerp(0.15f, 1f, distance * distance) * Mathf.Clamp01((1f - distance) * 20f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            texture.Apply();
            return texture;
        }

        // 그림이 없을 때만 PNG로 저장하고 스프라이트로 가져온다
        public static Sprite GetOrCreateSprite(string path, Texture2D texture)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite != null)
            {
                Object.DestroyImmediate(texture);
                return sprite;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        #endregion

        #region 도우미

        public static GameObject NewUI(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);
            return go;
        }

        public static TMP_Text NewText(string name, Transform parent, string text, float size, TextAlignmentOptions align, TMP_FontAsset font)
        {
            GameObject go = NewUI(name, parent);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset korean = GetKoreanFont(); // [변경] 추가한 UI는 NotoSansKR-Regular SDF 기준
            if (korean != null) tmp.font = korean;
            else if (font != null) tmp.font = font; // 없으면 넘겨받은 폰트 → 그것도 없으면 TMP 기본 폰트
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        // 새로 추가 : NotoSansKR-Regular SDF (없으면 null + 경고)
        public static TMP_FontAsset GetKoreanFont()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(KoreanFontPath);
            if (font == null) Debug.LogWarning($"[InGameUIEffectSetup] 폰트가 없습니다 : {KoreanFontPath}");
            return font;
        }

        private static T FindComponent<T>(Transform parent, string path) where T : Component
        {
            Transform found = parent.Find(path);
            return found != null ? found.GetComponent<T>() : null;
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T component = go.GetComponent<T>();
            if (component == null) component = Undo.AddComponent<T>(go);
            return component;
        }

        private static void SetField(SerializedObject so, string fieldName, Object value)
        {
            SerializedProperty property = so.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogError($"[InGameUIEffectSetup] {so.targetObject.GetType().Name}에 '{fieldName}' 필드가 없습니다");
                return;
            }
            property.objectReferenceValue = value;
        }

        // 흰 사각 스프라이트 (Filled 바 · 원형 덮개용. Image는 스프라이트가 없으면 Filled가 안 된다)
        public static Sprite GetWhiteSprite()
        {
            return AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        }

        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void SetTopCenter(RectTransform rect, Vector2 position, Vector2 size)
        {
            SetRect(rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), position, size);
        }

        private static void CopyRect(RectTransform source, RectTransform target)
        {
            target.anchorMin = source.anchorMin;
            target.anchorMax = source.anchorMax;
            target.pivot = source.pivot;
            target.anchoredPosition = source.anchoredPosition;
            target.sizeDelta = source.sizeDelta;
            target.localScale = source.localScale;
            target.localRotation = source.localRotation;
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
