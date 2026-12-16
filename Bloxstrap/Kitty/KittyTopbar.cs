using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace Bloxstrap.Kitty
{
    public static class KittyTopbar
    {
        private static readonly string[] Folders =
        {
            @"content\textures\ui\TopBar",
            @"content\textures\SelfView",
            @"content\textures\ui\Menu",
            @"content\textures\ui\Chat"
        };

        public static void Generate(string versionDirectory, string modificationsDirectory)
        {
            try
            {
                foreach (string folder in Folders)
                {
                    string source = Path.Combine(versionDirectory, folder);
                    if (!Directory.Exists(source))
                        continue;

                    string target = Path.Combine(modificationsDirectory, folder);
                    Directory.CreateDirectory(target);

                    foreach (string file in Directory.GetFiles(source, "*.png", SearchOption.AllDirectories))
                    {
                        try
                        {
                            string rel = Path.GetRelativePath(source, file);
                            string output = Path.Combine(target, rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                            Recolor(file, output);
                        }
                        catch
                        {
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void Recolor(string source, string target)
        {
            using var input = new Bitmap(source);
            using var output = new Bitmap(input.Width, input.Height, PixelFormat.Format32bppArgb);

            var rect = new Rectangle(0, 0, input.Width, input.Height);
            var inData = input.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var outData = output.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

            int bytes = Math.Abs(inData.Stride) * input.Height;
            byte[] pixels = new byte[bytes];
            Marshal.Copy(inData.Scan0, pixels, 0, bytes);

            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                byte alpha = pixels[i + 3];
                if (alpha == 0)
                    continue;

                double luminance = (0.299 * pixels[i + 2] + 0.587 * pixels[i + 1] + 0.114 * pixels[i]) / 255.0;
                pixels[i] = (byte)(0xab * luminance);
                pixels[i + 1] = (byte)(0x8f * luminance);
                pixels[i + 2] = (byte)(0xff * luminance);
            }

            Marshal.Copy(pixels, 0, outData.Scan0, bytes);
            input.UnlockBits(inData);
            output.UnlockBits(outData);
            output.Save(target, ImageFormat.Png);
        }
    }
}
