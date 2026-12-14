using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (승리 / 패배 결과창에 정산 연출 ResultTally를 붙이는 에디터 메뉴) =====
namespace PROJECT3D
{
    // 3D Game 씬을 열고 PROJECT3D → UI → 4. 결과창 정산 효과 붙이기 → 씬 저장
    //  "GameOver UI" / "GameClear UI" 캔버스에서 이름으로 찾아 연결한다 (두 창은 같은 틀)
    //   ResultPanel (화면 막 → 누르면 확정 Button)
    //   ├─ ResultBand  → 배너
    //   ├─ RecordList  → 패널, 자식 줄마다 CanvasGroup + Value 글자
    //   └─ LobbyButton → 마지막에 나타나는 버튼
    //  여러 번 실행해도 된다 (있는 컴포넌트는 다시 쓴다)
    public static class ResultTallySetup
    {
        [MenuItem("PROJECT3D/UI/4. 결과창 정산 효과 붙이기")]
        public static void Setup()
        {
            int count = 0;

            GameObject gameOverRoot = GameObject.Find("GameOver UI");
            GameOverPanel gameOver = Object.FindAnyObjectByType<GameOverPanel>(FindObjectsInactive.Include);
            if (gameOverRoot != null && gameOver != null)
            {
                ResultTally tally = Attach(gameOverRoot.transform);
                if (tally != null)
                {
                    SerializedObject so = new SerializedObject(gameOver);
                    so.FindProperty("tally").objectReferenceValue = tally;
                    so.ApplyModifiedProperties();
                    count++;
                }
            }
            else Debug.LogWarning("[ResultTallySetup] 'GameOver UI' 캔버스 또는 GameOverPanel이 없습니다");

            GameObject clearRoot = GameObject.Find("GameClear UI");
            GameClearPanel clear = Object.FindAnyObjectByType<GameClearPanel>(FindObjectsInactive.Include);
            if (clearRoot != null && clear != null)
            {
                ResultTally tally = Attach(clearRoot.transform);
                if (tally != null)
                {
                    SerializedObject so = new SerializedObject(clear);
                    so.FindProperty("tally").objectReferenceValue = tally;
                    so.ApplyModifiedProperties();
                    count++;
                }
            }
            else Debug.LogWarning("[ResultTallySetup] 'GameClear UI' 캔버스가 없습니다 (먼저 2. 게임 클리어 UI 만들기)");

            if (count == 0) return;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[ResultTallySetup] 결과창 {count}개에 정산 연출 연결 완료 (씬을 저장하세요)");
        }

        // 결과창 캔버스(root)에 ResultTally를 붙이고 연결해서 돌려준다 (게임 클리어 UI 만들기도 이걸 부른다)
        public static ResultTally Attach(Transform root)
        {
            Transform panel = root.Find("ResultPanel");
            Transform band = panel != null ? panel.Find("ResultBand") : null;
            Transform list = panel != null ? panel.Find("RecordList") : null;
            Transform lobby = panel != null ? panel.Find("LobbyButton") : null;
            if (band == null || list == null || lobby == null)
            {
                Debug.LogError($"[ResultTallySetup] {root.name}/ResultPanel 아래 ResultBand · RecordList · LobbyButton 중 없는 것이 있습니다");
                return null;
            }

            // 화면 막 = 누르면 확정 (뒤 게임 화면 클릭도 막는다)
            Button skipButton = GetOrAdd<Button>(panel.gameObject);
            skipButton.transition = Selectable.Transition.None;

            CanvasGroup listGroup = GetOrAdd<CanvasGroup>(list.gameObject);
            listGroup.blocksRaycasts = false;

            int rowCount = list.childCount;
            CanvasGroup[] rows = new CanvasGroup[rowCount];
            TMP_Text[] values = new TMP_Text[rowCount];
            for (int i = 0; i < rowCount; i++)
            {
                Transform row = list.GetChild(i);
                rows[i] = GetOrAdd<CanvasGroup>(row.gameObject);
                Transform value = row.Find("Value");
                values[i] = value != null ? value.GetComponent<TMP_Text>() : null;
            }

            ResultTally tally = GetOrAdd<ResultTally>(root.gameObject);
            SerializedObject so = new SerializedObject(tally);
            so.FindProperty("banner").objectReferenceValue = band as RectTransform;
            so.FindProperty("bannerGroup").objectReferenceValue = GetOrAdd<CanvasGroup>(band.gameObject);
            so.FindProperty("list").objectReferenceValue = list as RectTransform;
            so.FindProperty("listGroup").objectReferenceValue = listGroup;
            SetArray(so.FindProperty("rows"), rows);
            SetArray(so.FindProperty("values"), values);
            so.FindProperty("buttonGroup").objectReferenceValue = GetOrAdd<CanvasGroup>(lobby.gameObject);
            so.FindProperty("button").objectReferenceValue = lobby.GetComponent<Button>();
            so.FindProperty("skipButton").objectReferenceValue = skipButton;
            so.ApplyModifiedProperties();
            return tally;
        }

        private static void SetArray(SerializedProperty property, Object[] items)
        {
            property.arraySize = items.Length;
            for (int i = 0; i < items.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T component = go.GetComponent<T>();
            if (component == null) component = Undo.AddComponent<T>(go);
            return component;
        }
    }
}
// ===== 새로 추가 끝 =====
