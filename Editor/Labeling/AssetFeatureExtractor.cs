using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccessor
{
    public enum AssetBucket
    {
        Model = 0,
        Texture,
        Material,
        Shader,
        Script,
        Animation,
        Prefab,
        Scene,
        Audio,
        ScriptableObject,
        Doc,
        Other,

        Count,
    }

    /// <summary>
    /// 1 レコードから抽出した特徴量。ラベル判定はすべてこの構造体だけを見て行う。
    /// </summary>
    public class RecordFeatures
    {
        public readonly int[] counts = new int[(int)AssetBucket.Count];
        public readonly long[] bytes = new long[(int)AssetBucket.Count];

        public int totalFiles;
        public long totalBytes;

        public int humanoidModelCount;
        public int genericModelCount;

        public bool hasAvatarDescriptor;
        public bool hasExpressionMenu;
        public bool hasPhysBone;
        public bool hasContact;
        public bool hasMergeArmature;
        public bool hasBoneProxy;
        public bool hasMenuInstaller;
        public bool hasMergeAnimator;
        public bool hasSceneDescriptor;
        public bool hasWorldComponent;

        public bool hasEditorScript;

        /// <summary>ルート直下に、同型構成のバリアントフォルダが 2 つ以上並んでいるか。</summary>
        public bool parallelVariantFolders;

        public int Count(AssetBucket bucket) => counts[(int)bucket];

        public long Bytes(AssetBucket bucket) => bytes[(int)bucket];

        /// <summary>そのバケットが占める容量比。</summary>
        public float ByteRatio(AssetBucket bucket)
        {
            return totalBytes > 0 ? (float)bytes[(int)bucket] / totalBytes : 0f;
        }

        /// <summary>容量ベースで最も大きいバケット。</summary>
        public AssetBucket DominantBucket
        {
            get
            {
                AssetBucket best = AssetBucket.Other;
                long bestBytes = -1;
                for (int i = 0; i < (int)AssetBucket.Count; i++)
                {
                    if (bytes[i] > bestBytes)
                    {
                        bestBytes = bytes[i];
                        best = (AssetBucket)i;
                    }
                }
                return best;
            }
        }
    }

    /// <summary>
    /// アセットをロードせずに特徴量を集める。
    /// 拡張子センサス + prefab/asset の YAML テキスト走査 + fbx の .meta 走査のみを使う。
    /// </summary>
    public static class AssetFeatureExtractor
    {
        private const int MaxScannedYamlFiles = 300;
        private const long MaxYamlFileBytes = 8L * 1024 * 1024;

        private static readonly Regex ScriptRefRegex =
            new Regex(@"m_Script:\s*\{fileID:\s*(-?\d+),\s*guid:\s*([0-9a-f]{32})", RegexOptions.Compiled);

        private static readonly Regex AnimationTypeRegex =
            new Regex(@"animationType:\s*(\d)", RegexOptions.Compiled);

        private static readonly Dictionary<string, AssetBucket> BucketByExtension =
            new Dictionary<string, AssetBucket>(StringComparer.OrdinalIgnoreCase)
            {
                { ".fbx", AssetBucket.Model }, { ".blend", AssetBucket.Model },
                { ".obj", AssetBucket.Model }, { ".dae", AssetBucket.Model },

                { ".png", AssetBucket.Texture }, { ".tga", AssetBucket.Texture },
                { ".psd", AssetBucket.Texture }, { ".jpg", AssetBucket.Texture },
                { ".jpeg", AssetBucket.Texture }, { ".exr", AssetBucket.Texture },
                { ".tif", AssetBucket.Texture }, { ".tiff", AssetBucket.Texture },
                { ".clip", AssetBucket.Texture },

                { ".mat", AssetBucket.Material },

                { ".shader", AssetBucket.Shader }, { ".hlsl", AssetBucket.Shader },
                { ".cginc", AssetBucket.Shader }, { ".shadergraph", AssetBucket.Shader },
                { ".shadersubgraph", AssetBucket.Shader },

                { ".cs", AssetBucket.Script }, { ".dll", AssetBucket.Script },
                { ".asmdef", AssetBucket.Script },

                { ".anim", AssetBucket.Animation }, { ".controller", AssetBucket.Animation },
                { ".overridecontroller", AssetBucket.Animation }, { ".mask", AssetBucket.Animation },

                { ".prefab", AssetBucket.Prefab },
                { ".unity", AssetBucket.Scene },

                { ".wav", AssetBucket.Audio }, { ".mp3", AssetBucket.Audio },
                { ".ogg", AssetBucket.Audio }, { ".aiff", AssetBucket.Audio },
                { ".aif", AssetBucket.Audio },

                { ".asset", AssetBucket.ScriptableObject },

                { ".txt", AssetBucket.Doc }, { ".pdf", AssetBucket.Doc },
                { ".md", AssetBucket.Doc }, { ".url", AssetBucket.Doc },
                { ".html", AssetBucket.Doc }, { ".rtf", AssetBucket.Doc },
            };

        public static AssetBucket BucketOf(string assetPath)
        {
            string ext = Path.GetExtension(assetPath);
            if (string.IsNullOrEmpty(ext))
                return AssetBucket.Other;

            return BucketByExtension.TryGetValue(ext, out AssetBucket bucket) ? bucket : AssetBucket.Other;
        }

        public static RecordFeatures Extract(ImportRecord record)
        {
            RecordFeatures features = new RecordFeatures();
            if (record == null)
                return features;

            List<string> paths = new List<string>(record.entries.Count);
            List<string> yamlTargets = new List<string>();
            List<string> modelTargets = new List<string>();

            for (int i = 0; i < record.entries.Count; i++)
            {
                AssetEntry entry = record.entries[i];
                string path = ResolvePath(entry);
                if (string.IsNullOrEmpty(path))
                    continue;

                paths.Add(path);

                if (AssetDatabase.IsValidFolder(path))
                    continue;

                AssetBucket bucket = BucketOf(path);
                features.counts[(int)bucket]++;
                features.bytes[(int)bucket] += entry.sizeBytes;
                features.totalFiles++;
                features.totalBytes += entry.sizeBytes;

                if (bucket == AssetBucket.Prefab || bucket == AssetBucket.ScriptableObject)
                {
                    if (entry.sizeBytes <= MaxYamlFileBytes && yamlTargets.Count < MaxScannedYamlFiles)
                        yamlTargets.Add(path);
                }
                else if (bucket == AssetBucket.Model)
                {
                    modelTargets.Add(path);
                }
                else if (bucket == AssetBucket.Script
                         && path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                         && IsUnderEditorFolder(path))
                {
                    features.hasEditorScript = true;
                }
            }

            ScanMarkers(yamlTargets, features);
            ScanModelMetas(modelTargets, features);
            features.parallelVariantFolders = DetectParallelVariantFolders(record.rootPaths, paths);

            return features;
        }

        private static string ResolvePath(AssetEntry entry)
        {
            if (entry == null)
                return null;

            if (!string.IsNullOrEmpty(entry.guid))
            {
                string path = AssetDatabase.GUIDToAssetPath(entry.guid);
                if (!string.IsNullOrEmpty(path))
                    return path;
            }

            return entry.lastKnownPath;
        }

        private static bool IsUnderEditorFolder(string assetPath)
        {
            return assetPath.IndexOf("/Editor/", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // ------------------------------------------------------- marker scanning

        private static void ScanMarkers(List<string> yamlTargets, RecordFeatures features)
        {
            if (yamlTargets.Count == 0 || !ScriptMarkerResolver.HasAnyMarker)
                return;

            bool binarySerialization = EditorSettings.serializationMode == SerializationMode.ForceBinary;

            for (int i = 0; i < yamlTargets.Count; i++)
            {
                if (binarySerialization)
                    ScanMarkersByLoading(yamlTargets[i], features);
                else
                    ScanMarkersByText(yamlTargets[i], features);
            }
        }

        private static void ScanMarkersByText(string assetPath, RecordFeatures features)
        {
            try
            {
                string absolute = Path.Combine(ActivityStore.ProjectRoot, assetPath);
                if (!File.Exists(absolute))
                    return;

                string text = File.ReadAllText(absolute);

                // 稀にバイナリ保存された prefab が混ざる。テキストとして読めなければロードに切り替える。
                if (text.Length > 0 && text[0] != '%' && !text.StartsWith("---", StringComparison.Ordinal))
                {
                    ScanMarkersByLoading(assetPath, features);
                    return;
                }

                foreach (Match match in ScriptRefRegex.Matches(text))
                {
                    if (!long.TryParse(match.Groups[1].Value, out long fileId))
                        continue;

                    ApplyMarker(ScriptMarkerResolver.Lookup(match.Groups[2].Value, fileId), features);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[EasyImportAccessor] {assetPath} の解析に失敗しました: {e.Message}");
            }
        }

        private static void ScanMarkersByLoading(string assetPath, RecordFeatures features)
        {
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(assetPath);

            if (asset is GameObject go)
            {
                Component[] components = go.GetComponentsInChildren<Component>(true);
                for (int i = 0; i < components.Length; i++)
                {
                    if (components[i] == null)
                        continue;
                    ApplyMarker(ScriptMarkerResolver.MarkerOfTypeName(components[i].GetType().Name), features);
                }
            }
            else if (asset != null)
            {
                ApplyMarker(ScriptMarkerResolver.MarkerOfTypeName(asset.GetType().Name), features);
            }
        }

        private static void ApplyMarker(AssetMarker marker, RecordFeatures features)
        {
            switch (marker)
            {
                case AssetMarker.AvatarDescriptor: features.hasAvatarDescriptor = true; break;
                case AssetMarker.ExpressionsMenu:
                case AssetMarker.ExpressionParameters: features.hasExpressionMenu = true; break;
                case AssetMarker.PhysBone: features.hasPhysBone = true; break;
                case AssetMarker.Contact: features.hasContact = true; break;
                case AssetMarker.MergeArmature: features.hasMergeArmature = true; break;
                case AssetMarker.BoneProxy: features.hasBoneProxy = true; break;
                case AssetMarker.MenuInstaller: features.hasMenuInstaller = true; break;
                case AssetMarker.MergeAnimator: features.hasMergeAnimator = true; break;
                case AssetMarker.SceneDescriptor: features.hasSceneDescriptor = true; break;
                case AssetMarker.WorldComponent: features.hasWorldComponent = true; break;
            }
        }

        // ---------------------------------------------------------- model .meta

        private static void ScanModelMetas(List<string> modelTargets, RecordFeatures features)
        {
            for (int i = 0; i < modelTargets.Count; i++)
            {
                try
                {
                    string metaAbsolute = Path.Combine(ActivityStore.ProjectRoot, modelTargets[i] + ".meta");
                    if (!File.Exists(metaAbsolute))
                        continue;

                    Match match = AnimationTypeRegex.Match(File.ReadAllText(metaAbsolute));
                    if (!match.Success)
                        continue;

                    // 0=None 1=Legacy 2=Generic 3=Humanoid
                    switch (match.Groups[1].Value)
                    {
                        case "3": features.humanoidModelCount++; break;
                        case "2": features.genericModelCount++; break;
                    }
                }
                catch (Exception)
                {
                    // meta が読めない場合はリグ情報なしとして扱う
                }
            }
        }

        // -------------------------------------------------- variant folder shape

        /// <summary>
        /// 「対応アバターごとにサブフォルダを分けた衣装」を、フォルダ名ではなく構成の相似で検出する。
        /// ルート直下の各サブフォルダについて拡張子の集合を作り、
        /// 平均 Jaccard 係数が閾値以上なら同型のバリアント展開とみなす。
        /// </summary>
        private static bool DetectParallelVariantFolders(List<string> rootPaths, List<string> paths)
        {
            const float SimilarityThreshold = 0.6f;

            for (int r = 0; r < rootPaths.Count; r++)
            {
                string root = rootPaths[r];
                if (string.IsNullOrEmpty(root))
                    continue;

                string prefix = root.TrimEnd('/') + "/";
                Dictionary<string, HashSet<string>> extensionsByChild = new Dictionary<string, HashSet<string>>();
                HashSet<string> childrenWithModelOrPrefab = new HashSet<string>();

                for (int i = 0; i < paths.Count; i++)
                {
                    string path = paths[i];
                    if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string relative = path.Substring(prefix.Length);
                    int slash = relative.IndexOf('/');
                    if (slash <= 0)
                        continue; // ルート直下のファイルはバリアント判定に使わない

                    string child = relative.Substring(0, slash);
                    string ext = Path.GetExtension(path);
                    if (string.IsNullOrEmpty(ext))
                        continue;

                    if (!extensionsByChild.TryGetValue(child, out HashSet<string> set))
                    {
                        set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        extensionsByChild[child] = set;
                    }
                    set.Add(ext.ToLowerInvariant());

                    AssetBucket bucket = BucketOf(path);
                    if (bucket == AssetBucket.Model || bucket == AssetBucket.Prefab)
                        childrenWithModelOrPrefab.Add(child);
                }

                List<HashSet<string>> candidates = new List<HashSet<string>>();
                foreach (KeyValuePair<string, HashSet<string>> pair in extensionsByChild)
                {
                    if (childrenWithModelOrPrefab.Contains(pair.Key))
                        candidates.Add(pair.Value);
                }

                if (candidates.Count < 2)
                    continue;

                float sum = 0f;
                int pairs = 0;
                for (int a = 0; a < candidates.Count; a++)
                {
                    for (int b = a + 1; b < candidates.Count; b++)
                    {
                        sum += Jaccard(candidates[a], candidates[b]);
                        pairs++;
                    }
                }

                if (pairs > 0 && sum / pairs >= SimilarityThreshold)
                    return true;
            }

            return false;
        }

        private static float Jaccard(HashSet<string> a, HashSet<string> b)
        {
            if (a.Count == 0 && b.Count == 0)
                return 0f;

            int intersection = 0;
            foreach (string item in a)
            {
                if (b.Contains(item))
                    intersection++;
            }

            int union = a.Count + b.Count - intersection;
            return union > 0 ? (float)intersection / union : 0f;
        }
    }
}
