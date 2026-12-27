using System;
using System.Collections.Generic;

namespace DesktopLauncher.Interfaces.Services.Search
{
    /// <summary>
    /// 検索対象の種類
    /// </summary>
    public enum SearchSource
    {
        /// <summary>利用者が登録したアイテム</summary>
        Registered,

        /// <summary>自動検出したインストール済みアプリ</summary>
        InstalledApp,

        /// <summary>開いているウィンドウ</summary>
        OpenWindow,

        /// <summary>最近使ったファイル・フォルダー</summary>
        RecentFile,

        /// <summary>カテゴリのアイテムをまとめて開く</summary>
        CategorySet,

        /// <summary>検索語として直接入力されたURLやパス</summary>
        DirectInput,

        /// <summary>検索語をWebで検索する</summary>
        WebSearch,

        /// <summary>隠しコマンド</summary>
        Secret
    }

    /// <summary>
    /// 検索できるもの
    /// </summary>
    public interface ISearchable
    {
        string Name { get; }

        SearchSource Source { get; }

        /// <summary>名前以外で検索に使う文字列（パスやアプリ名など）</summary>
        IReadOnlyList<string> SearchAliases { get; }

        /// <summary>選択を学習するときの識別子</summary>
        string HistoryKey { get; }

        bool IsFavorite { get; }

        int LaunchCount { get; }

        DateTime? LastUsedAt { get; }
    }
}
