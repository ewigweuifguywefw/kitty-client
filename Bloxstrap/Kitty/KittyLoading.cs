using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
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
                var canvas = new Canvas { Width = 300, Height = 44 };
                var line = new Rectangle { Width = 300, Height = 4, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(Color.FromRgb(0x3a, 0x2a, 0x31)) };
                Canvas.SetLeft(line, 0); Canvas.SetTop(line, 34); canvas.Children.Add(line);
                var cat = new TextBlock { Text = "\u155a\u160f\u15e2", FontSize = 24, Foreground = pink, FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol") };
                Canvas.SetLeft(cat, 0); Canvas.SetTop(cat, 0); canvas.Children.Add(cat);
                cat.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(0, 262, TimeSpan.FromMilliseconds(1100)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
                cat.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(2, 0, TimeSpan.FromMilliseconds(180)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                var grid = new Grid { Margin = new Thickness(16) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var logo = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Resources/KittyLogo.png")), Width = 48, Height = 48, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 0, 0) };
                var stack = new StackPanel { Margin = new Thickness(16, 8, 0, 0) };
                stack.Children.Add(new TextBlock { Text = "starting kitty", FontSize = 20, Foreground = Brushes.White, FontFamily = new System.Windows.Media.FontFamily("Consolas") });
                stack.Children.Add(canvas);
                Grid.SetColumn(logo, 0); Grid.SetColumn(stack, 1);
                grid.Children.Add(logo); grid.Children.Add(stack);
                _window = new Window { Title = "kitty", Width = 420, Height = 160, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = false, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize, Content = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(0x0a, 0x0a, 0x0c)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x3a, 0x2a, 0x31)), BorderThickness = new Thickness(1), Child = grid } };
                _window.Show();
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
                timer.Tick += (_, _) => { timer.Stop(); Close(); };
                timer.Start();
            } catch { }
        }
        public static void Close() { try { _window?.Close(); } catch { } _window = null; }
    }
}
