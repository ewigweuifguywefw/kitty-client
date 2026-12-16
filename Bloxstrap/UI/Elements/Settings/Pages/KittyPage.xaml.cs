using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Bloxstrap.UI.Elements.Settings.Pages
{
    public partial class KittyPage
    {
        public KittyPage()
        {
            InitializeComponent();
            MultiInstanceToggle.IsChecked = Kitty.KittyMultiInstance.Enabled;
            MultiInstanceToggle.Checked += (_, _) => Kitty.KittyMultiInstance.SetEnabled(true);
            MultiInstanceToggle.Unchecked += (_, _) => Kitty.KittyMultiInstance.SetEnabled(false);
            OverlayToggle.IsChecked = Kitty.KittyOverlay.Enabled;
            OverlayToggle.Checked += (_, _) => Kitty.KittyOverlay.SetEnabled(true);
            OverlayToggle.Unchecked += (_, _) => Kitty.KittyOverlay.SetEnabled(false);

            Kitty.KittyAccounts.StartZenListener();
            PairingText.Text = string.IsNullOrEmpty(Kitty.KittyAccounts.PairingCode)
                ? ""
                : "zen pairing code " + Kitty.KittyAccounts.PairingCode;

            AddAccountButton.Click += async (_, _) =>
            {
                AddAccountButton.IsEnabled = false;
                AccountsStatus.Text = "log in in the window that opened";
                var owner = Window.GetWindow(this);
                var account = owner == null ? null : await Kitty.KittyAccounts.LoginWithBrowser(owner);
                AccountsStatus.Text = account == null ? "login cancelled" : "saved @" + account.Name;
                AddAccountButton.IsEnabled = true;
                RenderAccounts();
            };

            OpenToolsButton.Click += (_, _) => Kitty.KittyOverlay.Show("menu");
            Kitty.KittyAccounts.Changed += () => Dispatcher.BeginInvoke(RenderAccounts);
            RenderAccounts();
            _ = ImportAppAccounts();
        }

        private async Task ImportAppAccounts()
        {
            try
            {
                var imported = await Kitty.KittyAccounts.ImportFromRobloxApp();
                if (imported.Count > 0)
                    AccountsStatus.Text = "imported " + string.Join(", ", imported.Select(n => "@" + n));
                RenderAccounts();
            }
            catch { }
        }

        private void RenderAccounts()
        {
            AccountsList.Children.Clear();
            var accounts = Kitty.KittyAccounts.All();
            var current = Kitty.KittyAccounts.Current();
            if (!accounts.Any())
            {
                AccountsStatus.Text = "no accounts yet";
                return;
            }

            foreach (var account in accounts)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                if (!string.IsNullOrEmpty(account.Avatar))
                {
                    var img = new Image
                    {
                        Width = 42,
                        Height = 42,
                        Source = new BitmapImage(new Uri(account.Avatar))
                    };
                    Grid.SetColumn(img, 0);
                    row.Children.Add(img);
                }

                var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labels.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(account.DisplayName) ? account.Name : account.DisplayName,
                    FontSize = 14
                });
                labels.Children.Add(new TextBlock
                {
                    Text = "@" + account.Name + (current?.Id == account.Id ? " · current" : ""),
                    Opacity = 0.7
                });
                Grid.SetColumn(labels, 1);
                row.Children.Add(labels);

                var launch = new Wpf.Ui.Controls.Button
                {
                    Content = "launch",
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var captured = account;
                launch.Click += async (_, _) =>
                {
                    launch.IsEnabled = false;
                    AccountsStatus.Text = "launching @" + captured.Name;
                    bool ok = await Kitty.KittyAccounts.Launch(captured);
                    AccountsStatus.Text = ok ? "launched @" + captured.Name : "launch failed: " + Kitty.KittyAccounts.LastLaunchError;
                    launch.IsEnabled = true;
                    RenderAccounts();
                };
                Grid.SetColumn(launch, 2);
                row.Children.Add(launch);

                var delete = new Wpf.Ui.Controls.Button
                {
                    Content = "delete",
                    VerticalAlignment = VerticalAlignment.Center
                };
                delete.Click += (_, _) =>
                {
                    Kitty.KittyAccounts.Delete(captured.Id);
                    RenderAccounts();
                };
                Grid.SetColumn(delete, 3);
                row.Children.Add(delete);

                AccountsList.Children.Add(row);
            }
        }
    }
}
