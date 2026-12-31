using System.Drawing.Drawing2D;

namespace Game.Tray
{
    internal static class TrayIconFactory
    {
        public static Icon Create()
        {
            using var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using var fill = new SolidBrush(Color.FromArgb(32, 96, 64));
                g.FillEllipse(fill, 1, 1, 14, 14);
                using var pen = new Pen(Color.Gold, 1.5f);
                g.DrawEllipse(pen, 1, 1, 14, 14);
                using var mark = new SolidBrush(Color.White);
                g.FillRectangle(mark, 7, 4, 2, 8);
            }

            var handle = bmp.GetHicon();
            return Icon.FromHandle(handle);
        }
    }
}
