using System.Threading;
namespace Bloxstrap.Kitty
{
    public static class KittyMultiInstance
    {
        private static Thread? _thread;
        private static ManualResetEventSlim? _stop;
        public static bool Enabled => App.Settings.Prop.MultiInstance;
        public static void SetEnabled(bool on)
        {
            App.Settings.Prop.MultiInstance = on;
            try { App.Settings.Save(); } catch { }
            if (on) Start(); else Stop();
        }
        public static void Start()
        {
            if (_thread != null && _thread.IsAlive) return;
            _stop = new ManualResetEventSlim(false);
            var stop = _stop;
            _thread = new Thread(() =>
            {
                try
                {
                    using var mutex = new Mutex(true, "ROBLOX_singletonMutex", out _);
                    stop.Wait();
                    try { mutex.ReleaseMutex(); } catch { }
                }
                catch { }
            }) { IsBackground = true, Name = "kitty-multi-instance" };
            _thread.Start();
        }
        public static void Stop()
        {
            try { _stop?.Set(); } catch { }
            _thread = null;
        }
    }
}
