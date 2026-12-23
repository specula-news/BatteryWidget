// BinIcons.cs – the recycle bin's icons, in the same line style and on the same 24 x 24 grid as the device icons.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace BatteryWidget
{
    public static class BinIcons
    {
        public static readonly string[] Names = { "Can", "Can with paper", "Rounded can", "Basket", "Wheelie bin", "Recycle arrows" };

        /// <summary>The numbers after the line icons are the pictures in color (BinPictures).</summary>
        public static bool IsPicture(int variant) => variant >= Names.Length && variant < Names.Length + BinPictures.Names.Length;

        /// <summary>solid = the look with filled icons: gray when empty, filled when full.</summary>
        public static void Paint(Graphics g, RectangleF r, Color c, int variant, bool full, bool solid)
        {
            if (IsPicture(variant)) { BinPictures.Paint(g, r, variant - Names.Length, full); return; }
            if (variant < 0 || variant >= Names.Length) variant = 0;
            if (solid)
            {
                var st = g.Save(); g.CompositingQuality = CompositingQuality.HighSpeed;       // Windows makes see-through colors brighter otherwise
                Draw.Solid(g, full ? "binfull" : "bin", r, full ? c : Draw.A(c, (int)(c.A * 0.4)), variant);
                g.Restore(st);
            }
            else if (full && (variant == 0 || variant == 5)) Draw.Solid(g, "binfull", r, c, variant);             // these two are filled when full
            else Draw.DeviceIcon(g, full ? "binfull" : "bin", r, c, variant);
        }

        /// <summary>A bucket: narrower at the bottom, with round corners there.</summary>
        public static GraphicsPath Bucket(float top, float left, float right, float bottom, float slope, float round)
        {
            var p = new GraphicsPath(); float l = left + slope, rr = right - slope;
            p.AddLine(left, top, l - 0.1f, bottom - round); p.AddBezier(l - 0.1f, bottom - round, l, bottom - round * 0.3f, l + round * 0.4f, bottom, l + round, bottom);
            p.AddLine(l + round, bottom, rr - round, bottom); p.AddBezier(rr - round, bottom, rr - round * 0.4f, bottom, rr, bottom - round * 0.3f, rr + 0.1f, bottom - round);
            p.AddLine(rr + 0.1f, bottom - round, right, top);
            return p;
        }
        static PointF[] Pts(params float[] xy) { var p = new PointF[xy.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new PointF(xy[2 * i], xy[2 * i + 1]); return p; }

        /// <summary>The lines, on the 24 x 24 grid. b: for the parts that are filled.</summary>
        public static void Lines(Graphics g, Pen p, Brush b, int variant, bool full)
        {
            switch (variant)
            {
                case 1:                                                      // the lid is off and paper sticks out
                    if (!full) { Lines(g, p, b, 0, false); return; }
                    using (var body = Bucket(10.2f, 5.6f, 18.4f, 21.6f, 1, 2.4f)) g.DrawPath(p, body);
                    g.DrawLine(p, 3.8f, 10.2f, 20.2f, 10.2f);
                    g.DrawLines(p, Pts(7.4f, 10, 6.6f, 3.6f, 13, 2.6f, 13.9f, 10));
                    g.DrawLines(p, Pts(13.6f, 5.4f, 17.6f, 6, 17, 10));
                    return;
                case 2:                                                      // like a battery: filled inside the line
                    using (var body = Draw.Round(new RectangleF(5.2f, 6, 13.6f, 15.6f), 3)) g.DrawPath(p, body);
                    g.DrawLine(p, 3.6f, 6, 20.4f, 6); g.DrawLine(p, 10, 2.7f, 14, 2.7f);
                    if (full) using (var fill = Draw.Round(new RectangleF(7.9f, 8.7f, 8.2f, 10.2f), 1.2f)) g.FillPath(b, fill);
                    return;
                case 3:                                                      // open at the top, like Windows' own
                    float y = full ? 9 : 5.6f;
                    using (var body = Bucket(y, 4, 20, 21.6f, 2.4f, 2.2f)) g.DrawPath(p, body);
                    if (!full) { g.DrawEllipse(p, 4, y - 2.5f, 16, 5); g.DrawLine(p, 9.6f, 11.6f, 10.1f, 17.6f); g.DrawLine(p, 14.4f, 11.6f, 13.9f, 17.6f); return; }
                    g.DrawLine(p, 4, y, 20, y); g.DrawLine(p, 9.6f, 13, 10, 17.6f); g.DrawLine(p, 14.4f, 13, 14, 17.6f);
                    g.FillPolygon(b, Pts(6.2f, 9, 5.2f, 5.2f, 8.4f, 5, 9.2f, 1.6f, 13.4f, 3.4f, 16.6f, 2.2f, 16.8f, 5.4f, 18.8f, 6.2f, 17.8f, 9));   // crumpled paper
                    return;
                case 4:                                                      // seen from the side; the lid opens when it's full
                    using (var body = Bucket(8.4f, 5.4f, 18.6f, 19.4f, 1.6f, 1.6f)) g.DrawPath(p, body);
                    g.DrawLine(p, 5.4f, 8.4f, 18.6f, 8.4f); g.FillEllipse(b, 13.2f, 17.6f, 4.8f, 4.8f);
                    if (!full) { g.DrawLines(p, Pts(4, 8.4f, 5, 5.2f, 19, 5.2f, 20.8f, 8.4f)); return; }
                    g.DrawLines(p, Pts(19.6f, 7, 7.4f, 1.8f)); g.FillPolygon(b, Pts(6.4f, 8.4f, 8, 5.2f, 11.4f, 5, 16.6f, 7, 17.4f, 8.4f));
                    using (var f = Bucket(10.6f, 8, 16, 17, 0.7f, 0.8f)) g.FillPath(b, f);
                    return;
                case 5:                                                      // three arrows that chase each other
                    Arrows(g, p, 1);
                    return;
                default:                                                     // the lid on; filled when full
                    using (var body = Bucket(6, 5.4f, 18.6f, 21.6f, 1, 2.4f)) g.DrawPath(p, body);
                    g.DrawLine(p, 3.6f, 6, 20.4f, 6); g.DrawLines(p, Pts(8.8f, 5.8f, 9.4f, 2.9f, 14.6f, 2.9f, 15.2f, 5.8f));
                    if (!full) { g.DrawLine(p, 10, 10.6f, 10.2f, 17); g.DrawLine(p, 14, 10.6f, 13.8f, 17); }
                    return;
            }
        }

        public static void Arrows(Graphics g, Pen p, float size)
        {
            for (int i = 0; i < 3; i++)
            {
                var st = g.Save();
                g.TranslateTransform(12, 13.4f); g.ScaleTransform(size, size); g.RotateTransform(120 * i);
                using (var path = new GraphicsPath())
                {
                    path.AddLine(-3, -5.6f, -1.6f, -8.1f); path.AddBezier(-1.6f, -8.1f, -0.7f, -9.7f, 0.7f, -9.7f, 1.6f, -8.1f); path.AddLine(1.6f, -8.1f, 4.3f, -3.4f);
                    g.DrawPath(p, path);
                }
                g.DrawLines(p, Pts(0.9f, -3.7f, 4.3f, -3.2f, 5.5f, -6.5f));
                g.Restore(st);
            }
        }

        /// <summary>The solid ones, on top of the lines: white is the icon, black is cut out.</summary>
        public static void Mask(Graphics g, Brush white, Pen black, int variant, bool full)
        {
            switch (variant)
            {
                case 1:
                    if (!full) { Mask(g, white, black, 0, false); return; }
                    using (var body = Bucket(10.2f, 5.6f, 18.4f, 21.6f, 1, 2.4f)) g.FillPath(white, body);
                    g.FillPolygon(white, Pts(7.2f, 9, 6.6f, 3.6f, 13, 2.6f, 13.8f, 9)); g.FillPolygon(white, Pts(13.6f, 5.4f, 17.6f, 6, 17.2f, 9, 14, 9));
                    g.DrawLine(black, 13.6f, 3, 14.2f, 7.8f); g.DrawLine(black, 4, 8.4f, 20, 8.4f);
                    return;
                case 2:
                    using (var body = Draw.Round(new RectangleF(5.2f, 6, 13.6f, 15.6f), 3)) g.FillPath(white, body);
                    g.DrawLine(black, 4, 8, 20, 8);
                    return;
                case 3:
                    float y = full ? 9 : 5.6f;
                    using (var body = Bucket(y, 4, 20, 21.6f, 2.4f, 2.2f)) g.FillPath(white, body);
                    if (!full) g.FillEllipse(white, 4, y - 2.5f, 16, 5); else g.DrawLine(black, 3, 10.9f, 21, 10.9f);
                    g.DrawLine(black, 9.6f, 13.4f, 10, 17.8f); g.DrawLine(black, 14.4f, 13.4f, 14, 17.8f);
                    return;
                case 4:
                    using (var body = Bucket(8.4f, 5.4f, 18.6f, 19.4f, 1.6f, 1.6f)) g.FillPath(white, body);
                    if (!full) g.FillPolygon(white, Pts(4, 8.4f, 5, 5.2f, 19, 5.2f, 20.8f, 8.4f));
                    g.DrawLine(black, 4, 10.4f, 20, 10.4f); g.DrawEllipse(black, 12.4f, 16.8f, 6.4f, 6.4f);
                    return;
                case 5:
                    g.FillEllipse(white, 1, 1, 22, 22);
                    using (var p = new Pen(black.Color, 2.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) Arrows(g, p, 0.78f);
                    return;
                default:
                    using (var body = Bucket(6, 5.4f, 18.6f, 21.6f, 1, 2.4f)) g.FillPath(white, body);
                    g.DrawLine(black, 10, 10.6f, 10.2f, 17); g.DrawLine(black, 14, 10.6f, 13.8f, 17);
                    return;
            }
        }

        /// <summary>For the menus: how it looks with something in it.</summary>
        public static Bitmap Preview(int variant, Color c, int size = 20)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp)) { Draw.Hq(g); Paint(g, new RectangleF(1, 1, size - 2, size - 2), c, variant, true, false); }
            return bmp;
        }
    }
}
