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

        private static IntPtr _icon;
        private static System.Drawing.Icon? _iconObj;

        private static Timer? _timer;
        private static string TitlesFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitty", "titles.json");

        public static string? OriginalTitle(IntPtr hWnd)
        {
            try
            {
                if (!File.Exists(TitlesFile)) return null;
                var titles = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TitlesFile));
                return titles != null && titles.TryGetValue(hWnd.ToInt64().ToString(), out string? title) ? title : null;
            }
            catch { return null; }
        }

        private static void RecordOriginalTitle(IntPtr hWnd, string title)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TitlesFile)!);
                var titles = new Dictionary<string, string>();
                if (File.Exists(TitlesFile))
                    titles = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TitlesFile)) ?? titles;
                titles[hWnd.ToInt64().ToString()] = title;
                File.WriteAllText(TitlesFile, JsonSerializer.Serialize(titles));
            }
            catch { }
        }

        public static void Start()
        {
            _timer ??= new Timer(_ => Apply(), null, 300, 1000);
        }

        private static void Apply()
        {
            try
            {
                var pids = new HashSet<uint>();
                foreach (string name in new[] { "RobloxPlayerBeta", "RobloxStudioBeta", "Roblox", "RobloxApp", "RobloxPlayer", "Windows10Universal", "ApplicationFrameHost" })
                    foreach (var p in Process.GetProcessesByName(name))
                        pids.Add((uint)p.Id);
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
                        }
                        if (_icon == IntPtr.Zero)
                        {
                            try { _iconObj = System.Drawing.Icon.ExtractAssociatedIcon(Paths.Process); _icon = _iconObj?.Handle ?? IntPtr.Zero; }
                            catch { }
                        }
                        if (_icon != IntPtr.Zero)
                        {
                            SendMessage(hWnd, 0x0080, IntPtr.Zero, _icon);
                            SendMessage(hWnd, 0x0080, new IntPtr(1), _icon);
                            SetClassLongPtr(hWnd, -14, _icon);
                            SetClassLongPtr(hWnd, -34, _icon);
                        }
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }
    }
}
