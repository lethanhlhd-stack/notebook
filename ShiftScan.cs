using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace LichThang
{
    public sealed class ShiftDay
    {
        public DateTime Day;
        public string Code;
    }

    static class Shifts
    {
        public static readonly string[] Codes = { "D", "N", "AL", "OD", "ON" };
        public static bool IsCode(string code) { return Codes.Contains(code); }
        public static bool IsLabel(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length <= 80 && value.Any(char.IsLetter) &&
                !value.Any(char.IsControl) && !value.Equals("O", StringComparison.OrdinalIgnoreCase);
        }

        public static Color Background(string code)
        {
            if (code == "D" || code == "OD") return Color.FromArgb(205, 232, 172);
            if (code == "N" || code == "ON") return Color.FromArgb(0xF0, 0xC3, 0x2B);
            if (code == "AL") return Color.FromArgb(0xFA, 0xFF, 0x35);
            return Color.White;
        }

        public static Color Foreground(string code)
        {
            bool red = code == "OD" || code == "ON" || (IsLabel(code) && !IsCode(code));
            return red ? Color.FromArgb(177, 27, 31) : Theme.Ink;
        }

        public static List<ShiftDay> Apply(IEnumerable<ShiftDay> stored, DateTime month, IDictionary<int, string> changes)
        {
            var merged = stored.ToDictionary(day => day.Day.Date, day => day.Code);
            foreach (var change in changes)
            {
                var day = new DateTime(month.Year, month.Month, change.Key);
                if (change.Value == "") merged.Remove(day);
                else if (IsLabel(change.Value)) merged[day] = change.Value;
            }
            return merged.OrderBy(day => day.Key).Select(day => new ShiftDay { Day = day.Key, Code = day.Value }).ToList();
        }
    }

    sealed class ShiftScan
    {
        public DateTime? Period;
        public float FirstX, Pitch, HeaderY;
        public Rectangle Row;
        public bool HasGrid { get { return Pitch > 0; } }
        public int RowCount;
        public readonly string[] Cells = new string[31];
        public readonly string[] Warnings = new string[31];
    }

    sealed class ShiftScanner
    {
        readonly WinOcr ocr = new WinOcr();
        static readonly string[] MonthNames = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };
        static readonly Regex MonthTitle = new Regex(@"(?i)(?<![a-z])(jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[-./ ]+(20\d\d|19\d\d|\d\d)(?!\d)");
        static readonly Regex NumericTitle = new Regex(@"(?i)(?<!\d)(?:th[aá]ng\s*)?(0?[1-9]|1[0-2])\s*[/.-]\s*(19\d\d|20\d\d)(?!\d)");

        public ShiftScan Scan(Bitmap image, int? chosenY)
        {
            var result = new ShiftScan();
            var words = ocr.Read(image, new Rectangle(0, 0, image.Width, image.Height), 2.5);
            var lines = Lines(words);
            result.Period = FindPeriod(lines);
            FindGrid(lines, result);
            if (!result.HasGrid) return result;
            var rows = FindRows(image, result);
            result.RowCount = rows.Count;
            if (chosenY.HasValue)
                result.Row = rows.FirstOrDefault(row => chosenY.Value >= row.Top && chosenY.Value < row.Bottom);
            else if (rows.Count == 1)
                result.Row = rows[0];
            if (!result.Row.IsEmpty) ReadRow(image, result, words);
            return result;
        }

        static List<List<OcrToken>> Lines(List<OcrToken> words)
        {
            var lines = new List<List<OcrToken>>();
            foreach (var word in words.OrderBy(word => word.Y))
            {
                var last = lines.LastOrDefault();
                if (last == null || word.Y - last[0].Y > Math.Max(3, last[0].Box.Height * .42))
                    lines.Add(new List<OcrToken> { word });
                else last.Add(word);
            }
            return lines;
        }

        static DateTime? FindPeriod(List<List<OcrToken>> lines)
        {
            // Prefer the printed period (for example Dec-26), including adjacent OCR tokens.
            foreach (var line in lines)
            {
                var sorted = line.OrderBy(word => word.X).ToArray();
                for (int i = 0; i < sorted.Length; i++)
                {
                    var word = sorted[i];
                    var candidate = word.Text.Replace('–', '-').Replace('—', '-');
                    if (i + 1 < sorted.Length && sorted[i + 1].Box.Left - word.Box.Right <= Math.Max(10, word.Box.Height))
                        candidate += " " + sorted[i + 1].Text;
                    var match = MonthTitle.Match(candidate);
                    int month, year;
                    if (match.Success)
                    {
                        month = Array.IndexOf(MonthNames, match.Groups[1].Value.ToLowerInvariant()) + 1;
                        year = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                        if (year < 100) year += 2000;
                    }
                    else
                    {
                        match = NumericTitle.Match(candidate);
                        if (!match.Success) continue;
                        month = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                        year = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                    }
                    if (year >= 1901 && year <= 2099) return new DateTime(year, month, 1);
                }
            }
            return null;
        }

        static int DayNumber(string text)
        {
            int number;
            return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                number >= 1 && number <= 31 ? number : 0;
        }

        static void FindGrid(List<List<OcrToken>> lines, ShiftScan result)
        {
            int bestCount = 0;
            double bestError = double.MaxValue;
            foreach (var line in lines)
            {
                var numbers = line.Select(word => new { Word = word, Number = DayNumber(word.Text) })
                    .Where(word => word.Number > 0).ToArray();
                if (numbers.Length < 7) continue;
                foreach (var a in numbers)
                foreach (var b in numbers)
                {
                    if (b.Number - a.Number < 10) continue;
                    float pitch = (b.Word.X - a.Word.X) / (b.Number - a.Number);
                    if (pitch < 9 || pitch > 200) continue;
                    float start = a.Word.X - (a.Number - 1) * pitch;
                    var matches = numbers.Where(n => Math.Abs(n.Word.X - (start + (n.Number - 1) * pitch)) < pitch * .26)
                        .GroupBy(n => n.Number).Select(group => group.OrderBy(n => Math.Abs(n.Word.X - (start + (n.Number - 1) * pitch))).First())
                        .ToArray();
                    if (matches.Length < Math.Max(7, bestCount)) continue;
                    double error = matches.Average(n => Math.Abs(n.Word.X - (start + (n.Number - 1) * pitch)));
                    if (matches.Length == bestCount && error >= bestError) continue;
                    bestCount = matches.Length;
                    bestError = error;
                    result.FirstX = start;
                    result.Pitch = pitch;
                    result.HeaderY = (float)matches.Average(n => n.Word.Y);
                }
            }
        }

        static List<Rectangle> FindRows(Bitmap image, ShiftScan grid)
        {
            int first = Math.Max(0, (int)(grid.FirstX - grid.Pitch * .42f));
            int last = Math.Min(image.Width - 1, (int)(grid.FirstX + grid.Pitch * 30.42f));
            var lines = new List<int>();
            int from = Math.Max(0, (int)grid.HeaderY + 3);
            for (int y = from; y < image.Height; y++)
            {
                int total = 0, flat = 0;
                for (int x = first; x < last; x += 2)
                {
                    var color = image.GetPixel(x, y);
                    if (Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B)) < 22 &&
                        color.R < 210) flat++;
                    total++;
                }
                if (total > 0 && flat > total * .43 && (lines.Count == 0 || y - lines.Last() > 2)) lines.Add(y);
            }
            if (lines.Count == 0) return new List<Rectangle>();
            if (image.Height - lines.Last() > 10) lines.Add(image.Height);
            var rows = new List<Rectangle>();
            for (int i = 0; i + 1 < lines.Count; i++)
            {
                int top = lines[i] + 1, height = lines[i + 1] - top;
                if (height < 10 || height > grid.Pitch * 1.7) continue;
                var candidate = new Rectangle(first, top, last - first, height);
                if (IsFilterRow(image, grid, candidate)) continue;
                rows.Add(candidate);
            }
            return rows;
        }

        static bool IsFilterRow(Bitmap image, ShiftScan grid, Rectangle row)
        {
            // Filter boxes repeat with nearly identical grey ink in every column.
            if (row.Top - grid.HeaderY > grid.Pitch) return false;
            int repeated = 0, sampled = 0;
            for (int i = 0; i < 12; i++)
            {
                int x = (int)(grid.FirstX + grid.Pitch * (i + .34));
                if (x < 1 || x + 3 >= image.Width) continue;
                int grey = 0;
                for (int y = row.Top + 2; y < row.Bottom - 2; y++)
                for (int p = x - 1; p <= x + 3; p++)
                {
                    var c = image.GetPixel(p, y);
                    if (c.R >= 105 && c.R <= 225 && Math.Abs(c.R - c.G) < 8 && Math.Abs(c.R - c.B) < 8) grey++;
                }
                sampled++;
                if (grey >= 4) repeated++;
            }
            return sampled > 3 && repeated >= sampled * .75;
        }

        static bool Ink(Color c)
        {
            return Math.Max(c.R, Math.Max(c.G, c.B)) < 145 ||
                (c.R > 148 && c.G < 100 && c.B < 100 && c.R - c.G > 78);
        }

        static string BackgroundHint(int white, int green, int gold, int yellow, int pixels, bool red)
        {
            if (green > pixels * .55) return red ? "OD" : "D";
            if (gold > pixels * .55) return red ? "ON" : "N";
            if (!red && yellow > pixels * .55) return "AL";
            if (!red && white > pixels * .72) return "0";
            return null;
        }

        static void ReadRow(Bitmap image, ShiftScan scan, List<OcrToken> words)
        {
            for (int i = 0; i < scan.Cells.Length; i++)
            {
                float center = scan.FirstX + scan.Pitch * i;
                int left = (int)Math.Round(center - scan.Pitch * .39f), right = (int)Math.Round(center + scan.Pitch * .39f);
                if (left < 0 || right > image.Width || right <= left) { scan.Warnings[i] = "Ngày nằm ngoài ảnh."; continue; }
                int top = scan.Row.Top + 2, bottom = scan.Row.Bottom - 2;
                if (bottom <= top) { scan.Warnings[i] = "Hàng ca quá thấp."; continue; }
                string label = string.Join(" ", words.Where(word => word.X >= left && word.X < right && word.Y >= top && word.Y < bottom &&
                     word.Text.Any(char.IsLetterOrDigit)).OrderBy(word => word.X).Select(word => word.Text)).Trim();
                string text = label.ToUpperInvariant();
                using (var cell = new Bitmap(right - left, bottom - top))
                {
                    int ink = 0, red = 0, white = 0, green = 0, gold = 0, yellow = 0;
                    for (int x = left; x < right; x++)
                    for (int y = top; y < bottom; y++)
                    {
                        var color = image.GetPixel(x, y);
                        bool dark = Ink(color);
                        cell.SetPixel(x - left, y - top, dark ? Color.Black : Color.White);
                        if (dark) { ink++; if (color.R - color.G > 78) red++; }
                        if (color.R > 235 && color.G > 235 && color.B > 235) white++;
                        else if (color.G > color.R + 16 && color.G > color.B + 22) green++;
                        else if (color.R > 205 && color.R > color.G + 22 && color.G > color.B + 50) gold++;
                        else if (color.R > 220 && color.G > 220 && color.B < 185) yellow++;
                    }
                    if (ink <= 2 && text.Length == 0) { scan.Cells[i] = ""; continue; }
                    bool mostlyRed = red > ink * .38;
                    var hint = BackgroundHint(white, green, gold, yellow, cell.Width * cell.Height, mostlyRed);
                    // A white cell can also come from a monochrome image. Prefer a recognized shift there.
                    var shape = ShiftGlyphs.Read(cell, mostlyRed, hint == "0" && Shifts.IsCode(text) ? null : hint);
                    if (text == "0" || text == "O" || (shape == "0" && text == ""))
                        scan.Cells[i] = "";
                    else if (Shifts.IsCode(text) && (shape == null || shape == text) &&
                        (!mostlyRed || text == "OD" || text == "ON")) scan.Cells[i] = text;
                    else if (Shifts.IsCode(shape) && (text.Length == 0 || text == shape)) scan.Cells[i] = shape;
                    else if (!Shifts.IsCode(text) && Shifts.IsLabel(label)) scan.Cells[i] = text == "OSP" ? text : label;
                    else scan.Warnings[i] = text.Length > 0 ? "Kiểm tra mã: " + text : "Không đọc chắc mã ca.";
                }
            }
        }
    }
}
