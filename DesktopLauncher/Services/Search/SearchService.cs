using System;
using System.Collections.Generic;
using System.Linq;
using DesktopLauncher.Interfaces.Services.Search;

namespace DesktopLauncher.Services.Search
{
    /// <summary>
    /// 検索サービスの実装。
    /// クエリを空白（半角/全角/タブ）で分割し、各キーワードを 名前と別名に対して評価する。
    /// </summary>
    /// <remarks>
    /// スコア表:
    /// <list type="bullet">
    ///   <item><description>完全一致: 100 / 先頭一致（読み、日本語入力のままの英字を含む）: 90</description></item>
    ///   <item><description>先頭の単語からの頭文字（vsc → Visual Studio Code）: 85</description></item>
    ///   <item><description>部分一致: 80 / 読みなどの部分一致: 70 / 途中の単語の頭文字: 60</description></item>
    ///   <item><description>打ち間違い: 40（他に一致するものがない場合だけ調べる）</description></item>
    ///   <item><description>別名（パスなど）のマッチ: 上記の半分（整数切り捨て）。ウィンドウのアプリ名は半分にしない</description></item>
    ///   <item><description>開いているウィンドウ: アプリ名に一致すれば+20、タイトルだけなら-5</description></item>
    ///   <item><description>最近使ったファイル: -15（同程度の一致ならアプリを優先）</description></item>
    ///   <item><description>カテゴリをまとめて開く: -12（名前が完全に一致したときだけ、アイテムより優先）</description></item>
    ///   <item><description>キーワードごとに加算（マッチしたキーワード数が多いほど高スコア）</description></item>
    ///   <item><description>お気に入り: +10</description></item>
    ///   <item><description>起動回数: +min(LaunchCount, 5)</description></item>
    ///   <item><description>同じ検索語で以前選んだアイテム: 学習による加点（一致度より優先）</description></item>
    /// </list>
    /// </remarks>
    public class SearchService : ISearchService
    {
        private const int FavoriteBonus = 10;
        private const int MaxLaunchCountBonus = 5;
        private const int OpenAppBonus = 20;
        private const int WindowTitlePenalty = 5;
        private const int RecentFilePenalty = 15;
        private const int CategorySetPenalty = 12;
        private const int MaxCachedFields = 5000;

        private readonly ISearchHistoryService _historyService;
        private readonly IReadingService _readingService;

        // 名前の変換は重いため、1文字打つたびに繰り返さないように結果を残す
        private readonly Dictionary<string, SearchField> _fields = new();

        public SearchService(ISearchHistoryService historyService, IReadingService readingService)
        {
            _historyService = historyService;
            _readingService = readingService;
        }

        public IEnumerable<T> Search<T>(IEnumerable<T> items, string query) where T : ISearchable
        {
            if (items is null) throw new ArgumentNullException(nameof(items));

            if (string.IsNullOrWhiteSpace(query))
            {
                return items;
            }

            var keywords = SearchKeyword.Parse(query);
            if (keywords.Count == 0)
            {
                return items;
            }

            var targets = items.ToList();
            var matches = FindMatches(targets, keywords, allowTypo: false);
            if (matches.Count == 0)
            {
                matches = FindMatches(targets, keywords, allowTypo: true);
            }

            return matches
                .Select(x => (x.Item, Score: x.Score + _historyService.GetBoost(query, x.Item.HistoryKey)))
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Item.LastUsedAt ?? DateTime.MinValue)
                .ThenBy(x => x.Item.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Item)
                .ToList();
        }

        private List<(T Item, int Score)> FindMatches<T>(
            IEnumerable<T> items, IReadOnlyList<SearchKeyword> keywords, bool allowTypo) where T : ISearchable
        {
            return items
                .Select(item => (Item: item, Score: GetMatchScore(item, keywords, allowTypo)))
                .Where(x => x.Score > 0)
                .ToList();
        }

        private int GetMatchScore(ISearchable item, IReadOnlyList<SearchKeyword> keywords, bool allowTypo)
        {
            var isWindow = item.Source == SearchSource.OpenWindow;
            // 登録済みアイテムとファイルの別名はパスなので、頭文字や打ち間違いでは探さない
            var hasAppAliases = isWindow || item.Source == SearchSource.InstalledApp;
            var name = GetField(item.Name);
            var aliases = item.SearchAliases.Where(x => !string.IsNullOrEmpty(x)).Select(GetField).ToList();

            var score = 0;
            var matchesApp = false;
            foreach (var keyword in keywords)
            {
                // ウィンドウのタイトルは長く、頭文字では無関係なものに一致しやすい
                var nameScore = allowTypo ? keyword.GetTypoScore(name) : keyword.GetScore(name, matchInitials: !isWindow);
                var aliasScore = 0;
                foreach (var alias in aliases)
                {
                    if (!allowTypo)
                    {
                        aliasScore = Math.Max(aliasScore, keyword.GetScore(alias, hasAppAliases));
                    }
                    else if (hasAppAliases)
                    {
                        aliasScore = Math.Max(aliasScore, keyword.GetTypoScore(alias));
                    }
                }
                matchesApp |= aliasScore > 0;

                // ウィンドウの別名はアプリ名なので、名前と同じ重みで扱う
                score += Math.Max(nameScore, isWindow ? aliasScore : aliasScore / 2);
            }

            if (score == 0) return 0;

            if (item.IsFavorite)
            {
                score += FavoriteBonus;
            }

            score += Math.Min(Math.Max(item.LaunchCount, 0), MaxLaunchCountBonus);

            return score + GetSourceAdjustment(item.Source, matchesApp);
        }

        private static int GetSourceAdjustment(SearchSource source, bool matchesApp)
        {
            switch (source)
            {
                case SearchSource.OpenWindow:
                    // アプリ名で探した場合は、新しく起動するより開いているものへの切り替えを優先する
                    return matchesApp ? OpenAppBonus : -WindowTitlePenalty;
                case SearchSource.RecentFile:
                    return -RecentFilePenalty;
                case SearchSource.CategorySet:
                    return -CategorySetPenalty;
                default:
                    return 0;
            }
        }

        private SearchField GetField(string text)
        {
            if (_fields.TryGetValue(text, out var field))
            {
                // 読みは後から届くため、届いた時点で作り直す
                if (!field.NeedsReading || _readingService.GetReading(text) == null) return field;
            }

            // ウィンドウのタイトルは際限なく増えるため、増えすぎたら作り直す
            if (_fields.Count > MaxCachedFields) _fields.Clear();

            return _fields[text] = new SearchField(text, _readingService.GetReading(text));
        }
    }
}
