using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Repositories;
using Newtonsoft.Json;

namespace DesktopLauncher.Services.Search
{
    /// <summary>
    /// 開いた履歴から、次に開かれるものを見積もるサービスの実装。
    /// 登録データとは別のファイルに保存し、PCの外には送信しない。
    /// </summary>
    /// <remarks>
    /// 最近の記録ほど重く数え、同じ時間帯や、同じアプリの次に開いた記録をさらに重くする。
    /// 記録が少ないうちは見込みを低く見積もり、1回の操作だけで候補が入れ替わらないようにする。
    /// </remarks>
    public class UsageHistoryService : IUsageHistoryService
    {
        private const int MaxEntries = 1000;
        private const double HalfLifeDays = 14;
        private const double SameTimeWeight = 1;
        private const double SameContextWeight = 4;
        private const double EntriesForConfidence = 5;
        private static readonly TimeSpan TimeOfDayRange = TimeSpan.FromHours(1.5);
        private static readonly TimeSpan PreviousItemMaxAge = TimeSpan.FromMinutes(30);

        private readonly string _filePath;
        private readonly List<UsageEntry> _entries;

        public UsageHistoryService(JsonDataStore dataStore)
        {
            _filePath = Path.Combine(Path.GetDirectoryName(dataStore.FilePath)!, "usage_history.json");
            _entries = Load();
        }

        public void Record(string itemKey, string? contextKey, DateTime now)
        {
            _entries.Add(new UsageEntry { Key = itemKey, Context = contextKey ?? GetPreviousKey(now), OpenedAt = now });
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveRange(0, _entries.Count - MaxEntries);
            }
            Save();
        }

        public IReadOnlyDictionary<string, double> GetLikelihoods(string? contextKey, DateTime now)
        {
            contextKey ??= GetPreviousKey(now);

            var weights = new Dictionary<string, double>();
            var amount = 0.0;
            foreach (var entry in _entries)
            {
                var recency = Math.Pow(0.5, Math.Max(0, (now - entry.OpenedAt).TotalDays) / HalfLifeDays);
                amount += recency;

                var weight = 1.0;
                if (IsSameTimeOfDay(entry.OpenedAt, now)) weight += SameTimeWeight;
                if (contextKey != null && entry.Context == contextKey) weight += SameContextWeight;

                weights.TryGetValue(entry.Key, out var total);
                weights[entry.Key] = total + weight * recency;
            }

            var sum = weights.Values.Sum();
            if (sum <= 0) return new Dictionary<string, double>();

            var confidence = amount / (amount + EntriesForConfidence);
            return weights.ToDictionary(x => x.Key, x => x.Value / sum * confidence);
        }

        /// <summary>
        /// 直前に開いたアイテムを取得する（時間が空いている場合は関係がないものとして扱う）
        /// </summary>
        private string? GetPreviousKey(DateTime now)
        {
            var last = _entries.LastOrDefault();
            return last != null && now - last.OpenedAt < PreviousItemMaxAge ? last.Key : null;
        }

        private static bool IsSameTimeOfDay(DateTime a, DateTime b)
        {
            var difference = (a.TimeOfDay - b.TimeOfDay).Duration();
            // 23時台と0時台も近い時間帯として扱う
            return difference <= TimeOfDayRange || difference >= TimeSpan.FromDays(1) - TimeOfDayRange;
        }

        private List<UsageEntry> Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    var entries = JsonConvert.DeserializeObject<List<UsageEntry?>>(File.ReadAllText(_filePath, Encoding.UTF8));
                    if (entries != null) return entries.Where(x => !string.IsNullOrEmpty(x?.Key)).Select(x => x!).ToList();
                }
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                Debug.WriteLine($"Usage history load failed: {ex.Message}");
            }

            return new List<UsageEntry>();
        }

        private void Save()
        {
            try
            {
                AtomicFile.WriteAllText(_filePath, JsonConvert.SerializeObject(_entries));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // 学習結果を保存できなくても、起動は妨げない
                Debug.WriteLine($"Usage history save failed: {ex.Message}");
            }
        }

        private sealed class UsageEntry
        {
            public string Key { get; set; } = string.Empty;
            public string? Context { get; set; }
            public DateTime OpenedAt { get; set; }
        }
    }
}
