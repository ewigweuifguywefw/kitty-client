using System.Net.NetworkInformation;

namespace Bloxstrap.Kitty
{
    public sealed class KittyServerInfo
    {
        public string JobId { get; set; } = "";
        public int Playing { get; set; }
        public int MaxPlayers { get; set; }
        public int Ping { get; set; }
        public double Fps { get; set; }
    }

    public sealed class KittyFriendInGame
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public long PlaceId { get; set; }
        public string GameId { get; set; } = "";
        public string Location { get; set; } = "";
    }

    public sealed class KittyFavorite
    {
        public long PlaceId { get; set; }
        public string JobId { get; set; } = "";
        public string Place { get; set; } = "";
        public string Region { get; set; } = "";
        public long AddedUnix { get; set; }
    }

    public sealed class KittyLogSession
    {
        public long PlaceId { get; set; }
        public string JobId { get; set; } = "";
        public string Address { get; set; } = "";
        public long UserId { get; set; }
        public DateTime JoinedUtc { get; set; }
        public DateTime FirstJoinedUtc { get; set; }
        public bool InGame { get; set; }
        public string LogFile { get; set; } = "";
    }

    public static class KittyServers
    {
        private const string JoiningPattern = @"! Joining game '([0-9a-f\-]{36})' place ([0-9]+) at ([0-9\.]+)";
        private const string UniversePattern = @"universeid:([0-9]+).*userid:([0-9]+)";
        private const string UdmuxPattern = @"UDMUX Address = ([0-9\.]+), Port = [0-9]+";
        private const string JoinedEntry = "[FLog::Network] Replicator created: ";
        private const string DisconnectedEntry = "[FLog::Network] Time to disconnect replication data:";
        private const string LeavingEntry = "[FLog::SingleSurfaceApp] leaveUGCGameInternal";

        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
        private static readonly SemaphoreSlim _regionGate = new(1, 1);
        private static readonly Dictionary<string, string> _regionByJob = new();
        private static readonly Dictionary<string, string> _regionByIp = new();
        private static readonly Dictionary<string, (DateTime At, int Ping)> _apiPing = new();
        private static readonly object _favLock = new();

        private static string KittyDir => Path.Combine(Paths.LocalAppData, "kitty");
        private static string FavoritesPath => Path.Combine(KittyDir, "favorites.json");
        private static string LogsDir => Path.Combine(Paths.LocalAppData, "Roblox", "logs");

        public static long? ParsePlace(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string text = input.Trim();
            var match = Regex.Match(text, @"(?:games/|placeId=)([0-9]+)", RegexOptions.IgnoreCase);
            if (match.Success && long.TryParse(match.Groups[1].Value, out long fromLink)) return fromLink;
            return long.TryParse(text, out long id) && id > 0 ? id : null;
        }

        private static DateTime Stamp(string line)
        {
            int comma = line.IndexOf(',');
            if (comma > 0 && DateTime.TryParse(line[..comma], CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var at))
                return at;
            return DateTime.MinValue;
        }

        private static string ReadShared(string file)
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            return sr.ReadToEnd();
        }

        private static List<KittyLogSession> ReadJoins(string file)
        {
            var joins = new List<KittyLogSession>();
            string text;
            try { text = ReadShared(file); }
            catch { return joins; }
            KittyLogSession? pending = null;
            KittyLogSession? last = null;
            DateTime first = DateTime.MinValue;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Contains("! Joining game '"))
                {
                    var m = Regex.Match(line, JoiningPattern);
                    if (!m.Success) continue;
                    pending = new KittyLogSession
                    {
                        JobId = m.Groups[1].Value,
                        PlaceId = long.Parse(m.Groups[2].Value),
                        Address = m.Groups[3].Value,
                        JoinedUtc = Stamp(line),
                        LogFile = file
                    };
                    if (last != null) pending.UserId = last.UserId;
                    last = pending;
                    joins.Add(pending);
                    continue;
                }
                if (last == null) continue;
                if (pending != null && line.Contains("userid:"))
                {
                    var m = Regex.Match(line, UniversePattern);
                    if (m.Success) pending.UserId = long.Parse(m.Groups[2].Value);
                }
                else if (pending != null && line.Contains("UDMUX Address = "))
                {
                    var m = Regex.Match(line, UdmuxPattern);
                    if (m.Success) pending.Address = m.Groups[1].Value;
                }
                else if (pending != null && line.Contains(JoinedEntry))
                {
                    pending.InGame = true;
                    pending.JoinedUtc = Stamp(line);
                    if (first == DateTime.MinValue) first = pending.JoinedUtc;
                    pending.FirstJoinedUtc = first;
                }
                else if (line.Contains(DisconnectedEntry) || line.Contains(LeavingEntry))
                {
                    last.InGame = false;
                    if (line.Contains(LeavingEntry)) first = DateTime.MinValue;
                    pending = null;
                }
            }
            return joins;
        }

        private static IEnumerable<FileInfo> PlayerLogs(int max)
        {
            try
            {
                if (!Directory.Exists(LogsDir)) return Enumerable.Empty<FileInfo>();
                return new DirectoryInfo(LogsDir).GetFiles("*.log")
                    .Where(f => f.Name.Contains("Player", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(max)
                    .ToList();
            }
            catch { return Enumerable.Empty<FileInfo>(); }
        }

        public static KittyLogSession? CurrentSession(string? logFile)
        {
            string? file = !string.IsNullOrEmpty(logFile) && File.Exists(logFile)
                ? logFile
                : PlayerLogs(1).FirstOrDefault()?.FullName;
            if (file == null) return null;
            return ReadJoins(file).LastOrDefault();
        }

        public static KittyLogSession? LastServerFor(long userId)
        {
            foreach (var file in PlayerLogs(40))
            {
                var match = ReadJoins(file.FullName).LastOrDefault(j => j.UserId == userId && j.JobId.Length > 0);
                if (match != null) return match;
            }
            return null;
        }

        private static string PlaceLauncher(long tracker, string query) =>
            $"https://assetgame.roblox.com/game/PlaceLauncher.ashx?request={query}&browserTrackerId={tracker}";

        public static Task<bool> JoinServer(KittyAccount account, long placeId, string jobId) =>
            KittyAccounts.Launch(account, tracker => PlaceLauncher(tracker,
                $"RequestGameJob&placeId={placeId}&gameId={jobId}&isPlayTogetherGame=false"));

        public static Task<bool> JoinFriend(KittyAccount account, long friendId) =>
            KittyAccounts.Launch(account, tracker => PlaceLauncher(tracker, $"RequestFollowUser&userId={friendId}"));

        private static HttpRequestMessage Req(HttpMethod method, string url, string cookie, string? json = null, string? csrf = null, string? agent = null)
        {
            var req = new HttpRequestMessage(method, url);
            if (!string.IsNullOrEmpty(cookie))
                req.Headers.TryAddWithoutValidation("Cookie", ".ROBLOSECURITY=" + cookie);
            req.Headers.TryAddWithoutValidation("Referer", "https://www.roblox.com/");
            req.Headers.TryAddWithoutValidation("Origin", "https://www.roblox.com");
            req.Headers.TryAddWithoutValidation("User-Agent", agent ?? "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            if (!string.IsNullOrEmpty(csrf))
                req.Headers.TryAddWithoutValidation("x-csrf-token", csrf);
            if (json != null)
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            return req;
        }

        private static async Task<JsonDocument?> Send(HttpMethod method, string url, string cookie, object? body = null, string? agent = null)
        {
            string? json = body == null ? null : JsonSerializer.Serialize(body);
            string? csrf = null;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                using var req = Req(method, url, cookie, json, csrf, agent);
                using var res = await _http.SendAsync(req);
                if (!res.IsSuccessStatusCode && res.Headers.TryGetValues("x-csrf-token", out var tokens) && csrf == null)
                {
                    csrf = tokens.FirstOrDefault();
                    continue;
                }
                if (!res.IsSuccessStatusCode) return null;
                return JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            }
            return null;
        }

        private static async Task<List<long>> FriendIds(KittyAccount account)
        {
            var ids = new List<long>();
            try
            {
                using var doc = await Send(HttpMethod.Get, $"https://friends.roblox.com/v1/users/{account.Id}/friends", account.Cookie);
                if (doc != null && doc.RootElement.TryGetProperty("data", out var data))
                    foreach (var f in data.EnumerateArray())
                        if (f.TryGetProperty("id", out var id) && id.TryGetInt64(out long v)) ids.Add(v);
            }
            catch { }
            if (ids.Count > 0) return ids;
            try
            {
                string? cursor = null;
                for (int page = 0; page < 10; page++)
                {
                    string url = $"https://friends.roblox.com/v1/users/{account.Id}/friends/find?limit=50"
                        + (string.IsNullOrEmpty(cursor) ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
                    using var doc = await Send(HttpMethod.Get, url, account.Cookie);
                    if (doc == null) break;
                    if (doc.RootElement.TryGetProperty("PageItems", out var items))
                        foreach (var f in items.EnumerateArray())
                            if (f.TryGetProperty("id", out var id) && id.TryGetInt64(out long v)) ids.Add(v);
                    cursor = doc.RootElement.TryGetProperty("NextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
                    if (string.IsNullOrEmpty(cursor)) break;
                }
            }
            catch { }
            return ids;
        }

        public static async Task<List<KittyFriendInGame>> FriendsInGame(KittyAccount account)
        {
            var result = new List<KittyFriendInGame>();
            var ids = await FriendIds(account);
            for (int i = 0; i < ids.Count; i += 50)
            {
                var chunk = ids.Skip(i).Take(50).ToList();
                try
                {
                    using var doc = await Send(HttpMethod.Post, "https://presence.roblox.com/v1/presence/users", account.Cookie, new { userIds = chunk });
                    if (doc == null || !doc.RootElement.TryGetProperty("userPresences", out var list)) continue;
                    foreach (var p in list.EnumerateArray())
                    {
                        if (!p.TryGetProperty("userPresenceType", out var type) || type.GetInt32() != 2) continue;
                        result.Add(new KittyFriendInGame
                        {
                            Id = p.GetProperty("userId").GetInt64(),
                            PlaceId = p.TryGetProperty("placeId", out var pl) && pl.ValueKind == JsonValueKind.Number ? pl.GetInt64() : 0,
                            GameId = p.TryGetProperty("gameId", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString() ?? "" : "",
                            Location = p.TryGetProperty("lastLocation", out var loc) && loc.ValueKind == JsonValueKind.String ? loc.GetString() ?? "" : ""
                        });
                    }
                }
                catch { }
            }
            if (result.Count == 0) return result;
            try
            {
                using var doc = await Send(HttpMethod.Post, "https://users.roblox.com/v1/users", account.Cookie,
                    new { userIds = result.Select(r => r.Id).ToList(), excludeBannedUsers = true });
                if (doc != null && doc.RootElement.TryGetProperty("data", out var data))
                    foreach (var u in data.EnumerateArray())
                    {
                        long id = u.GetProperty("id").GetInt64();
                        var friend = result.FirstOrDefault(r => r.Id == id);
                        if (friend == null) continue;
                        friend.Name = u.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                        friend.DisplayName = u.TryGetProperty("displayName", out var d) ? d.GetString() ?? "" : "";
                    }
            }
            catch { }
            return result.OrderBy(r => string.IsNullOrEmpty(r.DisplayName) ? r.Name : r.DisplayName).ToList();
        }

        public static async Task<string> PlaceName(long placeId, string cookie)
        {
            try
            {
                using var doc = await Send(HttpMethod.Get, $"https://games.roblox.com/v1/games/multiget-place-details?placeIds={placeId}", cookie);
                if (doc != null && doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0
                    && doc.RootElement[0].TryGetProperty("name", out var name))
                    return name.GetString() ?? "";
            }
            catch { }
            return "";
        }

        public static async Task<List<KittyServerInfo>> Servers(long placeId, string cookie, int pages = 3)
        {
            var servers = new List<KittyServerInfo>();
            string? cursor = null;
            for (int page = 0; page < pages; page++)
            {
                string url = $"https://games.roblox.com/v1/games/{placeId}/servers/Public?sortOrder=Asc&excludeFullGames=true&limit=100"
                    + (string.IsNullOrEmpty(cursor) ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
                JsonDocument? doc = null;
                try { doc = await Send(HttpMethod.Get, url, cookie); } catch { }
                if (doc == null) break;
                using (doc)
                {
                    if (doc.RootElement.TryGetProperty("data", out var data))
                        foreach (var s in data.EnumerateArray())
                            servers.Add(new KittyServerInfo
                            {
                                JobId = s.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
                                Playing = s.TryGetProperty("playing", out var pl) && pl.ValueKind == JsonValueKind.Number ? pl.GetInt32() : 0,
                                MaxPlayers = s.TryGetProperty("maxPlayers", out var mp) && mp.ValueKind == JsonValueKind.Number ? mp.GetInt32() : 0,
                                Ping = s.TryGetProperty("ping", out var pi) && pi.ValueKind == JsonValueKind.Number ? pi.GetInt32() : 0,
                                Fps = s.TryGetProperty("fps", out var f) && f.ValueKind == JsonValueKind.Number ? f.GetDouble() : 0
                            });
                    cursor = doc.RootElement.TryGetProperty("nextPageCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
                }
                if (string.IsNullOrEmpty(cursor)) break;
            }
            return servers.Where(s => s.JobId.Length > 0)
                .OrderBy(s => s.Ping <= 0 ? int.MaxValue : s.Ping)
                .ThenByDescending(s => s.Playing)
                .ToList();
        }

        public static async Task<string> Region(KittyAccount account, long placeId, string jobId)
        {
            lock (_regionByJob)
                if (_regionByJob.TryGetValue(jobId, out string? cached)) return cached;
            await _regionGate.WaitAsync();
            try
            {
                lock (_regionByJob)
                    if (_regionByJob.TryGetValue(jobId, out string? cached)) return cached;
                string address = "";
                using (var doc = await Send(HttpMethod.Post, "https://gamejoin.roblox.com/v1/join-game-instance", account.Cookie,
                    new { placeId, gameId = jobId, gameJoinAttemptId = Guid.NewGuid().ToString(), isTeleport = false }, "Roblox/WinInet"))
                {
                    if (doc != null && doc.RootElement.TryGetProperty("joinScript", out var script) && script.ValueKind == JsonValueKind.Object)
                    {
                        if (script.TryGetProperty("UdmuxEndpoints", out var ends) && ends.ValueKind == JsonValueKind.Array && ends.GetArrayLength() > 0
                            && ends[0].TryGetProperty("Address", out var a))
                            address = a.GetString() ?? "";
                        if (string.IsNullOrEmpty(address) && script.TryGetProperty("MachineAddress", out var m))
                            address = m.GetString() ?? "";
                    }
                }
                string region = string.IsNullOrEmpty(address) ? "" : await RegionForIp(address);
                lock (_regionByJob) _regionByJob[jobId] = region;
                await Task.Delay(250);
                return region;
            }
            catch { return ""; }
            finally { _regionGate.Release(); }
        }

        private static async Task<string> RegionForIp(string ip)
        {
            lock (_regionByIp)
                if (_regionByIp.TryGetValue(ip, out string? cached)) return cached;
            string region = "";
            try
            {
                using var doc = JsonDocument.Parse(await _http.GetStringAsync($"https://ipinfo.io/{ip}/json"));
                string city = doc.RootElement.TryGetProperty("city", out var c) ? c.GetString() ?? "" : "";
                string country = doc.RootElement.TryGetProperty("country", out var co) ? co.GetString() ?? "" : "";
                region = string.Join(", ", new[] { city, country }.Where(s => !string.IsNullOrEmpty(s))).ToLowerInvariant();
            }
            catch { }
            lock (_regionByIp) _regionByIp[ip] = region;
            return region;
        }

        public static async Task<int?> IcmpPing(string ip)
        {
            if (string.IsNullOrEmpty(ip) || ip.StartsWith("10.") || ip.StartsWith("192.168.")) return null;
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(ip, 1000);
                return reply.Status == IPStatus.Success ? (int)reply.RoundtripTime : null;
            }
            catch { return null; }
        }

        public static async Task<int?> ServerPing(long placeId, string jobId, string cookie)
        {
            string key = placeId + "/" + jobId;
            lock (_apiPing)
                if (_apiPing.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.At < TimeSpan.FromSeconds(30))
                    return hit.Ping > 0 ? hit.Ping : null;
            int found = 0;
            try
            {
                var match = (await Servers(placeId, cookie, 5)).FirstOrDefault(s => s.JobId == jobId);
                if (match != null) found = match.Ping;
            }
            catch { }
            lock (_apiPing) _apiPing[key] = (DateTime.UtcNow, found);
            return found > 0 ? found : null;
        }

        public static List<KittyFavorite> Favorites()
        {
            lock (_favLock)
            {
                try
                {
                    if (File.Exists(FavoritesPath))
                        return JsonSerializer.Deserialize<List<KittyFavorite>>(File.ReadAllText(FavoritesPath)) ?? new();
                }
                catch { }
                return new();
            }
        }

        private static void SaveFavorites(List<KittyFavorite> list)
        {
            lock (_favLock)
            {
                try
                {
                    Directory.CreateDirectory(KittyDir);
                    string tmp = FavoritesPath + "." + Environment.ProcessId + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
                    File.Move(tmp, FavoritesPath, true);
                }
                catch { }
            }
        }

        public static bool IsFavorite(string jobId) => Favorites().Any(f => f.JobId == jobId);

        public static void AddFavorite(KittyFavorite favorite)
        {
            var list = Favorites();
            list.RemoveAll(f => f.JobId == favorite.JobId);
            favorite.AddedUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            list.Insert(0, favorite);
            SaveFavorites(list);
        }

        public static void RemoveFavorite(string jobId)
        {
            var list = Favorites();
            list.RemoveAll(f => f.JobId == jobId);
            SaveFavorites(list);
        }
    }
}
