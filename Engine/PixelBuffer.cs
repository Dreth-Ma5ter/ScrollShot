using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ScrollShot.Engine
{
    public sealed class PixelBuffer
    {
        public int Width { get; private set; }
        public int Height { get; private set; }
        public int Stride { get { return Width * 4; } }
        public byte[] Bgra { get; private set; }

        public PixelBuffer(int width, int height, byte[] bgra)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException("width");
            if (height <= 0) throw new ArgumentOutOfRangeException("height");
            if (bgra == null || bgra.Length < width * height * 4)
                throw new ArgumentException("Pixel buffer too small for dimensions.", "bgra");

            Width = width;
            Height = height;
            Bgra = bgra;
        }

        public BitmapSource ToBitmapSource()
        {
            BitmapSource bmp = BitmapSource.Create(
                Width,
                Height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                Bgra,
                Stride);
            bmp.Freeze();
            return bmp;
        }

        public void SaveToFile(string path, string format = "png", int jpegQuality = 92)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            BitmapSource source = ToBitmapSource();
            BitmapEncoder encoder = (string.Equals(format, "jpg", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(format, "jpeg", StringComparison.OrdinalIgnoreCase))
                ? (BitmapEncoder)new JpegBitmapEncoder { QualityLevel = jpegQuality }
                : new PngBitmapEncoder();

            encoder.Frames.Add(BitmapFrame.Create(source));
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(fs);
            }
        }
    }
}
