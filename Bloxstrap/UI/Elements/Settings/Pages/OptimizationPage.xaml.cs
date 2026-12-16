using System.Windows;
using System.Windows.Controls;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    public partial class OptimizationPage
    {
        private Kitty.KittyOptimization.OptSettings _s = Kitty.KittyOptimization.LoadSettings();

        public OptimizationPage()
        {
            InitializeComponent();
            Kitty.KittyOptimization.StartProcessWatcher();
            Build();
        }

        private void Apply()
        {
            Kitty.KittyOptimization.Apply(_s);
            Status.Text = "applied, takes effect next launch";
        }

        private Border Card(string title, UIElement body)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = title, FontSize = 15, Margin = new Thickness(0, 0, 0, 8) });
            stack.Children.Add(body);
            return new Border
            {
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2a, 0x2a, 0x32)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 8),
                Child = stack
            };
        }

        private StackPanel Row(string label, UIElement control)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(text, 0);
            Grid.SetColumn(control, 1);
            grid.Children.Add(text);
            grid.Children.Add(control);
            var wrap = new StackPanel();
            wrap.Children.Add(grid);
            return wrap;
        }

        private Wpf.Ui.Controls.ToggleSwitch Toggle(bool value, Action<bool> set)
        {
            var toggle = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = value };
            toggle.Checked += (_, _) => { set(true); Apply(); };
            toggle.Unchecked += (_, _) => { set(false); Apply(); };
            return toggle;
        }

        private ComboBox Choice(string[] options, string current, Action<string> set)
        {
            var box = new ComboBox { Width = 160, ItemsSource = options, SelectedItem = options.Contains(current) ? current : options[0] };
            box.SelectionChanged += (_, _) =>
            {
                if (box.SelectedItem is string value)
                {
                    set(value);
                    Apply();
                }
            };
            return box;
        }

        private StackPanel NumberRow(string label, int value, Action<int> set)
        {
            var box = new Wpf.Ui.Controls.TextBox { Width = 90, Text = value.ToString() };
            box.LostFocus += (_, _) =>
            {
                if (int.TryParse(box.Text, out int parsed))
                {
                    set(parsed);
                    Apply();
                }
            };
            return Row(label, box);
        }

        private void Build()
        {
            Root.Children.Clear();
            _s = Kitty.KittyOptimization.LoadSettings();

            var presets = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (string preset in new[] { "max fps", "balanced", "pretty" })
            {
                var button = new Wpf.Ui.Controls.Button
                {
                    Content = preset,
                    Margin = new Thickness(0, 0, 8, 0),
                    Appearance = _s.Preset == preset ? Wpf.Ui.Common.ControlAppearance.Primary : Wpf.Ui.Common.ControlAppearance.Secondary
                };
                string captured = preset;
                button.Click += (_, _) =>
                {
                    Kitty.KittyOptimization.ApplyPreset(captured);
                    Status.Text = captured + " applied, takes effect next launch";
                    Build();
                };
                presets.Children.Add(button);
            }
            Root.Children.Add(Card("presets", presets));

            var fps = new StackPanel();
            fps.Children.Add(NumberRow("fps cap, 0 = default", _s.FpsCap, v => _s.FpsCap = v));
            fps.Children.Add(NumberRow("graphics quality lock 1-10, 0 = auto", _s.GraphicsQuality, v => _s.GraphicsQuality = Math.Clamp(v, 0, 10)));
            fps.Children.Add(Row("lighting", Choice(new[] { "default", "voxel", "shadowmap", "future" }, _s.Lighting, v => _s.Lighting = v)));
            fps.Children.Add(NumberRow("texture quality 0-3, -1 = default", _s.TextureQuality, v => _s.TextureQuality = Math.Clamp(v, -1, 3)));
            fps.Children.Add(NumberRow("mesh quality 0-3, -1 = default", _s.MeshQuality, v => _s.MeshQuality = Math.Clamp(v, -1, 3)));
            fps.Children.Add(Row("shadows", Toggle(_s.Shadows, v => _s.Shadows = v)));
            fps.Children.Add(Row("particles", Toggle(_s.Particles, v => _s.Particles = v)));
            fps.Children.Add(NumberRow("render distance, 0 = default", _s.RenderDistance, v => _s.RenderDistance = Math.Max(0, v)));
            fps.Children.Add(Row("debloat", Toggle(_s.Debloat, v => _s.Debloat = v)));
            Root.Children.Add(Card("rendering", fps));

            var system = new StackPanel();
            system.Children.Add(Row("process priority", Choice(new[] { "normal", "above normal", "high", "below normal" }, _s.Priority, v => _s.Priority = v)));
            system.Children.Add(Row("all cores affinity", Toggle(_s.AffinityAllCores, v => _s.AffinityAllCores = v)));
            system.Children.Add(Row("high performance gpu", Toggle(_s.GpuPreference, v => _s.GpuPreference = v)));
            system.Children.Add(Row("disable fullscreen optimizations", Toggle(_s.FullscreenOptimizationsOff, v => _s.FullscreenOptimizationsOff = v)));
            system.Children.Add(Row("raw mouse input", Toggle(_s.RawMouse, v => _s.RawMouse = v)));
            system.Children.Add(Row("network flags", Toggle(_s.NetworkFlags, v => _s.NetworkFlags = v)));
            var cache = new Wpf.Ui.Controls.Button { Content = "clear cache" };
            cache.Click += (_, _) =>
            {
                long freed = Kitty.KittyOptimization.ClearCache();
                Status.Text = "cleared " + (freed / 1024 / 1024) + " mb";
            };
            system.Children.Add(cache);
            Root.Children.Add(Card("system", system));

            var games = new StackPanel();
            var profiles = Kitty.KittyOptimization.LoadProfiles();
            foreach (var profile in profiles)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
                row.Children.Add(new TextBlock
                {
                    Text = (string.IsNullOrEmpty(profile.Name) ? profile.PlaceId.ToString() : profile.Name) + " · " + profile.Preset,
                    Width = 260,
                    VerticalAlignment = VerticalAlignment.Center
                });
                var apply = new Wpf.Ui.Controls.Button { Content = "apply", Margin = new Thickness(0, 0, 6, 0) };
                var captured = profile;
                apply.Click += (_, _) =>
                {
                    Kitty.KittyOptimization.ApplyGameProfile(captured);
                    Status.Text = "profile applied, takes effect next launch";
                    Build();
                };
                var delete = new Wpf.Ui.Controls.Button { Content = "delete" };
                delete.Click += (_, _) =>
                {
                    var list = Kitty.KittyOptimization.LoadProfiles();
                    list.RemoveAll(p => p.PlaceId == captured.PlaceId);
                    Kitty.KittyOptimization.SaveProfiles(list);
                    Build();
                };
                row.Children.Add(apply);
                row.Children.Add(delete);
                games.Children.Add(row);
            }
            var addRow = new StackPanel { Orientation = Orientation.Horizontal };
            var placeBox = new Wpf.Ui.Controls.TextBox { Width = 150, PlaceholderText = "place id", Margin = new Thickness(0, 0, 6, 0) };
            var nameBox = new Wpf.Ui.Controls.TextBox { Width = 150, PlaceholderText = "name", Margin = new Thickness(0, 0, 6, 0) };
            var presetBox = new ComboBox { Width = 120, ItemsSource = new[] { "max fps", "balanced", "pretty" }, SelectedIndex = 1, Margin = new Thickness(0, 0, 6, 0) };
            var add = new Wpf.Ui.Controls.Button { Content = "add" };
            add.Click += (_, _) =>
            {
                if (!long.TryParse(placeBox.Text, out long placeId))
                {
                    Status.Text = "place id needs to be a number";
                    return;
                }
                var list = Kitty.KittyOptimization.LoadProfiles();
                list.RemoveAll(p => p.PlaceId == placeId);
                list.Add(new Kitty.KittyGameProfile
                {
                    PlaceId = placeId,
                    Name = nameBox.Text.Trim(),
                    Preset = presetBox.SelectedItem as string ?? "balanced"
                });
                Kitty.KittyOptimization.SaveProfiles(list);
                Build();
            };
            addRow.Children.Add(placeBox);
            addRow.Children.Add(nameBox);
            addRow.Children.Add(presetBox);
            addRow.Children.Add(add);
            games.Children.Add(addRow);
            Root.Children.Add(Card("per-game profiles", games));
        }
    }
}
