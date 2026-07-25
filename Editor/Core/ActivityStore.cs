using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccessor
{
    /// <summary>
    /// ツールの設定。UserSettings/EasyImportAccessor/settings.json に保存される。
    /// </summary>
    [Serializable]
    public class EasyImportSettings
    {
        public List<string> ignorePatterns = new List<string>();

        /// <summary>既存フォルダ配下でこの数未満の新規ファイルは製品インポートとみなさない。</summary>
        public int minNewFilesForRecord = 3;

        public bool highlightEnabled = true;

        /// <summary>Project ウィンドウで色分けする直近バッチ数。</summary>
        public int highlightLevels = 3;

        public List<string> highlightColors = new List<string> { "#FF4136", "#FFB74D", "#BDBDBD" };

        public int updateHistoryLimit = 200;
        public int updateHistoryDays = 30;

        public List<LabelDefinition> customLabels = new List<LabelDefinition>();
    }

    /// <summary>
    /// 履歴・設定の永続化。保存先は Assets の外（UserSettings/）なので、
    /// meta ファイルや再インポートの副作用が発生しない。
    /// </summary>
    public static class ActivityStore
    {
        private const int CurrentVersion = 1;

        private static List<ImportRecord> records;
        private static EasyImportSettings settings;
        private static bool saveScheduled;

        /// <summary>履歴または設定が変化したときに発火する（UI 更新用）。</summary>
        public static event Action Changed;

        public static string ProjectRoot =>
            Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        public static string StoreDirectory =>
            Path.Combine(ProjectRoot, "UserSettings", "EasyImportAccessor");

        public static string RecordsPath => Path.Combine(StoreDirectory, "records.json");

        public static string SettingsPath => Path.Combine(StoreDirectory, "settings.json");

        public static string LedgerPath => Path.Combine(StoreDirectory, "known_guids.txt");

        /// <summary>新しい順にソート済みの全レコード。</summary>
        public static List<ImportRecord> Records
        {
            get
            {
                if (records == null)
                    LoadRecords();
                return records;
            }
        }

        public static EasyImportSettings Settings
        {
            get
            {
                if (settings == null)
                    LoadSettings();
                return settings;
            }
        }

        [Serializable]
        private class RecordCollection
        {
            public int version = CurrentVersion;
            public List<ImportRecord> records = new List<ImportRecord>();
        }

        public static void EnsureDirectory()
        {
            if (!Directory.Exists(StoreDirectory))
                Directory.CreateDirectory(StoreDirectory);
        }

        // ---------------------------------------------------------------- records

        public static void AddRecord(ImportRecord record)
        {
            if (record == null)
                return;

            Records.Insert(0, record);
            TrimUpdateHistory();
            MarkDirty();
        }

        public static void RemoveRecord(ImportRecord record)
        {
            if (record == null)
                return;

            if (Records.Remove(record))
                MarkDirty();
        }

        public static void ClearRecords(RecordKind? kind = null)
        {
            if (kind.HasValue)
                Records.RemoveAll(r => r.kind == kind.Value);
            else
                Records.Clear();

            MarkDirty();
        }

        /// <summary>同じルートフォルダ GUID を持つ既存レコードを新しい順に探す。</summary>
        public static ImportRecord FindLatestByRootGuid(string rootGuid, ImportRecord exclude = null)
        {
            if (string.IsNullOrEmpty(rootGuid))
                return null;

            List<ImportRecord> all = Records;
            for (int i = 0; i < all.Count; i++)
            {
                ImportRecord r = all[i];
                if (r == exclude || r.kind != RecordKind.Import)
                    continue;
                if (r.rootGuids.Contains(rootGuid))
                    return r;
            }
            return null;
        }

        /// <summary>更新レーンだけを件数と日数でローテートする。インポート履歴は消さない。</summary>
        private static void TrimUpdateHistory()
        {
            EasyImportSettings s = Settings;
            long cutoff = DateTime.UtcNow.AddDays(-Mathf.Max(1, s.updateHistoryDays)).Ticks;

            int kept = 0;
            for (int i = records.Count - 1; i >= 0; i--)
            {
                ImportRecord r = records[i];
                if (r.kind != RecordKind.Update)
                    continue;

                if (r.timestampUtcTicks < cutoff)
                {
                    records.RemoveAt(i);
                    continue;
                }
            }

            for (int i = 0; i < records.Count; i++)
            {
                if (records[i].kind != RecordKind.Update)
                    continue;

                kept++;
                if (kept > Mathf.Max(1, s.updateHistoryLimit))
                {
                    records.RemoveAt(i);
                    i--;
                }
            }
        }

        private static void LoadRecords()
        {
            records = new List<ImportRecord>();

            try
            {
                if (!File.Exists(RecordsPath))
                    return;

                string json = File.ReadAllText(RecordsPath);
                if (string.IsNullOrEmpty(json))
                    return;

                RecordCollection collection = JsonUtility.FromJson<RecordCollection>(json);
                if (collection?.records != null)
                    records = collection.records;

                records.Sort((a, b) => b.timestampUtcTicks.CompareTo(a.timestampUtcTicks));
            }
            catch (Exception e)
            {
                Debug.LogError($"[EasyImportAccessor] 履歴の読み込みに失敗しました: {e.Message}");
                records = new List<ImportRecord>();
            }
        }

        // --------------------------------------------------------------- settings

        private static void LoadSettings()
        {
            settings = new EasyImportSettings();

            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    if (!string.IsNullOrEmpty(json))
                    {
                        EasyImportSettings loaded = JsonUtility.FromJson<EasyImportSettings>(json);
                        if (loaded != null)
                            settings = loaded;
                    }
                }
                else
                {
                    settings.ignorePatterns = new List<string>(IgnoreRules.DefaultPatterns);
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[EasyImportAccessor] 設定の読み込みに失敗しました: {e.Message}");
                settings = new EasyImportSettings { ignorePatterns = new List<string>(IgnoreRules.DefaultPatterns) };
            }

            if (settings.ignorePatterns == null)
                settings.ignorePatterns = new List<string>(IgnoreRules.DefaultPatterns);
            if (settings.customLabels == null)
                settings.customLabels = new List<LabelDefinition>();
            if (settings.highlightColors == null || settings.highlightColors.Count == 0)
                settings.highlightColors = new List<string> { "#FF4136", "#FFB74D", "#BDBDBD" };
        }

        public static void SaveSettings()
        {
            try
            {
                EnsureDirectory();
                File.WriteAllText(SettingsPath, JsonUtility.ToJson(Settings, true));
                IgnoreRules.ClearCache();
                LabelCatalog.InvalidateCache();
                RaiseChanged();
            }
            catch (Exception e)
            {
                Debug.LogError($"[EasyImportAccessor] 設定の保存に失敗しました: {e.Message}");
            }
        }

        // ------------------------------------------------------------------ save

        /// <summary>保存を次のエディタフレームまで遅延させ、連続した変更をまとめる。</summary>
        public static void MarkDirty()
        {
            RaiseChanged();

            if (saveScheduled)
                return;

            saveScheduled = true;
            EditorApplication.delayCall += () =>
            {
                saveScheduled = false;
                SaveRecords();
            };
        }

        public static void SaveRecords()
        {
            if (records == null)
                return;

            try
            {
                EnsureDirectory();
                RecordCollection collection = new RecordCollection { records = records };
                File.WriteAllText(RecordsPath, JsonUtility.ToJson(collection, false));
            }
            catch (Exception e)
            {
                Debug.LogError($"[EasyImportAccessor] 履歴の保存に失敗しました: {e.Message}");
            }
        }

        public static void RaiseChanged()
        {
            Changed?.Invoke();
        }

        /// <summary>ディスクから読み直す（外部で書き換えた場合や「全消去」後）。</summary>
        public static void Reload()
        {
            records = null;
            settings = null;
            LabelCatalog.InvalidateCache();
            IgnoreRules.ClearCache();
            RaiseChanged();
        }

        [InitializeOnLoadMethod]
        private static void RegisterQuitHook()
        {
            EditorApplication.quitting += () =>
            {
                if (records != null)
                    SaveRecords();
            };
        }
    }
}
