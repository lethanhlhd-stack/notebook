using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace LichThang
{
    sealed class OcrToken
    {
        public string Text;
        public RectangleF Box;
        public float X { get { return Box.Left + Box.Width / 2; } }
        public float Y { get { return Box.Top + Box.Height / 2; } }
    }

    sealed class WinOcr
    {
        readonly OcrEngine engine;

        public WinOcr()
        {
            var english = new Language("en-US");
            engine = OcrEngine.IsLanguageSupported(english) ? OcrEngine.TryCreateFromLanguage(english) : OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new InvalidOperationException("Máy chưa có ngôn ngữ nhận diện chữ của Windows. Bạn vẫn có thể nhập ca bằng tay.");
        }

        public List<OcrToken> Read(Bitmap source, Rectangle region, double preferredScale)
        {
            if (region.Width <= 0 || region.Height <= 0) return new List<OcrToken>();
            var scale = Math.Min(preferredScale, (double)OcrEngine.MaxImageDimension / Math.Max(region.Width, region.Height));
            int width = Math.Max(1, (int)(region.Width * scale)), height = Math.Max(1, (int)(region.Height * scale));
            using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(source, new Rectangle(0, 0, width, height), region, GraphicsUnit.Pixel);
                }
                var locked = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, bitmap.PixelFormat);
                var bytes = new byte[width * height * 4];
                try { System.Runtime.InteropServices.Marshal.Copy(locked.Scan0, bytes, 0, bytes.Length); }
                finally { bitmap.UnlockBits(locked); }
                using (var writer = new DataWriter())
                {
                    writer.WriteBytes(bytes);
                    using (var software = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Bgra8, width, height))
                    {
                        var operation = engine.RecognizeAsync(software);
                        var timeout = System.Diagnostics.Stopwatch.StartNew();
                        while (operation.Status == AsyncStatus.Started && timeout.Elapsed.TotalSeconds < 15) Thread.Sleep(10);
                        if (operation.Status == AsyncStatus.Started) { operation.Cancel(); throw new TimeoutException(); }
                        var result = operation.GetResults();
                        return result.Lines.SelectMany(line => line.Words).Select(word => {
                            var r = word.BoundingRect;
                            return new OcrToken { Text = word.Text, Box = new RectangleF(
                                region.X + (float)(r.X / scale), region.Y + (float)(r.Y / scale),
                                (float)(r.Width / scale), (float)(r.Height / scale)) };
                        }).ToList();
                    }
                }
            }
        }
    }
}
