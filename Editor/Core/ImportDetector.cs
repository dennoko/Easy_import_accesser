using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccessor
{
    /// <summary>
    /// アセットのインポートを監視し、「新規アセットの取り込み」と「既存アセットの更新」を切り分ける。
    ///
    /// 判定は GUID 台帳が基準で、ファイルの更新時刻は一切見ない。
    /// 既存アセットを保存・再インポートしただけのイベントが
    /// インポート履歴やハイライトに混ざらないのはこのため。
    /// </summary>
    public class ImportDetector : AssetPostprocessor
    {
        private static readonly List<string> pendingNew = new List<string>();
        private static readonly List<string> pendingUpdated = new List<string>();
        private static bool commitScheduled;

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            ForgetDeleted(deletedAssets);

            if (importedAssets != null)
            {
                for (int i = 0; i < importedAssets.Length; i++)
                    Classify(importedAssets[i], forceUpdateLane: false);
            }

            // 移動はパスが変わるだけで新しい資産ではないので、常に更新レーンへ
            if (movedAssets != null)
            {
                for (int i = 0; i < movedAssets.Length; i++)
                    Classify(movedAssets[i], forceUpdateLane: true);
            }

            ScheduleCommit();
        }

        private static void Classify(string assetPath, bool forceUpdateLane)
        {
            if (string.IsNullOrEmpty(assetPath) || IgnoreRules.IsIgnored(assetPath))
                return;

            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            if (string.IsNullOrEmpty(guid))
                return;

            if (KnownAssetLedger.IsKnown(guid))
            {
                if (!pendingUpdated.Contains(assetPath))
                    pendingUpdated.Add(assetPath);
                return;
            }

            KnownAssetLedger.Add(guid);

            // ツール導入前から存在したアセットを初めて見ただけ。台帳に載せるだけで履歴には出さない。
            if (KnownAssetLedger.IsPreBaselineFile(assetPath))
                return;

            if (forceUpdateLane)
            {
                if (!pendingUpdated.Contains(assetPath))
                    pendingUpdated.Add(assetPath);
                return;
            }

            if (!pendingNew.Contains(assetPath))
                pendingNew.Add(assetPath);
        }

        /// <summary>
        /// 削除されたアセットを台帳から外し、消して入れ直したときに新規として検知できるようにする。
        /// 削除後は GUID を引けないため、履歴に残っているパスから逆引きする。
        /// </summary>
        private static void ForgetDeleted(string[] deletedAssets)
        {
            if (deletedAssets == null || deletedAssets.Length == 0)
                return;

            HashSet<string> deleted = new HashSet<string>(deletedAssets);

            foreach (ImportRecord record in ActivityStore.Records)
            {
                for (int i = 0; i < record.entries.Count; i++)
                {
                    AssetEntry entry = record.entries[i];
                    if (!string.IsNullOrEmpty(entry.lastKnownPath) && deleted.Contains(entry.lastKnownPath))
                        KnownAssetLedger.Remove(entry.guid);
                }
            }
        }

        /// <summary>
        /// 確定を 1 フレーム遅らせ、複数回に分かれて飛んでくる
        /// unitypackage 展開イベントを 1 レコードにまとめる。
        /// </summary>
        private static void ScheduleCommit()
        {
            if (commitScheduled || (pendingNew.Count == 0 && pendingUpdated.Count == 0))
                return;

            commitScheduled = true;
            EditorApplication.delayCall += Commit;
        }

        private static void Commit()
        {
            commitScheduled = false;

            List<string> newPaths = new List<string>(pendingNew);
            List<string> updatedPaths = new List<string>(pendingUpdated);
            pendingNew.Clear();
            pendingUpdated.Clear();

            bool createdImportRecord = false;

            if (newPaths.Count > 0)
            {
                if (IsProductImport(newPaths))
                {
                    ImportRecord record = RecordBuilder.Build(RecordKind.Import, newPaths);
                    AutoLabeler.Apply(record);
                    ActivityStore.AddRecord(record);
                    createdImportRecord = true;

                    Debug.Log($"[EasyImportAccessor] インポートを記録しました: {record.DisplayName}（{record.entries.Count} 件）");
                }
                else
                {
                    // 少数のファイル追加は製品インポートとみなさず、更新レーンにまとめる
                    updatedPaths.AddRange(newPaths);
                }
            }

            if (updatedPaths.Count > 0)
                ActivityStore.AddRecord(RecordBuilder.Build(RecordKind.Update, updatedPaths));

            if (createdImportRecord)
            {
                ProjectOverlay.Refresh();
                EditorApplication.RepaintProjectWindow();
            }
        }

        /// <summary>
        /// 「製品としてのインポート」かどうか。
        /// 新しいフォルダごと入ってきたなら文句なしに製品、
        /// 既存フォルダへのわずかなファイル追加（自作ツールの出力など）は除外する。
        /// </summary>
        private static bool IsProductImport(List<string> newPaths)
        {
            if (newPaths.Count >= Mathf.Max(1, ActivityStore.Settings.minNewFilesForRecord))
                return true;

            for (int i = 0; i < newPaths.Count; i++)
            {
                if (AssetDatabase.IsValidFolder(newPaths[i]))
                    return true;
            }

            return false;
        }
    }
}
