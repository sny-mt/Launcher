using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using DesktopLauncher.Infrastructure.DependencyInjection;
using DesktopLauncher.Interfaces.Services.Icons;
using DesktopLauncher.Interfaces.Services.Data;
using DesktopLauncher.Interfaces.Services.Operations;
using DesktopLauncher.Interfaces.Services.Ui;
using DesktopLauncher.Interfaces.Services.Shell;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Models.Enums;
using DesktopLauncher.Services.Shell;

namespace DesktopLauncher
{
    /// <summary>
    /// App.xaml の相互作用ロジック
    /// </summary>
    public partial class App : Application
    {
        private const string MutexName = "DesktopLauncher_SingleInstance_Mutex";
        private const string ShowEventName = "DesktopLauncher_SingleInstance_ShowEvent";
        private const int ASFW_ANY = -1;

        private static Mutex? _mutex;
        private EventWaitHandle? _showEvent;
        private RegisteredWaitHandle? _showEventRegistration;

        private IHotkeyService? _hotkeyService;
        private IThemeService? _themeService;
        private IStartupService? _startupService;

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int dwProcessId);

        /// <summary>
        /// アプリ終了処理中かどうか（ウィンドウを閉じる操作と区別するために使用）
        /// </summary>
        public bool IsExiting { get; private set; }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            var isAutoStart = e.Args.Contains(StartupService.AutoStartArgument);

            // シングルインスタンスチェック
            _mutex = new Mutex(true, MutexName, out bool createdNew);

            if (!createdNew)
            {
                // 既に起動中のインスタンスがある場合
                // 既存のインスタンスにウィンドウの表示を依頼して終了
                _mutex.Dispose();
                _mutex = null;
                if (!isAutoStart)
                {
                    RequestShowExistingInstance();
                }
                Shutdown();
                return;
            }

            // DIコンテナを初期化
            ServiceLocator.Initialize();

            // サービスを取得
            _themeService = ServiceLocator.GetService<IThemeService>();
            _startupService = ServiceLocator.GetService<IStartupService>();
            _startupService.UpgradeRegistration();

            // 保存されているテーマを適用
            var settingsRepository = ServiceLocator.GetService<Interfaces.Repositories.ISettingsRepository>();
            var settings = settingsRepository.Get();
            if (settings.Theme == Models.Enums.Theme.Custom)
            {
                _themeService.ApplyCustomTheme(settings.CustomBaseColor, settings.CustomTextColor, settings.CustomAccentColor);
            }
            else
            {
                ApplyTheme(settings.Theme);
                ApplyThemeColor(settings.ThemeColor);
            }
            ApplyWindowOpacity(settings.WindowOpacity);

            var mainWindow = new Views.MainWindow();
            MainWindow = mainWindow;
            // 手動で起動した場合は、設定にかかわらずウィンドウを表示する
            mainWindow.Start(startHidden: isAutoStart && settings.StartMinimized);

            ListenForShowRequests(mainWindow);
        }

        private void Application_SessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            IsExiting = true;
        }

        /// <summary>
        /// アプリを終了する
        /// </summary>
        public void ExitApplication()
        {
            IsExiting = true;
            Shutdown();
        }

        private void Application_Exit(object sender, ExitEventArgs e)
        {
            // ホットキーサービスを破棄
            _hotkeyService?.Dispose();

            _showEventRegistration?.Unregister(null);
            _showEvent?.Dispose();

            // Mutexを解放
            if (_mutex != null)
            {
                _mutex.ReleaseMutex();
                _mutex.Dispose();
                _mutex = null;
            }
        }

        /// <summary>
        /// 後から起動されたインスタンスからの表示要求を待ち受ける
        /// </summary>
        private void ListenForShowRequests(Views.MainWindow mainWindow)
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _showEventRegistration = ThreadPool.RegisterWaitForSingleObject(
                _showEvent,
                (state, timedOut) => Dispatcher.BeginInvoke(new Action(mainWindow.ShowWindow)),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }

        private static void RequestShowExistingInstance()
        {
            if (EventWaitHandle.TryOpenExisting(ShowEventName, out var showEvent))
            {
                // 既存のインスタンスが前面に出られるように許可する
                AllowSetForegroundWindow(ASFW_ANY);
                showEvent.Set();
                showEvent.Dispose();
            }
        }

        public void SetHotkeyService(IHotkeyService hotkeyService)
        {
            _hotkeyService = hotkeyService;
        }

        public void ApplyTheme(Theme theme)
        {
            _themeService?.ApplyTheme(theme);
        }

        public void ApplyThemeColor(ThemeColor themeColor)
        {
            _themeService?.ApplyThemeColor(themeColor);
        }

        public void ApplyWindowOpacity(double transparency)
        {
            _themeService?.ApplyWindowOpacity(transparency);
        }

        public void SetStartWithWindows(bool enable)
        {
            _startupService?.SetEnabled(enable);
        }
    }
}
