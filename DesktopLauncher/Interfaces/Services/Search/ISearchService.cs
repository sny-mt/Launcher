using System.Collections.Generic;
using DesktopLauncher.Models;

namespace DesktopLauncher.Interfaces.Services.Search
{
    /// <summary>
    /// 検索サービスのインターフェース
    /// </summary>
    public interface ISearchService
    {
        /// <summary>
        /// アイテムを検索する（あいまい検索対応）
        /// </summary>
        /// <param name="items">検索対象のアイテム一覧</param>
        /// <param name="query">検索クエリ</param>
        /// <returns>マッチしたアイテム一覧（スコア順）</returns>
        IEnumerable<T> Search<T>(IEnumerable<T> items, string query) where T : ISearchable;
    }
}
