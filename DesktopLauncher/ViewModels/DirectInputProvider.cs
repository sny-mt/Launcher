using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text.RegularExpressions;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Models.Enums;

namespace DesktopLauncher.ViewModels
{
    /// <summary>
    /// 検索語そのものを開く候補（URL、パス、Web検索）を作るクラス
    /// </summary>
    public class DirectInputProvider
    {
        private const string WebSearchUrl = "https://www.google.com/search?q=";
        private const int MaxQueryLength = 500;

        private static readonly Regex HostPattern = new(
            @"^(?:localhost|(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+(?<tld>[a-z]{2,}))(?<rest>(?::\d{1,5})?(?:[/?#]\S*)?)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // 「readme.md」のようなファイル名と区別するため、URLとみなしてよい末尾だけを並べる
        private static readonly HashSet<string> CommonTopLevelDomains = new(StringComparer.OrdinalIgnoreCase)
        {
            "com", "jp", "net", "org", "io", "dev", "ai", "app", "co", "me", "tv", "info", "edu", "gov", "gg", "cloud", "site", "xyz"
        };

        private static readonly Lazy<string?> BrowserPath = new(DefaultBrowser.GetExecutablePath);

        private readonly SearchCandidateProvider _candidateProvider;

        public DirectInputProvider(SearchCandidateProvider candidateProvider)
        {
            _candidateProvider = candidateProvider;
        }

        /// <summary>
        /// 入力されたURLやパスを開く候補を作成する（URLやパスでない場合はnull）
        /// </summary>
        public LauncherItemViewModel? CreateDirectItem(string query)
        {
            var input = Clean(query);
            if (input.Length == 0) return null;

            return IsPath(input) ? CreatePathItem(input) : CreateUrlItem(input);
        }

        /// <summary>
        /// 検索語をWebで検索する候補を作成する（検索に向かない入力の場合はnull）
        /// </summary>
        public LauncherItemViewModel? CreateWebSearchItem(string query)
        {
            // 打ち間違えたパスを、意図せず検索エンジンに送らない
            if (query.Length > MaxQueryLength || IsPath(Clean(query))) return null;

            var text = query.Trim();
            string url;
            try
            {
                url = WebSearchUrl + Uri.EscapeDataString(text);
            }
            catch (UriFormatException)
            {
                // 絵文字の入力途中など、文字として成立していない場合
                return null;
            }

            var item = CreateWebItem($"「{text}」をWebで検索", url, SearchSource.WebSearch);
            item.Detail = "Google";
            item.Description = "既定のブラウザーで検索結果を開きます";
            return item;
        }

        private static string Clean(string query) => TextNormalizer.Normalize(query).Trim().Trim('"').Trim();

        private static bool IsPath(string input)
        {
            return Regex.IsMatch(input, @"^[a-zA-Z]:([\\/]|$)") || input.StartsWith(@"\\", StringComparison.Ordinal) ||
                   input.StartsWith("%", StringComparison.Ordinal) || input == "~" || Regex.IsMatch(input, @"^~[\\/]");
        }

        private LauncherItemViewModel? CreatePathItem(string input)
        {
            string path;
            bool isFolder;
            try
            {
                path = Environment.ExpandEnvironmentVariables(input);
                if (path[0] == '~')
                {
                    path = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path.Substring(1);
                }
                if (path.EndsWith(":", StringComparison.Ordinal)) path += @"\";
                if (!Path.IsPathRooted(path)) return null;

                path = Path.GetFullPath(path);
                isFolder = false;

                // つながらないネットワークを待つと入力が止まるため、存在を確認せずに候補にする
                if (!IsNetworkPath(path))
                {
                    isFolder = Directory.Exists(path);
                    if (!isFolder && !File.Exists(path)) return null;
                }
            }
            catch (Exception ex) when (
                ex is ArgumentException || ex is NotSupportedException || ex is IOException || ex is SecurityException)
            {
                // 入力途中など、パスとして成立していない場合
                return null;
            }

            var isApplication = path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            var type = isFolder ? ItemType.Folder : isApplication ? ItemType.Application : ItemType.File;
            var name = Path.GetFileName(path.TrimEnd('\\'));
            var item = _candidateProvider.CreateItem(name.Length > 0 ? name : path, path, type, SearchSource.DirectInput);
            item.Detail = isFolder ? "フォルダーを開く" : "開く";
            item.IconKey = isApplication ? path : SearchCandidateProvider.GetFileTypeIconKey(path, isFolder);
            return item;
        }

        private static bool IsNetworkPath(string path)
        {
            return path.StartsWith(@"\\", StringComparison.Ordinal) ||
                   new DriveInfo(path.Substring(0, 1)).DriveType == DriveType.Network;
        }

        private LauncherItemViewModel? CreateUrlItem(string input)
        {
            var hasScheme = input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                            input.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            if (!hasScheme)
            {
                var match = HostPattern.Match(input);
                if (!match.Success) return null;

                var isLocal = !match.Groups["tld"].Success;
                var isUrl = isLocal || match.Groups["rest"].Length > 0 ||
                            input.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ||
                            CommonTopLevelDomains.Contains(match.Groups["tld"].Value);
                if (!isUrl) return null;
                if (isLocal) input = $"http://{input}";
            }
            else if (input.IndexOf(' ') >= 0)
            {
                return null;
            }

            if (!UrlHelper.TryNormalizeHttpUrl(input, out var url)) return null;

            var item = CreateWebItem(url, url, SearchSource.DirectInput);
            item.Detail = "URLを開く";
            return item;
        }

        private LauncherItemViewModel CreateWebItem(string name, string url, SearchSource source)
        {
            var item = _candidateProvider.CreateItem(name, url, ItemType.Url, source);
            item.IconKey = BrowserPath.Value;
            return item;
        }
    }
}
