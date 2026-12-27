using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Repositories;
using DesktopLauncher.Interfaces.Services.Icons;
using DesktopLauncher.Interfaces.Services.Data;
using DesktopLauncher.Interfaces.Services.Operations;
using DesktopLauncher.Interfaces.Services.Ui;
using DesktopLauncher.Interfaces.Services.Shell;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Models;
using DesktopLauncher.Models.Enums;
using DesktopLauncher.Services;
using DesktopLauncher.Services.Icons;
using DesktopLauncher.Services.Data;
using DesktopLauncher.Services.Operations;
using DesktopLauncher.Services.Ui;
using DesktopLauncher.Services.Shell;
using DesktopLauncher.Services.Search;
using DesktopLauncher.ViewModels.Base;

namespace DesktopLauncher.ViewModels
{
    /// <summary>
    /// メインウィンドウのViewModel
    /// </summary>
    public partial class MainViewModel : ViewModelBase
    {
        private readonly IItemRepository _itemRepository;
        private readonly ICategoryRepository _categoryRepository;
        private readonly ISettingsRepository _settingsRepository;
        private readonly IIconService _iconService;
        private readonly ILauncherService _launcherService;
        private readonly ISearchService _searchService;
        private readonly IDialogService _dialogService;
        private readonly IGridPositioningService _gridPositioningService;
        private readonly IItemOperationsService _itemOperationsService;
        private readonly ICategoryOperationsService _categoryOperationsService;
        private readonly ISearchHistoryService _searchHistoryService;
        private readonly IOpenWindowService _openWindowService;
        private readonly SearchCandidateProvider _searchCandidateProvider;
        private readonly IUsageHistoryService _usageHistoryService;
        private readonly SuggestionProvider _suggestionProvider;
        private readonly DirectInputProvider _directInputProvider;
        private readonly PlayfulProvider _playfulProvider;

        [ObservableProperty]
        private ObservableCollection<CategoryViewModel> _categories;

        [ObservableProperty]
        private CategoryViewModel? _selectedCategory;

        [ObservableProperty]
        private ObservableCollection<LauncherItemViewModel> _displayedItems;

        [ObservableProperty]
        private ObservableCollection<GridSlotViewModel> _gridSlots;

        [ObservableProperty]
        private ObservableCollection<SearchResultViewModel> _searchResults;

        [ObservableProperty]
        private ObservableCollection<CategoryViewModel> _filteredCategories;

        [ObservableProperty]
        private LauncherItemViewModel? _selectedItem;

        [ObservableProperty]
        private int _gridColumns = 8;

        [ObservableProperty]
        private int _gridRows = 5;

        private const string DefaultSearchHint = "検索... (Ctrl+E)";
        private const int LongToastDurationMs = 8000;

        // カテゴリをまとめて開くとき、これより多ければ確認する
        private const int MaxSetItemsWithoutConfirm = 8;

        /// <summary>
        /// 何も入力していないときに表示する、次に開きそうなもの
        /// </summary>
        public ObservableCollection<SearchResultViewModel> Suggestions { get; } = new();

        public bool ShowSuggestions => ShowTileView && Suggestions.Count > 0;

        private int _suggestionIndex;
        private bool _hasLaunchedSinceShown;

        private int TotalSlots => GridColumns * GridRows;

        [ObservableProperty]
        private string _searchText = string.Empty;

        /// <summary>
        /// 何も入力していないときに、検索欄に薄く表示する文字
        /// </summary>
        [ObservableProperty]
        private string _searchHint = DefaultSearchHint;

        [ObservableProperty]
        private AppSettings _settings;

        [ObservableProperty]
        private bool _isWindowVisible = true;

        [ObservableProperty]
        private ObservableCollection<ToastViewModel> _toasts = new();

        [ObservableProperty]
        private int _selectedSlotIndex = -1;

        /// <summary>
        /// 検索結果を絞り込むカテゴリ（nullの場合は全カテゴリ）
        /// </summary>
        [ObservableProperty]
        private CategoryViewModel? _searchCategoryFilter;

        /// <summary>
        /// 現在の選択が、検索時に自動で選ばれた先頭の結果かどうか
        /// </summary>
        public bool IsAutoSelected { get; private set; }

        public bool HasNoSearchResults => HasSearchText && DisplayedItems.Count == 0;

        public bool ShowTileView => string.IsNullOrWhiteSpace(SearchText);
        public bool HasSearchText => !string.IsNullOrWhiteSpace(SearchText);

        partial void OnSelectedSlotIndexChanged(int value)
        {
            // グリッドスロットの選択状態を更新
            for (int i = 0; i < GridSlots.Count; i++)
            {
                GridSlots[i].IsSelected = (i == value);
            }
            // 検索結果の選択状態を更新
            for (int i = 0; i < SearchResults.Count; i++)
            {
                SearchResults[i].IsSelected = (i == value);
            }
            UpdateSuggestionSelection();
        }

        public event EventHandler? RequestHideWindow;

        /// <summary>
        /// アイテムを開いた、または切り替えたときに発火するイベント
        /// </summary>
        public event EventHandler<LauncherItemViewModel>? ItemLaunched;

        public MainViewModel(
            IItemRepository itemRepository,
            ICategoryRepository categoryRepository,
            ISettingsRepository settingsRepository,
            IIconService iconService,
            ILauncherService launcherService,
            ISearchService searchService,
            IDialogService dialogService,
            IGridPositioningService gridPositioningService,
            IItemOperationsService itemOperationsService,
            ICategoryOperationsService categoryOperationsService,
            ISearchHistoryService searchHistoryService,
            IOpenWindowService openWindowService,
            SearchCandidateProvider searchCandidateProvider,
            IUsageHistoryService usageHistoryService,
            SuggestionProvider suggestionProvider,
            DirectInputProvider directInputProvider,
            PlayfulProvider playfulProvider)
        {
            _itemRepository = itemRepository;
            _categoryRepository = categoryRepository;
            _settingsRepository = settingsRepository;
            _iconService = iconService;
            _launcherService = launcherService;
            _searchService = searchService;
            _dialogService = dialogService;
            _gridPositioningService = gridPositioningService;
            _itemOperationsService = itemOperationsService;
            _categoryOperationsService = categoryOperationsService;
            _searchHistoryService = searchHistoryService;
            _openWindowService = openWindowService;
            _searchCandidateProvider = searchCandidateProvider;
            _usageHistoryService = usageHistoryService;
            _suggestionProvider = suggestionProvider;
            _directInputProvider = directInputProvider;
            _playfulProvider = playfulProvider;
            _searchCandidateProvider.Updated += OnSearchCandidatesUpdated;

            _categories = new ObservableCollection<CategoryViewModel>();
            _displayedItems = new ObservableCollection<LauncherItemViewModel>();
            _gridSlots = new ObservableCollection<GridSlotViewModel>();
            _searchResults = new ObservableCollection<SearchResultViewModel>();
            _filteredCategories = new ObservableCollection<CategoryViewModel>();
            _settings = _settingsRepository.Get();

            InitializeGridSlots();
            LoadData();
        }

        private void InitializeGridSlots()
        {
            UpdateGridSize();
            RefreshGridSlotCollection();
        }

        private void UpdateGridSize()
        {
            _gridPositioningService.UpdateGridSize(Settings.TileSize);
            GridColumns = _gridPositioningService.GridColumns;
            GridRows = _gridPositioningService.GridRows;
        }

        private void RefreshGridSlotCollection()
        {
            GridSlots.Clear();
            foreach (var slot in _gridPositioningService.CreateGridSlots())
            {
                GridSlots.Add(slot);
            }
        }

        public void RefreshGridSlots()
        {
            var oldTotalSlots = GridSlots.Count;
            UpdateGridSize();

            if (oldTotalSlots != TotalSlots)
            {
                RefreshGridSlotCollection();
                RelocateOutOfRangeItems();
                FilterItems();
            }
        }

        private void RelocateOutOfRangeItems()
        {
            if (SelectedCategory == null) return;

            var itemsOutOfRange = SelectedCategory.Items.Where(i => i.GridPosition >= TotalSlots).ToList();
            var usedSlots = _gridPositioningService.GetUsedSlots(
                SelectedCategory.Items.Where(i => i.GridPosition >= 0 && i.GridPosition < TotalSlots));

            foreach (var item in itemsOutOfRange)
            {
                var newSlot = _gridPositioningService.FindNextAvailableSlot(usedSlots, 0);
                if (newSlot >= 0 && newSlot < TotalSlots)
                {
                    item.GridPosition = newSlot;
                    usedSlots.Add(newSlot);
                    _itemRepository.Update(item.Model);
                }
            }
            _itemRepository.Save();
        }

        partial void OnSearchTextChanged(string value)
        {
            FilterItems();
            OnPropertyChanged(nameof(ShowTileView));
            OnPropertyChanged(nameof(HasSearchText));
            OnPropertyChanged(nameof(ShowSuggestions));

            // 検索テキストが変わったら選択をリセット（検索中は先頭の結果を選択）
            ResetSelection();
        }

        partial void OnSearchCategoryFilterChanged(CategoryViewModel? value)
        {
            // テキスト変更に伴う解除の場合は、呼び出し元のFilterItemsが結果を更新する
            if (_isUpdatingSearch || !HasSearchText) return;

            UpdateSearchResults();
            ResetSelection();
        }

        partial void OnSelectedCategoryChanged(CategoryViewModel? value)
        {
            if (value != null)
            {
                _itemOperationsService.AutoPositionNewItems(value, TotalSlots);
            }
            FilterItems();
        }

        private void LoadData()
        {
            Categories.Clear();

            // 既存アイテムの移行処理
            MigrateIconsToBase64();

            foreach (var category in _categoryRepository.GetAll())
            {
                var categoryVm = new CategoryViewModel(category);

                var items = _itemRepository.GetByCategory(category.Id);
                foreach (var item in items)
                {
                    categoryVm.Items.Add(new LauncherItemViewModel(item, _iconService));
                }

                Categories.Add(categoryVm);
            }

            if (Categories.Any())
            {
                SelectedCategory = Categories.First();
            }
        }

        /// <summary>
        /// 既存アイテムのアイコンをBase64形式に移行する
        /// </summary>
        private void MigrateIconsToBase64()
        {
            var allItems = _itemRepository.GetAll();
            var needsSave = false;

            foreach (var item in allItems)
            {
                // 既にBase64アイコンがある場合はスキップ
                if (!string.IsNullOrEmpty(item.IconBase64))
                {
                    continue;
                }

                // CustomIconPathからBase64に変換
                if (!string.IsNullOrEmpty(item.CustomIconPath))
                {
                    var customIcon = _iconService.LoadCustomIcon(item.CustomIconPath!);
                    if (customIcon != null)
                    {
                        item.IconBase64 = _iconService.ConvertToBase64(customIcon);
                        item.CustomIconPath = null; // パスをクリア
                        _itemRepository.Update(item);
                        needsSave = true;
                        continue;
                    }
                }

                // パスからアイコンを取得してBase64に変換
                if (!string.IsNullOrEmpty(item.Path))
                {
                    item.IconBase64 = _iconService.GetIconBase64FromPath(item.Path);
                    if (!string.IsNullOrEmpty(item.IconBase64))
                    {
                        _itemRepository.Update(item);
                        needsSave = true;
                    }
                }
            }

            if (needsSave)
            {
                _itemRepository.Save();
            }
        }

        private void FilterItems()
        {
            foreach (var slot in GridSlots)
            {
                slot.Item = null;
            }

            if (HasSearchText)
            {
                UpdateSearch();
                return;
            }

            ClearSearch();

            if (SelectedCategory == null) return;

            foreach (var itemVm in SelectedCategory.Items)
            {
                var pos = itemVm.GridPosition;
                if (pos >= 0 && pos < TotalSlots)
                {
                    GridSlots[pos].Item = itemVm;
                }
            }

            RefreshSelectionState();
        }

        // 自動で集めた候補は多いため、種類ごとに一致度の高いものだけを表示する
        private static int GetMaxResults(SearchSource source) => source switch
        {
            SearchSource.InstalledApp => 40,
            SearchSource.OpenWindow => 20,
            SearchSource.RecentFile => 10,
            _ => int.MaxValue
        };

        /// <summary>
        /// 登録しなくても検索できるものの一覧を裏で更新する
        /// </summary>
        public Task RefreshSearchCandidatesAsync()
        {
            var names = Categories.Select(x => x.Name).Concat(Categories.SelectMany(x => x.Items).Select(x => x.Name));
            return _searchCandidateProvider.RefreshAsync(Settings, names.ToList());
        }

        /// <summary>
        /// ウィンドウを表示する直前の準備をする
        /// </summary>
        public void PrepareToShow()
        {
            // 前回の検索で目的のものを開けたなら、次は入力なしの候補から始める
            if (_hasLaunchedSinceShown) SearchText = string.Empty;
            _hasLaunchedSinceShown = false;

            UpdateSearchHint();
            RefreshSuggestions();
        }

        private void UpdateSearchHint()
        {
            SearchHint = Settings.EnablePlayfulTouches ? _playfulProvider.GetGreeting(DateTime.Now) : DefaultSearchHint;
        }

        /// <summary>
        /// 次に開きそうなものを選び直す
        /// </summary>
        public void RefreshSuggestions()
        {
            _searchCandidateProvider.InvalidateWindows();
            SetSuggestions(GetSuggestions());
            if (!HasSearchText) ResetSelection();
        }

        private IReadOnlyList<LauncherItemViewModel> GetSuggestions()
        {
            if (!Settings.ShowSuggestions) return Array.Empty<LauncherItemViewModel>();

            var registered = Categories.SelectMany(x => x.Items).ToList();
            var items = registered
                .Concat(_searchCandidateProvider.GetCandidates(registered, Settings))
                .Concat(CreateCategorySets());
            return _suggestionProvider.GetSuggestions(items.ToList(), DateTime.Now);
        }

        private void SetSuggestions(IEnumerable<LauncherItemViewModel> items)
        {
            Suggestions.Clear();
            foreach (var item in items)
            {
                Suggestions.Add(new SearchResultViewModel(item, FindCategoryOf(item)));
                _ = _searchCandidateProvider.LoadIconAsync(item);
            }
            _suggestionIndex = Math.Min(_suggestionIndex, Math.Max(0, Suggestions.Count - 1));
            OnPropertyChanged(nameof(ShowSuggestions));
            UpdateSuggestionSelection();
        }

        /// <summary>
        /// 選択中の候補を更新する（タイルを選択しているときや検索中は、候補を選択しない）
        /// </summary>
        private void UpdateSuggestionSelection()
        {
            for (var i = 0; i < Suggestions.Count; i++)
            {
                Suggestions[i].IsSelected = !HasSearchText && SelectedSlotIndex < 0 && i == _suggestionIndex;
            }
        }

        /// <summary>
        /// カテゴリの中身をまとめて開く候補を作成する
        /// </summary>
        private IEnumerable<LauncherItemViewModel> CreateCategorySets()
        {
            foreach (var category in Categories.Where(x => x.Items.Count >= 2))
            {
                var item = _searchCandidateProvider.CreateItem(
                    category.Name, string.Empty, ItemType.Application, SearchSource.CategorySet);
                item.CategorySet = category;
                item.HistoryKey = $"category:{category.Id}";
                item.Detail = $"まとめて開く・{category.Items.Count}件";
                item.Description = string.Join("、", category.Items.Select(x => x.Name));
                item.SearchAliases = Array.Empty<string>();
                item.Icon = category.Items[0].Icon;
                yield return item;
            }
        }

        private void OnSearchCandidatesUpdated(object? sender, EventArgs e)
        {
            // 結果を見ている最中に並びが変わると誤って起動するため、0件のときだけすぐに反映する
            if (HasSearchText && _searchMatches.All(x => x.Item.Source == SearchSource.WebSearch))
            {
                FilterItems();
                ResetSelection();
            }

            // 表示済みの候補は動かさず、空いているところにだけ追加する
            if (Suggestions.Count < SuggestionProvider.MaxSuggestions)
            {
                var current = Suggestions.Select(x => x.Item).ToList();
                var added = GetSuggestions().Where(x => !current.Any(y =>
                    x.HistoryKey == y.HistoryKey || (x.IsOpenWindow && x.WindowHandle == y.WindowHandle)));
                SetSuggestions(current.Concat(added).Take(SuggestionProvider.MaxSuggestions).ToList());
            }
        }

        // 検索結果（一致度順）。登録済みアイテム以外はカテゴリを持たない
        private List<(LauncherItemViewModel Item, CategoryViewModel? Category)> _searchMatches = new();
        private bool _isUpdatingSearch;

        /// <summary>
        /// 登録済みアイテム、アプリ、ウィンドウ、最近使ったファイルを横断して検索し、カテゴリごとの件数と検索結果を更新する
        /// </summary>
        private void UpdateSearch()
        {
            var categories = Categories
                .SelectMany(category => category.Items.Select(item => (Item: item, Category: category)))
                .ToDictionary(x => x.Item, x => x.Category);
            var candidates = categories.Keys
                .Concat(_searchCandidateProvider.GetCandidates(categories.Keys, Settings))
                .Concat(CreateCategorySets());

            var counts = new Dictionary<SearchSource, int>();
            _searchMatches.Clear();
            foreach (var item in _searchService.Search(candidates, SearchText))
            {
                counts.TryGetValue(item.Source, out var count);
                if (count >= GetMaxResults(item.Source)) continue;

                counts[item.Source] = count + 1;
                categories.TryGetValue(item, out var category);
                _searchMatches.Add((item, category));
            }
            AddDirectMatches();

            foreach (var category in Categories)
            {
                category.HasSearchText = true;
                category.SearchMatchCount = _searchMatches.Count(x => x.Category == category);
            }

            // フィルタ済みカテゴリを更新（マッチ数が多い順）
            FilteredCategories.Clear();
            foreach (var category in Categories
                .Where(c => c.SearchMatchCount > 0)
                .OrderByDescending(c => c.SearchMatchCount))
            {
                FilteredCategories.Add(category);
            }

            // 絞り込み中のカテゴリに一致がなくなったら、全カテゴリ表示に戻す
            if (SearchCategoryFilter != null && !FilteredCategories.Contains(SearchCategoryFilter))
            {
                ClearSearchCategoryFilter();
            }

            UpdateSearchResults();
        }

        /// <summary>
        /// 入力されたURLやパスを開く候補と、Web検索を検索結果に加える
        /// </summary>
        private void AddDirectMatches()
        {
            var direct = _directInputProvider.CreateDirectItem(SearchText);
            if (direct != null && !_searchMatches.Any(x => string.Equals(x.Item.Path, direct.Path, StringComparison.OrdinalIgnoreCase)))
            {
                InsertDirectMatch(direct);
            }

            if (Settings.EnablePlayfulTouches)
            {
                var secret = _playfulProvider.CreateSecretItem(
                    SearchText, Categories.SelectMany(x => x.Items).ToList(), DateTime.Now,
                    LaunchItem, message => ShowToast(message, ToastType.Info, LongToastDurationMs));
                if (secret != null) InsertDirectMatch(secret);
            }

            // アプリの一覧を読み込む前は、見つからないと決まっていないため表示しない
            if (!Settings.ShowWebSearch || (_searchMatches.Count == 0 && !_searchCandidateProvider.IsLoaded)) return;

            var webSearch = _directInputProvider.CreateWebSearchItem(SearchText);
            if (webSearch != null) _searchMatches.Add((webSearch, null));
        }

        private void InsertDirectMatch(LauncherItemViewModel item)
        {
            // 入力と同じ名前のアイテムがあれば、そちらを優先する
            var hasSameName = _searchMatches.Any(x =>
                string.Equals(x.Item.Name, SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
            _searchMatches.Insert(hasSameName ? _searchMatches.Count : 0, (item, null));
        }

        /// <summary>
        /// 絞り込みを反映して検索結果の表示を更新する
        /// </summary>
        private void UpdateSearchResults()
        {
            var matches = _searchMatches
                .Where(x => SearchCategoryFilter == null || x.Category == SearchCategoryFilter)
                .ToList();

            DisplayedItems.Clear();
            for (var i = 0; i < matches.Count; i++)
            {
                DisplayedItems.Add(matches[i].Item);

                // 全行を作り直すと1文字ごとの反応が遅くなるため、表示済みの行は中身だけを差し替える
                var result = new SearchResultViewModel(matches[i].Item, matches[i].Category);
                if (i < SearchResults.Count) SearchResults[i] = result;
                else SearchResults.Add(result);

                _ = _searchCandidateProvider.LoadIconAsync(matches[i].Item);
            }
            while (SearchResults.Count > matches.Count)
            {
                SearchResults.RemoveAt(SearchResults.Count - 1);
            }

            // 編集などで件数が減った場合に、選択が範囲外にならないようにする
            if (SelectedSlotIndex >= DisplayedItems.Count)
            {
                ResetSelection();
            }

            OnPropertyChanged(nameof(HasNoSearchResults));
            RefreshSelectionState();
        }

        private void ClearSearch()
        {
            DisplayedItems.Clear();
            SearchResults.Clear();
            FilteredCategories.Clear();
            _searchMatches.Clear();
            ClearSearchCategoryFilter();

            foreach (var category in Categories)
            {
                category.HasSearchText = false;
                category.SearchMatchCount = 0;
            }

            OnPropertyChanged(nameof(HasNoSearchResults));
        }

        private void ClearSearchCategoryFilter()
        {
            _isUpdatingSearch = true;
            try
            {
                SearchCategoryFilter = null;
            }
            finally
            {
                _isUpdatingSearch = false;
            }
        }

        /// <summary>
        /// スロットの選択状態を再適用する
        /// </summary>
        private void RefreshSelectionState()
        {
            var currentSelection = SelectedSlotIndex;
            for (int i = 0; i < GridSlots.Count; i++)
            {
                GridSlots[i].IsSelected = (i == currentSelection);
            }
            for (int i = 0; i < SearchResults.Count; i++)
            {
                SearchResults[i].IsSelected = (i == currentSelection);
            }
        }

        [RelayCommand]
        private void LaunchItem(LauncherItemViewModel? item)
        {
            Launch(item, runAsAdmin: false);
        }

        [RelayCommand]
        private void LaunchItemAsAdmin(LauncherItemViewModel? item)
        {
            Launch(item, runAsAdmin: true);
        }

        /// <summary>
        /// 開いているウィンドウがあっても、切り替えずに新しく開く
        /// </summary>
        [RelayCommand]
        private void LaunchNewInstance(LauncherItemViewModel? item)
        {
            Launch(item, runAsAdmin: false, forceNew: true);
        }

        private void Launch(LauncherItemViewModel? item, bool runAsAdmin, bool forceNew = false)
        {
            if (item == null) return;

            if (item.Action != null)
            {
                _hasLaunchedSinceShown = true;
                item.Action();
                return;
            }

            // 切り替えると手前のウィンドウが変わるため、先に調べておく
            var contextKey = GetFrontWindowKey();

            if (item.CategorySet != null)
            {
                if (!OpenCategory(item.CategorySet, item.CategorySet.Items.Count > MaxSetItemsWithoutConfirm)) return;
            }
            else if (item.IsOpenWindow && !forceNew)
            {
                if (!_openWindowService.Activate(item.WindowHandle))
                {
                    ShowToast($"'{item.Name}' は既に閉じられています", ToastType.Warning);
                    return;
                }
            }
            else if (!_launcherService.Launch(item.Model, runAsAdmin))
            {
                _dialogService.ShowError($"'{item.Name}' の起動に失敗しました。");
                return;
            }

            // 入力をそのまま開いた場合は、次に候補として出せないため学習しない
            if (item.Source != SearchSource.DirectInput && item.Source != SearchSource.WebSearch)
            {
                if (HasSearchText) _searchHistoryService.Record(SearchText, item.HistoryKey);
                _usageHistoryService.Record(item.HistoryKey, contextKey, DateTime.Now);
            }
            _hasLaunchedSinceShown = true;
            ItemLaunched?.Invoke(this, item);

            if (item.IsRegistered)
            {
                _itemRepository.Update(item.Model);
                _itemRepository.Save();
            }

            HideAfterLaunchIfNeeded();
        }

        /// <summary>
        /// ランチャーを開く直前まで使っていたアプリを取得する（分からない場合はnull）
        /// </summary>
        private string? GetFrontWindowKey()
        {
            if (!Settings.SearchOpenWindows) return null;

            _searchCandidateProvider.InvalidateWindows();
            return _searchCandidateProvider.GetOpenWindows(Categories.SelectMany(x => x.Items))
                .FirstOrDefault(x => x.IsFrontWindow)?.HistoryKey;
        }

        /// <summary>
        /// カテゴリのアイテムをまとめて開く。既に開いているアプリとフォルダーは、二重に開かず切り替える
        /// </summary>
        /// <returns>1つ以上開いた場合はtrue</returns>
        private bool OpenCategory(CategoryViewModel category, bool confirm)
        {
            if (!category.Items.Any()) return false;

            if (confirm && !_dialogService.ShowConfirmDialog(
                    $"カテゴリ '{category.Name}' の {category.Items.Count} 個のアイテムをすべて開きますか？"))
            {
                return false;
            }

            var windows = _searchCandidateProvider.GetOpenWindows(Categories.SelectMany(x => x.Items))
                .GroupBy(x => x.HistoryKey)
                .ToDictionary(x => x.Key, x => x.OrderByDescending(y => y.LastUsedAt).First().WindowHandle);
            var folders = category.Items.Any(x => x.ItemType == ItemType.Folder)
                ? _openWindowService.GetFolderWindows()
                : new Dictionary<string, IntPtr>();

            var opened = new List<IntPtr>();
            var failed = new List<string>();
            var launchCount = 0;
            foreach (var item in category.Items.OrderBy(x => x.GridPosition).ToList())
            {
                if (windows.TryGetValue(item.HistoryKey, out var handle) ||
                    (item.ItemType == ItemType.Folder && folders.TryGetValue(item.Path.TrimEnd('\\'), out handle)))
                {
                    if (!opened.Contains(handle)) opened.Add(handle);
                }
                else if (_launcherService.Launch(item.Model))
                {
                    _itemRepository.Update(item.Model);
                    launchCount++;
                }
                else
                {
                    failed.Add(item.Name);
                }
            }

            foreach (var handle in opened)
            {
                _openWindowService.Activate(handle);
            }

            if (launchCount > 0) _itemRepository.Save();
            if (failed.Count > 0) ShowToast($"開けませんでした: {string.Join("、", failed)}", ToastType.Warning);
            if (launchCount + opened.Count == 0) return false;

            ShowToast(opened.Count > 0
                ? $"'{category.Name}' を開きました（起動 {launchCount}、切り替え {opened.Count}）"
                : $"{launchCount} 個のアイテムを起動しました");
            return true;
        }

        /// <summary>
        /// 設定が有効な場合、アイテム起動後にウィンドウを隠す
        /// </summary>
        private void HideAfterLaunchIfNeeded()
        {
            if (Settings.HideAfterLaunch)
            {
                HideWindow();
            }
        }

        /// <summary>
        /// 検索で見つけたアプリやファイルを、選択中のカテゴリに登録する
        /// </summary>
        [RelayCommand]
        private void RegisterCandidate(LauncherItemViewModel? app)
        {
            if (app == null || !app.CanRegister || SelectedCategory == null) return;

            _itemOperationsService.RegisterCandidate(app, SelectedCategory);
            _itemOperationsService.AutoPositionNewItems(SelectedCategory, TotalSlots);
            FilterItems();
            ShowToast($"'{app.Name}' を '{SelectedCategory.Name}' に登録しました");
        }

        [RelayCommand]
        private void ToggleFavorite(LauncherItemViewModel? item)
        {
            if (item == null) return;

            item.Model.IsFavorite = !item.Model.IsFavorite;
            _itemRepository.Update(item.Model);
            _itemRepository.Save();

            OnPropertyChanged(nameof(DisplayedItems));
            ShowToast(item.Model.IsFavorite ? $"'{item.Name}' をお気に入りに追加しました" : $"'{item.Name}' をお気に入りから外しました");
        }

        [RelayCommand]
        private void LaunchAllInCategory()
        {
            if (SelectedCategory != null && OpenCategory(SelectedCategory, confirm: true))
            {
                HideAfterLaunchIfNeeded();
            }
        }

        [RelayCommand]
        private void OpenFileLocation(LauncherItemViewModel? item)
        {
            if (item == null) return;

            if (!_launcherService.OpenFileLocation(item.Model))
            {
                _dialogService.ShowError("ファイルの場所を開けませんでした。");
            }
        }

        [RelayCommand]
        private void AddItem()
        {
            if (SelectedCategory == null)
            {
                _dialogService.ShowError("カテゴリを選択してください。");
                return;
            }

            var path = _dialogService.ShowFileOrFolderDialog();
            if (string.IsNullOrEmpty(path)) return;

            AddItemFromPath(path!);
        }

        [RelayCommand]
        private void AddUrl()
        {
            if (SelectedCategory == null)
            {
                _dialogService.ShowError("カテゴリを選択してください。");
                return;
            }

            var input = _dialogService.ShowInputDialog("URLを入力してください", "URL追加", "https://");
            if (string.IsNullOrWhiteSpace(input))
            {
                return;
            }

            if (!UrlHelper.TryNormalizeHttpUrl(input, out var normalizedUrl))
            {
                _dialogService.ShowError("有効なURLを入力してください。");
                return;
            }

            AddItemFromPath(normalizedUrl);
        }

        public void AddItemFromPath(string path)
        {
            if (SelectedCategory == null) return;

            var itemVm = _itemOperationsService.AddItem(path, SelectedCategory);
            if (itemVm != null)
            {
                _itemOperationsService.AutoPositionNewItems(SelectedCategory, TotalSlots);
                FilterItems();
                ShowToast($"'{itemVm.Name}' を追加しました");
            }
        }

        [RelayCommand]
        private void DeleteItem(LauncherItemViewModel? item)
        {
            if (item == null) return;

            // 検索結果には選択中以外のカテゴリのアイテムも含まれる
            var category = FindCategoryOf(item);
            if (category == null) return;

            var itemName = item.Name;
            if (!_dialogService.ShowConfirmDialog($"'{itemName}' を削除しますか？"))
            {
                return;
            }

            _itemOperationsService.DeleteItem(item, category);
            FilterItems();
            SetSuggestions(GetSuggestions());
            ShowToast($"'{itemName}' を削除しました");
        }

        public void MoveItemToSlot(LauncherItemViewModel item, int targetSlot)
        {
            if (SelectedCategory == null) return;

            _itemOperationsService.MoveItemToSlot(item, targetSlot, SelectedCategory, TotalSlots);
            FilterItems();
        }

        public void AddItemToSlot(string path, int targetSlot)
        {
            if (SelectedCategory == null) return;

            var itemVm = _itemOperationsService.AddItemToSlot(path, SelectedCategory, targetSlot, TotalSlots);
            if (itemVm != null)
            {
                FilterItems();
            }
        }

        public void AddItemsToSlot(string[] paths, int startSlot)
        {
            if (SelectedCategory == null || paths == null || paths.Length == 0) return;

            var usedSlots = _gridPositioningService.GetUsedSlots(SelectedCategory.Items);
            var currentSlot = startSlot;

            foreach (var path in paths)
            {
                while (usedSlots.Contains(currentSlot) && currentSlot < TotalSlots)
                {
                    currentSlot++;
                }

                if (currentSlot >= TotalSlots) break;

                var itemVm = _itemOperationsService.AddItemToSlot(path, SelectedCategory, currentSlot, TotalSlots);
                if (itemVm != null)
                {
                    usedSlots.Add(currentSlot);
                }
                currentSlot++;
            }

            FilterItems();
        }

        [RelayCommand]
        private void ArrangeItems()
        {
            if (SelectedCategory == null) return;

            _itemOperationsService.ArrangeItems(SelectedCategory, TotalSlots);
            FilterItems();
        }

        private CategoryViewModel? FindCategoryOf(LauncherItemViewModel item)
        {
            return Categories.FirstOrDefault(c => c.Items.Contains(item));
        }

        /// <summary>
        /// 検索結果をカテゴリで絞り込む（同じカテゴリを再度選ぶと解除）
        /// </summary>
        [RelayCommand]
        private void ToggleSearchCategory(CategoryViewModel? category)
        {
            SearchCategoryFilter = SearchCategoryFilter == category ? null : category;
        }

        [RelayCommand]
        private void AddCategory()
        {
            var editWindow = new Views.Windows.CategoryEditWindow();
            editWindow.Owner = Application.Current.MainWindow;

            if (editWindow.ShowDialog() == true && editWindow.ResultCategory != null)
            {
                var category = editWindow.ResultCategory;
                _categoryRepository.Add(category);
                _categoryRepository.Save();

                var categoryVm = new CategoryViewModel(category);
                Categories.Add(categoryVm);
                SelectedCategory = categoryVm;
                ShowToast($"カテゴリ '{category.Name}' を追加しました");
            }
        }

        [RelayCommand]
        private void EditCategory(CategoryViewModel? categoryVm)
        {
            if (categoryVm == null) return;

            var editWindow = new Views.Windows.CategoryEditWindow(categoryVm.Model);
            editWindow.Owner = Application.Current.MainWindow;

            if (editWindow.ShowDialog() == true && editWindow.ResultCategory != null)
            {
                var updatedCategory = editWindow.ResultCategory;
                _categoryRepository.Update(updatedCategory);
                _categoryRepository.Save();

                categoryVm.UpdateModel(updatedCategory);
                ShowToast($"カテゴリ '{updatedCategory.Name}' を更新しました");
            }
        }

        [RelayCommand]
        private void DeleteCategory(CategoryViewModel? category)
        {
            if (category == null) return;

            var categoryName = category.Name;
            if (!_dialogService.ShowConfirmDialog($"カテゴリ '{categoryName}' を削除しますか？\n含まれるアイテムも削除されます。"))
            {
                return;
            }

            var wasSelected = SelectedCategory == category;
            _categoryOperationsService.DeleteCategory(category, Categories);

            if (wasSelected)
            {
                SelectedCategory = Categories.FirstOrDefault();
            }
            SetSuggestions(GetSuggestions());
            ShowToast($"カテゴリ '{categoryName}' を削除しました");
        }

        /// <summary>
        /// ウィンドウを常に最前面に表示するかを変更し、次回の起動でも引き継ぐ
        /// </summary>
        public void SetStayOnTop(bool stayOnTop)
        {
            Settings.StayOnTop = stayOnTop;
            _settingsRepository.Save(Settings);
        }

        [RelayCommand]
        private void ShowSettings()
        {
            var settingsWindow = new Views.Windows.SettingsWindow();
            settingsWindow.Owner = Application.Current.MainWindow;

            if (settingsWindow.ShowDialog() == true && settingsWindow.ResultSettings != null)
            {
                Settings = settingsWindow.ResultSettings;
                RefreshGridSlots();
                RefreshSuggestions();
                UpdateSearchHint();
                SettingsChanged?.Invoke(this, Settings);
                ShowToast("設定を保存しました");
            }
        }

        [RelayCommand]
        private void EditItem(LauncherItemViewModel? item)
        {
            if (item == null) return;

            // 検索結果には選択中以外のカテゴリのアイテムも含まれる
            var category = FindCategoryOf(item);
            if (category == null) return;

            var editWindow = new Views.Windows.ItemEditWindow(item.Model);
            editWindow.Owner = Application.Current.MainWindow;

            if (editWindow.ShowDialog() == true && editWindow.ResultItem != null)
            {
                var resultItem = editWindow.ResultItem;
                resultItem.CategoryId = category.Id;

                _itemRepository.Update(resultItem);
                _itemRepository.Save();

                item.UpdateModel(resultItem);
                FilterItems();
                SetSuggestions(GetSuggestions());
                ShowToast($"'{item.Name}' を更新しました");
            }
        }

        [RelayCommand]
        private void ToggleWindow()
        {
            IsWindowVisible = !IsWindowVisible;
        }

        public void ShowWindow()
        {
            IsWindowVisible = true;
        }

        public void HideWindow()
        {
            IsWindowVisible = false;
            SearchText = string.Empty;
            RequestHideWindow?.Invoke(this, EventArgs.Empty);
        }

        public void HandleFileDrop(string[] files)
        {
            foreach (var file in files)
            {
                AddItemFromPath(file);
            }
        }

        /// <summary>
        /// カテゴリの順序を変更する
        /// </summary>
        public void MoveCategory(CategoryViewModel sourceCategory, int targetIndex)
        {
            _categoryOperationsService.MoveCategory(sourceCategory, targetIndex, Categories);
        }

        /// <summary>
        /// アイテムを別のカテゴリに移動する
        /// </summary>
        public void MoveItemToCategory(LauncherItemViewModel item, CategoryViewModel targetCategory)
        {
            var sourceCategory = FindCategoryOf(item);

            _categoryOperationsService.MoveItemToCategory(item, targetCategory, Categories);

            // 移動後に自動配置と再フィルタ
            if (SelectedCategory == sourceCategory || SelectedCategory == targetCategory)
            {
                if (SelectedCategory != null)
                {
                    _itemOperationsService.AutoPositionNewItems(SelectedCategory, TotalSlots);
                }
                FilterItems();
            }
        }

        /// <summary>
        /// 設定が変更されたときに発火するイベント
        /// </summary>
        public event EventHandler<AppSettings>? SettingsChanged;

        /// <summary>
        /// トースト通知を表示する
        /// </summary>
        public void ShowToast(string message, ToastType type = ToastType.Success, int durationMs = 3000)
        {
            var toast = new ToastViewModel(message, type, durationMs);
            toast.CloseRequested += (s, e) =>
            {
                if (s is ToastViewModel t)
                {
                    Toasts.Remove(t);
                }
            };
            Toasts.Add(toast);
        }

        /// <summary>
        /// 次のカテゴリに切り替える（検索中は絞り込みを切り替える）
        /// </summary>
        public void SelectNextCategory()
        {
            MoveCategorySelection(1);
        }

        /// <summary>
        /// 前のカテゴリに切り替える（検索中は絞り込みを切り替える）
        /// </summary>
        public void SelectPreviousCategory()
        {
            MoveCategorySelection(-1);
        }

        private void MoveCategorySelection(int delta)
        {
            if (HasSearchText)
            {
                // 「すべて」(null) → 各カテゴリ → 「すべて」の順に循環する
                var filters = new List<CategoryViewModel?> { null };
                filters.AddRange(FilteredCategories);
                var filterIndex = filters.IndexOf(SearchCategoryFilter);
                SearchCategoryFilter = filters[(filterIndex + delta + filters.Count) % filters.Count];
                return;
            }

            if (Categories.Count == 0) return;

            var currentIndex = SelectedCategory != null ? Categories.IndexOf(SelectedCategory) : 0;
            SelectedCategory = Categories[(currentIndex + delta + Categories.Count) % Categories.Count];
            SelectedSlotIndex = -1;
        }

        /// <summary>
        /// 矢印キーでスロットを移動する
        /// </summary>
        public void NavigateSlot(int deltaX, int deltaY)
        {
            if (SelectedCategory == null) return;

            // 検索中は検索結果内を移動
            if (!string.IsNullOrWhiteSpace(SearchText))
            {
                MoveSearchSelection(deltaY);
                return;
            }

            // タイル表示モードの場合
            // 候補を選択している場合は左右で候補内を移動し、下でタイルに移る
            if (SelectedSlotIndex < 0 && ShowSuggestions && deltaY <= 0)
            {
                _suggestionIndex = Math.Max(0, Math.Min(Suggestions.Count - 1, _suggestionIndex + deltaX));
                UpdateSuggestionSelection();
                return;
            }

            // 初期選択
            if (SelectedSlotIndex < 0)
            {
                // 最初のアイテムがあるスロットを選択
                var firstItem = SelectedCategory.Items.OrderBy(i => i.GridPosition).FirstOrDefault(i => i.GridPosition >= 0);
                SelectedSlotIndex = firstItem?.GridPosition ?? 0;
                return;
            }

            // 現在の行と列を計算
            var currentRow = SelectedSlotIndex / GridColumns;
            var currentCol = SelectedSlotIndex % GridColumns;

            // 一番上の行から上に移動したら、候補に戻る
            if (currentRow == 0 && deltaY < 0 && ShowSuggestions)
            {
                SelectedSlotIndex = -1;
                return;
            }

            // 新しい位置を計算
            var newCol = Math.Max(0, Math.Min(GridColumns - 1, currentCol + deltaX));
            var newRow = Math.Max(0, Math.Min(GridRows - 1, currentRow + deltaY));
            var newIndex = newRow * GridColumns + newCol;

            if (newIndex >= 0 && newIndex < TotalSlots)
            {
                SelectedSlotIndex = newIndex;
            }
        }

        private void MoveSearchSelection(int delta)
        {
            if (DisplayedItems.Count == 0) return;

            IsAutoSelected = false;
            SelectedSlotIndex = Math.Max(0, Math.Min(DisplayedItems.Count - 1, SelectedSlotIndex + delta));
        }

        /// <summary>
        /// 選択中のアイテムを取得する
        /// </summary>
        public LauncherItemViewModel? GetSelectedItem()
        {
            if (SelectedSlotIndex < 0)
            {
                return ShowSuggestions && _suggestionIndex < Suggestions.Count ? Suggestions[_suggestionIndex].Item : null;
            }

            // 検索中は検索結果から取得
            if (HasSearchText)
            {
                return SelectedSlotIndex < DisplayedItems.Count ? DisplayedItems[SelectedSlotIndex] : null;
            }

            // タイル表示はグリッドスロットから取得
            if (SelectedSlotIndex < GridSlots.Count)
            {
                return GridSlots[SelectedSlotIndex].Item;
            }
            return null;
        }

        /// <summary>
        /// 選択中のアイテムを起動する
        /// </summary>
        public void LaunchSelectedItem()
        {
            var item = GetSelectedItem();
            if (item != null)
            {
                LaunchItemCommand.Execute(item);
            }
        }

        /// <summary>
        /// 選択をリセットする（検索中は先頭の結果を選択する）
        /// </summary>
        public void ResetSelection()
        {
            IsAutoSelected = HasSearchText && DisplayedItems.Count > 0;
            _suggestionIndex = 0;
            SelectedSlotIndex = IsAutoSelected ? 0 : -1;
            UpdateSuggestionSelection();
        }
    }
}
