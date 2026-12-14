// ===== 새로 추가 : 파일 전체 (둥지 제단을 보스 제단 Ritual 크기로) =====
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PROJECT3D
{
    // 메뉴 'PROJECT3D/Map/드래곤 둥지 (에셋)/4. 둥지 제단을 보스 제단 크기로'
    //  - 맵 전체를 다시 만들지 않고, 둥지 가운데 돌 제단 하나만 다시 만든다 (손으로 고친 맵 내용은 그대로)
    //  - 크기 = Ritual(보스 제단 모양)을 재서 오각형 중심에서 가장 먼 곳까지 + 여유
    //  - 높이 = 맵 만들기와 같은 규칙 (새 크기 안에서 가장 높은 바닥 + AltarHeight. 몹도 오르는 높이)
    //  - 씬의 Map_DragonNest_Art가 프리팹이면 프리팹 원본을 고쳐 저장한다 (씬 저장 필요 없음). 프리팹이 아니면 씬을 고친다
    public static partial class DragonNestMapBuilder
    {
        private const string RitualPath = "Assets/00. 3D Game/Map/BossAltar/Ritual.prefab";
        private const string RitualCenterName = "SM_Env_Tiles_Pentagram_01"; // Ritual 중심 (오각형 바닥)
        private const float RitualMargin = 1f;  // Ritual 가장자리 바깥으로 남길 여유 (한쪽)
        private const int HeightSampleCount = 5; // 높이를 잴 때 정사각형 안을 5 x 5 점으로

        [MenuItem("PROJECT3D/Map/드래곤 둥지 (에셋)/4. 둥지 제단을 보스 제단 크기로")]
        public static void FitAltarToRitual()
        {
            groundLayer = LayerMask.NameToLayer("Ground");
            obstacleLayer = LayerMask.NameToLayer("Obstacle");
            if (groundLayer == -1 || obstacleLayer == -1)
            {
                Debug.LogError("[DragonNestMapBuilder] Ground / Obstacle 레이어가 없습니다.");
                return;
            }
            groundMask = 1 << groundLayer;
            obstacleMask = 1 << obstacleLayer;

            GameObject sceneRoot = GameObject.Find(RootName);
            if (sceneRoot == null)
            {
                Debug.LogError($"[DragonNestMapBuilder] 열린 씬에 {RootName} 가 없습니다 (3D Game 씬을 열고 실행)");
                return;
            }

            // 1. 지금 제단 (Lair 아래 Platform_ 중 둥지 중심에 가장 가까운 것)
            Transform oldAltar = FindNestAltar(sceneRoot.transform);
            if (oldAltar == null || oldAltar.childCount == 0)
            {
                Debug.LogError("[DragonNestMapBuilder] Lair 아래에서 둥지 제단(Platform_)을 찾지 못했습니다");
                return;
            }
            GameObject altarPrefab = PrefabUtility.GetCorrespondingObjectFromOriginalSource(oldAltar.GetChild(0).gameObject);
            if (altarPrefab == null)
            {
                Debug.LogError("[DragonNestMapBuilder] 제단 모델의 원본 프리팹을 찾지 못했습니다");
                return;
            }

            // 2. 크기 = Ritual 재기
            float size = MeasureRitualSize();
            if (size <= 0f) return;

            // 3. 높이 (지금 제단 콜라이더는 빼고 바닥만 잰다)
            Physics.SyncTransforms();
            Vector3 center = new Vector3(CenterX, 0f, CenterZ);
            GetGroundRange(center, size * 0.5f, oldAltar, out float lowest, out float highest);
            float baseY = lowest - 0.5f;
            float topY = highest + AltarHeight;

            // 4. 다시 만들기 (프리팹이면 프리팹 원본에서)
            string altarPath = GetPath(sceneRoot.transform, oldAltar);
            int siblingIndex = oldAltar.GetSiblingIndex();
            string prefabPath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(sceneRoot);
            Vector3 localCenter = sceneRoot.transform.InverseTransformPoint(new Vector3(CenterX, 0f, CenterZ));
            float localBaseY = baseY - sceneRoot.transform.position.y;
            float localTopY = topY - sceneRoot.transform.position.y;

            if (string.IsNullOrEmpty(prefabPath) == false && PrefabUtility.IsPartOfPrefabInstance(oldAltar))
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
                try
                {
                    Transform target = contents.transform.Find(altarPath);
                    if (target == null)
                    {
                        Debug.LogError($"[DragonNestMapBuilder] 프리팹 {prefabPath} 안에 {altarPath} 가 없습니다");
                        return;
                    }
                    RebuildAltar(contents.transform, target, altarPrefab, size, localCenter, localBaseY, localTopY, siblingIndex);
                    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
                Debug.Log($"[DragonNestMapBuilder] 둥지 제단 {size:0.0}m (높이 {baseY:0.00} ~ {topY:0.00}) → 프리팹 {prefabPath} 저장");
            }
            else
            {
                Undo.DestroyObjectImmediate(oldAltar.gameObject);
                Transform parent = sceneRoot.transform.Find(GetParentPath(altarPath));
                GameObject holder = RebuildAltar(sceneRoot.transform, null, altarPrefab, size, localCenter, localBaseY, localTopY, siblingIndex, parent);
                Undo.RegisterCreatedObjectUndo(holder, "Fit Nest Altar");
                EditorSceneManager.MarkSceneDirty(sceneRoot.scene);
                Debug.Log($"[DragonNestMapBuilder] 둥지 제단 {size:0.0}m (높이 {baseY:0.00} ~ {topY:0.00}) → 씬 (저장하세요)");
            }
        }

        // 제단을 지우고 같은 자리 · 같은 순서에 새 크기로 만든다 (좌표는 맵 루트 기준)
        private static GameObject RebuildAltar(Transform root, Transform oldAltar, GameObject altarPrefab, float size, Vector3 localCenter, float localBaseY, float localTopY, int siblingIndex, Transform parent = null)
        {
            if (oldAltar != null)
            {
                parent = oldAltar.parent;
                Object.DestroyImmediate(oldAltar.gameObject);
            }

            // CreatePlatformBox는 월드 좌표를 받으니 루트 기준 → 월드로
            Vector3 world = root.TransformPoint(new Vector3(localCenter.x, 0f, localCenter.z));
            float baseY = root.position.y + localBaseY;
            float topY = root.position.y + localTopY;
            CreatePlatformBox(parent, altarPrefab, world.x, world.z, size, size, baseY, topY, 0f);

            Transform holder = parent.GetChild(parent.childCount - 1); // 방금 만든 것
            holder.SetSiblingIndex(siblingIndex);
            return holder.gameObject;
        }

        // Ritual을 잠깐 만들어서, 오각형 중심에서 가장 먼 가장자리까지 (수평) × 2 + 여유
        private static float MeasureRitualSize()
        {
            GameObject ritualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RitualPath);
            if (ritualPrefab == null)
            {
                Debug.LogError($"[DragonNestMapBuilder] {RitualPath} 가 없습니다");
                return 0f;
            }

            GameObject ritual = Object.Instantiate(ritualPrefab);
            try
            {
                Transform centerPart = null;
                foreach (Transform child in ritual.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == RitualCenterName) centerPart = child;
                }
                Vector3 center = centerPart != null ? centerPart.position : ritual.transform.position;

                Bounds bounds = GetModelBounds(ritual);
                float half = Mathf.Max(
                    Mathf.Abs(bounds.min.x - center.x), Mathf.Abs(bounds.max.x - center.x),
                    Mathf.Abs(bounds.min.z - center.z), Mathf.Abs(bounds.max.z - center.z));
                return (half + RitualMargin) * 2f;
            }
            finally
            {
                Object.DestroyImmediate(ritual);
            }
        }

        // 정사각형(중심 ± half) 안의 바닥 높이 범위. ignore(지금 제단) 콜라이더는 뺀다
        private static void GetGroundRange(Vector3 center, float half, Transform ignore, out float lowest, out float highest)
        {
            lowest = float.MaxValue;
            highest = float.MinValue;
            for (int ix = 0; ix < HeightSampleCount; ix++)
            {
                for (int iz = 0; iz < HeightSampleCount; iz++)
                {
                    float x = center.x + Mathf.Lerp(-half, half, ix / (HeightSampleCount - 1f));
                    float z = center.z + Mathf.Lerp(-half, half, iz / (HeightSampleCount - 1f));
                    float y = GetGroundYIgnoring(x, z, ignore);
                    lowest = Mathf.Min(lowest, y);
                    highest = Mathf.Max(highest, y);
                }
            }
        }

        // 위에서 아래로 쏴서 ignore가 아닌 가장 높은 바닥 (없으면 높이 함수)
        private static float GetGroundYIgnoring(float x, float z, Transform ignore)
        {
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(x, 300f, z), Vector3.down, 600f, groundMask, QueryTriggerInteraction.Ignore);
            float best = float.MinValue;
            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.IsChildOf(ignore)) continue;
                best = Mathf.Max(best, hit.point.y);
            }
            return best > float.MinValue ? best : GetHeight(x, z);
        }

        // Lair 아래 Platform_ 중 둥지 중심에 가장 가까운 것
        private static Transform FindNestAltar(Transform root)
        {
            Transform lair = root.Find("Lair");
            if (lair == null) return null;

            Transform best = null;
            float bestDistance = float.MaxValue;
            Vector3 center = new Vector3(CenterX, 0f, CenterZ);
            foreach (Transform child in lair)
            {
                if (child.name.StartsWith("Platform_") == false) continue;
                Vector3 position = child.position;
                float distance = new Vector2(position.x - center.x, position.z - center.z).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = child;
                }
            }
            return best;
        }

        // root 기준 경로 (Lair/Platform_...)
        private static string GetPath(Transform root, Transform target)
        {
            List<string> names = new List<string>();
            for (Transform current = target; current != null && current != root; current = current.parent) names.Insert(0, current.name);
            return string.Join("/", names);
        }

        private static string GetParentPath(string path)
        {
            int index = path.LastIndexOf('/');
            return index < 0 ? "" : path.Substring(0, index);
        }
    }
}
// ===== 새로 추가 끝 =====
