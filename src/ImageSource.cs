// Still images (PNG, JPEG, BMP, GIF, TIFF) as a one-frame source, and PNG export.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace AsciiVideoStudio
{
    sealed class ImageSource : IVideoSource
    {
        static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".jfif" };

        public static bool IsImage(string path) { return Array.IndexOf(Extensions, Path.GetExtension(path).ToLowerInvariant()) >= 0; }

        long index;
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int FpsNum { get { return 30; } }
        public int FpsDen { get { return 1; } }
        public double Fps { get { return 30; } }
        public double Duration { get { return 0; } }
        public byte[] Frame { get; private set; }

        public ImageSource(string path, int maxWidth)
        {
            // read through a copy so the file isn't kept locked
            using (var stream = new MemoryStream(File.ReadAllBytes(path)))
            using (var original = Image.FromStream(stream))
            {
                int w = original.Width, h = original.Height;
                if (w > maxWidth) { h = Math.Max(2, (int)Math.Round((double)h * maxWidth / w)); w = maxWidth; }
                Width = w; Height = h;
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Black);   // transparent areas become black
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(original, 0, 0, w, h);
                    }
                    var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                    Frame = new byte[w * h * 4];
                    for (int y = 0; y < h; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), Frame, y * w * 4, w * 4);
                    bmp.UnlockBits(data);
                }
            }
        }

        public bool ReadFrame(out long timestamp) { timestamp = index++ * 10000000L / 30; return true; }
        public void Rewind() { index = 0; }
        public void Seek(double seconds) { index = 0; }
        public void Dispose() { }

        // renders the image as ASCII and saves it as a PNG
        public static string ExportPng(IVideoSource image, string path, RenderSettings s)
        {
            var ascii = new AsciiRenderer();
            ascii.Render(image.Frame, image.Width, image.Height, s);
            using (var bmp = new Bitmap(ascii.OutWidth, ascii.OutHeight, PixelFormat.Format32bppRgb))
            {
                ascii.CopyTo(bmp);
                bmp.Save(path, ImageFormat.Png);
            }
            return string.Format("Saved {0} - {1}x{2}", Path.GetFileName(path), ascii.OutWidth, ascii.OutHeight);
        }
    }
}
