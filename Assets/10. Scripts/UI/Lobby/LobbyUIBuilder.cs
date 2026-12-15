using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
#endif

namespace PROJECT3D
{
    // 로비 화면 GUI를 코드로 만드는 에디터 툴 (나무 게시판에 양피지 의뢰서가 꽂힌 모양)
    // 빈 GameObject에 붙이고 컴포넌트 우클릭 → 1. Build UI
    // 화면을 만든 뒤 LobbyManager / 패널 / 칸 스크립트를 붙이고 참조까지 연결한다
    public class LobbyUIBuilder : MonoBehaviour
    {
        [SerializeField] private TMP_FontAsset font; // 한글 폰트 (비워두면 FontPath에서 찾는다)

#if UNITY_EDITOR
        private const string RootName = "Lobby UI";
        private const int PartySlotCount = 4;
        private static readonly Vector2 ReferenceResolution = new Vector2(1920, 1080);

        private const string FontPath = "Assets/99. External Assets/Font/Noto_Serif_KR/NotoSerifKR-Bold SDF.asset";
        private const string SpriteFolder = "Assets/00. 3D Game/UI/Lobby/";
        private const float SpriteScale = 0.5f; // 이미지는 화면에 보이는 크기의 2배로 만들어 두었다 (배경 · 게시판만 1배)

        private static readonly Color InkColor = new Color(0.17f, 0.11f, 0.08f);            // 양피지 위 글자
        private static readonly Color FadedInkColor = new Color(0.38f, 0.27f, 0.20f);       // 작은 이름표 글자
        private static readonly Color CostColor = new Color(0.55f, 0.28f, 0.02f);           // 비용
        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.6f);
        private static readonly Color NoticeColor = new Color(0.90f, 0.88f, 0.85f);         // 평소 양피지 (조금 어둡게)
        private static readonly Color NoticePressedColor = new Color(0.68f, 0.62f, 0.55f);
        private static readonly Color NoticeDisabledColor = new Color(0.62f, 0.58f, 0.53f); // 못 사는 상점 칸

        // 만든 것들을 연결 단계에서 쓰기 위해 잠깐 들고 있는다
        private TMP_Text goldText;
        private PartySlotUI[] partySlots;
        private Button shopButton;
        private Button optionButton;
        private Button startButton;
        private Button backButton;
        private CharacterSelectPanel characterSelectPanel;
        private ShopPanel shopPanel;
        private GameObject optionPanel;
        private Button optionCloseButton;

        #region 외부 설정

        [ContextMenu("1. Build UI")]
        private void BuildUI()
        {
            if (GameObject.Find(RootName) != null)
            {
                Debug.LogWarning($"[LobbyUIBuilder] '{RootName}'가 이미 있습니다. 먼저 2. Clear UI를 실행하세요");
                return;
            }

            FindFontIfEmpty();
            CreateEventSystemIfMissing();

            Transform canvas = CreateCanvas();
            CreateBackground(canvas);
            CreateSign(canvas);
            CreateGold(canvas);
            CreatePartySlots(canvas);
            CreateBottomButtons(canvas);
            CreateCharacterPopup(canvas);
            CreateShopPopup(canvas);
            CreateOptionPopup(canvas);

            LinkLobbyManager(canvas.gameObject);

            // 창은 처음에 닫혀 있다
            characterSelectPanel.gameObject.SetActive(false);
            shopPanel.gameObject.SetActive(false);
            optionPanel.SetActive(false);

            Undo.RegisterCreatedObjectUndo(canvas.gameObject, "Build Lobby UI");
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
            Debug.Log("[LobbyUIBuilder] 로비 UI 생성 완료");
        }

        [ContextMenu("2. Clear UI")]
        private void ClearUI()
        {
            GameObject root = GameObject.Find(RootName);
            if (root == null)
            {
                Debug.Log($"[LobbyUIBuilder] 지울 '{RootName}'가 없습니다");
                return;
            }

            Undo.DestroyObjectImmediate(root);
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
            Debug.Log($"[LobbyUIBuilder] '{RootName}' 삭제");
        }

        #endregion

        #region 내부 설정

        #region 영역 - 기본 화면

        private Transform CreateCanvas()
        {
            GameObject go = new GameObject(RootName, typeof(RectTransform));
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // 어떤 비율에서도 1920x1080 안의 내용은 잘리지 않는다

            go.AddComponent<GraphicRaycaster>();
            return go.transform;
        }

        // 나무 벽. 화면 비율이 달라도 꽉 채우고 넘치는 부분은 잘린다
        private void CreateBackground(Transform canvas)
        {
            Image image = NewImage("Background", canvas, "Lobby_Background", 1f);
            AspectRatioFitter fitter = image.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;
        }

        // 위쪽에 매달린 간판
        private void CreateSign(Transform canvas)
        {
            Image image = NewImage("Sign", canvas, "Lobby_Sign");
            Place(image.rectTransform, new Vector2(0.5f, 1f), Vector2.zero);
        }

        // 우측 상단 골드 (동전은 이미지에 그려져 있다)
        private void CreateGold(Transform canvas)
        {
            Image note = NewImage("GoldNote", canvas, "UI_Note_Gold");
            Place(note.rectTransform, new Vector2(1f, 1f), new Vector2(-62f, -34f));

            goldText = NewText("GoldText", note.transform, "0", 34, TextAlignmentOptions.Center);
            SetBox(goldText.rectTransform, new Vector2(28f, -2f), new Vector2(200f, 50f));
        }

        // 가운데 게시판에 용병 포스터 4장
        private void CreatePartySlots(Transform canvas)
        {
            Image board = NewImage("PartySlots", canvas, "Lobby_Board", 1f);
            board.rectTransform.anchoredPosition = new Vector2(0f, 6f);

            float[] angles = { 1.2f, -1f, 0.8f, -1.4f };
            partySlots = new PartySlotUI[PartySlotCount];
            for (int i = 0; i < PartySlotCount; i++)
            {
                partySlots[i] = CreatePartySlot(board.transform, i);
                RectTransform rect = partySlots[i].GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(-573f + i * 382f, 4f);
                rect.localEulerAngles = new Vector3(0f, 0f, angles[i % angles.Length]);
            }
        }

        private PartySlotUI CreatePartySlot(Transform parent, int index)
        {
            Button button = NewNoticeButton($"PartySlot_{index}", parent, $"UI_Poster_{index}");
            GameObject slot = button.gameObject;

            // 빈 칸 : "용병 모집" (글자까지 이미지)
            GameObject emptyRoot = NewImage("EmptyRoot", slot.transform, "UI_Poster_Empty").gameObject;

            // 플레이어가 있을 때 : 플레이어 이름 / 캐릭터 그림 / 캐릭터 이름 / 도장
            GameObject characterRoot = NewUI("CharacterRoot", slot.transform);
            Stretch(characterRoot.GetComponent<RectTransform>(), 0f);

            TMP_Text playerName = NewText("PlayerNameText", characterRoot.transform, "Player", 32, TextAlignmentOptions.Center);
            SetBox(playerName.rectTransform, new Vector2(0f, 178f), new Vector2(260f, 46f));

            Image frame = NewImage("Frame", characterRoot.transform, "UI_Frame_Poster");
            frame.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            Image icon = NewIcon("CharacterIcon", frame.transform, new Vector2(0f, -27f), new Vector2(230f, 230f));

            TMP_Text unitName = NewText("UnitNameText", characterRoot.transform, "캐릭터", 38, TextAlignmentOptions.Center);
            SetBox(unitName.rectTransform, new Vector2(0f, -177f), new Vector2(200f, 56f));

            Image seal = NewImage("Seal", characterRoot.transform, "UI_Wax_Seal");
            SetBox(seal.rectTransform, new Vector2(106f, -190f), new Vector2(72f, 72f));

            characterRoot.SetActive(false);

            // 연결
            PartySlotUI ui = slot.AddComponent<PartySlotUI>();
            SerializedObject so = new SerializedObject(ui);
            SetField(so, "button", button);
            SetField(so, "emptyRoot", emptyRoot);
            SetField(so, "characterRoot", characterRoot);
            SetField(so, "characterIcon", icon);
            SetField(so, "unitNameText", unitName);
            SetField(so, "playerNameText", playerName);
            so.ApplyModifiedPropertiesWithoutUndo();
            return ui;
        }

        // 하단 버튼 : 좌측 [능력치 업그레이드] [옵션], 우측 [나가기] [시작하기] (글자까지 이미지)
        private void CreateBottomButtons(Transform canvas)
        {
            shopButton = CreateNoteButton("ShopButton", canvas, "UI_Note_Shop", 0f, 100f, 48f, 0.8f);
            optionButton = CreateNoteButton("OptionButton", canvas, "UI_Note_Option", 0f, 500f, 48f, -1f);
            backButton = CreateNoteButton("BackButton", canvas, "UI_Note_Back", 1f, -420f, 48f, 1f);
            startButton = CreateNoteButton("StartButton", canvas, "UI_Note_Start", 1f, -48f, 40f, -1.2f);
        }

        // side : 0 = 좌측 하단, 1 = 우측 하단 기준
        private Button CreateNoteButton(string name, Transform canvas, string spriteName, float side, float x, float y, float angle)
        {
            Button button = NewNoticeButton(name, canvas, spriteName);
            RectTransform rect = button.GetComponent<RectTransform>();
            Place(rect, new Vector2(side, 0f), new Vector2(x, y));
            rect.localEulerAngles = new Vector3(0f, 0f, angle);
            return button;
        }

        #endregion

        #region 영역 - 창 (캐릭터 선택 / 상점 / 옵션)

        private void CreateCharacterPopup(Transform canvas)
        {
            GameObject popup = CreateWindow(canvas, "CharacterPopup", "UI_Window_Character", out Transform window, out Button closeButton);
            CharacterSlotUI template = CreateCharacterSlotTemplate(window);
            Transform grid = CreateGrid(window, template.GetComponent<RectTransform>().sizeDelta, new Vector2(30f, 0f), 2, 130f);

            characterSelectPanel = popup.AddComponent<CharacterSelectPanel>();
            SerializedObject so = new SerializedObject(characterSelectPanel);
            SetField(so, "slotPrefab", template);
            SetField(so, "slotParent", grid);
            SetField(so, "closeButton", closeButton);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 캐릭터 칸 견본 (꺼둔 채로 두고 CharacterSelectPanel이 복사해서 쓴다)
        private CharacterSlotUI CreateCharacterSlotTemplate(Transform parent)
        {
            Button button = NewNoticeButton("CharacterSlotTemplate", parent, "UI_Slip_Character");
            GameObject slot = button.gameObject;

            Image frame = NewImage("Frame", slot.transform, "UI_Frame_Character");
            frame.rectTransform.anchoredPosition = new Vector2(0f, 88f);
            Image icon = NewIcon("Icon", frame.transform, Vector2.zero, new Vector2(300f, 334f));

            TMP_Text nameText = NewText("NameText", slot.transform, "이름", 42, TextAlignmentOptions.Center);
            SetBox(nameText.rectTransform, new Vector2(0f, -126f), new Vector2(260f, 60f));

            TMP_Text hpText = CreateStatColumn(slot.transform, "Hp", "체력", -104f);
            TMP_Text damageText = CreateStatColumn(slot.transform, "Damage", "공격력", 0f);
            TMP_Text defenseText = CreateStatColumn(slot.transform, "Defense", "방어력", 104f);

            // 선택 표시 : 밀랍 도장
            Image selectedMark = NewImage("SelectedMark", slot.transform, "UI_Wax_Seal");
            selectedMark.rectTransform.anchoredPosition = new Vector2(132f, -104f);

            CharacterSlotUI ui = slot.AddComponent<CharacterSlotUI>();
            SerializedObject so = new SerializedObject(ui);
            SetField(so, "button", button);
            SetField(so, "icon", icon);
            SetField(so, "nameText", nameText);
            SetField(so, "hpText", hpText);
            SetField(so, "damageText", damageText);
            SetField(so, "defenseText", defenseText);
            SetField(so, "selectedMark", selectedMark.gameObject);
            so.ApplyModifiedPropertiesWithoutUndo();

            slot.SetActive(false);
            return ui;
        }

        // 능력치 이름 / 값 한 칸. 값 글자를 돌려준다
        private TMP_Text CreateStatColumn(Transform parent, string name, string label, float x)
        {
            TMP_Text labelText = NewText(name + "Label", parent, label, 22, TextAlignmentOptions.Center);
            labelText.color = FadedInkColor;
            SetBox(labelText.rectTransform, new Vector2(x, -182f), new Vector2(100f, 32f));

            TMP_Text valueText = NewText(name + "Text", parent, "0", 30, TextAlignmentOptions.Center);
            SetBox(valueText.rectTransform, new Vector2(x, -218f), new Vector2(100f, 42f));
            return valueText;
        }

        private void CreateShopPopup(Transform canvas)
        {
            GameObject popup = CreateWindow(canvas, "ShopPopup", "UI_Window_Shop", out Transform window, out Button closeButton);
            ShopSlotUI template = CreateShopSlotTemplate(window);
            Transform grid = CreateGrid(window, template.GetComponent<RectTransform>().sizeDelta, new Vector2(0f, 4f), 5, 142f);

            shopPanel = popup.AddComponent<ShopPanel>();
            SerializedObject so = new SerializedObject(shopPanel);
            SetField(so, "slotPrefab", template);
            SetField(so, "slotParent", grid);
            SetField(so, "closeButton", closeButton);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 상점 칸 견본 : 아이콘 / 이름 / 단계 / 수치 / 비용, 칸 전체가 구매 버튼
        private ShopSlotUI CreateShopSlotTemplate(Transform parent)
        {
            Button buyButton = NewNoticeButton("ShopSlotTemplate", parent, "UI_Slip_Shop_1");
            GameObject slot = buyButton.gameObject;

            Image iconBack = NewImage("IconBack", slot.transform, "UI_Badge"); // 흰 아이콘도 보이도록 어두운 원판
            iconBack.rectTransform.anchoredPosition = new Vector2(0f, 50f);
            Image icon = NewIcon("Icon", iconBack.transform, Vector2.zero, new Vector2(54f, 54f));

            TMP_Text nameText = NewText("NameText", slot.transform, "스탯", 23, TextAlignmentOptions.Center);
            SetBox(nameText.rectTransform, new Vector2(0f, -4f), new Vector2(180f, 32f));

            TMP_Text valueText = NewText("ValueText", slot.transform, "0 → 10", 20, TextAlignmentOptions.Center);
            SetBox(valueText.rectTransform, new Vector2(0f, -31f), new Vector2(180f, 28f));

            TMP_Text levelText = NewText("LevelText", slot.transform, "○○○○○", 16, TextAlignmentOptions.Center);
            SetBox(levelText.rectTransform, new Vector2(0f, -54f), new Vector2(180f, 22f));

            TMP_Text costText = NewText("CostText", slot.transform, "100", 23, TextAlignmentOptions.Center);
            costText.color = CostColor;
            SetBox(costText.rectTransform, new Vector2(0f, -78f), new Vector2(180f, 30f));

            ShopSlotUI ui = slot.AddComponent<ShopSlotUI>();
            SerializedObject so = new SerializedObject(ui);
            SetField(so, "buyButton", buyButton);
            SetField(so, "icon", icon);
            SetField(so, "nameText", nameText);
            SetField(so, "levelText", levelText);
            SetField(so, "valueText", valueText);
            SetField(so, "costText", costText);
            so.ApplyModifiedPropertiesWithoutUndo();

            slot.SetActive(false);
            return ui;
        }

        private void CreateOptionPopup(Transform canvas)
        {
            optionPanel = CreateWindow(canvas, "OptionPopup", "UI_Window_Option", out Transform window, out optionCloseButton);

            TMP_Text body = NewText("BodyText", window, "준비 중입니다", 32, TextAlignmentOptions.Center);
            SetBox(body.rectTransform, Vector2.zero, new Vector2(600f, 120f));
        }

        // 화면 전체를 어둡게 덮는 막 + 가운데 양피지 창 (제목은 이미지에 그려져 있다) + 우측 상단 닫기 도장
        private GameObject CreateWindow(Transform canvas, string name, string spriteName, out Transform window, out Button closeButton)
        {
            GameObject popup = NewUI(name, canvas);
            popup.AddComponent<Image>().color = DimColor;
            Stretch(popup.GetComponent<RectTransform>(), 0f);

            window = NewImage("Window", popup.transform, spriteName).transform;

            closeButton = NewNoticeButton("CloseButton", window, "UI_Wax_Close");
            RectTransform rect = closeButton.GetComponent<RectTransform>();
            Place(rect, new Vector2(1f, 1f), new Vector2(-34f, -34f));
            rect.sizeDelta = new Vector2(76f, 76f);
            return popup;
        }

        // 창 안의 쪽지 배치 영역 (제목 아래부터)
        private Transform CreateGrid(Transform window, Vector2 cellSize, Vector2 spacing, int columnCount, float topSpace)
        {
            GameObject go = NewUI("Grid", window);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(30f, 30f);
            rect.offsetMax = new Vector2(-30f, -topSpace);

            NoticeGridLayout grid = go.AddComponent<NoticeGridLayout>();
            grid.cellSize = cellSize;
            grid.spacing = spacing;
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columnCount;
            return go.transform;
        }

        #endregion

        #region 연결

        private void LinkLobbyManager(GameObject root)
        {
            LobbyManager manager = root.AddComponent<LobbyManager>();
            SerializedObject so = new SerializedObject(manager);
            SetArray(so, "partySlots", partySlots);
            SetField(so, "characterSelectPanel", characterSelectPanel);
            SetField(so, "shopPanel", shopPanel);
            SetField(so, "optionPanel", optionPanel);
            SetField(so, "optionCloseButton", optionCloseButton);
            SetField(so, "goldText", goldText);
            SetField(so, "shopButton", shopButton);
            SetField(so, "optionButton", optionButton);
            SetField(so, "startButton", startButton);
            SetField(so, "backButton", backButton);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SetField(SerializedObject so, string fieldName, Object value)
        {
            SerializedProperty property = so.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogError($"[LobbyUIBuilder] {so.targetObject.GetType().Name}에 '{fieldName}' 필드가 없습니다");
                return;
            }
            property.objectReferenceValue = value;
        }

        private void SetArray(SerializedObject so, string fieldName, Object[] values)
        {
            SerializedProperty property = so.FindProperty(fieldName);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private void CreateEventSystemIfMissing()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;

            GameObject go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Undo.RegisterCreatedObjectUndo(go, "Create EventSystem");
            Debug.LogWarning("[LobbyUIBuilder] EventSystem이 없어서 새로 만들었습니다");
        }

        #endregion

        #region 도우미

        // 인스펙터에서 폰트를 안 넣었으면 프로젝트 폰트를 쓴다
        private void FindFontIfEmpty()
        {
            if (font == null) font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null) Debug.LogWarning("[LobbyUIBuilder] 폰트를 찾지 못해 TMP 기본 폰트를 씁니다");
        }

        private GameObject NewUI(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        // SpriteFolder의 이미지를 화면 크기에 맞춰 만든다 (클릭은 받지 않는다)
        private Image NewImage(string name, Transform parent, string spriteName, float scale = SpriteScale)
        {
            Image image = NewUI(name, parent).AddComponent<Image>();
            image.raycastTarget = false;
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpriteFolder + spriteName + ".png");
            if (image.sprite == null)
            {
                Debug.LogWarning($"[LobbyUIBuilder] 이미지를 찾지 못했습니다 : {spriteName}");
                return image;
            }

            image.rectTransform.sizeDelta = image.sprite.rect.size * scale;
            return image;
        }

        private TMP_Text NewText(string name, Transform parent, string text, float size, TextAlignmentOptions align)
        {
            GameObject go = NewUI(name, parent);
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = align;
            tmp.color = InkColor;
            tmp.raycastTarget = false;
            return tmp;
        }

        // 양피지 이미지 버튼
        private Button NewNoticeButton(string name, Transform parent, string spriteName)
        {
            Image image = NewImage(name, parent, spriteName);
            image.raycastTarget = true;

            Button button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            // 버튼 색은 이미지에 곱해진다. 평소에는 조금 어둡고 마우스를 올리면 원래 밝기
            ColorBlock colors = button.colors;
            colors.normalColor = NoticeColor;
            colors.selectedColor = NoticeColor;
            colors.highlightedColor = Color.white;
            colors.pressedColor = NoticePressedColor;
            colors.disabledColor = NoticeDisabledColor;
            button.colors = colors;
            return button;
        }

        // 데이터로 그림이 정해지는 자리 (부모 가운데 기준)
        private Image NewIcon(string name, Transform parent, Vector2 position, Vector2 size)
        {
            Image image = NewUI(name, parent).AddComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            SetBox(image.rectTransform, position, size);
            return image;
        }

        private void Stretch(RectTransform rect, float padding)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        // 부모 가운데 기준 위치와 크기
        private void SetBox(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        // 부모의 한 지점(anchor)에 같은 지점을 맞춰 붙인다. 예 : (1,0) = 우측 하단
        private void Place(RectTransform rect, Vector2 anchor, Vector2 position)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
        }

        #endregion

        #endregion
#endif
    }
}
