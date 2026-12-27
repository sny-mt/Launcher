namespace DesktopLauncher.Interfaces.Services.Search
{
    /// <summary>
    /// 検索語と選択したアイテムの対応を学習するサービスのインターフェース
    /// </summary>
    public interface ISearchHistoryService
    {
        /// <summary>検索語でアイテムが選ばれたことを記録する</summary>
        void Record(string query, string itemKey);

        /// <summary>学習結果に基づく加点を取得する（学習していない場合は0）</summary>
        int GetBoost(string query, string itemKey);
    }
}
