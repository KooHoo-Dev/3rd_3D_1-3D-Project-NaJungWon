using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (ESC 일시정지 창에 설정 버튼 + 마우스 감도 화면을 만드는 에디터 메뉴) =====
namespace PROJECT3D
{
    // 3D Game 씬을 열고 PROJECT3D → UI → 3. 일시정지 설정 만들기 → 씬 저장
    //  Option UI / OptionPanel
    //    ├─ SettingsButton (새로. 로비로 버튼 복사) : y -40
    //    ├─ LobbyButton  : y -120 (아래로 한 칸)
    //    ├─ QuitButton   : y -200
    //    └─ SettingsGroup (새로. 처음엔 꺼둠)
    //         ├─ SensitivityLabel "마우스 감도" · SensitivitySlider · SensitivityValue
    //         └─ BackButton "돌아가기"
    //  여러 번 실행해도 된다 (SettingsButton / SettingsGroup은 지우고 새로 만든다)
    public static class InGameOptionSettingsBuilder
    {
        private static readonly Color SliderBackColor = new Color(0.12f, 0.15f, 0.19f, 1f);
        private static readonly Color SliderFillColor = new Color(0.72f, 0.60f, 0.36f, 1f); // 제목 띠 선과 같은 금색

        [MenuItem("PROJECT3D/UI/3. 일시정지 설정 만들기")]
        public static void Build()
        {
            InGameOptionPanel optionPanel = Object.FindAnyObjectByType<InGameOptionPanel>(FindObjectsInactive.Include);
            if (optionPanel == null)
            {
                Debug.LogError("[InGameOptionSettingsBuilder] 열린 씬에 InGameOptionPanel이 없습니다 (3D Game 씬을 여세요)");
                return;
            }

            SerializedObject so = new SerializedObject(optionPanel);
            GameObject panel = so.FindProperty("panel").objectReferenceValue as GameObject;
            Button lobbyButton = so.FindProperty("lobbyButton").objectReferenceValue as Button;
            Button quitButton = so.FindProperty("quitButton").objectReferenceValue as Button;
            if (panel == null || lobbyButton == null || quitButton == null)
            {
                Debug.LogError("[InGameOptionSettingsBuilder] InGameOptionPanel의 panel / lobbyButton / quitButton 연결이 비어 있습니다");
                return;
            }

            Transform parent = panel.transform;
            RemoveOld(parent, "SettingsButton");
            RemoveOld(parent, "SettingsGroup");
            TMP_FontAsset font = InGameUIEffectSetup.GetKoreanFont();

            // 버튼 세 개 : 설정 → 로비로 → 게임 종료
            Button settingsButton = CopyButton(lobbyButton, parent, "SettingsButton", "설정", font);
            SetY(settingsButton.transform, -40f);
            SetY(lobbyButton.transform, -120f);
            SetY(quitButton.transform, -200f);
            settingsButton.transform.SetSiblingIndex(lobbyButton.transform.GetSiblingIndex());

            // 설정 화면
            GameObject group = InGameUIEffectSetup.NewUI("SettingsGroup", parent);
            InGameUIEffectSetup.Stretch(group.GetComponent<RectTransform>());

            TMP_Text label = InGameUIEffectSetup.NewText("SensitivityLabel", group.transform, "마우스 감도", 30, TextAlignmentOptions.Left, font);
            SetCenter(label.rectTransform, new Vector2(-250f, -40f), new Vector2(200f, 50f));

            Slider slider = CreateSlider(group.transform);
            SetCenter(slider.GetComponent<RectTransform>(), new Vector2(40f, -40f), new Vector2(340f, 24f));

            TMP_Text value = InGameUIEffectSetup.NewText("SensitivityValue", group.transform, "0.40", 30, TextAlignmentOptions.Right, font);
            SetCenter(value.rectTransform, new Vector2(280f, -40f), new Vector2(100f, 50f));

            Button backButton = CopyButton(lobbyButton, group.transform, "BackButton", "돌아가기", font);
            SetY(backButton.transform, -150f);

            group.SetActive(false);

            SetRef(so, "settingsButton", settingsButton);
            SetRef(so, "settingsGroup", group);
            SetRef(so, "sensitivitySlider", slider);
            SetRef(so, "sensitivityText", value);
            SetRef(so, "backButton", backButton);
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(optionPanel.gameObject.scene);
            Debug.Log("[InGameOptionSettingsBuilder] 일시정지 설정 만들기 완료 (씬을 저장하세요)");
        }

        #region 도우미

        private static void RemoveOld(Transform parent, string name)
        {
            Transform old = parent.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }

        // 기존 버튼 모양 그대로 복사하고 글자만 바꾼다 (클릭 연결은 InGameOptionPanel이 코드로 한다)
        private static Button CopyButton(Button source, Transform parent, string name, string text, TMP_FontAsset font)
        {
            GameObject go = Object.Instantiate(source.gameObject, parent);
            go.name = name;
            Undo.RegisterCreatedObjectUndo(go, "Create " + name);

            TMP_Text label = go.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.text = text;
                if (font != null) label.font = font;
            }
            return go.GetComponent<Button>();
        }

        // UGUI 기본 슬라이더 (Background / Fill Area / Handle Slide Area) + 색
        private static Slider CreateSlider(Transform parent)
        {
            DefaultControls.Resources resources = new DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
            };
            GameObject go = DefaultControls.CreateSlider(resources);
            go.name = "SensitivitySlider";
            go.transform.SetParent(parent, false);
            foreach (Transform child in go.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = parent.gameObject.layer;
            Undo.RegisterCreatedObjectUndo(go, "Create Slider");

            Image background = go.transform.Find("Background").GetComponent<Image>();
            background.color = SliderBackColor;
            Image fill = go.transform.Find("Fill Area/Fill").GetComponent<Image>();
            fill.color = SliderFillColor;

            Slider slider = go.GetComponent<Slider>();
            slider.minValue = CameraController.SensitivityMin;
            slider.maxValue = CameraController.SensitivityMax;
            slider.value = CameraController.SensitivityDefault;
            slider.handleRect.sizeDelta = new Vector2(30f, 0f); // 손잡이 크게
            return slider;
        }

        private static void SetY(Transform target, float y)
        {
            RectTransform rect = (RectTransform)target;
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
        }

        private static void SetCenter(RectTransform rect, Vector2 position, Vector2 size)
        {
            Vector2 center = new Vector2(0.5f, 0.5f);
            InGameUIEffectSetup.SetRect(rect, center, center, center, position, size);
        }

        private static void SetRef(SerializedObject so, string fieldName, Object value)
        {
            SerializedProperty property = so.FindProperty(fieldName);
            if (property == null)
            {
                Debug.LogError($"[InGameOptionSettingsBuilder] InGameOptionPanel에 '{fieldName}' 필드가 없습니다");
                return;
            }
            property.objectReferenceValue = value;
        }

        #endregion
    }
}
// ===== 새로 추가 끝 =====
