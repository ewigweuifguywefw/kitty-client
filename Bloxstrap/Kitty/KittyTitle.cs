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

        private static Timer? _timer;

        public static void Start()
        {
            _timer ??= new Timer(_ => Apply(), null, 0, 1000);
        }

        private static void Apply()
        {
            try
            {
                var pids = new HashSet<uint>();
                foreach (var p in Process.GetProcessesByName("RobloxPlayerBeta"))
                    pids.Add((uint)p.Id);
                if (!pids.Any())
                    return;
                EnumWindows((hWnd, _) =>
                {
                    GetWindowThreadProcessId(hWnd, out uint pid);
                    if (pids.Contains(pid) && IsWindowVisible(hWnd))
                    {
                        var sb = new StringBuilder(256);
                        GetWindowText(hWnd, sb, sb.Capacity);
                        if (sb.ToString() != "kitty")
                            SetWindowText(hWnd, "kitty");
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }
    }
}
