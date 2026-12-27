using System;

namespace DesktopLauncher.Interfaces.Services.Shell
{
    /// <summary>
    /// タスクトレイアイコンサービスのインターフェース
    /// </summary>
    public interface ITrayIconService : IDisposable
    {
        /// <summary>
        /// ウィンドウの表示が要求されたときに発火するイベント
        /// </summary>
        event EventHandler? ShowRequested;

        /// <summary>
        /// アプリの終了が要求されたときに発火するイベント
        /// </summary>
        event EventHandler? ExitRequested;

        /// <summary>
        /// トレイアイコンを表示する
        /// </summary>
        void Show();

        /// <summary>
        /// 作業を中断させずに、画面の隅に通知を表示する
        /// </summary>
        void Notify(string title, string message);
    }
}
