using System;
using System.Collections.Generic;
using System.Linq;
using DesktopLauncher.Interfaces.Services.Search;

namespace DesktopLauncher.ViewModels
{
    /// <summary>
    /// 何も入力していないときに表示する、次に開きそうなものを選ぶクラス
    /// </summary>
    /// <remarks>
    /// 点数は「学習した見込み × 10」に、次の加点を足したもの:
    /// 直前に使っていたウィンドウ +3、その前 +1.5、さらに前 +0.8、
    /// お気に入り +0.5、これまでの起動回数 最大+1、今日使った最新のファイル +0.4。
    /// 学習が進むまでは直前のウィンドウが先頭になり、癖がはっきりすると入れ替わる。
    /// </remarks>
    public class SuggestionProvider
    {
        public const int MaxSuggestions = 5;

        private const double LikelihoodWeight = 10;
        private const double FavoriteBonus = 0.5;
        private const double LaunchCountBonus = 0.1;
        private const int MaxCountedLaunches = 10;
        private const double LaunchHalfLifeDays = 14;
        private const double LatestFileBonus = 0.4;
        private static readonly double[] WindowBonuses = { 3, 1.5, 0.8 };

        private readonly IUsageHistoryService _usageHistoryService;

        public SuggestionProvider(IUsageHistoryService usageHistoryService)
        {
            _usageHistoryService = usageHistoryService;
        }

        /// <summary>
        /// 開く見込みの高い順に候補を選ぶ
        /// </summary>
        public IReadOnlyList<LauncherItemViewModel> GetSuggestions(IReadOnlyCollection<LauncherItemViewModel> items, DateTime now)
        {
            var frontWindow = items.FirstOrDefault(x => x.IsFrontWindow);
            var likelihoods = _usageHistoryService.GetLikelihoods(frontWindow?.HistoryKey, now);
            double GetLikelihood(LauncherItemViewModel item) =>
                likelihoods.TryGetValue(item.HistoryKey, out var value) ? value * LikelihoodWeight : 0;

            var scores = new List<(LauncherItemViewModel Item, double Score)>();

            // 今まさに使っているウィンドウは候補にしない
            var windows = items.Where(x => x.IsOpenWindow && !x.IsFrontWindow).OrderByDescending(x => x.LastUsedAt).ToList();
            var scoredKeys = new HashSet<string>();
            for (var i = 0; i < windows.Count; i++)
            {
                var bonus = i < WindowBonuses.Length ? WindowBonuses[i] : 0;
                // 同じアプリのウィンドウが複数ある場合、学習結果は最後に使ったものだけに反映する
                scores.Add((windows[i], bonus + (scoredKeys.Add(windows[i].HistoryKey) ? GetLikelihood(windows[i]) : 0)));
            }

            // 開いているアプリは、起動ではなく切り替えとして上で扱っている
            var openKeys = new HashSet<string>(items.Where(x => x.IsOpenWindow).Select(x => x.HistoryKey));
            var latestFile = items.Where(x => x.IsRecentFile && x.LastUsedAt > now.AddDays(-1))
                .OrderByDescending(x => x.LastUsedAt).FirstOrDefault();
            foreach (var item in items.Where(x => !x.IsOpenWindow && !openKeys.Contains(x.HistoryKey)))
            {
                scores.Add((item, GetLikelihood(item) + GetInitialScore(item, now) + (item == latestFile ? LatestFileBonus : 0)));
            }

            return scores
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Item.LastUsedAt ?? DateTime.MinValue)
                .Select(x => x.Item)
                .GroupBy(x => x.IsOpenWindow ? x.WindowHandle.ToString() : x.HistoryKey)
                .Select(x => x.First())
                .Take(MaxSuggestions)
                .ToList();
        }

        /// <summary>
        /// 学習を始める前から使える情報（お気に入りと起動回数）による点数
        /// </summary>
        private static double GetInitialScore(LauncherItemViewModel item, DateTime now)
        {
            if (!item.IsRegistered) return 0;

            var score = item.IsFavorite ? FavoriteBonus : 0;
            if (item.LaunchCount > 0 && item.LastUsedAt is DateTime lastUsedAt)
            {
                var recency = Math.Pow(0.5, Math.Max(0, (now - lastUsedAt).TotalDays) / LaunchHalfLifeDays);
                score += Math.Min(item.LaunchCount, MaxCountedLaunches) * LaunchCountBonus * recency;
            }
            return score;
        }
    }
}
