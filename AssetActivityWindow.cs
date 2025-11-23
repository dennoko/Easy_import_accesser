using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace EasyImportAccesser
{
    /// <summary>
    /// アセットのインポート履歴を表示する専用ウィンドウ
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

        private void OnEnable()
        {
            AssetActivityManager.OnDataChanged += RefreshUI;
        }

        private void OnDisable()
        {
            AssetActivityManager.OnDataChanged -= RefreshUI;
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
            VisualElement header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.marginBottom = 10;

            Label titleLabel = new Label("Asset Import Activity Log");
            titleLabel.style.fontSize = 14;
            titleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;

            Button clearButton = new Button(OnClearButtonClicked);
            clearButton.text = "Clear History";
            clearButton.style.width = 100;

            header.Add(titleLabel);
            header.Add(clearButton);
            root.Add(header);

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

            List<AssetActivityManager.ImportBatch> history = AssetActivityManager.GetImportHistory();

            if (history == null || history.Count == 0)
            {
                Label emptyLabel = new Label("No import activity yet.");
                emptyLabel.style.paddingTop = 10;
                emptyLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
                emptyLabel.style.color = Color.gray;
                contentContainer.Add(emptyLabel);
                return;
            }

            // 各バッチを表示
            foreach (var batch in history)
            {
                VisualElement batchElement = CreateBatchElement(batch);
                contentContainer.Add(batchElement);
            }
        }

        /// <summary>
        /// バッチ要素を作成
        /// </summary>
        private VisualElement CreateBatchElement(AssetActivityManager.ImportBatch batch)
        {
            VisualElement batchContainer = new VisualElement();
            batchContainer.style.marginBottom = 10;
            batchContainer.style.borderBottomWidth = 1;
            batchContainer.style.borderBottomColor = new Color(0.3f, 0.3f, 0.3f);
            batchContainer.style.paddingBottom = 10;

            // ヘッダー（タイムスタンプとアイテム数）
            Foldout foldout = new Foldout();
            foldout.text = $"{batch.timestamp} - {batch.assetPaths.Count} items";
            foldout.value = false; // デフォルトで折りたたみ

            // アセットリストをフォルダ階層構造で表示
            VisualElement assetListContainer = new VisualElement();
            assetListContainer.style.paddingLeft = 20;

            // パスを階層構造に変換して表示
            var hierarchicalData = BuildHierarchy(batch.assetPaths);
            foreach (var item in hierarchicalData)
            {
                VisualElement itemElement = CreateHierarchicalItem(item, 0);
                assetListContainer.Add(itemElement);
            }

            foldout.Add(assetListContainer);
            batchContainer.Add(foldout);

            return batchContainer;
        }

        /// <summary>
        /// 階層構造を構築
        /// </summary>
        private class HierarchyNode
        {
            public string name;
            public string fullPath;
            public bool isFolder;
            public List<HierarchyNode> children = new List<HierarchyNode>();
        }

        private List<HierarchyNode> BuildHierarchy(List<string> paths)
        {
            Dictionary<string, HierarchyNode> nodeMap = new Dictionary<string, HierarchyNode>();
            List<HierarchyNode> rootNodes = new List<HierarchyNode>();

            // パスをソート
            var sortedPaths = paths.OrderBy(p => p).ToList();

            foreach (string path in sortedPaths)
            {
                string[] parts = path.Split('/');
                string currentPath = "";

                for (int i = 0; i < parts.Length; i++)
                {
                    string part = parts[i];
                    string parentPath = currentPath;
                    currentPath = string.IsNullOrEmpty(currentPath) ? part : currentPath + "/" + part;

                    if (!nodeMap.ContainsKey(currentPath))
                    {
                        HierarchyNode node = new HierarchyNode
                        {
                            name = part,
                            fullPath = currentPath,
                            isFolder = i < parts.Length - 1
                        };

                        nodeMap[currentPath] = node;

                        if (string.IsNullOrEmpty(parentPath))
                        {
                            rootNodes.Add(node);
                        }
                        else if (nodeMap.ContainsKey(parentPath))
                        {
                            nodeMap[parentPath].children.Add(node);
                        }
                    }
                }
            }

            return rootNodes;
        }

        /// <summary>
        /// 階層アイテムを作成（再帰的）
        /// </summary>
        private VisualElement CreateHierarchicalItem(HierarchyNode node, int depth)
        {
            VisualElement container = new VisualElement();

            if (node.children.Count > 0)
            {
                // フォルダの場合はFoldoutを使用
                Foldout foldout = new Foldout();
                foldout.text = $"📁 {node.name}";
                foldout.value = false;
                foldout.style.paddingLeft = depth * 15;

                foreach (var child in node.children)
                {
                    VisualElement childElement = CreateHierarchicalItem(child, depth + 1);
                    foldout.Add(childElement);
                }

                container.Add(foldout);
            }
            else
            {
                // ファイルの場合はクリック可能なラベルを作成
                VisualElement fileContainer = new VisualElement();
                fileContainer.style.flexDirection = FlexDirection.Row;
                fileContainer.style.paddingLeft = depth * 15 + 20;
                fileContainer.style.paddingTop = 2;
                fileContainer.style.paddingBottom = 2;

                Button fileButton = new Button(() => OnAssetClicked(node.fullPath));
                fileButton.text = $"📄 {node.name}";
                fileButton.style.unityTextAlign = TextAnchor.MiddleLeft;
                fileButton.style.backgroundColor = new Color(0, 0, 0, 0);
                fileButton.style.borderTopWidth = 0;
                fileButton.style.borderBottomWidth = 0;
                fileButton.style.borderLeftWidth = 0;
                fileButton.style.borderRightWidth = 0;
                fileButton.style.paddingLeft = 0;
                fileButton.style.paddingRight = 0;
                fileButton.style.paddingTop = 0;
                fileButton.style.paddingBottom = 0;
                fileButton.style.marginLeft = 0;
                fileButton.style.marginRight = 0;

                // ホバー時のハイライト
                fileButton.RegisterCallback<MouseEnterEvent>(evt =>
                {
                    fileButton.style.backgroundColor = new Color(0.3f, 0.3f, 0.3f, 0.3f);
                });
                fileButton.RegisterCallback<MouseLeaveEvent>(evt =>
                {
                    fileButton.style.backgroundColor = new Color(0, 0, 0, 0);
                });

                fileContainer.Add(fileButton);
                container.Add(fileContainer);
            }

            return container;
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
                Debug.Log($"Selected: {assetPath}");
            }
            else
            {
                Debug.LogWarning($"Asset not found: {assetPath}");
            }
        }

        /// <summary>
        /// クリアボタンがクリックされた時の処理
        /// </summary>
        private void OnClearButtonClicked()
        {
            if (EditorUtility.DisplayDialog(
                "Clear History",
                "Are you sure you want to clear all import history?",
                "Yes",
                "No"))
            {
                AssetActivityManager.ClearHistory();
                RefreshUI();
            }
        }
    }
}
