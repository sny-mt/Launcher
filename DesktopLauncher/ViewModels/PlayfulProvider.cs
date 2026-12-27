using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Search;
using DesktopLauncher.Interfaces.Services.Shell;
using DesktopLauncher.Models.Enums;

namespace DesktopLauncher.ViewModels
{
    /// <summary>
    /// 検索欄のひとことと、隠しコマンドを作るクラス
    /// </summary>
    public class PlayfulProvider
    {
        private static readonly TimeSpan BreakTime = TimeSpan.FromMinutes(5);
        private const int ForgottenItemChoices = 3;

        private static readonly (string Luck, string Message)[] Fortunes =
        {
            ("大吉", "今日は何をやってもうまくいく日"),
            ("大吉", "後回しにしていたことが、すんなり片付きます"),
            ("中吉", "丁寧にやれば、いい結果がついてきます"),
            ("中吉", "思わぬところから助けが来そうです"),
            ("小吉", "午後から調子が上がってきます"),
            ("吉", "いつもどおりが一番の日"),
            ("吉", "早めに保存すると吉"),
            ("末吉", "休憩を多めにとると、運が開けます")
        };

        private readonly SearchCandidateProvider _candidateProvider;
        private readonly ITrayIconService _trayIconService;
        private readonly DispatcherTimer _breakTimer = new() { Interval = BreakTime };
        private readonly Random _random = new();

        public PlayfulProvider(SearchCandidateProvider candidateProvider, ITrayIconService trayIconService)
        {
            _candidateProvider = candidateProvider;
            _trayIconService = trayIconService;
            _breakTimer.Tick += (s, e) =>
            {
                _breakTimer.Stop();
                _trayIconService.Notify("休憩おわり", "5分たちました。ぼちぼち再開しましょう");
            };
        }

        /// <summary>
        /// 検索欄に薄く表示するひとことを、日時に合わせて選ぶ
        /// </summary>
        public string GetGreeting(DateTime now)
        {
            var greetings = GetGreetings(now);
            return greetings[_random.Next(greetings.Length)];
        }

        /// <summary>
        /// 検索語が隠しコマンドなら、その候補を作成する（違う場合はnull）
        /// </summary>
        /// <param name="open">アイテムを開く処理</param>
        /// <param name="say">メッセージを表示する処理</param>
        public LauncherItemViewModel? CreateSecretItem(
            string query, IReadOnlyCollection<LauncherItemViewModel> registeredItems, DateTime now,
            Action<LauncherItemViewModel> open, Action<string> say)
        {
            switch (TextNormalizer.Normalize(query).Trim())
            {
                case "おみくじ":
                    return CreateItem("おみくじを引く", "★", () => say(DrawFortune(registeredItems, now)));

                case "疲れた":
                case "つかれた":
                    return CreateItem("5分休みましょう", "☕", () =>
                    {
                        _breakTimer.Stop();
                        _breakTimer.Start();
                        say("5分後にお知らせします。画面から目を離して、ゆっくりどうぞ");
                    });

                case "ひま":
                case "暇":
                    var item = FindForgottenItem(registeredItems, now);
                    return item == null
                        ? CreateItem("登録したものは全部使っています。えらい！", "♪", () => say("たまには外を散歩するのもいいですよ"))
                        : CreateItem($"久しぶりに「{item.Name}」はどうですか？", "♪", () => open(item));

                default:
                    return null;
            }
        }

        private static string[] GetGreetings(DateTime now)
        {
            if (now.Hour < 5) return new[] { "まだやってるんですか", "夜ふかしですね", "そろそろ寝ませんか" };
            if (now.Hour < 11) return new[] { "おはようございます", "今日もよろしくお願いします", "まずは何から始めますか？" };
            if (now.Hour < 13) return new[] { "そろそろお昼ですね", "お昼は何にしますか？" };
            if (now.DayOfWeek == DayOfWeek.Friday && now.Hour >= 15) return new[] { "金曜日です。あと少し！", "週末が見えてきました" };
            if (now.Hour < 17) return new[] { "何を開きますか？", "いい調子ですか？", "おやつの時間も大事です" };
            if (now.Hour < 22) return new[] { "おつかれさまです", "今日もよくがんばりました" };
            return new[] { "まだやってるんですか", "無理しないでくださいね" };
        }

        private static string DrawFortune(IReadOnlyCollection<LauncherItemViewModel> items, DateTime now)
        {
            // 何度引いても、その日の結果は変わらない
            var random = CreateDailyRandom(now);
            var (luck, message) = Fortunes[random.Next(Fortunes.Length)];
            var names = items.OrderBy(x => x.Id, StringComparer.Ordinal).Select(x => x.Name).ToList();
            return names.Count == 0
                ? $"【{luck}】{message}"
                : $"【{luck}】{message}\nラッキーアプリ: {names[random.Next(names.Count)]}";
        }

        /// <summary>
        /// しばらく開いていないアイテムを選ぶ（同じ日は同じものを選ぶ）
        /// </summary>
        private static LauncherItemViewModel? FindForgottenItem(IEnumerable<LauncherItemViewModel> items, DateTime now)
        {
            var forgotten = items
                .Where(x => x.Model.LastLaunchedAt == null || x.Model.LastLaunchedAt < now.Date)
                .OrderBy(x => x.Model.LastLaunchedAt ?? DateTime.MinValue)
                .ThenBy(x => x.Id, StringComparer.Ordinal)
                .Take(ForgottenItemChoices)
                .ToList();
            return forgotten.Count == 0 ? null : forgotten[CreateDailyRandom(now).Next(forgotten.Count)];
        }

        private static Random CreateDailyRandom(DateTime now) => new((int)(now.Date.Ticks / TimeSpan.TicksPerDay) * 7919);

        private LauncherItemViewModel CreateItem(string name, string symbol, Action action)
        {
            var item = _candidateProvider.CreateItem(name, string.Empty, ItemType.Application, SearchSource.Secret);
            item.Action = action;
            item.Detail = "見つかっちゃった";
            item.Description = name;
            item.Icon = CreateSymbolIcon(symbol);
            return item;
        }

        private static ImageSource CreateSymbolIcon(string symbol)
        {
            var brush = Application.Current?.TryFindResource("AccentBrush") as Brush ?? Brushes.Gray;
            var text = new FormattedText(
                symbol, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Symbol"), 24, brush, 1);
            var icon = new DrawingImage(new GeometryDrawing(brush.CloneCurrentValue(), null, text.BuildGeometry(new Point())));
            icon.Freeze();
            return icon;
        }
    }
}
