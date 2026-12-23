using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Bloxstrap.Kitty
{
    public class KittyAccount
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string Avatar { get; set; } = "";
        public string Cookie { get; set; } = "";
    }

    public static class KittyAccounts
    {
        private class StoredAccount
        {
            public long Id { get; set; }
            public string Name { get; set; } = "";
            public string DisplayName { get; set; } = "";
            public string Avatar { get; set; } = "";
            public string CookieProtected { get; set; } = "";
        }

        private class Store
        {
            public long CurrentId { get; set; }
            public List<StoredAccount> Accounts { get; set; } = new();
        }

        private static readonly object _lock = new();
        private static Store? _store;
        private static DateTime _storeWriteUtc;
        private static HttpListener? _listener;
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

        public static event Action? Changed;
        public static string PairingCode { get; private set; } = "";

        private static string Dir => Path.Combine(Paths.LocalAppData, "kitty");
        private static string FilePath => Path.Combine(Dir, "accounts.json");

        private static Store Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    DateTime writeUtc = File.GetLastWriteTimeUtc(FilePath);
                    if (_store == null || writeUtc != _storeWriteUtc)
                    {
                        _store = JsonSerializer.Deserialize<Store>(File.ReadAllText(FilePath)) ?? new Store();
                        _storeWriteUtc = writeUtc;
                    }
                }
                else if (_store == null)
                    _store = new Store();
            }
            catch
            {
                _store ??= new Store();
            }
            return _store;
        }

        private static void Save()
        {
            Directory.CreateDirectory(Dir);
            string tmp = FilePath + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_store ?? Load(), new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
            _storeWriteUtc = File.GetLastWriteTimeUtc(FilePath);
        }

        public static List<KittyAccount> All()
        {
            lock (_lock)
            {
                return Load().Accounts.Select(a => new KittyAccount
                {
                    Id = a.Id,
                    Name = a.Name,
                    DisplayName = a.DisplayName,
                    Avatar = a.Avatar,
                    Cookie = Unprotect(a.CookieProtected)
                }).ToList();
            }
        }

        public static KittyAccount? Current()
        {
            lock (_lock)
            {
                var all = All();
                return all.FirstOrDefault(a => a.Id == Load().CurrentId) ?? all.FirstOrDefault();
            }
        }

        public static void SetCurrent(long id)
        {
            lock (_lock)
            {
                Load().CurrentId = id;
                Save();
            }
            Changed?.Invoke();
        }

        public static void Upsert(KittyAccount account)
        {
            lock (_lock)
            {
                var store = Load();
                if (account.Id <= 0) return;
                store.Accounts.RemoveAll(a => a.Id == account.Id);
                store.Accounts.Insert(0, new StoredAccount
                {
                    Id = account.Id,
                    Name = account.Name,
                    DisplayName = account.DisplayName,
                    Avatar = account.Avatar,
                    CookieProtected = Protect(account.Cookie)
                });
                if (store.CurrentId == 0)
                    store.CurrentId = account.Id;
                Save();
            }
            Changed?.Invoke();
        }

        public static void ReplaceAll(List<KittyAccount> accounts)
        {
            lock (_lock)
            {
                var store = Load();
                store.Accounts = accounts.Where(a => a.Id > 0 && !string.IsNullOrEmpty(a.Cookie)).GroupBy(a => a.Id).Select(g => g.First()).Select(a => new StoredAccount
                {
                    Id = a.Id,
                    Name = a.Name,
                    DisplayName = a.DisplayName,
                    Avatar = a.Avatar,
                    CookieProtected = Protect(a.Cookie)
                }).ToList();
                if (!store.Accounts.Any(a => a.Id == store.CurrentId))
                    store.CurrentId = store.Accounts.FirstOrDefault()?.Id ?? 0;
                Save();
            }
            Changed?.Invoke();
        }

        public static void Delete(long id)
        {
            lock (_lock)
            {
                var store = Load();
                store.Accounts.RemoveAll(a => a.Id == id);
                if (store.CurrentId == id)
                    store.CurrentId = store.Accounts.FirstOrDefault()?.Id ?? 0;
                Save();
            }
            Changed?.Invoke();
        }

        private static HttpRequestMessage Req(HttpMethod method, string url, string cookie)
        {
            var req = new HttpRequestMessage(method, url);
            req.Headers.TryAddWithoutValidation("Cookie", ".ROBLOSECURITY=" + cookie);
            req.Headers.TryAddWithoutValidation("Referer", "https://www.roblox.com/");
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            return req;
        }

        public static async Task<KittyAccount?> Validate(string cookie)
        {
            try
            {
                using var res = await _http.SendAsync(Req(HttpMethod.Get, "https://users.roblox.com/v1/users/authenticated", cookie));
                if (!res.IsSuccessStatusCode)
                    return null;
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                var root = doc.RootElement;
                var account = new KittyAccount
                {
                    Id = root.GetProperty("id").GetInt64(),
                    Name = root.GetProperty("name").GetString() ?? "",
                    DisplayName = root.TryGetProperty("displayName", out var dn) ? dn.GetString() ?? "" : "",
                    Cookie = cookie
                };
                account.Avatar = await AvatarUrl(account.Id);
                return account;
            }
            catch
            {
                return null;
            }
        }

        public static async Task<string> AvatarUrl(long id)
        {
            try
            {
                string url = $"https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds={id}&size=150x150&format=Png&isCircular=false";
                using var doc = JsonDocument.Parse(await _http.GetStringAsync(url));
                var first = doc.RootElement.GetProperty("data")[0];
                return first.TryGetProperty("imageUrl", out var img) ? img.GetString() ?? "" : "";
            }
            catch
            {
                return "";
            }
        }

        public static string LastLaunchError { get; private set; } = "";

        public static async Task<string?> AuthTicket(string cookie, KittyAccount? account = null)
        {
            string? csrf = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                using var req = Req(HttpMethod.Post, "https://auth.roblox.com/v1/authentication-ticket/", cookie);
                req.Headers.TryAddWithoutValidation("Origin", "https://www.roblox.com");
                if (csrf != null)
                    req.Headers.TryAddWithoutValidation("x-csrf-token", csrf);
                req.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                using var res = await _http.SendAsync(req);
                if (account != null && res.Headers.TryGetValues("Set-Cookie", out var setCookies))
                {
                    foreach (string header in setCookies)
                    {
                        var match = Regex.Match(header, @"\.ROBLOSECURITY=([^;]+)");
                        if (match.Success && match.Groups[1].Value.Length > 100)
                        {
                            account.Cookie = match.Groups[1].Value;
                            Upsert(account);
                        }
                    }
                }
                if (res.Headers.TryGetValues("rbx-authentication-ticket", out var values))
                {
                    string? ticket = values.FirstOrDefault();
                    if (!string.IsNullOrEmpty(ticket))
                        return ticket;
                }
                if (res.Headers.TryGetValues("x-csrf-token", out var tokens))
                {
                    csrf = tokens.FirstOrDefault();
                    continue;
                }
                LastLaunchError = (int)res.StatusCode == 401 || (int)res.StatusCode == 403
                    ? "session dead, log in again"
                    : "launch ticket failed (" + (int)res.StatusCode + ")";
                return null;
            }
            LastLaunchError = "launch ticket failed, try again";
            return null;
        }

        public static async Task<bool> Launch(KittyAccount account, Func<long, string>? placeLauncher = null)
        {
            LastLaunchError = "";
            if (string.IsNullOrEmpty(account.Cookie))
            {
                LastLaunchError = "no session saved, log in again";
                return false;
            }
            var validated = await Validate(account.Cookie);
            if (validated == null)
            {
                LastLaunchError = "session dead, log in again";
                return false;
            }
            if (validated.Id != account.Id)
            {
                Delete(account.Id);
                Upsert(validated);
                account = validated;
            }
            string? ticket = await AuthTicket(account.Cookie, account);
            if (string.IsNullOrEmpty(ticket))
            {
                if (string.IsNullOrEmpty(LastLaunchError))
                    LastLaunchError = "launch ticket failed, try again";
                return false;
            }
            if (App.Settings.Prop.MultiInstance) KittyMultiInstance.Start();
            KittyMods.ApplyToLatest();
            SetCurrent(account.Id);
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long tracker = RandomNumberGenerator.GetInt32(10000000, 200000000);
            string uri = placeLauncher == null
                ? $"roblox-player:1+launchmode:app+gameinfo:{ticket}+launchtime:{now}+browsertrackerid:{tracker}+robloxLocale:en_us+gameLocale:en_us+channel:"
                : $"roblox-player:1+launchmode:play+gameinfo:{ticket}+launchtime:{now}+placelauncherurl:{Uri.EscapeDataString(placeLauncher(tracker))}+browsertrackerid:{tracker}+robloxLocale:en_us+gameLocale:en_us+channel:";
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                LastLaunchError = "could not open the game: " + ex.Message;
                return false;
            }
        }


        public static async Task<List<string>> ImportFromRobloxApp()
        {
            var imported = new List<string>();
            var cookies = new HashSet<string>();
            try
            {
                var datFiles = new List<string>();
                foreach (string root in new[] { Path.Combine(Paths.LocalAppData, "Roblox"), Path.Combine(Paths.LocalAppData, "Packages") })
                {
                    try { if (Directory.Exists(root)) datFiles.AddRange(Directory.EnumerateFiles(root, "RobloxCookies.dat", SearchOption.AllDirectories)); } catch { }
                }
                foreach (string dat in datFiles)
                {
                    byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(dat), null, DataProtectionScope.CurrentUser);
                    string text = Encoding.UTF8.GetString(plain);
                    foreach (Match m in Regex.Matches(text, @"_\|WARNING:[^|\s]+\|_[A-Za-z0-9._\-+/=]{100,}"))
                        cookies.Add(m.Value);
                    foreach (Match m in Regex.Matches(text, @"\.ROBLOSECURITY=([^;\s]+)"))
                        if (m.Groups[1].Value.Length > 100) cookies.Add(m.Groups[1].Value);
                }
            }
            catch { }
            foreach (string folder in new[]
            {
                Path.Combine(Paths.LocalAppData, "Roblox", "UniversalApp", "WebView2"),
                Path.Combine(Paths.LocalAppData, "Roblox", "RobloxStudio", "WebView2"),
                Path.Combine(Paths.LocalAppData, "Roblox", "UniversalApp", "EBWebView"),
                Path.Combine(Paths.LocalAppData, "Roblox", "LocalStorage")
            })
            {
                if (!Directory.Exists(folder)) continue;
                try
                {
                    var env = await CoreWebView2Environment.CreateAsync(null, folder);
                    var web = new WebView2();
                    var host = new Window { Width = 1, Height = 1, Left = -10000, Top = -10000, ShowInTaskbar = false, Content = web };
                    host.Show();
                    await web.EnsureCoreWebView2Async(env);
                    var jar = await web.CoreWebView2.CookieManager.GetCookiesAsync("https://www.roblox.com");
                    foreach (var c in jar)
                        if (c.Name == ".ROBLOSECURITY" && c.Value.Length > 100)
                            cookies.Add(c.Value);
                    host.Close();
                    web.Dispose();
                }
                catch { }
            }
            foreach (string cookie in cookies)
            {
                var account = await Validate(cookie);
                if (account == null) continue;
                Upsert(account);
                if (!imported.Contains(account.Name))
                    imported.Add(account.Name);
            }
            return imported;
        }

        public static async Task<KittyAccount?> LoginWithBrowser(Window owner)
        {
            var tcs = new TaskCompletionSource<KittyAccount?>();
            string profile = Path.Combine(Dir, "login-" + Guid.NewGuid().ToString("N"));
            var web = new WebView2();
            var window = new Window
            {
                Title = "kitty",
                Width = 520,
                Height = 720,
                Owner = owner,
                Content = web,
                Background = System.Windows.Media.Brushes.Black
            };
            bool done = false;
            window.Closed += (_, _) =>
            {
                if (!done)
                    tcs.TrySetResult(null);
                try { Directory.Delete(profile, true); } catch { }
            };
            window.Show();
            try
            {
                var env = await CoreWebView2Environment.CreateAsync(null, profile);
                await web.EnsureCoreWebView2Async(env);
                web.CoreWebView2.Navigate("https://www.roblox.com/login");
                while (!done)
                {
                    await Task.Delay(1200);
                    if (!window.IsVisible)
                        break;
                    var cookies = await web.CoreWebView2.CookieManager.GetCookiesAsync("https://www.roblox.com");
                    var session = cookies.FirstOrDefault(c => c.Name == ".ROBLOSECURITY");
                    if (session == null || string.IsNullOrEmpty(session.Value))
                        continue;
                    var account = await Validate(session.Value);
                    if (account == null)
                        continue;
                    done = true;
                    Upsert(account);
                    if (App.Settings.Prop.MultiInstance) KittyMultiInstance.Start();
            KittyMods.ApplyToLatest();
            SetCurrent(account.Id);
                    tcs.TrySetResult(account);
                    window.Close();
                }
            }
            catch
            {
                tcs.TrySetResult(null);
                try { window.Close(); } catch { }
            }
            return await tcs.Task;
        }

        public static void StopZenListener()
        {
            try { _listener?.Stop(); } catch { }
            try { _listener?.Close(); } catch { }
            _listener = null;
        }

        public static void StartZenListener()
        {
            if (_listener != null)
                return;
            if (string.IsNullOrEmpty(PairingCode))
                PairingCode = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            try
            {
                _listener = new HttpListener();
                _listener.Prefixes.Add("http://127.0.0.1:8766/");
                _listener.Start();
                _ = Task.Run(ListenLoop);
            }
            catch
            {
                _listener = null;
            }
        }

        private static async Task ListenLoop()
        {
            while (_listener is { IsListening: true })
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch { break; }
                _ = Task.Run(() => HandleImport(ctx));
            }
        }

        private static async Task HandleImport(HttpListenerContext ctx)
        {
            var res = ctx.Response;
            res.Headers["Access-Control-Allow-Origin"] = "*";
            res.Headers["Access-Control-Allow-Headers"] = "content-type, x-kitty-pair";
            res.Headers["Access-Control-Allow-Methods"] = "POST, OPTIONS";
            try
            {
                if (ctx.Request.HttpMethod == "OPTIONS")
                {
                    res.StatusCode = 204;
                    res.Close();
                    return;
                }
                if (ctx.Request.Url?.AbsolutePath != "/import" || ctx.Request.HttpMethod != "POST")
                {
                    await Reply(res, 404, "{\"error\":\"not found\"}");
                    return;
                }
                if (ctx.Request.Headers["x-kitty-pair"] != PairingCode)
                {
                    await Reply(res, 403, "{\"error\":\"wrong pairing code\"}");
                    return;
                }
                string body;
                using (var reader = new StreamReader(ctx.Request.InputStream))
                    body = await reader.ReadToEndAsync();
                using var doc = JsonDocument.Parse(body);
                int imported = 0;
                if (doc.RootElement.TryGetProperty("accounts", out var list))
                {
                    foreach (var item in list.EnumerateArray())
                    {
                        string cookie = item.TryGetProperty("cookie", out var c) ? c.GetString() ?? "" : "";
                        if (string.IsNullOrEmpty(cookie))
                            continue;
                        var account = await Validate(cookie);
                        if (account == null)
                            continue;
                        Upsert(account);
                        imported++;
                    }
                }
                await Reply(res, 200, "{\"imported\":" + imported + "}");
            }
            catch
            {
                try { await Reply(res, 500, "{\"error\":\"import failed\"}"); } catch { }
            }
        }

        private static async Task Reply(HttpListenerResponse res, int status, string json)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            res.StatusCode = status;
            res.ContentType = "application/json";
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes);
            res.Close();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int cbData;
            public IntPtr pbData;
        }

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptProtectData(ref DataBlob pDataIn, string? szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

        private static string Protect(string plain)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(plain);
            var input = new DataBlob { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
            Marshal.Copy(bytes, 0, input.pbData, bytes.Length);
            var output = new DataBlob();
            try
            {
                if (!CryptProtectData(ref input, "kitty", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref output))
                    return "";
                byte[] result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return Convert.ToBase64String(result);
            }
            finally
            {
                Marshal.FreeHGlobal(input.pbData);
                if (output.pbData != IntPtr.Zero)
                    LocalFree(output.pbData);
            }
        }

        private static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored))
                return "";
            byte[] bytes;
            try { bytes = Convert.FromBase64String(stored); }
            catch { return ""; }
            var input = new DataBlob { cbData = bytes.Length, pbData = Marshal.AllocHGlobal(bytes.Length) };
            Marshal.Copy(bytes, 0, input.pbData, bytes.Length);
            var output = new DataBlob();
            try
            {
                if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, ref output))
                    return "";
                byte[] result = new byte[output.cbData];
                Marshal.Copy(output.pbData, result, 0, output.cbData);
                return Encoding.UTF8.GetString(result);
            }
            finally
            {
                Marshal.FreeHGlobal(input.pbData);
                if (output.pbData != IntPtr.Zero)
                    LocalFree(output.pbData);
            }
        }
    }
}
