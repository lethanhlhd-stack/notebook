using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace LichThang
{
    static class ShiftGlyphs
    {
        const int Side = 24;
        sealed class Glyph
        {
            public string Code;
            public float Aspect;
            public float[] Ink;
        }

        static readonly Lazy<List<Glyph>> Templates = new Lazy<List<Glyph>>(CreateTemplates);

        static List<Glyph> CreateTemplates()
        {
            var templates = new List<Glyph>();
            foreach (string code in Shifts.Codes.Concat(new[] { "0", "O" }))
            foreach (string family in new[] { "Arial", "Calibri", "Segoe UI", "Tahoma" })
            foreach (FontStyle style in new[] { FontStyle.Regular, FontStyle.Bold })
            {
                using (var bitmap = new Bitmap(100, 55))
                using (var graphics = Graphics.FromImage(bitmap))
                using (var font = new Font(family, 24, style, GraphicsUnit.Pixel))
                {
                    graphics.Clear(Color.White);
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    graphics.DrawString(code, font, Brushes.Black, new PointF(6, 5));
                    graphics.Flush();
                    templates.Add(Normalize(bitmap, code));
                }
            }
            return templates;
        }

        static Glyph Normalize(Bitmap source, string code)
        {
            int left = source.Width, top = source.Height, right = -1, bottom = -1;
            for (int x = 0; x < source.Width; x++)
            for (int y = 0; y < source.Height; y++)
            {
                if (source.GetPixel(x, y).R >= 155) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
            if (right < left || bottom < top) return null;
            int width = right - left + 1, height = bottom - top + 1;
            var glyph = new Glyph { Code = code, Aspect = (float)width / height, Ink = new float[Side * Side] };
            using (var resized = new Bitmap(Side, Side))
            using (var g = Graphics.FromImage(resized))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(source, new Rectangle(1, 1, Side - 2, Side - 2), new Rectangle(left, top, width, height), GraphicsUnit.Pixel);
                g.Flush();
                for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                    glyph.Ink[y * Side + x] = (255 - resized.GetPixel(x, y).R) / 255f;
            }
            return glyph;
        }

        static float Difference(Glyph actual, Glyph expected)
        {
            float best = float.MaxValue;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                float sum = 0;
                for (int y = 0; y < Side; y++)
                for (int x = 0; x < Side; x++)
                {
                    int xx = x + dx, yy = y + dy;
                    float ink = xx >= 0 && xx < Side && yy >= 0 && yy < Side ? expected.Ink[yy * Side + xx] : 0;
                    sum += Math.Abs(actual.Ink[y * Side + x] - ink);
                }
                best = Math.Min(best, sum);
            }
            return best / (Side * Side) + .29f * (float)Math.Abs(Math.Log(actual.Aspect / expected.Aspect));
        }

        public static string Read(Bitmap cell, bool mostlyRed, string backgroundCode)
        {
            var actual = Normalize(cell, null);
            if (actual == null) return null;
            var results = Templates.Value.Where(glyph => glyph != null &&
                (!mostlyRed || glyph.Code == "OD" || glyph.Code == "ON") &&
                (backgroundCode == null || glyph.Code == backgroundCode || (backgroundCode == "0" && glyph.Code == "O")))
                .GroupBy(glyph => glyph.Code == "O" ? "0" : glyph.Code)
                .Select(group => new { Code = group.Key, Error = group.Min(glyph => Difference(actual, glyph)) })
                .OrderBy(result => result.Error).Take(2).ToArray();
            if (results.Length == 0) return null;
            var first = results[0];
            if (first.Error > (backgroundCode == null ? .28f : .34f) ||
                (results.Length > 1 && results[1].Error - first.Error < .045f)) return null;
            return first.Code;
        }
    }
}
