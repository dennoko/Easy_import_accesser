using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccesser
{
    /// <summary>
    /// アセットのインポート・更新を監視し、履歴データを管理するクラス
    /// </summary>
    public class AssetActivityManager : AssetPostprocessor
    {
        // 最新3バッチのインポートパスリスト
        private static List<List<string>> recentBatches = new List<List<string>>();
        
        // 同一フレーム検出用
        private static float lastImportTime = -1f;

        /// <summary>
        /// アセットのインポート・更新・移動を検知
        /// </summary>
        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (importedAssets.Length == 0)
                return;

            // 同一フレーム（同一インポート）かチェック
            if (lastImportTime == Time.time && recentBatches.Count > 0)
            {
                // 同じバッチに追加
                recentBatches[0].AddRange(importedAssets);
            }
            else
            {
                // 新しいバッチとして追加
                recentBatches.Insert(0, new List<string>(importedAssets));
            }
            
            lastImportTime = Time.time;

            // 最新3バッチのみ保持
            if (recentBatches.Count > 3)
            {
                recentBatches.RemoveRange(3, recentBatches.Count - 3);
            }

            // Projectウィンドウを再描画
            EditorApplication.RepaintProjectWindow();

            Debug.Log($"[AssetActivityManager] {importedAssets.Length} assets imported. Total batches: {recentBatches.Count}");
        }

        /// <summary>
        /// 最新3バッチを取得（色分け用）
        /// </summary>
        public static List<List<string>> GetRecentBatches()
        {
            return recentBatches;
        }
    }
}
