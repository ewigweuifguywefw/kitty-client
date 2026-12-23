using System.Runtime.InteropServices;

namespace Bloxstrap.Kitty
{
    public static class KittyInstances
    {
        private const string OwnerVariable = "KITTY_OWNER";
        private static readonly TimeSpan WindowGrace = TimeSpan.FromSeconds(5);

        private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsHungAppWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int size);

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left; public int Top; public int Right; public int Bottom; }

        private sealed class Entry
        {
            public int Pid { get; set; }
            public long StartedUtcTicks { get; set; }
            public int OwnerPid { get; set; }
            public long OwnerStartedUtcTicks { get; set; }
        }

        private sealed class WindowTrack
        {
            public IntPtr Handle;
            public DateTime LastSeenUtc;
        }

        private static readonly Dictionary<int, WindowTrack> _windows = new();

        private static string Dir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitty", "instances");

        public static bool OwnsLaunches { get; set; }

        public static void ApplyOwner(ProcessStartInfo startInfo)
        {
            if (OwnsLaunches)
                startInfo.Environment[OwnerVariable] = $"{Environment.ProcessId}:{StartedTicks(Environment.ProcessId)}";
            else
                startInfo.Environment.Remove(OwnerVariable);
        }

        private static (int Pid, long Ticks) Owner()
        {
            string[] parts = (Environment.GetEnvironmentVariable(OwnerVariable) ?? "").Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int pid) && long.TryParse(parts[1], out long ticks))
                return (pid, ticks);
            return (0, 0);
        }

        public static bool OwnerGone()
        {
            var (pid, ticks) = Owner();
            return pid != 0 && !Matches(pid, ticks);
        }

        public static void Record(int pid)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var (ownerPid, ownerTicks) = Owner();
                var entry = new Entry
                {
                    Pid = pid,
                    StartedUtcTicks = StartedTicks(pid),
                    OwnerPid = ownerPid,
                    OwnerStartedUtcTicks = ownerTicks
                };
                File.WriteAllText(FileFor(pid), JsonSerializer.Serialize(entry));
                App.Logger.WriteLine("KittyInstances::Record", $"pid={pid} owner={ownerPid}");
            }
            catch (Exception ex) { App.Logger.WriteException("KittyInstances::Record", ex); }
        }

        public static bool Any() => Pids().Count > 0;

        public static bool Sweep()
        {
            foreach (var entry in Entries())
            {
                if (entry.OwnerPid != 0 && !Matches(entry.OwnerPid, entry.OwnerStartedUtcTicks))
                    Kill(entry.Pid, "owner closed");
            }

            var pids = Pids();
            var visible = VisibleWindows(pids);
            foreach (int pid in pids)
            {
                if (visible.TryGetValue(pid, out IntPtr handle))
                {
                    _windows[pid] = new WindowTrack { Handle = handle, LastSeenUtc = DateTime.UtcNow };
                    continue;
                }
                if (!_windows.TryGetValue(pid, out var track))
                    continue;
                if (IsWindow(track.Handle) && IsHungAppWindow(track.Handle))
                {
                    track.LastSeenUtc = DateTime.UtcNow;
                    continue;
                }
                if (DateTime.UtcNow - track.LastSeenUtc >= WindowGrace)
                    Kill(pid, "window closed");
            }
            foreach (int pid in _windows.Keys.Where(x => !pids.Contains(x)).ToList())
                _windows.Remove(pid);

            return Any();
        }

        public static void KillOwned()
        {
            long ticks = StartedTicks(Environment.ProcessId);
            foreach (var entry in Entries())
                if (entry.OwnerPid == Environment.ProcessId && entry.OwnerStartedUtcTicks == ticks)
                    Kill(entry.Pid, "kitty closed");
        }

        public static void KillAll()
        {
            foreach (int pid in Pids())
                Kill(pid, "kitty closed");
        }

        public static void Kill(int pid, string reason)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                App.Logger.WriteLine("KittyInstances::Kill", $"pid={pid} reason={reason}");
                process.Kill(true);
                process.WaitForExit(3000);
            }
            catch (Exception ex) { App.Logger.WriteException("KittyInstances::Kill", ex); }
        }

        private static HashSet<int> Pids()
        {
            var recorded = Entries().Select(x => x.Pid).ToHashSet();
            var pids = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName(App.RobloxPlayerAppName))
            {
                int pid = process.Id;
                process.Dispose();
                if (recorded.Contains(pid) || !Paths.Initialized
                    || (ImagePath(pid)?.StartsWith(Paths.Versions + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ?? false))
                    pids.Add(pid);
            }
            return pids;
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
                        if (entry != null && Matches(entry.Pid, entry.StartedUtcTicks))
                            entries.Add(entry);
                        else
                            File.Delete(file);
                    }
                    catch (JsonException) { }
                    catch (IOException) { }
                }
            }
            catch { }
            return entries;
        }

        private static Dictionary<int, IntPtr> VisibleWindows(HashSet<int> pids)
        {
            var windows = new Dictionary<int, IntPtr>();
            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;
                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!pids.Contains((int)pid)) return true;
                if (IsIconic(hWnd) || (GetWindowRect(hWnd, out Rect rect)
                    && rect.Right - rect.Left >= 200 && rect.Bottom - rect.Top >= 100))
                    windows[(int)pid] = hWnd;
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        private static string FileFor(int pid) => Path.Combine(Dir, pid + ".json");

        private static long StartedTicks(int pid)
        {
            using var process = Process.GetProcessById(pid);
            return process.StartTime.ToUniversalTime().Ticks;
        }

        private static bool Matches(int pid, long startedUtcTicks)
        {
            try { return Math.Abs(StartedTicks(pid) - startedUtcTicks) < TimeSpan.TicksPerSecond; }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch { return true; }
        }

        private static string? ImagePath(int pid)
        {
            IntPtr handle = OpenProcess(0x1000, false, pid);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var path = new StringBuilder(1024);
                int size = path.Capacity;
                return QueryFullProcessImageName(handle, 0, path, ref size) ? path.ToString() : null;
            }
            finally { CloseHandle(handle); }
        }
    }
}
