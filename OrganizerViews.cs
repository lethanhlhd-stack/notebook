using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace LichThang
{
    sealed class SectionFrame : Panel
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (ClientSize.Width > 1 && ClientSize.Height > 1)
                using (var border = new Pen(Color.FromArgb(169, 190, 180)))
                    e.Graphics.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
    }

    public enum PlanStatus { Pending, InProgress, Done }

    public sealed class PlanTask
    {
        public string Id = Guid.NewGuid().ToString("N");
        public DateTime Period;
        public bool Monthly;
        public string Name = "";
        public PlanStatus Status;
        public bool Bold;
        public bool Italic;
        public int TextColor;

        internal PlanTask Edit(string name, PlanStatus status)
        {
            return new PlanTask { Id = Id, Period = Period, Monthly = Monthly, Name = name, Status = status,
                Bold = Bold, Italic = Italic, TextColor = TextColor };
        }
    }

    public sealed class NotebookEntry
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "";
        public string Body = "";
        public string RichBody = "";

        public override string ToString() { return Name; }

        internal NotebookEntry Edit(string name, string body, string richBody = null)
        {
            return new NotebookEntry { Id = Id, Name = name, Body = body, RichBody = richBody ?? RichBody };
        }
    }

    static class OrganizerUi
    {
        public static FlowLayoutPanel Toolbar()
        {
            return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
        }

        public static Color? ChooseTextColor(IWin32Window owner, Color initial)
        {
            using (var dialog = new ColorDialog { FullOpen = true, Color = initial })
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Color : (Color?)null;
        }

        public static Label Status()
        {
            return new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft };
        }

        public static bool Save<T>(IWin32Window owner, Store<T> store, List<T> updated)
        {
            try
            {
                store.Save(updated);
                return true;
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, "Không lưu được dữ liệu.\n" + error.Message, Program.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        public static string AskName(IWin32Window owner, string caption, string previous)
        {
            using (var dialog = new Form { Text = caption, ClientSize = new Size(400, 114),
                Font = new Font("Segoe UI", 10), BackColor = Theme.Background, ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false, MinimizeBox = false })
            {
                var input = new TextBox { Text = previous ?? "", MaxLength = 160, Dock = DockStyle.Top, AccessibleName = "Tên" };
                var layout = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
                var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 39, FlowDirection = FlowDirection.RightToLeft };
                var ok = Theme.Button("Lưu", true);
                var cancel = Theme.Button("Hủy");
                cancel.DialogResult = DialogResult.Cancel;
                actions.Controls.AddRange(new Control[] { ok, cancel });
                layout.Controls.Add(actions);
                layout.Controls.Add(input);
                dialog.Controls.Add(layout);
                dialog.AcceptButton = ok;
                dialog.CancelButton = cancel;
                ok.Enabled = !string.IsNullOrWhiteSpace(input.Text);
                input.TextChanged += delegate { ok.Enabled = !string.IsNullOrWhiteSpace(input.Text); };
                ok.Click += delegate { dialog.DialogResult = DialogResult.OK; };
                dialog.Shown += delegate { input.Focus(); input.SelectAll(); };
                return dialog.ShowDialog(owner) == DialogResult.OK ? input.Text.Trim() : null;
            }
        }

        public static bool ConfirmDelete(IWin32Window owner, string title, string name)
        {
            return MessageBox.Show(owner, "Xóa “" + name + "”?", title, MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
    }

    sealed class PlanView : UserControl
    {
        static readonly string[] StatusNames = { "Chưa làm", "Đang làm", "Đã xong" };
        readonly Store<PlanTask> store;
        readonly DateTimePicker date = MainWindow.Picker();
        readonly Button daily = Theme.Button("Trong ngày"), monthly = Theme.Button("Trong tháng");
        readonly DataGridView grid = new DataGridView();
        readonly Button add = Theme.Button("Thêm công việc", true), rename = Theme.Button("Đổi tên"), delete = Theme.Button("Xóa");
        readonly Button bold = Theme.Button("Đậm"), italic = Theme.Button("Nghiêng"), color = Theme.Button("Màu chữ");
        readonly Label status = OrganizerUi.Status();
        static readonly Font BoldNameFont = new Font("Segoe UI", 10, FontStyle.Bold);
        static readonly Font ItalicNameFont = new Font("Segoe UI", 10, FontStyle.Italic);
        static readonly Font BoldItalicNameFont = new Font("Segoe UI", 10, FontStyle.Bold | FontStyle.Italic);
        List<PlanTask> tasks;
        bool refreshing, available, monthlyScope;
        DateTime Period { get { return monthlyScope ? new DateTime(date.Value.Year, date.Value.Month, 1) : date.Value.Date; } }
        PlanTask Selected { get { return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as PlanTask; } }

        public PlanView(Store<PlanTask> store, DateTime initial)
        {
            this.store = store;
            Dock = DockStyle.Fill;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(0) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            var toolbar = OrganizerUi.Toolbar();
            date.Margin = new Padding(6, 6, 8, 0);
            date.Width = 134;
            date.Value = initial;
            toolbar.Controls.AddRange(new Control[] { daily, monthly, date, add, rename, delete });
            layout.Controls.Add(toolbar, 0, 0);
            var formatting = OrganizerUi.Toolbar();
            formatting.Controls.AddRange(new Control[] { bold, italic, color });
            layout.Controls.Add(formatting, 0, 1);
            layout.Controls.Add(grid, 0, 2);
            layout.Controls.Add(status, 0, 3);
            Controls.Add(layout);

            grid.Dock = DockStyle.Fill;
            grid.BackgroundColor = Color.White;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.RowTemplate.Height = 32;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.AccessibleName = "Bảng kế hoạch";
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STT", Width = 70, ReadOnly = true });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên công việc", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
            var state = new DataGridViewComboBoxColumn { HeaderText = "Trạng thái", Width = 170, FlatStyle = FlatStyle.Flat };
            state.Items.AddRange(StatusNames.Cast<object>().ToArray());
            grid.Columns.Add(state);
            foreach (DataGridViewColumn column in grid.Columns) column.SortMode = DataGridViewColumnSortMode.NotSortable;
            grid.CurrentCellDirtyStateChanged += delegate {
                if (grid.IsCurrentCellDirty && !refreshing) grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            grid.CellValueChanged += OnStatusChanged;
            grid.CurrentCellChanged += delegate { UpdateButtons(); };
            bold.Click += delegate { ToggleNameStyle(FontStyle.Bold); };
            italic.Click += delegate { ToggleNameStyle(FontStyle.Italic); };
            color.Click += delegate { ChangeNameColor(); };
            daily.Click += delegate { SetScope(false); };
            monthly.Click += delegate { SetScope(true); };
            date.ValueChanged += delegate { RefreshTasks(); };
            add.Click += delegate {
                var name = OrganizerUi.AskName(this, "Thêm công việc", null);
                if (name != null) AddTask(name);
            };
            rename.Click += delegate {
                var current = Selected;
                if (current == null) return;
                var name = OrganizerUi.AskName(this, "Đổi tên công việc", current.Name);
                if (name != null && EditTask(current, name, current.Status)) RefreshTasks(current.Id);
            };
            delete.Click += delegate {
                var current = Selected;
                if (current != null && OrganizerUi.ConfirmDelete(this, "Xóa công việc", current.Name))
                    Save(tasks.Where(task => task.Id != current.Id).ToList(), null);
            };
            try { tasks = store.Load(); available = true; }
            catch (Exception error)
            {
                tasks = new List<PlanTask>();
                status.Text = "Không mở được dữ liệu kế hoạch. " + error.Message;
                toolbar.Enabled = formatting.Enabled = grid.Enabled = false;
            }
            SetScope(false);
        }

        public void SetDate(DateTime day) { date.Value = day.Date; }

        void SetScope(bool showMonth)
        {
            monthlyScope = showMonth;
            Theme.SetNavigationState(daily, !showMonth);
            Theme.SetNavigationState(monthly, showMonth);
            date.AccessibleName = showMonth ? "Tháng và năm kế hoạch" : "Ngày kế hoạch";
            date.CustomFormat = showMonth ? "MM/yyyy" : "dd/MM/yyyy";
            date.ShowUpDown = showMonth;
            RefreshTasks();
        }

        void AddTask(string name)
        {
            var task = new PlanTask { Period = Period, Monthly = monthlyScope, Name = name };
            Save(tasks.Concat(new[] { task }).ToList(), task.Id);
        }

        bool EditTask(PlanTask task, string name, PlanStatus state)
        {
            var updated = task.Edit(name, state);
            if (!OrganizerUi.Save(this, store, tasks.Select(item => item.Id == task.Id ? updated : item).ToList())) return false;
            tasks[tasks.FindIndex(item => item.Id == task.Id)] = updated;
            return true;
        }

        void ToggleNameStyle(FontStyle style)
        {
            var task = Selected;
            if (task == null) return;
            var updated = task.Edit(task.Name, task.Status);
            if (style == FontStyle.Bold) updated.Bold = !updated.Bold;
            else updated.Italic = !updated.Italic;
            SaveNameFormat(updated);
        }

        void ChangeNameColor()
        {
            var task = Selected;
            if (task == null) return;
            var chosen = OrganizerUi.ChooseTextColor(this, NameColor(task));
            if (!chosen.HasValue) return;
            var updated = task.Edit(task.Name, task.Status);
            updated.TextColor = chosen.Value.ToArgb();
            SaveNameFormat(updated);
        }

        void SaveNameFormat(PlanTask task)
        {
            Save(tasks.Select(item => item.Id == task.Id ? task : item).ToList(), task.Id);
        }

        static Color NameColor(PlanTask task) { return task.TextColor == 0 ? Theme.Ink : Color.FromArgb(task.TextColor); }

        void StyleName(DataGridViewCell cell, PlanTask task)
        {
            cell.Style.Font = task.Bold ? (task.Italic ? BoldItalicNameFont : BoldNameFont) :
                (task.Italic ? ItalicNameFont : grid.Font);
            cell.Style.ForeColor = cell.Style.SelectionForeColor = NameColor(task);
            cell.Style.SelectionBackColor = Theme.Pale;
        }

        void OnStatusChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (refreshing || e.RowIndex < 0 || e.ColumnIndex != 2) return;
            var row = grid.Rows[e.RowIndex];
            var task = row.Tag as PlanTask;
            int choice = Array.IndexOf(StatusNames, row.Cells[2].Value as string);
            if (task == null || choice < 0 || choice == (int)task.Status) return;
            if (EditTask(task, task.Name, (PlanStatus)choice))
                row.Tag = tasks.First(item => item.Id == task.Id);
            else
            {
                refreshing = true;
                row.Cells[2].Value = StatusNames[(int)task.Status];
                refreshing = false;
            }
            UpdateStatus();
        }

        void Save(List<PlanTask> updated, string selectedId)
        {
            if (!OrganizerUi.Save(this, store, updated)) return;
            tasks = updated;
            RefreshTasks(selectedId);
        }

        void RefreshTasks(string selectedId = null)
        {
            if (!available) return;
            refreshing = true;
            grid.CancelEdit();
            grid.Rows.Clear();
            var period = Period;
            var visible = tasks.Where(task => task.Monthly == monthlyScope && task.Period.Date == period).ToList();
            foreach (var task in visible)
            {
                var row = grid.Rows[grid.Rows.Add(grid.Rows.Count + 1, task.Name, StatusNames[(int)task.Status])];
                row.Tag = task;
                StyleName(row.Cells[1], task);
                if (task.Id == selectedId) grid.CurrentCell = row.Cells[1];
            }
            refreshing = false;
            UpdateButtons();
            UpdateStatus();
        }

        void UpdateButtons()
        {
            var task = Selected;
            rename.Enabled = delete.Enabled = bold.Enabled = italic.Enabled = color.Enabled = task != null;
            Theme.SetNavigationState(bold, task != null && task.Bold);
            Theme.SetNavigationState(italic, task != null && task.Italic);
        }

        void UpdateStatus()
        {
            int done = grid.Rows.Cast<DataGridViewRow>().Count(row => ((PlanTask)row.Tag).Status == PlanStatus.Done);
            status.Text = grid.Rows.Count == 0 ? "Chưa có công việc." : done + "/" + grid.Rows.Count + " công việc đã xong";
        }

#if TESTING
        internal bool VerifyChanges()
        {
            AddTask("Việc trong ngày");
            bold.PerformClick();
            italic.PerformClick();
            var formatted = Selected.Edit(Selected.Name, Selected.Status);
            formatted.TextColor = Color.Crimson.ToArgb();
            SaveNameFormat(formatted);
            grid.Rows[0].Cells[2].Value = StatusNames[(int)PlanStatus.InProgress];
            var dailyTask = (PlanTask)grid.Rows[0].Tag;
            if (!EditTask(dailyTask, "Việc đã đổi tên", dailyTask.Status)) return false;
            monthly.PerformClick();
            if (grid.Rows.Count != 0) return false;
            AddTask("Việc trong tháng");
            grid.Rows[0].Cells[2].Value = StatusNames[(int)PlanStatus.Done];
            var monthlyTask = (PlanTask)grid.Rows[0].Tag;
            AddTask("Việc cần xóa");
            Save(tasks.Where(task => task.Id != Selected.Id).ToList(), null);
            daily.PerformClick();
            var saved = store.Load();
            if (grid.Rows.Count != 1) return false;
            var name = grid.Rows[0].Cells[1];
            return name.Value.Equals("Việc đã đổi tên") && name.Style.Font.Bold && name.Style.Font.Italic &&
                name.Style.ForeColor.ToArgb() == Color.Crimson.ToArgb() &&
                saved.Count == 2 && saved.Any(task => task.Id == monthlyTask.Id && task.Monthly && task.Status == PlanStatus.Done) &&
                saved.Any(task => !task.Monthly && task.Status == PlanStatus.InProgress &&
                    task.Bold && task.Italic && task.TextColor == Color.Crimson.ToArgb());
        }
#endif
    }

    sealed class NotebookView : UserControl
    {
        static readonly string ReadingFamily = FontFamily.Families.Any(family => family.Name == "Calibri") ? "Calibri" : "Segoe UI";
        readonly Store<NotebookEntry> store;
        readonly TextBox search = new TextBox { Width = 226, Font = new Font(ReadingFamily, 12),
            AccessibleName = "Tìm theo tên hoặc nội dung ghi chú" };
        readonly ListBox list = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed, AccessibleName = "Danh sách ghi chú" };
        readonly RichTextBox body = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.White,
            ForeColor = Theme.Ink, BorderStyle = BorderStyle.None, Font = new Font(ReadingFamily, 14),
            ScrollBars = RichTextBoxScrollBars.Vertical, HideSelection = false, DetectUrls = false,
            AccessibleName = "Nội dung ghi chú" };
        static readonly Font NoteNameFont = new Font(ReadingFamily, 14, FontStyle.Bold);
        readonly Label title = new Label { Font = new Font(ReadingFamily, 19, FontStyle.Bold), ForeColor = Theme.Ink }, status = OrganizerUi.Status();
        readonly Button add = Theme.Button("Thêm ghi chú", true), rename = Theme.Button("Đổi tên"),
            delete = Theme.Button("Xóa"), edit = Theme.Button("Chỉnh sửa", true),
            save = Theme.Button("Lưu", true), cancel = Theme.Button("Hủy");
        readonly Button bold = Theme.Button("Đậm"), italic = Theme.Button("Nghiêng"), color = Theme.Button("Màu chữ");
        List<NotebookEntry> notes;
        NotebookEntry active;
        string originalRtf;
        bool refreshing;

        // Rich Edit can change one effect across a mixed selection without rewriting its other attributes.
        const int GetCharacterFormat = 0x043A, SetCharacterFormat = 0x0444, SelectionFormat = 1;
        const int BoldEffect = 1, ItalicEffect = 2;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CharacterFormat
        {
            public int Size, Mask, Effects, Height, Offset, TextColor;
            public byte CharacterSet, PitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string FaceName;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr options, ref CharacterFormat format);

        public NotebookView(Store<NotebookEntry> store)
        {
            this.store = store;
            Dock = DockStyle.Fill;
            Margin = new Padding(0);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            var toolbar = OrganizerUi.Toolbar();
            var searchLabel = Theme.Label("Tìm ghi chú", 10, FontStyle.Bold);
            searchLabel.Margin = new Padding(3, 8, 3, 0);
            search.Margin = new Padding(3, 6, 10, 0);
            toolbar.Controls.AddRange(new Control[] { searchLabel, search, add, rename, delete });
            layout.Controls.Add(toolbar, 0, 0);

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            var sidebar = new SectionFrame { Dock = DockStyle.Fill, BackColor = Color.White,
                Margin = new Padding(0, 0, 8, 0), Padding = new Padding(1, 4, 1, 4) };
            list.ItemHeight = NoteNameFont.Height + 16;
            list.DrawItem += DrawNote;
            sidebar.Controls.Add(list);
            split.Controls.Add(sidebar, 0, 0);
            var editor = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12),
                Margin = new Padding(0), ColumnCount = 1, RowCount = 3 };
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            title.AutoSize = false;
            title.Dock = DockStyle.Fill;
            title.AutoEllipsis = true;
            editor.Controls.Add(title, 0, 0);
            var writingSurface = new SectionFrame { Dock = DockStyle.Fill, BackColor = Color.White,
                Padding = new Padding(11, 9, 9, 9), Margin = new Padding(0, 0, 0, 5) };
            writingSurface.Controls.Add(body);
            editor.Controls.Add(writingSurface, 0, 1);
            var actions = OrganizerUi.Toolbar();
            actions.FlowDirection = FlowDirection.RightToLeft;
            actions.Controls.AddRange(new Control[] { edit, save, cancel });
            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166));
            var formatting = OrganizerUi.Toolbar();
            formatting.Controls.AddRange(new Control[] { bold, italic, color });
            footer.Controls.Add(formatting, 0, 0);
            footer.Controls.Add(actions, 1, 0);
            editor.Controls.Add(footer, 0, 2);
            var readingFrame = new SectionFrame { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(1) };
            readingFrame.Controls.Add(editor);
            split.Controls.Add(readingFrame, 1, 0);
            layout.Controls.Add(split, 0, 1);
            layout.Controls.Add(status, 0, 2);
            Controls.Add(layout);

            search.TextChanged += delegate {
                if (!refreshing && SaveDraft()) RefreshList(active == null ? null : active.Id);
            };
            list.SelectedIndexChanged += delegate {
                if (refreshing) return;
                var chosen = list.SelectedItem as NotebookEntry;
                if (active != null && chosen != null && active.Id == chosen.Id) return;
                if (SaveDraft()) ShowNote(chosen);
                else SelectListItem(active == null ? null : active.Id);
            };
            edit.Click += delegate { BeginEdit(); };
            bold.Click += delegate { ToggleTextStyle(BoldEffect); };
            italic.Click += delegate { ToggleTextStyle(ItalicEffect); };
            color.Click += delegate { ChangeTextColor(); };
            body.SelectionChanged += delegate { UpdateFormattingButtons(); };
            save.Click += delegate { SaveDraft(); };
            cancel.Click += delegate { ShowNote(active); };
            add.Click += delegate {
                if (!SaveDraft()) return;
                var name = OrganizerUi.AskName(this, "Thêm ghi chú", null);
                if (name != null) AddNote(name);
            };
            rename.Click += delegate {
                if (active == null || !SaveDraft()) return;
                var name = OrganizerUi.AskName(this, "Đổi tên ghi chú", active.Name);
                if (name != null && SaveNote(active.Edit(name, active.Body))) RefreshList(active.Id);
            };
            delete.Click += delegate {
                if (active != null && OrganizerUi.ConfirmDelete(this, "Xóa ghi chú", active.Name))
                    DeleteNote();
            };
            try { notes = store.Load(); RefreshList(null); }
            catch (Exception error)
            {
                notes = new List<NotebookEntry>();
                status.Text = "Không mở được dữ liệu ghi chú. " + error.Message;
                toolbar.Enabled = editor.Enabled = list.Enabled = false;
            }
        }

        void AddNote(string name)
        {
            var note = new NotebookEntry { Name = name };
            if (!SaveNote(note)) return;
            refreshing = true;
            search.Clear();
            refreshing = false;
            RefreshList(note.Id);
            edit.Focus();
        }

        void BeginEdit()
        {
            if (active == null || !body.ReadOnly) return;
            originalRtf = body.Rtf;
            body.ReadOnly = false;
            UpdateButtons();
            status.Text = "Đang chỉnh sửa ghi chú.";
            body.Focus();
            body.Select(body.TextLength, 0);
        }

        CharacterFormat SelectionEffects()
        {
            var format = new CharacterFormat { Size = Marshal.SizeOf(typeof(CharacterFormat)) };
            SendMessage(body.Handle, GetCharacterFormat, new IntPtr(SelectionFormat), ref format);
            return format;
        }

        void ToggleTextStyle(int effect)
        {
            if (body.ReadOnly) return;
            var current = SelectionEffects();
            var format = new CharacterFormat { Size = current.Size, Mask = effect,
                Effects = (current.Mask & current.Effects & effect) != 0 ? 0 : effect };
            SendMessage(body.Handle, SetCharacterFormat, new IntPtr(SelectionFormat), ref format);
            UpdateFormattingButtons();
            body.Focus();
        }

        void ChangeTextColor()
        {
            if (body.ReadOnly) return;
            int start = body.SelectionStart, length = body.SelectionLength;
            var initial = body.SelectionColor;
            var chosen = OrganizerUi.ChooseTextColor(this, initial.IsEmpty ? Theme.Ink : initial);
            body.Select(start, length);
            if (chosen.HasValue) body.SelectionColor = chosen.Value;
            body.Focus();
        }

        void UpdateFormattingButtons()
        {
            if (body.ReadOnly) return;
            var current = SelectionEffects();
            int effects = current.Mask & current.Effects;
            Theme.SetNavigationState(bold, (effects & BoldEffect) != 0);
            Theme.SetNavigationState(italic, (effects & ItalicEffect) != 0);
        }

        void DrawNote(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= list.Items.Count) return;
            var note = (NotebookEntry)list.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var background = new SolidBrush(selected ? Theme.Pale : Color.White))
                e.Graphics.FillRectangle(background, e.Bounds);
            if (selected)
                using (var accent = new SolidBrush(Theme.Green))
                    e.Graphics.FillRectangle(accent, e.Bounds.X, e.Bounds.Y, 3, e.Bounds.Height);
            using (var separator = new Pen(Theme.Pale))
                e.Graphics.DrawLine(separator, e.Bounds.Left + 10, e.Bounds.Bottom - 1, e.Bounds.Right - 10, e.Bounds.Bottom - 1);
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
            var nameBounds = new Rectangle(e.Bounds.X + 12, e.Bounds.Y,
                Math.Max(1, e.Bounds.Width - 24), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, note.Name, NoteNameFont, nameBounds, Theme.Ink, flags);
            if (selected) e.DrawFocusRectangle();
        }

        void DeleteNote()
        {
            var updated = notes.Where(note => note.Id != active.Id).ToList();
            if (!OrganizerUi.Save(this, store, updated)) return;
            notes = updated;
            RefreshList(null);
        }

        bool SaveNote(NotebookEntry updated)
        {
            var next = notes.Select(note => note.Id == updated.Id ? updated : note).ToList();
            if (!next.Any(note => note.Id == updated.Id)) next.Add(updated);
            if (!OrganizerUi.Save(this, store, next)) return false;
            notes = next;
            if (active != null && active.Id == updated.Id) active = updated;
            return true;
        }

        public bool SaveDraft()
        {
            if (active == null || body.ReadOnly) return true;
            string rtf = body.Rtf;
            bool changed = rtf != originalRtf;
            if (changed && !SaveNote(active.Edit(active.Name, body.Text, rtf))) return false;
            string id = active.Id;
            body.ReadOnly = true;
            if (changed)
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    if (((NotebookEntry)list.Items[i]).Id != id) continue;
                    int selection = list.SelectedIndex;
                    refreshing = true;
                    list.Items[i] = active;
                    list.SelectedIndex = selection;
                    refreshing = false;
                    break;
                }
                list.Invalidate();
            }
            UpdateButtons();
            status.Text = changed ? "Đã lưu nội dung." : "Đang xem ghi chú.";
            return true;
        }

        void SelectListItem(string id)
        {
            refreshing = true;
            list.SelectedItem = list.Items.Cast<NotebookEntry>().FirstOrDefault(item => item.Id == id);
            refreshing = false;
        }

        void RefreshList(string id)
        {
            string term = SearchText(search.Text.Trim());
            var matching = notes.Where(note => term.Length == 0 ||
                SearchText(note.Name).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                SearchText(note.Body).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(note => note.Name, StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), true)).ToArray();
            refreshing = true;
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(matching);
            list.EndUpdate();
            SelectListItem(matching.Any(note => note.Id == id) ? id : matching.Select(note => note.Id).FirstOrDefault());
            ShowNote(list.SelectedItem as NotebookEntry);
        }

        static string SearchText(string text)
        {
            return new string(text.Normalize(NormalizationForm.FormD)
                .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                .ToArray()).Replace('đ', 'd').Replace('Đ', 'D');
        }

        void ShowNote(NotebookEntry note)
        {
            refreshing = true;
            active = note == null ? null : notes.First(item => item.Id == note.Id);
            title.Text = active == null ? "Chọn ghi chú" : active.Name;
            body.ReadOnly = true;
            body.Clear();
            body.SelectionFont = body.Font;
            body.SelectionColor = Theme.Ink;
            body.SelectedText = active == null ? "" : active.Body;
            if (active != null && !string.IsNullOrEmpty(active.RichBody))
            {
                try { body.Rtf = active.RichBody; }
                catch (ArgumentException) { body.Text = active.Body; }
            }
            body.Select(0, 0);
            body.Enabled = active != null;
            refreshing = false;
            status.Text = list.Items.Count == 0 ? (search.Text.Trim().Length > 0 ? "Không tìm thấy ghi chú." : "Chưa có ghi chú.") :
                list.Items.Count + " ghi chú";
            UpdateButtons();
        }

        void UpdateButtons()
        {
            rename.Enabled = delete.Enabled = active != null;
            bool editing = active != null && !body.ReadOnly;
            edit.Visible = active != null && !editing;
            save.Visible = cancel.Visible = bold.Visible = italic.Visible = color.Visible = editing;
            UpdateFormattingButtons();
        }

#if TESTING
        internal bool VerifyChanges()
        {
            AddNote("Quy tắc Bảo Việt");
            if (!body.ReadOnly) return false;
            edit.PerformClick();
            if (body.ReadOnly) return false;
            body.Text = "Nội dung hủy";
            cancel.PerformClick();
            if (!body.ReadOnly || body.Text.Length != 0) return false;
            edit.PerformClick();
            const string sample = "Nội dung cần tìm lại";
            body.Text = sample;
            if (!SaveDraft() || !body.ReadOnly) return false;
            BeginEdit();
            body.Select(0, 3);
            body.SelectionColor = Color.Crimson;
            bold.PerformClick();
            body.Select(0, 8);
            italic.PerformClick();
            if (!SaveDraft() || !body.ReadOnly || !SaveNote(active.Edit("Quy tắc đã sửa", active.Body))) return false;
            RefreshList(active.Id);
            AddNote("Ghi chú tạm");
            if (!SaveNote(active.Edit(active.Name, "Nội dung cũ"))) return false;
            ShowNote(active);
            body.Select(0, body.TextLength);
            if (body.Text != "Nội dung cũ" || !body.ReadOnly || body.SelectionFont == null ||
                body.SelectionFont.Style != FontStyle.Regular || body.SelectionColor.ToArgb() != Theme.Ink.ToArgb()) return false;
            DeleteNote();
            search.Text = "noi dung";
            var saved = store.Load().Single();
            ShowNote(saved);
            body.Select(0, 3);
            if (body.SelectionFont == null || !body.SelectionFont.Bold || !body.SelectionFont.Italic ||
                body.SelectionColor.ToArgb() != Color.Crimson.ToArgb()) return false;
            body.Select(4, 4);
            if (body.SelectionFont == null || body.SelectionFont.Bold || !body.SelectionFont.Italic) return false;
            body.Select(9, 3);
            if (body.SelectionFont == null || body.SelectionFont.Italic) return false;
            body.Select(0, 0);
            return list.Items.Count == 1 && saved.Name == "Quy tắc đã sửa" && saved.Body == sample;
        }

        internal void PrepareCloseTest() { BeginEdit(); body.Text = "Nội dung lưu khi đóng"; }
#endif
    }
}
