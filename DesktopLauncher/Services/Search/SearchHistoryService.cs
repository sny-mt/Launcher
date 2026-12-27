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
    /// 検索語と選択したアイテムの対応を学習するサービスの実装。
    /// 登録データとは別のファイルに保存し、PCの外には送信しない。
    /// </summary>
    /// <remarks>
    /// 選ばれるたびに、同じ検索語の他のアイテムの重みを減らしてから1を加える。
    /// 1回選べば先頭に来て、好みが変わった場合も数回で入れ替わる。
    /// </remarks>
    public class SearchHistoryService : ISearchHistoryService
    {
        private const int MaxQueries = 500;
        private const double Decay = 0.7;
        private const double MinWeight = 0.05;

        // 同じ検索語での実績は、文字の一致度より常に優先する
        private const int ExactQueryFactor = 100000;
        private const int RelatedQueryFactor = 100;

        private readonly string _filePath;
        private readonly Dictionary<string, QueryEntry> _entries;

        public SearchHistoryService(JsonDataStore dataStore)
        {
            _filePath = Path.Combine(Path.GetDirectoryName(dataStore.FilePath)!, "search_history.json");
            _entries = Load();
        }

        public void Record(string query, string itemKey)
        {
            var key = Normalize(query);
            if (key.Length == 0) return;

            if (!_entries.TryGetValue(key, out var entry))
            {
                _entries[key] = entry = new QueryEntry();
            }

            foreach (var id in entry.Weights.Keys.ToList())
            {
                entry.Weights[id] *= Decay;
                if (entry.Weights[id] < MinWeight) entry.Weights.Remove(id);
            }

            entry.Weights.TryGetValue(itemKey, out var weight);
            entry.Weights[itemKey] = weight + 1;
            entry.LastUsedAt = DateTime.UtcNow;

            if (_entries.Count > MaxQueries)
            {
                _entries.Remove(_entries.OrderBy(x => x.Value.LastUsedAt).First().Key);
            }

            Save();
        }

        public int GetBoost(string query, string itemKey)
        {
            var key = Normalize(query);
            if (key.Length == 0) return 0;

            var boost = 0.0;
            foreach (var pair in _entries)
            {
                if (!pair.Value.Weights.TryGetValue(itemKey, out var weight)) continue;

                if (pair.Key == key)
                {
                    boost += weight * ExactQueryFactor;
                }
                else if (pair.Key.StartsWith(key, StringComparison.Ordinal) ||
                         key.StartsWith(pair.Key, StringComparison.Ordinal))
                {
                    // 「chr」で選んだものは「ch」や「chro」でも上位に出す
                    boost += weight * RelatedQueryFactor;
                }
            }

            return (int)boost;
        }

        private static string Normalize(string query)
        {
            // 日本語入力のままの全角英数字も、半角と同じ検索語として扱う
            return query.Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant();
        }

        private Dictionary<string, QueryEntry> Load()
        {
            try
            {
                if (File.Exists(_filePath))
                {
                    var entries = JsonConvert.DeserializeObject<Dictionary<string, QueryEntry>>(
                        File.ReadAllText(_filePath, Encoding.UTF8));
                    if (entries != null) return entries;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                Debug.WriteLine($"Search history load failed: {ex.Message}");
            }

            return new Dictionary<string, QueryEntry>();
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
                Debug.WriteLine($"Search history save failed: {ex.Message}");
            }
        }

        private sealed class QueryEntry
        {
            public Dictionary<string, double> Weights { get; set; } = new();
            public DateTime LastUsedAt { get; set; }
        }
    }
}
