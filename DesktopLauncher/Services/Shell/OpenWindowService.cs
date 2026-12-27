using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Shell;

namespace DesktopLauncher.Services.Shell
{
    /// <summary>
    /// 開いているウィンドウを取得・切り替えするサービスの実装
    /// </summary>
    public class OpenWindowService : IOpenWindowService
    {
        private const string StoreAppHost = "ApplicationFrameHost.exe";
        private const string DesktopWindowClass = "Progman";

        // アプリ名の取得はファイルを読むため、実行ファイルごとに1回だけ行う
        private readonly ConcurrentDictionary<string, string> _appNames = new(StringComparer.OrdinalIgnoreCase);
        private readonly uint _ownProcessId = (uint)Process.GetCurrentProcess().Id;

        public IReadOnlyList<OpenWindow> GetWindows()
        {
            var windows = new List<OpenWindow>();
            EnumWindows((handle, _) =>
            {
                if (!IsSwitchable(handle)) return true;

                var title = GetTitle(handle);
                GetWindowThreadProcessId(handle, out var processId);
                if (title.Length == 0 || processId == _ownProcessId) return true;

                var path = GetExecutablePath(processId);
                if (path == null) return true;

                var isStoreApp = string.Equals(Path.GetFileName(path), StoreAppHost, StringComparison.OrdinalIgnoreCase);
                windows.Add(new OpenWindow(
                    handle,
                    title,
                    path,
                    isStoreApp ? title : _appNames.GetOrAdd(path, ReadAppName),
                    isStoreApp ? GetAppUserModelId(handle) : null));
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        public IReadOnlyDictionary<string, IntPtr> GetFolderWindows()
        {
            var result = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
            object? shell = null;
            object? windows = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                windows = Invoke(shell, "Windows", BindingFlags.InvokeMethod);
                var count = (int)Invoke(windows!, "Count", BindingFlags.GetProperty)!;
                for (var i = 0; i < count; i++)
                {
                    var window = Invoke(windows!, "Item", BindingFlags.InvokeMethod, i);
                    if (window == null) continue;

                    try
                    {
                        var url = Invoke(window, "LocationURL", BindingFlags.GetProperty) as string;
                        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsFile)
                        {
                            var handle = Convert.ToInt64(Invoke(window, "HWND", BindingFlags.GetProperty));
                            result[uri.LocalPath.TrimEnd('\\')] = new IntPtr(handle);
                        }
                    }
                    catch (Exception ex) when (ex is TargetInvocationException || ex is COMException)
                    {
                        // 調べている間に閉じられたウィンドウは無視する
                        Debug.WriteLine($"GetFolderWindows skipped a window: {ex.Message}");
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(window);
                    }
                }
            }
            catch (Exception ex)
            {
                // 取得できない場合は、フォルダーを新しく開く
                Debug.WriteLine($"GetFolderWindows failed: {ex.Message}");
            }
            finally
            {
                if (windows != null) Marshal.ReleaseComObject(windows);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
            return result;
        }

        private static object? Invoke(object target, string name, BindingFlags kind, params object[] args)
        {
            return target.GetType().InvokeMember(name, kind, null, target, args);
        }

        public bool Activate(IntPtr handle)
        {
            if (!IsWindow(handle)) return false;

            if (IsIconic(handle))
            {
                // 応答していないアプリを待たないよう、非同期で元に戻す
                ShowWindowAsync(handle, SW_RESTORE);
            }
            SetForegroundWindow(handle);
            return true;
        }

        /// <summary>
        /// Alt+Tabに表示されるウィンドウかどうか
        /// </summary>
        private static bool IsSwitchable(IntPtr handle)
        {
            if (!IsWindowVisible(handle)) return false;

            var style = GetWindowLong(handle, GWL_EXSTYLE);
            var isAppWindow = (style & WS_EX_APPWINDOW) != 0;
            if (!isAppWindow && ((style & WS_EX_TOOLWINDOW) != 0 || GetWindow(handle, GW_OWNER) != IntPtr.Zero))
            {
                return false;
            }

            // 休止中のストアアプリなど、画面に出ていないウィンドウを除外する
            if (DwmGetWindowAttribute(handle, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                return false;
            }

            var className = new StringBuilder(256);
            GetClassName(handle, className, className.Capacity);
            return className.ToString() != DesktopWindowClass;
        }

        private static string GetTitle(IntPtr handle)
        {
            var title = new StringBuilder(512);
            GetWindowText(handle, title, title.Capacity);
            return title.ToString().Trim();
        }

        private static string? GetExecutablePath(uint processId)
        {
            var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
            if (process == IntPtr.Zero) return null;

            try
            {
                var path = new StringBuilder(1024);
                var length = path.Capacity;
                return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
            }
            finally
            {
                CloseHandle(process);
            }
        }

        private static string ReadAppName(string path)
        {
            try
            {
                var description = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrWhiteSpace(description)) return description.Trim();
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"ReadAppName failed for '{path}': {ex.Message}");
            }

            return Path.GetFileNameWithoutExtension(path);
        }

        private static string? GetAppUserModelId(IntPtr handle)
        {
            var storeId = typeof(IShellPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(handle, ref storeId, out var store) != 0) return null;

            try
            {
                return store.GetText(ShellPropertyKey.AppUserModelId);
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }

        #region Win32

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_APPWINDOW = 0x40000;
        private const uint GW_OWNER = 4;
        private const int DWMWA_CLOAKED = 14;
        private const int SW_RESTORE = 9;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        private delegate bool EnumWindowsCallback(IntPtr handle, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr handle, uint command);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr handle, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr handle, StringBuilder text, int maxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr handle, StringBuilder text, int maxCount);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr handle, int command);
        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr handle, int attribute, out int value, int size);
        [DllImport("kernel32.dll")]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int length);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("shell32.dll")]
        private static extern int SHGetPropertyStoreForWindow(IntPtr handle, ref Guid interfaceId, out IShellPropertyStore store);

        #endregion
    }
}
