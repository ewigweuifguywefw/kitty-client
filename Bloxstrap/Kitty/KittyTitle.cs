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
        private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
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

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private static IntPtr _icon;
        private static System.Drawing.Icon? _iconObj;

        private static Timer? _timer;
        private static Mutex? _ownerMutex;
        private static readonly HashSet<IntPtr> _styled = new();
        private static Dictionary<string,string>? _titles;
        private static string TitlesFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitty", "titles.json");

        public static string? OriginalTitle(IntPtr hWnd)
        {
            try
            {
                _titles ??= File.Exists(TitlesFile)
                    ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TitlesFile)) ?? new()
                    : new();
                return _titles.TryGetValue(hWnd.ToInt64().ToString(), out string? title) ? title : null;
            }
            catch { return null; }
        }

        private static void RecordOriginalTitle(IntPtr hWnd, string title)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TitlesFile)!);
                _titles ??= File.Exists(TitlesFile)
                    ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TitlesFile)) ?? new()
                    : new();
                if (_titles.TryGetValue(hWnd.ToInt64().ToString(), out string? old) && old == title) return;
                _titles[hWnd.ToInt64().ToString()] = title;
                File.WriteAllText(TitlesFile, JsonSerializer.Serialize(_titles));
            }
            catch { }
        }

        public static void Start()
        {
            _ownerMutex ??= new Mutex(false, "kitty-title-owner");
            bool owner;
            try { owner = _ownerMutex.WaitOne(0); }
            catch (AbandonedMutexException) { owner = true; }
            if (!owner) return;
            _timer ??= new Timer(_ => Apply(), null, 300, 2500);
        }

        private static void Apply()
        {
            try
            {
                var pids = new HashSet<uint>();
                var frameHostPids = new HashSet<uint>();
                foreach (string name in new[] { "RobloxPlayerBeta", "RobloxStudioBeta", "Roblox", "RobloxApp", "RobloxPlayer", "Windows10Universal", "ApplicationFrameHost" })
                    foreach (var p in Process.GetProcessesByName(name))
                    {
                        pids.Add((uint)p.Id);
                        if (name == "ApplicationFrameHost")
                            frameHostPids.Add((uint)p.Id);
                    }
                EnumWindows((hWnd, _) =>
                {
                    GetWindowThreadProcessId(hWnd, out uint pid);
                    if (IsWindowVisible(hWnd))
                    {
                        var sb = new StringBuilder(256);
                        GetWindowText(hWnd, sb, sb.Capacity);
                        string current = sb.ToString();
                        if (!pids.Contains(pid) && current != "Roblox")
                            return true;
                        if (current != "kitty")
                        {
                            RecordOriginalTitle(hWnd, current);
                            SetWindowText(hWnd, "kitty");
                            _styled.Remove(hWnd);
                        }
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
                        bool robloxWindow = frameHostPids.Contains(pid)
                            ? current == "Roblox" || (current == "kitty" && OriginalTitle(hWnd) == "Roblox")
                            : pids.Contains(pid);
                        if (robloxWindow)
                            MakeBorderless(hWnd);
                        _styled.Add(hWnd);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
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
            SetWindowLongPtr(hWnd, -16, new IntPtr(style & ~WS_CAPTION));
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }
    }
}
