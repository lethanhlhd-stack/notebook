using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Serialization;

[assembly: AssemblyTitle("Notebook Portable")]
[assembly: AssemblyDescription("Lịch, kế hoạch và ghi chú cá nhân cho Windows")]
[assembly: AssemblyProduct("Notebook")]
[assembly: AssemblyFileVersion("1.0.15.0")]

namespace LichThang
{
    public class Entry
    {
        public const int MaximumContentLength = 4000, DefaultMinuteOfDay = 9 * 60, DefaultReminder = 15;
        public string Id = Guid.NewGuid().ToString("N");
        public string Title = "";
        public string Body = "";
        public bool IsEvent;
        public DateTime Day;
        public int MinuteOfDay = DefaultMinuteOfDay;
        public int Reminder = -1;
        public bool Fired;
        public DateTimeOffset Time
        {
            get { return new DateTimeOffset(DateTime.SpecifyKind(Day.AddMinutes(MinuteOfDay), DateTimeKind.Unspecified), TimeSpan.FromHours(7)); }
        }
        public string Clock { get { return Day.AddMinutes(MinuteOfDay).ToString("HH:mm"); } }
        public string Content { get { return string.IsNullOrWhiteSpace(Body) ? Title ?? "" : Body; } }
        public string ContentLine { get { return string.Join(" ", Content.Split(new[] { '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim())); } }
    }

    sealed class Store<T>
    {
        readonly string path;
        static readonly XmlSerializer Serializer = new XmlSerializer(typeof(List<T>));
        public Store(string path) { this.path = path; }

        public List<T> Load()
        {
            if (!File.Exists(path)) return new List<T>();
            using (var stream = File.OpenRead(path)) return (List<T>)Serializer.Deserialize(stream);
        }

        public void Save(List<T> items)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temporary = path + ".tmp";
            using (var stream = File.Create(temporary)) Serializer.Serialize(stream, items);
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path);
        }
    }

    struct Lunar
    {
        public int Day, Month, Year;
        public bool Leap;
        public string Short { get { return Day + "/" + Month + (Leap ? " nhuận" : ""); } }
    }

    static class VietnameseCalendar
    {
        // Astronomical rules and approximations by Hồ Ngọc Đức.
        // https://honguyenviet.com/amlich/calrules.html
        const double Rad = Math.PI / 180, Period = 29.530588853, Epoch = 2415021.076998695;
        static readonly DateTime UnixDay = new DateTime(1970, 1, 1);
        static readonly string[] Stems = { "Giáp", "Ất", "Bính", "Đinh", "Mậu", "Kỷ", "Canh", "Tân", "Nhâm", "Quý" };
        static readonly string[] Branches = { "Tý", "Sửu", "Dần", "Mão", "Thìn", "Tỵ", "Ngọ", "Mùi", "Thân", "Dậu", "Tuất", "Hợi" };
        static readonly Dictionary<int, int> Moons = new Dictionary<int, int>();
        static readonly Dictionary<int, int> Anchors = new Dictionary<int, int>();
        static int Floor(double value) { return (int)Math.Floor(value); }
        static double Sin(double degrees) { return Math.Sin(degrees * Rad); }
        static int Julian(DateTime date) { return (date.Date - UnixDay).Days + 2440588; }

        static string Cycle(int stem, int branch) { return Stems[stem % 10] + " " + Branches[branch % 12]; }
        public static string DayCycle(DateTime date) { return Cycle(Julian(date) + 9, Julian(date) + 1); }
        public static string MonthCycle(Lunar date) { return Cycle(date.Year * 12 + date.Month + 3, date.Month + 1); }
        public static string YearCycle(int year) { return Cycle(year + 6, year + 8); }

        static int NewMoon(int k)
        {
            int cached;
            if (Moons.TryGetValue(k, out cached)) return cached;
            double t = k / 1236.85, t2 = t * t, t3 = t2 * t;
            double mean = 2415020.75933 + 29.53058868 * k + .0001178 * t2 - .000000155 * t3
                + .00033 * Sin(166.56 + 132.87 * t - .009173 * t2);
            double m = 359.2242 + 29.10535608 * k - .0000333 * t2 - .00000347 * t3;
            double mp = 306.0253 + 385.81691806 * k + .0107306 * t2 + .00001236 * t3;
            double f = 21.2964 + 390.67050646 * k - .0016528 * t2 - .00000239 * t3;
            double correction = (.1734 - .000393 * t) * Sin(m) + .0021 * Sin(2 * m)
                - .4068 * Sin(mp) + .0161 * Sin(2 * mp) - .0004 * Sin(3 * mp)
                + .0104 * Sin(2 * f) - .0051 * Sin(m + mp) - .0074 * Sin(m - mp)
                + .0004 * Sin(2 * f + m) - .0004 * Sin(2 * f - m) - .0006 * Sin(2 * f + mp)
                + .0010 * Sin(2 * f - mp) + .0005 * Sin(2 * mp + m);
            double delta = t < -11
                ? .001 + .000839 * t + .0002261 * t2 - .00000845 * t3 - .000000081 * t * t3
                : -.000278 + .000265 * t + .000262 * t2;
            return Moons[k] = Floor(mean + correction - delta + .5 + 7.0 / 24);
        }

        static int Sector(int julian)
        {
            double t = (julian - 2451545.5 - 7.0 / 24) / 36525, t2 = t * t;
            double m = 357.52910 + 35999.05030 * t - .0001559 * t2 - .00000048 * t * t2;
            double longitude = 280.46645 + 36000.76983 * t + .0003032 * t2
                + (1.914600 - .004817 * t - .000014 * t2) * Sin(m)
                + (.019993 - .000101 * t) * Sin(2 * m) + .000290 * Sin(3 * m);
            return Floor((longitude % 360 + 360) % 360 / 30);
        }

        static int MoonIndex(int julian)
        {
            int k = Floor((julian - Epoch) / Period);
            while (NewMoon(k) > julian) k--;
            while (NewMoon(k + 1) <= julian) k++;
            return k;
        }

        static int Month11(int year)
        {
            int start;
            if (Anchors.TryGetValue(year, out start)) return start;
            int k = MoonIndex(Julian(new DateTime(year, 12, 31)));
            start = NewMoon(k);
            return Anchors[year] = Sector(start) >= 9 ? NewMoon(k - 1) : start;
        }

        static int LeapOffset(int anchor)
        {
            int k = Floor(.5 + (anchor - Epoch) / Period);
            for (int i = 1; i < 13; i++)
                if (Sector(NewMoon(k + i)) == Sector(NewMoon(k + i + 1))) return i;
            return 13;
        }

        public static Lunar Convert(DateTime date)
        {
            int julian = Julian(date), start = NewMoon(MoonIndex(julian)), year = date.Year;
            int a = Month11(year), b = a;
            if (a >= start) a = Month11(year - 1);
            else { b = Month11(year + 1); year++; }
            int gap = (start - a) / 29, month = gap + 11;
            bool leap = false;
            if (b - a > 365)
            {
                int offset = LeapOffset(a);
                if (gap >= offset) { month--; leap = gap == offset; }
            }
            if (month > 12) month -= 12;
            if (month >= 11 && gap < 4) year--;
            return new Lunar { Day = julian - start + 1, Month = month, Year = year, Leap = leap };
        }
    }

    static class Theme
    {
        public static readonly Color Green = Color.FromArgb(23, 75, 61);
        public static readonly Color Pale = Color.FromArgb(230, 242, 235);
        public static readonly Color Background = Color.FromArgb(245, 248, 245);
        public static readonly Color Line = Color.FromArgb(218, 228, 220);
        public static readonly Color Ink = Color.FromArgb(27, 48, 41);
        public static readonly Color Muted = Color.FromArgb(76, 99, 87);
        public static readonly Color Amber = Color.FromArgb(141, 84, 32);
        public static readonly Color Red = Color.FromArgb(174, 56, 49);
        public static readonly Color Today = Color.FromArgb(37, 112, 76);

        public static Button Button(string text, bool primary = false)
        {
            var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(45, 30),
                Padding = new Padding(7, 0, 7, 0), FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Green : Color.White, ForeColor = primary ? Color.White : Ink };
            button.FlatAppearance.BorderColor = primary ? Green : Line;
            return button;
        }

        public static Button MainTab(string text)
        {
            var tab = Button(text);
            tab.Font = new Font("Segoe UI", 12, FontStyle.Bold);
            tab.MinimumSize = new Size(112, 42);
            tab.Padding = new Padding(14, 0, 14, 0);
            tab.Margin = new Padding(3, 2, 8, 3);
            return tab;
        }

        public static void SetNavigationState(Button button, bool active, bool primary = false)
        {
            button.BackColor = active ? (primary ? Green : Pale) : (primary ? Pale : Color.White);
            button.ForeColor = active && primary ? Color.White : active ? Green : Ink;
            button.FlatAppearance.BorderColor = active && primary ? Green : Line;
        }

        public static Label Label(string text, float size, FontStyle style = FontStyle.Regular)
        {
            return new Label { Text = text, Font = new Font("Segoe UI", size, style), ForeColor = Ink, AutoSize = true };
        }
    }

    sealed class DayTile : Button
    {
        static readonly Font SolarFont = new Font("Segoe UI", 13, FontStyle.Bold);
        static readonly Font SmallFont = new Font("Segoe UI", 8.5f);
        public DateTime Day { get; set; }
        public Lunar Lunar { get; set; }
        public bool OtherMonth, Today, Selected, ShiftCalendar;
        public int EventCount;
        public string ShiftCode;
        public HolidayDay Occasion;
        bool IsHoliday { get { return Occasion != null && Occasion.Kind == HolidayKind.Holiday; } }
        bool RedDate { get { return Holidays.UsesRedDate(Occasion); } }
        bool DarkToday { get { return Today && !ShiftCalendar && !RedDate; } }
        internal Color DateColor { get { return RedDate ? Theme.Red : DarkToday ? Color.White : OtherMonth ? Theme.Muted : Theme.Ink; } }

        public DayTile()
        {
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            FlatStyle = FlatStyle.Flat;
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var background = ShiftCalendar ? Shifts.Background(ShiftCode) :
                DarkToday ? Theme.Today : IsHoliday ? Color.FromArgb(255, 248, 225) :
                Selected ? Theme.Pale : OtherMonth ? Theme.Background : Color.White;
            if (ClientRectangle.Contains(PointToClient(Cursor.Position)) && Enabled && !Selected && !Today && ShiftCode == null)
                background = IsHoliday ? Color.FromArgb(255, 241, 199) : Color.FromArgb(239, 246, 240);
            e.Graphics.Clear(background);
            using (var border = new Pen(Selected ? Theme.Green : Today && !DarkToday ? Theme.Today : Theme.Line,
                Selected || Today && !DarkToday ? 2 : 1))
                e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Day.Day.ToString(), SolarFont, new Point(7, 5), DateColor);
            var moon = Lunar.Day == 1 ? "1/" + Lunar.Month + (Lunar.Leap ? "*" : "") : Lunar.Day.ToString();
            var moonColor = RedDate || DarkToday || OtherMonth ? DateColor :
                Lunar.Day == 1 || Lunar.Day == 15 ? Theme.Amber : Theme.Ink;
            var moonSize = TextRenderer.MeasureText(e.Graphics, moon, SmallFont);
            TextRenderer.DrawText(e.Graphics, moon, SmallFont,
                new Point(Width - moonSize.Width - 5, Height - moonSize.Height - 5), moonColor);
            if (EventCount > 0)
            {
                using (var brush = new SolidBrush(DarkToday ? Color.White : Theme.Green))
                    e.Graphics.FillEllipse(brush, 10, Height - 11, 7, 7);
            }
            if (ShiftCode != null)
                TextRenderer.DrawText(e.Graphics, ShiftCode, SolarFont, new Rectangle(7, 25, Width - 14, Math.Max(1, Height - 37)),
                    Shifts.Foreground(ShiftCode), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    }

    sealed class EntryEditor : Form
    {
        readonly TextBox body = new TextBox();
        readonly DateTimePicker date = MainWindow.Picker();
        readonly DateTimePicker time = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true };
        readonly ComboBox reminder = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        static readonly int[] Minutes = { -1, 0, 5, 15, 30, 60, 1440 };
        public Entry Result;
        public bool Delete;
        public event EventHandler BatchRequested;

        public EntryEditor(DateTime initial, Entry existing)
        {
            Text = existing == null ? "Thêm sự kiện" : "Sửa sự kiện";
            Font = new Font("Segoe UI", 10);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(440, 320);
            BackColor = Color.White;

            var stack = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16),
                ColumnCount = 2, RowCount = 5 };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(stack);
            date.Value = existing == null ? initial : existing.Day;
            body.Multiline = true;
            body.ScrollBars = ScrollBars.Vertical;
            body.MaxLength = Entry.MaximumContentLength;
            body.Text = existing == null ? "" : existing.Content;
            reminder.Items.AddRange(new object[] { "Không nhắc", "Đúng giờ", "5 phút trước", "15 phút trước",
                "30 phút trước", "1 giờ trước", "1 ngày trước" });
            reminder.SelectedIndex = Math.Max(0, Array.IndexOf(Minutes, existing == null ? Entry.DefaultReminder : existing.Reminder));
            time.Value = DateTime.Today.AddMinutes(existing == null ? Entry.DefaultMinuteOfDay : existing.MinuteOfDay);

            AddField(stack, "Ngày dương lịch", date, 0);
            AddField(stack, "Giờ Việt Nam", time, 1);
            AddField(stack, "Nhắc trước", reminder, 2);
            AddField(stack, "Nội dung", body, 3, true);
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            stack.Controls.Add(actions, 0, 4);
            stack.SetColumnSpan(actions, 2);
            var save = Theme.Button("Lưu", true);
            var cancel = Theme.Button("Hủy");
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.Add(save);
            actions.Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;
            if (existing != null)
            {
                var remove = Theme.Button("Xóa");
                actions.Controls.Add(remove);
                remove.Click += delegate {
                    if (MessageBox.Show(this, "Xóa mục này?", Text, MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    Delete = true;
                    DialogResult = DialogResult.OK;
                };
            }
            else
            {
                var batch = Theme.Button("Dán danh sách…");
                actions.Controls.Add(batch);
                batch.Click += delegate { if (BatchRequested != null) BatchRequested(this, EventArgs.Empty); };
            }
            save.Click += delegate {
                if (string.IsNullOrWhiteSpace(body.Text))
                {
                    MessageBox.Show(this, "Hãy nhập nội dung sự kiện.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    body.Focus();
                    return;
                }
                Result = new Entry {
                    Body = body.Text.Trim(), IsEvent = true, Day = date.Value.Date,
                    MinuteOfDay = time.Value.Hour * 60 + time.Value.Minute,
                    Reminder = Minutes[reminder.SelectedIndex]
                };
                if (existing != null)
                {
                    Result.Id = existing.Id;
                    Result.Fired = existing.Fired && existing.Day == Result.Day &&
                        existing.MinuteOfDay == Result.MinuteOfDay && existing.Reminder == Result.Reminder;
                }
                DialogResult = DialogResult.OK;
            };
        }

        static void AddField(TableLayoutPanel panel, string caption, Control control, int row, bool stretch = false)
        {
            panel.RowStyles.Add(stretch ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, 37));
            var label = Theme.Label(caption, 9);
            label.Margin = new Padding(0, 7, 0, 0);
            control.Dock = DockStyle.Fill;
            control.AccessibleName = caption;
            panel.Controls.Add(label, 0, row);
            panel.Controls.Add(control, 1, row);
        }
    }

    sealed class MainWindow : Form
    {
        enum ViewMode { Month, Day, Work, Holiday }
        static readonly DateTime Earliest = new DateTime(1901, 1, 1), Latest = new DateTime(2099, 12, 31);
        static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
        static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);
        static DateTime Today { get { return DateTimeOffset.UtcNow.ToOffset(Vietnam).Date; } }
        readonly Store<Entry> store;
        readonly Store<ShiftDay> shiftStore;
        readonly Store<HolidayDay> holidayStore;
        List<Entry> items;
        List<ShiftDay> shifts;
        List<HolidayDay> holidays;
        DateTime selected, lastToday;
        readonly DayTile[] tiles = new DayTile[42];
        readonly TableLayoutPanel calendarGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 7,
            BackColor = Color.White, Margin = new Padding(0) };
        int displayedWeeks = 6;
        readonly ComboBox monthChoice = PeriodChoice("Chọn tháng");
        readonly ComboBox yearChoice = PeriodChoice("Chọn năm");
        readonly Label month = Theme.Label("", 24, FontStyle.Bold);
        readonly Label date = Theme.Label("", 25, FontStyle.Bold);
        readonly Label weekday = Theme.Label("", 10, FontStyle.Bold);
        readonly Label lunar = Theme.Label("", 11);
        readonly Label monthOccasion = Theme.Label("", 10, FontStyle.Bold);
        readonly Label dayOccasion = CenterLabel("", 11, FontStyle.Bold);
        readonly RowStyle occasionRow = new RowStyle(SizeType.Absolute, 0);
        readonly ToolTip occasionTip = new ToolTip { InitialDelay = 280, ReshowDelay = 100, AutoPopDelay = 15000 };
        readonly Label reminderStatus = Theme.Label("", 10, FontStyle.Bold);
        readonly LinkLabel legendLink = new LinkLabel { Text = "Chú thích ▾", AccessibleName = "Chú thích",
            AutoSize = true, Anchor = AnchorStyles.Right, LinkColor = Theme.Green, ActiveLinkColor = Theme.Today,
            LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(8, 2, 0, 0) };
        readonly ToolTip legendTip = new ToolTip { InitialDelay = 180, ReshowDelay = 100, AutoPopDelay = 20000 };
        readonly ListBox eventList = new ListBox();
        readonly Panel eventFrame = new Panel { Dock = DockStyle.Fill, BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle };
        readonly Button today = Theme.Button("Hôm nay");
        readonly Button calendarTab = Theme.MainTab("Lịch"), planTab = Theme.MainTab("Kế hoạch"), notebookTab = Theme.MainTab("Ghi chú");
        readonly Button showDay = Theme.Button("Ngày"), showMonth = Theme.Button("Tháng"), showWork = Theme.Button("Lịch làm việc");
        readonly Button showHoliday = Theme.Button("Lịch nghỉ lễ");
        readonly Button previousDay = Theme.Button("‹"), nextDay = Theme.Button("›");
        readonly Label solarWeekday = CenterLabel("", 15, FontStyle.Bold);
        readonly Label solarNumber = CenterLabel("", 62, FontStyle.Bold);
        readonly Label solarMonth = CenterLabel("", 12, FontStyle.Bold);
        readonly Label lunarNumber = CenterLabel("", 62, FontStyle.Bold);
        readonly Label lunarMonth = CenterLabel("", 12, FontStyle.Bold);
        readonly Label lunarCycles = CenterLabel("", 10);
        readonly Panel monthEvents = CreateAgendaHost(), dayEvents = CreateAgendaHost();
        readonly Control monthView, dayView, workView, eventsPanel, grid;
        readonly HolidayView holidayView;
        readonly Control calendarPage;
        readonly PlanView planPage;
        readonly NotebookView notebookPage;
        Control activePage;
        bool planOpened;
        readonly Panel monthGrid = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0) };
        readonly Panel workGrid = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
        readonly Label workDate = Theme.Label("", 10, FontStyle.Bold);
        readonly Label workOccasion = Theme.Label("", 10, FontStyle.Bold);
        readonly NotifyIcon tray;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        bool updating, resourcesDisposed;
        ViewMode mode;
        bool showingDay { get { return mode == ViewMode.Day; } }
        DateTime alertDay;

        public MainWindow(Store<Entry> store, List<Entry> items, Store<ShiftDay> shiftStore, List<ShiftDay> shifts,
            Store<HolidayDay> holidayStore, List<HolidayDay> holidays, string dataFolder,
            bool showTray = true, Store<int> holidayLayout = null)
        {
            this.store = store;
            this.items = items;
            this.shiftStore = shiftStore;
            this.shifts = shifts;
            this.holidayStore = holidayStore;
            this.holidays = holidays;
            selected = lastToday = Today;
            Text = Program.AppName;
            using (var image = typeof(MainWindow).Assembly.GetManifestResourceStream("Notebook.ico"))
                Icon = new Icon(image);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            BackColor = Theme.Background;
            MinimumSize = new Size(830, 630);
            ClientSize = new Size(1080, 740);
            AutoScaleMode = AutoScaleMode.Dpi;

            var frame = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 12),
                ColumnCount = 1, RowCount = 3 };
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
            Controls.Add(frame);
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0),
                ColumnCount = 2, RowCount = 1 };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            legendLink.AutoSize = false;
            legendLink.Dock = DockStyle.Fill;
            legendLink.TextAlign = ContentAlignment.MiddleRight;
            legendLink.Padding = new Padding(0, 0, 6, 0);
            var mainModes = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            mainModes.Controls.AddRange(new Control[] { calendarTab, planTab, notebookTab });
            header.Controls.Add(mainModes, 0, 0);
            header.Controls.Add(legendLink, 1, 0);
            frame.Controls.Add(header, 0, 0);
            var calendarLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0) };
            calendarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 41));
            calendarLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
            calendarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var dailyModes = OrganizerUi.Toolbar();
            dailyModes.Controls.AddRange(new Control[] { showDay, showMonth, today });
            toolbar.Controls.Add(dailyModes, 0, 0);
            month.Margin = new Padding(0, 4, 0, 0);
            calendarLayout.Controls.Add(month, 0, 1);
            var controls = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 5, 0, 0) };
            controls.Controls.AddRange(new Control[] { showWork, showHoliday });
            toolbar.Controls.Add(controls, 1, 0);
            calendarLayout.Controls.Add(toolbar, 0, 0);
            var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 305));
            grid = CreateGrid();
            content.Controls.Add(monthGrid, 0, 0);
            content.Controls.Add(CreateSidebar(), 1, 0);
            monthView = content;
            dayView = CreateDayView();
            workView = CreateWorkView();
            holidayView = new HolidayView(selected.Year, EditHolidays, holidayLayout);
            holidayView.DateChosen += SelectDate;
            var views = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            views.Controls.Add(monthView);
            views.Controls.Add(dayView);
            views.Controls.Add(workView);
            views.Controls.Add(holidayView);
            calendarLayout.Controls.Add(views, 0, 2);
            calendarPage = calendarLayout;
            planPage = new PlanView(new Store<PlanTask>(Path.Combine(dataFolder, "plans.xml")), selected);
            notebookPage = new NotebookView(new Store<NotebookEntry>(Path.Combine(dataFolder, "notebook.xml")));
            var pages = new SectionFrame { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0),
                Padding = new Padding(8) };
            pages.Controls.AddRange(new[] { calendarPage, planPage, notebookPage });
            frame.Controls.Add(pages, 0, 1);
            calendarTab.Click += delegate { ShowPage(calendarPage); };
            planTab.Click += delegate { ShowPage(planPage); };
            notebookTab.Click += delegate { ShowPage(notebookPage); };
            ShowPage(calendarPage);
            reminderStatus.ForeColor = Theme.Amber;
            reminderStatus.AutoEllipsis = true;
            reminderStatus.AutoSize = false;
            reminderStatus.Dock = DockStyle.Fill;
            frame.Controls.Add(reminderStatus, 0, 2);
            legendLink.LinkClicked += delegate {
                legendTip.Show(legendTip.GetToolTip(legendLink), legendLink, 0, legendLink.Height, 12000);
            };
            legendLink.Leave += delegate { legendTip.Hide(legendLink); };

            eventsPanel = CreateAgenda();
            SetView(ViewMode.Month);

            today.Click += delegate { SelectDate(Today); };
            showDay.Click += delegate { SetView(ViewMode.Day); };
            showMonth.Click += delegate { SetView(ViewMode.Month); };
            showWork.Click += delegate { SetView(ViewMode.Work); };
            showHoliday.Click += delegate { SetView(ViewMode.Holiday); };
            previousDay.Click += delegate { if (selected > Earliest) SelectDate(selected.AddDays(-1)); };
            nextDay.Click += delegate { if (selected < Latest) SelectDate(selected.AddDays(1)); };
            monthChoice.SelectedIndexChanged += delegate { SelectPeriod(); };
            yearChoice.SelectedIndexChanged += delegate { SelectPeriod(); };

            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Mở " + Program.AppName, null, delegate { RestoreWindow(); });
            trayMenu.Items.Add("Thoát", null, delegate { Close(); });
            tray = new NotifyIcon { Icon = Icon, Text = Program.AppName, ContextMenuStrip = trayMenu, Visible = showTray };
            tray.DoubleClick += delegate { RestoreWindow(); };
            tray.BalloonTipClicked += delegate {
                RestoreWindow();
                if (alertDay != DateTime.MinValue && ShowPage(calendarPage)) { SetView(ViewMode.Day); SelectDate(alertDay); }
            };
            timer.Interval = 10000;
            timer.Tick += delegate { CheckReminders(); };
            if (showTray)
            {
                timer.Start();
                Shown += delegate { CheckReminders(); };
            }
        }

        bool ShowPage(Control page)
        {
            if (page == activePage) return true;
            if (activePage == notebookPage && !notebookPage.SaveDraft()) return false;
            if (page == planPage && !planOpened)
            {
                planPage.SetDate(selected);
                planOpened = true;
            }
            activePage = page;
            calendarPage.Visible = page == calendarPage;
            planPage.Visible = page == planPage;
            notebookPage.Visible = page == notebookPage;
            page.BringToFront();
            legendLink.Visible = page == calendarPage;
            Theme.SetNavigationState(calendarTab, page == calendarPage, true);
            Theme.SetNavigationState(planTab, page == planPage, true);
            Theme.SetNavigationState(notebookTab, page == notebookPage, true);
            return true;
        }

        public static DateTimePicker Picker()
        {
            var picker = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yyyy",
                MinDate = Earliest, MaxDate = Latest, CalendarForeColor = Theme.Ink };
            picker.CalendarFont = new Font("Segoe UI", 10);
            return picker;
        }

        static ComboBox PeriodChoice(string name)
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = name,
                Width = 148, MaxDropDownItems = 8, Dock = DockStyle.Left };
        }

        Control CreatePeriodBar()
        {
            var bar = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0),
                Padding = new Padding(8, 6, 8, 0), BackColor = Theme.Pale, ColumnCount = 2, RowCount = 1 };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int i = 1; i <= 12; i++) monthChoice.Items.Add("Tháng " + i);
            for (int year = Earliest.Year; year <= Latest.Year; year++) yearChoice.Items.Add("Năm " + year);
            yearChoice.Dock = DockStyle.Right;
            bar.Controls.Add(monthChoice, 0, 0);
            bar.Controls.Add(yearChoice, 1, 0);
            return bar;
        }

        Control CreateGrid()
        {
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.Controls.Add(CreatePeriodBar(), 0, 0);
            calendarGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            for (int i = 0; i < 6; i++) calendarGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 6));
            var days = new[] { "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy", "Chủ Nhật" };
            for (int i = 0; i < 7; i++)
            {
                calendarGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 7));
                var name = Theme.Label(days[i], 9, FontStyle.Bold);
                name.AutoSize = false;
                name.Dock = DockStyle.Fill;
                name.Margin = new Padding(0);
                name.TextAlign = ContentAlignment.MiddleCenter;
                name.ForeColor = Theme.Ink;
                calendarGrid.Controls.Add(name, i, 0);
            }
            for (int i = 0; i < tiles.Length; i++)
            {
                var tile = new DayTile();
                tile.Click += delegate { SelectDate(tile.Day); };
                tiles[i] = tile;
                calendarGrid.Controls.Add(tile, i % 7, i / 7 + 1);
            }
            left.Controls.Add(calendarGrid, 0, 1);
            return left;
        }

        Control CreateSidebar()
        {
            var sidebar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0) };
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 126));
            sidebar.RowStyles.Add(occasionRow);
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var card = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Padding = new Padding(13, 10, 0, 0), Margin = new Padding(0, 0, 0, 6), BackColor = Theme.Green };
            weekday.ForeColor = date.ForeColor = lunar.ForeColor = Color.White;
            card.Controls.AddRange(new Control[] { weekday, date, lunar });
            sidebar.Controls.Add(card, 0, 0);
            monthOccasion.AutoSize = false;
            monthOccasion.AutoEllipsis = true;
            monthOccasion.Dock = DockStyle.Fill;
            monthOccasion.TextAlign = ContentAlignment.MiddleLeft;
            monthOccasion.Padding = new Padding(10, 0, 6, 0);
            monthOccasion.Margin = new Padding(0, 0, 0, 6);
            sidebar.Controls.Add(monthOccasion, 0, 1);
            sidebar.Controls.Add(monthEvents, 0, 2);
            return sidebar;
        }

        static Panel CreateAgendaHost()
        {
            return new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
        }

        static Label CenterLabel(string text, float size, FontStyle style = FontStyle.Regular)
        {
            var label = Theme.Label(text, size, style);
            label.AutoSize = false;
            label.Dock = DockStyle.Fill;
            label.Margin = new Padding(0);
            label.TextAlign = ContentAlignment.MiddleCenter;
            return label;
        }

        Control CreateDayView()
        {
            var view = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0) };
            view.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            view.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            view.RowStyles.Add(new RowStyle(SizeType.Absolute, 256));
            view.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            solarNumber.ForeColor = Theme.Today;
            solarWeekday.ForeColor = Theme.Green;
            lunarCycles.ForeColor = Theme.Muted;
            previousDay.AccessibleName = "Ngày trước";
            nextDay.AccessibleName = "Ngày sau";
            dayOccasion.AutoEllipsis = true;
            view.Controls.Add(CreateDayCard("Dương lịch", solarNumber, solarWeekday, solarMonth, dayOccasion, previousDay, true), 0, 0);
            view.Controls.Add(CreateDayCard("Âm lịch", lunarNumber, null, lunarMonth, lunarCycles, nextDay, false), 1, 0);
            dayEvents.Margin = new Padding(0, 4, 0, 0);
            view.Controls.Add(dayEvents, 0, 1);
            view.SetColumnSpan(dayEvents, 2);
            return view;
        }

        Control CreateWorkView()
        {
            var view = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), ColumnCount = 1, RowCount = 2 };
            view.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            view.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), ColumnCount = 2, RowCount = 1 };
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var selectedCard = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0),
                ColumnCount = 2, RowCount = 1 };
            selectedCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            selectedCard.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            selectedCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            workDate.Anchor = AnchorStyles.Left;
            workDate.Margin = new Padding(3, 0, 10, 6);
            workOccasion.AutoSize = false;
            workOccasion.Dock = DockStyle.Fill;
            workOccasion.AutoEllipsis = true;
            workOccasion.TextAlign = ContentAlignment.MiddleLeft;
            workOccasion.Padding = new Padding(8, 0, 6, 0);
            workOccasion.Margin = new Padding(0, 3, 9, 10);
            selectedCard.Controls.Add(workDate, 0, 0);
            selectedCard.Controls.Add(workOccasion, 1, 0);
            top.Controls.Add(selectedCard, 0, 0);
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var pasteImage = Theme.Button("Dán ảnh lịch", true);
            var editShifts = Theme.Button("Nhập / Sửa ca…");
            pasteImage.Click += delegate { EditShifts(true); };
            editShifts.Click += delegate { EditShifts(false); };
            actions.Controls.AddRange(new Control[] { pasteImage, editShifts });
            top.Controls.Add(actions, 1, 0);
            view.Controls.Add(top, 0, 0);
            view.Controls.Add(workGrid, 0, 1);
            return view;
        }

        static Control CreateDayCard(string title, Label number, Label top, Label subtitle, Label detail, Button step, bool left)
        {
            var card = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, ColumnCount = 3, RowCount = 5,
                Margin = new Padding(left ? 0 : 1, 0, 0, 8) };
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 89));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var heading = CenterLabel(title, 12, FontStyle.Bold);
            heading.BackColor = Theme.Green;
            heading.ForeColor = Color.White;
            card.Controls.Add(heading, 0, 0);
            card.SetColumnSpan(heading, 3);
            if (top != null) card.Controls.Add(top, 1, 1);
            card.Controls.Add(number, 1, 2);
            card.Controls.Add(subtitle, 1, 3);
            if (detail != null) card.Controls.Add(detail, 1, 4);
            step.Anchor = AnchorStyles.None;
            step.Font = new Font("Segoe UI", 17);
            card.Controls.Add(step, left ? 0 : 2, 2);
            return card;
        }

        void SetView(ViewMode view)
        {
            if (grid.Parent != null && mode == view) return;
            mode = view;
            bool work = mode == ViewMode.Work;
            monthView.Visible = mode == ViewMode.Month;
            dayView.Visible = showingDay;
            workView.Visible = work;
            holidayView.Visible = view == ViewMode.Holiday;
            if (view != ViewMode.Holiday) (work ? workGrid : monthGrid).Controls.Add(grid);
            if (view == ViewMode.Month || showingDay) (showingDay ? dayEvents : monthEvents).Controls.Add(eventsPanel);
            UpdateLegend();
            Theme.SetNavigationState(showDay, showingDay);
            Theme.SetNavigationState(showMonth, mode == ViewMode.Month);
            Theme.SetNavigationState(showWork, work);
            Theme.SetNavigationState(showHoliday, view == ViewMode.Holiday);
            Render();
        }

        void UpdateLegend()
        {
            const string time = "Giờ Việt Nam (UTC+7).\nỨng dụng nhắc hẹn khi đang mở.";
            const string dates = "Số lớn: ngày dương lịch. Số nhỏ: ngày âm lịch.\n" +
                "Số đỏ: ngày lễ, ngày thành lập NSRP và ngày truyền thống ngành Dầu khí.";
            string detail;
            if (mode == ViewMode.Work)
                detail = dates + "\n\nD — Ca ngày, nền xanh lá.\nN — Ca đêm, nền vàng đậm." +
                    "\nAL — Ngày nghỉ phép, nền vàng chanh sáng.\nOD — Tăng ca ngày, chữ đỏ trên nền xanh lá." +
                    "\nON — Tăng ca đêm, chữ đỏ trên nền vàng đậm.\nÔ trống, 0 hoặc O — Ngày nghỉ.";
            else if (mode == ViewMode.Month) detail = dates + "\nChấm xanh — Có sự kiện trong ngày.";
            else if (mode == ViewMode.Holiday)
                detail = "Vàng và số đỏ — Nghỉ lễ.\nXanh lá — Nghỉ bù hoặc nghỉ hoán đổi.\n" +
                    "Xanh dương — Đi làm hoán đổi.\nTím nhạt — Ngày kỷ niệm.\n" +
                    "Ngày thành lập NSRP và ngày truyền thống ngành Dầu khí cũng có số đỏ.";
            else detail = "Dùng hai nút mũi tên để xem ngày trước hoặc ngày sau.";
            legendTip.Hide(legendLink);
            legendTip.SetToolTip(legendLink, detail + "\n\n" + time);
        }


        void EditShifts(bool fromClipboard)
        {
            using (var dialog = new ShiftImportDialog(shifts, selected, fromClipboard))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var updated = Shifts.Apply(shifts, dialog.Period, dialog.Changes);
                    shiftStore.Save(updated);
                    shifts = updated;
                    int length = DateTime.DaysInMonth(dialog.Period.Year, dialog.Period.Month);
                    SelectDate(dialog.Period.AddDays(Math.Min(selected.Day, length) - 1));
                    reminderStatus.Text = "Đã lưu lịch làm việc tháng " + dialog.Period.ToString("MM/yyyy") + ".";
                }
                catch (Exception)
                {
                    MessageBox.Show(this, "Không lưu được lịch làm việc. Hãy thử lại.", Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        void EditHolidays(bool fromClipboard)
        {
            using (var dialog = new HolidayImportDialog(selected.Year, holidays, fromClipboard))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var updated = Holidays.Apply(holidays, dialog.Changes, dialog.ReplaceYear);
                    holidayStore.Save(updated);
                    holidays = updated;
                    var first = dialog.Changes.OrderBy(day => day.Day).FirstOrDefault();
                    SelectDate(first == null ? new DateTime(dialog.Year, 1, 1) : first.Day);
                    reminderStatus.Text = "Đã lưu lịch nghỉ lễ năm " + dialog.Year + ".";
                }
                catch (Exception)
                {
                    MessageBox.Show(this, "Không lưu được lịch nghỉ lễ. Hãy thử lại.", Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (activePage == notebookPage && keyData == (Keys.Control | Keys.S))
            {
                notebookPage.SaveDraft();
                return true;
            }
            if (activePage != calendarPage) return base.ProcessCmdKey(ref msg, keyData);
            if (mode == ViewMode.Work && keyData == (Keys.Control | Keys.V)) { EditShifts(true); return true; }
            if (mode == ViewMode.Holiday && keyData == (Keys.Control | Keys.V)) { EditHolidays(true); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        Control CreateAgenda()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White,
                Padding = new Padding(8, 4, 8, 7), Margin = new Padding(0), ColumnCount = 1, RowCount = 3 };
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            var titleRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var caption = Theme.Label("Sự kiện trong ngày", 11, FontStyle.Bold);
            caption.Anchor = AnchorStyles.Left;
            titleRow.Controls.Add(caption, 0, 0);
            var annual = Theme.Button("Cả năm…");
            annual.AccessibleName = "Sự kiện cả năm";
            annual.Click += delegate { ShowAnnual(false, this); };
            titleRow.Controls.Add(annual, 1, 0);
            panel.Controls.Add(titleRow, 0, 0);
            eventList.Dock = DockStyle.Fill;
            eventList.BorderStyle = BorderStyle.None;
            eventList.IntegralHeight = false;
            eventList.Font = new Font("Segoe UI", 16, FontStyle.Bold);
            eventList.DrawMode = DrawMode.OwnerDrawFixed;
            eventList.ItemHeight = eventList.Font.Height + 10;
            eventList.DrawItem += delegate(object sender, DrawItemEventArgs e) {
                if (e.Index < 0 || e.Index >= eventList.Items.Count) return;
                var item = eventList.Items[e.Index];
                bool isEvent = item is AgendaRow;
                bool isSelected = isEvent && (e.State & DrawItemState.Selected) != 0;
                using (var background = new SolidBrush(isSelected ? Theme.Pale : Color.White))
                    e.Graphics.FillRectangle(background, e.Bounds);
                var bounds = Rectangle.Inflate(e.Bounds, -6, 0);
                TextRenderer.DrawText(e.Graphics, item.ToString(), isEvent ? e.Font : Font, bounds,
                    isEvent ? Color.Red : Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (isSelected) e.DrawFocusRectangle();
            };
            eventList.AccessibleName = "Sự kiện trong ngày";
            eventFrame.Controls.Add(eventList);
            eventFrame.ClientSizeChanged += delegate { CenterEventList(); };
            panel.Controls.Add(eventFrame, 0, 1);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            var add = Theme.Button("Thêm sự kiện", true);
            var edit = Theme.Button("Xem / Sửa");
            edit.Enabled = false;
            buttons.Controls.AddRange(new Control[] { add, edit });
            panel.Controls.Add(buttons, 0, 2);
            add.Click += delegate { Edit(null); };
            EventHandler open = delegate {
                var choice = eventList.SelectedItem as AgendaRow;
                if (choice != null) Edit(choice.Entry);
            };
            edit.Click += open;
            eventList.DoubleClick += open;
            eventList.SelectedIndexChanged += delegate { edit.Enabled = eventList.SelectedItem is AgendaRow; };
            return panel;
        }

        void CenterEventList()
        {
            int spare = Math.Max(0, eventFrame.ClientSize.Height - eventList.Items.Count * eventList.ItemHeight);
            int top = spare / 2;
            var padding = new Padding(0, top, 0, spare - top);
            if (eventFrame.Padding != padding) eventFrame.Padding = padding;
        }

        sealed class AgendaRow
        {
            public readonly Entry Entry;
            readonly string displayText;

            public AgendaRow(Entry entry)
            {
                Entry = entry;
                displayText = entry.Clock + "  ·  " + entry.ContentLine;
            }

            public override string ToString() { return displayText; }
        }

        void SelectPeriod()
        {
            if (updating || monthChoice.SelectedIndex < 0 || yearChoice.SelectedIndex < 0) return;
            int nextMonth = monthChoice.SelectedIndex + 1;
            int nextYear = Earliest.Year + yearChoice.SelectedIndex;
            int nextDay = Math.Min(selected.Day, DateTime.DaysInMonth(nextYear, nextMonth));
            SelectDate(new DateTime(nextYear, nextMonth, nextDay));
        }

        void SelectDate(DateTime day)
        {
            selected = day.Date;
            Render();
        }

        void Render()
        {
            if (mode == ViewMode.Holiday)
            {
                month.Text = "Lịch nghỉ lễ " + selected.Year;
                holidayView.RefreshCalendar(selected, holidays);
                return;
            }
            updating = true;
            monthChoice.SelectedIndex = selected.Month - 1;
            yearChoice.SelectedIndex = selected.Year - Earliest.Year;
            updating = false;
            var first = new DateTime(selected.Year, selected.Month, 1);
            int leadingDays = ((int)first.DayOfWeek + 6) % 7;
            var gridStart = first.AddDays(-leadingDays);
            bool work = mode == ViewMode.Work;
            month.Text = showingDay ? "Lịch ngày " + selected.ToString("dd/MM/yyyy") :
                (work ? "Lịch làm việc " : "Lịch âm tháng ") + selected.Month + "/" + selected.Year;
            var grouped = items.Where(item => item.IsEvent).ToLookup(item => item.Day);
            var schedule = shifts.ToDictionary(shift => shift.Day.Date, shift => shift.Code);
            var occasions = holidays.ToDictionary(holiday => holiday.Day.Date);
            HolidayDay selectedOccasion;
            occasions.TryGetValue(selected, out selectedOccasion);
            string chosenShift;
            schedule.TryGetValue(selected, out chosenShift);
            workDate.Text = selected.ToString("dd/MM/yyyy") + " · " + (chosenShift ?? "Trống");
            UpdateOccasionLabel(selectedOccasion);
            calendarGrid.SuspendLayout();
            SetDisplayedWeeks(work ? (leadingDays + DateTime.DaysInMonth(selected.Year, selected.Month) + 6) / 7 : 6);
            for (int i = 0; i < tiles.Length; i++)
            {
                var tile = tiles[i];
                tile.Day = gridStart.AddDays(i);
                tile.OtherMonth = tile.Day.Month != selected.Month;
                bool displayed = !work || !tile.OtherMonth;
                tile.Visible = displayed;
                tile.Enabled = displayed && tile.Day >= Earliest && tile.Day <= Latest;
                if (!displayed)
                {
                    tile.ShiftCode = null;
                    tile.Occasion = null;
                    tile.AccessibleName = "";
                    continue;
                }
                tile.Lunar = VietnameseCalendar.Convert(tile.Day);
                tile.Selected = tile.Day == selected;
                tile.Today = tile.Day == lastToday;
                tile.EventCount = work ? 0 : grouped[tile.Day].Count();
                string code;
                tile.ShiftCalendar = work;
                tile.ShiftCode = work && schedule.TryGetValue(tile.Day, out code) ? code : null;
                HolidayDay occasion;
                occasions.TryGetValue(tile.Day, out occasion);
                tile.Occasion = occasion;
                tile.AccessibleName = tile.Day.ToString("dddd, dd/MM/yyyy", Vi) + ", âm lịch " + tile.Lunar.Short
                    + (tile.EventCount > 0 ? ", " + tile.EventCount + " sự kiện" : "")
                    + (tile.ShiftCode != null ? ", ca " + tile.ShiftCode : "")
                    + (tile.Occasion != null ? ", có thông tin trong ngày" : "");
                tile.Invalidate();
            }
            calendarGrid.ResumeLayout(true);
            var moon = VietnameseCalendar.Convert(selected);
            weekday.Text = selected.ToString("dddd", Vi) + (selected == lastToday ? " · Hôm nay" : "");
            date.Text = selected.ToString("dd/MM/yyyy");
            lunar.Text = "Âm lịch · " + moon.Day + "/" + moon.Month + "/" + moon.Year + (moon.Leap ? " (nhuận)" : "");
            solarWeekday.Text = weekday.Text;
            solarNumber.Text = selected.Day.ToString();
            solarMonth.Text = "Tháng " + selected.Month + " năm " + selected.Year;
            lunarNumber.Text = moon.Day.ToString();
            lunarMonth.Text = "Tháng " + moon.Month + (moon.Leap ? " nhuận" : "") +
                " năm " + VietnameseCalendar.YearCycle(moon.Year);
            lunarCycles.Text = "Ngày " + VietnameseCalendar.DayCycle(selected) +
                "\nTháng " + VietnameseCalendar.MonthCycle(moon);
            previousDay.Enabled = selected > Earliest;
            nextDay.Enabled = selected < Latest;
            FillList(eventList, grouped[selected].OrderBy(item => item.MinuteOfDay), "Chưa có sự kiện.");
            CenterEventList();
        }

        void SetDisplayedWeeks(int weeks)
        {
            if (weeks == displayedWeeks) return;
            for (int i = 1; i <= 6; i++)
            {
                var row = calendarGrid.RowStyles[i];
                row.SizeType = i <= weeks ? SizeType.Percent : SizeType.Absolute;
                row.Height = i <= weeks ? 100f / weeks : 0;
            }
            displayedWeeks = weeks;
        }

        static string OccasionDetails(HolidayDay occasion)
        {
            return Holidays.Labels[(int)occasion.Kind] + " · " + occasion.Title;
        }

        void UpdateOccasionLabel(HolidayDay occasion)
        {
            bool red = Holidays.UsesRedDate(occasion);
            occasionRow.Height = occasion == null ? 0 : 47;
            monthOccasion.Visible = workOccasion.Visible = occasion != null;
            monthOccasion.Text = dayOccasion.Text = workOccasion.Text = occasion == null ? "" : occasion.Title;
            monthOccasion.BackColor = workOccasion.BackColor = occasion == null ? Color.White : Holidays.Background(occasion.Kind);
            monthOccasion.ForeColor = dayOccasion.ForeColor = workOccasion.ForeColor = red ? Theme.Red : Theme.Ink;
            solarNumber.ForeColor = red ? Theme.Red : Theme.Today;
            lunarNumber.ForeColor = red ? Theme.Red : Theme.Ink;
            string tip = occasion == null ? "" : OccasionDetails(occasion);
            occasionTip.SetToolTip(monthOccasion, tip);
            occasionTip.SetToolTip(dayOccasion, tip);
            occasionTip.SetToolTip(workOccasion, tip);
        }

        static void FillList(ListBox list, IEnumerable<Entry> records, string emptyText)
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var item in records) list.Items.Add(new AgendaRow(item));
            if (list.Items.Count == 0) list.Items.Add(emptyText);
            list.EndUpdate();
        }

        void Edit(Entry existing)
        {
            using (var dialog = new EntryEditor(selected, existing))
            {
                dialog.BatchRequested += delegate {
                    if (ShowAnnual(true, dialog)) dialog.DialogResult = DialogResult.Cancel;
                };
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var updated = items.Where(item => existing == null || item.Id != existing.Id).ToList();
                if (!dialog.Delete) updated.Add(dialog.Result);
                if (!Save(updated)) return;
                SelectDate(dialog.Delete ? selected : dialog.Result.Day);
                CheckReminders();
            }
        }

        bool ShowAnnual(bool paste, IWin32Window owner)
        {
            using (var dialog = new AnnualEventsDialog(items, selected, paste, Save))
            {
                dialog.ShowDialog(owner);
                if (!dialog.LastChangedDate.HasValue) return false;
                SelectDate(dialog.LastChangedDate.Value);
                CheckReminders();
                return true;
            }
        }

        bool Save(List<Entry> updated)
        {
            try { store.Save(updated); items = updated; return true; }
            catch (Exception e)
            {
                reminderStatus.Text = "Không thể lưu dữ liệu.";
                reminderStatus.AccessibleDescription = e.Message;
                return false;
            }
        }

        void CheckReminders()
        {
            if (lastToday != Today) { lastToday = Today; Render(); }
            var now = DateTimeOffset.UtcNow;
            var due = items.Where(item => item.IsEvent && item.Reminder >= 0 && !item.Fired &&
                now >= item.Time.AddMinutes(-item.Reminder) && now < item.Time.AddDays(1))
                .OrderBy(item => item.Time).ToList();
            if (due.Count == 0) return;
            foreach (var item in due) item.Fired = true;
            if (!Save(items))
            {
                foreach (var item in due) item.Fired = false;
                return;
            }
            var first = due[0];
            alertDay = first.Day;
            var reminderContent = first.ContentLine;
            if (reminderContent.Length > 135) reminderContent = reminderContent.Substring(0, 134) + "…";
            var summary = first.Clock + " · " + reminderContent;
            if (due.Count > 1) summary += " (và " + (due.Count - 1) + " sự kiện khác)";
            reminderStatus.Text = summary;
            tray.ShowBalloonTip(8000, "Nhắc sự kiện · " + first.Day.ToString("dd/MM"), summary, ToolTipIcon.Info);
        }

        public void RestoreWindow()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

#if TESTING
        internal bool VerifyOrganizer(string snapshot)
        {
            planTab.PerformClick();
            if (!planPage.Visible || calendarPage.Visible || !planPage.VerifyChanges()) return false;
            using (var preview = new Bitmap(Width, Height))
            {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(Path.ChangeExtension(snapshot, ".plan.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            notebookTab.PerformClick();
            if (!notebookPage.Visible || planPage.Visible || !notebookPage.VerifyChanges()) return false;
            using (var preview = new Bitmap(Width, Height))
            {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(Path.ChangeExtension(snapshot, ".notes.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            calendarTab.PerformClick();
            if (!calendarPage.Visible || notebookPage.Visible) return false;
            notebookTab.PerformClick();
            notebookPage.PrepareCloseTest();
            return true;
        }

        internal bool VerifyDateSelection(string snapshot)
        {
            yearChoice.SelectedIndex = 2026 - Earliest.Year;
            monthChoice.SelectedIndex = 1;
            tiles.Single(tile => tile.Day == new DateTime(2026, 2, 17)).PerformClick();
            if (selected != new DateTime(2026, 2, 17) || month.Text != "Lịch âm tháng 2/2026" ||
                lunar.Text != "Âm lịch · 1/1/2026" || tiles.Count(tile => tile.Selected) != 1) return false;
            yearChoice.SelectedIndex = 2024 - Earliest.Year;
            tiles.Single(tile => tile.Day == new DateTime(2024, 2, 29)).PerformClick();
            yearChoice.SelectedIndex = 2025 - Earliest.Year;
            if (selected != new DateTime(2025, 2, 28)) return false;
            today.PerformClick();
            if (selected != Today || monthChoice.SelectedIndex != Today.Month - 1 ||
                yearChoice.SelectedIndex != Today.Year - Earliest.Year) return false;
            yearChoice.SelectedIndex = 2026 - Earliest.Year;
            monthChoice.SelectedIndex = 10;
            tiles.Single(tile => tile.Day == new DateTime(2026, 11, 30)).PerformClick();
            if (eventList.Items.Count != 1 || !eventList.Items[0].ToString().Contains("Tiếng Việt")) return false;
            showDay.PerformClick();
            if (!dayView.Visible || monthView.Visible || eventsPanel.Parent != dayEvents ||
                month.Text != "Lịch ngày 30/11/2026" || solarNumber.Text != "30" || lunarNumber.Text != "22" ||
                solarNumber.ForeColor != Theme.Today || solarNumber.Font.Size != 62 ||
                eventList.Font.Size != 16 || eventFrame.Padding.Top <= 0 ||
                Math.Abs(eventFrame.Padding.Top - eventFrame.Padding.Bottom) > 1 ||
                lunarMonth.Text != "Tháng 10 năm Bính Ngọ" || lunarCycles.Text != "Ngày Mậu Thân\nTháng Kỷ Hợi" ||
                eventList.Items.Count != 1 || eventList.Items[0].ToString() != "09:00  ·  Tiếng Việt") return false;
            using (var preview = new Bitmap(ClientSize.Width, ClientSize.Height))
            {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(snapshot, System.Drawing.Imaging.ImageFormat.Png);
            }
            nextDay.PerformClick();
            if (selected != new DateTime(2026, 12, 1) || eventList.Items[0] is AgendaRow || solarNumber.ForeColor != Theme.Today) return false;
            previousDay.PerformClick();
            if (selected != new DateTime(2026, 11, 30) || !(eventList.Items[0] is AgendaRow)) return false;
            showMonth.PerformClick();
            if (!monthView.Visible || dayView.Visible || eventsPanel.Parent != monthEvents ||
                selected != new DateTime(2026, 11, 30) || !tiles.Single(tile => tile.Selected).Day.Equals(selected)) return false;
            var saturday = tiles.Single(tile => tile.Day == new DateTime(2026, 11, 28));
            var sunday = tiles.Single(tile => tile.Day == new DateTime(2026, 11, 29));
            var oilDay = tiles.Single(tile => tile.Day == new DateTime(2026, 11, 27));
            if (saturday.Occasion == null || saturday.DateColor != Theme.Red || sunday.DateColor == Theme.Red ||
                oilDay.DateColor != Theme.Red || oilDay.AccessibleName.Contains("Dầu khí") ||
                occasionTip.GetToolTip(saturday).Length != 0) return false;
            oilDay.PerformClick();
            if (!monthOccasion.Visible || !monthOccasion.Text.Contains("Dầu khí") || monthOccasion.ForeColor != Theme.Red)
                return false;
            using (var preview = new Bitmap(Width, Height))
            {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(Path.ChangeExtension(snapshot, ".month.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            SelectDate(new DateTime(2026, 4, 14));
            if (tiles.Single(tile => tile.Selected).DateColor != Theme.Red ||
                monthOccasion.Text != "Ngày thành lập NSRP" || monthOccasion.ForeColor != Theme.Red) return false;
            SelectDate(new DateTime(2026, 11, 30));
            saturday.PerformClick();
            if (!monthOccasion.Visible || monthOccasion.Text != "Lễ kiểm tra") return false;
            showDay.PerformClick();
            if (solarNumber.ForeColor != Theme.Red || lunarNumber.ForeColor != Theme.Red || dayOccasion.Text != "Lễ kiểm tra") return false;
            showMonth.PerformClick();
            SelectDate(new DateTime(2026, 11, 30));
            showWork.PerformClick();
            if (!workView.Visible || monthView.Visible || dayView.Visible || grid.Parent != workGrid ||
                monthChoice.Text != "Tháng 11" || yearChoice.Text != "Năm 2026" ||
                !legendTip.GetToolTip(legendLink).Contains("AL — Ngày nghỉ phép") ||
                tiles.Single(tile => tile.Selected).ShiftCode != "ON" || workDate.Text != "30/11/2026 · ON") return false;
            saturday.PerformClick();
            if (saturday.ShiftCode != "OD" || saturday.DateColor != Theme.Red ||
                workDate.Text != "28/11/2026 · OD" || !workOccasion.Visible || workOccasion.Text != "Lễ kiểm tra" ||
                workOccasion.ForeColor != Theme.Red || sunday.DateColor == Theme.Red) return false;
            using (var preview = new Bitmap(ClientSize.Width, ClientSize.Height))
            {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(Path.ChangeExtension(snapshot, ".work.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            SelectDate(new DateTime(2026, 12, 1));
            var previousMonthDay = tiles.Single(tile => tile.Day == new DateTime(2026, 11, 30));
            var nextMonthDay = tiles.Single(tile => tile.Day == new DateTime(2027, 1, 1));
            if (tiles.Count(tile => tile.Visible) != 31 || displayedWeeks != 5 ||
                previousMonthDay.Visible || previousMonthDay.Enabled || previousMonthDay.ShiftCode != null ||
                nextMonthDay.Visible || nextMonthDay.Occasion != null) return false;
            using (var preview = new Bitmap(Width, Height))
            {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(Path.ChangeExtension(snapshot, ".december.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            showMonth.PerformClick();
            if (!previousMonthDay.Visible || !previousMonthDay.Enabled || !nextMonthDay.Visible || displayedWeeks != 6) return false;
            SelectDate(new DateTime(2026, 11, 30));
            showMonth.PerformClick();
            if (workView.Visible || grid.Parent != monthGrid || !legendTip.GetToolTip(legendLink).Contains("Chấm xanh") ||
                legendTip.GetToolTip(legendLink).Contains("Ngày nghỉ phép") || tiles.Any(tile => tile.ShiftCode != null) ||
                eventList.Items.Count != 1) return false;
            showHoliday.PerformClick();
            if (!holidayView.Visible || dayView.Visible || monthView.Visible || workView.Visible ||
                holidayView.Year != 2026 || month.Text != "Lịch nghỉ lễ 2026" ||
                !legendTip.GetToolTip(legendLink).Contains("Đi làm hoán đổi") || !holidayView.VerifyLayouts()) return false;
            using (var preview = new Bitmap(Width, Height))
            {
                DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                preview.Save(Path.ChangeExtension(snapshot, ".holiday.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            showMonth.PerformClick();
            if (holidayView.Visible || !monthView.Visible || eventList.Items.Count != 1) return false;
            using (var dialog = new EntryEditor(selected, null))
            {
                dialog.Opacity = 0;
                dialog.Show(this);
                var stack = (TableLayoutPanel)dialog.Controls[0];
                var content = (TextBox)stack.GetControlFromPosition(1, 3);
                content.Text = "Sự kiện kiểm tra";
                ((Button)dialog.AcceptButton).PerformClick();
                return dialog.Result != null && dialog.Result.IsEvent && dialog.Result.Day == selected &&
                    dialog.Result.Content == content.Text && dialog.Result.Reminder == 15;
            }
        }
#endif

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && notebookPage != null && !notebookPage.SaveDraft()) e.Cancel = true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !resourcesDisposed)
            {
                resourcesDisposed = true;
                timer.Dispose();
                legendTip.Dispose();
                occasionTip.Dispose();
                if (tray != null) { tray.Visible = false; tray.ContextMenuStrip.Dispose(); tray.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }

    static class Program
    {
        internal const string AppName = "Notebook";

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
#if TESTING
            if (args.Length == 2 && args[0] == "--self-test") return SelfTest(args[1]);
            if (args.Length == 3 && args[0] == "--import-test") return VerifyImport(args[1], args[2]);
            if (args.Length == 2 && args[0] == "--holiday-test") return VerifyHolidayImport(args[1]);
#endif
            bool first;
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\LichThang.NotebookFormatting.Open"))
            using (var mutex = new Mutex(true, "Local\\LichThang.Personal", out first))
            {
                if (!first)
                {
                    EventWaitHandle previous;
                    if (EventWaitHandle.TryOpenExisting("Local\\LichThang.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.WorkSchedule.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.HoverLegend.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.AnnualEvents.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.HolidayCalendar.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.HolidayLayout.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.HolidaysEverywhere.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.HolidayDetails.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.ShiftColors.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.ShiftMonthOnly.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.EventContent.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.CenteredEvents.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.OffDayImport.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.ShiftLabels.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.GuiRelease.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.CloseToExit.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.RedShiftLabels.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.Organizer.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.NotebookReading.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.NotebookName.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.NavigationHierarchy.Open", out previous) ||
                        EventWaitHandle.TryOpenExisting("Local\\LichThang.NotebookTitleList.Open", out previous))
                    {
                        previous.Dispose();
                        MessageBox.Show("Bản cũ đang chạy. Hãy thoát bản cũ rồi mở lại tệp này.",
                            AppName + " · Có bản mới", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else wake.Set();
                    return 0;
                }
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LichThang");
                var store = new Store<Entry>(Path.Combine(folder, "data.xml"));
                var shiftStore = new Store<ShiftDay>(Path.Combine(folder, "shifts.xml"));
                var holidayStore = new Store<HolidayDay>(Path.Combine(folder, "holidays.xml"));
                var holidayLayout = new Store<int>(Path.Combine(folder, "holiday-layout.xml"));
                List<Entry> entries;
                List<ShiftDay> shifts;
                List<HolidayDay> holidays;
                try { entries = store.Load(); shifts = shiftStore.Load(); holidays = holidayStore.Load(); }
                catch (Exception e)
                {
                    MessageBox.Show("Không thể mở dữ liệu đã lưu.\n" + folder + "\n" + e.Message,
                        AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                using (var window = new MainWindow(store, entries, shiftStore, shifts, holidayStore, holidays, folder, holidayLayout: holidayLayout))
                {
                    RegisteredWaitHandle listener = null;
                    window.Shown += delegate {
                        listener = ThreadPool.RegisterWaitForSingleObject(wake, delegate {
                            try { window.BeginInvoke((MethodInvoker)window.RestoreWindow); }
                            catch (InvalidOperationException) {}
                        }, null, Timeout.Infinite, false);
                    };
                    try { Application.Run(window); }
                    finally { if (listener != null) listener.Unregister(null); }
                }
                return 0;
            }
        }

#if TESTING
        static int VerifyHolidayImport(string path)
        {
            using (var source = new Bitmap(path))
            using (var dialog = new HolidayImportDialog(2027, new List<HolidayDay>(), false))
            {
                dialog.Opacity = 0;
                dialog.Show();
                var test = dialog.VerifySample(source);
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                while (!test.IsCompleted && elapsed.Elapsed.TotalSeconds < 60)
                { Application.DoEvents(); Thread.Sleep(10); }
                return test.IsCompleted && !test.IsFaulted && test.Result && !dialog.ReplaceYear.HasValue ? 0 : 25;
            }
        }

        static int VerifyImport(string scheduleImage, string overtimeImage)
        {
            using (var template = new Bitmap(scheduleImage))
            using (var second = new Bitmap(overtimeImage))
            using (var dialog = new ShiftImportDialog(new List<ShiftDay>(), new DateTime(2027, 1, 10), false))
            {
                using (var graphics = Graphics.FromImage(template))
                    graphics.DrawImage(second, new Rectangle(425, 121, 39, 22), new Rectangle(10, 1, 38, 22), GraphicsUnit.Pixel);
                using (var multiple = new Bitmap(template.Width, template.Height + 24))
                {
                    using (var g = Graphics.FromImage(multiple))
                    {
                        g.Clear(Color.White);
                        g.DrawImageUnscaled(template, 0, 0);
                        g.DrawImage(template, new Rectangle(0, 145, template.Width, 24),
                            new Rectangle(0, 121, template.Width, 24), GraphicsUnit.Pixel);
                    }
                    var scanner = new ShiftScanner();
                    var unresolved = scanner.Scan(multiple, null);
                    var chosen = scanner.Scan(multiple, 156);
                    if (unresolved.RowCount != 2 || !unresolved.Row.IsEmpty || chosen.Row.IsEmpty ||
                        chosen.Cells[0] != "OD" || chosen.Cells[16] != "ON" || chosen.Cells[21] != "OSP") return 18;
                }
                dialog.Opacity = 0;
                dialog.Show();
                var test = dialog.VerifySample(template);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (!test.IsCompleted && clock.Elapsed.TotalSeconds < 35)
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                return test.IsCompleted && !test.IsFaulted && test.Result ? 0 : 19;
            }
        }

        static int SelfTest(string scratchFile)
        {
            var tet = VietnameseCalendar.Convert(new DateTime(2026, 2, 17));
            if (tet.Day != 1 || tet.Month != 1 || tet.Year != 2026) return 11;
            var leap = VietnameseCalendar.Convert(new DateTime(2004, 3, 21));
            if (leap.Day != 1 || leap.Month != 2 || !leap.Leap) return 12;
            int previous = 0;
            for (var day = new DateTime(1901, 1, 1); day.Year < 2100; day = day.AddDays(1))
            {
                var lunar = VietnameseCalendar.Convert(day);
                if (lunar.Day < 1 || lunar.Day > 30 || lunar.Month < 1 || lunar.Month > 12) return 13;
                if (previous > 0 && lunar.Day != previous + 1 && !(lunar.Day == 1 && previous >= 29)) return 14;
                previous = lunar.Day;
            }
            var storage = new Store<Entry>(scratchFile);
            var entry = new Entry { Title = "Tiêu đề cũ", Body = "Tiếng Việt", Day = new DateTime(2026, 11, 30), IsEvent = true, Reminder = 15 };
            if (new Entry { Title = "Chỉ có tên cũ" }.Content != "Chỉ có tên cũ") return 27;
            var note = new Entry { Title = "Ghi chú", Body = "Nội dung kiểm tra", Day = entry.Day };
            storage.Save(new List<Entry> { entry, note });
            var data = storage.Load();
            data.Single(item => item.IsEvent).Fired = true;
            storage.Save(data);
            data = storage.Load();
            var loaded = data.Single(item => item.IsEvent);
            if (loaded.Title != entry.Title || !loaded.Fired || loaded.Reminder != 15 ||
                loaded.Time.UtcDateTime != new DateTime(2026, 11, 30, 2, 0, 0, DateTimeKind.Utc) ||
                data.Single(item => !item.IsEvent).Body != note.Body) return 15;
            var shiftStorage = new Store<ShiftDay>(Path.ChangeExtension(scratchFile, ".shifts.xml"));
            var november = new DateTime(2026, 11, 1);
            var shifts = new List<ShiftDay> { new ShiftDay { Day = new DateTime(2026, 10, 19), Code = "AL" } };
            shiftStorage.Save(Shifts.Apply(shifts, november, new Dictionary<int, string> { { 29, "D" }, { 30, "ON" } }));
            shiftStorage.Save(Shifts.Apply(shiftStorage.Load(), november, new Dictionary<int, string> { { 29, "" }, { 28, "OD" } }));
            shifts = shiftStorage.Load();
            if (shifts.Count != 3 || !shifts.Any(shift => shift.Day.Month == 10 && shift.Code == "AL") ||
                !shifts.Any(shift => shift.Day.Day == 30 && shift.Code == "ON") ||
                !shifts.Any(shift => shift.Day.Day == 28 && shift.Code == "OD")) return 17;
            if (Shifts.Background("N").ToArgb() != unchecked((int)0xFFF0C32B) ||
                Shifts.Background("AL").ToArgb() != unchecked((int)0xFFFAFF35) ||
                Shifts.Background("ON") != Shifts.Background("N") ||
                Shifts.Foreground("ON").R <= Shifts.Foreground("ON").G) return 26;
            shifts = Shifts.Apply(shifts, november, new Dictionary<int, string> { { 23, "AL" }, { 24, "N" } });
            var holidayStorage = new Store<HolidayDay>(Path.ChangeExtension(scratchFile, ".holidays.xml"));
            var holidays = Holidays.Apply(new[] {
                new HolidayDay { Day = new DateTime(2025, 1, 1), Title = "Tết Dương lịch", Kind = HolidayKind.Holiday }
            }, new[] {
                new HolidayDay { Day = new DateTime(2026, 1, 1), Title = "Tết Dương lịch", Kind = HolidayKind.Holiday },
                new HolidayDay { Day = new DateTime(2026, 4, 27), Title = "Ngày nghỉ bù", Kind = HolidayKind.DayOff },
                new HolidayDay { Day = new DateTime(2026, 8, 22), Title = "Ngày đi làm hoán đổi với 31/08", Kind = HolidayKind.Workday },
                new HolidayDay { Day = new DateTime(2026, 8, 31), Title = "Ngày nghỉ hoán đổi với 22/08", Kind = HolidayKind.DayOff },
                new HolidayDay { Day = new DateTime(2026, 4, 14), Title = "Ngày thành lập NSRP", Kind = HolidayKind.Observance },
                new HolidayDay { Day = new DateTime(2026, 11, 27), Title = "Ngày truyền thống ngành Dầu khí Việt Nam", Kind = HolidayKind.Observance },
                new HolidayDay { Day = new DateTime(2026, 11, 28), Title = "Lễ kiểm tra", Kind = HolidayKind.Holiday }
            }, 2026);
            holidayStorage.Save(holidays);
            holidays = holidayStorage.Load();
            if (holidays.Count != 8 || holidays.First().Day.Year != 2025 ||
                holidays.Count(day => day.Kind == HolidayKind.DayOff) != 2) return 24;
            var holidayLayout = new Store<int>(Path.ChangeExtension(scratchFile, ".layout.xml"));
            var organizerFolder = Path.ChangeExtension(scratchFile, ".organizer");
            using (var window = new MainWindow(storage, data, shiftStorage, shifts, holidayStorage, holidays, organizerFolder, false, holidayLayout))
            {
                window.Opacity = 0;
                window.Show();
                Application.DoEvents();
                if (!window.VerifyDateSelection(Path.ChangeExtension(scratchFile, ".png"))) return 16;
                if (!window.VerifyOrganizer(Path.ChangeExtension(scratchFile, ".png"))) return 29;
                bool closed = false;
                window.FormClosed += delegate { closed = true; };
                window.Close();
                if (!closed || !window.IsDisposed) return 28;
            }
            if (new Store<NotebookEntry>(Path.Combine(organizerFolder, "notebook.xml")).Load().Single().Body !=
                "Nội dung lưu khi đóng") return 30;
            var eventStorage = new Store<Entry>(Path.ChangeExtension(scratchFile, ".annual.xml"));
            var wholeYear = string.Join("\n", Enumerable.Range(0, 365)
                .Select(offset => new DateTime(2026, 1, 1).AddDays(offset).ToString("d.M.yy", CultureInfo.InvariantCulture)
                    + " Sự kiện trong năm"));
            var parsed = EventBatch.Parse(wholeYear, data);
            if (parsed.Count != 365 || parsed.Any(row => row.Error || row.Duplicate) ||
                parsed.Last().Event.Day != new DateTime(2026, 12, 31)) return 22;
            using (var annual = new AnnualEventsDialog(new List<Entry>(), new DateTime(2027, 1, 1), true,
                entries => { eventStorage.Save(entries); return true; }))
            {
                annual.Opacity = 0;
                annual.Show();
                Application.DoEvents();
                if (!annual.VerifyBatch()) return 20;
            }
            var annualEntries = eventStorage.Load();
            if (annualEntries.Count != 5 || annualEntries.Single(item => item.Day.Year == 2027).Day != new DateTime(2027, 6, 12))
                return 21;
            return 0;
        }
#endif
    }
}
