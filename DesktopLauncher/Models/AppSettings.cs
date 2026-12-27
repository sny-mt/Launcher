using System.Windows.Input;
using DesktopLauncher.Models.Enums;
using Newtonsoft.Json;

namespace DesktopLauncher.Models
{
    /// <summary>
    /// アプリケーション設定
    /// </summary>
    public class AppSettings
    {
        /// <summary>
        /// ホットキー - 修飾キー（Alt, Ctrl, Shift, Win）
        /// </summary>
        public ModifierKeys HotkeyModifiers { get; set; } = ModifierKeys.Alt;

        /// <summary>
        /// ホットキー - キー
        /// </summary>
        public Key HotkeyKey { get; set; } = Key.Space;

        /// <summary>
        /// テーマ
        /// </summary>
        public Theme Theme { get; set; } = Theme.Dark;

        /// <summary>
        /// テーマカラー
        /// </summary>
        public ThemeColor ThemeColor { get; set; } = ThemeColor.Blue;

        /// <summary>
        /// ウィンドウの透明度 (0.0=不透明 - 0.7=透明)
        /// </summary>
        public double WindowOpacity { get; set; } = 0.1;

        /// <summary>
        /// タイルサイズ
        /// </summary>
        public TileSize TileSize { get; set; } = TileSize.Medium;

        /// <summary>
        /// フォントサイズ (8-16)
        /// </summary>
        public double FontSize { get; set; } = 11.0;

        /// <summary>
        /// フォント名
        /// </summary>
        public string FontFamily { get; set; } = "Yu Gothic UI";

        /// <summary>
        /// アイコンサイズ (24-64)
        /// </summary>
        public double IconSize { get; set; } = 32.0;

        /// <summary>
        /// Windows起動時に自動起動
        /// </summary>
        public bool StartWithWindows { get; set; } = false;

        /// <summary>
        /// Windows起動時の自動起動では、ウィンドウを表示せずトレイに格納する
        /// </summary>
        public bool StartMinimized { get; set; } = true;

        /// <summary>
        /// アイテム起動後にウィンドウを隠す
        /// </summary>
        /// <remarks>
        /// 以前は設定が動作に反映されておらず、初期値のtrueが "HideAfterLaunch" として保存されていた。
        /// 利用者が選んだ値ではないため、別名で保存して古い値を引き継がない。
        /// </remarks>
        [JsonProperty("HideWindowAfterLaunch")]
        public bool HideAfterLaunch { get; set; } = false;

        /// <summary>
        /// 開いているウィンドウを検索対象にする
        /// </summary>
        public bool SearchOpenWindows { get; set; } = true;

        /// <summary>
        /// 最近使ったファイルを検索対象にする
        /// </summary>
        public bool SearchRecentFiles { get; set; } = true;

        /// <summary>
        /// 何も入力していないときに、次に開きそうなものを表示する
        /// </summary>
        public bool ShowSuggestions { get; set; } = true;

        /// <summary>
        /// 検索結果の最後に「Webで検索」を表示する
        /// </summary>
        public bool ShowWebSearch { get; set; } = true;

        /// <summary>
        /// 起動の演出、検索欄のひとこと、隠しコマンドを有効にする
        /// </summary>
        public bool EnablePlayfulTouches { get; set; } = true;

        /// <summary>
        /// ウィンドウの隅に猫を表示する
        /// </summary>
        public bool ShowCat { get; set; } = false;

        /// <summary>
        /// ウィンドウを常に最前面に表示するか（ピンのボタンで切り替える）
        /// </summary>
        public bool StayOnTop { get; set; } = true;

        /// <summary>
        /// カスタムテーマ - ベースカラー（背景色）HEX形式
        /// </summary>
        public string CustomBaseColor { get; set; } = "#1E1E1E";

        /// <summary>
        /// カスタムテーマ - テキストカラー HEX形式
        /// </summary>
        public string CustomTextColor { get; set; } = "#FFFFFF";

        /// <summary>
        /// カスタムテーマ - アクセントカラー HEX形式
        /// </summary>
        public string CustomAccentColor { get; set; } = "#0078D4";
    }
}
