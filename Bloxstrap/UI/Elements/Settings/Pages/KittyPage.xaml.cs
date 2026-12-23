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
            OverlayToggle.IsChecked = App.Settings.Prop.SpaceTabOverlay;
            OverlayToggle.Checked += (_, _) => { App.Settings.Prop.SpaceTabOverlay = true; App.Settings.Save(); Kitty.KittyOverlay.SetEnabled(true); };
            OverlayToggle.Unchecked += (_, _) => { App.Settings.Prop.SpaceTabOverlay = false; App.Settings.Save(); Kitty.KittyOverlay.SetEnabled(false); };

            AddAccountButton.Click += async (_, _) =>
            {
                AddAccountButton.IsEnabled = false;
                AccountsStatus.Text = "";
                var owner = Window.GetWindow(this);
                var account = owner == null ? null : await Kitty.KittyAccounts.LoginWithBrowser(owner);
                AccountsStatus.Text = account == null ? "login cancelled" : "saved @" + account.Name;
                AddAccountButton.IsEnabled = true;
                RenderAccounts();
            };

            OpenToolsButton.Click += (_, _) => Kitty.KittyOverlay.ShowTools("menu");
            Kitty.KittyAccounts.Changed += () => Dispatcher.BeginInvoke(() => { RenderAccounts(); RenderPicker(); });
            RenderAccounts();
            RenderPicker();
            RenderFavorites();
            FindServersButton.Click += async (_, _) => await FindServers();
            PlaceInput.KeyDown += async (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) await FindServers(); };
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

                var rejoin = new Wpf.Ui.Controls.Button
                {
                    Content = "rejoin",
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                rejoin.Click += async (_, _) =>
                {
                    rejoin.IsEnabled = false;
                    AccountsStatus.Text = "finding last server for @" + captured.Name;
                    var last = await Task.Run(() => Kitty.KittyServers.LastServerFor(captured.Id));
                    if (last == null)
                        AccountsStatus.Text = "no recent server for @" + captured.Name;
                    else
                    {
                        bool ok = await Kitty.KittyServers.JoinServer(captured, last.PlaceId, last.JobId);
                        AccountsStatus.Text = ok ? "rejoining @" + captured.Name : "rejoin failed: " + Kitty.KittyAccounts.LastLaunchError;
                    }
                    rejoin.IsEnabled = true;
                };
                Grid.SetColumn(rejoin, 3);
                row.Children.Add(rejoin);

                var friendsPanel = new StackPanel { Margin = new Thickness(48, 0, 0, 8), Visibility = Visibility.Collapsed };
                var friends = new Wpf.Ui.Controls.Button
                {
                    Content = "friends",
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                friends.Click += async (_, _) =>
                {
                    if (friendsPanel.Visibility == Visibility.Visible)
                    {
                        friendsPanel.Visibility = Visibility.Collapsed;
                        return;
                    }
                    friends.IsEnabled = false;
                    friendsPanel.Children.Clear();
                    friendsPanel.Children.Add(new TextBlock { Text = "checking friends in game", Opacity = 0.7 });
                    friendsPanel.Visibility = Visibility.Visible;
                    var list = await Kitty.KittyServers.FriendsInGame(captured);
                    RenderFriends(friendsPanel, captured, list);
                    friends.IsEnabled = true;
                };
                Grid.SetColumn(friends, 4);
                row.Children.Add(friends);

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
                Grid.SetColumn(delete, 5);
                row.Children.Add(delete);

                AccountsList.Children.Add(row);
                AccountsList.Children.Add(friendsPanel);
            }
        }
    
        private static Wpf.Ui.Controls.Button SmallButton(string text) => new()
        {
            Content = text,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };

        private void RenderFriends(StackPanel panel, Kitty.KittyAccount account, List<Kitty.KittyFriendInGame> list)
        {
            panel.Children.Clear();
            if (!list.Any())
            {
                panel.Children.Add(new TextBlock { Text = "no friends in game right now", Opacity = 0.7 });
                return;
            }
            foreach (var friend in list)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labels.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(friend.DisplayName) ? friend.Name : friend.DisplayName });
                labels.Children.Add(new TextBlock
                {
                    Text = "@" + friend.Name + (string.IsNullOrEmpty(friend.Location) ? "" : " · " + friend.Location),
                    Opacity = 0.7,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                row.Children.Add(labels);
                var join = SmallButton("join");
                var captured = friend;
                join.Click += async (_, _) =>
                {
                    join.IsEnabled = false;
                    bool ok = captured.PlaceId > 0 && captured.GameId.Length > 0
                        ? await Kitty.KittyServers.JoinServer(account, captured.PlaceId, captured.GameId)
                        : await Kitty.KittyServers.JoinFriend(account, captured.Id);
                    AccountsStatus.Text = ok ? "joining @" + captured.Name : "join failed: " + Kitty.KittyAccounts.LastLaunchError;
                    join.IsEnabled = true;
                };
                Grid.SetColumn(join, 1);
                row.Children.Add(join);
                panel.Children.Add(row);
            }
        }

        private void RenderPicker()
        {
            var accounts = Kitty.KittyAccounts.All();
            long selected = (ServerAccountPicker.SelectedItem as ComboBoxItem)?.Tag is long id ? id : Kitty.KittyAccounts.Current()?.Id ?? 0;
            ServerAccountPicker.Items.Clear();
            foreach (var account in accounts)
            {
                var item = new ComboBoxItem { Content = "@" + account.Name, Tag = account.Id };
                ServerAccountPicker.Items.Add(item);
                if (account.Id == selected) ServerAccountPicker.SelectedItem = item;
            }
            if (ServerAccountPicker.SelectedItem == null && ServerAccountPicker.Items.Count > 0)
                ServerAccountPicker.SelectedIndex = 0;
        }

        private Kitty.KittyAccount? PickedAccount()
        {
            long id = (ServerAccountPicker.SelectedItem as ComboBoxItem)?.Tag is long v ? v : 0;
            return Kitty.KittyAccounts.All().FirstOrDefault(a => a.Id == id) ?? Kitty.KittyAccounts.Current();
        }

        private int _search;

        private async Task FindServers()
        {
            long? placeId = Kitty.KittyServers.ParsePlace(PlaceInput.Text);
            if (placeId == null)
            {
                ServersStatus.Text = "paste a game link or place id";
                return;
            }
            var account = PickedAccount();
            if (account == null)
            {
                ServersStatus.Text = "add an account first";
                return;
            }
            int search = ++_search;
            FindServersButton.IsEnabled = false;
            ServersList.Children.Clear();
            ServersStatus.Text = "finding servers";
            var servers = await Kitty.KittyServers.Servers(placeId.Value, account.Cookie);
            string place = await Kitty.KittyServers.PlaceName(placeId.Value, account.Cookie);
            FindServersButton.IsEnabled = true;
            if (search != _search) return;
            if (!servers.Any())
            {
                ServersStatus.Text = "no open servers found";
                return;
            }
            var shown = servers.Take(25).ToList();
            ServersStatus.Text = (string.IsNullOrEmpty(place) ? "" : place.ToLowerInvariant() + " · ") + servers.Count + " servers, lowest ping first";
            var regions = new List<(Kitty.KittyServerInfo Server, TextBlock Label, Kitty.KittyFavorite Favorite)>();
            foreach (var server in shown)
            {
                var favorite = new Kitty.KittyFavorite { PlaceId = placeId.Value, JobId = server.JobId, Place = place };
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var region = new TextBlock { Text = "finding region", Opacity = 0.85 };
                labels.Children.Add(region);
                labels.Children.Add(new TextBlock
                {
                    Text = (server.Ping > 0 ? "ping " + server.Ping + " ms · " : "") + server.Playing + "/" + server.MaxPlayers + " players"
                        + (server.Fps > 0 ? " · " + Math.Round(server.Fps) + " server fps" : ""),
                    Opacity = 0.7
                });
                row.Children.Add(labels);
                var star = SmallButton(Kitty.KittyServers.IsFavorite(server.JobId) ? "saved" : "save");
                star.Click += (_, _) =>
                {
                    if (Kitty.KittyServers.IsFavorite(favorite.JobId))
                    {
                        Kitty.KittyServers.RemoveFavorite(favorite.JobId);
                        star.Content = "save";
                    }
                    else
                    {
                        Kitty.KittyServers.AddFavorite(favorite);
                        star.Content = "saved";
                    }
                    RenderFavorites();
                };
                Grid.SetColumn(star, 1);
                row.Children.Add(star);
                var join = SmallButton("join");
                var captured = server;
                join.Click += async (_, _) =>
                {
                    join.IsEnabled = false;
                    var picked = PickedAccount() ?? account;
                    bool ok = await Kitty.KittyServers.JoinServer(picked, placeId.Value, captured.JobId);
                    ServersStatus.Text = ok ? "joining as @" + picked.Name : "join failed: " + Kitty.KittyAccounts.LastLaunchError;
                    join.IsEnabled = true;
                };
                Grid.SetColumn(join, 2);
                row.Children.Add(join);
                ServersList.Children.Add(row);
                regions.Add((server, region, favorite));
            }
            foreach (var (server, label, favorite) in regions)
            {
                if (search != _search) return;
                string region = await Kitty.KittyServers.Region(account, placeId.Value, server.JobId);
                if (search != _search) return;
                label.Text = string.IsNullOrEmpty(region) ? "region unknown" : region;
                favorite.Region = region;
            }
        }

        private void RenderFavorites()
        {
            FavoritesList.Children.Clear();
            var favorites = Kitty.KittyServers.Favorites();
            if (!favorites.Any())
            {
                FavoritesList.Children.Add(new TextBlock { Text = "save a server to keep it here", Opacity = 0.7 });
                return;
            }
            foreach (var favorite in favorites)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labels.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(favorite.Place) ? "place " + favorite.PlaceId : favorite.Place.ToLowerInvariant() });
                labels.Children.Add(new TextBlock
                {
                    Text = (string.IsNullOrEmpty(favorite.Region) ? "" : favorite.Region + " · ") + "server " + favorite.JobId[..Math.Min(8, favorite.JobId.Length)],
                    Opacity = 0.7
                });
                row.Children.Add(labels);
                var remove = SmallButton("remove");
                var captured = favorite;
                remove.Click += (_, _) =>
                {
                    Kitty.KittyServers.RemoveFavorite(captured.JobId);
                    RenderFavorites();
                };
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                var join = SmallButton("join");
                join.Click += async (_, _) =>
                {
                    var picked = PickedAccount();
                    if (picked == null)
                    {
                        ServersStatus.Text = "add an account first";
                        return;
                    }
                    join.IsEnabled = false;
                    bool ok = await Kitty.KittyServers.JoinServer(picked, captured.PlaceId, captured.JobId);
                    ServersStatus.Text = ok ? "joining as @" + picked.Name : "join failed: " + Kitty.KittyAccounts.LastLaunchError;
                    join.IsEnabled = true;
                };
                Grid.SetColumn(join, 2);
                row.Children.Add(join);
                FavoritesList.Children.Add(row);
            }
        }
    }
}
