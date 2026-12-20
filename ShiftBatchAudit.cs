using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using LichThang;

static class ShiftBatchAudit
{
    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var month = new DateTime(2026, 12, 1);
        var boundaries = new[] { 78, 103, 129, 154, 179, 205, 230, 254, 279, 304, 330, 354, 379, 404, 429 };
        var useImage = typeof(ShiftImportDialog).GetMethod("UseImage", BindingFlags.NonPublic | BindingFlags.Instance);
        var read = typeof(ShiftImportDialog).GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Instance);
        var commit = typeof(ShiftImportDialog).GetMethod("Commit", BindingFlags.NonPublic | BindingFlags.Instance);
        var scanField = typeof(ShiftImportDialog).GetField("scan", BindingFlags.NonPublic | BindingFlags.Instance);
        using (var image = new Bitmap(args[0]))
        using (var report = new StreamWriter(Path.Combine(args[1], "actual.txt")))
        {
            boundaries[boundaries.Length - 1] = image.Height;
            for (int i = 0; i + 1 < boundaries.Length; i++)
            {
                string stem = Path.Combine(args[1], (i + 1).ToString("00"));
                var height = boundaries[i + 1] - boundaries[i];
                using (var cropped = new Bitmap(image.Width, boundaries[0] + height))
                using (var header = image.Clone(new Rectangle(0, 0, image.Width, boundaries[0]), image.PixelFormat))
                using (var row = image.Clone(new Rectangle(0, boundaries[i], image.Width, height), image.PixelFormat))
                using (var dialog = new ShiftImportDialog(new ShiftDay[0], month, false))
                {
                    using (var g = Graphics.FromImage(cropped))
                    {
                        g.DrawImageUnscaled(header, 0, 0);
                        g.DrawImageUnscaled(row, 0, boundaries[0]);
                    }
                    cropped.Save(stem + ".png", System.Drawing.Imaging.ImageFormat.Png);
                    dialog.Opacity = 0;
                    dialog.Show();
                    Wait((Task)useImage.Invoke(dialog, new object[] { cropped }));
                    var scan = (ShiftScan)scanField.GetValue(dialog);
                    if (scan != null && scan.HasGrid && scan.Row.IsEmpty)
                    {
                        Wait((Task)read.Invoke(dialog, new object[] { (int?)(boundaries[0] + height / 2) }));
                        scan = (ShiftScan)scanField.GetValue(dialog);
                    }
                    commit.Invoke(dialog, new object[0]);
                    if (dialog.Period != month || dialog.Changes == null || scan == null)
                    {
                        report.WriteLine("{0}|{1}", i + 1, "IMPORT FAILED");
                        continue;
                    }
                    var store = new Store<ShiftDay>(stem + ".xml");
                    store.Save(Shifts.Apply(new ShiftDay[0], dialog.Period, dialog.Changes));
                    var saved = store.Load().ToDictionary(shift => shift.Day.Day, shift => shift.Code);
                    report.WriteLine("{0}|{1}", i + 1, string.Join(",", Enumerable.Range(1, 31)
                        .Select(day => saved.ContainsKey(day) ? saved[day] : dialog.Changes.ContainsKey(day) ? "." : "?")));
                    report.WriteLine("warnings|{0}", string.Join("|", scan.Warnings.Select((warning, index) =>
                        warning == null ? null : (index + 1) + ":" + warning).Where(warning => warning != null)));
                }
                report.Flush();
            }
        }
    }

    static void Wait(Task task)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && clock.Elapsed.TotalSeconds < 25)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        if (!task.IsCompleted) throw new TimeoutException();
        task.GetAwaiter().GetResult();
    }
}
