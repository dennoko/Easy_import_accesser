using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace EasyImportAccessor
{
    /// <summary>
    /// アセットパスの集合から履歴レコードを組み立てる。
    /// </summary>
    public static class RecordBuilder
    {
        public static ImportRecord Build(RecordKind kind, IList<string> assetPaths)
        {
            ImportRecord record = new ImportRecord
            {
                id = Guid.NewGuid().ToString("N"),
                kind = kind,
                timestampUtcTicks = DateTime.UtcNow.Ticks,
            };

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < assetPaths.Count; i++)
            {
                string path = assetPaths[i];
                if (string.IsNullOrEmpty(path) || !seen.Add(path))
                    continue;

                record.entries.Add(new AssetEntry
                {
                    guid = AssetDatabase.AssetPathToGUID(path),
                    lastKnownPath = path,
                    sizeBytes = GetSize(path),
                });
            }

            record.rootPaths = ComputeRoots(record.entries);
            for (int i = 0; i < record.rootPaths.Count; i++)
            {
                string rootGuid = AssetDatabase.AssetPathToGUID(record.rootPaths[i]);
                if (!string.IsNullOrEmpty(rootGuid))
                    record.rootGuids.Add(rootGuid);
            }

            return record;
        }

        /// <summary>
        /// 既にプロジェクトにあるフォルダを 1 つの製品として履歴に取り込む。
        /// ツール導入前からある資産をライブラリに載せるために使う。
        /// </summary>
        public static ImportRecord CreateFromFolder(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || !AssetDatabase.IsValidFolder(folderPath))
                return null;

            List<string> paths = new List<string> { folderPath };
            string[] guids = AssetDatabase.FindAssets(string.Empty, new[] { folderPath });

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!string.IsNullOrEmpty(path) && path != folderPath)
                    paths.Add(path);
            }

            ImportRecord record = Build(RecordKind.Import, paths);

            // 取り込んだフォルダそのものをルートとして扱う
            record.rootPaths = new List<string> { folderPath };
            record.rootGuids = new List<string>();
            string rootGuid = AssetDatabase.AssetPathToGUID(folderPath);
            if (!string.IsNullOrEmpty(rootGuid))
                record.rootGuids.Add(rootGuid);

            // 実際のインポート時刻は分からないので、フォルダの作成時刻を使う
            try
            {
                string absolute = Path.Combine(ActivityStore.ProjectRoot, folderPath);
                if (Directory.Exists(absolute))
                    record.timestampUtcTicks = Directory.GetCreationTimeUtc(absolute).Ticks;
            }
            catch (Exception)
            {
                // 取れなければ現在時刻のまま
            }

            for (int i = 0; i < record.entries.Count; i++)
                KnownAssetLedger.Add(record.entries[i].guid);

            AutoLabeler.Apply(record);
            return record;
        }

        public static long GetSize(string assetPath)
        {
            try
            {
                string absolute = Path.Combine(ActivityStore.ProjectRoot, assetPath);
                if (File.Exists(absolute))
                    return new FileInfo(absolute).Length;
            }
            catch (Exception)
            {
                // 取得できなければ 0 扱い
            }

            return 0;
        }

        /// <summary>
        /// パス集合の「最深共通祖先フォルダ」を求める。
        /// Assets 直下のトップフォルダごとにグループ化してから共通祖先を取るので、
        /// 1 回のインポートで複数の製品フォルダが作られても正しく分かれる。
        /// </summary>
        public static List<string> ComputeRoots(List<AssetEntry> entries)
        {
            Dictionary<string, List<string>> groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < entries.Count; i++)
            {
                string path = entries[i].lastKnownPath;
                if (string.IsNullOrEmpty(path))
                    continue;

                string[] parts = path.Split('/');
                string key = parts.Length >= 2 ? parts[0] + "/" + parts[1] : parts[0];

                // Assets 直下のファイルは Assets 自体をグループにする
                if (parts.Length == 2 && !AssetDatabase.IsValidFolder(path))
                    key = parts[0];

                if (!groups.TryGetValue(key, out List<string> list))
                {
                    list = new List<string>();
                    groups[key] = list;
                }
                list.Add(DirectoryOf(path));
            }

            List<string> roots = new List<string>();
            foreach (KeyValuePair<string, List<string>> group in groups)
            {
                string common = CommonAncestor(group.Value);
                roots.Add(string.IsNullOrEmpty(common) ? group.Key : common);
            }

            roots.Sort(StringComparer.OrdinalIgnoreCase);
            return roots;
        }

        private static string DirectoryOf(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath))
                return assetPath;

            int slash = assetPath.LastIndexOf('/');
            return slash > 0 ? assetPath.Substring(0, slash) : assetPath;
        }

        private static string CommonAncestor(List<string> directories)
        {
            if (directories.Count == 0)
                return null;

            string[] common = directories[0].Split('/');
            int length = common.Length;

            for (int i = 1; i < directories.Count; i++)
            {
                string[] parts = directories[i].Split('/');
                int max = Math.Min(length, parts.Length);
                int matched = 0;

                while (matched < max && string.Equals(common[matched], parts[matched], StringComparison.OrdinalIgnoreCase))
                    matched++;

                length = matched;
                if (length == 0)
                    break;
            }

            if (length == 0)
                return null;

            return string.Join("/", common, 0, length);
        }
    }
}
