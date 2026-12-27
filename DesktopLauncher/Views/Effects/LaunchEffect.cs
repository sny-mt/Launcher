using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace DesktopLauncher.Views.Effects
{
    /// <summary>
    /// アイテムを開いた瞬間の演出（アイコンが跳ねて、光の粒が散る）
    /// </summary>
    public static class LaunchEffect
    {
        private const int ParticleCount = 12;
        private const int MaxElements = 60;
        private const double PopScale = 1.7;
        private static readonly Duration PopDuration = TimeSpan.FromMilliseconds(220);
        private static readonly Duration ParticleDuration = TimeSpan.FromMilliseconds(350);
        private static readonly Random Random = new();

        /// <summary>
        /// 指定した画像の位置で演出を再生する。再生が終わった要素は自動で取り除く
        /// </summary>
        public static void Play(Canvas layer, Image icon, Brush brush)
        {
            // Windowsの設定でアニメーションを切っている場合は再生しない
            if (!SystemParameters.ClientAreaAnimation || layer.Children.Count > MaxElements) return;
            if (!icon.IsVisible || icon.ActualWidth <= 0 || !icon.IsDescendantOf((Visual)layer.Parent)) return;

            var center = icon.TransformToVisual(layer).Transform(new Point(icon.ActualWidth / 2, icon.ActualHeight / 2));

            // 粒の上にアイコンが重なるように、先に粒を追加する
            for (var i = 0; i < ParticleCount; i++)
            {
                AddParticle(layer, center, icon.ActualWidth, 2 * Math.PI * (i + Random.NextDouble() * 0.6) / ParticleCount, brush);
            }
            AddPop(layer, center, icon);
        }

        private static void AddPop(Canvas layer, Point center, Image icon)
        {
            var scale = new ScaleTransform(1, 1);
            var pop = new Image
            {
                Source = icon.Source,
                Width = icon.ActualWidth,
                Height = icon.ActualHeight,
                RenderTransform = scale,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            Place(layer, pop, center);

            var grow = CreateAnimation(1, PopScale, PopDuration);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            FadeOut(layer, pop, PopDuration);
        }

        private static void AddParticle(Canvas layer, Point center, double iconSize, double angle, Brush brush)
        {
            var size = 3 + Random.NextDouble() * 4;
            var distance = iconSize * (0.9 + Random.NextDouble() * 0.7);
            var move = new TranslateTransform();
            var particle = new Ellipse { Width = size, Height = size, Fill = brush, RenderTransform = move };
            Place(layer, particle, center);

            move.BeginAnimation(TranslateTransform.XProperty, CreateAnimation(0, Math.Cos(angle) * distance, ParticleDuration));
            move.BeginAnimation(TranslateTransform.YProperty, CreateAnimation(0, Math.Sin(angle) * distance, ParticleDuration));
            FadeOut(layer, particle, ParticleDuration);
        }

        private static void Place(Canvas layer, FrameworkElement element, Point center)
        {
            Canvas.SetLeft(element, center.X - element.Width / 2);
            Canvas.SetTop(element, center.Y - element.Height / 2);
            layer.Children.Add(element);
        }

        private static void FadeOut(Canvas layer, UIElement element, Duration duration)
        {
            var fade = new DoubleAnimation(1, 0, duration) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            fade.Completed += (s, e) => layer.Children.Remove(element);
            element.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private static DoubleAnimation CreateAnimation(double from, double to, Duration duration)
        {
            return new DoubleAnimation(from, to, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        }
    }
}
