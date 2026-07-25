using System;
using System.Collections.Generic;
using UnityEngine;

namespace EasyImportAccessor
{
    public enum LabelKind
    {
        /// <summary>製品の主分類。1 レコードに 1 つだけ付く。</summary>
        Category = 0,

        /// <summary>中身の構成（Mesh / Texture ...）。複数付く。</summary>
        Content = 1,

        /// <summary>付加的な特徴（PhysBone / ModularAvatar ...）。</summary>
        Feature = 2,

        /// <summary>ユーザーが作ったラベル。</summary>
        Custom = 3,
    }

    [Serializable]
    public class LabelDefinition
    {
        public string id;
        public string name;
        public string colorHex;
        public LabelKind kind;

        public LabelDefinition() { }

        public LabelDefinition(string id, string name, string colorHex, LabelKind kind)
        {
            this.id = id;
            this.name = name;
            this.colorHex = colorHex;
            this.kind = kind;
        }
    }

    /// <summary>
    /// 組み込みラベルとユーザー定義ラベルの一覧。
    /// </summary>
    public static class LabelCatalog
    {
        // --- Category（主分類） ---
        public const string Avatar = "avatar";
        public const string Clothing = "clothing";
        public const string Accessory = "accessory";
        public const string World = "world";
        public const string Tool = "tool";
        public const string Shader = "shader";
        public const string Animation = "animation";
        public const string TextureAsset = "texture-asset";
        public const string Audio = "audio";
        public const string Model = "model";
        public const string Unclassified = "unclassified";

        // --- Content（構成） ---
        public const string ContentMesh = "c-mesh";
        public const string ContentTexture = "c-texture";
        public const string ContentMaterial = "c-material";
        public const string ContentShader = "c-shader";
        public const string ContentScript = "c-script";
        public const string ContentAnimation = "c-animation";
        public const string ContentPrefab = "c-prefab";
        public const string ContentAudio = "c-audio";
        public const string ContentScene = "c-scene";

        // --- Feature（特徴） ---
        public const string FeaturePhysBone = "f-physbone";
        public const string FeatureModularAvatar = "f-modular-avatar";
        public const string FeatureVariants = "f-variants";

        private const string ContentColor = "#8f9ba6";

        private static readonly LabelDefinition[] BuiltIn =
        {
            new LabelDefinition(Avatar,       "アバター",        "#64b5f6", LabelKind.Category),
            new LabelDefinition(Clothing,     "衣装",            "#ba68c8", LabelKind.Category),
            new LabelDefinition(Accessory,    "アクセサリ",      "#4dd0e1", LabelKind.Category),
            new LabelDefinition(World,        "ワールド",        "#81c784", LabelKind.Category),
            new LabelDefinition(Tool,         "ツール",          "#ffb74d", LabelKind.Category),
            new LabelDefinition(Shader,       "シェーダー",      "#f06292", LabelKind.Category),
            new LabelDefinition(Animation,    "アニメーション",  "#9575cd", LabelKind.Category),
            new LabelDefinition(TextureAsset, "テクスチャ素材",  "#4db6ac", LabelKind.Category),
            new LabelDefinition(Audio,        "オーディオ",      "#a1887f", LabelKind.Category),
            new LabelDefinition(Model,        "3Dモデル",        "#90a4ae", LabelKind.Category),
            new LabelDefinition(Unclassified, "未分類",          "#757575", LabelKind.Category),

            new LabelDefinition(ContentMesh,      "Mesh",      ContentColor, LabelKind.Content),
            new LabelDefinition(ContentTexture,   "Texture",   ContentColor, LabelKind.Content),
            new LabelDefinition(ContentMaterial,  "Material",  ContentColor, LabelKind.Content),
            new LabelDefinition(ContentShader,    "Shader",    ContentColor, LabelKind.Content),
            new LabelDefinition(ContentScript,    "Script",    ContentColor, LabelKind.Content),
            new LabelDefinition(ContentAnimation, "Animation", ContentColor, LabelKind.Content),
            new LabelDefinition(ContentPrefab,    "Prefab",    ContentColor, LabelKind.Content),
            new LabelDefinition(ContentAudio,     "Audio",     ContentColor, LabelKind.Content),
            new LabelDefinition(ContentScene,     "Scene",     ContentColor, LabelKind.Content),

            new LabelDefinition(FeaturePhysBone,      "PhysBone",      "#7986cb", LabelKind.Feature),
            new LabelDefinition(FeatureModularAvatar, "ModularAvatar", "#4fc3f7", LabelKind.Feature),
            new LabelDefinition(FeatureVariants,      "複数バリアント", "#ffd54f", LabelKind.Feature),
        };

        private static Dictionary<string, LabelDefinition> lookup;

        public static IReadOnlyList<LabelDefinition> BuiltInLabels => BuiltIn;

        /// <summary>主分類として選択できるラベル。</summary>
        public static IEnumerable<LabelDefinition> Categories
        {
            get
            {
                for (int i = 0; i < BuiltIn.Length; i++)
                {
                    if (BuiltIn[i].kind == LabelKind.Category)
                        yield return BuiltIn[i];
                }
            }
        }

        public static IEnumerable<LabelDefinition> All
        {
            get
            {
                for (int i = 0; i < BuiltIn.Length; i++)
                    yield return BuiltIn[i];

                List<LabelDefinition> custom = ActivityStore.Settings.customLabels;
                for (int i = 0; i < custom.Count; i++)
                    yield return custom[i];
            }
        }

        public static LabelDefinition Get(string labelId)
        {
            if (string.IsNullOrEmpty(labelId))
                return null;

            if (lookup == null)
            {
                lookup = new Dictionary<string, LabelDefinition>();
                foreach (LabelDefinition def in All)
                {
                    if (def != null && !string.IsNullOrEmpty(def.id))
                        lookup[def.id] = def;
                }
            }

            return lookup.TryGetValue(labelId, out LabelDefinition found) ? found : null;
        }

        public static string DisplayName(string labelId)
        {
            LabelDefinition def = Get(labelId);
            return def != null ? def.name : labelId;
        }

        public static Color ColorOf(string labelId)
        {
            LabelDefinition def = Get(labelId);
            string hex = def != null ? def.colorHex : ContentColor;

            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out Color color))
                return color;

            return new Color(0.56f, 0.61f, 0.65f);
        }

        public static bool IsCategory(string labelId)
        {
            LabelDefinition def = Get(labelId);
            return def != null && def.kind == LabelKind.Category;
        }

        public static LabelDefinition AddCustomLabel(string name, string colorHex)
        {
            LabelDefinition def = new LabelDefinition(
                "custom:" + Guid.NewGuid().ToString("N").Substring(0, 8),
                string.IsNullOrEmpty(name) ? "新しいラベル" : name,
                string.IsNullOrEmpty(colorHex) ? "#9e9e9e" : colorHex,
                LabelKind.Custom);

            ActivityStore.Settings.customLabels.Add(def);
            ActivityStore.SaveSettings();
            return def;
        }

        public static void RemoveCustomLabel(string labelId)
        {
            List<LabelDefinition> custom = ActivityStore.Settings.customLabels;
            int removed = custom.RemoveAll(d => d.id == labelId);
            if (removed == 0)
                return;

            foreach (ImportRecord record in ActivityStore.Records)
                record.labels.RemoveAll(l => l.labelId == labelId);

            ActivityStore.SaveSettings();
            ActivityStore.MarkDirty();
        }

        public static void InvalidateCache()
        {
            lookup = null;
        }
    }
}
