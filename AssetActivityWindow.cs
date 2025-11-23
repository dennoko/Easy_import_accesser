using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace EasyImportAccesser
{
    /// <summary>
    /// アセットのインポート履歴を表示する専用ウィンドウ（簡易版）
    /// </summary>
    public class AssetActivityWindow : EditorWindow
    {
        private ScrollView historyScrollView;
        private VisualElement contentContainer;

        [MenuItem("Window/Asset Activity Tracker")]
        public static void ShowWindow()
        {
            AssetActivityWindow window = GetWindow<AssetActivityWindow>();
            window.titleContent = new GUIContent("Asset Activity");
            window.minSize = new Vector2(400, 300);
        }

        private void CreateGUI()
        {
            // ルートコンテナ
            VisualElement root = rootVisualElement;
            root.style.paddingTop = 5;
            root.style.paddingBottom = 5;
            root.style.paddingLeft = 5;
            root.style.paddingRight = 5;

            // ヘッダー
            Label titleLabel = new Label("Recent Import Batches");
            titleLabel.style.fontSize = 14;
            titleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            titleLabel.style.marginBottom = 10;
            root.Add(titleLabel);

            // スクロールビュー
            historyScrollView = new ScrollView(ScrollViewMode.Vertical);
            historyScrollView.style.flexGrow = 1;

            contentContainer = new VisualElement();
            historyScrollView.Add(contentContainer);

            root.Add(historyScrollView);

            // 初回描画
            RefreshUI();
        }

        /// <summary>
        /// UIを更新
        /// </summary>
        private void RefreshUI()
        {
            if (contentContainer == null)
                return;

            contentContainer.Clear();

            List<List<string>> batches = AssetActivityManager.GetRecentBatches();

            if (batches == null || batches.Count == 0)
            {
                Label emptyLabel = new Label("No import activity yet.");
                emptyLabel.style.paddingTop = 10;
                emptyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                emptyLabel.style.color = Color.gray;
                contentContainer.Add(emptyLabel);
                return;
            }

            // 各バッチを表示
            string[] batchNames = { "Latest (Red)", "Previous (Orange)", "Older (Gray)" };
            for (int i = 0; i < batches.Count; i++)
            {
                VisualElement batchElement = CreateBatchElement(batches[i], batchNames[i], i);
                contentContainer.Add(batchElement);
            }
        }

        /// <summary>
        /// バッチ要素を作成
        /// </summary>
        private VisualElement CreateBatchElement(List<string> assetPaths, string batchName, int index)
        {
            VisualElement batchContainer = new VisualElement();
            batchContainer.style.marginBottom = 10;
            batchContainer.style.borderBottomWidth = 1;
            batchContainer.style.borderBottomColor = new Color(0.3f, 0.3f, 0.3f);
            batchContainer.style.paddingBottom = 10;

            // ヘッダー
            Foldout foldout = new Foldout();
            foldout.text = $"{batchName} - {assetPaths.Count} items";
            foldout.value = index == 0; // 最新のみ展開

            // アセットリスト
            VisualElement assetListContainer = new VisualElement();
            assetListContainer.style.paddingLeft = 20;

            foreach (string path in assetPaths)
            {
                Button fileButton = new Button(() => OnAssetClicked(path));
                fileButton.text = $"📄 {path}";
                fileButton.style.unityTextAlign = TextAnchor.MiddleLeft;
                fileButton.style.backgroundColor = new Color(0, 0, 0, 0);
                fileButton.style.borderTopWidth = 0;
                fileButton.style.borderBottomWidth = 0;
                fileButton.style.borderLeftWidth = 0;
                fileButton.style.borderRightWidth = 0;

                // ホバー時のハイライト
                fileButton.RegisterCallback<MouseEnterEvent>(evt =>
                {
                    fileButton.style.backgroundColor = new Color(0.3f, 0.3f, 0.3f, 0.3f);
                });
                fileButton.RegisterCallback<MouseLeaveEvent>(evt =>
                {
                    fileButton.style.backgroundColor = new Color(0, 0, 0, 0);
                });

                assetListContainer.Add(fileButton);
            }

            foldout.Add(assetListContainer);
            batchContainer.Add(foldout);

            return batchContainer;
        }

        /// <summary>
        /// アセットがクリックされた時の処理
        /// </summary>
        private void OnAssetClicked(string assetPath)
        {
            Object asset = AssetDatabase.LoadAssetAtPath<Object>(assetPath);
            if (asset != null)
            {
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }
        }
    }
}
