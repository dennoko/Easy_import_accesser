using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccesser
{
    /// <summary>
    /// アセットのインポート・更新を監視し、履歴データを管理するクラス
    /// </summary>
    public class AssetActivityManager : AssetPostprocessor
    {
        // SessionStateのキー
        private const string SESSION_KEY_RECENT = "AssetActivityManager_RecentAssets";
        private const string SESSION_KEY_HISTORY = "AssetActivityManager_History";

        // データ構造
        private static List<string> recentAssetPaths = new List<string>(); // 最新のインポートアセットパス
        private static List<ImportBatch> importBatchHistory = new List<ImportBatch>(); // インポート履歴

        // 変更通知イベント
        public static event Action OnDataChanged;

        /// <summary>
        /// インポートバッチ（1回のインポート処理群）の情報
        /// </summary>
        [Serializable]
        public class ImportBatch
        {
            public string timestamp; // タイムスタンプ
            public List<string> assetPaths; // インポートされたアセットのパスリスト
            public List<string> assetGUIDs; // インポートされたアセットのGUIDリスト

            public ImportBatch(string timestamp, List<string> paths, List<string> guids)
            {
                this.timestamp = timestamp;
                this.assetPaths = paths;
                this.assetGUIDs = guids;
            }
        }

        /// <summary>
        /// シリアライズ用のラッパークラス
        /// </summary>
        [Serializable]
        private class SerializableData
        {
            public List<string> recentPaths;
            public List<ImportBatch> batches;
        }

        /// <summary>
        /// エディタ起動時にデータを復元
        /// </summary>
        [InitializeOnLoadMethod]
        private static void Initialize()
        {
            LoadData();
            EditorApplication.quitting += SaveData;
        }

        /// <summary>
        /// アセットのインポート・更新・移動を検知
        /// </summary>
        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            // 変更があったアセットを収集
            List<string> changedAssets = new List<string>();
            changedAssets.AddRange(importedAssets);
            changedAssets.AddRange(movedAssets);

            if (changedAssets.Count == 0)
                return;

            // GUIDを取得
            List<string> changedGUIDs = new List<string>();
            foreach (string path in changedAssets)
            {
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (!string.IsNullOrEmpty(guid))
                {
                    changedGUIDs.Add(guid);
                }
            }

            if (changedGUIDs.Count == 0)
                return;

            // タイムスタンプを生成
            string timestamp = DateTime.Now.ToString("HH:mm:ss");

            // インポートバッチを履歴に追加
            ImportBatch batch = new ImportBatch(timestamp, changedAssets.ToList(), changedGUIDs);
            importBatchHistory.Insert(0, batch); // 最新のものを先頭に追加

            // 履歴は最大100件まで保持
            if (importBatchHistory.Count > 100)
            {
                importBatchHistory.RemoveRange(100, importBatchHistory.Count - 100);
            }

            // 最新のインポートアセットパスを保持（参考コードと同じ方式）
            recentAssetPaths = new List<string>(changedAssets);

            // データを保存
            SaveData();

            // 変更を通知
            OnDataChanged?.Invoke();

            // Projectウィンドウを再描画
            EditorApplication.RepaintProjectWindow();

            Debug.Log($"[AssetActivityManager] {changedAssets.Count} assets imported/updated at {timestamp}");
        }

        /// <summary>
        /// 最新のインポートアセットパスを取得
        /// </summary>
        public static List<string> GetRecentAssets()
        {
            return new List<string>(recentAssetPaths);
        }

        /// <summary>
        /// インポート履歴を取得
        /// </summary>
        public static List<ImportBatch> GetImportHistory()
        {
            return new List<ImportBatch>(importBatchHistory);
        }

        /// <summary>
        /// データをSessionStateに保存
        /// </summary>
        private static void SaveData()
        {
            try
            {
                SerializableData data = new SerializableData
                {
                    recentPaths = recentAssetPaths,
                    batches = importBatchHistory
                };

                string json = JsonUtility.ToJson(data, false);
                SessionState.SetString(SESSION_KEY_RECENT, json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[AssetActivityManager] Failed to save data: {e.Message}");
            }
        }

        /// <summary>
        /// データをSessionStateから読み込み
        /// </summary>
        private static void LoadData()
        {
            try
            {
                string json = SessionState.GetString(SESSION_KEY_RECENT, "");
                if (!string.IsNullOrEmpty(json))
                {
                    SerializableData data = JsonUtility.FromJson<SerializableData>(json);
                    if (data != null)
                    {
                        recentAssetPaths = data.recentPaths ?? new List<string>();
                        importBatchHistory = data.batches ?? new List<ImportBatch>();
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[AssetActivityManager] Failed to load data: {e.Message}");
                recentAssetPaths = new List<string>();
                importBatchHistory = new List<ImportBatch>();
            }
        }

        /// <summary>
        /// 履歴をクリア
        /// </summary>
        public static void ClearHistory()
        {
            recentAssetPaths.Clear();
            importBatchHistory.Clear();
            SaveData();
            OnDataChanged?.Invoke();
            EditorApplication.RepaintProjectWindow();
        }
    }
}
