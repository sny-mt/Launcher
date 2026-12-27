using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DesktopLauncher.Interfaces.Services.Icons;
using DesktopLauncher.Interfaces.Services.Data;
using DesktopLauncher.Interfaces.Services.Operations;
using DesktopLauncher.Interfaces.Services.Ui;
using DesktopLauncher.Interfaces.Services.Shell;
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
    ///   <item><description>Name 完全一致: 100</description></item>
    ///   <item><description>Name 先頭一致: 90</description></item>
    ///   <item><description>Name 部分一致: 80</description></item>
    ///   <item><description>別名（パスなど）のマッチ: 上記の半分（整数切り捨て）。ウィンドウのアプリ名は半分にしない</description></item>
    ///   <item><description>開いているウィンドウ: アプリ名に一致すれば+20、タイトルだけなら-5</description></item>
    ///   <item><description>最近使ったファイル: -15（同程度の一致ならアプリを優先）</description></item>
    ///   <item><description>キーワードごとに加算（マッチしたキーワード数が多いほど高スコア）</description></item>
    ///   <item><description>お気に入り: +10</description></item>
    ///   <item><description>起動回数: +min(LaunchCount, 5)</description></item>
    ///   <item><description>同じ検索語で以前選んだアイテム: 学習による加点（一致度より優先）</description></item>
    /// </list>
    /// </remarks>
    public class SearchService : ISearchService
    {
        private const int ExactMatchScore = 100;
        private const int PrefixMatchScore = 90;
        private const int ContainsMatchScore = 80;
        private const int FavoriteBonus = 10;
        private const int MaxLaunchCountBonus = 5;
        private const int OpenAppBonus = 20;
        private const int WindowTitlePenalty = 5;
        private const int RecentFilePenalty = 15;

        private static readonly char[] KeywordSeparators = { ' ', '　', '\t' };

        private readonly ISearchHistoryService _historyService;

        public SearchService(ISearchHistoryService historyService)
        {
            _historyService = historyService;
        }

        public IEnumerable<T> Search<T>(IEnumerable<T> items, string query) where T : ISearchable
        {
            if (items is null) throw new ArgumentNullException(nameof(items));

            if (string.IsNullOrWhiteSpace(query))
            {
                return items;
            }

            // 日本語入力のままの全角英数字でも見つかるように、表記をそろえて比較する
            var keywords = query.Normalize(NormalizationForm.FormKC).Split(KeywordSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (keywords.Length == 0)
            {
                return items;
            }

            return items
                .Select(item => (Item: item, Score: GetMatchScore(item, keywords)))
                .Where(x => x.Score > 0)
                .Select(x => (x.Item, Score: x.Score + _historyService.GetBoost(query, x.Item.HistoryKey)))
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Item.LastUsedAt ?? DateTime.MinValue)
                .ThenBy(x => x.Item.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Item)
                .ToList();
        }

        private static int GetMatchScore(ISearchable item, string[] keywords)
        {
            var isWindow = item.Source == SearchSource.OpenWindow;
            var score = 0;
            var matchesApp = false;
            foreach (var keyword in keywords)
            {
                var nameScore = GetFieldScore(item.Name, keyword);
                var aliasScore = item.SearchAliases.Select(x => GetFieldScore(x, keyword)).DefaultIfEmpty(0).Max();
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
                default:
                    return 0;
            }
        }

        private static int GetFieldScore(string? field, string keyword)
        {
            if (string.IsNullOrEmpty(field))
            {
                return 0;
            }

            field = field.Normalize(NormalizationForm.FormKC);

            if (field.Equals(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return ExactMatchScore;
            }

            if (field.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return PrefixMatchScore;
            }

            if (field.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return ContainsMatchScore;
            }

            return 0;
        }
    }
}
