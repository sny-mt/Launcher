using System.Runtime.InteropServices;
using System.Text;

namespace DesktopLauncher.Infrastructure.Helpers
{
    /// <summary>
    /// 既定のブラウザーを取得するヘルパー
    /// </summary>
    internal static class DefaultBrowser
    {
        private const int ASSOCF_IS_PROTOCOL = 0x1000;
        private const int ASSOCSTR_EXECUTABLE = 2;

        /// <summary>
        /// 実行ファイルのパスを取得する（取得できない場合はnull）
        /// </summary>
        public static string? GetExecutablePath()
        {
            var path = new StringBuilder(1024);
            var length = path.Capacity;
            return AssocQueryString(ASSOCF_IS_PROTOCOL, ASSOCSTR_EXECUTABLE, "https", null, path, ref length) == 0
                ? path.ToString()
                : null;
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(
            int flags, int kind, string association, string? extra, StringBuilder result, ref int length);
    }
}
