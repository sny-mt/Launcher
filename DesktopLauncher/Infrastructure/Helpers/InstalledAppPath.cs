using System;
using System.IO;

namespace DesktopLauncher.Infrastructure.Helpers
{
    /// <summary>
    /// インストール済みアプリを表すパス（shell:AppsFolder\...）を扱うヘルパー
    /// </summary>
    public static class InstalledAppPath
    {
        public const string Prefix = @"shell:AppsFolder\";

        public static bool IsInstalledApp(string? path)
        {
            return path != null && path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 検索用の別名を取得する。
        /// 日本語名のアプリも英語名で探せるようにするため（例: 電卓 → WindowsCalculator、メモ帳 → WindowsNotepad）。
        /// </summary>
        public static string GetSearchAlias(string path)
        {
            var id = path.Substring(Prefix.Length);

            // ストアアプリ: 発行元.アプリ名_ハッシュ!エントリ
            var hashIndex = id.IndexOf('_');
            if (id.IndexOf('!') > 0 && hashIndex > 0)
            {
                var packageName = id.Substring(0, hashIndex);
                return packageName.Substring(packageName.LastIndexOf('.') + 1);
            }

            // 実行ファイルのパス（既知のフォルダーを示すGUIDで始まる場合もある）
            if (id.IndexOf('\\') >= 0)
            {
                return Path.GetFileNameWithoutExtension(id);
            }

            const string microsoft = "Microsoft.";
            return id.StartsWith(microsoft, StringComparison.OrdinalIgnoreCase) ? id.Substring(microsoft.Length) : id;
        }
    }
}
