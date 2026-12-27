using System;
using System.Collections.Generic;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Icons;
using DesktopLauncher.Interfaces.Services.Data;
using DesktopLauncher.Interfaces.Services.Operations;
using DesktopLauncher.Interfaces.Services.Ui;
using DesktopLauncher.Interfaces.Services.Shell;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Models;
using DesktopLauncher.Models.Enums;
using DesktopLauncher.ViewModels.Base;

namespace DesktopLauncher.ViewModels
{
    /// <summary>
    /// ランチャーアイテムのViewModel
    /// </summary>
    public partial class LauncherItemViewModel : ViewModelBase, ISearchable
    {
        private readonly IIconService _iconService;

        [ObservableProperty]
        private LauncherItem _model;

        [ObservableProperty]
        private ImageSource? _icon;

        public LauncherItemViewModel(LauncherItem model, IIconService iconService)
        {
            _iconService = iconService;
            _model = model;
            LoadIcon();
        }

        /// <summary>
        /// 登録していない検索候補用のコンストラクター
        /// </summary>
        /// <param name="placeholderIcon">アイコンの読み込みが終わるまで表示する画像</param>
        /// <param name="source">候補の種類</param>
        public LauncherItemViewModel(
            LauncherItem model, IIconService iconService, ImageSource placeholderIcon, SearchSource source)
        {
            _iconService = iconService;
            _model = model;
            _icon = placeholderIcon;
            Source = source;
        }

        public SearchSource Source { get; } = SearchSource.Registered;

        public bool IsRegistered => Source == SearchSource.Registered;
        public bool IsOpenWindow => Source == SearchSource.OpenWindow;
        public bool IsRecentFile => Source == SearchSource.RecentFile;

        /// <summary>
        /// カテゴリに登録できるかどうか
        /// </summary>
        public bool CanRegister => Source == SearchSource.InstalledApp || Source == SearchSource.RecentFile;

        /// <summary>
        /// 管理者として実行できる種類かどうか
        /// </summary>
        public bool CanRunAsAdmin => IsRegistered || CanRegister;

        /// <summary>
        /// 一番手前にある（ランチャーを開く直前まで使っていた）ウィンドウかどうか
        /// </summary>
        public bool IsFrontWindow { get; set; }

        /// <summary>
        /// まとめて開くカテゴリ（カテゴリの場合のみ）
        /// </summary>
        public CategoryViewModel? CategorySet { get; set; }

        /// <summary>
        /// 何かを開く代わりに実行する処理（隠しコマンドの場合のみ）
        /// </summary>
        public Action? Action { get; set; }

        /// <summary>
        /// 切り替え先のウィンドウ（開いているウィンドウの場合のみ）
        /// </summary>
        public IntPtr WindowHandle { get; set; }

        /// <summary>
        /// 検索結果の右側に表示する補足
        /// </summary>
        public string Detail { get; set; } = string.Empty;

        /// <summary>
        /// 後から読み込むアイコンの識別子（読み込み不要な場合はnull）
        /// </summary>
        public string? IconKey { get; set; }

        public bool IsIconLoaded { get; set; }

        private string? _description;
        public string Description
        {
            get => _description ?? (InstalledAppPath.IsInstalledApp(Path) ? "インストール済みアプリ" : Path);
            set => _description = value;
        }

        private IReadOnlyList<string>? _searchAliases;
        public IReadOnlyList<string> SearchAliases
        {
            get => _searchAliases ??
                   new[] { InstalledAppPath.IsInstalledApp(Path) ? InstalledAppPath.GetSearchAlias(Path) : Path };
            set => _searchAliases = value;
        }

        // 同じ実行ファイルでも、引数が違えば別のアイテムとして扱う
        private string? _historyKey;
        public string HistoryKey
        {
            get => _historyKey ?? $"{Path}\n{Model.Arguments}".ToLowerInvariant();
            set => _historyKey = value;
        }

        private DateTime? _lastUsedAt;
        public DateTime? LastUsedAt
        {
            get => _lastUsedAt ?? Model.LastLaunchedAt;
            set => _lastUsedAt = value;
        }

        public string Id => Model.Id;
        public string Name => Model.Name;
        public string Path => Model.Path;
        public ItemType ItemType => Model.ItemType;
        public string CategoryId => Model.CategoryId;
        public int SortOrder => Model.SortOrder;
        public bool IsFavorite => Model.IsFavorite;
        public int LaunchCount => Model.LaunchCount;

        public int GridPosition
        {
            get => Model.GridPosition;
            set
            {
                if (Model.GridPosition != value)
                {
                    Model.GridPosition = value;
                    OnPropertyChanged();
                }
            }
        }

        public void LoadIcon()
        {
            // 1. Base64アイコンがあれば使用
            if (!string.IsNullOrEmpty(Model.IconBase64))
            {
                Icon = _iconService.LoadFromBase64(Model.IconBase64!);
                if (Icon != null) return;
            }

            // 2. カスタムアイコンパスがあれば使用（後方互換）
            if (!string.IsNullOrEmpty(Model.CustomIconPath))
            {
                Icon = _iconService.LoadCustomIcon(Model.CustomIconPath!);
                if (Icon != null) return;
            }

            // 3. パスからアイコンを取得（取得できなければデフォルトアイコン）
            Icon = _iconService.GetIconFromPath(Model.Path) ?? _iconService.GetDefaultIcon();
        }

        public void UpdateModel(LauncherItem model)
        {
            Model = model;
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(Path));
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(ItemType));
            OnPropertyChanged(nameof(CategoryId));
            OnPropertyChanged(nameof(IsFavorite));
            OnPropertyChanged(nameof(LaunchCount));
            OnPropertyChanged(nameof(SortOrder));
            OnPropertyChanged(nameof(GridPosition));
            LoadIcon();
        }
    }
}
