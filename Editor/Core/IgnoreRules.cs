using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace EasyImportAccessor
{
    /// <summary>
    /// 履歴に載せないアセットパスの判定。自作ツールの出力先などを glob で除外する。
    /// </summary>
    public static class IgnoreRules
    {
        /// <summary>初期の無視パターン。自作エディタ拡張の生成物を想定。</summary>
        public static readonly string[] DefaultPatterns =
        {
            "Assets/ZZZ_GeneratedAssets/**",
            "Assets/Generated*/**",
            "Assets/*_Results/**",
            "Assets/*_Output/**",
            "Assets/*_exported/**",
        };

        private static readonly Dictionary<string, Regex> RegexCache = new Dictionary<string, Regex>();

        /// <summary>Assets/ 配下のプロジェクトアセットか。Packages/ や ProjectSettings/ は対象外。</summary>
        public static bool IsProjectAsset(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath)
                && assetPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>現在の設定に基づいて、このパスを履歴から除外すべきか。</summary>
        public static bool IsIgnored(string assetPath)
        {
            if (!IsProjectAsset(assetPath))
                return true;

            List<string> patterns = ActivityStore.Settings.ignorePatterns;
            for (int i = 0; i < patterns.Count; i++)
            {
                if (Matches(assetPath, patterns[i]))
                    return true;
            }
            return false;
        }

        /// <summary>glob パターンにマッチするか。* はスラッシュを跨がず、** は跨ぐ。</summary>
        public static bool Matches(string assetPath, string pattern)
        {
            if (string.IsNullOrEmpty(pattern))
                return false;

            if (!RegexCache.TryGetValue(pattern, out Regex regex))
            {
                regex = new Regex(GlobToRegex(pattern), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                RegexCache[pattern] = regex;
            }

            return regex.IsMatch(assetPath);
        }

        /// <summary>パターンを変更したときにキャッシュを捨てる。</summary>
        public static void ClearCache()
        {
            RegexCache.Clear();
        }

        private static string GlobToRegex(string pattern)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('^');

            for (int i = 0; i < pattern.Length; i++)
            {
                char c = pattern[i];

                // 末尾の "/**" はフォルダ自身にもマッチさせる
                if (c == '/' && i + 2 == pattern.Length - 1 && pattern[i + 1] == '*' && pattern[i + 2] == '*')
                {
                    sb.Append("(?:/.*)?");
                    break;
                }

                if (c == '*')
                {
                    bool doubleStar = i + 1 < pattern.Length && pattern[i + 1] == '*';
                    if (doubleStar)
                    {
                        // "**/" は 0 階層にもマッチさせたいので、続くスラッシュごと任意扱いにする
                        if (i + 2 < pattern.Length && pattern[i + 2] == '/')
                        {
                            sb.Append("(?:.*/)?");
                            i += 2;
                        }
                        else
                        {
                            sb.Append(".*");
                            i += 1;
                        }
                    }
                    else
                    {
                        sb.Append("[^/]*");
                    }
                }
                else if (c == '?')
                {
                    sb.Append("[^/]");
                }
                else
                {
                    sb.Append(Regex.Escape(c.ToString()));
                }
            }

            sb.Append('$');
            return sb.ToString();
        }
    }
}
