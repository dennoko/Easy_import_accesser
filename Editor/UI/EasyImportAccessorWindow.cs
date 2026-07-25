using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace EasyImportAccessor
{
    /// <summary>
    /// インポート履歴の閲覧・ラベル管理・設定を行うメインウィンドウ。
    /// </summary>
    public class EasyImportAccessorWindow : EditorWindow
    {
        private const int PageSize = 50;

        private Label versionLabel;
        private Button versionReloadButton;
        private DennokoVersionChecker.Result _versionResult = new DennokoVersionChecker.Result
        {
            State = DennokoVersionChecker.State.Checking,
            LocalVersion = "0.1.0"
        };

        private enum SortMode
        {
            NewestFirst = 0,
            OldestFirst,
            NameAscending,
            FileCountDescending,
            SizeDescending,
        }

        private static readonly string[] SortLabels =
        {
            "新しい順", "古い順", "名前順", "ファイル数順", "容量順",
        };

        // ─── 標準フォント: OS のメイリオ ─────────────────────────────────
        // UI Toolkit のテキストは TextCore で描画されるため、レガシー Font ではなく
        // OS フォントから直接 SDF FontAsset を生成する。
        private const string UIFontFamily = "Meiryo";
        private static UnityEngine.TextCore.Text.FontAsset uiFontAsset;
        private static bool uiFontSearched;

        private VisualElement libraryView;
        private VisualElement settingsView;
        private VisualElement recordList;
        private Label emptyLabel;
        private Label summaryLabel;
        private Label statusLabel;
        private Button moreButton;
        private Button backButton;
        private VisualElement labelFilterRow;

        private Button tabImportButton;
        private Button tabUpdateButton;
        private Button tabAllButton;
        private Button reviewButton;
        private Button favoriteButton;

        private IVisualElementScheduledItem statusResetSchedule;
        private RecordCardFactory cardFactory;
        private bool refreshScheduled;

        // フィルタ状態
        private RecordKind? tabFilter = RecordKind.Import;
        private string searchText = string.Empty;
        private readonly HashSet<string> labelFilter = new HashSet<string>();
        private bool reviewOnly;
        private bool favoriteOnly;
        private SortMode sortMode = SortMode.NewestFirst;
        private int visibleCount = PageSize;

        [MenuItem("dennokoworks/Easy Import Accessor")]
        public static void ShowWindow()
        {
            EasyImportAccessorWindow window = GetWindow<EasyImportAccessorWindow>();
            window.titleContent = new GUIContent("Import Accessor");
            window.minSize = new Vector2(460, 420);
        }

        private void OnEnable()
        {
            ActivityStore.Changed += RequestRefresh;
        }

        private void OnDisable()
        {
            ActivityStore.Changed -= RequestRefresh;
        }

        public void CreateGUI()
        {
            VisualElement root = rootVisualElement;

            root.AddToClassList("dennoko-root");
            // USS ロード失敗時も背景が明るくならないよう Surface0 を C# 側でも保証する
            root.style.backgroundColor = (Color)new Color32(0x12, 0x12, 0x12, 0xFF);
            root.style.flexGrow = 1;

            UnityEngine.TextCore.Text.FontAsset font = GetUIFontAsset();
            if (font != null)
                root.style.unityFontDefinition = FontDefinition.FromSDFFont(font);

            StyleSheet theme = UIAssets.LoadStyleSheet(UIAssets.ThemeUssGuid, "DennokoTheme");
            if (theme != null)
                root.styleSheets.Add(theme);

            StyleSheet toolStyle = UIAssets.LoadStyleSheet(UIAssets.ToolUssGuid, "EasyImportAccessor");
            if (toolStyle != null)
                root.styleSheets.Add(toolStyle);

            VisualTreeAsset uxml = UIAssets.LoadVisualTree(UIAssets.WindowUxmlGuid, "EasyImportAccessorWindow");
            if (uxml == null)
            {
                root.Add(new Label("UXML を読み込めませんでした。"));
                return;
            }
            uxml.CloneTree(root);

            VisualTreeAsset cardUxml = UIAssets.LoadVisualTree(UIAssets.CardUxmlGuid, "RecordCard");
            if (cardUxml == null)
            {
                root.Add(new Label("RecordCard.uxml を読み込めませんでした。"));
                return;
            }

            cardFactory = new RecordCardFactory(cardUxml, RequestRefresh, message => SetStatus(message));

            BindLibrary(root);
            BindSettings(root);

            RebuildList();
        }

        // ---------------------------------------------------------- library

        private void BindLibrary(VisualElement root)
        {
            libraryView = root.Q<VisualElement>("library-view");
            settingsView = root.Q<VisualElement>("settings-view");
            recordList = root.Q<VisualElement>("record-list");
            emptyLabel = root.Q<Label>("empty-label");
            summaryLabel = root.Q<Label>("summary-label");
            statusLabel = root.Q<Label>("status-label");
            moreButton = root.Q<Button>("more-button");
            backButton = root.Q<Button>("back-button");
            labelFilterRow = root.Q<VisualElement>("label-filter-row");

            versionLabel = root.Q<Label>("version-label");
            versionReloadButton = root.Q<Button>("version-reload-button");
            if (versionReloadButton != null)
            {
                versionReloadButton.tooltip = "アップデートを再確認";
                versionReloadButton.clicked += () =>
                {
                    EasyImportAccessorVersion.ForceRecheck();
                    LoadVersionResultFromSessionState();
                };
            }
            StartVersionCheck();

            tabImportButton = root.Q<Button>("tab-import");
            tabUpdateButton = root.Q<Button>("tab-update");
            tabAllButton = root.Q<Button>("tab-all");

            BindTab(tabImportButton, RecordKind.Import);
            BindTab(tabUpdateButton, RecordKind.Update);
            BindTab(tabAllButton, null);

            TextField search = root.Q<TextField>("search-field");
            search.RegisterValueChangedCallback(evt =>
            {
                searchText = evt.newValue ?? string.Empty;
                visibleCount = PageSize;
                RebuildList();
            });

            DropdownField sort = root.Q<DropdownField>("sort-field");
            sort.choices = new List<string>(SortLabels);
            sort.index = (int)sortMode;
            sort.RegisterValueChangedCallback(evt =>
            {
                int index = sort.choices.IndexOf(evt.newValue);
                if (index < 0)
                    return;

                sortMode = (SortMode)index;
                RebuildList();
            });

            reviewButton = root.Q<Button>("review-button");
            reviewButton.clicked += () =>
            {
                reviewOnly = !reviewOnly;
                visibleCount = PageSize;
                RebuildList();
            };

            favoriteButton = root.Q<Button>("favorite-filter-button");
            favoriteButton.clicked += () =>
            {
                favoriteOnly = !favoriteOnly;
                visibleCount = PageSize;
                RebuildList();
            };

            root.Q<Button>("clear-filter-button").clicked += () =>
            {
                labelFilter.Clear();
                reviewOnly = false;
                favoriteOnly = false;
                searchText = string.Empty;
                search.SetValueWithoutNotify(string.Empty);
                visibleCount = PageSize;
                RebuildList();
            };

            moreButton.clicked += () =>
            {
                visibleCount += PageSize;
                RebuildList();
            };

            root.Q<Button>("settings-button").clicked += () => ShowSettings(true);
            backButton.clicked += () => ShowSettings(false);
        }

        private void BindTab(Button button, RecordKind? kind)
        {
            button.clicked += () =>
            {
                tabFilter = kind;
                visibleCount = PageSize;
                RebuildList();
            };
        }

        private void ShowSettings(bool show)
        {
            libraryView.EnableInClassList("eia-hidden", show);
            settingsView.EnableInClassList("eia-hidden", !show);
            backButton.EnableInClassList("eia-hidden", !show);

            if (show)
                RefreshSettingsLists();
            else
                RebuildList();
        }

        private void RequestRefresh()
        {
            if (refreshScheduled || rootVisualElement == null)
                return;

            refreshScheduled = true;
            rootVisualElement.schedule.Execute(() =>
            {
                refreshScheduled = false;
                RebuildList();
            }).ExecuteLater(1);
        }

        private void RebuildList()
        {
            if (recordList == null)
                return;

            recordList.Clear();

            List<ImportRecord> filtered = Filter(ActivityStore.Records);
            Sort(filtered);

            int shown = Mathf.Min(visibleCount, filtered.Count);
            for (int i = 0; i < shown; i++)
                recordList.Add(cardFactory.Create(filtered[i]));

            emptyLabel.EnableInClassList("eia-hidden", filtered.Count > 0);
            emptyLabel.text = ActivityStore.Records.Count == 0
                ? "まだ履歴がありません。\nアセットをインポートするとここに並びます。\n設定から既存フォルダを取り込むこともできます。"
                : "条件に一致する履歴がありません。";

            moreButton.EnableInClassList("eia-hidden", shown >= filtered.Count);
            moreButton.text = $"さらに表示（残り {filtered.Count - shown} 件）";

            RebuildLabelFilterChips();
            UpdateToolbarStates();
            UpdateSummary(filtered.Count);
        }

        /// <summary>選択中のタブ・フィルタは青枠（dennoko-button-active）で示す。</summary>
        private void UpdateToolbarStates()
        {
            tabImportButton.EnableInClassList("dennoko-button-active", tabFilter == RecordKind.Import);
            tabUpdateButton.EnableInClassList("dennoko-button-active", tabFilter == RecordKind.Update);
            tabAllButton.EnableInClassList("dennoko-button-active", !tabFilter.HasValue);
            reviewButton.EnableInClassList("dennoko-button-active", reviewOnly);
            favoriteButton.EnableInClassList("dennoko-button-active", favoriteOnly);
        }

        private List<ImportRecord> Filter(List<ImportRecord> source)
        {
            List<ImportRecord> result = new List<ImportRecord>();

            for (int i = 0; i < source.Count; i++)
            {
                ImportRecord record = source[i];

                if (tabFilter.HasValue && record.kind != tabFilter.Value)
                    continue;
                if (reviewOnly && !record.NeedsReview)
                    continue;
                if (favoriteOnly && !record.favorite)
                    continue;
                if (!MatchesLabelFilter(record))
                    continue;
                if (!MatchesSearch(record))
                    continue;

                result.Add(record);
            }

            return result;
        }

        private bool MatchesLabelFilter(ImportRecord record)
        {
            if (labelFilter.Count == 0)
                return true;

            foreach (string labelId in labelFilter)
            {
                if (!record.HasLabel(labelId))
                    return false;
            }

            return true;
        }

        private bool MatchesSearch(ImportRecord record)
        {
            if (string.IsNullOrEmpty(searchText))
                return true;

            if (Contains(record.DisplayName, searchText) || Contains(record.userNote, searchText))
                return true;

            for (int i = 0; i < record.rootPaths.Count; i++)
            {
                if (Contains(record.rootPaths[i], searchText))
                    return true;
            }

            for (int i = 0; i < record.labels.Count; i++)
            {
                if (Contains(LabelCatalog.DisplayName(record.labels[i].labelId), searchText))
                    return true;
            }

            return false;
        }

        private static bool Contains(string haystack, string needle)
        {
            return !string.IsNullOrEmpty(haystack)
                && haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Sort(List<ImportRecord> records)
        {
            switch (sortMode)
            {
                case SortMode.OldestFirst:
                    records.Sort((a, b) => a.timestampUtcTicks.CompareTo(b.timestampUtcTicks));
                    break;
                case SortMode.NameAscending:
                    records.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase));
                    break;
                case SortMode.FileCountDescending:
                    records.Sort((a, b) => b.entries.Count.CompareTo(a.entries.Count));
                    break;
                case SortMode.SizeDescending:
                    records.Sort((a, b) => b.TotalBytes.CompareTo(a.TotalBytes));
                    break;
                default:
                    records.Sort((a, b) => b.timestampUtcTicks.CompareTo(a.timestampUtcTicks));
                    break;
            }
        }

        /// <summary>実際に履歴で使われているラベルだけをフィルタチップとして並べる。</summary>
        private void RebuildLabelFilterChips()
        {
            labelFilterRow.Clear();

            HashSet<string> used = new HashSet<string>();
            List<ImportRecord> all = ActivityStore.Records;
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = 0; j < all[i].labels.Count; j++)
                    used.Add(all[i].labels[j].labelId);
            }

            foreach (LabelDefinition def in LabelCatalog.All)
            {
                if (!used.Contains(def.id))
                    continue;

                LabelDefinition captured = def;
                Button chip = new Button();
                chip.AddToClassList("eia-chip");
                chip.EnableInClassList("dennoko-button-active", labelFilter.Contains(captured.id));

                VisualElement dot = new VisualElement();
                dot.AddToClassList("eia-chip-dot");
                if (captured.kind == LabelKind.Custom)
                    dot.style.backgroundColor = LabelCatalog.ColorOf(captured.id);
                else
                    dot.AddToClassList("eia-chip-dot--" + captured.id);
                chip.Add(dot);

                Label caption = new Label(captured.name);
                caption.AddToClassList("eia-chip-label");
                chip.Add(caption);

                chip.clicked += () =>
                {
                    if (!labelFilter.Remove(captured.id))
                        labelFilter.Add(captured.id);

                    visibleCount = PageSize;
                    RebuildList();
                };

                labelFilterRow.Add(chip);
            }
        }

        private void UpdateSummary(int filteredCount)
        {
            int imports = 0;
            int updates = 0;
            int review = 0;

            List<ImportRecord> all = ActivityStore.Records;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].kind == RecordKind.Import)
                    imports++;
                else
                    updates++;

                if (all[i].NeedsReview)
                    review++;
            }

            summaryLabel.text = $"表示 {filteredCount} 件 / インポート {imports} 件 · 更新 {updates} 件 · 要確認 {review} 件";
        }

        // --------------------------------------------------------- settings

        private void BindSettings(VisualElement root)
        {
            EasyImportSettings settings = ActivityStore.Settings;

            IntegerField minFiles = root.Q<IntegerField>("min-files-field");
            minFiles.SetValueWithoutNotify(settings.minNewFilesForRecord);
            minFiles.RegisterValueChangedCallback(evt =>
            {
                settings.minNewFilesForRecord = Mathf.Max(1, evt.newValue);
                minFiles.SetValueWithoutNotify(settings.minNewFilesForRecord);
                ActivityStore.SaveSettings();
            });

            root.Q<Button>("rebuild-baseline-button").clicked += () =>
            {
                if (!EditorUtility.DisplayDialog("ベースラインの再構築",
                        "現在プロジェクトにある全アセットを「既知」として登録し直します。\n以後、これらは新規インポートとして検知されなくなります。",
                        "実行", "キャンセル"))
                    return;

                KnownAssetLedger.RebuildBaseline();
                SetStatus($"ベースラインを再構築しました（{KnownAssetLedger.Count} 件）。", StatusType.Success);
            };

            root.Q<Button>("import-folder-button").clicked += ImportSelectedFolders;

            Toggle highlight = root.Q<Toggle>("highlight-toggle");
            highlight.SetValueWithoutNotify(settings.highlightEnabled);
            highlight.RegisterValueChangedCallback(evt =>
            {
                settings.highlightEnabled = evt.newValue;
                ActivityStore.SaveSettings();
                ProjectOverlay.Refresh();
                EditorApplication.RepaintProjectWindow();
            });

            SliderInt levels = root.Q<SliderInt>("highlight-levels-slider");
            levels.SetValueWithoutNotify(Mathf.Clamp(settings.highlightLevels, 1, 3));
            levels.RegisterValueChangedCallback(evt =>
            {
                settings.highlightLevels = evt.newValue;
                ActivityStore.SaveSettings();
                ProjectOverlay.Refresh();
                EditorApplication.RepaintProjectWindow();
            });

            TextField ignoreInput = root.Q<TextField>("ignore-input");
            root.Q<Button>("ignore-add-button").clicked += () =>
            {
                string pattern = (ignoreInput.value ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(pattern) || settings.ignorePatterns.Contains(pattern))
                    return;

                settings.ignorePatterns.Add(pattern);
                ignoreInput.SetValueWithoutNotify(string.Empty);
                ActivityStore.SaveSettings();
                RefreshSettingsLists();
            };

            TextField labelInput = root.Q<TextField>("custom-label-input");
            ColorField labelColor = root.Q<ColorField>("custom-label-color");
            labelColor.SetValueWithoutNotify(new Color(0.62f, 0.62f, 0.62f));

            root.Q<Button>("custom-label-add-button").clicked += () =>
            {
                string name = (labelInput.value ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(name))
                    return;

                LabelCatalog.AddCustomLabel(name, "#" + ColorUtility.ToHtmlStringRGB(labelColor.value));
                labelInput.SetValueWithoutNotify(string.Empty);
                RefreshSettingsLists();
                SetStatus($"ラベル「{name}」を追加しました。", StatusType.Success);
            };

            root.Q<Label>("store-path-label").text = $"保存先: {ActivityStore.StoreDirectory}";

            root.Q<Button>("clear-updates-button").clicked += () =>
            {
                if (!EditorUtility.DisplayDialog("更新履歴の消去", "更新レーンの履歴をすべて消去します。", "消去", "キャンセル"))
                    return;

                ActivityStore.ClearRecords(RecordKind.Update);
                SetStatus("更新履歴を消去しました。", StatusType.Success);
            };

            root.Q<Button>("clear-all-button").clicked += () =>
            {
                if (!EditorUtility.DisplayDialog("履歴の消去", "インポート履歴とラベルをすべて消去します。元に戻せません。", "消去", "キャンセル"))
                    return;

                ActivityStore.ClearRecords();
                SetStatus("履歴を消去しました。", StatusType.Success);
            };

            RefreshSettingsLists();
        }

        private void RefreshSettingsLists()
        {
            VisualElement ignoreList = rootVisualElement.Q<VisualElement>("ignore-list");
            ignoreList.Clear();

            List<string> patterns = ActivityStore.Settings.ignorePatterns;
            for (int i = 0; i < patterns.Count; i++)
            {
                string captured = patterns[i];
                ignoreList.Add(CreateRemovableRow(captured, () =>
                {
                    ActivityStore.Settings.ignorePatterns.Remove(captured);
                    ActivityStore.SaveSettings();
                    RefreshSettingsLists();
                }));
            }

            VisualElement labelList = rootVisualElement.Q<VisualElement>("custom-label-list");
            labelList.Clear();

            List<LabelDefinition> customLabels = ActivityStore.Settings.customLabels;
            for (int i = 0; i < customLabels.Count; i++)
            {
                LabelDefinition captured = customLabels[i];
                VisualElement row = CreateRemovableRow(captured.name, () =>
                {
                    if (!EditorUtility.DisplayDialog("ラベルの削除",
                            $"「{captured.name}」を削除します。付与済みの履歴からも外れます。", "削除", "キャンセル"))
                        return;

                    LabelCatalog.RemoveCustomLabel(captured.id);
                    RefreshSettingsLists();
                });

                VisualElement dot = new VisualElement();
                dot.AddToClassList("eia-chip-dot");
                dot.style.backgroundColor = LabelCatalog.ColorOf(captured.id);
                row.Insert(0, dot);

                labelList.Add(row);
            }
        }

        private static VisualElement CreateRemovableRow(string text, Action onRemove)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("eia-settings-row");

            Label label = new Label(text);
            label.AddToClassList("eia-grow");
            row.Add(label);

            Button remove = new Button(onRemove) { text = "✕" };
            remove.AddToClassList("eia-icon-button");
            row.Add(remove);

            return row;
        }

        /// <summary>Project ウィンドウで選択中のフォルダを、既存の製品として履歴に取り込む。</summary>
        private void ImportSelectedFolders()
        {
            List<string> folders = new List<string>();
            UnityEngine.Object[] selection = Selection.GetFiltered<UnityEngine.Object>(SelectionMode.Assets);

            for (int i = 0; i < selection.Length; i++)
            {
                string path = AssetDatabase.GetAssetPath(selection[i]);
                if (AssetDatabase.IsValidFolder(path))
                    folders.Add(path);
            }

            if (folders.Count == 0)
            {
                SetStatus("Project ウィンドウでフォルダを選択してから実行してください。", StatusType.Error);
                return;
            }

            int created = 0;
            try
            {
                for (int i = 0; i < folders.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("Easy Import Accessor",
                        $"解析中: {folders[i]}", (float)i / folders.Count);

                    ImportRecord record = RecordBuilder.CreateFromFolder(folders[i]);
                    if (record == null)
                        continue;

                    ActivityStore.AddRecord(record);
                    created++;
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            ShowSettings(false);
            SetStatus($"{created} 件のフォルダを履歴に取り込みました。", StatusType.Success);
        }

        // ----------------------------------------------------------- status

        private enum StatusType { Info, Success, Error }

        private void SetStatus(string message, StatusType type = StatusType.Info, long autoResetMs = 3000)
        {
            if (statusLabel == null)
                return;

            statusLabel.text = message;
            statusLabel.EnableInClassList("dennoko-status--success", type == StatusType.Success);
            statusLabel.EnableInClassList("dennoko-status--error", type == StatusType.Error);

            statusResetSchedule?.Pause();
            if (type != StatusType.Info)
            {
                statusResetSchedule = statusLabel.schedule
                    .Execute(() => SetStatus("Ready"))
                    .StartingIn(autoResetMs);
            }
        }

        // ------------------------------------------------------------- font

        private static UnityEngine.TextCore.Text.FontAsset GetUIFontAsset()
        {
            if (uiFontSearched)
                return uiFontAsset;

            uiFontSearched = true;

            try
            {
                uiFontAsset = UnityEngine.TextCore.Text.FontAsset.CreateFontAsset(UIFontFamily, "Regular");
                if (uiFontAsset != null)
                    MarkFontAssetDontSave(uiFontAsset);
            }
            catch
            {
                uiFontAsset = null;
            }

            return uiFontAsset;
        }

        /// <summary>
        /// 生成した FontAsset はアトラスの material / texture にも HideAndDontSave を伝播させる。
        /// 本体だけだと Resources.UnloadUnusedAssets() でアトラスが破棄され、
        /// 途中でテキストが崩れて MissingReferenceException が出る。
        /// </summary>
        private static void MarkFontAssetDontSave(UnityEngine.TextCore.Text.FontAsset fontAsset)
        {
            fontAsset.hideFlags = HideFlags.HideAndDontSave;

            if (fontAsset.material != null)
                fontAsset.material.hideFlags = HideFlags.HideAndDontSave;

            Texture2D[] atlasTextures = fontAsset.atlasTextures;
            if (atlasTextures == null)
                return;

            for (int i = 0; i < atlasTextures.Length; i++)
            {
                if (atlasTextures[i] != null)
                    atlasTextures[i].hideFlags = HideFlags.HideAndDontSave;
            }
        }

        // ---------------------------------------------------------- version check

        private void StartVersionCheck()
        {
            LoadVersionResultFromSessionState();
            EasyImportAccessorVersion.StartCheckBackgroundTask();
        }

        internal void LoadVersionResultFromSessionState()
        {
            string local  = EasyImportAccessorVersion.Current;
            string latest = SessionState.GetString(EasyImportAccessorVersion.VerCheckLatestKey, string.Empty);
            bool   done   = SessionState.GetBool(EasyImportAccessorVersion.VerCheckDoneKey, false);
            bool   error  = SessionState.GetBool(EasyImportAccessorVersion.VerCheckErrorKey, false);

            DennokoVersionChecker.State state;
            if (!done)
                state = DennokoVersionChecker.State.Checking;
            else if (error || string.IsNullOrEmpty(latest))
                state = DennokoVersionChecker.State.Error;
            else if (DennokoVersionChecker.IsUpdateAvailable(latest, local))
                state = DennokoVersionChecker.State.UpdateAvailable;
            else
                state = DennokoVersionChecker.State.UpToDate;

            _versionResult = new DennokoVersionChecker.Result
            {
                State = state,
                LocalVersion = local,
                LatestVersion = latest,
                Url = SessionState.GetString(EasyImportAccessorVersion.VerCheckUrlKey, string.Empty),
                Message = SessionState.GetString(EasyImportAccessorVersion.VerCheckMessageKey, string.Empty)
            };
            ApplyVersionLabel();
        }

        private void ApplyVersionLabel()
        {
            if (versionLabel == null) return;

            var r = _versionResult;
            string baseText = "v" + r.LocalVersion;
            string text;
            bool update = false, error = false;
            switch (r.State)
            {
                case DennokoVersionChecker.State.UpdateAvailable:
                    text = baseText + "  " + $"更新あり ({r.LatestVersion})";
                    update = true;
                    break;
                case DennokoVersionChecker.State.Error:
                    text = baseText + "  " + "最新版を取得できません";
                    error = true;
                    break;
                case DennokoVersionChecker.State.Checking:
                    text = baseText + "  " + "確認中...";
                    break;
                default: // UpToDate
                    text = baseText;
                    break;
            }
            versionLabel.text = text;
            versionLabel.EnableInClassList("dennoko-version-label--update", update);
            versionLabel.EnableInClassList("dennoko-version-label--error", error);
        }
    }
}
