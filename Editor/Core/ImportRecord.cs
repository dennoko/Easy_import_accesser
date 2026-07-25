using System;
using System.Collections.Generic;

namespace EasyImportAccessor
{
    /// <summary>
    /// レコードの種別。Import は新規アセットの取り込み、Update は既存アセットの更新。
    /// Project ウィンドウのハイライト対象になるのは Import のみ。
    /// </summary>
    public enum RecordKind
    {
        Import = 0,
        Update = 1,
    }

    /// <summary>
    /// 自動ラベルの確からしさ。Confirmed はコンポーネント等の決定的な証拠がある場合のみ。
    /// </summary>
    public enum LabelConfidence
    {
        Confirmed = 0,
        Probable = 1,
        Weak = 2,
    }

    /// <summary>
    /// レコードに含まれる 1 アセット。パスは移動・リネームで変わるため GUID を正とする。
    /// </summary>
    [Serializable]
    public class AssetEntry
    {
        public string guid;
        public string lastKnownPath;
        public long sizeBytes;
    }

    /// <summary>
    /// レコードに付与されたラベル 1 件。
    /// </summary>
    [Serializable]
    public class AssignedLabel
    {
        public string labelId;
        public LabelConfidence confidence;
        public bool userConfirmed;
        public bool userAdded;

        /// <summary>推定バッジを出すべきか（未確定かつ確信度が低い）。</summary>
        public bool IsTentative => !userConfirmed && !userAdded && confidence != LabelConfidence.Confirmed;
    }

    /// <summary>
    /// 1 回のインポート（または更新）を表す履歴レコード。
    /// </summary>
    [Serializable]
    public class ImportRecord
    {
        public string id;
        public RecordKind kind;
        public long timestampUtcTicks;

        /// <summary>バッチの最深共通祖先フォルダ。表示名の元になる。</summary>
        public List<string> rootPaths = new List<string>();

        /// <summary>rootPaths に対応するフォルダ GUID。同一製品への追加インポート判定に使う。</summary>
        public List<string> rootGuids = new List<string>();

        public List<AssetEntry> entries = new List<AssetEntry>();
        public List<AssignedLabel> labels = new List<AssignedLabel>();

        public string userNote = string.Empty;
        public bool favorite;

        /// <summary>ユーザーが推定ラベルを一通り確認済みか。</summary>
        public bool labelsReviewed;

        public DateTime TimestampUtc => new DateTime(timestampUtcTicks, DateTimeKind.Utc);

        public DateTime TimestampLocal => TimestampUtc.ToLocalTime();

        public long TotalBytes
        {
            get
            {
                long total = 0;
                for (int i = 0; i < entries.Count; i++)
                    total += entries[i].sizeBytes;
                return total;
            }
        }

        /// <summary>カードのタイトルに使う製品名（最初のルートフォルダ名）。</summary>
        public string DisplayName
        {
            get
            {
                if (rootPaths.Count > 0 && !string.IsNullOrEmpty(rootPaths[0]))
                {
                    string name = rootPaths[0].TrimEnd('/');
                    int slash = name.LastIndexOf('/');
                    if (slash >= 0 && slash < name.Length - 1)
                        name = name.Substring(slash + 1);
                    if (!string.IsNullOrEmpty(name))
                        return rootPaths.Count > 1 ? $"{name} 他{rootPaths.Count - 1}件" : name;
                }

                if (entries.Count > 0 && !string.IsNullOrEmpty(entries[0].lastKnownPath))
                    return System.IO.Path.GetFileName(entries[0].lastKnownPath);

                return "(unnamed)";
            }
        }

        /// <summary>「要確認」フィルタの対象か。</summary>
        public bool NeedsReview
        {
            get
            {
                if (labelsReviewed)
                    return false;
                for (int i = 0; i < labels.Count; i++)
                {
                    if (labels[i].IsTentative)
                        return true;
                }
                return false;
            }
        }

        public bool HasLabel(string labelId)
        {
            for (int i = 0; i < labels.Count; i++)
            {
                if (labels[i].labelId == labelId)
                    return true;
            }
            return false;
        }

        public AssignedLabel FindLabel(string labelId)
        {
            for (int i = 0; i < labels.Count; i++)
            {
                if (labels[i].labelId == labelId)
                    return labels[i];
            }
            return null;
        }
    }
}
