using System;
using System.Linq;
using System.Text;

namespace DesktopLauncher.Infrastructure.Helpers
{
    /// <summary>
    /// 全角・半角などの表記をそろえるヘルパー
    /// </summary>
    public static class TextNormalizer
    {
        public static string Normalize(string text)
        {
            try
            {
                return text.Normalize(NormalizationForm.FormKC);
            }
            catch (ArgumentException)
            {
                // 絵文字の入力途中や壊れたファイル名など、文字として成立していない部分を取り除く
                return new string(text.Where(c => !char.IsSurrogate(c)).ToArray()).Normalize(NormalizationForm.FormKC);
            }
        }
    }
}
