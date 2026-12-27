using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DesktopLauncher.Infrastructure.Helpers;

namespace DesktopLauncher.Services.Search
{
    /// <summary>
    /// 検索しやすい形に変換した、名前や別名
    /// </summary>
    internal sealed class SearchField
    {
        // 単語の区切り: 記号、小文字→大文字（DesktopLauncher）、略語→単語（VSCode）、英字と数字の間
        private static readonly Regex WordPattern = new(
            @"\p{Lu}+(?!\p{Ll})|\p{Lu}?\p{Ll}+|\p{Nd}+|[\p{Lo}\p{Lm}]+", RegexOptions.Compiled);

        private static readonly Regex TokenPattern = new(@"[\p{L}\p{Nd}]+", RegexOptions.Compiled);

        public SearchField(string text, string? reading)
        {
            Text = TextNormalizer.Normalize(text);
            Words = WordPattern.Matches(Text).Cast<Match>().Select(x => x.Value.ToLowerInvariant()).Take(12).ToArray();
            Tokens = TokenPattern.Matches(Text).Cast<Match>().Select(x => x.Value.ToLowerInvariant()).Take(12).ToArray();
            Joined = string.Concat(Words);
            NeedsReading = reading == null && RomajiHelper.ContainsJapanese(Text);
            ReadingKey = reading != null || NeedsReading ? RomajiHelper.ToKey(reading ?? Text) : string.Empty;
        }

        public string Text { get; }
        public string[] Words { get; }

        /// <summary>空白と記号だけで区切った単語（GitHub Desktop を gd で探せるようにする）</summary>
        public string[] Tokens { get; }

        /// <summary>記号と空白を除いてつなげたもの</summary>
        public string Joined { get; }

        /// <summary>読みを比較用のローマ字にしたもの（日本語を含まない場合は空）</summary>
        public string ReadingKey { get; }

        /// <summary>読みがまだ届いていないかどうか</summary>
        public bool NeedsReading { get; }
    }

    /// <summary>
    /// 検索語の1単語。名前との一致度を計算する
    /// </summary>
    internal sealed class SearchKeyword
    {
        private const int ExactMatchScore = 100;
        private const int PrefixMatchScore = 90;
        private const int InitialsMatchScore = 85;
        private const int ContainsMatchScore = 80;
        private const int LooseContainsMatchScore = 70;
        private const int WordPrefixesMatchScore = 60;
        private const int TypoMatchScore = 40;
        private const int TypoMinLength = 4;

        private readonly string _text;
        private readonly string _lower;
        private readonly string[] _readingKeys;
        private readonly Regex? _keystrokes;

        private SearchKeyword(string text)
        {
            _text = text;
            _lower = text.ToLowerInvariant();
            // 漢字を含む検索語は読みに直せないため、表記だけで比較する
            var isPhonetic = !RomajiHelper.ContainsKanji(text);
            _readingKeys = isPhonetic ? RomajiHelper.ToQueryKeys(text) : Array.Empty<string>();
            _keystrokes = isPhonetic ? RomajiHelper.CreateKeystrokePattern(text) : null;
        }

        /// <summary>
        /// 検索文字列を空白で区切り、単語ごとに変換する
        /// </summary>
        public static IReadOnlyList<SearchKeyword> Parse(string query)
        {
            // 日本語入力のままの全角英数字でも見つかるように、表記をそろえて比較する
            return TextNormalizer.Normalize(query)
                .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => new SearchKeyword(x))
                .ToList();
        }

        /// <summary>
        /// 一致度を計算する（一致しない場合は0）
        /// </summary>
        /// <param name="matchInitials">単語の頭文字での一致も調べるか</param>
        public int GetScore(SearchField field, bool matchInitials)
        {
            var text = field.Text;
            var index = text.IndexOf(_text, StringComparison.OrdinalIgnoreCase);
            if (index == 0) return text.Length == _text.Length ? ExactMatchScore : PrefixMatchScore;

            var score = index > 0 ? ContainsMatchScore : 0;
            if (_keystrokes != null)
            {
                var match = _keystrokes.Match(text);
                if (match.Success && match.Index == 0)
                {
                    return match.Length == text.Length ? ExactMatchScore : PrefixMatchScore;
                }
                if (match.Success && _text.Length >= 2) score = Math.Max(score, LooseContainsMatchScore);
            }

            foreach (var key in _readingKeys)
            {
                if (key.Length < 2) continue;
                if (field.ReadingKey.StartsWith(key, StringComparison.Ordinal)) return PrefixMatchScore;
                if (key.Length >= 3 && field.ReadingKey.Contains(key))
                {
                    score = Math.Max(score, LooseContainsMatchScore);
                }
            }

            if (matchInitials && _lower.Length >= 2 && field.Words.Length >= 2)
            {
                if (MatchesWordPrefixes(field.Words, 0, 0, canSkip: false) ||
                    MatchesWordPrefixes(field.Tokens, 0, 0, canSkip: false))
                {
                    return InitialsMatchScore;
                }
                if (score == 0 && _lower.Length >= 3 &&
                    Enumerable.Range(0, field.Words.Length).Any(i => MatchesWordPrefixes(field.Words, i, 0, canSkip: true)))
                {
                    score = WordPrefixesMatchScore;
                }
            }

            return score;
        }

        /// <summary>
        /// 打ち間違いとみなせる場合の一致度を計算する（一致しない場合は0）
        /// </summary>
        public int GetTypoScore(SearchField field)
        {
            if (_lower.Length >= TypoMinLength &&
                (field.Words.Any(x => IsTypoOf(_lower, x)) || IsTypoOf(_lower, field.Joined)))
            {
                return TypoMatchScore;
            }

            return _readingKeys.Any(x => x.Length >= TypoMinLength && IsTypoOf(x, field.ReadingKey)) ? TypoMatchScore : 0;
        }

        /// <summary>
        /// 検索語を、単語の先頭部分のつながりとして読めるかどうか（例: vscode → Visual Studio Code）
        /// </summary>
        private bool MatchesWordPrefixes(string[] words, int wordIndex, int position, bool canSkip)
        {
            if (position == _lower.Length) return true;
            if (wordIndex >= words.Length) return false;

            var word = words[wordIndex];
            var length = 0;
            while (length < word.Length && position + length < _lower.Length && word[length] == _lower[position + length])
            {
                length++;
            }

            for (; length > 0; length--)
            {
                if (MatchesWordPrefixes(words, wordIndex + 1, position + length, canSkip)) return true;
            }

            return canSkip && position > 0 && MatchesWordPrefixes(words, wordIndex + 1, position, canSkip);
        }

        /// <summary>
        /// 1文字（8文字以上なら2文字）までの打ち間違いで、対象の先頭部分に一致するかどうか
        /// </summary>
        private static bool IsTypoOf(string typed, string target)
        {
            var maxEdits = typed.Length >= 8 ? 2 : 1;
            if (target.Length < typed.Length - maxEdits || target.Length < TypoMinLength - 1) return false;

            // 途中まで打った場合も拾えるように、対象の先頭部分と比べる（隣り合う文字の入れ替えは1回と数える）
            var width = Math.Min(target.Length, typed.Length + maxEdits);
            var beforePrevious = new int[width + 1];
            var previous = Enumerable.Range(0, width + 1).ToArray();
            for (var i = 1; i <= typed.Length; i++)
            {
                var current = new int[width + 1];
                current[0] = i;
                for (var j = 1; j <= width; j++)
                {
                    var cost = typed[i - 1] == target[j - 1] ? 0 : 1;
                    current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + cost);
                    if (i > 1 && j > 1 && typed[i - 1] == target[j - 2] && typed[i - 2] == target[j - 1])
                    {
                        current[j] = Math.Min(current[j], beforePrevious[j - 2] + 1);
                    }
                }
                beforePrevious = previous;
                previous = current;
            }
            return previous.Min() <= maxEdits;
        }
    }
}
