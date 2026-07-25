using System.Collections.Generic;

namespace EasyImportAccessor
{
    /// <summary>
    /// 特徴量からラベルを決めるルールエンジン。
    /// 名前（フォルダ名・ファイル名）は一切見ず、コンポーネント・リグ・ファイル構成だけで判定する。
    /// </summary>
    public static class AutoLabeler
    {
        /// <summary>容量比がこれ以上なら構成ラベルを付ける。</summary>
        private const float ContentByteRatioThreshold = 0.10f;

        /// <summary>件数がこれ以上なら構成ラベルを付ける。</summary>
        private const int ContentCountThreshold = 3;

        /// <summary>1 件でも意味を持つバケット（readme 添付の画像のようなノイズになりにくいもの）。</summary>
        private static readonly AssetBucket[] SignificantWhenSingle =
        {
            AssetBucket.Prefab, AssetBucket.Scene, AssetBucket.Shader,
            AssetBucket.Script, AssetBucket.Model,
        };

        private static readonly Dictionary<AssetBucket, string> ContentLabelByBucket =
            new Dictionary<AssetBucket, string>
            {
                { AssetBucket.Model, LabelCatalog.ContentMesh },
                { AssetBucket.Texture, LabelCatalog.ContentTexture },
                { AssetBucket.Material, LabelCatalog.ContentMaterial },
                { AssetBucket.Shader, LabelCatalog.ContentShader },
                { AssetBucket.Script, LabelCatalog.ContentScript },
                { AssetBucket.Animation, LabelCatalog.ContentAnimation },
                { AssetBucket.Prefab, LabelCatalog.ContentPrefab },
                { AssetBucket.Audio, LabelCatalog.ContentAudio },
                { AssetBucket.Scene, LabelCatalog.ContentScene },
            };

        /// <summary>
        /// レコードに自動ラベルを付ける。
        /// ユーザーが確定・追加したラベルは保持し、自動ラベルだけを差し替える。
        /// </summary>
        public static void Apply(ImportRecord record)
        {
            if (record == null)
                return;

            RecordFeatures features = AssetFeatureExtractor.Extract(record);
            List<AssignedLabel> auto = Evaluate(features);

            List<AssignedLabel> kept = new List<AssignedLabel>();
            for (int i = 0; i < record.labels.Count; i++)
            {
                AssignedLabel label = record.labels[i];
                if (label.userConfirmed || label.userAdded)
                    kept.Add(label);
            }

            // 同じ製品フォルダへの追加インポートなら、前回ユーザーが確定した分類を引き継ぐ
            InheritConfirmedLabels(record, kept);

            bool categoryLocked = kept.Exists(l => LabelCatalog.IsCategory(l.labelId));

            for (int i = 0; i < auto.Count; i++)
            {
                AssignedLabel label = auto[i];

                if (categoryLocked && LabelCatalog.IsCategory(label.labelId))
                    continue;
                if (kept.Exists(l => l.labelId == label.labelId))
                    continue;

                kept.Add(label);
            }

            record.labels = kept;
        }

        private static void InheritConfirmedLabels(ImportRecord record, List<AssignedLabel> kept)
        {
            for (int i = 0; i < record.rootGuids.Count; i++)
            {
                ImportRecord previous = ActivityStore.FindLatestByRootGuid(record.rootGuids[i], record);
                if (previous == null)
                    continue;

                for (int j = 0; j < previous.labels.Count; j++)
                {
                    AssignedLabel label = previous.labels[j];
                    if (!label.userConfirmed && !label.userAdded)
                        continue;
                    if (kept.Exists(l => l.labelId == label.labelId))
                        continue;

                    kept.Add(new AssignedLabel
                    {
                        labelId = label.labelId,
                        confidence = LabelConfidence.Confirmed,
                        userConfirmed = true,
                    });
                }

                break;
            }
        }

        /// <summary>特徴量からラベル一覧を組み立てる。</summary>
        public static List<AssignedLabel> Evaluate(RecordFeatures f)
        {
            List<AssignedLabel> labels = new List<AssignedLabel>();

            string category = EvaluateCategory(f, out LabelConfidence confidence);
            labels.Add(new AssignedLabel { labelId = category, confidence = confidence });

            AddContentLabels(f, labels);
            AddFeatureLabels(f, labels);

            return labels;
        }

        /// <summary>主分類の判定。上から順に評価し、最初に成立したものを採用する。</summary>
        private static string EvaluateCategory(RecordFeatures f, out LabelConfidence confidence)
        {
            // R1: AvatarDescriptor があればアバター本体で確定
            if (f.hasAvatarDescriptor)
            {
                confidence = LabelConfidence.Confirmed;
                return LabelCatalog.Avatar;
            }

            // R2: SceneDescriptor はワールドの決定的証拠
            if (f.hasSceneDescriptor)
            {
                confidence = LabelConfidence.Confirmed;
                return LabelCatalog.World;
            }

            // R3: MergeArmature は「素体に着せる物」の決定的証拠
            if (f.hasMergeArmature)
            {
                confidence = LabelConfidence.Confirmed;
                return LabelCatalog.Clothing;
            }

            // R4: アバター製品の humanoid FBX は基本 1 体。
            //     Descriptor が無いのに humanoid が複数あるのは「対応アバター別に書き出した衣装」。
            if (f.humanoidModelCount >= 2)
            {
                confidence = LabelConfidence.Probable;
                return LabelCatalog.Clothing;
            }

            // R5: humanoid リグが 1 体だけで Descriptor 無し。バリアント構成があれば確度を上げる。
            if (f.humanoidModelCount >= 1)
            {
                confidence = f.parallelVariantFolders ? LabelConfidence.Probable : LabelConfidence.Weak;
                return LabelCatalog.Clothing;
            }

            // R6: 非 humanoid のモデル + 装着用コンポーネント
            if (f.Count(AssetBucket.Model) > 0
                && f.Count(AssetBucket.Prefab) > 0
                && (f.hasBoneProxy || f.hasPhysBone))
            {
                confidence = LabelConfidence.Probable;
                return LabelCatalog.Accessory;
            }

            // R7: モデルを含まないシェーダー配布物（エディタ拡張の GUI を伴うことが多いので Tool より先に見る）
            if (f.Count(AssetBucket.Shader) > 0 && f.Count(AssetBucket.Model) == 0)
            {
                confidence = LabelConfidence.Confirmed;
                return LabelCatalog.Shader;
            }

            // R8: Editor スクリプトを含む = エディタ拡張
            if (f.hasEditorScript)
            {
                confidence = LabelConfidence.Confirmed;
                return LabelCatalog.Tool;
            }

            // R9: スクリプト主体でモデルなし
            if (f.Count(AssetBucket.Script) > 0 && f.Count(AssetBucket.Model) == 0)
            {
                confidence = LabelConfidence.Probable;
                return LabelCatalog.Tool;
            }

            // R10: テクスチャが容量の大半を占める素材集
            if (f.ByteRatio(AssetBucket.Texture) >= 0.7f && f.Count(AssetBucket.Model) == 0)
            {
                confidence = LabelConfidence.Confirmed;
                return LabelCatalog.TextureAsset;
            }

            // R11: 音声素材
            if (f.ByteRatio(AssetBucket.Audio) >= 0.5f)
            {
                confidence = LabelConfidence.Confirmed;
                return LabelCatalog.Audio;
            }

            // R12: アニメーション / ギミック
            if (f.Count(AssetBucket.Animation) >= 3 && f.Count(AssetBucket.Model) == 0)
            {
                confidence = LabelConfidence.Probable;
                return LabelCatalog.Animation;
            }

            // R13: シーンを含む
            if (f.Count(AssetBucket.Scene) > 0)
            {
                confidence = LabelConfidence.Weak;
                return LabelCatalog.World;
            }

            // R14: 上記に当てはまらないモデル
            if (f.Count(AssetBucket.Model) > 0)
            {
                confidence = LabelConfidence.Weak;
                return LabelCatalog.Model;
            }

            confidence = LabelConfidence.Weak;
            return LabelCatalog.Unclassified;
        }

        private static void AddContentLabels(RecordFeatures f, List<AssignedLabel> labels)
        {
            foreach (KeyValuePair<AssetBucket, string> pair in ContentLabelByBucket)
            {
                if (!IsSignificant(f, pair.Key))
                    continue;

                labels.Add(new AssignedLabel
                {
                    labelId = pair.Value,
                    confidence = LabelConfidence.Confirmed,
                });
            }
        }

        private static bool IsSignificant(RecordFeatures f, AssetBucket bucket)
        {
            int count = f.Count(bucket);
            if (count == 0)
                return false;

            if (count >= ContentCountThreshold)
                return true;
            if (f.ByteRatio(bucket) >= ContentByteRatioThreshold)
                return true;

            for (int i = 0; i < SignificantWhenSingle.Length; i++)
            {
                if (SignificantWhenSingle[i] == bucket)
                    return true;
            }

            return false;
        }

        private static void AddFeatureLabels(RecordFeatures f, List<AssignedLabel> labels)
        {
            if (f.hasPhysBone)
            {
                labels.Add(new AssignedLabel
                {
                    labelId = LabelCatalog.FeaturePhysBone,
                    confidence = LabelConfidence.Confirmed,
                });
            }

            if (f.hasMergeArmature || f.hasBoneProxy || f.hasMenuInstaller || f.hasMergeAnimator)
            {
                labels.Add(new AssignedLabel
                {
                    labelId = LabelCatalog.FeatureModularAvatar,
                    confidence = LabelConfidence.Confirmed,
                });
            }

            if (f.parallelVariantFolders)
            {
                labels.Add(new AssignedLabel
                {
                    labelId = LabelCatalog.FeatureVariants,
                    confidence = LabelConfidence.Probable,
                });
            }
        }
    }
}
