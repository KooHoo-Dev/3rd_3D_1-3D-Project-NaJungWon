// ===== 새로 추가 : 보스 날개 피격 범위 자동 설정 메뉴 =====
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PROJECT3D
{
    // 선택한 보스(드래곤)의 날개 피격 범위를 날개 뼈마다 다시 잡는다
    //  - 날개 하나 = 5개 원통 : 위팔(Arm→ForeArm) · 아래팔(ForeArm→Hand) · 손가락 A / B / C (Finger_1 → 끝점)
    //  - 전부 endPivot 원통이라 날개를 접고 펴면 길이 · 방향이 저절로 따라간다
    //  - 손가락 끝점 = Finger_3 아래에 만든 빈 오브젝트 "WingHurt_Tip" (마지막 뼈 길이만큼 바깥으로)
    //  - 반경은 지금 자세 기준 자동 계산 → 인스펙터에서 다듬는다
    //  - 기존 LeftWingHitPivot / RightWingHitPivot 항목 · 오브젝트는 지운다. 다시 실행해도 된다 (Ctrl+Z 가능)
    public static class BossWingHurtSetup
    {
        private const string TipName = "WingHurt_Tip";
        private const float  MinRadius = 0.3f;
        private const float  ArmRadiusRate = 0.35f; // 팔 원통 반경 = 팔 길이 × 이 값

        private static readonly string[] OldPivotNames = { "LeftWingHitPivot", "RightWingHitPivot" };
        private static readonly string[] Fingers = { "A", "B", "C" };

        [MenuItem("PROJECT3D/Boss/선택한 보스 날개 피격 범위 다시 잡기")]
        public static void Apply()
        {
            GameObject selected = Selection.activeGameObject;
            CombatEntity entity = selected != null ? selected.GetComponentInParent<CombatEntity>() : null;
            if (entity == null && selected != null) entity = selected.GetComponentInChildren<CombatEntity>();
            if (entity == null)
            {
                Debug.LogError("[BossWingHurtSetup] Hierarchy에서 보스(CombatEntity가 붙은 오브젝트)를 선택하세요.");
                return;
            }

            Undo.SetCurrentGroupName("보스 날개 피격 범위 다시 잡기");
            int undoGroup = Undo.GetCurrentGroup();

            SerializedObject so = new SerializedObject(entity);
            SerializedProperty list = so.FindProperty("extraHurtVolumes");

            // 1. 예전 날개 항목 · 이번 도구가 만든 항목 지우기
            for (int i = list.arraySize - 1; i >= 0; i--)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                Transform pivot = element.FindPropertyRelative("pivot").objectReferenceValue as Transform;
                Transform end = element.FindPropertyRelative("endPivot").objectReferenceValue as Transform;
                if (IsOldWing(pivot) || IsWingBone(pivot) || (end != null && IsWingBone(end)) || IsTip(end))
                    list.DeleteArrayElementAtIndex(i);
            }

            foreach (Transform t in entity.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                if (IsOldWing(t) || t.name == TipName) Undo.DestroyObjectImmediate(t.gameObject);
            }

            // 2. 날개 양쪽 새로 잡기
            int added = 0;
            added += AddWing(entity.transform, list, "L");
            added += AddWing(entity.transform, list, "R");

            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(entity.gameObject.scene);
            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log($"[BossWingHurtSetup] {entity.name} 날개 피격 범위 {added}개 설정 완료. 씬을 저장하세요.");
        }

        private static int AddWing(Transform root, SerializedProperty list, string side)
        {
            Transform arm = FindBone(root, $"_Wing{side}_Arm");
            Transform foreArm = FindBone(root, $"_Wing{side}_ForeArm");
            Transform hand = FindBone(root, $"_Wing{side}_Hand");
            if (arm == null || foreArm == null || hand == null)
            {
                Debug.LogWarning($"[BossWingHurtSetup] Wing{side} 팔 뼈(Arm / ForeArm / Hand)를 찾지 못해 건너뜁니다.");
                return 0;
            }

            int added = 0;
            Add(list, arm, foreArm, Mathf.Max(MinRadius, Vector3.Distance(arm.position, foreArm.position) * ArmRadiusRate));
            Add(list, foreArm, hand, Mathf.Max(MinRadius, Vector3.Distance(foreArm.position, hand.position) * ArmRadiusRate));
            added += 2;

            // 손가락 : 시작 뼈 · 끝점 먼저 모으고 → 이웃 손가락과의 간격으로 반경 계산 (막을 덮게)
            List<Transform> starts = new List<Transform>();
            List<Transform> ends = new List<Transform>();
            foreach (string f in Fingers)
            {
                Transform f1 = FindBone(root, $"_Wing{side}_Finger{f}_1");
                Transform f2 = FindBone(root, $"_Wing{side}_Finger{f}_2");
                Transform f3 = FindBone(root, $"_Wing{side}_Finger{f}_3");
                if (f1 == null || f3 == null) continue;
                starts.Add(f1);
                ends.Add(CreateTip(f2 != null ? f2 : f1, f3));
            }

            for (int i = 0; i < starts.Count; i++)
            {
                Vector3 mid = (starts[i].position + ends[i].position) * 0.5f;

                // 가장 가까운 이웃(다른 손가락 · 아래팔) 중간점까지 거리의 절반 = 막 절반 폭
                float nearest = Vector3.Distance(mid, (foreArm.position + hand.position) * 0.5f);
                for (int j = 0; j < starts.Count; j++)
                {
                    if (i == j) continue;
                    float d = Vector3.Distance(mid, (starts[j].position + ends[j].position) * 0.5f);
                    if (d < nearest) nearest = d;
                }

                Add(list, starts[i], ends[i], Mathf.Max(MinRadius, nearest * 0.5f));
                added++;
            }

            return added;
        }

        // 마지막 뼈(f3) 아래에 끝점 오브젝트 : f2 → f3 방향으로 같은 길이만큼 더 나간 위치
        private static Transform CreateTip(Transform prev, Transform last)
        {
            GameObject tip = new GameObject(TipName);
            Undo.RegisterCreatedObjectUndo(tip, "WingHurt_Tip 생성");
            tip.transform.SetParent(last, false);
            tip.transform.position = last.position + (last.position - prev.position);
            return tip.transform;
        }

        private static void Add(SerializedProperty list, Transform pivot, Transform end, float radius)
        {
            int index = list.arraySize;
            list.InsertArrayElementAtIndex(index);
            SerializedProperty element = list.GetArrayElementAtIndex(index);
            element.FindPropertyRelative("pivot").objectReferenceValue = pivot;
            element.FindPropertyRelative("endPivot").objectReferenceValue = end;
            element.FindPropertyRelative("radius").floatValue = radius;
            element.FindPropertyRelative("halfHeight").floatValue = 0f; // endPivot이면 안 씀
        }

        private static Transform FindBone(Transform root, string suffix)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(suffix)) return t;
            return null;
        }

        private static bool IsOldWing(Transform t) => t != null && System.Array.IndexOf(OldPivotNames, t.name) >= 0;
        private static bool IsTip(Transform t) => t != null && t.name == TipName;
        private static bool IsWingBone(Transform t) => t != null && t.name.Contains("_Wing");
    }
}
