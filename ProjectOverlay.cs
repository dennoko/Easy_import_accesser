using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccesser
{
    /// <summary>
    /// Projectウィンドウ内の最新アセットに枠線を表示するクラス（参考コードベース）
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectOverlay
    {
        // ハイライトカラー（最新から順に：赤、オレンジ、グレー）
        private static readonly Color[] highlightColors = new Color[]
        {
            new Color(1.6f, 0f, 0f, 1f),        // 赤（最新バッチ）
            new Color(1.6f, 0.8f, 0f, 1f),      // オレンジ（1つ前のバッチ）
            new Color(0.8f, 0.8f, 0.8f, 1f)     // グレー（2つ前のバッチ）
        };

        /// <summary>
        /// エディタ起動時に初期化
        /// </summary>
        static ProjectOverlay()
        {
            EditorApplication.projectWindowItemOnGUI += OnProjectWindowItemGUI;
        }

        /// <summary>
        /// Projectウィンドウの各アイテム描画時に呼ばれる
        /// </summary>
        private static void OnProjectWindowItemGUI(string guid, Rect selectionRect)
        {
            List<List<string>> recentBatches = AssetActivityManager.GetRecentBatches();
            
            if (recentBatches == null || recentBatches.Count == 0)
                return;

            // GUIDからパスに変換
            string assetPath = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(assetPath))
                return;

            // どのバッチに含まれているかチェック（参考コードのロジック）
            int batchIndex = -1;
            for (int i = 0; i < recentBatches.Count && i < 3; i++)
            {
                string matchedPath = Array.Find(recentBatches[i].ToArray(), 
                    path => path.StartsWith(assetPath) && File.Exists(path));
                
                if (matchedPath != null)
                {
                    batchIndex = i;
                    break;
                }
            }

            if (batchIndex >= 0)
            {
                // バッチインデックスに応じた色を取得
                Color borderColor = highlightColors[batchIndex];
                
                // 枠線のみを描画
                float borderWidth = 2f;
                
                EditorGUI.DrawRect(new Rect(selectionRect.x, selectionRect.y, selectionRect.width, borderWidth), borderColor);
                EditorGUI.DrawRect(new Rect(selectionRect.x, selectionRect.y + selectionRect.height - borderWidth, selectionRect.width, borderWidth), borderColor);
                EditorGUI.DrawRect(new Rect(selectionRect.x, selectionRect.y, borderWidth, selectionRect.height), borderColor);
                EditorGUI.DrawRect(new Rect(selectionRect.x + selectionRect.width - borderWidth, selectionRect.y, borderWidth, selectionRect.height), borderColor);
            }
        }
    }
}
