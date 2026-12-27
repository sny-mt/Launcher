using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DesktopLauncher.Infrastructure.Helpers;
using DesktopLauncher.Interfaces.Services.Search;

namespace DesktopLauncher.Services.Search
{
    /// <summary>
    /// Windowsの日本語解析機能で読みを取得するサービスの実装。
    /// 使えない環境では読みがないものとして扱い、通常の検索だけを行う。
    /// </summary>
    public class ReadingService : IReadingService
    {
        // Windowsの機能が一度に受け付ける最大の文字数
        private const int MaxLength = 100;
        private const int MaxEntries = 5000;

        private static readonly MethodInfo? GetWords = Type
            .GetType("Windows.Globalization.JapanesePhoneticAnalyzer, Windows.Globalization, ContentType=WindowsRuntime", false)?
            .GetMethod("GetWords", new[] { typeof(string) });

        private static readonly PropertyInfo? YomiText =
            GetWords?.ReturnType.GetGenericArguments().FirstOrDefault()?.GetProperty("YomiText");

        private readonly ConcurrentDictionary<string, string> _readings = new();

        public string? GetReading(string text)
        {
            return _readings.TryGetValue(text, out var reading) && reading.Length > 0 ? reading : null;
        }

        public Task<bool> LoadAsync(IEnumerable<string> texts)
        {
            if (GetWords == null || YomiText == null) return Task.FromResult(false);

            var targets = texts.Where(x => RomajiHelper.ContainsJapanese(x) && !_readings.ContainsKey(x)).Distinct().ToList();
            if (targets.Count == 0) return Task.FromResult(false);

            // この機能はSTAスレッドからしか呼び出せないため、専用のスレッドで実行する
            var completion = new TaskCompletionSource<bool>();
            var thread = new Thread(() =>
            {
                // ウィンドウのタイトルは際限なく増えるため、増えすぎたら取り直す
                if (_readings.Count > MaxEntries) _readings.Clear();

                foreach (var text in targets)
                {
                    _readings[text] = Read(text);
                }
                completion.SetResult(true);
            })
            {
                IsBackground = true,
                Name = "Reading"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completion.Task;
        }

        private static string Read(string text)
        {
            try
            {
                var input = text.Length > MaxLength ? text.Substring(0, MaxLength) : text;
                var words = (IEnumerable)GetWords!.Invoke(null, new object[] { input });
                var reading = new StringBuilder();
                // Cast<object>()を通すと型のないCOMオブジェクトとして渡され、読みを取得できない
                foreach (var word in words)
                {
                    reading.Append((string)YomiText!.GetValue(word));
                }
                return reading.ToString();
            }
            catch (Exception ex)
            {
                // 読みを取得できなくても、表記での検索は使えるようにする
                Debug.WriteLine($"GetReading failed: {ex.Message}");
                return string.Empty;
            }
        }
    }
}
