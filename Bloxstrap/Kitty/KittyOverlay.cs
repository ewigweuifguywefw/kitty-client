using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Web.WebView2.Wpf;

namespace Bloxstrap.Kitty
{
    public static class KittyOverlay
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int VK_SPACE = 0x20;
        private const int VK_TAB = 0x09;
        private const int VK_ESCAPE = 0x1B;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);
        [StructLayout(LayoutKind.Sequential)]
        private struct Msg { public IntPtr Hwnd; public uint Message; public IntPtr WParam; public IntPtr LParam; public uint Time; public int X; public int Y; }
        [DllImport("user32.dll")]
        private static extern int GetMessage(out Msg msg, IntPtr hWnd, uint min, uint max);
        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out Msg msg, IntPtr hWnd, uint min, uint max, uint remove);
        [DllImport("user32.dll")]
        private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        private static HookProc? _proc;
        private static IntPtr _hook = IntPtr.Zero;
        private static bool _spaceHeld;
        private static bool _tabHeld;
        private static bool _escapeHeld;
        private static KittyOverlayWindow? _window;
        private static bool _desiredOpen;
        private static Timer? _focusTimer;
        private static Timer? _retryTimer;
        private static Mutex? _ownerMutex;
        private static bool _ownsMutex;
        private static bool _wantEnabled;
        private static Thread? _hookThread;
        private static uint _hookThreadId;

        public static bool Enabled { get; private set; }

        public static void SetEnabled(bool enabled)
        {
            _wantEnabled = enabled;
            if (enabled)
            {
                TryInstall();
                if (_hook == IntPtr.Zero)
                    _retryTimer ??= new Timer(_ =>
                    {
                        if (!_wantEnabled || _hook != IntPtr.Zero)
                        {
                            _retryTimer?.Dispose();
                            _retryTimer = null;
                            return;
                        }
                        TryInstall();
                    }, null, 2000, 2000);
            }
            else
            {
                _retryTimer?.Dispose();
                _retryTimer = null;
                StopHookThread();
                Enabled = false;
                Hide();
            }
        }

        private static void StopHookThread()
        {
            uint id = _hookThreadId;
            if (id != 0)
                PostThreadMessage(id, 0x0012, IntPtr.Zero, IntPtr.Zero);
        }

        private static void TryInstall()
        {
            if (_hook != IntPtr.Zero) { Enabled = true; return; }
            if (_hookThread != null && _hookThread.IsAlive) return;
            var ready = new ManualResetEventSlim(false);
            _hookThread = new Thread(() =>
            {
                _ownerMutex ??= new Mutex(false, "kitty-overlay-owner");
                bool owner;
                try { owner = _ownerMutex.WaitOne(0); }
                catch (AbandonedMutexException) { owner = true; }
                if (!owner) { Enabled = false; ready.Set(); return; }
                _ownsMutex = true;
                PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
                _hookThreadId = GetCurrentThreadId();
                _proc = HookCallback;
                _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
                Enabled = _hook != IntPtr.Zero;
                ready.Set();
                if (Enabled)
                {
                    while (GetMessage(out Msg msg, IntPtr.Zero, 0, 0) > 0) { }
                }
                if (_hook != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hook);
                    _hook = IntPtr.Zero;
                }
                Enabled = false;
                _hookThreadId = 0;
                if (_ownsMutex)
                {
                    try { _ownerMutex.ReleaseMutex(); } catch { }
                    _ownsMutex = false;
                }
            }) { IsBackground = true, Name = "kitty-overlay-hook" };
            _hookThread.Start();
            ready.Wait(2000);
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                int vk = Marshal.ReadInt32(lParam);
                bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;

                if (vk == VK_SPACE)
                    _spaceHeld = down && (GetAsyncKeyState(VK_SPACE) & 0x8000) != 0;

                if (vk == VK_TAB && up)
                    _tabHeld = false;

                if (vk == VK_TAB && (GetAsyncKeyState(VK_SPACE) & 0x8000) != 0 && down)
                {
                    if (!_tabHeld && OverlayAllowed() && (_desiredOpen || ForegroundMode() != null))
                        Application.Current?.Dispatcher.BeginInvoke(Toggle);
                    _tabHeld = true;
                    return (IntPtr)1;
                }

                if (vk == VK_ESCAPE && up)
                    _escapeHeld = false;

                if (vk == VK_ESCAPE && down && _desiredOpen)
                {
                    if (!_escapeHeld)
                        Application.Current?.Dispatcher.BeginInvoke(Hide);
                    _escapeHeld = true;
                    return (IntPtr)1;
                }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        private static bool _allowedCache = true;
        private static DateTime _allowedCacheUtc = DateTime.MinValue;

        private static bool OverlayAllowed()
        {
            if ((DateTime.UtcNow - _allowedCacheUtc).TotalSeconds < 2)
                return _allowedCache;
            _allowedCacheUtc = DateTime.UtcNow;
            try
            {
                if (!Paths.Initialized) return _allowedCache = true;
                string file = Path.Combine(Paths.Base, "Settings.json");
                if (!File.Exists(file)) return _allowedCache = true;
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                return _allowedCache = !doc.RootElement.TryGetProperty("SpaceTabOverlay", out var v)
                    || v.ValueKind != JsonValueKind.False;
            }
            catch { return _allowedCache = true; }
        }

        public static string? ForegroundMode()
        {
            try
            {
                IntPtr hWnd = GetForegroundWindow();
                if (hWnd == IntPtr.Zero) return null;
                GetWindowThreadProcessId(hWnd, out uint pid);
                if ((int)pid == Environment.ProcessId)
                    return _window?.Mode ?? "menu";
                using var process = Process.GetProcessById((int)pid);
                string name = process.ProcessName;
                if (name.StartsWith("kitty", StringComparison.OrdinalIgnoreCase))
                    return _window?.Mode ?? "menu";
                if (name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                {
                    var frameTitle = new System.Text.StringBuilder(256);
                    GetWindowText(hWnd, frameTitle, frameTitle.Capacity);
                    string t = frameTitle.ToString();
                    string? originalFrame = t == "kitty" ? KittyTitle.OriginalTitle(hWnd) : t;
                    if (originalFrame == "Roblox" || string.IsNullOrEmpty(originalFrame))
                        return KittyLifecycle.RobloxRunning() ? "menu" : null;
                    return KittyLifecycle.RobloxRunning() ? "game" : null;
                }
                if (name.Equals("RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("RobloxPlayer", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("RobloxStudioBeta", StringComparison.OrdinalIgnoreCase))
                    return "game";
                if (name.Equals("Roblox", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("RobloxApp", StringComparison.OrdinalIgnoreCase))
                    return "menu";
                return null;
            }
            catch { return null; }
        }

        public static void Toggle()
        {
            if (_desiredOpen)
            {
                _desiredOpen = false;
                Hide();
            }
            else
            {
                _desiredOpen = true;
                Show(ForegroundMode() ?? "menu");
                _focusTimer ??= new Timer(_ => CheckFocus(), null, 1000, 1000);
            }
        }

        private static void CheckFocus()
        {
            try
            {
                if (!_desiredOpen || _window == null) return;
                string? mode = ForegroundMode();
                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (!_desiredOpen || _window == null) return;
                    if (mode == null)
                    {
                        if (_window.IsVisible) _window.Hide();
                    }
                    else if (!_window.IsVisible)
                    {
                        _window.Show();
                    }
                });
            }
            catch { }
        }

        public static void Show() => Show("game");

        public static void Show(string mode)
        {
            try { ShowInner(mode); } catch { }
        }

        private static void ShowInner(string mode)
        {
            if (_window != null && _window.Mode != mode)
            {
                _window.Close();
                _window = null;
            }
            _window ??= new KittyOverlayWindow(mode);
            _desiredOpen = true;
            _focusTimer ??= new Timer(_ => CheckFocus(), null, 1000, 1000);
            _window.Show();
            _window.Activate();
            _window.Focus();
        }

        public static void Hide()
        {
            _desiredOpen = false;
            _focusTimer?.Dispose();
            _focusTimer = null;
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(() => _window?.Hide());
                return;
            }
            _window?.Hide();
        }

        internal static void WindowClosed(KittyOverlayWindow window)
        {
            if (_window == window)
            {
                _window = null;
                _desiredOpen = false;
            }
        }
    }

    public class KittyOverlayWindow : Window
    {
        public string Mode { get; }
        private readonly WebView2 _web = new();

        public KittyOverlayWindow(string mode = "game")
        {
            Mode = mode;
            Title = "kitty";
            Icon = new BitmapImage(new Uri("pack://application:,,,/Resources/KittyLogo.png"));
            Width = 430;
            Height = 640;
            MinWidth = 340;
            MinHeight = 420;
            Topmost = true;
            ShowInTaskbar = false;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xff, 0x8f, 0xab));
            BorderThickness = new Thickness(1);
            _web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x08, 0x08, 0x0a);
            Background = new SolidColorBrush(Color.FromRgb(0x0d, 0x0d, 0x10));

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = new Border { Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x18)) };
            var headerGrid = new Grid();
            var title = new TextBlock
            {
                Text = "~$ kitty",
                Foreground = new SolidColorBrush(Color.FromRgb(0xff, 0x8f, 0xab)),
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 14,
                Margin = new Thickness(42, 8, 0, 0)
            };
            var close = new Button
            {
                Content = "x",
                Width = 34,
                Height = 34,
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = Brushes.Transparent,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0)
            };
            close.PreviewMouseLeftButtonDown += (_, e) => { e.Handled = true; KittyOverlay.Hide(); };
            var logo = new Image
            {
                Source = new BitmapImage(new Uri("pack://application:,,,/Resources/KittyLogo.png")),
                Width = 24,
                Height = 24,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(10, 5, 0, 0)
            };
            headerGrid.Children.Add(logo);
            headerGrid.Children.Add(title);
            headerGrid.Children.Add(close);
            header.Child = headerGrid;
            header.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not Button)
                    DragMove();
            };

            Grid.SetRow(header, 0);
            Grid.SetRow(_web, 1);
            grid.Children.Add(header);
            grid.Children.Add(_web);
            Content = grid;

            Loaded += async (_, _) => await InitWeb();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    KittyOverlay.Hide();
                }
            };
            Closed += (_, _) => KittyOverlay.WindowClosed(this);
        }

        private async Task InitWeb()
        {
            try
            {
                string dir = ExtractTools();
                await _web.EnsureCoreWebView2Async();
                _web.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "kitty.tools", dir, Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);
                _web.CoreWebView2.WebMessageReceived += OnWebMessage;
                SyncRobloxCookie();
                _web.Source = new Uri("https://kitty.tools/popup.html?mode=" + Mode);
            }
            catch
            {
            }
        }

        private void SyncRobloxCookie()
        {
            try
            {
                var current = KittyAccounts.Current();
                var manager = _web.CoreWebView2.CookieManager;
                if (current != null && !string.IsNullOrEmpty(current.Cookie))
                {
                    var cookie = manager.CreateCookie(".ROBLOSECURITY", current.Cookie, ".roblox.com", "/");
                    cookie.IsSecure = true;
                    cookie.IsHttpOnly = true;
                    manager.AddOrUpdateCookie(cookie);
                }
            }
            catch { }
        }

        private void Reply(long id, object? result)
        {
            try
            {
                string json = JsonSerializer.Serialize(new { id, result });
                _web.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch { }
        }

        private string _webCookie = "";
        private async Task RefreshWebCookie()
        {
            try {
                var cookies = await _web.CoreWebView2.CookieManager.GetCookiesAsync("https://www.roblox.com");
                var c = cookies.FirstOrDefault(x => x.Name == ".ROBLOSECURITY");
                if (c != null && !string.IsNullOrEmpty(c.Value)) _webCookie = c.Value;
            } catch { }
        }
        private async void OnWebMessage(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var root = doc.RootElement;
                long id = root.TryGetProperty("id", out var idEl) && idEl.TryGetInt64(out long parsed) ? parsed : 0;
                string type = root.TryGetProperty("type", out var typeEl) ? typeEl.GetString() ?? "" : "";

                switch (type)
                {
                    case "cookies.get":
                    {
                        await RefreshWebCookie();
                        var current = KittyAccounts.Current();
                        string cookieValue = !string.IsNullOrEmpty(_webCookie) ? _webCookie : (current?.Cookie ?? "");
                        Reply(id, string.IsNullOrEmpty(cookieValue)
                            ? null
                            : new { name = ".ROBLOSECURITY", value = cookieValue, domain = ".roblox.com", path = "/" });
                        break;
                    }
                    case "cookies.set":
                    {
                        string value = root.TryGetProperty("value", out var v) ? v.GetString() ?? "" : "";
                        var match = KittyAccounts.All().FirstOrDefault(a => a.Cookie == value);
                        if (match != null)
                            KittyAccounts.SetCurrent(match.Id);
                        SyncRobloxCookie();
                        Reply(id, new { ok = true });
                        break;
                    }
                    case "cookies.remove":
                        Reply(id, new { ok = true });
                        break;
                    case "alts.get":
                    {
                        var alts = KittyAccounts.All().Select(a => new
                        {
                            id = a.Id,
                            name = a.Name,
                            displayName = a.DisplayName,
                            avatar = a.Avatar,
                            cookie = a.Cookie
                        }).ToList();
                        Reply(id, alts);
                        break;
                    }
                    case "alts.set":
                    {
                        var accounts = new List<KittyAccount>();
                        if (root.TryGetProperty("alts", out var list))
                        {
                            foreach (var item in list.EnumerateArray())
                            {
                                accounts.Add(new KittyAccount
                                {
                                    Id = item.TryGetProperty("id", out var aid) && aid.TryGetInt64(out long av) ? av : 0,
                                    Name = item.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "",
                                    DisplayName = item.TryGetProperty("displayName", out var ad) ? ad.GetString() ?? "" : "",
                                    Avatar = item.TryGetProperty("avatar", out var aa) ? aa.GetString() ?? "" : "",
                                    Cookie = item.TryGetProperty("cookie", out var ac) ? ac.GetString() ?? "" : ""
                                });
                            }
                        }
                        KittyAccounts.ReplaceAll(accounts);
                        SyncRobloxCookie();
                        Reply(id, new { ok = true });
                        break;
                    }
                    case "account.launch":
                    {
                        long accountId = root.TryGetProperty("accountId", out var la) && la.TryGetInt64(out long lv) ? lv : 0;
                        var account = KittyAccounts.All().FirstOrDefault(a => a.Id == accountId);
                        if (account == null)
                        {
                            Reply(id, new { ok = false });
                        }
                        else
                        {
                            _ = KittyAccounts.Launch(account).ContinueWith(task =>
                                Dispatcher.BeginInvoke(() => Reply(id, new { ok = task.Result, error = KittyAccounts.LastLaunchError })));
                        }
                        break;
                    }
                    case "customize.set":
                    {
                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(KittyMods.CustomizePath)!);
                            if (root.TryGetProperty("theme", out var themeEl))
                                File.WriteAllText(KittyMods.CustomizePath, themeEl.GetRawText());
                            _ = Task.Run(() => KittyMods.ApplyToLatest());
                        }
                        catch { }
                        Reply(id, new { ok = true });
                        break;
                    }
                    case "fetch":
                    {
                        string url = root.TryGetProperty("url", out var fu) ? fu.GetString() ?? "" : "";
                        string method = root.TryGetProperty("method", out var fm) ? fm.GetString() ?? "GET" : "GET";
                        string? body = root.TryGetProperty("body", out var fb) && fb.ValueKind == JsonValueKind.String ? fb.GetString() : null;
                        string csrf = root.TryGetProperty("csrf", out var fc) ? fc.GetString() ?? "" : "";
                        string cookieOverride = root.TryGetProperty("cookie", out var fck) ? fck.GetString() ?? "" : "";
                        await RefreshWebCookie();
                        _ = HostFetch(url, method, body, csrf, !string.IsNullOrEmpty(cookieOverride) ? cookieOverride : _webCookie).ContinueWith(task =>
                            Dispatcher.BeginInvoke(() => Reply(id, task.Result)));
                        break;
                    }
                    case "open.external":
                    {
                        string url = root.TryGetProperty("url", out var ou) ? ou.GetString() ?? "" : "";
                        bool ok = Uri.TryCreate(url, UriKind.Absolute, out var uri)
                            && uri.Scheme == "https"
                            && (uri.Host == "www.roblox.com" || uri.Host == "roblox.com");
                        if (ok)
                        {
                            try { Process.Start(new ProcessStartInfo(uri!.ToString()) { UseShellExecute = true }); }
                            catch { ok = false; }
                        }
                        Reply(id, new { ok });
                        break;
                    }
                    case "server.current":
                        Reply(id, CurrentServer());
                        break;
                    default:
                        Reply(id, null);
                        break;
                }
            }
            catch { }
        }

        private static object? CurrentServer()
        {
            try
            {
                string dir = Path.Combine(Paths.LocalAppData, "Roblox\\logs");
                if (!Directory.Exists(dir)) return null;
                var file = new DirectoryInfo(dir).GetFiles()
                    .Where(x => x.Name.Contains("Player", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
                if (file == null) return null;
                string text;
                using (var fs = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    text = sr.ReadToEnd();
                var matches = System.Text.RegularExpressions.Regex.Matches(text, @"! Joining game '([0-9a-f\-]{36})' place ([0-9]+)");
                if (matches.Count == 0) return null;
                var m = matches[matches.Count - 1];
                return new { jobId = m.Groups[1].Value, placeId = long.Parse(m.Groups[2].Value) };
            }
            catch { return null; }
        }

        private static readonly HttpClient KittyHttp = new();

        private static async Task<object?> HostFetch(string url, string method, string? body, string csrf, string cookieOverride = "")
        {
            try
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    !(uri.Host.EndsWith(".roblox.com") || uri.Host == "roblox.com"))
                    return null;
                using var req = new HttpRequestMessage(new HttpMethod(method), uri);
                var current = KittyAccounts.Current();
                string cookieValue = !string.IsNullOrEmpty(cookieOverride) ? cookieOverride : (current?.Cookie ?? "");
                if (!string.IsNullOrEmpty(cookieValue))
                    req.Headers.TryAddWithoutValidation("Cookie", ".ROBLOSECURITY=" + cookieValue);
                if (!string.IsNullOrEmpty(csrf))
                    req.Headers.TryAddWithoutValidation("x-csrf-token", csrf);
                if (body != null)
                    req.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
                using var res = await KittyHttp.SendAsync(req);
                string text = await res.Content.ReadAsStringAsync();
                string? fresh = res.Headers.TryGetValues("x-csrf-token", out var vals) ? vals.FirstOrDefault() : null;
                return new { status = (int)res.StatusCode, text, csrf = fresh ?? "" };
            }
            catch { return null; }
        }

        private static string ExtractTools()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "kitty", "tools");
            Directory.CreateDirectory(dir);
            var asm = typeof(KittyOverlayWindow).Assembly;
            foreach (string name in asm.GetManifestResourceNames())
            {
                if (!name.Contains("KittyTools"))
                    continue;
                string file = name[(name.LastIndexOf("KittyTools") + "KittyTools".Length)..].TrimStart('.');
                if (string.IsNullOrEmpty(file))
                    continue;
                using Stream? src = asm.GetManifestResourceStream(name);
                if (src == null)
                    continue;
                using FileStream dst = File.Create(Path.Combine(dir, file));
                src.CopyTo(dst);
            }
            return dir;
        }
    }
}
