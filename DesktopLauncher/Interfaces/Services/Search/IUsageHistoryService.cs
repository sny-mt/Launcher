using System;
using System.Collections.Generic;

namespace DesktopLauncher.Interfaces.Services.Search
{
    /// <summary>
    /// いつ、何の次に、何を開いたかを学習するサービスのインターフェース
    /// </summary>
    public interface IUsageHistoryService
    {
        /// <summary>アイテムを開いたことを記録する</summary>
        /// <param name="itemKey">開いたアイテム</param>
        /// <param name="contextKey">開く直前に使っていたアプリ（分からない場合はnull）</param>
        void Record(string itemKey, string? contextKey, DateTime now);

        /// <summary>次に開かれる見込みを、アイテムごとに0～1で取得する（実績のないものは含まない）</summary>
        IReadOnlyDictionary<string, double> GetLikelihoods(string? contextKey, DateTime now);
    }
}
