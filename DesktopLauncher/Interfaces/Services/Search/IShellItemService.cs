using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Media;

namespace DesktopLauncher.Interfaces.Services.Search
{
    /// <summary>
    /// インストール済みアプリ
    /// </summary>
    public sealed class InstalledApp
    {
        public InstalledApp(string name, string path, string? targetPath)
        {
            Name = name;
            Path = path;
            TargetPath = targetPath;
        }

        public string Name { get; }

        /// <summary>起動に使うパス（shell:AppsFolder\...）</summary>
        public string Path { get; }

        /// <summary>引数なしで起動される実行ファイルのパス（登録済みアイテムとの重複判定用）</summary>
        public string? TargetPath { get; }
    }

    /// <summary>
    /// 最近使ったファイルまたはフォルダー
    /// </summary>
    public sealed class RecentFile
    {
        public RecentFile(string path, bool isFolder, DateTime lastUsedAt)
        {
            Path = path;
            IsFolder = isFolder;
            LastUsedAt = lastUsedAt;
        }

        public string Path { get; }
        public bool IsFolder { get; }
        public DateTime LastUsedAt { get; }
    }

    /// <summary>
    /// Windowsのシェルからアプリや最近使ったファイルを取得するサービスのインターフェース
    /// </summary>
    public interface IShellItemService
    {
        /// <summary>スタートメニューに表示されるアプリの一覧を取得する</summary>
        Task<IReadOnlyList<InstalledApp>> GetAppsAsync();

        /// <summary>Windowsの「最近使った項目」にあるファイルとフォルダーを、新しい順に取得する</summary>
        Task<IReadOnlyList<RecentFile>> GetRecentFilesAsync();

        /// <summary>ファイルを開かずに、種類に応じたアイコンを取得する（取得できない場合はnull）</summary>
        Task<ImageSource?> GetFileTypeIconAsync(string path, bool isFolder);

        /// <summary>アプリや実行ファイルのアイコンを取得する（取得できない場合はnull）</summary>
        Task<ImageSource?> GetIconAsync(string path);
    }
}
