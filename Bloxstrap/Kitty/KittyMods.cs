using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text.Json;

namespace Bloxstrap.Kitty
{
    public static class KittyMods
    {
        public static string CustomizePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "kitty", "customize.json");

        private static JsonElement Load()
        {
            try
            {
                if (File.Exists(CustomizePath))
                    return JsonDocument.Parse(File.ReadAllText(CustomizePath)).RootElement.Clone();
            }
            catch { }
            return default;
        }

        private static bool On(JsonElement root, string name, bool fallback)
        {
            try
            {
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value))
                    return value.ValueKind == JsonValueKind.True;
            }
            catch { }
            return fallback;
        }

        private static string Text(JsonElement root, string name, string fallback)
        {
            try
            {
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) &&
                    value.ValueKind == JsonValueKind.String)
                    return value.GetString() ?? fallback;
            }
            catch { }
            return fallback;
        }

        public static void ApplyToLatest()
        {
            try
            {
                if (!Paths.Initialized || !Directory.Exists(Paths.Versions)) return;
                var version = Directory.GetDirectories(Paths.Versions)
                    .Where(d => File.Exists(Path.Combine(d, "RobloxPlayerBeta.exe")))
                    .OrderByDescending(d => Directory.GetLastWriteTimeUtc(d)).FirstOrDefault();
                if (version == null) return;
                // bootstrapper copies modifications into the version folder
                // and restores originals via its manifest when a mod file
                // is removed; copying here directly bypassed that restore
                Generate(version, Paths.Modifications);
            }
            catch { }
        }

        public static void Generate(string? versionDirectory, string? modificationsDirectory)
        {
            if (string.IsNullOrEmpty(versionDirectory) || string.IsNullOrEmpty(modificationsDirectory)) return;
            var theme = Load();
            if (!On(theme, "enabled", true))
                return;

            try
            {
                if (On(theme, "pinkTopbar", true))
                    KittyTopbar.Generate(versionDirectory, modificationsDirectory);
                else
                    RemoveFolders(versionDirectory, modificationsDirectory, KittyTopbar.Folders);
                if (On(theme, "kittyCursor", false))
                    Cursor(modificationsDirectory);
                else
                    RemoveFiles(versionDirectory, modificationsDirectory, @"content\textures\Cursors\KeyboardMouse", new[] { "ArrowCursor.png", "ArrowFarCursor.png" });
                if (On(theme, "pinkSky", false))
                    RecolorFolder(versionDirectory, modificationsDirectory, @"content\sky");
                else
                    RemoveFolders(versionDirectory, modificationsDirectory, new[] { @"content\sky" });
                if (On(theme, "oldSounds", false))
                    Sounds(modificationsDirectory);
                else
                    RemoveFiles(versionDirectory, modificationsDirectory, @"content\sounds", SoundFiles);
                Font(theme, modificationsDirectory);
            }
            catch { }
        }

        private static readonly string[] SoundFiles =
        {
            "action_footsteps_plastic.mp3", "action_jump.mp3", "action_get_up.mp3",
            "action_falling.mp3", "action_jump_land.mp3", "action_swim.mp3", "impact_water.mp3"
        };

        private static void RemoveFolders(string versionDirectory, string modificationsDirectory, string[] folders)
        {
            foreach (string folder in folders)
            foreach (string root in new[] { modificationsDirectory })
            {
                try
                {
                    string dir = Path.Combine(root, folder);
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, true);
                }
                catch { }
            }
        }

        private static void RemoveFiles(string versionDirectory, string modificationsDirectory, string folder, string[] files)
        {
            foreach (string file in files)
            foreach (string root in new[] { modificationsDirectory })
            {
                try
                {
                    string path = Path.Combine(root, folder, file);
                    if (File.Exists(path))
                        File.Delete(path);
                }
                catch { }
            }
        }

        private static void Cursor(string modificationsDirectory)
        {
            string dir = Path.Combine(modificationsDirectory, @"content\textures\Cursors\KeyboardMouse");
            Directory.CreateDirectory(dir);

            using var bitmap = new Bitmap(64, 64, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                bool drew = false;
                try
                {
                    var info = System.Windows.Application.GetResourceStream(
                        new Uri("pack://application:,,,/Resources/KittyLogo.png"));
                    if (info != null)
                    {
                        using var logo = new Bitmap(info.Stream);
                        using var cat = new Bitmap(logo.Width, logo.Height, PixelFormat.Format32bppArgb);
                        for (int y = 0; y < logo.Height; y++)
                        for (int x = 0; x < logo.Width; x++)
                        {
                            Color p = logo.GetPixel(x, y);
                            int max = Math.Max(p.R, Math.Max(p.G, p.B));
                            cat.SetPixel(x, y, p.A == 0 || max < 90
                                ? Color.Transparent
                                : Color.FromArgb(p.A, p.R, p.G, p.B));
                        }
                        graphics.DrawImage(cat, new Rectangle(2, 2, 56, 56));
                        drew = true;
                    }
                }
                catch { }
                if (!drew)
                {
                    var points = new[]
                    {
                        new PointF(14, 6), new PointF(14, 48), new PointF(26, 37),
                        new PointF(34, 54), new PointF(42, 50), new PointF(34, 34),
                        new PointF(50, 34)
                    };
                    using var fill = new SolidBrush(Color.FromArgb(0xff, 0x8f, 0xab));
                    using var outline = new Pen(Color.FromArgb(0x0d, 0x0d, 0x10), 3);
                    graphics.FillPolygon(fill, points);
                    graphics.DrawPolygon(outline, points);
                }
            }

            bitmap.Save(Path.Combine(dir, "ArrowCursor.png"), ImageFormat.Png);
            bitmap.Save(Path.Combine(dir, "ArrowFarCursor.png"), ImageFormat.Png);
        }

        private static void Sounds(string modificationsDirectory)
        {
            string dir = Path.Combine(modificationsDirectory, @"content\sounds");
            Directory.CreateDirectory(dir);
            var assembly = Assembly.GetExecutingAssembly();
            var map = new Dictionary<string, string>
            {
                ["action_footsteps_plastic.mp3"] = "Sounds.OldWalk.mp3",
                ["action_jump.mp3"] = "Sounds.OldJump.mp3",
                ["action_get_up.mp3"] = "Sounds.OldGetUp.mp3",
                ["action_falling.mp3"] = "Sounds.Empty.mp3",
                ["action_jump_land.mp3"] = "Sounds.Empty.mp3",
                ["action_swim.mp3"] = "Sounds.Empty.mp3",
                ["impact_water.mp3"] = "Sounds.Empty.mp3"
            };

            foreach (var pair in map)
            {
                string? name = assembly.GetManifestResourceNames()
                    .FirstOrDefault(x => x.EndsWith(pair.Value));
                if (name == null)
                    continue;
                using var stream = assembly.GetManifestResourceStream(name);
                if (stream == null)
                    continue;
                using var file = File.Create(Path.Combine(dir, pair.Key));
                stream.CopyTo(file);
            }
        }

        private static void Font(JsonElement theme, string modificationsDirectory)
        {
            string dir = Path.Combine(modificationsDirectory, @"content\fonts");
            string target = Path.Combine(dir, "CustomFont.ttf");
            string choice = Text(theme, "font", "mono");

            if (!On(theme, "appFont", false) || choice == "default")
            {
                if (File.Exists(target))
                    File.Delete(target);
                return;
            }

            Directory.CreateDirectory(dir);
            if (choice == "mono")
            {
                string consola = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "consola.ttf");
                if (File.Exists(consola))
                    File.Copy(consola, target, true);
                return;
            }

            var assembly = Assembly.GetExecutingAssembly();
            string? name = assembly.GetManifestResourceNames()
                .FirstOrDefault(x => x.Contains("Rubik") && x.EndsWith(".ttf"));
            if (name == null)
                return;
            using var stream = assembly.GetManifestResourceStream(name);
            if (stream == null)
                return;
            using var file = File.Create(target);
            stream.CopyTo(file);
        }

        private static void RecolorFolder(string versionDirectory, string modificationsDirectory, string folder)
        {
            string source = Path.Combine(versionDirectory, folder);
            if (!Directory.Exists(source))
                return;
            string target = Path.Combine(modificationsDirectory, folder);
            Directory.CreateDirectory(target);

            foreach (string file in Directory.GetFiles(source, "*.png", SearchOption.AllDirectories))
            {
                try
                {
                    string relative = Path.GetRelativePath(source, file);
                    string output = Path.Combine(target, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                    using var input = new Bitmap(file);
                    using var bitmap = new Bitmap(input.Width, input.Height, PixelFormat.Format32bppArgb);
                    using var graphics = Graphics.FromImage(bitmap);
                    var matrix = new ColorMatrix(new[]
                    {
                        new[] { 1.15f, 0, 0, 0, 0 },
                        new[] { 0, 0.72f, 0, 0, 0 },
                        new[] { 0, 0, 0.92f, 0, 0 },
                        new[] { 0, 0, 0, 1f, 0 },
                        new[] { 0.06f, 0, 0.03f, 0, 1f }
                    });
                    using var attributes = new ImageAttributes();
                    attributes.SetColorMatrix(matrix);
                    graphics.DrawImage(input, new Rectangle(0, 0, input.Width, input.Height),
                        0, 0, input.Width, input.Height, GraphicsUnit.Pixel, attributes);
                    bitmap.Save(output, ImageFormat.Png);
                }
                catch { }
            }
        }
    }
}
