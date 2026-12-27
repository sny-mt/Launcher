using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DesktopLauncher.Infrastructure.Helpers
{
    /// <summary>
    /// かなとローマ字を相互に比較するためのヘルパー
    /// </summary>
    public static class RomajiHelper
    {
        private const string Vowels = "aiueo";
        private const string SmallVowels = "ぁぃぅぇぉ";
        private const string SmallYs = "ゃゅょ";

        // かな → 日本語入力でそのかなになる綴り（先頭が比較用の代表の綴り）
        private static readonly Dictionary<char, string[]> Spellings = CreateSpellings();

        // ローマ字の表記ゆれを代表の綴りにそろえる（上から順に適用する）
        private static readonly (string From, string To)[] SpellingRules =
        {
            ("cch", "tch"), ("shi", "si"), ("sh", "sy"), ("chi", "ti"), ("ch", "ty"), ("tsu", "tu"),
            ("ji", "zi"), ("jy", "zy"), ("j", "zy"), ("di", "zi"), ("du", "zu"), ("hu", "fu"),
            ("mb", "nb"), ("mp", "np"), ("nn", "n"), ("ou", "o"), ("oo", "o"), ("uu", "u")
        };

        public static bool ContainsKana(string text) => text.Any(IsKana);

        public static bool ContainsKanji(string text) => text.Any(c => (c >= '\u3400' && c <= '\u9FFF') || c == '々');

        public static bool ContainsJapanese(string text) => ContainsKana(text) || ContainsKanji(text);

        /// <summary>
        /// かな・ローマ字を、表記ゆれを除いた比較用のローマ字に変換する（漢字と記号は取り除く）。
        /// 例: 「とうきょう」「tokyo」「toukyou」は、いずれも同じ文字列になる。
        /// </summary>
        public static string ToKey(string text)
        {
            var kana = ToHiragana(text);
            var romaji = new StringBuilder(kana.Length * 2);
            for (var i = 0; i < kana.Length; i++)
            {
                if (kana[i] == 'っ')
                {
                    // 次の子音を重ねる
                    var next = i + 1 < kana.Length ? ReadKana(kana, i + 1, out _)?[0] ?? kana[i + 1].ToString() : string.Empty;
                    if (next.Length > 0 && IsAsciiLetterOrDigit(next[0])) romaji.Append(next[0]);
                    continue;
                }

                var spellings = ReadKana(kana, i, out var length);
                if (spellings != null)
                {
                    romaji.Append(spellings[0]);
                    i += length - 1;
                }
                else if (IsAsciiLetterOrDigit(kana[i]))
                {
                    romaji.Append(kana[i]);
                }
            }

            foreach (var (from, to) in SpellingRules)
            {
                romaji.Replace(from, to);
            }
            return romaji.ToString();
        }

        /// <summary>
        /// 入力途中の検索語を比較用のローマ字に変換する。
        /// 「sh」まで打った時点では「しゃ」にも「し」にもなりうるため、両方を返す
        /// </summary>
        public static string[] ToQueryKeys(string query)
        {
            var key = ToKey(query);
            if (key.EndsWith("ts", StringComparison.Ordinal)) return new[] { key.Substring(0, key.Length - 1) + "u" };

            return new[] { "sy", "ty", "zy" }.Any(x => key.EndsWith(x, StringComparison.Ordinal))
                ? new[] { key, key.Substring(0, key.Length - 1) + "i" }
                : new[] { key };
        }

        /// <summary>
        /// 日本語入力のまま打たれた英単語から、元のキー入力を探す正規表現を作る（かなを含まない場合はnull）。
        /// 例: 「chろめ」は「chrome」に、「えxせl」は「excel」に一致する。
        /// </summary>
        public static Regex? CreateKeystrokePattern(string query)
        {
            var kana = ToHiragana(query);
            if (!ContainsKana(kana)) return null;

            var pattern = new StringBuilder();
            for (var i = 0; i < kana.Length; i++)
            {
                if (kana[i] == 'っ')
                {
                    // 「っ」は子音を重ねて打つ（tchは例外）
                    pattern.Append($"(?:xtu|ltu|(?=(?<d{i}>[a-z])\\k<d{i}>)[a-z]|t(?=ch))");
                    continue;
                }

                var spellings = ReadKana(kana, i, out var length);
                if (spellings != null)
                {
                    pattern.Append("(?:").Append(string.Join("|", spellings)).Append(')');
                    i += length - 1;
                }
                else
                {
                    pattern.Append(Regex.Escape(kana[i] == 'ー' ? "-" : kana[i].ToString()));
                }
            }
            return new Regex(pattern.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        private static bool IsKana(char c) => (c >= 'ぁ' && c <= 'ゖ') || (c >= 'ァ' && c <= 'ー');

        private static bool IsAsciiLetterOrDigit(char c) => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9');

        private static string ToHiragana(string text)
        {
            var result = TextNormalizer.Normalize(text).ToLowerInvariant().ToCharArray();
            for (var i = 0; i < result.Length; i++)
            {
                if (result[i] >= 'ァ' && result[i] <= 'ヶ') result[i] = (char)(result[i] - 'ァ' + 'ぁ');
            }
            return new string(result);
        }

        /// <summary>
        /// 指定位置のかな（小さい文字が続く場合は2文字）の綴りを取得する。かなでない場合はnull
        /// </summary>
        private static string[]? ReadKana(string text, int index, out int length)
        {
            length = 1;
            if (!Spellings.TryGetValue(text[index], out var spellings)) return null;
            if (index + 1 >= text.Length) return spellings;

            var combined = Combine(text[index], text[index + 1], spellings);
            if (combined == null) return spellings;

            length = 2;
            return combined;
        }

        private static string[]? Combine(char kana, char small, string[] spellings)
        {
            var vowelIndex = SmallVowels.IndexOf(small);
            var yIndex = SmallYs.IndexOf(small);
            if (vowelIndex < 0 && yIndex < 0) return null;

            var isY = yIndex >= 0;
            var vowel = isY ? "auo"[yIndex] : Vowels[vowelIndex];
            string[]? consonants = kana switch
            {
                'し' => new[] { "sy", "sh" },
                'ち' => new[] { "ty", "ch", "cy" },
                'じ' => new[] { "zy", "j", "jy" },
                'て' => new[] { "th" },
                'で' => new[] { "dh" },
                'ふ' => isY ? new[] { "fy" } : new[] { "f" },
                'ゔ' => isY ? new[] { "vy" } : new[] { "v" },
                'う' => isY ? null : new[] { "w", "wh" },
                'く' => isY ? new[] { "qy" } : new[] { "q", "kw" },
                'つ' => isY ? null : new[] { "ts" },
                'と' => vowel == 'u' && !isY ? new[] { "tw" } : null,
                'ど' => vowel == 'u' && !isY ? new[] { "dw" } : null,
                'い' => vowel == 'e' ? new[] { "y" } : null,
                // き・に・ひ など、イ段の文字は子音の後にyを付ける
                _ => spellings[0].Length == 2 && spellings[0][1] == 'i' ? new[] { spellings[0][0] + "y" } : null
            };
            return consonants?.Select(x => x + vowel).ToArray();
        }

        private static Dictionary<char, string[]> CreateSpellings()
        {
            var result = new Dictionary<char, string[]>
            {
                ['あ'] = new[] { "a" }, ['い'] = new[] { "i", "yi" }, ['う'] = new[] { "u", "wu" },
                ['え'] = new[] { "e" }, ['お'] = new[] { "o" },
                ['や'] = new[] { "ya" }, ['ゆ'] = new[] { "yu" }, ['よ'] = new[] { "yo" },
                ['わ'] = new[] { "wa" }, ['を'] = new[] { "wo" }, ['ん'] = new[] { "n", "nn", "xn" },
                ['ゔ'] = new[] { "vu" }, ['ゎ'] = new[] { "xwa", "lwa" }, ['ゕ'] = new[] { "xka", "lka" }, ['ゖ'] = new[] { "xke", "lke" }
            };
            foreach (var (row, consonant) in new[]
            {
                ("かきくけこ", 'k'), ("がぎぐげご", 'g'), ("さしすせそ", 's'), ("ざじずぜぞ", 'z'), ("たちつてと", 't'),
                ("だぢづでど", 'd'), ("なにぬねの", 'n'), ("はひふへほ", 'h'), ("ばびぶべぼ", 'b'), ("ぱぴぷぺぽ", 'p'),
                ("まみむめも", 'm'), ("らりるれろ", 'r')
            })
            {
                for (var i = 0; i < row.Length; i++) result[row[i]] = new[] { $"{consonant}{Vowels[i]}" };
            }
            for (var i = 0; i < SmallVowels.Length; i++) result[SmallVowels[i]] = new[] { $"x{Vowels[i]}", $"l{Vowels[i]}" };
            for (var i = 0; i < SmallYs.Length; i++) result[SmallYs[i]] = new[] { $"xy{"auo"[i]}", $"ly{"auo"[i]}" };

            result['か'] = new[] { "ka", "ca" };
            result['く'] = new[] { "ku", "cu", "qu" };
            result['こ'] = new[] { "ko", "co" };
            result['し'] = new[] { "si", "shi", "ci" };
            result['せ'] = new[] { "se", "ce" };
            result['じ'] = new[] { "zi", "ji" };
            result['ち'] = new[] { "ti", "chi" };
            result['つ'] = new[] { "tu", "tsu" };
            result['ふ'] = new[] { "fu", "hu" };
            return result;
        }
    }
}
