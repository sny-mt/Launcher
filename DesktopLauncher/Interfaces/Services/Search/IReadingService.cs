using System.Collections.Generic;
using System.Threading.Tasks;

namespace DesktopLauncher.Interfaces.Services.Search
{
    /// <summary>
    /// 漢字を含む名前の読みを取得するサービスのインターフェース
    /// </summary>
    public interface IReadingService
    {
        /// <summary>読み込み済みの読みを取得する（未取得、または取得できない場合はnull）</summary>
        string? GetReading(string text);

        /// <summary>まだ取得していない読みを裏で取得する</summary>
        /// <returns>新しく取得した読みがあればtrue</returns>
        Task<bool> LoadAsync(IEnumerable<string> texts);
    }
}
