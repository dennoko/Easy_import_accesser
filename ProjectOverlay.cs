using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccesser
{
    /// <summary>
    /// Projectウィンドウ内の最新アセットに枠線を表示するクラス
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectOverlay
    {
        // ハイライトカラー（参考コードと同じ赤色、明るさは後で調整）
        private static Color highlightColor = Color.red;

        private static List<string> cachedRecentAssets = new List<string>();

        /// <summary>
        /// エディタ起動時に初期化
        /// </summary>
        static ProjectOverlay()
        {
            // 色を明るく調整（参考コードと同じ）
            highlightColor.r *= 1.6f;
            highlightColor.g *= 1.6f;
            highlightColor.b *= 1.6f;

            EditorApplication.projectWindowItemOnGUI += OnProjectWindowItemGUI;
            AssetActivityManager.OnDataChanged += RefreshCache;
            RefreshCache();
        }

        /// <summary>
        /// キャッシュを更新
        /// </summary>
        private static void RefreshCache()
        {
            cachedRecentAssets = AssetActivityManager.GetRecentAssets();
            Debug.Log($"[ProjectOverlay] Cache refreshed. {cachedRecentAssets.Count} assets tracked.");
        }

        /// <summary>
        /// Projectウィンドウの各アイテム描画時に呼ばれる（参考コードのロジックを使用）
        /// </summary>
        private static void OnProjectWindowItemGUI(string guid, Rect selectionRect)
        {
            if (cachedRecentAssets == null || cachedRecentAssets.Count == 0)
                return;

            // GUIDからパスに変換（参考コードと同じ）
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(assetPath))
                return;

            // cachedRecentAssetsの中に、このアセットパスで始まるパスがあるかチェック
            // かつ、実際にファイルが存在するかチェック（参考コードと同じ）
            string matchedPath = Array.Find(cachedRecentAssets.ToArray(), 
                path => path.StartsWith(assetPath) && File.Exists(path));

            if (matchedPath != null)
            {
                // 枠線のみを描画（外側の一定幅）
                float borderWidth = 2f;
                
                // 上辺
                Rect topRect = new Rect(selectionRect.x, selectionRect.y, selectionRect.width, borderWidth);
                // 下辺
                Rect bottomRect = new Rect(selectionRect.x, selectionRect.y + selectionRect.height - borderWidth, selectionRect.width, borderWidth);
                // 左辺
                Rect leftRect = new Rect(selectionRect.x, selectionRect.y, borderWidth, selectionRect.height);
                // 右辺
                Rect rightRect = new Rect(selectionRect.x + selectionRect.width - borderWidth, selectionRect.y, borderWidth, selectionRect.height);
                
                EditorGUI.DrawRect(topRect, highlightColor);
                EditorGUI.DrawRect(bottomRect, highlightColor);
                EditorGUI.DrawRect(leftRect, highlightColor);
                EditorGUI.DrawRect(rightRect, highlightColor);
            }
        }
    }
}
