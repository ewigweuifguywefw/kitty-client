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
            else
            {
                try
                {
                    using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "kitty_multi_instance_stop");
                    stop.Set();
                }
                catch { }
            }
        }
        public static void Start()
        {
            try
            {
                try
                {
                    using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "kitty_multi_instance_stop");
                    stop.Reset();
                }
                catch { }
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
            using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "kitty_multi_instance_stop");
            int hit;
            try { hit = WaitHandle.WaitAny(new WaitHandle[] { mutex, stop }); }
            catch (AbandonedMutexException) { hit = 0; }
            if (hit == 0)
            {
                stop.WaitOne();
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }
}
