using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeNotebookIcon
{
    static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        var d = 2 * radius;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static byte[] Frame(int size)
    {
        using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(bitmap))
        using (var background = Rounded(1, 1, 62, 62, 14))
        using (var pages = Rounded(16, 13, 38, 43, 7))
        using (var cover = Rounded(13, 8, 39, 43, 8))
        using (var spine = Rounded(13, 8, 9, 43, 4))
        using (var forest = new SolidBrush(Color.FromArgb(23, 75, 61)))
        using (var paper = new SolidBrush(Color.FromArgb(255, 244, 221)))
        using (var mint = new SolidBrush(Color.FromArgb(184, 236, 199)))
        using (var binding = new SolidBrush(Color.FromArgb(111, 186, 151)))
        using (var calendar = Rounded(23, 24, 24, 20, 3))
        using (var gold = new SolidBrush(Color.FromArgb(255, 203, 112)))
        using (var title = new Font("Segoe UI", 6.25f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var png = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 64f, size / 64f);
            g.FillPath(forest, background);
            g.FillPath(paper, pages);
            g.FillPath(mint, cover);
            g.FillPath(binding, spine);

            g.FillPolygon(gold, new[] {
                new PointF(39, 49), new PointF(46, 49), new PointF(46, 59),
                new PointF(42.5f, 56), new PointF(39, 59)
            });
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var center = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("NOTEBOOK", title, forest, new RectangleF(16, 10, 37, 12), center);
            g.FillPath(paper, calendar);
            g.FillRectangle(binding, 24, 25, 22, 4);
            for (int row = 0; row < 2; row++)
                for (int column = 0; column < 3; column++)
                    g.FillRectangle(row == 1 && column == 2 ? gold : forest, 26 + column * 6, 31 + row * 6, 4, 3);
            bitmap.Save(png, ImageFormat.Png);
            return png.ToArray();
        }
    }

    static void Main(string[] args)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var data = Array.ConvertAll(sizes, Frame);
        using (var writer = new BinaryWriter(File.Create(args[0])))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)sizes.Length);
            int offset = 6 + 16 * data.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                writer.Write((byte)(sizes[i] % 256));
                writer.Write((byte)(sizes[i] % 256));
                writer.Write((ushort)0);
                writer.Write((ushort)1);
                writer.Write((ushort)32);
                writer.Write(data[i].Length);
                writer.Write(offset);
                offset += data[i].Length;
            }
            foreach (var frame in data) writer.Write(frame);
        }
        File.WriteAllBytes(args[1], data[4]);
    }
}
