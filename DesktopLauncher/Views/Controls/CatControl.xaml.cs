using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DesktopLauncher.Views.Controls
{
    /// <summary>
    /// ウィンドウの隅で寝ている猫。設定で有効にしたときだけ表示する。
    /// 表示中ずっと描画し続けると負荷になるため、動くのは数秒に一度、短い間だけにする
    /// </summary>
    public partial class CatControl : UserControl
    {
        private const double SleepingHeadOffset = 4;
        private static readonly TimeSpan AwakeTime = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(8);

        private readonly DispatcherTimer _sleepTimer = new() { Interval = AwakeTime };
        private readonly DispatcherTimer _idleTimer = new() { Interval = IdleInterval };

        public CatControl()
        {
            InitializeComponent();
            _sleepTimer.Tick += (s, e) => Sleep();
            _idleTimer.Tick += (s, e) => MoveSlightly();
            IsVisibleChanged += OnIsVisibleChanged;
        }

        public bool IsAwake { get; private set; }

        /// <summary>
        /// ランチャーが開かれたときの反応
        /// </summary>
        public void Greet(DateTime now)
        {
            if (!IsVisible) return;

            WakeUp();
            var isLate = now.Hour >= 22 || now.Hour < 5;
            if (isLate)
            {
                Yawn();
            }
            else
            {
                TwitchEars();
            }
        }

        /// <summary>
        /// アイテムが開かれたときの反応
        /// </summary>
        public void Cheer()
        {
            if (!IsVisible) return;

            WakeUp();
            Animate(CatMove, TranslateTransform.YProperty, 0.35, 0, -7, 0);
            BeHappy();
        }

        private void Cat_Click(object sender, RoutedEventArgs e)
        {
            WakeUp();
            TwitchEars();
            BeHappy();
            Say("♪");
        }

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            // 見えない間は何もしない
            if (IsVisible)
            {
                _idleTimer.Start();
            }
            else
            {
                _idleTimer.Stop();
                Sleep();
            }
        }

        private void WakeUp()
        {
            _sleepTimer.Stop();
            _sleepTimer.Start();
            SetAwake(true);
        }

        private void Sleep()
        {
            _sleepTimer.Stop();
            SetAwake(false);
        }

        private void SetAwake(bool isAwake)
        {
            IsAwake = isAwake;
            ShowEyes(isAwake ? OpenEyes : ClosedEyes);
            HeadMove.Y = isAwake ? 0 : SleepingHeadOffset;
        }

        private void ShowEyes(UIElement eyes)
        {
            foreach (var candidate in new UIElement[] { OpenEyes, ClosedEyes, HappyEyes })
            {
                candidate.Visibility = candidate == eyes ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void MoveSlightly()
        {
            if (IsAwake)
            {
                SwingTail();
                return;
            }

            // 寝息
            Animate(BodyScale, ScaleTransform.ScaleYProperty, 1.8, 1, 1.05, 1);
            Say("z");
        }

        private void TwitchEars()
        {
            Animate(LeftEarTurn, RotateTransform.AngleProperty, 0.5, 0, -14, 0, -10, 0);
            Animate(RightEarTurn, RotateTransform.AngleProperty, 0.5, 0, 14, 0, 10, 0);
        }

        private void SwingTail(Action? completed = null)
        {
            Animate(TailTurn, RotateTransform.AngleProperty, 0.9, completed, 0, 16, -6, 10, 0);
        }

        /// <summary>
        /// しっぽを振る間、目を細める
        /// </summary>
        private void BeHappy()
        {
            ShowEyes(HappyEyes);
            SwingTail(() => SetAwake(IsAwake));
        }

        private void Yawn()
        {
            // あくびの間は目を閉じる
            ShowEyes(ClosedEyes);
            Animate(MouthScale, ScaleTransform.ScaleXProperty, 1.6, 0, 1, 1, 0);
            Animate(MouthScale, ScaleTransform.ScaleYProperty, 1.6, () => SetAwake(IsAwake), 0, 1, 1, 0);
        }

        private void Say(string text)
        {
            Bubble.Text = text;
            Animate(Bubble, OpacityProperty, 1.8, 0, 1, 1, 0);
            Animate(BubbleMove, TranslateTransform.YProperty, 1.8, 6, 0, -4);
        }

        private static void Animate(IAnimatable target, DependencyProperty property, double seconds, params double[] values)
        {
            Animate(target, property, seconds, null, values);
        }

        /// <summary>
        /// 値を順に変化させ、終わったら元の値に戻す
        /// </summary>
        private static void Animate(
            IAnimatable target, DependencyProperty property, double seconds, Action? completed, params double[] values)
        {
            // Windowsの設定でアニメーションを切っている場合は動かさない
            if (!SystemParameters.ClientAreaAnimation)
            {
                completed?.Invoke();
                return;
            }

            var animation = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(seconds),
                FillBehavior = FillBehavior.Stop
            };
            for (var i = 0; i < values.Length; i++)
            {
                animation.KeyFrames.Add(new EasingDoubleKeyFrame(
                    values[i], KeyTime.FromPercent((double)i / (values.Length - 1)), new SineEase { EasingMode = EasingMode.EaseInOut }));
            }
            if (completed != null) animation.Completed += (s, e) => completed();
            target.BeginAnimation(property, animation);
        }
    }
}
