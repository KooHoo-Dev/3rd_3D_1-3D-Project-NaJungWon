using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// ===== 새로 추가 : 파일 전체 (미니맵에 쓸 맵 사진을 위에서 찍어 저장하고 MiniMapUI에 연결하는 에디터 메뉴) =====
namespace PROJECT3D
{
    // 3D Game 씬을 열고 PROJECT3D → UI → 5. 미니맵 맵 사진 찍기 → 씬 저장
    //  1. Ground 레이어 렌더러들을 모두 감싸는 범위를 잰다 (= 맵 바닥)
    //  2. 그 위에 정사영 카메라를 잠깐 만들어 바로 아래를 찍는다 (사진 위쪽 = 월드 +z, 오른쪽 = +x)
    //  3. 00. 3D Game/UI/Generated/MiniMap_Map.png 로 저장 → 스프라이트
    //  4. 미니맵 아이콘 부모(iconRoot) 맨 아래에 MapImage를 만들고, 사진 가운데 · 크기를 MiniMapUI에 넣는다
    //  맵을 고쳤으면 다시 실행하면 된다 (사진을 덮어쓴다)
    public static class MiniMapCapture
    {
        private const string MapPath = InGameUIEffectSetup.GeneratedFolder + "/MiniMap_Map.png";
        private const int TextureSize = 1024;
        private static readonly Color MapTint = new Color(1f, 1f, 1f, 0.9f); // 아이콘이 묻히지 않게 살짝 투명

        [MenuItem("PROJECT3D/UI/5. 미니맵 맵 사진 찍기")]
        public static void Capture()
        {
            MiniMapUI miniMap = Object.FindAnyObjectByType<MiniMapUI>(FindObjectsInactive.Include);
            if (miniMap == null)
            {
                Debug.LogError("[MiniMapCapture] 열린 씬에 MiniMapUI가 없습니다 (3D Game 씬을 여세요)");
                return;
            }

            if (TryGetMapBounds(out Bounds bounds) == false)
            {
                Debug.LogError("[MiniMapCapture] Ground 레이어 렌더러가 없습니다 (맵 바닥이 Ground 레이어인지 확인하세요)");
                return;
            }

            float worldSize = Mathf.Max(bounds.size.x, bounds.size.z);
            Sprite sprite = SaveSprite(Render(bounds, worldSize));

            SerializedObject so = new SerializedObject(miniMap);
            RectTransform iconRoot = so.FindProperty("iconRoot").objectReferenceValue as RectTransform;
            if (iconRoot == null)
            {
                Debug.LogError("[MiniMapCapture] MiniMapUI.iconRoot 연결이 비어 있습니다");
                return;
            }

            // 아이콘 부모 맨 아래 (모든 아이콘 · 파동보다 먼저 그린다)
            Transform found = iconRoot.Find("MapImage");
            Image image = found != null ? found.GetComponent<Image>() : null;
            if (image == null)
            {
                GameObject go = InGameUIEffectSetup.NewUI("MapImage", iconRoot);
                image = go.AddComponent<Image>();
            }
            image.transform.SetAsFirstSibling();
            image.sprite = sprite;
            image.color = MapTint;
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            Vector2 center = new Vector2(0.5f, 0.5f);
            InGameUIEffectSetup.SetRect(rect, center, center, center, Vector2.zero, new Vector2(iconRoot.rect.width, iconRoot.rect.width));

            so.FindProperty("mapImage").objectReferenceValue = rect;
            so.FindProperty("mapCenter").vector2Value = new Vector2(bounds.center.x, bounds.center.z);
            so.FindProperty("mapWorldSize").floatValue = worldSize;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(miniMap.gameObject.scene);
            Debug.Log($"[MiniMapCapture] 맵 사진 저장 + 연결 완료 : 가운데 ({bounds.center.x:0.0}, {bounds.center.z:0.0}), 한 변 {worldSize:0.0}m (씬을 저장하세요)");
        }

        // Ground 레이어(맵 바닥) 렌더러를 모두 감싸는 범위
        private static bool TryGetMapBounds(out Bounds bounds)
        {
            bounds = default;
            int groundLayer = LayerMask.NameToLayer("Ground");
            bool hasAny = false;
            foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (renderer.gameObject.layer != groundLayer || renderer.enabled == false) continue;
                if (renderer is MeshRenderer == false && renderer is SkinnedMeshRenderer == false) continue;

                if (hasAny) bounds.Encapsulate(renderer.bounds);
                else bounds = renderer.bounds;
                hasAny = true;
            }
            return hasAny;
        }

        // 맵 위에서 바로 아래를 정사영으로 찍는다 (UI · 반투명 효과 레이어는 뺀다)
        private static Texture2D Render(Bounds bounds, float worldSize)
        {
            GameObject cameraObject = new GameObject("MiniMapCaptureCamera");
            try
            {
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = worldSize * 0.5f;
                camera.aspect = 1f;
                camera.transform.position = new Vector3(bounds.center.x, bounds.max.y + 50f, bounds.center.z);
                camera.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // 아래를 보고, 사진 위쪽 = 월드 +z
                camera.nearClipPlane = 0.3f;
                camera.farClipPlane = bounds.size.y + 200f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0f, 0f, 0f, 0f); // 맵 밖은 투명 (미니맵 배경색이 보인다)
                camera.cullingMask = ~LayerMask.GetMask("UI", "TransparentFX", "Ignore Raycast");

                RenderTexture renderTexture = RenderTexture.GetTemporary(TextureSize, TextureSize, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = renderTexture;
                camera.Render();

                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = renderTexture;
                Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, TextureSize, TextureSize), 0, 0);
                texture.Apply();
                RenderTexture.active = previous;

                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(renderTexture);
                return texture;
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
            }
        }

        // PNG로 덮어쓰고 스프라이트로 가져온다
        private static Sprite SaveSprite(Texture2D texture)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MapPath));
            File.WriteAllBytes(MapPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(MapPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(MapPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = TextureSize;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(MapPath);
        }
    }
}
// ===== 새로 추가 끝 =====
