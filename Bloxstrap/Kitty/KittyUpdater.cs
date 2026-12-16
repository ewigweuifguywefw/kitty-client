using System.IO.Compression;
using System.Windows;

namespace Bloxstrap.Kitty
{
    public static class KittyUpdater
    {
        private static bool _checked;
        private static void Log(string msg)
        {
            try {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "kitty");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "updater.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}\n");
            } catch { }
            try { App.Logger.WriteLine("KittyUpdater", msg); } catch { }
        }

        public static async Task<bool> CheckForUpdates(Action? onUpdateFound = null, LaunchMode launchMode = LaunchMode.None)
        {
            const string LOG_IDENT = "KittyUpdater::CheckForUpdates";
            if (_checked) return false;
            _checked = true;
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
                    else Log("no successful build sha found, trusting nightly artifact");
                }
                catch (Exception ex) { Log($"build verify failed, trusting nightly: {ex.Message}"); }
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
                Directory.CreateDirectory(Paths.TempUpdates);
                string downloadLocation = Path.Combine(Paths.TempUpdates, "kitty.exe");
                string stampFile = Path.Combine(Paths.TempUpdates, "kitty.stamp");
                bool cached = File.Exists(downloadLocation) && File.Exists(stampFile) &&
                    (await File.ReadAllTextAsync(stampFile)).Trim() == version;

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
                        string zipLocation = Path.Combine(Paths.TempUpdates, "kitty.zip");
                        var response = await App.HttpClient.GetAsync($"https://nightly.link/{App.ProjectRepository}/workflows/build/main/kitty.zip");
                        response.EnsureSuccessStatusCode();
                        await using (var zipStream = new FileStream(zipLocation, FileMode.Create, FileAccess.Write))
                            await response.Content.CopyToAsync(zipStream);
                        using var archive = System.IO.Compression.ZipFile.OpenRead(zipLocation);
                        var entry = archive.Entries.FirstOrDefault(e => e.Name.Equals("kitty.exe", StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidDataException("kitty.exe missing from update");
                        entry.ExtractToFile(downloadLocation, true);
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

                foreach (string arg in App.LaunchSettings?.Args ?? Array.Empty<string>())
                    startInfo.ArgumentList.Add(arg);

                if (launchMode == LaunchMode.Player && !startInfo.ArgumentList.Contains("-player"))
                    startInfo.ArgumentList.Add("-player");
                else if (launchMode == LaunchMode.Studio && !startInfo.ArgumentList.Contains("-studio"))
                    startInfo.ArgumentList.Add("-studio");

                App.Settings.Save();

                new InterProcessLock("AutoUpdater");
            
                Process.Start(startInfo);

                return true;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "An exception occurred when running the auto-updater");
                App.Logger.WriteException(LOG_IDENT, ex);

                Application.Current?.Dispatcher.Invoke(() => Frontend.ShowMessageBox(
                    string.Format(Strings.Bootstrapper_AutoUpdateFailed, version),
                    MessageBoxImage.Information
                ));

                Utilities.ShellExecute(StaticContent.DownloadURL);
            }

            return false;
        }
    }
}
