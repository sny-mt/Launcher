namespace DesktopLauncher.Interfaces.Services.Shell
{
    /// <summary>
    /// スタートアップ登録サービスのインターフェース
    /// </summary>
    public interface IStartupService
    {
        /// <summary>
        /// スタートアップが有効かどうか
        /// </summary>
        bool IsEnabled { get; }

        /// <summary>
        /// スタートアップの有効/無効を設定する
        /// </summary>
        /// <param name="enable">有効にする場合はtrue</param>
        void SetEnabled(bool enable);

        /// <summary>
        /// 自動起動を示す引数がない旧形式の登録を、現在の形式に更新する
        /// </summary>
        void UpgradeRegistration();
    }
}
