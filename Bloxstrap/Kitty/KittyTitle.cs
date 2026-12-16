using System.Runtime.InteropServices;
using System.Text;

namespace Bloxstrap.Kitty
{
    public static class KittyTitle
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetWindowText(IntPtr hWnd, string text);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hWnd);
        private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWnd, EnumProc proc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW")]
        private static extern IntPtr SetClassLongPtr(IntPtr hWnd, int index, IntPtr value);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo info);

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo
        {
            public int Size;
            public Rect Monitor;
            public Rect Work;
            public uint Flags;
        }

        private static IntPtr _icon;
        private static System.Drawing.Icon? _iconObj;

        private static Timer? _timer;
        private static Mutex? _ownerMutex;
        private static readonly HashSet<IntPtr> _styled = new();
        private static Dictionary<string,string>? _titles;
        private static DateTime _titlesWriteUtc;
        private static string TitlesFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitty", "titles.json");

        public static string? OriginalTitle(IntPtr hWnd)
        {
            try
            {
                ReloadTitles();
                return _titles!.TryGetValue(hWnd.ToInt64().ToString(), out string? title) ? title : null;
            }
            catch { return null; }
        }

        private static void ReloadTitles()
        {
            if (File.Exists(TitlesFile))
            {
                DateTime writeUtc = File.GetLastWriteTimeUtc(TitlesFile);
                if (_titles == null || writeUtc != _titlesWriteUtc)
                {
                    _titles = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TitlesFile)) ?? new();
                    _titlesWriteUtc = writeUtc;
                }
            }
            else
                _titles ??= new();
        }

        private static void RecordOriginalTitle(IntPtr hWnd, string title)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TitlesFile)!);
                ReloadTitles();
                if (_titles!.TryGetValue(hWnd.ToInt64().ToString(), out string? old) && old == title) return;
                _titles[hWnd.ToInt64().ToString()] = title;
                string tmp = TitlesFile + "." + Environment.ProcessId + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(_titles));
                File.Move(tmp, TitlesFile, true);
                _titlesWriteUtc = File.GetLastWriteTimeUtc(TitlesFile);
            }
            catch { }
        }

        private static Timer? _retryTimer;
        private static bool _ownsMutex;

        public static void Stop()
        {
            _retryTimer?.Dispose(); _retryTimer = null;
            _timer?.Dispose(); _timer = null;
            if (_ownsMutex) { try { _ownerMutex?.ReleaseMutex(); } catch { } _ownsMutex = false; }
        }

        public static void Start()
        {
            if (_timer != null) return;
            _ownerMutex ??= new Mutex(false, "kitty-title-owner");
            bool owner;
            try { owner = _ownerMutex.WaitOne(0); }
            catch (AbandonedMutexException) { owner = true; }
            if (!owner)
            {
                _retryTimer ??= new Timer(_ => Start(), null, 3000, 3000);
                return;
            }
            _ownsMutex = true;
            _retryTimer?.Dispose();
            _retryTimer = null;
            _timer ??= new Timer(_ => Apply(), null, 300, 2500);
        }

        private static bool HasRobloxChild(IntPtr hWnd, HashSet<uint> robloxPids)
        {
            bool found = false;
            EnumChildWindows(hWnd, (child, _) =>
            {
                GetWindowThreadProcessId(child, out uint childPid);
                if (robloxPids.Contains(childPid))
                {
                    found = true;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private static void Apply()
        {
            try
            {
                uint ownPid = (uint)Environment.ProcessId;
                var robloxPids = new HashSet<uint>();
                var pidNames = new Dictionary<uint, string>();
                var frameHostPids = new HashSet<uint>();
                foreach (string name in new[] { "RobloxPlayerBeta", "RobloxPlayer", "RobloxStudioBeta", "RobloxApp", "Roblox" })
                    foreach (var p in Process.GetProcessesByName(name))
                    {
                        robloxPids.Add((uint)p.Id);
                        pidNames[(uint)p.Id] = name;
                    }
                foreach (var p in Process.GetProcessesByName("ApplicationFrameHost"))
                    frameHostPids.Add((uint)p.Id);
                robloxPids.Remove(ownPid);
                frameHostPids.Remove(ownPid);
                if (robloxPids.Count == 0 && frameHostPids.Count == 0)
                    return;

                var seen = new HashSet<IntPtr>();
                EnumWindows((hWnd, _) =>
                {
                    if (!IsWindowVisible(hWnd))
                        return true;
                    GetWindowThreadProcessId(hWnd, out uint pid);
                    if (pid == ownPid)
                        return true;

                    bool isRoblox = robloxPids.Contains(pid);
                    bool isFrameHost = frameHostPids.Contains(pid);
                    if (!isRoblox && !isFrameHost)
                        return true;

                    var sb = new StringBuilder(256);
                    GetWindowText(hWnd, sb, sb.Capacity);
                    string current = sb.ToString();

                    if (isFrameHost && !isRoblox)
                    {
                        bool titledRoblox = current == "Roblox"
                            || (current == "kitty" && OriginalTitle(hWnd) == "Roblox");
                        if (!titledRoblox && !HasRobloxChild(hWnd, robloxPids))
                            return true;
                    }

                    if (current != "kitty")
                    {
                        RecordOriginalTitle(hWnd, current);
                        SetWindowText(hWnd, "kitty");
                        _styled.Remove(hWnd);
                    }

                    string procName = pidNames.TryGetValue(pid, out string? pn) ? pn : "";
                    bool menuWindow = isFrameHost
                        || procName.Equals("RobloxApp", StringComparison.OrdinalIgnoreCase)
                        || procName.Equals("Roblox", StringComparison.OrdinalIgnoreCase);
                    if (menuWindow)
                        MakeBorderless(hWnd);
                    else
                        RestoreCaption(hWnd);

                    seen.Add(hWnd);
                    if (_styled.Contains(hWnd))
                        return true;
                    if (_icon == IntPtr.Zero)
                    {
                        try { _iconObj = System.Drawing.Icon.ExtractAssociatedIcon(Paths.Process); _icon = _iconObj?.Handle ?? IntPtr.Zero; }
                        catch { }
                    }
                    int dark = 1;
                    DwmSetWindowAttribute(hWnd, 20, ref dark, sizeof(int));
                    int caption = 0x0C0A0A;
                    DwmSetWindowAttribute(hWnd, 35, ref caption, sizeof(int));
                    int text = 0xAB8FFF;
                    DwmSetWindowAttribute(hWnd, 36, ref text, sizeof(int));
                    int border = 0xAB8FFF;
                    DwmSetWindowAttribute(hWnd, 34, ref border, sizeof(int));
                    if (_icon != IntPtr.Zero)
                    {
                        SendMessage(hWnd, 0x0080, IntPtr.Zero, _icon);
                        SendMessage(hWnd, 0x0080, new IntPtr(1), _icon);
                        SetClassLongPtr(hWnd, -14, _icon);
                        SetClassLongPtr(hWnd, -34, _icon);
                    }
                    _styled.Add(hWnd);
                    return true;
                }, IntPtr.Zero);
                _styled.IntersectWith(seen);
            }
            catch { }
        }

        private static void RestoreCaption(IntPtr hWnd)
        {
            const long WS_CAPTION = 0x00C00000;
            const long WS_CHILD = 0x40000000;
            if (GetWindow(hWnd, 4) != IntPtr.Zero)
                return;
            long style = GetWindowLongPtr(hWnd, -16).ToInt64();
            if ((style & WS_CHILD) != 0 || (style & WS_CAPTION) == WS_CAPTION)
                return;
            SetWindowLongPtr(hWnd, -16, new IntPtr(style | WS_CAPTION));
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }

        private static void MakeBorderless(IntPtr hWnd)
        {
            const long WS_CAPTION = 0x00C00000;
            const long WS_CHILD = 0x40000000;
            if (GetWindow(hWnd, 4) != IntPtr.Zero)
                return;
            if (!GetWindowRect(hWnd, out Rect rect) || rect.Right - rect.Left < 400 || rect.Bottom - rect.Top < 300)
                return;
            long style = GetWindowLongPtr(hWnd, -16).ToInt64();
            if ((style & WS_CHILD) != 0 || (style & WS_CAPTION) != WS_CAPTION)
                return;
            bool zoomed = IsZoomed(hWnd);
            SetWindowLongPtr(hWnd, -16, new IntPtr(style & ~WS_CAPTION));
            if (zoomed)
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                IntPtr monitor = MonitorFromWindow(hWnd, 2);
                if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
                {
                    SetWindowPos(hWnd, IntPtr.Zero, info.Work.Left, info.Work.Top,
                        info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top,
                        0x0004 | 0x0010 | 0x0020);
                    return;
                }
            }
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }
    }
}
