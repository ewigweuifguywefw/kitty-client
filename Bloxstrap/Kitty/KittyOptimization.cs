using Microsoft.Win32;

namespace Bloxstrap.Kitty
{
    public class KittyGameProfile
    {
        public long PlaceId { get; set; }
        public string Name { get; set; } = "";
        public string Preset { get; set; } = "balanced";
        public int FpsCap { get; set; }
        public int GraphicsQuality { get; set; }
    }

    public static class KittyOptimization
    {
        private static string Dir => Path.Combine(Paths.LocalAppData, "kitty");
        private static string ProfilesPath => Path.Combine(Dir, "game-profiles.json");
        private static string SettingsPath => Path.Combine(Dir, "optimization.json");

        public class OptSettings
        {
            public string Preset { get; set; } = "balanced";
            public int FpsCap { get; set; } = 240;
            public int GraphicsQuality { get; set; }
            public string Lighting { get; set; } = "default";
            public int TextureQuality { get; set; } = -1;
            public int MeshQuality { get; set; } = -1;
            public bool Shadows { get; set; } = true;
            public bool Particles { get; set; } = true;
            public int RenderDistance { get; set; }
            public bool Debloat { get; set; }
            public string Priority { get; set; } = "normal";
            public bool AffinityAllCores { get; set; } = true;
            public bool GpuPreference { get; set; }
            public bool FullscreenOptimizationsOff { get; set; }
            public bool RawMouse { get; set; }
            public bool NetworkFlags { get; set; }
        }

        public static OptSettings LoadSettings()
        {
            try
            {
                if (File.Exists(SettingsPath))
                    return JsonSerializer.Deserialize<OptSettings>(File.ReadAllText(SettingsPath)) ?? new OptSettings();
            }
            catch { }
            return new OptSettings();
        }

        public static void SaveSettings(OptSettings settings)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }

        public static List<KittyGameProfile> LoadProfiles()
        {
            try
            {
                if (File.Exists(ProfilesPath))
                    return JsonSerializer.Deserialize<List<KittyGameProfile>>(File.ReadAllText(ProfilesPath)) ?? new();
            }
            catch { }
            return new();
        }

        public static void SaveProfiles(List<KittyGameProfile> profiles)
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(ProfilesPath, JsonSerializer.Serialize(profiles, new JsonSerializerOptions { WriteIndented = true }));
        }

        private static void Flag(string key, string? value) => App.FastFlags.SetValue(key, value);

        public static void ApplyPreset(string preset)
        {
            var s = LoadSettings();
            s.Preset = preset;
            switch (preset)
            {
                case "max fps":
                    s.FpsCap = 1000;
                    s.GraphicsQuality = 1;
                    s.Lighting = "voxel";
                    s.TextureQuality = 0;
                    s.MeshQuality = 0;
                    s.Shadows = false;
                    s.Particles = false;
                    s.RenderDistance = 300;
                    s.Debloat = true;
                    s.Priority = "high";
                    s.NetworkFlags = true;
                    break;
                case "pretty":
                    s.FpsCap = 240;
                    s.GraphicsQuality = 10;
                    s.Lighting = "future";
                    s.TextureQuality = 3;
                    s.MeshQuality = 3;
                    s.Shadows = true;
                    s.Particles = true;
                    s.RenderDistance = 0;
                    s.Debloat = false;
                    s.Priority = "normal";
                    break;
                default:
                    s.FpsCap = 240;
                    s.GraphicsQuality = 0;
                    s.Lighting = "default";
                    s.TextureQuality = -1;
                    s.MeshQuality = -1;
                    s.Shadows = true;
                    s.Particles = true;
                    s.RenderDistance = 0;
                    s.Debloat = false;
                    s.Priority = "above normal";
                    break;
            }
            Apply(s);
        }

        public static void Apply(OptSettings s)
        {
            SaveSettings(s);

            Flag("DFIntTaskSchedulerTargetFps", s.FpsCap > 0 ? s.FpsCap.ToString() : null);
            Flag("FIntDebugForceGraphicsQualityLevel", s.GraphicsQuality > 0 ? s.GraphicsQuality.ToString() : null);

            switch (s.Lighting)
            {
                case "voxel":
                    Flag("DFFlagDebugRenderForceTechnologyVoxel", "True");
                    Flag("FFlagDebugForceFutureIsBrightPhase3", null);
                    Flag("FFlagDebugForceFutureIsBrightPhase2", null);
                    break;
                case "shadowmap":
                    Flag("DFFlagDebugRenderForceTechnologyVoxel", null);
                    Flag("FFlagDebugForceFutureIsBrightPhase3", null);
                    Flag("FFlagDebugForceFutureIsBrightPhase2", "True");
                    break;
                case "future":
                    Flag("DFFlagDebugRenderForceTechnologyVoxel", null);
                    Flag("FFlagDebugForceFutureIsBrightPhase2", null);
                    Flag("FFlagDebugForceFutureIsBrightPhase3", "True");
                    break;
                default:
                    Flag("DFFlagDebugRenderForceTechnologyVoxel", null);
                    Flag("FFlagDebugForceFutureIsBrightPhase2", null);
                    Flag("FFlagDebugForceFutureIsBrightPhase3", null);
                    break;
            }

            Flag("DFFlagTextureQualityOverrideEnabled", s.TextureQuality >= 0 ? "True" : null);
            Flag("DFIntTextureQualityOverride", s.TextureQuality >= 0 ? s.TextureQuality.ToString() : null);
            Flag("DFIntCSGLevelOfDetailSwitchingDistance", s.MeshQuality >= 0 ? (s.MeshQuality * 250).ToString() : null);
            Flag("DFIntCSGLevelOfDetailSwitchingDistanceL12", s.MeshQuality >= 0 ? (s.MeshQuality * 500).ToString() : null);
            Flag("DFIntCSGLevelOfDetailSwitchingDistanceL23", s.MeshQuality >= 0 ? (s.MeshQuality * 750).ToString() : null);
            Flag("DFIntCSGLevelOfDetailSwitchingDistanceL34", s.MeshQuality >= 0 ? (s.MeshQuality * 1000).ToString() : null);

            Flag("FIntRenderShadowIntensity", s.Shadows ? null : "0");
            Flag("FFlagRenderNoShadow", s.Shadows ? null : "True");
            Flag("DFIntParticleEmitRateLimit", s.Particles ? null : "0");
            Flag("FFlagDebugDisableParticles", s.Particles ? null : "True");

            Flag("DFIntDebugFRMQualityLevelOverride", s.RenderDistance > 0 ? "1" : null);
            Flag("FIntTerrainArraySliceSize", s.RenderDistance > 0 ? s.RenderDistance.ToString() : null);

            Flag("FFlagDisablePostFx", s.Debloat ? "True" : null);
            Flag("DFFlagDisableDPIScale", s.Debloat ? "True" : null);
            Flag("FIntDebugForceMSAASamples", s.Debloat ? "1" : null);
            Flag("FFlagHandleAltEnterFullscreenManually", s.Debloat ? "True" : null);

            Flag("FFlagDebugRawMouseInput", s.RawMouse ? "True" : null);

            if (s.NetworkFlags)
            {
                Flag("DFIntConnectionMTUSize", "1400");
                Flag("DFIntRakNetResendBufferArrayLength", "128");
                Flag("DFIntMaxDataPacketPerSend", "32");
                Flag("FFlagEnableNetworkStats", "False");
            }
            else
            {
                Flag("DFIntConnectionMTUSize", null);
                Flag("DFIntRakNetResendBufferArrayLength", null);
                Flag("DFIntMaxDataPacketPerSend", null);
                Flag("FFlagEnableNetworkStats", null);
            }

            App.FastFlags.Save();
            ApplyWindowsSettings(s);
        }

        public static void ApplyGameProfile(KittyGameProfile profile)
        {
            ApplyPreset(profile.Preset);
            var s = LoadSettings();
            if (profile.FpsCap > 0)
                s.FpsCap = profile.FpsCap;
            if (profile.GraphicsQuality > 0)
                s.GraphicsQuality = profile.GraphicsQuality;
            Apply(s);
        }

        private static string? PlayerExe()
        {
            try
            {
                string versions = Path.Combine(Paths.LocalAppData, "Roblox", "Versions");
                if (!Directory.Exists(versions))
                    return null;
                return Directory.GetDirectories(versions)
                    .Select(d => Path.Combine(d, "RobloxPlayerBeta.exe"))
                    .Where(File.Exists)
                    .OrderByDescending(File.GetLastWriteTime)
                    .FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        private static void ApplyWindowsSettings(OptSettings s)
        {
            string? exe = PlayerExe();
            if (exe == null)
                return;
            try
            {
                using var gpu = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences");
                if (s.GpuPreference)
                    gpu?.SetValue(exe, "GpuPreference=2;");
                else
                    gpu?.DeleteValue(exe, false);

                using var layers = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers");
                if (s.FullscreenOptimizationsOff)
                    layers?.SetValue(exe, "~ DISABLEDXMAXIMIZEDWINDOWEDMODE");
                else
                    layers?.DeleteValue(exe, false);
            }
            catch { }
        }

        private static bool _watcherStarted;
        private static Mutex? _ownerMutex;
        private static Timer? _retryTimer;
        private static bool _ownsMutex;
        private static CancellationTokenSource? _watcherCts;

        public static void StopProcessWatcher()
        {
            _retryTimer?.Dispose(); _retryTimer = null;
            try { _watcherCts?.Cancel(); } catch { }
            _watcherCts = null;
            _watcherStarted = false;
            if (_ownsMutex) { try { _ownerMutex?.ReleaseMutex(); } catch { } _ownsMutex = false; }
        }

        public static void StartProcessWatcher()
        {
            if (_watcherStarted)
                return;
            _ownerMutex ??= new Mutex(false, "kitty-optimization-owner");
            bool owner;
            try { owner = _ownerMutex.WaitOne(0); }
            catch (AbandonedMutexException) { owner = true; }
            if (!owner)
            {
                _retryTimer ??= new Timer(_ => StartProcessWatcher(), null, 3000, 3000);
                return;
            }
            _ownsMutex = true;
            _retryTimer?.Dispose();
            _retryTimer = null;
            _watcherStarted = true;
            _watcherCts = new CancellationTokenSource();
            var token = _watcherCts.Token;
            _ = Task.Run(async () =>
            {
                var seen = new HashSet<int>();
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        var s = LoadSettings();
                        var robloxProcesses = Process.GetProcessesByName("RobloxPlayerBeta");
                        foreach (var proc in robloxProcesses)
                        {
                            if (!seen.Add(proc.Id))
                                continue;
                            try
                            {
                                proc.PriorityClass = s.Priority switch
                                {
                                    "high" => robloxProcesses.Length > 1 ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.High,
                                    "above normal" => ProcessPriorityClass.AboveNormal,
                                    "below normal" => ProcessPriorityClass.BelowNormal,
                                    _ => ProcessPriorityClass.Normal
                                };
                                if (s.AffinityAllCores && Environment.ProcessorCount < 64)
                                    proc.ProcessorAffinity = (IntPtr)((1L << Environment.ProcessorCount) - 1);
                            }
                            catch { }
                        }
                        seen.RemoveWhere(id =>
                        {
                            try { Process.GetProcessById(id); return false; }
                            catch { return true; }
                        });
                    }
                    catch { }
                    try { await Task.Delay(5000, token); } catch { break; }
                }
            });
        }

        public static long ClearCache()
        {
            long freed = 0;
            string[] dirs =
            {
                Path.Combine(Paths.LocalAppData, "Roblox", "logs"),
                Path.Combine(Path.GetTempPath(), "Roblox"),
                Paths.Temp
            };
            foreach (string dir in dirs)
            {
                try
                {
                    if (!Directory.Exists(dir))
                        continue;
                    foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        try
                        {
                            freed += new FileInfo(file).Length;
                            File.Delete(file);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return freed;
        }
    }
}
