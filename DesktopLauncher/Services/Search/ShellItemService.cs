using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Search;

namespace DesktopLauncher.Services.Search
{
    /// <summary>
    /// Windowsのシェルからアプリや最近使ったファイルを取得するサービス。
    /// シェルのCOMはSTAが必要なため、専用のバックグラウンドスレッドで順番に処理する。
    /// </summary>
    public class ShellItemService : IShellItemService
    {
        private const int IconSize = 48;
        private const int MaxRecentFiles = 300;

        // スタートメニューにはアプリ以外（説明書やWebサイトへのリンク）も並ぶため除外する
        private static readonly string[] DocumentExtensions =
        {
            ".txt", ".htm", ".html", ".url", ".chm", ".pdf", ".rtf", ".md", ".hlp", ".xml"
        };

        private static readonly string[] UninstallerWords = { "uninstall", "アンインストール" };

        private readonly BlockingCollection<Action> _queue = new();

        // ショートカットの読み取りは遅いため、更新されたものだけ読み直す（専用スレッドからのみ使用）
        private readonly Dictionary<string, (DateTime ModifiedAt, string? Target)> _recentTargets = new();

        public ShellItemService()
        {
            var thread = new Thread(() =>
            {
                foreach (var action in _queue.GetConsumingEnumerable())
                {
                    action();
                }
            })
            {
                IsBackground = true,
                Name = "ShellItems",
                Priority = ThreadPriority.BelowNormal
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        public Task<IReadOnlyList<InstalledApp>> GetAppsAsync() => RunAsync(EnumerateApps);

        public Task<IReadOnlyList<RecentFile>> GetRecentFilesAsync() => RunAsync(EnumerateRecentFiles);

        public Task<ImageSource?> GetFileTypeIconAsync(string path, bool isFolder) =>
            RunAsync(() => LoadFileTypeIcon(path, isFolder));

        public Task<ImageSource?> GetIconAsync(string path) => RunAsync(() => LoadIcon(path));

        private Task<T> RunAsync<T>(Func<T> work)
        {
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _queue.Add(() =>
            {
                try
                {
                    completion.SetResult(work());
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            });
            return completion.Task;
        }

        private static IReadOnlyList<InstalledApp> EnumerateApps()
        {
            var apps = new List<InstalledApp>();
            var itemId = typeof(IShellItem2).GUID;
            var enumId = typeof(IEnumShellItems).GUID;
            var enumHandler = BHID_EnumItems;

            SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref itemId, out var folderObject);
            var folder = (IShellItem2)folderObject;
            folder.BindToHandler(IntPtr.Zero, ref enumHandler, ref enumId, out var enumObject);
            var enumerator = (IEnumShellItems)enumObject;

            try
            {
                while (enumerator.Next(1, out var item, out var fetched) == 0 && fetched == 1)
                {
                    try
                    {
                        var name = GetDisplayName(item, SIGDN_NORMALDISPLAY);
                        var id = GetDisplayName(item, SIGDN_PARENTRELATIVEPARSING);
                        if (name != null && id != null && IsApp(name, id))
                        {
                            apps.Add(new InstalledApp(name, InstalledAppPath.Prefix + id, GetTargetPath((IShellItem2)item)));
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(item);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(enumerator);
                Marshal.ReleaseComObject(folder);
            }

            return apps;
        }

        private IReadOnlyList<RecentFile> EnumerateRecentFiles()
        {
            var folder = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent));
            var files = new List<RecentFile>();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!folder.Exists) return files;

            foreach (var link in folder.GetFiles("*.lnk").OrderByDescending(x => x.LastWriteTimeUtc).Take(MaxRecentFiles))
            {
                if (!_recentTargets.TryGetValue(link.FullName, out var entry) || entry.ModifiedAt != link.LastWriteTimeUtc)
                {
                    entry = (link.LastWriteTimeUtc, ReadLinkTarget(link.FullName));
                    _recentTargets[link.FullName] = entry;
                }

                var target = entry.Target;
                if (target == null || !IsFileSystemPath(target) || !paths.Add(target)) continue;

                // 接続していないネットワーク先の確認は長く待たされるため、存在確認は内蔵ドライブだけで行う
                var isFolder = string.IsNullOrEmpty(Path.GetExtension(target));
                if (IsFixedDrive(target))
                {
                    isFolder = Directory.Exists(target);
                    if (!isFolder && !File.Exists(target)) continue;
                }

                files.Add(new RecentFile(target, isFolder, link.LastWriteTime));
            }

            return files;
        }

        private static string? ReadLinkTarget(string linkPath)
        {
            object? item = null;
            IShellPropertyStore? store = null;
            try
            {
                var itemId = typeof(IShellItem2).GUID;
                SHCreateItemFromParsingName(linkPath, IntPtr.Zero, ref itemId, out item);
                store = GetPropertyStore((IShellItem2)item);
                return store.GetText(ShellPropertyKey.LinkTargetPath);
            }
            catch (Exception ex) when (ex is COMException || ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.WriteLine($"ReadLinkTarget failed for '{linkPath}': {ex.Message}");
                return null;
            }
            finally
            {
                if (store != null) Marshal.ReleaseComObject(store);
                if (item != null) Marshal.ReleaseComObject(item);
            }
        }

        // ドライブ直下（C:\ など）はファイル名を持たないため対象外
        private static bool IsFileSystemPath(string path)
        {
            var isDrivePath = path.Length > 3 && path[1] == ':' && path[2] == '\\';
            return (isDrivePath || path.StartsWith(@"\\", StringComparison.Ordinal)) &&
                   path.IndexOfAny(Path.GetInvalidPathChars()) < 0 &&
                   Path.GetFileName(path).Length > 0;
        }

        private static bool IsFixedDrive(string path)
        {
            return path[1] == ':' && new DriveInfo(path.Substring(0, 1)).DriveType == DriveType.Fixed;
        }

        private static ImageSource? LoadFileTypeIcon(string path, bool isFolder)
        {
            var info = new SHFILEINFO();
            var attributes = isFolder ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL;
            var name = isFolder ? "folder" : "file" + Path.GetExtension(path);
            SHGetFileInfo(name, attributes, ref info, (uint)Marshal.SizeOf(info), SHGFI_ICON | SHGFI_USEFILEATTRIBUTES);
            if (info.Icon == IntPtr.Zero) return null;

            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(
                    info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DestroyIcon(info.Icon);
            }
        }

        private static bool IsApp(string name, string id)
        {
            if (id.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return !DocumentExtensions.Any(x => id.EndsWith(x, StringComparison.OrdinalIgnoreCase)) &&
                   !UninstallerWords.Any(x => name.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string? GetDisplayName(IShellItem item, uint kind)
        {
            if (item.GetDisplayName(kind, out var pointer) != 0) return null;
            return TakeString(pointer);
        }

        private static string? GetTargetPath(IShellItem2 item)
        {
            // 引数付きのショートカットは、同じ実行ファイルでも別のアプリとして扱う
            var store = GetPropertyStore(item);
            try
            {
                return string.IsNullOrEmpty(store.GetText(ShellPropertyKey.LinkArguments))
                    ? store.GetText(ShellPropertyKey.LinkTargetPath)
                    : null;
            }
            finally
            {
                Marshal.ReleaseComObject(store);
            }
        }

        private static IShellPropertyStore GetPropertyStore(IShellItem2 item)
        {
            var storeId = typeof(IShellPropertyStore).GUID;
            item.GetPropertyStore(0, ref storeId, out var store);
            return store;
        }

        private static string? TakeString(IntPtr pointer)
        {
            try
            {
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }

        private static ImageSource? LoadIcon(string path)
        {
            object? factory = null;
            var bitmap = IntPtr.Zero;
            try
            {
                var factoryId = typeof(IShellItemImageFactory).GUID;
                SHCreateItemFromParsingName(path, IntPtr.Zero, ref factoryId, out factory);
                var size = new SIZE { Width = IconSize, Height = IconSize };
                if (((IShellItemImageFactory)factory).GetImage(size, SIIGBF_ICONONLY, out bitmap) != 0) return null;

                var source = Imaging.CreateBitmapSourceFromHBitmap(
                    bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

                // シェルが返す画素は乗算済みアルファのため、形式を合わせて縁が黒ずむのを防ぐ
                var stride = source.PixelWidth * 4;
                var pixels = new byte[stride * source.PixelHeight];
                source.CopyPixels(pixels, stride, 0);
                var result = BitmapSource.Create(
                    source.PixelWidth, source.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
                result.Freeze();
                return result;
            }
            catch (Exception ex) when (ex is COMException || ex is IOException || ex is ArgumentException)
            {
                Debug.WriteLine($"LoadIcon failed for '{path}': {ex.Message}");
                return null;
            }
            finally
            {
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                if (factory != null) Marshal.ReleaseComObject(factory);
            }
        }

        #region Win32

        private const uint SIGDN_NORMALDISPLAY = 0;
        private const uint SIGDN_PARENTRELATIVEPARSING = 0x80018001;
        private const int SIIGBF_ICONONLY = 0x4;

        private static readonly Guid BHID_EnumItems = new("94f60519-2850-4924-aa5a-d15e84868039");

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int Width;
            public int Height;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(
            string path, IntPtr bindContext, ref Guid interfaceId,
            [MarshalAs(UnmanagedType.Interface)] out object item);

        private const uint SHGFI_ICON = 0x100;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr Icon;
            public int IconIndex;
            public uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string TypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(
            string path, uint attributes, ref SHFILEINFO info, uint infoSize, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId,
                [MarshalAs(UnmanagedType.Interface)] out object result);
            void GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
            void GetAttributes(uint mask, out uint attributes);
            void Compare(IShellItem other, uint hint, out int order);
        }

        // COMの継承では、基底インターフェースのメソッドを同じ順序で再宣言する必要がある
        [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem2
        {
            void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId,
                [MarshalAs(UnmanagedType.Interface)] out object result);
            void GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
            void GetAttributes(uint mask, out uint attributes);
            void Compare(IShellItem other, uint hint, out int order);
            void GetPropertyStore(int flags, ref Guid interfaceId, out IShellPropertyStore store);
        }

        [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumShellItems
        {
            [PreserveSig] int Next(uint count, out IShellItem item, out uint fetched);
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
        }

        #endregion
    }
}
