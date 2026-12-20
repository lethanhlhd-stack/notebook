using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LichThang
{
    sealed class HolidayView : UserControl
    {
        readonly Label detail = Theme.Label("", 9, FontStyle.Bold);
        readonly NumericUpDown year = new NumericUpDown { Minimum = 1901, Maximum = 2099, Width = 83, AccessibleName = "Năm lịch nghỉ lễ" };
        readonly ComboBox layoutChoice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 82, AccessibleName = "Số cột lịch nghỉ lễ", Margin = new Padding(3, 5, 10, 0) };
        readonly Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0) };
        readonly TableLayoutPanel calendar = new TableLayoutPanel { Dock = DockStyle.Top, Margin = new Padding(0) };
        readonly HolidayMonth[] months = new HolidayMonth[12];
        readonly Store<int> layoutStore;
        DateTime active;
        bool updating;
        public int Year { get { return (int)year.Value; } }
        public event Action<DateTime> DateChosen;

        public HolidayView(int initialYear, Action<bool> open, Store<int> layoutStore)
        {
            this.layoutStore = layoutStore;
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            year.Value = initialYear;
            var frame = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var period = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var yearLabel = Theme.Label("Năm", 10, FontStyle.Bold);
            yearLabel.Margin = new Padding(3, 8, 3, 0);
            year.Margin = new Padding(3, 5, 8, 0);
            var layoutLabel = Theme.Label("Bố cục", 9, FontStyle.Bold);
            layoutLabel.Margin = new Padding(6, 8, 3, 0);
            layoutChoice.Items.AddRange(new object[] { "2 cột", "3 cột" });
            layoutChoice.SelectedIndex = LoadColumns() - 2;
            period.Controls.AddRange(new Control[] { yearLabel, year, layoutLabel, layoutChoice });
            bar.Controls.Add(period, 0, 0);
            detail.AutoSize = false;
            detail.Dock = DockStyle.Fill;
            detail.TextAlign = ContentAlignment.MiddleLeft;
            detail.AutoEllipsis = true;
            bar.Controls.Add(detail, 1, 0);
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var paste = Theme.Button("Dán ảnh lịch", true);
            var edit = Theme.Button("Sửa lịch năm…");
            paste.Click += delegate { open(true); };
            edit.Click += delegate { open(false); };
            actions.Controls.AddRange(new Control[] { paste, edit });
            bar.Controls.Add(actions, 2, 0);
            frame.Controls.Add(bar, 0, 0);

            for (int month = 1; month <= 12; month++)
            {
                var control = new HolidayMonth(month);
                control.Picked += delegate(DateTime day) { if (DateChosen != null) DateChosen(day); };
                months[month - 1] = control;
            }
            ArrangeMonths(layoutChoice.SelectedIndex + 2);
            scroll.Controls.Add(calendar);
            frame.Controls.Add(scroll, 0, 1);
            Controls.Add(frame);
            layoutChoice.SelectedIndexChanged += delegate {
                int columns = layoutChoice.SelectedIndex + 2;
                ArrangeMonths(columns);
                if (layoutStore != null)
                {
                    try { layoutStore.Save(new List<int> { columns }); }
                    catch (System.IO.IOException) {}
                    catch (UnauthorizedAccessException) {}
                }
            };
            year.ValueChanged += delegate {
                if (updating) return;
                var date = active == DateTime.MinValue ? new DateTime(Year, 1, 1) :
                    new DateTime(Year, active.Month, Math.Min(active.Day, DateTime.DaysInMonth(Year, active.Month)));
                if (DateChosen != null) DateChosen(date);
            };
        }

        int LoadColumns()
        {
            if (layoutStore == null) return 2;
            try { return layoutStore.Load().FirstOrDefault() == 3 ? 3 : 2; }
            catch (InvalidOperationException) { return 2; }
            catch (System.IO.IOException) { return 2; }
            catch (UnauthorizedAccessException) { return 2; }
        }

        void ArrangeMonths(int columns)
        {
            int rows = months.Length / columns;
            bool compact = columns == 3;
            int height = compact ? 136 : 154;
            calendar.SuspendLayout();
            calendar.Controls.Clear();
            calendar.RowStyles.Clear();
            calendar.ColumnStyles.Clear();
            calendar.ColumnCount = columns;
            calendar.RowCount = rows;
            calendar.Height = rows * height;
            for (int col = 0; col < columns; col++)
                calendar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int row = 0; row < rows; row++)
                calendar.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            for (int i = 0; i < months.Length; i++)
            {
                int col = i / rows;
                months[i].SetCompact(compact);
                months[i].Margin = new Padding(0, 0, col == columns - 1 ? 3 : 7, 6);
                calendar.Controls.Add(months[i], col, i % rows);
            }
            calendar.ResumeLayout(true);
            scroll.AutoScrollPosition = Point.Empty;
        }

#if TESTING
        internal bool VerifyLayouts()
        {
            layoutChoice.SelectedIndex = 0;
            if (calendar.ColumnCount != 2 || calendar.RowCount != 6 ||
                calendar.GetControlFromPosition(1, 0) != months[6]) return false;
            string selectedDetail = detail.Text;
            layoutChoice.SelectedIndex = 1;
            if (calendar.ColumnCount != 3 || calendar.RowCount != 4 || calendar.Controls.Count != 12 ||
                calendar.GetControlFromPosition(1, 0) != months[4] ||
                calendar.GetControlFromPosition(2, 3) != months[11] ||
                !months[7].AccessibleDescription.Contains("22/08") ||
                detail.Text != selectedDetail || Year != 2026) return false;
            using (var reopened = new HolidayView(2026, _ => {}, layoutStore))
                return reopened.calendar.ColumnCount == 3 && reopened.calendar.RowCount == 4;
        }
#endif

        public void RefreshCalendar(DateTime selected, List<HolidayDay> all)
        {
            active = selected;
            updating = true;
            year.Value = selected.Year;
            updating = false;
            var byMonth = all.Where(day => day.Day.Year == Year).ToLookup(day => day.Day.Month);
            foreach (var month in months) month.UpdateMonth(Year, selected, byMonth[month.Month].OrderBy(day => day.Day).ToList());
            var current = byMonth[selected.Month].FirstOrDefault(day => day.Day.Date == selected.Date);
            detail.Text = current == null ? selected.ToString("dd/MM/yyyy") :
                selected.ToString("dd/MM/yyyy") + " · " + current.Title;
            detail.AccessibleDescription = detail.Text;
        }
    }

    sealed class HolidayMonth : Control
    {
        static readonly Font Heading = new Font("Segoe UI", 10, FontStyle.Bold);
        static readonly Font Number = new Font("Segoe UI", 8.5f);
        static readonly Font Note = new Font("Segoe UI", 8.5f);
        static readonly string[] Week = { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };
        bool compact;
        int GridY { get { return compact ? 37 : 40; } }
        int RowHeight { get { return compact ? 14 : 16; } }
        DateTime selected;
        int year = 2026;
        Dictionary<int, HolidayDay> dates = new Dictionary<int, HolidayDay>();
        public readonly int Month;
        public event Action<DateTime> Picked;
        int ColumnWidth { get { return Math.Max(15, Math.Min(28, (Width - 20) / 14)); } }
        int Offset { get { return ((int)new DateTime(year, Month, 1).DayOfWeek + 6) % 7; } }

        public HolidayMonth(int month)
        {
            Month = month;
            Dock = DockStyle.Fill;
            BackColor = Color.White;
            DoubleBuffered = true;
            AccessibleName = "Tháng " + month;
        }

        public void SetCompact(bool value)
        {
            compact = value;
            Invalidate();
        }

        public void UpdateMonth(int displayYear, DateTime active, IEnumerable<HolidayDay> entries)
        {
            year = displayYear;
            selected = active;
            dates = entries.ToDictionary(day => day.Day.Day);
            AccessibleDescription = string.Join("; ", dates.Values.OrderBy(day => day.Day)
                .Select(day => day.Day.ToString("dd/MM") + " " + day.Title));
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || e.X < 7 || e.X >= 7 + 7 * ColumnWidth || e.Y < GridY || e.Y >= GridY + 6 * RowHeight)
                return;
            int day = (e.X - 7) / ColumnWidth + 7 * ((e.Y - GridY) / RowHeight) - Offset + 1;
            if (day >= 1 && day <= DateTime.DaysInMonth(year, Month) && Picked != null)
                Picked(new DateTime(year, Month, day));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var border = new Pen(Theme.Line))
            using (var selectedBorder = new Pen(Theme.Green, 2))
            using (var band = new SolidBrush(Theme.Pale))
            {
                e.Graphics.FillRectangle(band, 0, 0, Width, 24);
                TextRenderer.DrawText(e.Graphics, "Tháng " + Month, Heading, new Point(8, 4), Theme.Green);
                e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
                for (int i = 0; i < Week.Length; i++)
                    Center(e.Graphics, Week[i], new Rectangle(7 + i * ColumnWidth, 24, ColumnWidth, GridY - 25), Theme.Muted);
                int count = DateTime.DaysInMonth(year, Month);
                for (int i = 0; i < 42; i++)
                {
                    int day = i - Offset + 1;
                    var box = new Rectangle(7 + i % 7 * ColumnWidth, GridY + i / 7 * RowHeight, ColumnWidth, RowHeight);
                    HolidayDay mark;
                    if (dates.TryGetValue(day, out mark))
                        using (var brush = new SolidBrush(Holidays.Background(mark.Kind))) e.Graphics.FillRectangle(brush, box);
                    e.Graphics.DrawRectangle(border, box);
                    if (day < 1 || day > count) continue;
                    if (selected.Year == year && selected.Month == Month && selected.Day == day)
                        e.Graphics.DrawRectangle(selectedBorder, Rectangle.Inflate(box, -1, -1));
                    Center(e.Graphics, day.ToString(), box, Holidays.UsesRedDate(mark) ? Theme.Red : Theme.Ink);
                }
                DrawNotes(e.Graphics);
            }
        }

        void DrawNotes(Graphics graphics)
        {
            var records = dates.Values.OrderBy(day => day.Day).ToArray();
            int x = 17 + 7 * ColumnWidth, y = 30, width = Width - x - 6;
            if (width <= 20) return;
            for (int i = 0; i < records.Length;)
            {
                var first = records[i];
                int end = i;
                while (end + 1 < records.Length && records[end + 1].Title == first.Title &&
                    records[end + 1].Kind == first.Kind && records[end + 1].Day == records[end].Day.AddDays(1)) end++;
                string days = first.Day.Day.ToString("00") + (end == i ? "" : "–" + records[end].Day.Day.ToString("00"));
                string text = days + "/" + Month.ToString("00") + "  " + first.Title;
                var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
                int height = TextRenderer.MeasureText(graphics, text, Note, new Size(width - 12, 400), flags).Height;
                if (y + height > Height - 5)
                {
                    TextRenderer.DrawText(graphics, "…", Note, new Point(x, Math.Min(y, Height - 17)), Theme.Muted);
                    return;
                }
                using (var brush = new SolidBrush(Holidays.Background(first.Kind))) graphics.FillRectangle(brush, x, y + 4, 7, 7);
                TextRenderer.DrawText(graphics, text, Note, new Rectangle(x + 12, y, width - 12, height), Theme.Ink, flags);
                y += height + 4;
                i = end + 1;
            }
        }

        static void Center(Graphics graphics, string text, Rectangle box, Color color)
        {
            TextRenderer.DrawText(graphics, text, Number, box, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
