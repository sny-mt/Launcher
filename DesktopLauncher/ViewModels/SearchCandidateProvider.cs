using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Icons;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Interfaces.Services.Shell;
using DesktopLauncher.Models;
using DesktopLauncher.Models.Enums;

namespace DesktopLauncher.ViewModels
{
    /// <summary>
    /// 登録しなくても検索できるもの（アプリ、開いているウィンドウ、最近使ったファイル）を集めるクラス。
    /// UIスレッドから使用する。
    /// </summary>
    public class SearchCandidateProvider
    {
        private const string FolderIconKey = "folder";
        private const string FileTypeIconPrefix = "*";
        private static readonly TimeSpan AppsRefreshInterval = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan WindowsMaxAge = TimeSpan.FromSeconds(2);

        private readonly IShellItemService _shellItemService;
        private readonly IOpenWindowService _openWindowService;
        private readonly IIconService _iconService;
        private readonly IReadingService _readingService;
        private readonly Dictionary<string, Task<ImageSource?>> _icons = new(StringComparer.OrdinalIgnoreCase);

        private List<(LauncherItemViewModel Item, string? TargetPath)> _apps = new();
        private List<LauncherItemViewModel> _recentFiles = new();
        private IReadOnlyList<OpenWindow> _windows = Array.Empty<OpenWindow>();
        private DateTime _appsRefreshedAt = DateTime.MinValue;
        private DateTime _windowsRefreshedAt = DateTime.MinValue;
        private bool _isRefreshing;

        public SearchCandidateProvider(
            IShellItemService shellItemService, IOpenWindowService openWindowService, IIconService iconService,
            IReadingService readingService)
        {
            _shellItemService = shellItemService;
            _openWindowService = openWindowService;
            _iconService = iconService;
            _readingService = readingService;
        }

        /// <summary>
        /// 一覧が新しくなったときに発火するイベント
        /// </summary>
        public event EventHandler? Updated;

        /// <summary>
        /// アプリの一覧を一度でも読み込んだかどうか
        /// </summary>
        public bool IsLoaded => _appsRefreshedAt != DateTime.MinValue;

        /// <summary>
        /// 次に候補を取得するときに、ウィンドウの一覧を取り直す
        /// </summary>
        public void InvalidateWindows() => _windowsRefreshedAt = DateTime.MinValue;

        /// <summary>
        /// 一覧を裏で更新する
        /// </summary>
        /// <param name="registeredNames">読みで検索できるようにする、登録済みアイテムなどの名前</param>
        public async Task RefreshAsync(AppSettings settings, IReadOnlyCollection<string> registeredNames)
        {
            InvalidateWindows();
            if (_isRefreshing) return;
            _isRefreshing = true;

            try
            {
                if (settings.SearchOpenWindows)
                {
                    // アプリ名の読み込みを先に済ませ、最初の1文字の入力を遅らせない
                    await Task.Run(() => _openWindowService.GetWindows());
                }

                if (DateTime.UtcNow - _appsRefreshedAt >= AppsRefreshInterval)
                {
                    await RefreshAppsAsync();
                    Updated?.Invoke(this, EventArgs.Empty);
                }

                if (settings.SearchRecentFiles)
                {
                    await RefreshRecentFilesAsync();
                    Updated?.Invoke(this, EventArgs.Empty);
                }

                var names = registeredNames
                    .Concat(_apps.Select(x => x.Item.Name))
                    .Concat(_recentFiles.Select(x => x.Name))
                    .Concat(_windows.Select(x => x.Title));
                if (await _readingService.LoadAsync(names.ToList()))
                {
                    Updated?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                // 一覧を取得できなくても、登録済みアイテムは使えるようにする
                Debug.WriteLine($"Search candidates refresh failed: {ex.Message}");
            }
            finally
            {
                _isRefreshing = false;
            }

            foreach (var app in _apps.Where(x => !x.Item.IsIconLoaded).ToList())
            {
                await LoadIconAsync(app.Item);
            }
        }

        /// <summary>
        /// 登録済みアイテムと重複しない候補を取得する
        /// </summary>
        public IEnumerable<LauncherItemViewModel> GetCandidates(
            IReadOnlyCollection<LauncherItemViewModel> registeredItems, AppSettings settings)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var byPath = new Dictionary<string, LauncherItemViewModel>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in registeredItems.Where(i => string.IsNullOrEmpty(i.Model.Arguments)))
            {
                byPath[item.Path] = item;
                if (item.ItemType == ItemType.Application) names.Add(item.Name);
            }

            var candidates = _apps
                .Where(x => !names.Contains(x.Item.Name) &&
                            !byPath.ContainsKey(x.Item.Path) &&
                            (x.TargetPath == null || !byPath.ContainsKey(x.TargetPath)))
                .Select(x => x.Item)
                .ToList();

            if (settings.SearchRecentFiles)
            {
                candidates.AddRange(_recentFiles.Where(x => !byPath.ContainsKey(x.Path)));
            }

            if (settings.SearchOpenWindows)
            {
                candidates.AddRange(CreateWindowItems(byPath));
            }

            return candidates;
        }

        /// <summary>
        /// 開いているウィンドウを、手前にあるものから順に取得する
        /// </summary>
        public IReadOnlyList<LauncherItemViewModel> GetOpenWindows(IEnumerable<LauncherItemViewModel> registeredItems)
        {
            var byPath = new Dictionary<string, LauncherItemViewModel>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in registeredItems.Where(i => string.IsNullOrEmpty(i.Model.Arguments)))
            {
                byPath[item.Path] = item;
            }
            return CreateWindowItems(byPath).ToList();
        }

        /// <summary>
        /// 自動で集めた一覧にないアイテムを作成する
        /// </summary>
        public LauncherItemViewModel CreateItem(string name, string path, ItemType type, SearchSource source)
        {
            var model = new LauncherItem { Name = name, Path = path, ItemType = type };
            return new LauncherItemViewModel(model, _iconService, _iconService.GetDefaultIcon(), source);
        }

        /// <summary>
        /// ファイルを開かずに表示できる、種類ごとのアイコンの識別子を取得する
        /// </summary>
        public static string GetFileTypeIconKey(string path, bool isFolder)
        {
            return isFolder ? FolderIconKey : $"{FileTypeIconPrefix}{Path.GetExtension(path)}";
        }

        /// <summary>
        /// アイコンを読み込む（読み込み済みの場合は何もしない）
        /// </summary>
        public async Task LoadIconAsync(LauncherItemViewModel item)
        {
            if (item.IsIconLoaded || item.IconKey == null) return;
            item.IsIconLoaded = true;

            if (!_icons.TryGetValue(item.IconKey, out var task))
            {
                _icons[item.IconKey] = task = item.IconKey == FolderIconKey || item.IconKey.StartsWith(FileTypeIconPrefix, StringComparison.Ordinal)
                    ? _shellItemService.GetFileTypeIconAsync(item.Path, item.ItemType == ItemType.Folder)
                    : _shellItemService.GetIconAsync(item.IconKey);
            }

            try
            {
                item.Icon = await task ?? item.Icon;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"LoadIcon failed for '{item.IconKey}': {ex.Message}");
            }
        }

        private async Task RefreshAppsAsync()
        {
            var known = _apps.ToDictionary(x => x.Item.Path, x => x.Item, StringComparer.OrdinalIgnoreCase);
            var apps = new List<(LauncherItemViewModel, string?)>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var app in await _shellItemService.GetAppsAsync())
            {
                if (!paths.Add(app.Path)) continue;

                if (!known.TryGetValue(app.Path, out var item))
                {
                    item = CreateItem(app.Name, app.Path, ItemType.Application, SearchSource.InstalledApp);
                    item.Description = app.TargetPath ?? "インストール済みアプリ";
                    item.Detail = "アプリ";
                    item.IconKey = app.Path;
                    item.SearchAliases = new[] { InstalledAppPath.GetSearchAlias(app.Path) };
                }
                apps.Add((item, app.TargetPath));
            }

            _apps = apps;
            _appsRefreshedAt = DateTime.UtcNow;
        }

        private async Task RefreshRecentFilesAsync()
        {
            var known = _recentFiles.ToDictionary(x => x.Path, StringComparer.OrdinalIgnoreCase);
            var files = new List<LauncherItemViewModel>();
            foreach (var file in await _shellItemService.GetRecentFilesAsync())
            {
                if (!known.TryGetValue(file.Path, out var item))
                {
                    var folder = Path.GetFileName(Path.GetDirectoryName(file.Path) ?? string.Empty);
                    var type = file.IsFolder ? ItemType.Folder : ItemType.File;
                    item = CreateItem(Path.GetFileName(file.Path), file.Path, type, SearchSource.RecentFile);
                    item.Detail = folder.Length > 0 ? $"最近・{folder}" : "最近";
                    item.IconKey = GetFileTypeIconKey(file.Path, file.IsFolder);
                    item.SearchAliases = new[] { folder };
                }
                item.LastUsedAt = file.LastUsedAt;
                files.Add(item);
            }

            _recentFiles = files;
        }

        private IEnumerable<LauncherItemViewModel> CreateWindowItems(
            Dictionary<string, LauncherItemViewModel> itemsByPath)
        {
            // 登録済みアイテムにないアプリは、インストール済みアプリと対応付ける
            foreach (var app in _apps)
            {
                if (!itemsByPath.ContainsKey(app.Item.Path)) itemsByPath[app.Item.Path] = app.Item;
                if (app.TargetPath != null && !itemsByPath.ContainsKey(app.TargetPath)) itemsByPath[app.TargetPath] = app.Item;
            }

            if (DateTime.UtcNow - _windowsRefreshedAt > WindowsMaxAge)
            {
                _windows = _openWindowService.GetWindows();
                _windowsRefreshedAt = DateTime.UtcNow;
            }

            var now = DateTime.Now;
            for (var i = 0; i < _windows.Count; i++)
            {
                var window = _windows[i];
                var appPath = window.AppUserModelId != null
                    ? InstalledAppPath.Prefix + window.AppUserModelId
                    : window.ExecutablePath;
                itemsByPath.TryGetValue(appPath, out var app);

                // Pathは「新しく開く」ときに起動するもの
                var item = CreateItem(window.Title, app?.Path ?? appPath, ItemType.Application, SearchSource.OpenWindow);
                item.WindowHandle = window.Handle;
                item.IsFrontWindow = i == 0;
                item.Description = window.ExecutablePath;
                item.Detail = $"切り替え・{app?.Name ?? window.AppName}";
                item.IconKey = appPath;
                item.SearchAliases = new[]
                {
                    app?.Name ?? window.AppName, window.AppName, Path.GetFileNameWithoutExtension(window.ExecutablePath)
                };

                // アプリを選んだ学習結果を、そのアプリのウィンドウにも使う
                if (app != null) item.HistoryKey = app.HistoryKey;

                // 一番手前は直前まで見ていたウィンドウなので、切り替え先としては最後にする
                item.LastUsedAt = now.AddSeconds(i == 0 ? -_windows.Count : -i);
                yield return item;
            }
        }
    }
}
