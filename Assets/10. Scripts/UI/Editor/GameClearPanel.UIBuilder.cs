using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (게임 클리어 결과창을 씬에 만드는 에디터 메뉴. GameOverUIBuilder와 같은 틀, 녹색) =====
namespace PROJECT3D
{
    // 3D Game 씬을 열고 PROJECT3D → UI → 2. 게임 클리어 UI 만들기 → 씬 저장
    //  - "GameClear UI" 캔버스(Overlay, 패배창보다 위)를 만들고 GameClearPanel을 붙여 연결한다
    //  - GameManager.gameClearPanel 까지 연결한다
    //  - 이미 있으면 지우고 새로 만든다
    //  하이어라키
    //   GameClear UI (Canvas · GameClearPanel)
    //   └─ ResultPanel (녹색 막 + Button : 누르면 연출 건너뛰기)
    //      ├─ Emblem
    //      ├─ ResultBand (CanvasGroup) ─ TopLine · BottomLine · ResultText "승 리" · SubText
    //      ├─ RecordList ─ KillRow · GoldRow · TimeRow · BossRow (CanvasGroup · Label · Value)
    //      └─ LobbyButton (CanvasGroup · Button "로비로")
    public static class GameClearUIBuilder
    {
        private const string RootName = "GameClear UI";
        private static readonly Vector2 ReferenceResolution = new Vector2(1920, 1080);

        private static readonly Color DimColor = new Color(0.00f, 0.08f, 0.04f, 0.80f);       // 화면 전체 녹색 막
        private static readonly Color EmblemColor = new Color(0.15f, 0.65f, 0.35f, 0.60f);    // 문양 자리
        private static readonly Color BandColor = new Color(0.04f, 0.35f, 0.16f, 0.60f);      // 가운데 가로 띠
        private static readonly Color LineColor = new Color(0.35f, 0.95f, 0.50f, 0.90f);      // 띠 위아래 선
        private static readonly Color ResultTextColor = new Color(0.55f, 1.00f, 0.60f);       // "승 리"
        private static readonly Color SubTextColor = new Color(0.80f, 0.95f, 0.82f);          // 보스 처치 문구
        private static readonly Color LabelColor = new Color(0.65f, 0.80f, 0.68f);            // 기록 이름
        private static readonly Color TextColor = new Color(0.92f, 0.98f, 0.92f);             // 기록 값 / 버튼 글자
        private static readonly Color ButtonColor = new Color(0.06f, 0.22f, 0.12f);
        private static readonly Color ButtonLineColor = new Color(0.45f, 0.95f, 0.55f);       // 버튼 테두리

        #region 메뉴

        [MenuItem("PROJECT3D/UI/2. 게임 클리어 UI 만들기")]
        public static void Build()
        {
            GameManager gameManager = Object.FindAnyObjectByType<GameManager>(FindObjectsInactive.Include);
            if (gameManager == null)
            {
                Debug.LogError("[GameClearUIBuilder] 열린 씬에 GameManager가 없습니다 (3D Game 씬을 여세요)");
                return;
            }

            if (Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
                Debug.LogWarning("[GameClearUIBuilder] 씬에 EventSystem이 없습니다. 버튼이 눌리지 않습니다");

            GameObject old = GameObject.Find(RootName);
            if (old != null) Undo.DestroyObjectImmediate(old);

            TMP_FontAsset font = FindKoreanFont();

            // 캔버스 (패배창 10보다 위)
            GameObject root = new GameObject(RootName, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(root, "Build GameClear UI");
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 11;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = ReferenceResolution;
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            // 화면 전체 막 = 건너뛰기 버튼
            GameObject panel = InGameUIEffectSetup.NewUI("ResultPanel", root.transform);
            Image dim = panel.AddComponent<Image>();
            dim.color = DimColor;
            Button skipButton = panel.AddComponent<Button>();
            skipButton.transition = Selectable.Transition.None;
            InGameUIEffectSetup.Stretch(panel.GetComponent<RectTransform>());

            // 문양
            GameObject emblem = InGameUIEffectSetup.NewUI("Emblem", panel.transform);
            Image emblemImage = emblem.AddComponent<Image>();
            emblemImage.color = EmblemColor;
            emblemImage.raycastTarget = false;
            emblem.transform.localEulerAngles = new Vector3(0f, 0f, 45f); // 마름모
            SetCenter(emblem.GetComponent<RectTransform>(), new Vector2(0f, 260f), new Vector2(120f, 120f));

            // 가운데 띠 + "승 리"
            GameObject band = InGameUIEffectSetup.NewUI("ResultBand", panel.transform);
            Image bandImage = band.AddComponent<Image>();
            bandImage.color = BandColor;
            bandImage.raycastTarget = false;
            CanvasGroup bandGroup = band.AddComponent<CanvasGroup>();
            InGameUIEffectSetup.SetRect(band.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 100f), new Vector2(0f, 190f));
            CreateBandLine("TopLine", band.transform, 1f);
            CreateBandLine("BottomLine", band.transform, 0f);

            TMP_Text resultText = InGameUIEffectSetup.NewText("ResultText", band.transform, "승 리", 140, TextAlignmentOptions.Center, font);
            resultText.color = ResultTextColor;
            InGameUIEffectSetup.SetRect(resultText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 18f), new Vector2(0f, -40f));
            TMP_Text subText = InGameUIEffectSetup.NewText("SubText", band.transform, "보스를 쓰러뜨렸습니다", 30, TextAlignmentOptions.Center, font);
            subText.color = SubTextColor;
            InGameUIEffectSetup.SetRect(subText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(0f, 40f));

            // 기록 4줄
            GameObject list = InGameUIEffectSetup.NewUI("RecordList", panel.transform);
            SetCenter(list.GetComponent<RectTransform>(), new Vector2(0f, -110f), new Vector2(600f, 220f));
            VerticalLayoutGroup layout = list.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            CanvasGroup killRow = CreateRecordRow("KillRow", list.transform, "처치 수", font, out TMP_Text killValue);
            CanvasGroup goldRow = CreateRecordRow("GoldRow", list.transform, "획득 골드", font, out TMP_Text goldValue);
            CanvasGroup timeRow = CreateRecordRow("TimeRow", list.transform, "클리어 시간", font, out TMP_Text timeValue);
            CanvasGroup bossRow = CreateRecordRow("BossRow", list.transform, "보스 강화", font, out TMP_Text bossValue);

            // 로비 버튼
            GameObject buttonObject = InGameUIEffectSetup.NewUI("LobbyButton", panel.transform);
            Image buttonImage = buttonObject.AddComponent<Image>();
            buttonImage.color = ButtonColor;
            Button lobbyButton = buttonObject.AddComponent<Button>();
            lobbyButton.targetGraphic = buttonImage;
            CanvasGroup buttonGroup = buttonObject.AddComponent<CanvasGroup>();
            Outline outline = buttonObject.AddComponent<Outline>();
            outline.effectColor = ButtonLineColor;
            outline.effectDistance = new Vector2(2f, -2f);
            SetCenter(buttonObject.GetComponent<RectTransform>(), new Vector2(0f, -300f), new Vector2(260f, 60f));
            TMP_Text buttonText = InGameUIEffectSetup.NewText("Label", buttonObject.transform, "로비로", 30, TextAlignmentOptions.Center, font);
            buttonText.color = TextColor;
            InGameUIEffectSetup.Stretch(buttonText.rectTransform);

            // 스크립트 연결
            GameClearPanel clearPanel = root.AddComponent<GameClearPanel>();
            SerializedObject so = new SerializedObject(clearPanel);
            so.FindProperty("panel").objectReferenceValue = panel;
            so.FindProperty("lobbyButton").objectReferenceValue = lobbyButton;
            so.FindProperty("tally").objectReferenceValue = ResultTallySetup.Attach(root.transform); // [변경] 줄 · 값 · 버튼 연결은 정산 연출(ResultTally)이 갖는다
            so.ApplyModifiedProperties();

            panel.SetActive(false);

            SerializedObject managerSo = new SerializedObject(gameManager);
            managerSo.FindProperty("gameClearPanel").objectReferenceValue = clearPanel;
            managerSo.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(gameManager.gameObject.scene);
            Debug.Log("[GameClearUIBuilder] 게임 클리어 결과창 생성 + GameManager 연결 완료 (씬을 저장하세요)");
        }

        #endregion

        #region 내부 설정

        // 한 줄 : 왼쪽 Label / 오른쪽 Value. 줄 단위로 나타나게 CanvasGroup
        private static CanvasGroup CreateRecordRow(string name, Transform parent, string label, TMP_FontAsset font, out TMP_Text valueText)
        {
            GameObject row = InGameUIEffectSetup.NewUI(name, parent);
            CanvasGroup group = row.AddComponent<CanvasGroup>();

            TMP_Text labelText = InGameUIEffectSetup.NewText("Label", row.transform, label, 34, TextAlignmentOptions.Left, font);
            labelText.color = LabelColor;
            InGameUIEffectSetup.SetRect(labelText.rectTransform, new Vector2(0f, 0f), new Vector2(0.45f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);

            valueText = InGameUIEffectSetup.NewText("Value", row.transform, "0", 34, TextAlignmentOptions.Right, font);
            valueText.color = TextColor;
            InGameUIEffectSetup.SetRect(valueText.rectTransform, new Vector2(0.45f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero);
            return group;
        }

        // 띠의 위(y = 1) / 아래(y = 0) 가장자리 선
        private static void CreateBandLine(string name, Transform band, float y)
        {
            GameObject line = InGameUIEffectSetup.NewUI(name, band);
            Image image = line.AddComponent<Image>();
            image.color = LineColor;
            image.raycastTarget = false;
            InGameUIEffectSetup.SetRect(line.GetComponent<RectTransform>(), new Vector2(0f, y), new Vector2(1f, y), new Vector2(0.5f, y), Vector2.zero, new Vector2(0f, 3f));
        }

        private static void SetCenter(RectTransform rect, Vector2 position, Vector2 size)
        {
            InGameUIEffectSetup.SetRect(rect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
        }

        // [변경] NotoSansKR-Regular SDF → 없으면 패배창 "패 배" 글자 폰트 → 없으면 인게임 타이머 폰트 → 없으면 TMP 기본
        private static TMP_FontAsset FindKoreanFont()
        {
            TMP_FontAsset noto = InGameUIEffectSetup.GetKoreanFont(); // [변경]
            if (noto != null) return noto;

            GameOverPanel gameOver = Object.FindAnyObjectByType<GameOverPanel>(FindObjectsInactive.Include);
            if (gameOver != null)
            {
                TMP_Text text = gameOver.GetComponentInChildren<TMP_Text>(true);
                if (text != null) return text.font;
            }

            GameInfoUI gameInfo = Object.FindAnyObjectByType<GameInfoUI>(FindObjectsInactive.Include);
            if (gameInfo != null)
            {
                TMP_Text text = gameInfo.GetComponentInChildren<TMP_Text>(true);
                if (text != null) return text.font;
            }
            return null;
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
