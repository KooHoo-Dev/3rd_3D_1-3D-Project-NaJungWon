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
    // 타이틀 화면 GUI를 코드로 만드는 에디터 툴 (나무 게시판에 양피지 의뢰서가 꽂힌 모양)
    // 빈 GameObject에 붙이고 컴포넌트 우클릭 → 1. Build UI
    // 화면을 만든 뒤 TitleManager를 붙이고 버튼까지 연결한다
    public class TitleUIBuilder : MonoBehaviour
    {
        [SerializeField] private TMP_FontAsset font; // 한글 폰트 (비워두면 KoreanFontPath에서 찾는다)

#if UNITY_EDITOR
        private const string RootName = "Title UI";
        private static readonly Vector2 ReferenceResolution = new Vector2(1920, 1080);

        private const string KoreanFontPath = "Assets/99. External Assets/Font/Noto_Sans_KR/static/NotoSansKR-Regular SDF.asset";
        private const string SpriteFolder = "Assets/00. 3D Game/UI/Title/";
        private const float SpriteScale = 0.5f; // 이미지는 화면에 보이는 크기의 2배로 만들어 두었다

        private static readonly Color InkColor = new Color(0.17f, 0.11f, 0.08f);            // 양피지 위 글자
        private static readonly Color VersionColor = new Color(0.93f, 0.89f, 0.80f, 0.75f);
        private static readonly Color NoticeColor = new Color(0.90f, 0.88f, 0.85f);         // 평소 양피지 (조금 어둡게)
        private static readonly Color NoticePressedColor = new Color(0.68f, 0.62f, 0.55f);  // 누르고 있을 때

        #region 외부 설정

        [ContextMenu("1. Build UI")]
        private void BuildUI()
        {
            if (GameObject.Find(RootName) != null)
            {
                Debug.LogWarning($"[TitleUIBuilder] '{RootName}'가 이미 있습니다. 먼저 2. Clear UI를 실행하세요");
                return;
            }

            FindFontIfEmpty();
            CreateEventSystemIfMissing();

            Transform canvas = CreateCanvas();
            CreateBackground(canvas);
            CreateLogo(canvas);
            Button[] buttons = CreateMenuButtons(canvas);
            TMP_Text versionText = CreateVersion(canvas);
            GameObject settingsPanel = CreateSettingsPanel(canvas, out Button settingsCloseButton);

            LinkTitleManager(canvas.gameObject, buttons, settingsPanel, settingsCloseButton, versionText);

            settingsPanel.SetActive(false);

            Undo.RegisterCreatedObjectUndo(canvas.gameObject, "Build Title UI");
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
            Debug.Log("[TitleUIBuilder] 타이틀 UI 생성 완료");
        }

        [ContextMenu("2. Clear UI")]
        private void ClearUI()
        {
            GameObject root = GameObject.Find(RootName);
            if (root == null)
            {
                Debug.Log($"[TitleUIBuilder] 지울 '{RootName}'가 없습니다");
                return;
            }

            Undo.DestroyObjectImmediate(root);
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
            Debug.Log($"[TitleUIBuilder] '{RootName}' 삭제");
        }

        #endregion

        #region 내부 설정

        #region 영역

        private Transform CreateCanvas()
        {
            GameObject go = new GameObject(RootName, typeof(RectTransform));
            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 1f; // 높이 기준 (넓은 화면에서도 로고와 게시판이 겹치지 않는다)

            go.AddComponent<GraphicRaycaster>();
            return go.transform;
        }

        // 화면 비율이 달라도 빈 곳이 없도록 꽉 채우고 넘치는 부분은 잘린다
        private void CreateBackground(Transform canvas)
        {
            Image image = NewImage("Background", canvas, "Title_Background");
            AspectRatioFitter fitter = image.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;
        }

        private void CreateLogo(Transform canvas)
        {
            Image image = NewImage("Logo", canvas, "Title_Logo");
            Place(image.rectTransform, new Vector2(0f, 1f), new Vector2(26f, -40f));
        }

        // 우측 하단 버전. 숫자는 TitleManager가 실행할 때 채운다
        private TMP_Text CreateVersion(Transform canvas)
        {
            TMP_Text version = NewText("VersionText", canvas, "v" + Application.version, 22, TextAlignmentOptions.Right);
            version.color = VersionColor;
            RectTransform rect = version.rectTransform;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(1f, 0f);
            rect.anchoredPosition = new Vector2(-40f, 30f);
            rect.sizeDelta = new Vector2(300f, 40f);
            return version;
        }

        // 0 : 방 생성, 1 : 방 참가, 2 : 설정, 3 : 나가기
        private Button[] CreateMenuButtons(Transform canvas)
        {
            Image board = NewImage("MenuBoard", canvas, "UI_Board");
            Place(board.rectTransform, new Vector2(0f, 0f), new Vector2(112f, 46f));

            string[] names = { "CreateRoomButton", "JoinRoomButton", "SettingsButton", "ExitButton" };
            string[] sprites = { "UI_Notice_CreateRoom", "UI_Notice_JoinRoom", "UI_Notice_Settings", "UI_Notice_Exit" };
            float[] angles = { 1.5f, -1.2f, 0.8f, -1.8f }; // 손으로 꽂은 것처럼 조금씩 기울인다
            Button[] buttons = new Button[names.Length];

            for (int i = 0; i < names.Length; i++)
            {
                buttons[i] = NewNoticeButton(names[i], board.transform, sprites[i]);
                RectTransform rect = buttons[i].GetComponent<RectTransform>();
                rect.anchoredPosition = new Vector2(0f, 161f - i * 106f);
                rect.localEulerAngles = new Vector3(0f, 0f, angles[i]);
            }

            return buttons;
        }

        private GameObject CreateSettingsPanel(Transform canvas, out Button closeButton)
        {
            // 뒤를 가리는 반투명 막
            GameObject dim = NewUI("SettingsPanel", canvas);
            dim.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
            Stretch(dim.GetComponent<RectTransform>(), 0f);

            // "설정" 제목은 이미지에 그려져 있다
            Image window = NewImage("Window", dim.transform, "UI_Notice_SettingsWindow");
            window.raycastTarget = true;

            TMP_Text body = NewText("BodyText", window.transform, "준비 중입니다", 32, TextAlignmentOptions.Center);
            body.color = InkColor;
            RectTransform bodyRect = body.rectTransform;
            bodyRect.anchorMin = new Vector2(0.5f, 0.5f);
            bodyRect.anchorMax = new Vector2(0.5f, 0.5f);
            bodyRect.pivot = new Vector2(0.5f, 0.5f);
            bodyRect.anchoredPosition = Vector2.zero;
            bodyRect.sizeDelta = new Vector2(600f, 120f);

            closeButton = NewNoticeButton("CloseButton", window.transform, "UI_Notice_Close");
            Place(closeButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0f, 34f));

            return dim;
        }

        #endregion

        #region 연결

        private void LinkTitleManager(GameObject root, Button[] buttons, GameObject settingsPanel, Button settingsCloseButton, TMP_Text versionText)
        {
            TitleManager manager = root.AddComponent<TitleManager>();
            SerializedObject so = new SerializedObject(manager);
            so.FindProperty("createRoomButton").objectReferenceValue = buttons[0];
            so.FindProperty("joinRoomButton").objectReferenceValue = buttons[1];
            so.FindProperty("settingsButton").objectReferenceValue = buttons[2];
            so.FindProperty("exitButton").objectReferenceValue = buttons[3];
            so.FindProperty("settingsPanel").objectReferenceValue = settingsPanel;
            so.FindProperty("settingsCloseButton").objectReferenceValue = settingsCloseButton;
            so.FindProperty("versionText").objectReferenceValue = versionText;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 타이틀 씬에는 EventSystem이 없어서 버튼이 안 눌리므로 없으면 만든다 (새 Input System용 모듈)
        private void CreateEventSystemIfMissing()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;

            GameObject go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Undo.RegisterCreatedObjectUndo(go, "Create EventSystem");
            Debug.LogWarning("[TitleUIBuilder] EventSystem이 없어서 새로 만들었습니다");
        }

        #endregion

        #region 도우미

        // 인스펙터에서 폰트를 안 넣었으면 프로젝트 폰트를 쓴다
        private void FindFontIfEmpty()
        {
            if (font == null) font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(KoreanFontPath);
            if (font == null) Debug.LogWarning("[TitleUIBuilder] 폰트를 찾지 못해 TMP 기본 폰트를 씁니다");
        }

        private GameObject NewUI(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        // SpriteFolder의 이미지를 화면 크기에 맞춰 만든다 (클릭은 받지 않는다)
        private Image NewImage(string name, Transform parent, string spriteName)
        {
            Image image = NewUI(name, parent).AddComponent<Image>();
            image.raycastTarget = false;
            image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpriteFolder + spriteName + ".png");
            if (image.sprite == null)
            {
                Debug.LogWarning($"[TitleUIBuilder] 이미지를 찾지 못했습니다 : {spriteName}");
                return image;
            }

            image.rectTransform.sizeDelta = image.sprite.rect.size * SpriteScale;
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
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            return tmp;
        }

        // 글자까지 그려진 양피지 버튼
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
            button.colors = colors;
            return button;
        }

        // 부모의 한 지점(anchor)에 같은 지점을 맞춰 붙인다
        private void Place(RectTransform rect, Vector2 anchor, Vector2 position)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
        }

        private void Stretch(RectTransform rect, float padding)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        #endregion

        #endregion
#endif
    }
}
