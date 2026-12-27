using System;
using CommunityToolkit.Mvvm.ComponentModel;
using DesktopLauncher.ViewModels.Base;

namespace DesktopLauncher.ViewModels
{
    /// <summary>
    /// 検索結果1行分のViewModel
    /// </summary>
    public partial class SearchResultViewModel : ViewModelBase
    {
        private const string X86Suffix = "(x86)";

        public SearchResultViewModel(LauncherItemViewModel item, CategoryViewModel? category)
        {
            Item = item;

            // 登録済みなら登録先のカテゴリ、それ以外は候補の種類を表示する
            var detail = category?.Name ?? item.Detail;
            Detail = item.Name.EndsWith(X86Suffix, StringComparison.OrdinalIgnoreCase) ? $"{detail}・32bit" : detail;
        }

        public LauncherItemViewModel Item { get; }

        public string Detail { get; }

        [ObservableProperty]
        private bool _isSelected;
    }
}
