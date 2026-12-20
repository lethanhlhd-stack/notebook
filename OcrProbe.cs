using System;
using System.Drawing;
using LichThang;

static class OcrProbe
{
    static int Main(string[] args)
    {
        using (var bitmap = new Bitmap(args[0]))
        {
            var result = new ShiftScanner().Scan(bitmap, args.Length > 1 ? (int?)int.Parse(args[1]) : null);
            Console.WriteLine("{0} x={1} pitch={2} head={3} candidates={4} row={5}", result.Period, result.FirstX,
                result.Pitch, result.HeaderY, result.RowCount, result.Row);
            for (int i = 0; i < 31; i++) Console.WriteLine("{0}: [{1}] {2}", i+1, result.Cells[i] ?? "?", result.Warnings[i]);
        }
        return 0;
    }
}
