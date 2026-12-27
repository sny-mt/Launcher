using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopLauncher.Infrastructure.DependencyInjection;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Icons;
using DesktopLauncher.Interfaces.Services.Data;
using DesktopLauncher.Interfaces.Services.Operations;
using DesktopLauncher.Interfaces.Services.Ui;
using DesktopLauncher.Interfaces.Services.Shell;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Models;
using DesktopLauncher.ViewModels;
using DesktopLauncher.Views.Effects;

namespace DesktopLauncher.Views
{
    /// <summary>
    /// MainWindow.xaml の相互作用ロジック
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly IHotkeyService _hotkeyService;
        private readonly ITrayIconService _trayIconService;
        private readonly IItemTypeDetectionService _itemTypeDetectionService;
        private readonly DragDropHelper _dragDropHelper;
        private bool _isEnterHeld;
        private readonly DispatcherTimer _suggestionTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

        public MainWindow()
        {
            InitializeComponent();

            _viewModel = ServiceLocator.GetService<MainViewModel>();
            _viewModel.SettingsChanged += OnSettingsChanged;
            _viewModel.RequestHideWindow += OnRequestHideWindow;
            _viewModel.ItemLaunched += OnItemLaunched;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            DataContext = _viewModel;

            _hotkeyService = ServiceLocator.GetService<IHotkeyService>();
            _hotkeyService.HotkeyPressed += OnHotkeyPressed;

            _trayIconService = ServiceLocator.GetService<ITrayIconService>();
            _trayIconService.ShowRequested += OnTrayShowRequested;
            _trayIconService.ExitRequested += OnTrayExitRequested;

            _itemTypeDetectionService = ServiceLocator.GetService<IItemTypeDetectionService>();
            _dragDropHelper = new DragDropHelper();
            _suggestionTimer.Tick += OnSuggestionTimerTick;

            // アプリにホットキーサービスを登録
            ((App)Application.Current).SetHotkeyService(_hotkeyService);

            Topmost = _viewModel.Settings.StayOnTop;
            UpdateTopmostButton();

            // 検索ボックスにフォーカス
            Loaded += (s, e) => SearchBox.Focus();
        }

        /// <summary>
        /// 常駐を開始する
        /// </summary>
        /// <param name="startHidden">ウィンドウを表示せずトレイに格納した状態で開始するか</param>
        public void Start(bool startHidden)
        {
            _trayIconService.Show();
            _ = _viewModel.RefreshSearchCandidatesAsync();

            if (!startHidden)
            {
                ShowWindow();
            }

            // ホットキーを登録（ウィンドウが非表示でもハンドルは作成される）
            var settings = _viewModel.Settings;
            if (!_hotkeyService.Register(settings.HotkeyModifiers, settings.HotkeyKey))
            {
                // ホットキーで呼び出せないため、必ずウィンドウを表示しておく
                ShowWindow();
                MessageBox.Show(
                    "ホットキーの登録に失敗しました。\n他のアプリケーションで使用されている可能性があります。",
                    "警告",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void OnHotkeyPressed(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                // ダイアログ表示中は隠さず、ダイアログを前面に出す（ShowWindow側で処理）
                if (IsVisible && IsActive && WindowState != WindowState.Minimized)
                {
                    HideWindow();
                }
                else
                {
                    ShowWindow();
                }
            });
        }

        private void OnRequestHideWindow(object? sender, EventArgs e)
        {
            Dispatcher.Invoke(() => HideWindow());
        }

        private void OnItemLaunched(object? sender, LauncherItemViewModel item)
        {
            Cat.Cheer();

            // 開いた後に隠す設定では見えないため、隠すのを待たせてまで再生しない
            if (!_viewModel.Settings.EnablePlayfulTouches || _viewModel.Settings.HideAfterLaunch || !IsVisible) return;

            var button = _viewModel.HasSearchText
                ? FindButton(SearchResultsList, item)
                : FindButton(SuggestionsList, item) ?? FindButton(GridSlotsControl, item);
            var icon = button == null ? null : FindDescendant<Image>(button, _ => true);
            if (icon != null)
            {
                LaunchEffect.Play(EffectLayer, icon, (Brush)FindResource("AccentBrush"));
            }
        }

        private static Button? FindButton(DependencyObject parent, LauncherItemViewModel item)
        {
            return FindDescendant<Button>(parent, x => x.CommandParameter == item);
        }

        private static T? FindDescendant<T>(DependencyObject parent, Func<T, bool> predicate) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                var result = child is T match && predicate(match) ? match : FindDescendant(child, predicate);
                if (result != null) return result;
            }
            return null;
        }

        private void OnTrayShowRequested(object? sender, EventArgs e)
        {
            ShowWindow();
        }

        private void OnTrayExitRequested(object? sender, EventArgs e)
        {
            ((App)Application.Current).ExitApplication();
        }

        /// <summary>
        /// ウィンドウを表示して前面に出す
        /// </summary>
        public void ShowWindow()
        {
            // ダイアログ表示中はメインウィンドウを操作できないため、ダイアログを前面に出す
            if (ComponentDispatcher.IsThreadModal)
            {
                OwnedWindows.Cast<Window>().LastOrDefault(w => w.IsVisible)?.Activate();
                return;
            }

            // 手前のウィンドウが分かるように、ランチャーを前面に出す前に候補を選ぶ
            _viewModel.PrepareToShow();

            Show();
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }
            Activate();
            SearchBox.Focus();
            SearchBox.SelectAll();
            Cat.Greet(DateTime.Now);
        }

        private void HideWindow()
        {
            Hide();
            _viewModel.SearchText = string.Empty;
        }

        /// <summary>
        /// 入力された文字を検索語に反映する。
        /// 通常のBindingは日本語入力の変換が確定するまで反映されず、打っている間に結果が出ないため、直接反映する
        /// </summary>
        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _viewModel.SearchText = SearchBox.Text;
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            // 変換中の文字を消さないように、違うときだけ書き換える
            if (e.PropertyName == nameof(MainViewModel.SearchText) && SearchBox.Text != _viewModel.SearchText)
            {
                SearchBox.Text = _viewModel.SearchText;
            }

            if (e.PropertyName == nameof(MainViewModel.SearchText) ||
                e.PropertyName == nameof(MainViewModel.SelectedSlotIndex))
            {
                ScrollToSelectedSearchResult();
            }
        }

        private void ScrollToSelectedSearchResult()
        {
            if (!_viewModel.HasSearchText || _viewModel.SelectedSlotIndex < 0) return;

            // 結果の差し替え直後は行が未生成のため、レイアウト後に実行する
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                var index = _viewModel.SelectedSlotIndex;
                if (index >= 0 && index < _viewModel.SearchResults.Count)
                {
                    SearchResultsList.ScrollIntoView(_viewModel.SearchResults[index]);
                }
            }));
        }

        private void Window_Drop(object sender, DragEventArgs e)
        {
            var files = DragDropHelper.GetDroppedFiles(e);
            if (files != null && files.Any())
            {
                _viewModel.HandleFileDrop(files);
                return;
            }

            var text = DragDropHelper.GetDroppedText(e);
            if (!string.IsNullOrEmpty(text) && _itemTypeDetectionService.IsUrl(text!))
            {
                _viewModel.AddItemFromPath(text!);
            }
        }

        private void Window_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = DragDropHelper.GetDragEffects(e, _itemTypeDetectionService.IsUrl);
            e.Handled = true;
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            // 切り替えた先でキーを離すと通知が届かず、IsRepeatでは次のEnterも押し続けと判定されるため、自前で管理する
            _isEnterHeld = false;

            // 表示したまま他のアプリに移った場合は、移った先に合わせて候補を選び直しておく。
            // 戻ってきたときに選び直すと、クリックする瞬間に候補が入れ替わってしまう
            _suggestionTimer.Stop();
            _suggestionTimer.Start();
        }

        private void OnSuggestionTimerTick(object? sender, EventArgs e)
        {
            _suggestionTimer.Stop();
            if (IsVisible && !IsActive)
            {
                _viewModel.RefreshSuggestions();
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var hasSearchText = !string.IsNullOrEmpty(_viewModel.SearchText);
            // 検索直後に自動選択された先頭の結果は、利用者による選択とは区別する
            var hasUserSelection = _viewModel.SelectedSlotIndex >= 0 && !_viewModel.IsAutoSelected;

            if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control)
            {
                // Ctrl+E: 検索ボックスにフォーカス
                _viewModel.ResetSelection();
                SearchBox.Focus();
                SearchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                // 検索結果を選択中の場合は先頭の結果に戻す
                if (hasSearchText && hasUserSelection)
                {
                    _viewModel.ResetSelection();
                    SearchBox.Focus();
                    e.Handled = true;
                }
                else
                {
                    HideWindow();
                    e.Handled = true;
                }
            }
            else if (e.Key == Key.Tab)
            {
                // Tab: 次のカテゴリ、Shift+Tab: 前のカテゴリ（検索中は結果の絞り込み）
                if (Keyboard.Modifiers == ModifierKeys.Shift)
                {
                    _viewModel.SelectPreviousCategory();
                }
                else
                {
                    _viewModel.SelectNextCategory();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Left && !hasSearchText)
            {
                _viewModel.NavigateSlot(-1, 0);
                e.Handled = true;
            }
            else if (e.Key == Key.Right && !hasSearchText)
            {
                _viewModel.NavigateSlot(1, 0);
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                _viewModel.NavigateSlot(0, -1);
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                _viewModel.NavigateSlot(0, 1);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && _isEnterHeld)
            {
                // 押し続けたときに、何度も起動しないようにする
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                _isEnterHeld = true;

                // 選択中のアイテムを起動（検索中は先頭の結果が自動選択されている）
                var selectedItem = _viewModel.GetSelectedItem();
                if (selectedItem != null)
                {
                    // Ctrl+Enter: ウィンドウが開いていても新しく開く
                    if (Keyboard.Modifiers == ModifierKeys.Control)
                    {
                        _viewModel.LaunchNewInstanceCommand.Execute(selectedItem);
                    }
                    else
                    {
                        _viewModel.LaunchItemCommand.Execute(selectedItem);
                    }
                    e.Handled = true;
                }
            }
        }

        private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) _isEnterHeld = false;
        }

        private void OnSettingsChanged(object? sender, AppSettings settings)
        {
            var app = (App)Application.Current;

            // ホットキーを再登録
            _hotkeyService.Unregister();
            if (!_hotkeyService.Register(settings.HotkeyModifiers, settings.HotkeyKey))
            {
                MessageBox.Show(
                    "ホットキーの登録に失敗しました。\n他のアプリケーションで使用されている可能性があります。",
                    "警告",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            // テーマを適用
            if (settings.Theme == Models.Enums.Theme.Custom)
            {
                var themeService = Infrastructure.DependencyInjection.ServiceLocator.GetService<Interfaces.Services.Ui.IThemeService>();
                themeService.ApplyCustomTheme(settings.CustomBaseColor, settings.CustomTextColor, settings.CustomAccentColor);
            }
            else
            {
                app.ApplyTheme(settings.Theme);
                app.ApplyThemeColor(settings.ThemeColor);
            }
            app.ApplyWindowOpacity(settings.WindowOpacity);

            // スタートアップ登録
            app.SetStartWithWindows(settings.StartWithWindows);
        }

        private void CategoryScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // マウスホイールで横スクロール
            if (sender is ScrollViewer scrollViewer)
            {
                scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - e.Delta);
                e.Handled = true;
            }
        }

        private void TopmostButton_Click(object sender, RoutedEventArgs e)
        {
            Topmost = !Topmost;
            UpdateTopmostButton();
            _viewModel.SetStayOnTop(Topmost);
        }

        private void UpdateTopmostButton()
        {
            TopmostButton.ToolTip = Topmost ? "前面固定 (ON)" : "前面固定 (OFF)";
            TopmostButton.Opacity = Topmost ? 1.0 : 0.5;
        }

        private void Border_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            // 操作可能な要素をクリックした場合はドラッグしない
            var source = e.OriginalSource as DependencyObject;
            while (source != null)
            {
                if (source is System.Windows.Controls.Primitives.ButtonBase ||
                    source is TextBox ||
                    source is System.Windows.Controls.Primitives.Thumb ||
                    source is TabItem)
                {
                    return;
                }

                // Run等のTextElementはVisualではないため、LogicalTreeを使用
                if (source is Visual)
                {
                    source = VisualTreeHelper.GetParent(source);
                }
                else
                {
                    source = LogicalTreeHelper.GetParent(source);
                }
            }

            if (e.ClickCount == 1)
            {
                DragMove();
            }
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            // 終了はトレイアイコンから行う
            HideWindow();
        }


        #region タイルのドラッグ&ドロップ

        private void TileButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragDropHelper.HandleTileMouseDown(sender, e);
        }

        private void TileButton_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            _dragDropHelper.HandleTileMouseMove(sender, e);
        }

        private void TileButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _dragDropHelper.HandleTileMouseUp();
        }

        private void GridSlot_DragOver(object sender, DragEventArgs e)
        {
            var effects = DragDropHelper.GetDragEffects(e, _itemTypeDetectionService.IsUrl);
            e.Effects = effects;

            if (effects != DragDropEffects.None)
            {
                DragDropHelper.HighlightSlot(sender as Border, true, this);
            }
            e.Handled = true;
        }

        private void GridSlot_DragLeave(object sender, DragEventArgs e)
        {
            DragDropHelper.HighlightSlot(sender as Border, false, this);
        }

        private void GridSlot_Drop(object sender, DragEventArgs e)
        {
            DragDropHelper.HighlightSlot(sender as Border, false, this);

            var targetBorder = sender as Border;
            var slotIndex = targetBorder?.Tag as int? ?? -1;
            if (slotIndex < 0) return;

            // 内部アイテム移動
            var draggedItem = DragDropHelper.GetDroppedItem(e);
            if (draggedItem != null)
            {
                _viewModel.MoveItemToSlot(draggedItem, slotIndex);
                e.Handled = true;
                return;
            }

            // 外部ファイルドロップ
            var files = DragDropHelper.GetDroppedFiles(e);
            if (files != null && files.Any())
            {
                _viewModel.AddItemsToSlot(files, slotIndex);
                e.Handled = true;
                return;
            }

            // URLドロップ
            var text = DragDropHelper.GetDroppedText(e);
            if (!string.IsNullOrEmpty(text) && _itemTypeDetectionService.IsUrl(text!))
            {
                _viewModel.AddItemToSlot(text!, slotIndex);
                e.Handled = true;
            }
        }

        #endregion

        #region タブ（カテゴリ）のドラッグ&ドロップ

        private void TabItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _dragDropHelper.HandleTabMouseDown(sender, e);
        }

        private void TabItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (sender is TabItem tabItem && tabItem.DataContext is CategoryViewModel category)
            {
                _viewModel.EditCategoryCommand.Execute(category);
                e.Handled = true;
            }
        }

        private void TabItem_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            _dragDropHelper.HandleTabMouseMove(sender, e);
        }

        private void TabItem_DragOver(object sender, DragEventArgs e)
        {
            // カテゴリの並べ替えまたはアイテムの移動
            if (e.Data.GetDataPresent("Category") || e.Data.GetDataPresent("LauncherItem"))
            {
                e.Effects = DragDropEffects.Move;
                DragDropHelper.HighlightTabItem(sender as TabItem, true, this);
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void TabItem_DragLeave(object sender, DragEventArgs e)
        {
            DragDropHelper.HighlightTabItem(sender as TabItem, false, this);
        }

        private void TabItem_Drop(object sender, DragEventArgs e)
        {
            DragDropHelper.HighlightTabItem(sender as TabItem, false, this);

            var targetTabItem = sender as TabItem;
            var targetCategory = targetTabItem?.DataContext as CategoryViewModel;
            if (targetCategory == null) return;

            // カテゴリの並べ替え
            var draggedCategory = DragDropHelper.GetDroppedCategory(e);
            if (draggedCategory != null && draggedCategory != targetCategory)
            {
                var targetIndex = _viewModel.Categories.IndexOf(targetCategory);
                _viewModel.MoveCategory(draggedCategory, targetIndex);
                e.Handled = true;
                return;
            }

            // アイテムを別カテゴリに移動
            var draggedItem = DragDropHelper.GetDroppedItem(e);
            if (draggedItem != null)
            {
                _viewModel.MoveItemToCategory(draggedItem, targetCategory);
                e.Handled = true;
            }
        }

        #endregion

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);

            // 最小化ボタンなどにフォーカスが残っていても、すぐに入力できるようにする
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                // すぐに別のアプリへ移った場合に、前面を奪い返さないようにする
                if (IsActive) SearchBox.Focus();
            }));

            // 他のアプリを使っている間に変わったウィンドウやファイルを反映する
            _ = _viewModel.RefreshSearchCandidatesAsync();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);

            // Alt+F4などで閉じられた場合も、終了せずに隠す
            if (!((App)Application.Current).IsExiting)
            {
                e.Cancel = true;
                // Closing中はHideを呼べないため、処理が終わってから隠す
                Dispatcher.BeginInvoke(new Action(HideWindow));
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            _viewModel.SettingsChanged -= OnSettingsChanged;
            _viewModel.RequestHideWindow -= OnRequestHideWindow;
            _viewModel.ItemLaunched -= OnItemLaunched;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _suggestionTimer.Stop();
            _hotkeyService.HotkeyPressed -= OnHotkeyPressed;
            _trayIconService.ShowRequested -= OnTrayShowRequested;
            _trayIconService.ExitRequested -= OnTrayExitRequested;
            _trayIconService.Dispose();
            base.OnClosed(e);
        }
    }
}
