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
            else Stop();
        }
        public static void Stop()
        {
            try
            {
                using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "kitty_multi_instance_stop");
                stop.Set();
            }
            catch { }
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
            KittyLifecycle.Register(new[] { "--kitty-hold" });
            try
            {
                using var holder = new Mutex(true, "kitty_multi_instance_holder", out bool created);
                if (!created)
                    return;
                using var mutex = new Mutex(false, "ROBLOX_singletonMutex");
                using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "kitty_multi_instance_stop");
                bool owned = false;
                DateTime? idleSince = null;
                while (true)
                {
                    if (stop.WaitOne(0))
                        break;
                    if (!owned)
                    {
                        try { owned = mutex.WaitOne(500); }
                        catch (AbandonedMutexException) { owned = true; }
                        if (!owned)
                            continue;
                    }
                    bool needed = KittyLifecycle.RobloxRunning() || KittyLifecycle.OtherKittyRunning();
                    if (needed)
                    {
                        idleSince = null;
                    }
                    else
                    {
                        idleSince ??= DateTime.UtcNow;
                        if ((DateTime.UtcNow - idleSince.Value).TotalSeconds >= 10)
                            break;
                    }
                    if (stop.WaitOne(2000))
                        break;
                }
                if (owned)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
            finally
            {
                KittyLifecycle.Unregister();
            }
        }
    }
}
