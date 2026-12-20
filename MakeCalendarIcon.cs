using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeCalendarIcon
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
        using (var page = Rounded(11, 17, 42, 36, 6))
        using (var forest = new SolidBrush(Color.FromArgb(23, 75, 61)))
        using (var paper = new SolidBrush(Color.FromArgb(248, 251, 249)))
        using (var mint = new SolidBrush(Color.FromArgb(183, 223, 199)))
        using (var gold = new SolidBrush(Color.FromArgb(238, 191, 106)))
        using (var binders = new Pen(Color.FromArgb(183, 223, 199), 4.5f))
        using (var png = new MemoryStream())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(size / 64f, size / 64f);
            g.FillPath(forest, background);
            g.FillPath(paper, page);
            g.SetClip(page);
            g.FillRectangle(mint, 11, 17, 42, 11);
            g.ResetClip();
            binders.StartCap = binders.EndCap = LineCap.Round;
            g.DrawLine(binders, 22, 12, 22, 21);
            g.DrawLine(binders, 42, 12, 42, 21);
            for (int row = 0; row < 2; row++)
                for (int column = 0; column < 3; column++)
                    g.FillRectangle(row == 1 && column == 2 ? gold : forest, 18 + 11 * column, 33 + 9 * row, 6, 5);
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
