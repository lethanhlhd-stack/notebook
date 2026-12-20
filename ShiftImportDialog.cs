using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LichThang
{
    static class CalendarClipboard
    {
        public static Image Read()
        {
            var image = Clipboard.GetImage();
            if (image != null) return image;
            var png = Clipboard.GetData("PNG") as Stream;
            if (png == null) return null;
            using (png)
            using (var decoded = Image.FromStream(png)) return new Bitmap(decoded);
        }
    }

    sealed class ShiftImportDialog : Form
    {
        const string Keep = "Giữ nguyên", Blank = "Trống";
        readonly DateTimePicker period = MainWindow.Picker();
        readonly DataGridView table = new DataGridView();
        readonly PictureBox preview = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill,
            BackColor = Color.White, Cursor = Cursors.Hand };
        readonly Label message = Theme.Label("", 9);
        readonly Button paste = Theme.Button("Dán ảnh"), open = Theme.Button("Mở ảnh…");
        readonly Button apply = Theme.Button("Áp dụng", true);
        readonly Dictionary<DateTime, string> current;
        readonly bool pasteAtStart;
        Bitmap picture;
        ShiftScan scan;
        bool busy, updating;
        public Dictionary<int, string> Changes { get; private set; }
        public DateTime Period { get { return new DateTime(period.Value.Year, period.Value.Month, 1); } }

        public ShiftImportDialog(IEnumerable<ShiftDay> shifts, DateTime initial, bool pasteAtStart)
        {
            this.pasteAtStart = pasteAtStart;
            current = shifts.ToDictionary(shift => shift.Day.Date, shift => shift.Code);
            Text = "Nhập lịch làm việc";
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(960, 620);
            MinimumSize = new Size(700, 470);
            ShowInTaskbar = false;
            BackColor = Theme.Background;
            AutoScaleMode = AutoScaleMode.Dpi;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12),
                ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 144));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            Controls.Add(layout);
            var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            var periodLabel = Theme.Label("Tháng áp dụng", 10, FontStyle.Bold);
            periodLabel.Margin = new Padding(10, 8, 3, 0);
            period.CustomFormat = "MM/yyyy";
            period.ShowUpDown = true;
            period.Value = initial;
            period.Width = 110;
            period.Margin = new Padding(3, 7, 3, 0);
            period.AccessibleName = "Tháng và năm áp dụng";
            controls.Controls.AddRange(new Control[] { paste, open, periodLabel, period });
            layout.Controls.Add(controls, 0, 0);
            preview.AccessibleName = "Ảnh lịch. Bấm vào hàng ca của bạn nếu ảnh có nhiều hàng.";
            layout.Controls.Add(preview, 0, 1);
            message.Dock = DockStyle.Fill;
            message.AutoSize = false;
            message.Margin = new Padding(4, 4, 0, 0);
            layout.Controls.Add(message, 0, 2);

            table.Dock = DockStyle.Fill;
            table.AllowUserToAddRows = table.AllowUserToDeleteRows = table.AllowUserToResizeRows = false;
            table.RowHeadersVisible = false;
            table.AutoGenerateColumns = false;
            table.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            table.BackgroundColor = Color.White;
            table.BorderStyle = BorderStyle.FixedSingle;
            table.RowTemplate.Height = 29;
            table.ColumnHeadersHeight = 32;
            table.SelectionMode = DataGridViewSelectionMode.CellSelect;
            table.MultiSelect = false;
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ngày", FillWeight = 35, ReadOnly = true });
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ca đã lưu", FillWeight = 47, ReadOnly = true });
            var choices = new DataGridViewComboBoxColumn { HeaderText = "Ca áp dụng", FillWeight = 65,
                FlatStyle = FlatStyle.Flat, SortMode = DataGridViewColumnSortMode.NotSortable };
            choices.Items.AddRange(new[] { Keep, Blank }.Concat(Shifts.Codes).Cast<object>().ToArray());
            table.Columns.Add(choices);
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết quả đọc ảnh", FillWeight = 140, ReadOnly = true });
            foreach (DataGridViewColumn column in table.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            layout.Controls.Add(table, 0, 3);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
                Margin = new Padding(0, 5, 0, 0) };
            var cancel = Theme.Button("Hủy");
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            actions.Controls.Add(apply);
            actions.Controls.Add(cancel);
            layout.Controls.Add(actions, 0, 4);

            paste.Click += async delegate { await Paste(); };
            open.Click += async delegate { await OpenImage(); };
            preview.MouseClick += async (sender, e) => {
                var box = ImageBounds();
                if (!busy && scan != null && scan.HasGrid && box.Contains(e.Location))
                    await Read((int)((e.Y - box.Y) * picture.Height / box.Height));
            };
            preview.Paint += (sender, e) => PaintRow(e.Graphics);
            period.ValueChanged += delegate { if (!updating) Fill(); };
            apply.Click += delegate { Commit(); };
            table.CurrentCellDirtyStateChanged += delegate {
                if (table.IsCurrentCellDirty) table.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            table.CellValueChanged += (sender, e) => { if (!updating && e.RowIndex >= 0) ColorChoice(table.Rows[e.RowIndex]); };
            Shown += async delegate { if (this.pasteAtStart) await Paste(); };
            FormClosing += (sender, e) => { if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            Fill();
        }

        void Fill()
        {
            updating = true;
            table.Rows.Clear();
            var month = Period;
            var choices = (DataGridViewComboBoxColumn)table.Columns[2];
            var labels = current.Where(item => item.Key.Year == month.Year && item.Key.Month == month.Month)
                .Select(item => item.Value);
            if (scan != null) labels = labels.Concat(scan.Cells);
            choices.Items.Clear();
            choices.Items.AddRange(new[] { Keep, Blank }.Concat(Shifts.Codes)
                .Concat(labels.Where(Shifts.IsLabel)).Distinct().Cast<object>().ToArray());
            for (int i = 0; i < DateTime.DaysInMonth(month.Year, month.Month); i++)
            {
                var date = month.AddDays(i);
                string saved;
                current.TryGetValue(date, out saved);
                string read = scan == null ? null : scan.Cells[i];
                string warning = scan == null ? null : scan.Warnings[i];
                int index = table.Rows.Add(date.ToString("dd/MM"), saved ?? Blank,
                    read == null ? Keep : read.Length == 0 ? Blank : read,
                    warning ?? (read == null ? "" : read.Length == 0 ? "Ô trống" : "Đã đọc " + read));
                var row = table.Rows[index];
                row.Tag = i + 1;
                if (warning != null) row.Cells[3].Style.ForeColor = Theme.Red;
                ColorChoice(row);
            }
            updating = false;
            if (scan == null)
                message.Text = "Dán ảnh có tháng/năm, hàng số ngày và hàng ca của bạn, hoặc chọn ca trực tiếp trong bảng.";
            else if (!scan.HasGrid)
                message.Text = "Chưa thấy hàng số ngày. Dán ảnh rộng hơn hoặc chọn ca bằng tay.";
            else if (scan.Row.IsEmpty)
                message.Text = scan.RowCount > 0 ? "Bấm vào hàng ca của bạn trên ảnh để đọc." :
                    "Chưa tìm thấy hàng ca. Dán ảnh rõ đường kẻ bảng hoặc chọn ca bằng tay.";
            else if (!scan.Period.HasValue)
                message.Text = "Chưa nhận ra tháng/năm. Kiểm tra ô Tháng áp dụng và kết quả đọc trước khi lưu.";
            else if (scan.Period.Value != Period)
                message.Text = "Ảnh ghi " + scan.Period.Value.ToString("MM/yyyy") + ". Kiểm tra lại tháng bạn chọn trước khi lưu.";
            else message.Text = "Kiểm tra cột Ca áp dụng. Ô khó đọc mặc định giữ nguyên ca đã lưu.";
        }

        static void ColorChoice(DataGridViewRow row)
        {
            string code = row.Cells[2].Value as string;
            row.Cells[2].Style.BackColor = Shifts.Background(code);
            row.Cells[2].Style.ForeColor = code == Keep || code == Blank ? Theme.Ink : Shifts.Foreground(code);
        }

        async Task Paste()
        {
            if (busy) return;
            try
            {
                Image image = CalendarClipboard.Read();
                if (image == null) { message.Text = "Chưa có ảnh trong bộ nhớ tạm. Hãy sao chép ảnh rồi bấm Dán ảnh."; return; }
                using (image) await UseImage(image);
            }
            catch (Exception) { message.Text = "Không lấy được ảnh. Hãy thử lại hoặc bấm Mở ảnh."; }
        }

        async Task OpenImage()
        {
            if (busy) return;
            using (var file = new OpenFileDialog { Filter = "Ảnh (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" })
            {
                if (file.ShowDialog(this) != DialogResult.OK) return;
                try { using (var image = Image.FromFile(file.FileName)) await UseImage(image); }
                catch (Exception) { message.Text = "Không mở được ảnh đã chọn."; }
            }
        }

        async Task UseImage(Image image)
        {
            if ((long)image.Width * image.Height > 18000000)
            {
                message.Text = "Ảnh quá lớn. Hãy cắt ảnh quanh bảng lịch rồi dán lại.";
                return;
            }
            var replacement = new Bitmap(image);
            var old = picture;
            picture = replacement;
            preview.Image = picture;
            if (old != null) old.Dispose();
            scan = null;
            Fill();
            await Read(null);
        }

        async Task Read(int? row)
        {
            busy = true;
            ShowWorking(true);
            message.Text = "Đang đọc ảnh lịch làm việc…";
            try
            {
                using (var image = new Bitmap(picture))
                    scan = await Task.Run(() => new ShiftScanner().Scan(image, row));
                if (!row.HasValue && scan.Period.HasValue)
                {
                    updating = true;
                    period.Value = scan.Period.Value;
                    updating = false;
                }
                Fill();
                preview.Invalidate();
            }
            catch (Exception)
            {
                scan = null;
                Fill();
                message.Text = "Windows không đọc được ảnh này. Bạn có thể chọn ca trực tiếp trong bảng.";
            }
            finally { ShowWorking(false); busy = false; }
        }

        void ShowWorking(bool working)
        {
            paste.Enabled = open.Enabled = period.Enabled = table.Enabled = apply.Enabled = !working;
            UseWaitCursor = working;
        }

        RectangleF ImageBounds()
        {
            if (picture == null || preview.Width == 0 || preview.Height == 0) return RectangleF.Empty;
            float scale = Math.Min((float)preview.Width / picture.Width, (float)preview.Height / picture.Height);
            var size = new SizeF(picture.Width * scale, picture.Height * scale);
            return new RectangleF((preview.Width - size.Width) / 2, (preview.Height - size.Height) / 2, size.Width, size.Height);
        }

        void PaintRow(Graphics graphics)
        {
            if (scan == null || scan.Row.IsEmpty) return;
            var box = ImageBounds();
            float scale = box.Width / picture.Width;
            using (var pen = new Pen(Theme.Green, 2))
                graphics.DrawRectangle(pen, box.Left + scan.Row.Left * scale, box.Top + scan.Row.Top * scale,
                    scan.Row.Width * scale, scan.Row.Height * scale);
        }

        void Commit()
        {
            table.EndEdit();
            var changes = new Dictionary<int, string>();
            foreach (DataGridViewRow row in table.Rows)
            {
                var code = row.Cells[2].Value as string;
                if (code == Blank) changes[(int)row.Tag] = "";
                else if (code != Keep && Shifts.IsLabel(code)) changes[(int)row.Tag] = code;
            }
            if (changes.Count == 0) { message.Text = "Chọn ít nhất một ca hoặc ô trống để áp dụng."; return; }
            Changes = changes;
            DialogResult = DialogResult.OK;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V)) { PasteFromKeyboard(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        async void PasteFromKeyboard() { await Paste(); }

#if TESTING
        internal async Task<bool> VerifySample(Bitmap sample)
        {
            await UseImage(sample);
            var expected = new Dictionary<int, string> {
                { 1, "OD" }, { 3, "D" }, { 4, "N" }, { 7, "D" }, { 8, "AL" }, { 11, "D" }, { 12, "N" },
                { 15, "D" }, { 16, "N" }, { 17, "ON" }, { 19, "D" }, { 20, "N" }, { 22, "OSP" }, { 23, "AL" }, { 24, "N" },
                { 27, "D" }, { 28, "AL" }, { 31, "D" }
            };
            if (Period != new DateTime(2026, 12, 1) || scan == null || scan.RowCount != 1 ||
                table.Rows.Count != 31 || scan.Cells.Any(cell => cell == null)) return false;
            foreach (DataGridViewRow row in table.Rows)
            {
                string value;
                if (!expected.TryGetValue((int)row.Tag, out value)) value = Blank;
                if (!Equals(row.Cells[2].Value, value)) return false;
            }
            Commit();
            string osp;
            return Changes != null && Changes.Count == 31 && Changes.TryGetValue(22, out osp) && osp == "OSP" &&
                Shifts.Apply(new ShiftDay[0], Period, Changes).Single(day => day.Day.Day == 22).Code == "OSP" &&
                Shifts.Background(osp) == Color.White && Shifts.Foreground(osp) == Shifts.Foreground("ON") &&
                Shifts.Foreground("D") == Theme.Ink;
        }
#endif

        protected override void Dispose(bool disposing)
        {
            if (disposing && picture != null) picture.Dispose();
            base.Dispose(disposing);
        }
    }
}
