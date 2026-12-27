using System;
using System.Drawing;
using System.Windows.Forms;
using DesktopLauncher.Interfaces.Services.Shell;

namespace DesktopLauncher.Services.Shell
{
    /// <summary>
    /// タスクトレイアイコンサービスの実装
    /// </summary>
    public class TrayIconService : ITrayIconService
    {
        private const string IconUri = "pack://application:,,,/DesktopLauncher;component/Resources/AppIcon.ico";

        private NotifyIcon? _notifyIcon;
        private ContextMenuStrip? _menu;
        private Icon? _icon;

        public event EventHandler? ShowRequested;
        public event EventHandler? ExitRequested;

        public void Show()
        {
            if (_notifyIcon != null) return;

            using (var stream = System.Windows.Application.GetResourceStream(new Uri(IconUri)).Stream)
            {
                _icon = new Icon(stream, SystemInformation.SmallIconSize);
            }

            _menu = new ContextMenuStrip();
            _menu.Items.Add("表示", null, (s, e) => ShowRequested?.Invoke(this, EventArgs.Empty));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("終了", null, (s, e) => ExitRequested?.Invoke(this, EventArgs.Empty));

            _notifyIcon = new NotifyIcon
            {
                Icon = _icon,
                Text = "Desktop Launcher",
                ContextMenuStrip = _menu,
                Visible = true
            };
            _notifyIcon.MouseClick += OnMouseClick;
        }

        public void Notify(string title, string message)
        {
            _notifyIcon?.ShowBalloonTip(5000, title, message, ToolTipIcon.None);
        }

        private void OnMouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Dispose()
        {
            if (_notifyIcon != null)
            {
                // 終了後にアイコンが残らないよう、先に非表示にする
                _notifyIcon.Visible = false;
                _notifyIcon.MouseClick -= OnMouseClick;
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }

            _menu?.Dispose();
            _menu = null;
            _icon?.Dispose();
            _icon = null;
        }
    }
}
