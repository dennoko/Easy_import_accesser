using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace EasyImportAccessor
{
    /// <summary>
    /// 履歴カード 1 枚を組み立てる。
    /// レイアウトは RecordCard.uxml、繰り返し要素（チップ・ツリー）だけを C# で生成する。
    /// </summary>
    internal class RecordCardFactory
    {
        private const int MaxTreeItems = 400;

        private readonly VisualTreeAsset cardTemplate;
        private readonly Action refresh;
        private readonly Action<string> setStatus;

        /// <summary>展開状態はカード再生成をまたいで保持する。</summary>
        private readonly HashSet<string> expandedRecordIds = new HashSet<string>();

        public RecordCardFactory(VisualTreeAsset cardTemplate, Action refresh, Action<string> setStatus)
        {
            this.cardTemplate = cardTemplate;
            this.refresh = refresh;
            this.setStatus = setStatus;
        }

        public VisualElement Create(ImportRecord record)
        {
            VisualElement card = cardTemplate.CloneTree().Q<VisualElement>(className: "eia-card");
            if (card == null)
                return new Label($"カードのテンプレートを読み込めませんでした: {record.DisplayName}");

            // CloneTree が返す TemplateContainer から切り離してから使う
            card.RemoveFromHierarchy();

            card.EnableInClassList("eia-card--update", record.kind == RecordKind.Update);

            BindHeader(card, record);
            BindChips(card, record);
            BindActions(card, record);

            return card;
        }

        // ----------------------------------------------------------- header

        private void BindHeader(VisualElement card, ImportRecord record)
        {
            string category = FindCategoryLabelId(record);

            VisualElement bar = card.Q<VisualElement>("category-bar");
            ApplyLabelColor(bar, category);

            card.Q<Label>("title").text = record.DisplayName;
            card.Q<Label>("subtitle").text = BuildSubtitle(record);
            card.Q<Label>("timestamp").text = record.TimestampLocal.ToString("yyyy/MM/dd HH:mm");

            Button favorite = card.Q<Button>("favorite-button");
            favorite.EnableInClassList("eia-icon-button--on", record.favorite);
            favorite.clicked += () =>
            {
                record.favorite = !record.favorite;
                ActivityStore.MarkDirty();
                favorite.EnableInClassList("eia-icon-button--on", record.favorite);
            };

            card.Q<Button>("delete-button").clicked += () =>
            {
                if (!EditorUtility.DisplayDialog("履歴の削除",
                        $"「{record.DisplayName}」の履歴を削除しますか？\nアセット自体は削除されません。",
                        "削除", "キャンセル"))
                    return;

                ActivityStore.RemoveRecord(record);
                refresh();
            };
        }

        private static string FindCategoryLabelId(ImportRecord record)
        {
            if (record == null || record.labels == null)
                return LabelCatalog.Unclassified;

            for (int i = 0; i < record.labels.Count; i++)
            {
                AssignedLabel l = record.labels[i];
                if (l != null && LabelCatalog.IsCategory(l.labelId))
                    return l.labelId;
            }

            return LabelCatalog.Unclassified;
        }

        private static string BuildSubtitle(ImportRecord record)
        {
            string root = record.rootPaths.Count > 0 ? record.rootPaths[0] : "-";
            string kind = record.kind == RecordKind.Update ? "更新" : "インポート";
            return $"{kind} · {root} · {record.entries.Count} ファイル · {FormatBytes(record.TotalBytes)}";
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024)
                return $"{bytes / (1024f * 1024f * 1024f):0.0} GB";
            if (bytes >= 1024L * 1024)
                return $"{bytes / (1024f * 1024f):0.0} MB";
            if (bytes >= 1024)
                return $"{bytes / 1024f:0.0} KB";
            return $"{bytes} B";
        }

        // ------------------------------------------------------------ chips

        private void BindChips(VisualElement card, ImportRecord record)
        {
            VisualElement row = card.Q<VisualElement>("chip-row");
            row.Clear();

            List<AssignedLabel> ordered = new List<AssignedLabel>(record.labels);
            ordered.Sort((a, b) => SortWeight(a).CompareTo(SortWeight(b)));

            for (int i = 0; i < ordered.Count; i++)
                row.Add(CreateLabelChip(record, ordered[i]));
        }

        private static int SortWeight(AssignedLabel label)
        {
            LabelDefinition def = LabelCatalog.Get(label.labelId);
            if (def == null)
                return 9;

            switch (def.kind)
            {
                case LabelKind.Category: return 0;
                case LabelKind.Custom: return 1;
                case LabelKind.Feature: return 2;
                default: return 3;
            }
        }

        private Button CreateLabelChip(ImportRecord record, AssignedLabel label)
        {
            Button chip = new Button();
            chip.AddToClassList("eia-chip");
            chip.EnableInClassList("eia-chip--tentative", label.IsTentative);

            VisualElement dot = new VisualElement();
            dot.AddToClassList("eia-chip-dot");
            ApplyLabelColor(dot, label.labelId);
            chip.Add(dot);

            string text = LabelCatalog.DisplayName(label.labelId);
            if (label.IsTentative)
                text += "  推定";

            Label caption = new Label(text);
            caption.AddToClassList("eia-chip-label");
            chip.Add(caption);

            chip.tooltip = label.IsTentative
                ? "自動判定（未確定）。クリックして確定・変更できます。"
                : "クリックして変更・削除できます。";

            chip.clicked += () => ShowChipMenu(record, label);
            return chip;
        }

        private void ShowChipMenu(ImportRecord record, AssignedLabel label)
        {
            GenericMenu menu = new GenericMenu();

            if (label.IsTentative)
            {
                menu.AddItem(new GUIContent("このラベルで確定"), false, () =>
                {
                    label.userConfirmed = true;
                    label.confidence = LabelConfidence.Confirmed;
                    MarkReviewedIfDone(record);
                    ActivityStore.MarkDirty();
                    refresh();
                    setStatus($"「{LabelCatalog.DisplayName(label.labelId)}」を確定しました。");
                });
                menu.AddSeparator(string.Empty);
            }

            if (LabelCatalog.IsCategory(label.labelId))
            {
                foreach (LabelDefinition def in LabelCatalog.Categories)
                {
                    LabelDefinition captured = def;
                    menu.AddItem(new GUIContent($"分類を変更/{captured.name}"), captured.id == label.labelId, () =>
                    {
                        label.labelId = captured.id;
                        label.userConfirmed = true;
                        label.confidence = LabelConfidence.Confirmed;
                        MarkReviewedIfDone(record);
                        ActivityStore.MarkDirty();
                        refresh();
                        setStatus($"分類を「{captured.name}」に変更しました。");
                    });
                }
                menu.AddSeparator(string.Empty);
            }

            menu.AddItem(new GUIContent("このラベルを外す"), false, () =>
            {
                record.labels.Remove(label);
                MarkReviewedIfDone(record);
                ActivityStore.MarkDirty();
                refresh();
            });

            menu.ShowAsContext();
        }

        private static void MarkReviewedIfDone(ImportRecord record)
        {
            record.labelsReviewed = !record.labels.Exists(l => l.IsTentative);
        }

        /// <summary>
        /// 組み込みラベルは USS クラスで着色し、ユーザー定義ラベルだけ
        /// データとしての色をインラインで適用する。
        /// </summary>
        private static void ApplyLabelColor(VisualElement element, string labelId)
        {
            if (element == null)
                return;

            LabelDefinition def = LabelCatalog.Get(labelId);
            if (def == null)
                return;

            if (def.kind == LabelKind.Custom)
            {
                element.style.backgroundColor = LabelCatalog.ColorOf(labelId);
                return;
            }

            element.AddToClassList("eia-chip-dot--" + labelId);
        }

        // ---------------------------------------------------------- actions

        private void BindActions(VisualElement card, ImportRecord record)
        {
            card.Q<Button>("select-button").clicked += () => SelectRecordAssets(record);

            card.Q<Button>("reveal-button").clicked += () =>
            {
                string path = FirstExistingRoot(record);
                if (string.IsNullOrEmpty(path))
                {
                    setStatus("対象のフォルダが見つかりません。");
                    return;
                }
                EditorUtility.RevealInFinder(Path.Combine(ActivityStore.ProjectRoot, path));
            };

            card.Q<Button>("add-label-button").clicked += () => ShowAddLabelMenu(record);

            card.Q<Button>("relabel-button").clicked += () =>
            {
                AutoLabeler.Apply(record);
                record.labelsReviewed = false;
                ActivityStore.MarkDirty();
                refresh();
                setStatus($"「{record.DisplayName}」を再スキャンしました。");
            };

            Button expand = card.Q<Button>("expand-button");
            ScrollView tree = card.Q<ScrollView>("tree-container");

            bool expanded = expandedRecordIds.Contains(record.id);
            ApplyExpanded(expand, tree, record, expanded);

            expand.clicked += () =>
            {
                bool next = !expandedRecordIds.Contains(record.id);
                if (next)
                    expandedRecordIds.Add(record.id);
                else
                    expandedRecordIds.Remove(record.id);

                ApplyExpanded(expand, tree, record, next);
            };
        }

        private void ApplyExpanded(Button expand, ScrollView tree, ImportRecord record, bool expanded)
        {
            expand.text = expanded ? "▲ 閉じる" : "▼ 中身";
            tree.EnableInClassList("eia-hidden", !expanded);

            if (expanded && tree.contentContainer.childCount == 0)
                BuildTree(record, tree);
        }

        private void ShowAddLabelMenu(ImportRecord record)
        {
            GenericMenu menu = new GenericMenu();

            foreach (LabelDefinition def in LabelCatalog.All)
            {
                LabelDefinition captured = def;
                if (record.HasLabel(captured.id))
                    continue;

                string group = KindLabel(captured.kind);
                menu.AddItem(new GUIContent($"{group}/{captured.name}"), false, () =>
                {
                    if (captured.kind == LabelKind.Category)
                        record.labels.RemoveAll(l => LabelCatalog.IsCategory(l.labelId));

                    record.labels.Add(new AssignedLabel
                    {
                        labelId = captured.id,
                        confidence = LabelConfidence.Confirmed,
                        userAdded = true,
                    });

                    MarkReviewedIfDone(record);
                    ActivityStore.MarkDirty();
                    refresh();
                });
            }

            menu.ShowAsContext();
        }

        private static string KindLabel(LabelKind kind)
        {
            switch (kind)
            {
                case LabelKind.Category: return "分類";
                case LabelKind.Content: return "構成";
                case LabelKind.Feature: return "特徴";
                default: return "ユーザー定義";
            }
        }

        private void SelectRecordAssets(ImportRecord record)
        {
            List<UnityEngine.Object> objects = new List<UnityEngine.Object>();

            for (int i = 0; i < record.entries.Count; i++)
            {
                string path = CurrentPath(record.entries[i]);
                if (string.IsNullOrEmpty(path))
                    continue;

                UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset != null)
                    objects.Add(asset);
            }

            if (objects.Count == 0)
            {
                setStatus("選択できるアセットが残っていません。");
                return;
            }

            Selection.objects = objects.ToArray();

            string root = FirstExistingRoot(record);
            UnityEngine.Object pingTarget = string.IsNullOrEmpty(root)
                ? objects[0]
                : AssetDatabase.LoadMainAssetAtPath(root);

            EditorGUIUtility.PingObject(pingTarget != null ? pingTarget : objects[0]);
            setStatus($"{objects.Count} 件を選択しました。");
        }

        private static string FirstExistingRoot(ImportRecord record)
        {
            for (int i = 0; i < record.rootGuids.Count; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(record.rootGuids[i]);
                if (!string.IsNullOrEmpty(path))
                    return path;
            }

            for (int i = 0; i < record.rootPaths.Count; i++)
            {
                if (AssetDatabase.IsValidFolder(record.rootPaths[i]))
                    return record.rootPaths[i];
            }

            return null;
        }

        /// <summary>GUID から現在のパスを解決する。移動・リネーム後も追従する。</summary>
        public static string CurrentPath(AssetEntry entry)
        {
            if (entry == null)
                return null;

            if (!string.IsNullOrEmpty(entry.guid))
            {
                string path = AssetDatabase.GUIDToAssetPath(entry.guid);
                if (!string.IsNullOrEmpty(path))
                {
                    entry.lastKnownPath = path;
                    return path;
                }
            }

            return null;
        }

        // ------------------------------------------------------------- tree

        private void BuildTree(ImportRecord record, ScrollView tree)
        {
            string root = record.rootPaths.Count > 0 ? record.rootPaths[0].TrimEnd('/') : "Assets";

            SortedDictionary<string, List<string>> byFolder =
                new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            int missing = 0;

            for (int i = 0; i < record.entries.Count; i++)
            {
                AssetEntry entry = record.entries[i];
                string path = CurrentPath(entry);

                if (string.IsNullOrEmpty(path))
                {
                    missing++;
                    continue;
                }

                if (AssetDatabase.IsValidFolder(path))
                    continue;

                int slash = path.LastIndexOf('/');
                string folder = slash > 0 ? path.Substring(0, slash) : path;

                if (!byFolder.TryGetValue(folder, out List<string> files))
                {
                    files = new List<string>();
                    byFolder[folder] = files;
                }
                files.Add(path);
            }

            int shown = 0;
            foreach (KeyValuePair<string, List<string>> pair in byFolder)
            {
                tree.Add(CreateFolderLabel(pair.Key, root));

                pair.Value.Sort(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < pair.Value.Count; i++)
                {
                    if (shown >= MaxTreeItems)
                    {
                        tree.Add(CreateMoreLabel(record.entries.Count - shown));
                        return;
                    }

                    tree.Add(CreateFileItem(pair.Value[i]));
                    shown++;
                }
            }

            if (missing > 0)
                tree.Add(CreateMissingLabel(missing));

            if (shown == 0 && missing == 0)
                tree.Add(CreateMoreLabel(0));
        }

        private static Label CreateFolderLabel(string folder, string root)
        {
            string display = folder.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                ? folder.Substring(Math.Min(root.Length + 1, folder.Length))
                : folder;

            Label label = new Label(string.IsNullOrEmpty(display) ? "/" : display + "/");
            label.AddToClassList("eia-tree-folder");
            return label;
        }

        private static Button CreateFileItem(string path)
        {
            Button item = new Button();
            item.AddToClassList("eia-tree-item");

            Image icon = new Image { image = AssetDatabase.GetCachedIcon(path) };
            icon.AddToClassList("eia-tree-icon");
            item.Add(icon);
            item.Add(new Label(Path.GetFileName(path)));

            item.tooltip = path;
            item.clicked += () =>
            {
                UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset == null)
                    return;

                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            };

            return item;
        }

        private static Label CreateMoreLabel(int remaining)
        {
            Label label = new Label(remaining > 0
                ? $"他 {remaining} 件（表示を省略）"
                : "表示できるファイルがありません。");
            label.AddToClassList("eia-tree-more");
            return label;
        }

        private static Label CreateMissingLabel(int missing)
        {
            Label label = new Label($"{missing} 件は既に削除されています。");
            label.AddToClassList("eia-tree-more");
            return label;
        }
    }
}
