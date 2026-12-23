namespace Bloxstrap.Kitty
{
    public static class KittyLifecycle
    {
        private static string Dir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitty", "processes");
        private static string OwnFile => Path.Combine(Dir, Environment.ProcessId + ".json");
        private static bool _registered;

        private sealed class Entry
        {
            public int Pid { get; set; }
            public string Role { get; set; } = "";
            public long StartedUtcTicks { get; set; }
            public string Path { get; set; } = "";
        }

        public static string RoleFor(string[] args)
        {
            string joined = string.Join(' ', args).ToLowerInvariant();
            if (joined.Contains("--kitty-hold")) return "holder";
            if (joined.Contains("watcher")) return "watcher";
            if (joined.Contains("backgroundupdater")) return "backgroundupdater";
            if (joined.Contains("uninstall")) return "uninstaller";
            if (joined.Contains("upgrade")) return "upgrade";
            if (joined.Contains("menu") || joined.Contains("settings")) return "settings";
            if (joined.Contains("quiet")) return "quiet";
            if (joined.Contains("roblox") || joined.Contains("player") || joined.Contains("studio")) return "bootstrapper";
            return "menu";
        }

        public static void Register(string[] args)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var entry = new Entry
                {
                    Pid = Environment.ProcessId,
                    Role = RoleFor(args),
                    StartedUtcTicks = Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks,
                    Path = Environment.ProcessPath ?? ""
                };
                File.WriteAllText(OwnFile, JsonSerializer.Serialize(entry));
                _registered = true;
            }
            catch { }
        }

        public static void Unregister()
        {
            try { if (_registered && File.Exists(OwnFile)) File.Delete(OwnFile); } catch { }
            _registered = false;
        }

        public static bool RobloxRunning()
        {
            foreach (string name in new[] { "RobloxPlayerBeta", "RobloxPlayer", "RobloxApp", "Roblox" })
            {
                try
                {
                    var processes = Process.GetProcessesByName(name);
                    bool any = processes.Length > 0;
                    foreach (var p in processes) p.Dispose();
                    if (any) return true;
                }
                catch { }
            }
            return false;
        }

        public static bool OtherKittyRunning()
        {
            var entries = Entries();
            foreach (var entry in entries)
            {
                if (entry.Pid == Environment.ProcessId || entry.Role is "holder" or "backgroundupdater") continue;
                var alive = Alive(entry);
                if (alive != null) { alive.Dispose(); return true; }
            }
            if (entries.Count > 0) return false;
            try
            {
                var processes = Process.GetProcessesByName("kitty");
                bool any = processes.Any(p => p.Id != Environment.ProcessId);
                foreach (var p in processes) p.Dispose();
                return any;
            }
            catch { return false; }
        }

        private static List<Entry> Entries()
        {
            var entries = new List<Entry>();
            try
            {
                if (!Directory.Exists(Dir)) return entries;
                foreach (string file in Directory.GetFiles(Dir, "*.json"))
                {
                    try
                    {
                        var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(file));
                        if (entry != null) entries.Add(entry);
                    }
                    catch { try { File.Delete(file); } catch { } }
                }
            }
            catch { }
            return entries;
        }

        private static Process? Alive(Entry entry)
        {
            try
            {
                var process = Process.GetProcessById(entry.Pid);
                if (process.HasExited) { process.Dispose(); return null; }
                long started = process.StartTime.ToUniversalTime().Ticks;
                if (Math.Abs(started - entry.StartedUtcTicks) > TimeSpan.FromSeconds(5).Ticks)
                {
                    process.Dispose();
                    return null;
                }
                string name = process.ProcessName;
                if (!name.StartsWith("kitty", StringComparison.OrdinalIgnoreCase)
                    && !name.StartsWith("bloxstrap", StringComparison.OrdinalIgnoreCase)
                    && !name.StartsWith("corestrap", StringComparison.OrdinalIgnoreCase))
                {
                    process.Dispose();
                    return null;
                }
                return process;
            }
            catch { return null; }
        }

        public static void ReapOrphans()
        {
            try
            {
                bool roblox = KittyInstances.Any();
                var entries = Entries();
                var alive = new List<(Entry Entry, Process Process)>();
                foreach (var entry in entries)
                {
                    if (entry.Pid == Environment.ProcessId) continue;
                    var process = Alive(entry);
                    if (process == null)
                    {
                        try { File.Delete(Path.Combine(Dir, entry.Pid + ".json")); } catch { }
                    }
                    else alive.Add((entry, process));
                }

                foreach (var group in alive.GroupBy(x => x.Entry.Role))
                {
                    if (group.Key is not ("watcher" or "holder" or "backgroundupdater")) continue;
                    foreach (var duplicate in group.OrderBy(x => x.Entry.StartedUtcTicks).Skip(1))
                        Kill(duplicate.Entry, duplicate.Process);
                }

                foreach (var (entry, process) in alive)
                {
                    double age = (DateTime.UtcNow.Ticks - entry.StartedUtcTicks) / (double)TimeSpan.TicksPerSecond;
                    bool backgroundRole = entry.Role is "watcher" or "holder";
                    if (backgroundRole && !roblox && age > 20)
                    {
                        Kill(entry, process);
                        continue;
                    }
                    if (entry.Role is not ("backgroundupdater" or "watcher" or "holder") && age > 120)
                    {
                        bool visible = false;
                        try { visible = process.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(process.MainWindowTitle); } catch { }
                        if (!visible) Kill(entry, process);
                    }
                }
                foreach (var (_, process) in alive) process.Dispose();
            }
            catch { }
        }

        private static void Kill(Entry entry, Process process)
        {
            try
            {
                if (!process.HasExited) process.Kill();
                File.Delete(Path.Combine(Dir, entry.Pid + ".json"));
            }
            catch { }
        }

        public static void CloseOthers()
        {
            foreach (var entry in Entries())
            {
                if (entry.Pid == Environment.ProcessId || entry.Role is "backgroundupdater" or "uninstaller" or "upgrade") continue;
                using var process = Alive(entry);
                if (process == null) continue;
                if (entry.Role is "settings" or "menu")
                {
                    try { process.CloseMainWindow(); } catch { }
                }
                else Kill(entry, process);
            }
            try { Utilities.KillBackgroundUpdater(); } catch { }
        }

        public static void Cleanup(bool stopHolderIfIdle = true)
        {
            try { KittyOverlay.SetEnabled(false); } catch { }
            try { KittyTitle.Stop(); } catch { }
            try { KittyOptimization.StopProcessWatcher(); } catch { }
            try { KittyAccounts.StopZenListener(); } catch { }
            try { KittyLoading.Close(); } catch { }
            if (stopHolderIfIdle && !KittyInstances.Any() && !OtherKittyRunning())
            {
                try { Utilities.KillBackgroundUpdater(); } catch { }
                try { KittyMultiInstance.Stop(); } catch { }
            }
            Unregister();
        }
    }
}
