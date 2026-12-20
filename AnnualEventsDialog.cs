using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace LichThang
{
    sealed class EventBatchLine
    {
        public int Number;
        public Entry Event;
        public string Status;
        public bool Error, Duplicate;
    }

    static class EventBatch
    {
        static readonly Regex Line = new Regex(
            @"^\s*([0-9]{1,2})[./-]([0-9]{1,2})[./-]([0-9]{4}|[0-9]{2})\s+(.+?)\s*$",
            RegexOptions.CultureInvariant);

        static string Key(DateTime date, string title)
        {
            return date.Ticks.ToString(CultureInfo.InvariantCulture) + "\n" + title.Trim().Normalize();
        }

        public static List<EventBatchLine> Parse(string input, IEnumerable<Entry> existing)
        {
            var known = new HashSet<string>(existing.Where(item => item.IsEvent)
                .Select(item => Key(item.Day.Date, item.ContentLine)), StringComparer.OrdinalIgnoreCase);
            var result = new List<EventBatchLine>();
            var lines = Regex.Split(input, "\r\n|\n|\r");
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var row = new EventBatchLine { Number = i + 1 };
                result.Add(row);
                var match = Line.Match(lines[i]);
                if (!match.Success)
                {
                    row.Error = true;
                    row.Status = "Dùng dạng ngày.tháng.năm nội dung sự kiện.";
                    continue;
                }
                int day = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int month = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                int year = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                if (match.Groups[3].Length == 2) year += 2000;
                var content = match.Groups[4].Value.Trim();
                if (year < 1901 || year > 2099 || month < 1 || month > 12 ||
                    day < 1 || day > DateTime.DaysInMonth(year, month))
                {
                    row.Error = true;
                    row.Status = "Ngày dương lịch không hợp lệ hoặc ngoài 1901–2099.";
                    continue;
                }
                if (content.Length == 0 || content.Length > Entry.MaximumContentLength || !IsXmlText(content))
                {
                    row.Error = true;
                    row.Status = "Nội dung phải có từ 1 đến " + Entry.MaximumContentLength + " ký tự hợp lệ.";
                    continue;
                }
                var date = new DateTime(year, month, day);
                row.Event = new Entry { IsEvent = true, Day = date, Body = content,
                    MinuteOfDay = Entry.DefaultMinuteOfDay, Reminder = Entry.DefaultReminder };
                row.Duplicate = !known.Add(Key(date, content));
                row.Status = row.Duplicate ? "Đã có cùng ngày và nội dung" : "Sẵn sàng lưu";
            }
            return result;
        }

        static bool IsXmlText(string text)
        {
            try { System.Xml.XmlConvert.VerifyXmlChars(text); return true; }
            catch (System.Xml.XmlException) { return false; }
        }
    }

    sealed class AnnualEventsDialog : Form
    {
        readonly TabControl tabs = new TabControl { Dock = DockStyle.Fill };
        readonly TabPage inputPage = new TabPage("Dán danh sách"), yearPage = new TabPage("Sự kiện đã lưu");
        readonly TextBox input = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill, MaxLength = 100000, AccessibleName = "Danh sách ngày và nội dung sự kiện" };
        readonly ListView preview = NewList("Xem trước danh sách nhập");
        readonly ListView saved = NewList("Sự kiện đã lưu trong năm");
        readonly NumericUpDown year = new NumericUpDown { Minimum = 1901, Maximum = 2099, Width = 84, AccessibleName = "Năm" };
        readonly Button import = Theme.Button("Lưu danh sách", true), edit = Theme.Button("Xem / Sửa");
        readonly Label result = Theme.Label("", 9), count = Theme.Label("", 9);
        readonly Func<List<Entry>, bool> save;
        List<Entry> items;
        List<EventBatchLine> rows = new List<EventBatchLine>();
        public DateTime? LastChangedDate { get; private set; }

        public AnnualEventsDialog(List<Entry> items, DateTime initial, bool startWithPaste, Func<List<Entry>, bool> save)
        {
            this.items = items;
            this.save = save;
            Text = "Sự kiện cả năm";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(780, 580);
            MinimumSize = new Size(660, 490);
            Font = new Font("Segoe UI", 10);
            BackColor = Theme.Background;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            layout.Controls.Add(tabs, 0, 0);
            var close = Theme.Button("Đóng");
            close.Anchor = AnchorStyles.Right;
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            layout.Controls.Add(close, 0, 1);
            Controls.Add(layout);
            CreateInputPage();
            CreateYearPage();
            year.Value = initial.Year;
            tabs.TabPages.AddRange(new[] { inputPage, yearPage });
            tabs.SelectedTab = startWithPaste ? inputPage : yearPage;
            input.TextChanged += delegate { ReadPreview(); };
            import.Click += delegate { Import(); };
            year.ValueChanged += delegate { ShowYear(null); };
            saved.SelectedIndexChanged += delegate { edit.Enabled = saved.SelectedItems.Count == 1; };
            saved.DoubleClick += delegate { EditSelected(); };
            edit.Click += delegate { EditSelected(); };
            Shown += delegate { if (startWithPaste) input.Focus(); };
            ReadPreview();
            ShowYear(null);
        }

        static ListView NewList(string name)
        {
            return new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
                GridLines = true, MultiSelect = false, HideSelection = false, AccessibleName = name };
        }

        static Label Caption(string text)
        {
            var label = Theme.Label(text, 9);
            label.AutoSize = false;
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        void CreateInputPage()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(9) };
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            panel.Controls.Add(Caption("Mỗi dòng một sự kiện, ví dụ 11.6.26 Giỗ ông ngoại\n" +
                "Ngày dương lịch · Giờ mặc định 09:00 · Nhắc trước 15 phút"), 0, 0);
            panel.Controls.Add(input, 0, 1);
            preview.Columns.Add("Dòng", 54);
            preview.Columns.Add("Ngày", 100);
            preview.Columns.Add("Sự kiện", 238);
            preview.Columns.Add("Kết quả", 320);
            panel.Controls.Add(preview, 0, 2);
            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            result.Anchor = AnchorStyles.Left;
            footer.Controls.Add(result, 0, 0);
            footer.Controls.Add(import, 1, 0);
            panel.Controls.Add(footer, 0, 3);
            inputPage.Controls.Add(panel);
        }

        void CreateYearPage()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(9) };
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            var label = Theme.Label("Năm", 10, FontStyle.Bold);
            label.Margin = new Padding(3, 8, 3, 0);
            year.Margin = new Padding(3, 5, 8, 0);
            count.Margin = new Padding(9, 8, 0, 0);
            bar.Controls.AddRange(new Control[] { label, year, edit, count });
            panel.Controls.Add(bar, 0, 0);
            saved.Columns.Add("Ngày", 126);
            saved.Columns.Add("Giờ", 77);
            saved.Columns.Add("Sự kiện", 485);
            panel.Controls.Add(saved, 0, 1);
            yearPage.Controls.Add(panel);
        }

        void ReadPreview()
        {
            rows = EventBatch.Parse(input.Text, items);
            preview.BeginUpdate();
            preview.Items.Clear();
            foreach (var row in rows)
            {
                var line = new ListViewItem(new[] { row.Number.ToString(), row.Event == null ? "" : row.Event.Day.ToString("dd/MM/yyyy"),
                    row.Event == null ? "" : row.Event.Content, row.Status });
                if (row.Error) line.ForeColor = Theme.Red;
                else if (row.Duplicate) line.ForeColor = Theme.Muted;
                preview.Items.Add(line);
            }
            preview.EndUpdate();
            int errors = rows.Count(row => row.Error), duplicates = rows.Count(row => row.Duplicate);
            int ready = rows.Count - errors - duplicates;
            result.Text = rows.Count == 0 ? "Dán nội dung để xem trước." :
                ready + " sẵn sàng · " + errors + " cần sửa · " + duplicates + " đã có";
            import.Enabled = ready > 0 && errors == 0;
        }

        void Import()
        {
            if (!import.Enabled) return;
            var additions = rows.Where(row => !row.Error && !row.Duplicate).Select(row => row.Event).ToList();
            var updated = items.Concat(additions).ToList();
            if (!Save(updated)) return;
            var first = additions.OrderBy(item => item.Day).First();
            LastChangedDate = first.Day;
            input.Clear();
            year.Value = first.Day.Year;
            tabs.SelectedTab = yearPage;
            ShowYear(first.Id);
        }

        void ShowYear(string selectId)
        {
            saved.BeginUpdate();
            saved.Items.Clear();
            foreach (var entry in items.Where(item => item.IsEvent && item.Day.Year == year.Value)
                .OrderBy(item => item.Day).ThenBy(item => item.MinuteOfDay).ThenBy(item => item.ContentLine))
            {
                var row = new ListViewItem(new[] { entry.Day.ToString("dd/MM/yyyy"), entry.Clock, entry.ContentLine }) { Tag = entry };
                saved.Items.Add(row);
                if (entry.Id == selectId) { row.Selected = true; row.EnsureVisible(); }
            }
            saved.EndUpdate();
            count.Text = saved.Items.Count == 0 ? "Chưa có sự kiện trong năm này." : saved.Items.Count + " sự kiện";
            edit.Enabled = saved.SelectedItems.Count == 1;
        }

        void EditSelected()
        {
            if (saved.SelectedItems.Count != 1) return;
            var entry = (Entry)saved.SelectedItems[0].Tag;
            using (var dialog = new EntryEditor(entry.Day, entry))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK) ApplyEdit(entry, dialog.Result, dialog.Delete);
            }
        }

        bool ApplyEdit(Entry entry, Entry replacement, bool delete)
        {
            var updated = items.Where(item => item.Id != entry.Id).ToList();
            if (!delete) updated.Add(replacement);
            if (!Save(updated)) return false;
            LastChangedDate = delete ? entry.Day : replacement.Day;
            year.Value = LastChangedDate.Value.Year;
            ShowYear(delete ? null : replacement.Id);
            ReadPreview();
            return true;
        }

        bool Save(List<Entry> updated)
        {
            if (!save(updated))
            {
                MessageBox.Show(this, "Không thể lưu sự kiện. Hãy thử lại.", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            items = updated;
            return true;
        }

#if TESTING
        internal bool VerifyBatch()
        {
            input.Text = "11.6.26 Giỗ ông ngoại\n11.8.26 Giỗ bà cố\n23.5.26 Sinh nhật bạn\n" +
                "01/01/2026 Đầu năm\n31.12.26 Cuối năm\n31.2.26 Ngày sai";
            if (import.Enabled || preview.Items.Count != 6 || !rows.Last().Error) return false;
            input.Lines = input.Lines.Take(5).ToArray();
            if (!import.Enabled) return false;
            Import();
            if (year.Value != 2026 || saved.Items.Count != 5 || LastChangedDate != new DateTime(2026, 1, 1)) return false;
            var anniversary = items.Single(item => item.Content == "Giỗ ông ngoại");
            if (anniversary.Day != new DateTime(2026, 6, 11) || anniversary.MinuteOfDay != Entry.DefaultMinuteOfDay ||
                anniversary.Reminder != Entry.DefaultReminder) return false;
            input.Text = "11.6.26 giỗ ông ngoại";
            if (import.Enabled || !rows.Single().Duplicate) return false;
            var updated = new Entry { Id = anniversary.Id, IsEvent = true, Body = "Giỗ ông ngoại (đã sửa)",
                Day = new DateTime(2027, 6, 12), MinuteOfDay = 600, Reminder = 30 };
            return ApplyEdit(anniversary, updated, false) && year.Value == 2027 && saved.Items.Count == 1 &&
                ReferenceEquals(saved.Items[0].Tag, updated) && LastChangedDate == updated.Day;
        }
#endif
    }
}
