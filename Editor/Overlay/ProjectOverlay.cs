using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccessor
{
    /// <summary>
    /// Project ウィンドウで、直近に「新規インポート」されたアセットに枠線を描く。
    ///
    /// 描画フックは非常に高頻度で呼ばれるため、レコード確定時に GUID → 段数の辞書を作っておき、
    /// OnGUI では辞書引き 1 回だけで済ませる。
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectOverlay
    {
        private const float BorderWidth = 2f;

        private static Dictionary<string, int> levelByGuid;
        private static Color[] levelColors;

        static ProjectOverlay()
        {
            EditorApplication.projectWindowItemOnGUI += OnProjectWindowItemGUI;
            ActivityStore.Changed += Refresh;

            EditorApplication.delayCall += () =>
            {
                Refresh();
                EditorApplication.RepaintProjectWindow();
            };
        }

        /// <summary>ハイライト対象を作り直す。</summary>
        public static void Refresh()
        {
            levelByGuid = null;
            levelColors = null;
        }

        private static void OnProjectWindowItemGUI(string guid, Rect selectionRect)
        {
            if (!ActivityStore.Settings.highlightEnabled)
                return;

            EnsureBuilt();

            if (levelByGuid.Count == 0 || !levelByGuid.TryGetValue(guid, out int level))
                return;

            if (level < 0 || level >= levelColors.Length)
                return;

            DrawBorder(selectionRect, levelColors[level]);
        }

        private static void DrawBorder(Rect rect, Color color)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, BorderWidth), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - BorderWidth, rect.width, BorderWidth), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, BorderWidth, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - BorderWidth, rect.y, BorderWidth, rect.height), color);
        }

        private static void EnsureBuilt()
        {
            if (levelByGuid != null)
                return;

            EasyImportSettings settings = ActivityStore.Settings;
            int levels = Mathf.Clamp(settings.highlightLevels, 1, settings.highlightColors.Count);

            levelColors = new Color[levels];
            for (int i = 0; i < levels; i++)
            {
                levelColors[i] = ColorUtility.TryParseHtmlString(settings.highlightColors[i], out Color color)
                    ? color
                    : Color.gray;
            }

            levelByGuid = new Dictionary<string, int>();

            int level = 0;
            List<ImportRecord> records = ActivityStore.Records;

            for (int i = 0; i < records.Count && level < levels; i++)
            {
                ImportRecord record = records[i];
                if (record.kind != RecordKind.Import)
                    continue;

                RegisterRecord(record, level);
                level++;
            }
        }

        private static void RegisterRecord(ImportRecord record, int level)
        {
            HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < record.entries.Count; i++)
            {
                AssetEntry entry = record.entries[i];

                if (!string.IsNullOrEmpty(entry.guid) && !levelByGuid.ContainsKey(entry.guid))
                    levelByGuid[entry.guid] = level;

                CollectParentFolders(entry.lastKnownPath, folders);
            }

            // 中身が新しいフォルダにも枠を出す（畳んだ状態でも気付けるように）
            foreach (string folder in folders)
            {
                string guid = AssetDatabase.AssetPathToGUID(folder);
                if (!string.IsNullOrEmpty(guid) && !levelByGuid.ContainsKey(guid))
                    levelByGuid[guid] = level;
            }
        }

        private static void CollectParentFolders(string assetPath, HashSet<string> folders)
        {
            if (string.IsNullOrEmpty(assetPath))
                return;

            int slash = assetPath.LastIndexOf('/');
            while (slash > 0)
            {
                string folder = assetPath.Substring(0, slash);

                // "Assets" 自体は常に光ってしまうので対象外
                if (folder.IndexOf('/') < 0)
                    break;

                if (!folders.Add(folder))
                    break; // ここから上は登録済み

                slash = folder.LastIndexOf('/');
            }
        }
    }
}
