using System.Threading;
namespace Bloxstrap.Kitty
{
    public static class KittyMultiInstance
    {
        public static bool Enabled => App.Settings.Prop.MultiInstance;
        public static void SetEnabled(bool on)
        {
            App.Settings.Prop.MultiInstance = on;
            try { App.Settings.Save(); } catch { }
            if (on) Start();
        }
        public static void Start()
        {
            try
            {
                if (Mutex.TryOpenExisting("kitty_multi_instance_holder", out var existing))
                {
                    existing.Dispose();
                    return;
                }
                Process.Start(new ProcessStartInfo(Paths.Process, "--kitty-hold")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            catch { }
        }
        public static void Hold()
        {
            using var holder = new Mutex(true, "kitty_multi_instance_holder", out bool created);
            if (!created)
                return;
            using var mutex = new Mutex(false, "ROBLOX_singletonMutex");
            try { mutex.WaitOne(); } catch (AbandonedMutexException) { }
            Thread.Sleep(Timeout.Infinite);
        }
    }
}
