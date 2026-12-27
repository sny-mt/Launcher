using System;
using System.Collections.Generic;

namespace DesktopLauncher.Interfaces.Services.Shell
{
    /// <summary>
    /// 開いているウィンドウ
    /// </summary>
    public sealed class OpenWindow
    {
        public OpenWindow(IntPtr handle, string title, string executablePath, string appName, string? appUserModelId)
        {
            Handle = handle;
            Title = title;
            ExecutablePath = executablePath;
            AppName = appName;
            AppUserModelId = appUserModelId;
        }

        public IntPtr Handle { get; }
        public string Title { get; }
        public string ExecutablePath { get; }

        /// <summary>アプリの表示名（例: Visual Studio Code）</summary>
        public string AppName { get; }

        /// <summary>ストアアプリの識別子（それ以外のアプリではnull）</summary>
        public string? AppUserModelId { get; }
    }

    /// <summary>
    /// 開いているウィンドウを取得・切り替えするサービスのインターフェース
    /// </summary>
    public interface IOpenWindowService
    {
        /// <summary>切り替え可能なウィンドウを、手前にあるものから順に取得する</summary>
        IReadOnlyList<OpenWindow> GetWindows();

        /// <summary>エクスプローラーで開いているフォルダーのパスと、そのウィンドウを取得する</summary>
        IReadOnlyDictionary<string, IntPtr> GetFolderWindows();

        /// <summary>ウィンドウを前面に出す</summary>
        /// <returns>ウィンドウが既に閉じられている場合はfalse</returns>
        bool Activate(IntPtr handle);
    }
}
