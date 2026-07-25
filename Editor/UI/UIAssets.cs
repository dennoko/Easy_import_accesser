using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace EasyImportAccessor
{
    /// <summary>
    /// UXML / USS のロード。
    ///
    /// 原則は GUID ロードだが、このツールは .meta を配布物に含めない運用のため、
    /// 別環境では GUID が振り直される。その場合に備えてアセット名での探索にフォールバックする。
    /// </summary>
    internal static class UIAssets
    {
        public const string ThemeUssGuid = "7a1c4e9d2b6f4a018c35d7e0b9f21463";
        public const string ToolUssGuid = "8b2d5f0e3c7a4b129d46e8f1c0a32574";
        public const string WindowUxmlGuid = "9c3e601f4d8b5c23ae57f902d1b43685";
        public const string CardUxmlGuid = "ad4f71205e9c6d34bf680a13e2c54796";

        public static StyleSheet LoadStyleSheet(string guid, string assetName)
        {
            return Load<StyleSheet>(guid, assetName, "t:StyleSheet");
        }

        public static VisualTreeAsset LoadVisualTree(string guid, string assetName)
        {
            return Load<VisualTreeAsset>(guid, assetName, "t:VisualTreeAsset");
        }

        private static T Load<T>(string guid, string assetName, string typeFilter) where T : Object
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(path))
            {
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null)
                    return asset;
            }

            string[] guids = AssetDatabase.FindAssets($"{assetName} {typeFilter}");
            for (int i = 0; i < guids.Length; i++)
            {
                string candidate = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (System.IO.Path.GetFileNameWithoutExtension(candidate) != assetName)
                    continue;

                T asset = AssetDatabase.LoadAssetAtPath<T>(candidate);
                if (asset != null)
                    return asset;
            }

            Debug.LogWarning($"[EasyImportAccessor] {assetName} が見つかりません（GUID: {guid}）。");
            return null;
        }
    }
}
