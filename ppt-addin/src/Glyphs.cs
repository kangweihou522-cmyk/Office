using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IconShapes
{
    internal enum Glyph { Library, Star, Slide, Import, Search, Plus, More, Chevron }

    internal static class Glyphs
    {
        public static Bitmap Create(Glyph glyph, Color color, int size, bool ribbon = false)
        {
            var bitmap = new Bitmap(size, size);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.ScaleTransform(size / 24f, size / 24f);
                if (ribbon)
                {
                    using (var tile = RoundRect(new Rectangle(1, 1, 22, 22), 6))
                    using (var background = new SolidBrush(color)) graphics.FillPath(background, tile);
                    graphics.TranslateTransform(3.6f, 3.6f);
                    graphics.ScaleTransform(0.7f, 0.7f);
                    color = Color.White;
                }

                using (var pen = new Pen(color, 1.75f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var brush = new SolidBrush(color))
                {
                    switch (glyph)
                    {
                        case Glyph.Library:
                            for (var x = 4; x < 15; x += 10)
                                for (var y = 4; y < 15; y += 10)
                                    graphics.DrawRectangle(pen, x, y, 6, 6);
                            break;
                        case Glyph.Star:
                            var star = new PointF[10];
                            for (var i = 0; i < star.Length; i++)
                            {
                                var angle = i * Math.PI / 5 - Math.PI / 2;
                                var radius = i % 2 == 0 ? 9 : 4;
                                star[i] = new PointF(12 + radius * (float)Math.Cos(angle), 12 + radius * (float)Math.Sin(angle));
                            }
                            if (ribbon) graphics.FillPolygon(brush, star);
                            graphics.DrawPolygon(pen, star);
                            break;
                        case Glyph.Slide:
                            graphics.DrawRectangle(pen, 3.5f, 5, 17, 14);
                            graphics.DrawLine(pen, 4, 9, 20, 9);
                            graphics.DrawLine(pen, 8, 12, 16, 12);
                            graphics.DrawLine(pen, 8, 15, 13, 15);
                            break;
                        case Glyph.Import:
                            graphics.DrawLines(pen, new[] { new Point(3, 11), new Point(3, 19), new Point(21, 19), new Point(21, 11) });
                            graphics.DrawLine(pen, 12, 4, 12, 14);
                            graphics.DrawLines(pen, new[] { new Point(8, 10), new Point(12, 14), new Point(16, 10) });
                            break;
                        case Glyph.Search:
                            graphics.DrawEllipse(pen, 4, 4, 11, 11);
                            graphics.DrawLine(pen, 13, 13, 20, 20);
                            break;
                        case Glyph.Plus:
                            graphics.DrawLine(pen, 12, 5, 12, 19);
                            graphics.DrawLine(pen, 5, 12, 19, 12);
                            break;
                        case Glyph.More:
                            for (var x = 4; x <= 18; x += 7) graphics.FillEllipse(brush, x, 10, 3, 3);
                            break;
                        case Glyph.Chevron:
                            graphics.DrawLines(pen, new[] { new Point(6, 9), new Point(12, 15), new Point(18, 9) });
                            break;
                    }
                }
            }
            return bitmap;
        }

        public static GraphicsPath RoundRect(Rectangle rectangle, int radius)
        {
            var path = new GraphicsPath();
            var d = radius * 2;
            path.AddArc(rectangle.Left, rectangle.Top, d, d, 180, 90);
            path.AddArc(rectangle.Right - d, rectangle.Top, d, d, 270, 90);
            path.AddArc(rectangle.Right - d, rectangle.Bottom - d, d, d, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class RibbonPicture : AxHost
    {
        private RibbonPicture() : base("") { }
        public static object Convert(Image image) => GetIPictureDispFromPicture(image);
    }
}
