using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Bloxstrap.Kitty
{
    public static class KittyLoading
    {
        private static Window? _window;

        public static void Show()
        {
            try
            {
                if (_window != null) return;
                var pink = new SolidColorBrush(Color.FromRgb(0xff, 0x8f, 0xab));
                var canvas = new Canvas { Width = 220, Height = 64 };
                var line = new Rectangle { Width = 180, Height = 3, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(Color.FromRgb(0x3a, 0x2a, 0x31)) };
                Canvas.SetLeft(line, 20); Canvas.SetTop(line, 44);
                canvas.Children.Add(line);
                var cat = new TextBlock { Text = "ᓚᘏᗢ", FontSize = 26, Foreground = pink, FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol") };
                Canvas.SetLeft(cat, 8); Canvas.SetTop(cat, 8);
                canvas.Children.Add(cat);
                var run = new DoubleAnimation(8, 178, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                cat.BeginAnimation(Canvas.LeftProperty, run);
                var bob = new DoubleAnimation(8, 2, TimeSpan.FromMilliseconds(180)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                cat.BeginAnimation(Canvas.TopProperty, bob);
                _window = new Window
                {
                    Title = "kitty", Width = 240, Height = 92, WindowStyle = WindowStyle.None,
                    AllowsTransparency = true, Background = Brushes.Transparent,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                    Content = new Border
                    {
                        CornerRadius = new CornerRadius(18),
                        Background = new SolidColorBrush(Color.FromRgb(0x0a, 0x0a, 0x0c)),
                        BorderBrush = pink, BorderThickness = new Thickness(1),
                        Child = canvas
                    }
                };
                _window.Show();
            }
            catch { }
        }

        public static void Close()
        {
            try { _window?.Close(); } catch { }
            _window = null;
        }
    }
}
