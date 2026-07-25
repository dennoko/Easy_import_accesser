using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace EasyImportAccessor
{
    /// <summary>
    /// prefab / asset の YAML から検出したい「目印コンポーネント」。
    /// </summary>
    public enum AssetMarker
    {
        None = 0,
        AvatarDescriptor,
        ExpressionsMenu,
        ExpressionParameters,
        PhysBone,
        Contact,
        MergeArmature,
        BoneProxy,
        MenuInstaller,
        MergeAnimator,
        SceneDescriptor,
        WorldComponent,
    }

    /// <summary>
    /// SDK のスクリプト参照（guid + fileID）を実行時に解決する。
    /// GUID をハードコードしないため SDK のバージョン差に強く、
    /// SDK 未導入のプロジェクトでは単にそのマーカーが解決されないだけで済む。
    ///
    /// VRChat SDK はプリコンパイル DLL、Modular Avatar はソース(.cs)で配布されているため、
    /// MonoScript の探索は 2 通りの経路を用意している。
    /// </summary>
    public static class ScriptMarkerResolver
    {
        private static Dictionary<string, AssetMarker> markerByScriptRef;

        /// <summary>
        /// 型名からマーカーを引く表。バイナリシリアライズのプロジェクトで
        /// アセットを実際にロードして判定するときのフォールバックに使う。
        /// </summary>
        private static readonly Dictionary<string, AssetMarker> MarkerByTypeName =
            new Dictionary<string, AssetMarker>(StringComparer.Ordinal)
            {
                { "VRCAvatarDescriptor", AssetMarker.AvatarDescriptor },
                { "VRCExpressionsMenu", AssetMarker.ExpressionsMenu },
                { "VRCExpressionParameters", AssetMarker.ExpressionParameters },
                { "VRCPhysBone", AssetMarker.PhysBone },
                { "VRCPhysBoneCollider", AssetMarker.PhysBone },
                { "VRCContactSender", AssetMarker.Contact },
                { "VRCContactReceiver", AssetMarker.Contact },
                { "ModularAvatarMergeArmature", AssetMarker.MergeArmature },
                { "ModularAvatarBoneProxy", AssetMarker.BoneProxy },
                { "ModularAvatarMenuInstaller", AssetMarker.MenuInstaller },
                { "ModularAvatarMergeAnimator", AssetMarker.MergeAnimator },
                { "VRCSceneDescriptor", AssetMarker.SceneDescriptor },
                { "VRCStation", AssetMarker.WorldComponent },
                { "VRCPickup", AssetMarker.WorldComponent },
            };

        public static AssetMarker MarkerOfTypeName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
                return AssetMarker.None;

            return MarkerByTypeName.TryGetValue(typeName, out AssetMarker marker) ? marker : AssetMarker.None;
        }

        /// <summary>"guid:fileID" 形式のキーからマーカーを引く。</summary>
        public static AssetMarker Lookup(string guid, long fileId)
        {
            EnsureResolved();
            return markerByScriptRef.TryGetValue(MakeKey(guid, fileId), out AssetMarker marker)
                ? marker
                : AssetMarker.None;
        }

        public static bool HasAnyMarker
        {
            get
            {
                EnsureResolved();
                return markerByScriptRef.Count > 0;
            }
        }

        public static void Invalidate()
        {
            markerByScriptRef = null;
        }

        private static string MakeKey(string guid, long fileId) => guid + ":" + fileId;

        private static void EnsureResolved()
        {
            if (markerByScriptRef != null)
                return;

            markerByScriptRef = new Dictionary<string, AssetMarker>();

            foreach (KeyValuePair<string, AssetMarker> pair in MarkerByTypeName)
                Register(pair.Value, pair.Key);
        }

        private static void Register(AssetMarker marker, string typeName)
        {
            Type type = FindType(typeName);
            if (type == null)
                return;

            MonoScript script = FindMonoScript(type);
            if (script == null)
                return;

            if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(script, out string guid, out long fileId)
                && !string.IsNullOrEmpty(guid))
            {
                markerByScriptRef[MakeKey(guid, fileId)] = marker;
            }
        }

        private static Type FindType(string simpleName)
        {
            foreach (Type type in TypeCache.GetTypesDerivedFrom<MonoBehaviour>())
            {
                if (type.Name == simpleName)
                    return type;
            }

            foreach (Type type in TypeCache.GetTypesDerivedFrom<ScriptableObject>())
            {
                if (type.Name == simpleName)
                    return type;
            }

            return null;
        }

        private static MonoScript FindMonoScript(Type type)
        {
            // 1) ソース(.cs)で配布されている型: ファイル名で MonoScript アセットを引ける
            string[] guids = AssetDatabase.FindAssets($"{type.Name} t:MonoScript");
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                MonoScript script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                if (script != null && script.GetClass() == type)
                    return script;
            }

            // 2) プリコンパイル DLL で配布されている型: DLL アセット内の MonoScript を走査
            string dllPath = ResolveAssemblyAssetPath(type.Assembly);
            if (string.IsNullOrEmpty(dllPath))
                return null;

            UnityEngine.Object[] contained = AssetDatabase.LoadAllAssetsAtPath(dllPath);
            for (int i = 0; i < contained.Length; i++)
            {
                if (contained[i] is MonoScript script && script.GetClass() == type)
                    return script;
            }

            return null;
        }

        /// <summary>アセンブリをプロジェクト相対のアセットパスへ変換する。</summary>
        private static string ResolveAssemblyAssetPath(Assembly assembly)
        {
            string assemblyName = assembly.GetName().Name;

            try
            {
                string location = assembly.Location;
                if (!string.IsNullOrEmpty(location))
                {
                    string full = Path.GetFullPath(location).Replace('\\', '/');
                    string root = ActivityStore.ProjectRoot.Replace('\\', '/').TrimEnd('/') + "/";

                    if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    {
                        string relative = full.Substring(root.Length);
                        if (AssetDatabase.LoadMainAssetAtPath(relative) != null)
                            return relative;
                    }
                }
            }
            catch (Exception)
            {
                // 動的アセンブリなどで Location が取れない場合は名前検索へ
            }

            string[] guids = AssetDatabase.FindAssets(assemblyName);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(Path.GetFileNameWithoutExtension(path), assemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    return path;
                }
            }

            return null;
        }
    }
}
