using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LichThang
{
    public enum HolidayKind { Holiday, DayOff, Workday, Observance }

    public sealed class HolidayDay
    {
        public DateTime Day;
        public string Title;
        public HolidayKind Kind;
    }

    static class Holidays
    {
        public static readonly string[] Labels = { "Nghỉ lễ", "Nghỉ bù / hoán đổi", "Đi làm hoán đổi", "Ngày kỷ niệm" };
        public static bool UsesRedDate(HolidayDay occasion)
        {
            if (occasion == null) return false;
            if (occasion.Kind == HolidayKind.Holiday) return true;
            if (occasion.Kind != HolidayKind.Observance) return false;
            var title = Plain(occasion.Title);
            return (title.Contains("nsrp") && (title.Contains("thanh lap") || title.Contains("foundation"))) ||
                (title.Contains("dau khi") && title.Contains("ngay")) ||
                (title.Contains("oil") && title.Contains("gas") && title.Contains("day"));
        }

        public static string Plain(string text)
        {
            var chars = (text ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray();
            return Regex.Replace(Regex.Replace(new string(chars).Replace('đ', 'd'), @"[^a-z0-9/ ]", ""), @" +", " ");
        }

        public static Color Background(HolidayKind kind)
        {
            if (kind == HolidayKind.DayOff) return Color.FromArgb(211, 237, 191);
            if (kind == HolidayKind.Workday) return Color.FromArgb(205, 231, 244);
            if (kind == HolidayKind.Observance) return Color.FromArgb(233, 226, 246);
            return Color.FromArgb(255, 226, 125);
        }

        public static List<HolidayDay> Apply(IEnumerable<HolidayDay> saved, IEnumerable<HolidayDay> rows, int? replaceYear)
        {
            var next = saved.Where(day => !replaceYear.HasValue || replaceYear.Value != day.Day.Year)
                .ToDictionary(day => day.Day.Date);
            foreach (var row in rows) next[row.Day.Date] = row;
            return next.Values.OrderBy(row => row.Day).ToList();
        }
    }

    sealed class HolidayScanItem
    {
        public int Month, Start, End, EndMonth;
        public string Text;
        public bool Check;
        public HolidayKind Kind;

        public IEnumerable<HolidayDay> Expand(int year)
        {
            if (Month < 1 || Month > 12 || EndMonth < 1 || EndMonth > 12 ||
                Start < 1 || Start > DateTime.DaysInMonth(year, Month) ||
                End < 1 || End > DateTime.DaysInMonth(year, EndMonth)) yield break;
            var first = new DateTime(year, Month, Start);
            var last = new DateTime(year, EndMonth, End);
            if (last < first || (last - first).Days > 62) yield break;
            for (var date = first; date <= last; date = date.AddDays(1))
                yield return new HolidayDay { Day = date, Title = Text, Kind = Kind };
        }
    }

    sealed class HolidayScan
    {
        public int? Year;
        public readonly List<HolidayScanItem> Items = new List<HolidayScanItem>();
    }

    sealed class HolidayScanner
    {
        readonly WinOcr ocr = new WinOcr();
        static readonly Regex YearText = new Regex(@"(?:19|20)[0-9]{2}(?![0-9])");
        static readonly Regex DatePrefix = new Regex(
            @"^\s*(?<d>[0-9]{1,2})\s*(?:[.]?/|[.])\s*(?<m>[^:\s–—-]{1,7})" +
            @"(?:\s*[-–—]\s*(?<end>[0-9]{1,2})\s*(?:[.]?/|[.])\s*(?<endm>[^:\s–—-]{1,7}))?\s*[:;.•]?\s*");
        static readonly string[] Week = { "mon", "tue", "wed", "thu", "fri", "sat", "sun" };

        sealed class Guide
        {
            public float Left, Right, Y;
        }

        public HolidayScan Read(Bitmap source)
        {
            var result = new HolidayScan();
            var tokens = ocr.Read(source, new Rectangle(0, 0, source.Width, source.Height), 2.5);
            var lines = Lines(tokens);
            var guides = FindGuides(lines);
            if (guides.Count < 12)
            {
                var second = ocr.Read(source, new Rectangle(0, 0, source.Width, source.Height), 3.2);
                var otherGuides = FindGuides(Lines(second));
                foreach (var guide in otherGuides.Where(guide => !guides.Any(existing =>
                    Math.Abs(existing.Y - guide.Y) <= 4 && Math.Abs(existing.Left - guide.Left) <= 10)))
                    guides.Add(guide);
                tokens.AddRange(second);
            }
            var top = guides.Any() ? guides.Min(guide => guide.Y) : source.Height * .23f;
            foreach (var word in tokens.Where(word => word.Y < top).OrderByDescending(word => word.Box.Height))
            {
                var match = YearText.Match(word.Text);
                int year;
                if (match.Success && int.TryParse(match.Value, out year) && year >= 1901 && year <= 2099)
                { result.Year = year; break; }
            }

            var left = guides.Where(guide => guide.Right < source.Width * .48).OrderBy(guide => guide.Y).ToArray();
            var right = guides.Where(guide => guide.Left > source.Width * .52).OrderBy(guide => guide.Y).ToArray();
            if (left.Length == 6 && right.Length == 6)
            {
                for (int i = 0; i < 6; i++)
                {
                    float gap = right[i].Left - left[i].Right;
                    if (gap < 70) continue;
                    float split = left[i].Right + gap * .54f;
                    float next = i < 5 ? Math.Min(left[i + 1].Y, right[i + 1].Y) - 5 : source.Height;
                    ReadRegion(source, left[i].Right + 3, split, left[i].Y + 3, next, i + 1, result);
                    ReadRegion(source, split, right[i].Left - 3, right[i].Y + 3, next, i + 7, result);
                }
            }
            if (result.Items.Count == 0) ReadLines(lines, 0, 16, result);
            return result;
        }

        void ReadRegion(Bitmap source, float left, float right, float top, float bottom, int month, HolidayScan result)
        {
            var box = Rectangle.Intersect(new Rectangle(0, 0, source.Width, source.Height),
                Rectangle.FromLTRB((int)left, (int)top, (int)right, (int)bottom));
            if (box.Width <= 0 || box.Height <= 0) return;
            var first = new HolidayScan();
            var words = ocr.Read(source, box, 5.5);
            float wrap = words.Count == 0 ? 17 : Math.Max(17, (float)words.Average(word => word.Box.Height) * 2.6f);
            ReadLines(Lines(words), month, wrap, first);
            if (first.Items.Any(item => item.Check || (item.Kind == HolidayKind.Workday && !item.Text.Contains("/"))))
            {
                var retry = new HolidayScan();
                ReadLines(Lines(ocr.Read(source, box, 5)), month, wrap, retry);
                for (int i = 0; i < first.Items.Count; i++)
                {
                    var prior = first.Items[i];
                    var improved = retry.Items.FirstOrDefault(item => item.Month == prior.Month && item.Start == prior.Start &&
                        item.End == prior.End && item.EndMonth == prior.EndMonth && !item.Check);
                    if (improved != null && (prior.Check || improved.Text.Length > prior.Text.Length))
                        first.Items[i] = improved;
                }
            }
            result.Items.AddRange(first.Items);
        }

        static List<List<OcrToken>> Lines(IEnumerable<OcrToken> words)
        {
            var lines = new List<List<OcrToken>>();
            foreach (var word in words.OrderBy(word => word.Y))
            {
                var current = lines.LastOrDefault();
                if (current == null || word.Y - current[0].Y > Math.Max(2.7f, current[0].Box.Height * .44f))
                    lines.Add(new List<OcrToken> { word });
                else current.Add(word);
            }
            return lines;
        }

        static List<Guide> FindGuides(IEnumerable<List<OcrToken>> lines)
        {
            var guides = new List<Guide>();
            foreach (var line in lines)
            {
                var names = line.Select(word => new {
                    Word = word, Day = Array.IndexOf(Week, word.Text.Trim('.', ',').ToLowerInvariant())
                }).Where(word => word.Day >= 0).OrderBy(word => word.Word.X).ToList();
                foreach (var start in names)
                foreach (var end in names)
                {
                    if (end.Day - start.Day < 3) continue;
                    var pitch = (end.Word.X - start.Word.X) / (end.Day - start.Day);
                    if (pitch < 10 || pitch > 120) continue;
                    float monday = start.Word.X - pitch * start.Day, left = monday - pitch / 2;
                    var matches = names.Where(word => Math.Abs(word.Word.X - monday - pitch * word.Day) < pitch * .19)
                        .Select(word => word.Day).Distinct().Count();
                    if (matches < 5 || guides.Any(guide => Math.Abs(left - guide.Left) <= pitch * .55 &&
                        Math.Abs(start.Word.Y - guide.Y) <= 4)) continue;
                    guides.Add(new Guide { Left = left, Right = monday + pitch * 6.5f, Y = start.Word.Y });
                }
            }
            return guides;
        }

        static int MonthValue(string source)
        {
            int month;
            return int.TryParse(source.TrimEnd('.', ',', ';', '•'), NumberStyles.None, CultureInfo.InvariantCulture, out month)
                && month >= 1 && month <= 12 ? month : 0;
        }

        static void ReadLines(IEnumerable<List<OcrToken>> lines, int defaultMonth, float wrapGap, HolidayScan result)
        {
            HolidayScanItem active = null;
            float y = 0;
            foreach (var line in lines)
            {
                var text = string.Join(" ", line.OrderBy(word => word.X).Select(word => word.Text)).Trim();
                var match = DatePrefix.Match(text);
                int day, endDay;
                if (match.Success && int.TryParse(match.Groups["d"].Value, out day) && day >= 1 && day <= 31)
                {
                    if (active != null) FinalizeItem(active, result);
                    var rawTitle = text.Substring(match.Length).Trim(' ', '-', '.', ':', ';', '•');
                    int month = MonthValue(match.Groups["m"].Value);
                    if (month == 0) month = defaultMonth;
                    int endMonth = MonthValue(match.Groups["endm"].Value);
                    if (endMonth == 0) endMonth = month;
                    if (!int.TryParse(match.Groups["end"].Value, out endDay)) endDay = day;
                    active = new HolidayScanItem { Month = month, EndMonth = endMonth, Start = day, End = endDay, Text = rawTitle,
                        Check = month == 0 || (defaultMonth > 0 && month != defaultMonth) };
                }
                else if (active != null && line[0].Y - y <= wrapGap)
                    active.Text = (active.Text + " " + text).Trim();
                else if (active != null)
                {
                    FinalizeItem(active, result);
                    active = null;
                }
                y = line[0].Y;
            }
            if (active != null) FinalizeItem(active, result);
        }

        static void FinalizeItem(HolidayScanItem item, HolidayScan result)
        {
            if (item.Month == 0 || item.Text.Length == 0) return;
            string text = Holidays.Plain(item.Text);
            var cross = Regex.Match(item.Text, @"(?<!\d)[0-9]{1,2}/[0-9]{1,2}(?!\d)");
            string exchange = cross.Success ? " với " + cross.Value : "";
            item.Kind = HolidayKind.Holiday;
            if (text.Contains("working day") || text.Contains("ngay lam viec") || text.Contains("di lam hoan doi"))
            {
                item.Kind = HolidayKind.Workday;
                item.Text = "Ngày đi làm hoán đổi" + exchange;
            }
            else if (text.Contains("day off") || text.Contains("compensat") || text.Contains("ttsated") ||
                text.Contains("nghi bu") || text.Contains("nghi hoan doi"))
            {
                item.Kind = HolidayKind.DayOff;
                item.Text = text.Contains("excha") || text.Contains("hoan doi") ? "Ngày nghỉ hoán đổi" + exchange :
                    "Ngày nghỉ bù" + (cross.Success ? " cho " + cross.Value : "");
            }
            else if (text.Contains("new") && (text.Contains("vietnamese") || text.Contains("lun") || text.Contains("tet holiday")))
                item.Text = "Tết Nguyên Đán";
            else if (text.StartsWith("new ye") || text.Contains("tet duong lich")) item.Text = "Tết Dương lịch";
            else if (text.Contains("national day") || text.Contains("natjonal day") || text.Contains("quoc khanh")) item.Text = "Quốc khánh Việt Nam";
            else if (text.Contains("hung") && (text.Contains("king") || text.Contains("commemor"))) item.Text = "Giỗ Tổ Hùng Vương";
            else if ((text.StartsWith("vict") || text.StartsWith("vxt")) && text.Contains("day")) item.Text = "Ngày Chiến thắng";
            else if ((text.StartsWith("inter") || text.StartsWith("intem")) && text.Contains("day")) item.Text = "Ngày Quốc tế Lao động";
            else if (text.Contains("nsrp") && text.Contains("foundation"))
            { item.Kind = HolidayKind.Observance; item.Text = "Ngày thành lập NSRP"; }
            else if (text.Contains("culture day") || text.Contains("cutture day")) item.Text = "Ngày Văn hóa Việt Nam";
            else if (text.Contains("gas") && (text.Contains("industry") || text.Contains("hdustry")))
            { item.Kind = HolidayKind.Observance; item.Text = "Ngày truyền thống ngành Dầu khí Việt Nam"; }
            else item.Check = true;
            result.Items.Add(item);
        }
    }
}
