using System;
using System.IO;
using System.Text;
using System.Threading;

namespace DesktopLauncher.Infrastructure.Helpers
{
    /// <summary>
    /// 書き込み途中の内容が残らないようにファイルを保存するヘルパー
    /// </summary>
    internal static class AtomicFile
    {
        private const int MaxAttempts = 6;
        private const int RetryDelayMs = 30;

        /// <param name="backupPath">置き換え前の内容を残すパス（不要な場合はnull）</param>
        public static void WriteAllText(string path, string content, string? backupPath = null)
        {
            var tempPath = path + ".tmp";

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.WriteAllText(tempPath, content, Encoding.UTF8);

                    if (File.Exists(path))
                    {
                        File.Replace(tempPath, path, backupPath, true);
                    }
                    else
                    {
                        File.Move(tempPath, path);
                    }
                    return;
                }
                catch (Exception ex) when (
                    attempt < MaxAttempts && (ex is IOException || ex is UnauthorizedAccessException))
                {
                    // 直前に保存したファイルをウイルス対策ソフトなどが開いていることがあるため、少し待って再試行する
                    Thread.Sleep(RetryDelayMs * attempt);
                }
            }
        }
    }
}
