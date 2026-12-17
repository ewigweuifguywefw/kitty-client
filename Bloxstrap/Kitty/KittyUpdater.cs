using System.IO.Compression;
using System.Windows;

namespace Bloxstrap.Kitty
{
    public static class KittyUpdater
    {
        private static DateTime _lastCheckUtc = DateTime.MinValue;
        private static void Log(string msg)
        {
            try {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitty");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "updater.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}\n");
            } catch { }
            try { App.Logger.WriteLine("KittyUpdater", msg); } catch { }
        }

        public static async Task<bool> CheckForUpdates(Action? onUpdateFound = null, LaunchMode launchMode = LaunchMode.None, bool force = false)
        {
            const string LOG_IDENT = "KittyUpdater::CheckForUpdates";
            if (!force && DateTime.UtcNow - _lastCheckUtc < TimeSpan.FromMinutes(10)) return false;
            _lastCheckUtc = DateTime.UtcNow;
            try { return await CheckForUpdatesInner(onUpdateFound, launchMode); }
            catch (Exception ex) { try { App.Logger.WriteException(LOG_IDENT, ex); } catch { } return false; }
        }

        private static async Task<bool> CheckForUpdatesInner(Action? onUpdateFound, LaunchMode launchMode)
        {
            const string LOG_IDENT = "KittyUpdater::CheckForUpdates";
        
            // watcher/background kitty processes are normal, never block updates
            Log($"check start stamp={App.KittyBuildStamp} processes={Process.GetProcessesByName(App.ProjectName).Length}");

            App.Logger.WriteLine(LOG_IDENT, "Checking for updates...");

    #if !DEBUG_UPDATER
            GithubRelease? releaseInfo = null;
            long remoteStamp = 0;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                string stampText = await App.HttpClient.GetStringAsync($"https://raw.githubusercontent.com/{App.ProjectRepository}/main/version.txt", cts.Token);
                long.TryParse(stampText.Trim(), out remoteStamp);
            }
            catch (Exception ex) { App.Logger.WriteException(LOG_IDENT, ex); }
            if (remoteStamp <= App.KittyBuildStamp)
            {
                try
                {
                    var releaseTask = App.GetLatestRelease();
                    releaseInfo = await releaseTask.WaitAsync(TimeSpan.FromSeconds(3));
                }
                catch { releaseInfo = null; }
            }

            bool releaseNewer = releaseInfo?.Assets?.Count > 0 && !string.IsNullOrEmpty(releaseInfo.TagName) &&
                Utilities.CompareVersions(App.Version ?? "0.0.0", releaseInfo.TagName) == VersionComparison.LessThan;
            bool nightlyNewer = remoteStamp > App.KittyBuildStamp;
            if (nightlyNewer && (App.LaunchSettings?.UpgradeFlag.Active ?? false))
            {
                Log("already upgrade process, not looping");
                return false;
            }
            Log($"remoteStamp={remoteStamp} local={App.KittyBuildStamp} nightlyNewer={nightlyNewer} releaseNewer={releaseNewer}");
            if (nightlyNewer)
            {
                // nightly.link always serves latest successful build artifact.
                // verify that build's own version.txt is newer, instead of
                // requiring its sha to equal current main head (any newer
                // push/build-in-progress used to silently cancel updates).
                try
                {
                    using var runsCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    string runs = await App.HttpClient.GetStringAsync($"https://api.github.com/repos/{App.ProjectRepository}/actions/workflows/build.yml/runs?branch=main&status=success&per_page=1", runsCts.Token);
                    int shaIndex = runs.IndexOf("\"head_sha\": \"");
                    if (shaIndex >= 0 && runs.Length >= shaIndex + 53)
                    {
                        string buildSha = runs.Substring(shaIndex + 13, 40);
                        using var stampCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                        string buildStampText = await App.HttpClient.GetStringAsync($"https://raw.githubusercontent.com/{App.ProjectRepository}/{buildSha}/version.txt", stampCts.Token);
                        long.TryParse(buildStampText.Trim(), out long buildStamp);
                        Log($"latest successful build sha={buildSha} buildStamp={buildStamp}");
                        nightlyNewer = buildStamp > App.KittyBuildStamp;
                        if (nightlyNewer) remoteStamp = buildStamp;
                    }
                    else { Log("no successful build sha found"); nightlyNewer = false; }
                }
                catch (Exception ex) { Log($"build verify failed: {ex.Message}"); nightlyNewer = false; }
            }

            if (!releaseNewer && !nightlyNewer)
            {
                Log("no updates found");
                return false;
            }

            onUpdateFound?.Invoke();

            string version = nightlyNewer ? remoteStamp.ToString() : releaseInfo!.TagName;
    #else
            string version = App.Version;
    #endif


            try
            {
    #if DEBUG_UPDATER
                string downloadLocation = Path.Combine(Paths.TempUpdates, "Bloxstrap.exe");

                Directory.CreateDirectory(Paths.TempUpdates);

                File.Copy(Paths.Process, downloadLocation, true);
    #else
                string updateDir = Path.Combine(Paths.TempUpdates, version + "-" + Process.GetCurrentProcess().Id);
                Directory.CreateDirectory(updateDir);
                string downloadLocation = Path.Combine(updateDir, "kitty.exe");
                string stampFile = Path.Combine(updateDir, "kitty.stamp");
                bool cached = false;

                if (!cached)
                {
                    Log($"downloading {version}");
                    if (releaseNewer && !nightlyNewer)
                    {
                        var asset = releaseInfo!.Assets!.FirstOrDefault(a => a?.Name?.EndsWith(".exe") == true) ?? releaseInfo.Assets![0];
                        if (asset == null || string.IsNullOrEmpty(asset.BrowserDownloadUrl)) return false;
                        var response = await App.HttpClient.GetAsync(asset.BrowserDownloadUrl);
                        response.EnsureSuccessStatusCode();
                        await using var fileStream = new FileStream(downloadLocation, FileMode.Create, FileAccess.Write);
                        await response.Content.CopyToAsync(fileStream);
                    }
                    else
                    {
                        string zipLocation = Path.Combine(updateDir, "kitty.zip");
                        Exception? downloadError = null;
                        for (int attempt = 0; attempt < 3; attempt++)
                        {
                            try
                            {
                                using var response = await App.HttpClient.GetAsync($"https://nightly.link/{App.ProjectRepository}/workflows/build/main/kitty.zip");
                                response.EnsureSuccessStatusCode();
                                await using var zipStream = new FileStream(zipLocation, FileMode.Create, FileAccess.Write);
                                await response.Content.CopyToAsync(zipStream);
                                downloadError = null;
                                break;
                            }
                            catch (Exception ex)
                            {
                                downloadError = ex;
                                Log($"download attempt {attempt + 1} failed: {ex.Message}");
                                await Task.Delay(1000);
                            }
                        }
                        if (downloadError != null) throw downloadError;
                        using var archive = System.IO.Compression.ZipFile.OpenRead(zipLocation);
                        var entry = archive.Entries.FirstOrDefault(e => e.FullName.Equals("kitty.exe", StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidDataException("kitty.exe missing from update");
                        entry.ExtractToFile(downloadLocation, true);
                    }
                    var exeInfo = new FileInfo(downloadLocation);
                    if (!exeInfo.Exists || exeInfo.Length < 10_000_000)
                        throw new InvalidDataException("update download incomplete");
                    await using (var exeStream = File.OpenRead(downloadLocation))
                    {
                        if (exeStream.ReadByte() != 'M' || exeStream.ReadByte() != 'Z')
                            throw new InvalidDataException("update download invalid");
                    }
                    await File.WriteAllTextAsync(stampFile, version);
                }
    #endif

                Log($"starting {version}");

                ProcessStartInfo startInfo = new()
                {
                    FileName = downloadLocation,
                };

                startInfo.ArgumentList.Add("-upgrade");
                startInfo.ArgumentList.Add(Paths.Process);

                foreach (string arg in App.LaunchSettings?.Args ?? Array.Empty<string>())
                    startInfo.ArgumentList.Add(arg);

                if (launchMode == LaunchMode.Player && !startInfo.ArgumentList.Contains("-player"))
                    startInfo.ArgumentList.Add("-player");
                else if (launchMode == LaunchMode.Studio && !startInfo.ArgumentList.Contains("-studio"))
                    startInfo.ArgumentList.Add("-studio");

                App.Settings.Save();

                using var updateLock = new InterProcessLock("AutoUpdater");
            
                var started = Process.Start(startInfo);
                if (started == null)
                    throw new InvalidOperationException("update did not start");
                await Task.Delay(2500);
                if (started.HasExited)
                {
                    Log($"update process exited code={started.ExitCode}");
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "An exception occurred when running the auto-updater");
                App.Logger.WriteException(LOG_IDENT, ex);

                Log($"update failed: {ex.Message}");
                Application.Current?.Dispatcher.Invoke(() => Frontend.ShowMessageBox(
                    "update failed",
                    MessageBoxImage.None
                ));
            }

            return false;
        }
    }
}
