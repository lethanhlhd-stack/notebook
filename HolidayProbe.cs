using System;
using System.Drawing;
using System.Linq;
using LichThang;

static class HolidayProbe
{
    static void Main(string[] args)
    {
        using (var image = new Bitmap(args[0]))
        {
            Console.WriteLine("{0}x{1}",image.Width,image.Height);
            var holidays = new HolidayScanner().Read(image);
            Console.WriteLine("Found year {0}",holidays.Year);
            foreach(var record in holidays.Items) Console.WriteLine("{0}/{1} to {2}/{3} [{4}] {5} {6}",
                record.Start,record.Month,record.End,record.EndMonth,record.Kind,record.Check,record.Text);
            var type = typeof(HolidayScanner);
            var methods = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var whole = new WinOcr().Read(image, new Rectangle(0, 0, image.Width, image.Height), 2.5);
            var lines = type.GetMethod("Lines", methods).Invoke(null, new object[] { whole });
            var grids = (System.Collections.IEnumerable)type.GetMethod("FindGuides", methods).Invoke(null, new[] { lines });
            foreach (var grid in grids)
                Console.WriteLine(string.Join(" ", grid.GetType().GetFields().Select(field => field.GetValue(grid))));
            var ocr = new WinOcr();
            var all = ocr.Read(image,new Rectangle(0,0,image.Width,image.Height), 2.5);
            foreach(var token in all.Where(t => t.Y<60 || ((t.X < 188 || t.X > 585) &&
                t.Text.Length >= 3 && char.IsLetter(t.Text[0]))))
                Console.WriteLine("{0:F0} {1:F0} {2}",token.X,token.Y,token.Text);
            foreach (var box in new [] { new Rectangle(188,76,216,328), new Rectangle(188,404,216,310),
                new Rectangle(406,76,180,328), new Rectangle(406,404,180,310) })
            {
                Console.WriteLine(box);
                var words=ocr.Read(image,box,5);
                foreach (var group in words.GroupBy(t=>(int)(t.Y/4)).OrderBy(g=>g.Key))
                    Console.WriteLine("{0:F0} {1:F0} {2}",group.Min(t=>t.X),group.Average(t=>t.Y),string.Join(" ",group.OrderBy(t=>t.X).Select(t=>t.Text)));
            }
        }
    }
}
