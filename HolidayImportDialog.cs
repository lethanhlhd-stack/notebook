using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LichThang
{
    sealed class HolidayImportDialog : Form
    {
        readonly NumericUpDown year = new NumericUpDown { Minimum = 1901, Maximum = 2099, Width = 84, AccessibleName = "Năm lịch nghỉ lễ" };
        readonly DataGridView rows = new DataGridView();
        readonly PictureBox preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White };
        readonly Label status = Theme.Label("", 9);
        readonly Button paste = Theme.Button("Dán ảnh"), open = Theme.Button("Mở ảnh…"), save = Theme.Button("Áp dụng", true);
        readonly RowStyle pictureRow = new RowStyle(SizeType.Absolute, 0);
        readonly int? editingYear;
        bool imageMode, busy;
        Bitmap image;
        public List<HolidayDay> Changes { get; private set; }
        public int Year { get { return (int)year.Value; } }
        public int? ReplaceYear { get { return imageMode ? null : editingYear; } }

        public HolidayImportDialog(int initialYear, IEnumerable<HolidayDay> existing, bool pasteAtStart)
        {
            editingYear = pasteAtStart ? (int?)null : initialYear;
            imageMode = pasteAtStart;
            Text = "Lịch nghỉ lễ";
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(890, 660);
            MinimumSize = new Size(670, 520);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Theme.Background;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            layout.RowStyles.Add(pictureRow);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            var caption = Theme.Label("Năm áp dụng", 10, FontStyle.Bold);
            caption.Margin = new Padding(13, 8, 3, 0);
            year.Value = initialYear;
            year.Margin = new Padding(3, 5, 3, 0);
            year.Enabled = imageMode;
            controls.Controls.AddRange(new Control[] { paste, open, caption, year });
            layout.Controls.Add(controls, 0, 0);
            preview.AccessibleName = "Ảnh lịch nghỉ lễ nguồn";
            layout.Controls.Add(preview, 0, 1);
            status.AutoSize = false;
            status.Dock = DockStyle.Fill;
            status.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(status, 0, 2);
            ConfigureGrid();
            layout.Controls.Add(rows, 0, 3);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 3, 0, 0) };
            var cancel = Theme.Button("Hủy");
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            buttons.Controls.AddRange(new Control[] { save, cancel });
            layout.Controls.Add(buttons, 0, 4);
            Controls.Add(layout);
            status.Text = imageMode ? "Dán ảnh có tiêu đề năm và ghi rõ ngày nghỉ lễ, nghỉ bù hoặc làm hoán đổi." :
                "Sửa ngày, nội dung hoặc loại. Bỏ chọn hoặc xóa một dòng để bỏ ngày đó khỏi lịch năm này.";

            if (!imageMode)
                foreach (var day in existing.Where(day => day.Day.Year == initialYear).OrderBy(day => day.Day))
                    AddRow(true, day.Day.ToString("dd/MM", CultureInfo.InvariantCulture), day.Title, day.Kind, "");
            paste.Click += async delegate { await Paste(); };
            open.Click += async delegate { await OpenImage(); };
            save.Click += delegate { Commit(); };
            Shown += async delegate { if (pasteAtStart) await Paste(); };
            FormClosing += (sender, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
        }

        void ConfigureGrid()
        {
            rows.Dock = DockStyle.Fill;
            rows.BackgroundColor = Color.White;
            rows.BorderStyle = BorderStyle.FixedSingle;
            rows.RowTemplate.Height = 27;
            rows.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            rows.MultiSelect = false;
            rows.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Lưu", FillWeight = 33 });
            rows.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày (dd/MM)", FillWeight = 60, MaxInputLength = 10 });
            rows.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên ngày lễ / ghi chú", FillWeight = 175, MaxInputLength = 240 });
            var kind = new DataGridViewComboBoxColumn { HeaderText = "Loại", FillWeight = 111, FlatStyle = FlatStyle.Flat };
            kind.Items.AddRange(Holidays.Labels.Cast<object>().ToArray());
            rows.Columns.Add(kind);
            rows.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kiểm tra", ReadOnly = true, FillWeight = 85 });
            foreach (DataGridViewColumn column in rows.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            rows.DefaultValuesNeeded += (sender, e) => {
                e.Row.Cells[0].Value = true;
                e.Row.Cells[3].Value = Holidays.Labels[0];
            };
            rows.CurrentCellDirtyStateChanged += delegate {
                if (rows.IsCurrentCellDirty && (rows.CurrentCell.ColumnIndex == 0 || rows.CurrentCell.ColumnIndex == 3))
                    rows.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            rows.CellValueChanged += (sender, e) => {
                if (e.RowIndex >= 0 && e.ColumnIndex == 3)
                    SetColor(rows.Rows[e.RowIndex]);
            };
        }

        void AddRow(bool include, string date, string title, HolidayKind kind, string message)
        {
            var row = rows.Rows[rows.Rows.Add(include, date, title, Holidays.Labels[(int)kind], message)];
            SetColor(row);
            if (message.Length != 0) row.Cells[4].Style.ForeColor = Theme.Red;
        }

        static void SetColor(DataGridViewRow row)
        {
            var kind = Array.IndexOf(Holidays.Labels, row.Cells[3].Value as string);
            if (kind >= 0) row.Cells[3].Style.BackColor = Holidays.Background((HolidayKind)kind);
        }

        async Task Paste()
        {
            if (busy) return;
            try
            {
                using (var source = CalendarClipboard.Read())
                {
                    if (source == null) { status.Text = "Chưa có ảnh trong bộ nhớ tạm. Hãy sao chép ảnh hoặc chọn Mở ảnh."; return; }
                    await Read(source);
                }
            }
            catch (Exception) { status.Text = "Không lấy được ảnh. Hãy thử lại hoặc chọn Mở ảnh."; }
        }

        async Task OpenImage()
        {
            if (busy) return;
            using (var dialog = new OpenFileDialog { Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { using (var source = Image.FromFile(dialog.FileName)) await Read(source); }
                catch (Exception) { status.Text = "Không mở được ảnh đã chọn."; }
            }
        }

        async Task Read(Image source)
        {
            if ((long)source.Width * source.Height > 18000000)
            { status.Text = "Ảnh quá lớn. Hãy cắt quanh bảng lịch rồi dán lại."; return; }
            busy = true;
            paste.Enabled = open.Enabled = year.Enabled = rows.Enabled = save.Enabled = false;
            UseWaitCursor = true;
            status.Text = "Đang đọc các ngày trên ảnh…";
            try
            {
                using (var bitmap = new Bitmap(source))
                {
                    var scan = await Task.Run(() => new HolidayScanner().Read(bitmap));
                    if (scan.Items.Count == 0)
                    {
                        status.Text = "Chưa đọc được ngày nào. Dán ảnh rõ hơn, gồm cột ghi ngày và tên dịp lễ.";
                        return;
                    }
                    imageMode = true;
                    Bitmap old = image;
                    image = new Bitmap(bitmap);
                    preview.Image = image;
                    if (old != null) old.Dispose();
                    pictureRow.Height = 155;
                    if (scan.Year.HasValue) year.Value = scan.Year.Value;
                    rows.Rows.Clear();
                    var marked = new HashSet<DateTime>();
                    foreach (var item in scan.Items)
                    {
                        var days = item.Expand(Year).ToList();
                        if (days.Count == 0)
                        {
                            AddRow(false, item.Start.ToString("00") + "/" + item.Month.ToString("00"), item.Text, item.Kind, "Kiểm tra ngày hoặc dải ngày");
                            continue;
                        }
                        foreach (var day in days)
                        {
                            bool duplicate = !marked.Add(day.Day);
                            AddRow(!item.Check && !duplicate, day.Day.ToString("dd/MM", CultureInfo.InvariantCulture), day.Title, day.Kind,
                                duplicate ? "Trùng ngày trong ảnh" : item.Check ? "Cần kiểm tra nội dung" : "");
                        }
                    }
                    status.Text = (scan.Year.HasValue ? "Đọc được năm " + scan.Year.Value + ". " : "Chưa nhận ra năm. Hãy kiểm tra Năm áp dụng. ") +
                        "Sửa nội dung nếu cần và đánh dấu Lưu cho các ngày muốn cập nhật.";
                }
            }
            catch (Exception)
            {
                status.Text = "Windows không đọc được ảnh này. Bạn có thể thêm hoặc sửa các dòng trong bảng.";
            }
            finally
            {
                busy = false;
                paste.Enabled = open.Enabled = rows.Enabled = save.Enabled = true;
                year.Enabled = imageMode;
                UseWaitCursor = false;
            }
        }

        void Commit()
        {
            rows.EndEdit();
            var chosen = new List<HolidayDay>();
            var dates = new HashSet<DateTime>();
            foreach (DataGridViewRow row in rows.Rows)
            {
                var checkedValue = row.Cells[0].Value as bool?;
                if (row.IsNewRow || checkedValue == false) continue;
                string text = Convert.ToString(row.Cells[1].Value, CultureInfo.InvariantCulture).Trim().Replace('.', '/');
                string title = Convert.ToString(row.Cells[2].Value, CultureInfo.InvariantCulture).Trim();
                if (text.Length == 0 && title.Length == 0) continue;
                int kind = Array.IndexOf(Holidays.Labels, row.Cells[3].Value as string);
                DateTime day;
                if (kind < 0 || title.Length == 0 || title.Length > 240 ||
                    !DateTime.TryParseExact(text + "/" + Year, "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                {
                    status.Text = "Kiểm tra ngày, tên hoặc loại ở dòng " + (row.Index + 1) + ".";
                    return;
                }
                if (!dates.Add(day)) { status.Text = "Ngày " + text + " xuất hiện hai lần. Hãy bỏ chọn một dòng."; return; }
                chosen.Add(new HolidayDay { Day = day.Date, Title = title, Kind = (HolidayKind)kind });
            }
            if (chosen.Count == 0 && imageMode)
            { status.Text = "Chọn ít nhất một ngày để áp dụng."; return; }
            if (chosen.Count == 0 && rows.Rows.Count > 0 &&
                MessageBox.Show(this, "Bỏ tất cả các ngày lễ đã lưu của năm " + Year + "?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Changes = chosen;
            DialogResult = DialogResult.OK;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) && !rows.IsCurrentCellInEditMode) { PasteFromKeyboard(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        async void PasteFromKeyboard() { await Paste(); }

#if TESTING
        internal async Task<bool> VerifySample(Bitmap source)
        {
            await Read(source);
            if (Year != 2026 || rows.Rows.Count != 19) return false;
            Commit();
            return Changes != null && Changes.Count == 18 &&
                Changes.Single(day => day.Day == new DateTime(2026, 8, 22)).Kind == HolidayKind.Workday &&
                Changes.Single(day => day.Day == new DateTime(2026, 8, 31)).Kind == HolidayKind.DayOff &&
                Changes.Single(day => day.Day == new DateTime(2026, 4, 27)).Kind == HolidayKind.DayOff &&
                Changes.Count(day => day.Day.Month == 2 && day.Title == "Tết Nguyên Đán") == 5 &&
                Changes.Count(day => day.Day.Month == 9 && day.Title == "Quốc khánh Việt Nam") == 2;
        }
#endif

        protected override void Dispose(bool disposing)
        {
            if (disposing && image != null) image.Dispose();
            base.Dispose(disposing);
        }
    }
}
