using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccessor
{
    /// <summary>
    /// 「このプロジェクトで既に見たことがある GUID」の台帳。
    /// 新規インポートと既存アセットの更新を区別するための土台。
    ///
    /// 初回に全アセットを走査すると重いため、
    ///   baselineUtc（ツールが最初に動いた時刻）より前に作成されたファイルは
    ///   「ツール導入前から存在した資産」とみなして履歴に載せない、
    /// という運用でスキャンを避ける。
    /// </summary>
    public static class KnownAssetLedger
    {
        private const string BaselineHeader = "#baseline:";

        private static HashSet<string> knownGuids;
        private static long baselineUtcTicks;
        private static bool dirty;
        private static bool saveScheduled;

        public static DateTime BaselineUtc
        {
            get
            {
                EnsureLoaded();
                return new DateTime(baselineUtcTicks, DateTimeKind.Utc);
            }
        }

        public static int Count
        {
            get
            {
                EnsureLoaded();
                return knownGuids.Count;
            }
        }

        public static bool IsKnown(string guid)
        {
            EnsureLoaded();
            return !string.IsNullOrEmpty(guid) && knownGuids.Contains(guid);
        }

        public static void Add(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return;

            EnsureLoaded();
            if (knownGuids.Add(guid))
                MarkDirty();
        }

        public static void Remove(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return;

            EnsureLoaded();
            if (knownGuids.Remove(guid))
                MarkDirty();
        }

        /// <summary>
        /// ファイルの作成時刻がベースラインより前か。
        /// unitypackage の展開やドラッグ＆ドロップで入ったファイルは作成時刻が「今」になるため、
        /// これが true のものはツール導入前から存在した資産と判断できる。
        /// </summary>
        public static bool IsPreBaselineFile(string assetPath)
        {
            EnsureLoaded();

            try
            {
                string absolute = Path.Combine(ActivityStore.ProjectRoot, assetPath);
                if (File.Exists(absolute))
                    return File.GetCreationTimeUtc(absolute).Ticks < baselineUtcTicks;
                if (Directory.Exists(absolute))
                    return Directory.GetCreationTimeUtc(absolute).Ticks < baselineUtcTicks;
            }
            catch (Exception)
            {
                // 作成時刻が取れない場合は安全側（新規扱いしない）に倒す
                return true;
            }

            return false;
        }

        /// <summary>
        /// 台帳を作り直す。現存する全アセットの GUID を登録し、ベースラインを現在時刻へ進める。
        /// 以後は「今このプロジェクトにあるもの」がすべて既知になる。
        /// </summary>
        public static void RebuildBaseline()
        {
            EnsureLoaded();

            knownGuids.Clear();
            string[] allPaths = AssetDatabase.GetAllAssetPaths();
            for (int i = 0; i < allPaths.Length; i++)
            {
                if (!IgnoreRules.IsProjectAsset(allPaths[i]))
                    continue;

                string guid = AssetDatabase.AssetPathToGUID(allPaths[i]);
                if (!string.IsNullOrEmpty(guid))
                    knownGuids.Add(guid);
            }

            baselineUtcTicks = DateTime.UtcNow.Ticks;
            dirty = true;
            Save();

            Debug.Log($"[EasyImportAccessor] ベースラインを再構築しました（{knownGuids.Count} アセット）。");
        }

        private static void EnsureLoaded()
        {
            if (knownGuids != null)
                return;

            knownGuids = new HashSet<string>();
            baselineUtcTicks = 0;

            try
            {
                if (File.Exists(ActivityStore.LedgerPath))
                {
                    string[] lines = File.ReadAllLines(ActivityStore.LedgerPath);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (string.IsNullOrEmpty(line))
                            continue;

                        if (line.StartsWith(BaselineHeader, StringComparison.Ordinal))
                        {
                            long.TryParse(line.Substring(BaselineHeader.Length), out baselineUtcTicks);
                            continue;
                        }

                        knownGuids.Add(line);
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[EasyImportAccessor] GUID 台帳の読み込みに失敗しました: {e.Message}");
                knownGuids = new HashSet<string>();
                baselineUtcTicks = 0;
            }

            if (baselineUtcTicks == 0)
            {
                // 初回起動。この瞬間を境界にする。
                baselineUtcTicks = DateTime.UtcNow.Ticks;
                dirty = true;
                Save();
            }
        }

        private static void MarkDirty()
        {
            dirty = true;

            if (saveScheduled)
                return;

            saveScheduled = true;
            EditorApplication.delayCall += () =>
            {
                saveScheduled = false;
                Save();
            };
        }

        public static void Save()
        {
            if (!dirty || knownGuids == null)
                return;

            try
            {
                ActivityStore.EnsureDirectory();

                StringBuilder sb = new StringBuilder();
                sb.Append(BaselineHeader).Append(baselineUtcTicks).Append('\n');
                foreach (string guid in knownGuids)
                    sb.Append(guid).Append('\n');

                File.WriteAllText(ActivityStore.LedgerPath, sb.ToString());
                dirty = false;
            }
            catch (Exception e)
            {
                Debug.LogError($"[EasyImportAccessor] GUID 台帳の保存に失敗しました: {e.Message}");
            }
        }

        [InitializeOnLoadMethod]
        private static void RegisterQuitHook()
        {
            EditorApplication.quitting += Save;
        }
    }
}
