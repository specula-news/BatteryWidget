// BinPictures.cs – the recycle bin as small pictures in color, one empty and one full of each. On the same 24 x 24 grid.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace BatteryWidget
{
    public static class BinPictures
    {
        public static readonly string[] Names = { "Monster", "Raccoon", "Fire", "Recycling", "Paper basket", "Robot", "Black hole", "Cat in a box" };

        const string Ink = "#1F1B2E", Paper = "#FFFFFF", Yellow = "#FFD43B", Pink = "#FF7EB6", Sky = "#5CC8FF";
        static Color Col(string hex) => Theme.C(hex);
        static PointF[] Pts(float[] xy) { var p = new PointF[xy.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new PointF(xy[2 * i], xy[2 * i + 1]); return p; }
        static void Poly(Graphics g, string c, params float[] xy) { using (var b = new SolidBrush(Col(c))) g.FillPolygon(b, Pts(xy)); }
        static void Oval(Graphics g, string c, float x, float y, float w, float h) { using (var b = new SolidBrush(Col(c))) g.FillEllipse(b, x, y, w, h); }
        static void Box(Graphics g, string c, float x, float y, float w, float h, float r) { using (var b = new SolidBrush(Col(c))) using (var p = Draw.Round(new RectangleF(x, y, w, h), r)) g.FillPath(b, p); }
        static Pen Line(string c, float w) => new Pen(Col(c), w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        static void Stroke(Graphics g, string c, float w, params float[] xy) { using (var p = Line(c, w)) g.DrawLines(p, Pts(xy)); }
        static void Arc(Graphics g, string c, float w, float x, float y, float wd, float h, float from, float sweep) { using (var p = Line(c, w)) g.DrawArc(p, x, y, wd, h, from, sweep); }
        /// <summary>A bin's body: narrower at the bottom, round corners there.</summary>
        static void Body(Graphics g, string c, float top, float left, float right, float bottom, float slope)
        {
            using (var b = new SolidBrush(Col(c))) using (var p = BinIcons.Bucket(top, left, right, bottom, slope, 2.2f)) g.FillPath(b, p);
        }

        public static void Paint(Graphics g, RectangleF r, int n, bool full)
        {
            var st = g.Save();
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 24f, r.Height / 24f);
            switch (n)
            {
                case 0: Monster(g, full); break;
                case 1: Raccoon(g, full); break;
                case 2: Fire(g, full); break;
                case 3: Recycling(g, full); break;
                case 4: Basket(g, full); break;
                case 5: Robot(g, full); break;
                case 6: Hole(g, full); break;
                default: Cat(g, full); break;
            }
            g.Restore(st);
        }

        /// <summary>Asleep when empty; with its mouth full of paper when full.</summary>
        static void Monster(Graphics g, bool full)
        {
            Poly(g, "#FFE08A", 4.6f, 8, 4.4f, 1.6f, 9.4f, 6.4f); Poly(g, "#FFE08A", 19.4f, 8, 19.6f, 1.6f, 14.6f, 6.4f);
            Box(g, "#6A3DE8", 5.4f, 19.4f, 5, 4, 1.8f); Box(g, "#6A3DE8", 13.6f, 19.4f, 5, 4, 1.8f);
            Box(g, "#9B6BFF", 2.6f, 5, 18.8f, 17, 6.5f);
            if (!full)
            {
                Arc(g, Ink, 1.6f, 6, 8.4f, 4.4f, 4, 15, 150); Arc(g, Ink, 1.6f, 13.6f, 8.4f, 4.4f, 4, 15, 150);
                Oval(g, "#FF9BD2", 4.6f, 13.2f, 3, 2); Oval(g, "#FF9BD2", 16.4f, 13.2f, 3, 2);
                Arc(g, Ink, 1.6f, 9.2f, 13, 5.6f, 4, 20, 140); Poly(g, Paper, 12.6f, 16.6f, 14.4f, 15.8f, 13.9f, 18.4f);
                return;
            }
            Oval(g, Paper, 5.2f, 6, 6.2f, 6.2f); Oval(g, Paper, 12.6f, 6, 6.2f, 6.2f); Oval(g, Ink, 7.6f, 8, 3, 3); Oval(g, Ink, 13.4f, 8, 3, 3);
            Box(g, "#4A1230", 5, 13, 14, 7.4f, 3.2f);
            Poly(g, Paper, 8.4f, 15, 14.8f, 14.2f, 16, 22.8f, 9.4f, 23.6f); Stroke(g, Sky, 0.9f, 10.6f, 18.4f, 13.8f, 18); Stroke(g, Sky, 0.9f, 10.9f, 20.6f, 14.1f, 20.2f);
            Poly(g, Paper, 6.4f, 13, 9.2f, 13, 7.8f, 15.8f); Poly(g, Paper, 14.8f, 13, 17.6f, 13, 16.2f, 15.8f);
        }

        /// <summary>A metal can with its lid on; somebody has moved in when it's full.</summary>
        static void Raccoon(Graphics g, bool full)
        {
            if (full)
            {
                Oval(g, "#59616E", 3.6f, 0.2f, 6, 6); Oval(g, "#59616E", 14.4f, 0.2f, 6, 6); Oval(g, "#C9B4AE", 5, 1.6f, 3, 3); Oval(g, "#C9B4AE", 16, 1.6f, 3, 3);
                Oval(g, "#8D97A6", 3.8f, 1.6f, 16.4f, 13.6f);
                Oval(g, Paper, 4.6f, 4.4f, 6.6f, 4.6f); Oval(g, Paper, 12.8f, 4.4f, 6.6f, 4.6f);
                Oval(g, "#2B2F3A", 4.8f, 5.8f, 6.4f, 4.8f); Oval(g, "#2B2F3A", 12.8f, 5.8f, 6.4f, 4.8f); Oval(g, Paper, 8.6f, 8.4f, 6.8f, 5.6f);
                Oval(g, Paper, 7, 6.8f, 2.6f, 2.6f); Oval(g, Paper, 14.4f, 6.8f, 2.6f, 2.6f); Oval(g, Ink, 7.8f, 7.4f, 1.5f, 1.5f); Oval(g, Ink, 14.8f, 7.4f, 1.5f, 1.5f);
                Oval(g, Ink, 10.6f, 9, 2.8f, 2);
            }
            float top = full ? 13 : 8.4f;
            Body(g, "#A9B4C2", top, 4.2f, 19.8f, 23, 1); Stroke(g, "#7F8B9B", 1.4f, 8.4f, top + 3.4f, 8.7f, 20.6f); Stroke(g, "#7F8B9B", 1.4f, 12, top + 3.4f, 12, 20.6f); Stroke(g, "#7F8B9B", 1.4f, 15.6f, top + 3.4f, 15.3f, 20.6f);
            Box(g, "#D5DCE5", 2.8f, top - 1, 18.4f, 2.6f, 1.3f);
            if (full) { Box(g, "#59616E", 5, 11.2f, 4, 3.8f, 1.8f); Box(g, "#59616E", 15, 11.2f, 4, 3.8f, 1.8f); return; }
            using (var p = new GraphicsPath()) using (var b = new SolidBrush(Col("#BCC6D2"))) { p.AddArc(3.8f, 2.8f, 16.4f, 10, 180, 180); p.CloseFigure(); g.FillPath(b, p); }
            Arc(g, "#D5DCE5", 1.6f, 9.4f, 0.9f, 5.2f, 5, 190, 160);
        }

        /// <summary>A red can that burns when it's full.</summary>
        static void Fire(Graphics g, bool full)
        {
            if (full)
            {
                using (var p = new GraphicsPath()) using (var b = new SolidBrush(Col("#FF7A1A")))
                {
                    p.AddBezier(5, 13, 2.6f, 9, 5, 6.6f, 5.8f, 4); p.AddBezier(5.8f, 4, 7.4f, 4.8f, 8, 6, 8.2f, 7.2f); p.AddBezier(8.2f, 7.2f, 9.4f, 5, 10.4f, 2.6f, 11.6f, 0.4f);
                    p.AddBezier(11.6f, 0.4f, 14.6f, 2.2f, 15.4f, 5, 15.4f, 7.4f); p.AddBezier(15.4f, 7.4f, 16.4f, 6.4f, 17, 5.2f, 17.4f, 3.8f); p.AddBezier(17.4f, 3.8f, 20, 6.8f, 21, 9.6f, 19, 13);
                    p.CloseFigure(); g.FillPath(b, p);
                }
                using (var p = new GraphicsPath()) using (var b = new SolidBrush(Col(Yellow)))
                {
                    p.AddBezier(7.6f, 13, 6.6f, 10.6f, 8, 9.4f, 8.6f, 8.4f); p.AddBezier(8.6f, 8.4f, 9.6f, 9, 10, 9.4f, 10.4f, 10); p.AddBezier(10.4f, 10, 11, 8, 11.6f, 6.4f, 12.2f, 5);
                    p.AddBezier(12.2f, 5, 14, 7, 14.2f, 8.4f, 14.2f, 9.8f); p.AddBezier(14.2f, 9.8f, 15.6f, 8.8f, 18, 10.4f, 16.6f, 13); p.CloseFigure(); g.FillPath(b, p);
                }
            }
            float top = full ? 11.6f : 7;
            Body(g, "#E5383B", top, 4.4f, 19.6f, 23, 1.2f); Stroke(g, "#A4161A", 1.6f, 9, top + 4, 9.3f, 19.6f); Stroke(g, "#A4161A", 1.6f, 15, top + 4, 14.7f, 19.6f);
            Box(g, "#FF6B6B", 2.8f, top - 1.2f, 18.4f, 2.8f, 1.4f);
            if (!full) Arc(g, "#FF6B6B", 1.8f, 8.8f, 2.4f, 6.4f, 7, 190, 160);
        }

        /// <summary>The green one with a wheel; the lid opens over colored paper.</summary>
        static void Recycling(Graphics g, bool full)
        {
            if (full)
            {
                Poly(g, Yellow, 5.2f, 10.6f, 4.4f, 4.4f, 9.4f, 3.8f, 10, 10.6f); Poly(g, Paper, 8.8f, 10.6f, 9.6f, 2.4f, 14.6f, 3, 13.8f, 10.6f); Poly(g, Pink, 13, 10.6f, 14, 5, 18.2f, 5.8f, 17.4f, 10.6f);
                Stroke(g, "#12813F", 2.6f, 20.8f, 9.4f, 22, 2.2f);
            }
            float top = 9.4f;
            Body(g, "#2FBF63", top, 3.8f, 20.2f, 21.8f, 1.8f); Box(g, "#1E9E4D", 3, top - 0.8f, 18, 2.4f, 1.2f);
            if (!full) { using (var p = new GraphicsPath()) using (var b = new SolidBrush(Col("#12813F"))) { p.AddBezier(2, 9.4f, 2.6f, 5, 5, 4, 8, 3.8f); p.AddLine(8, 3.8f, 19, 3.8f); p.AddBezier(19, 3.8f, 21, 4, 22, 6, 22.2f, 9.4f); p.CloseFigure(); g.FillPath(b, p); } }
            var st = g.Save(); g.TranslateTransform(-0.6f, 3); g.TranslateTransform(12, 13); g.ScaleTransform(0.46f, 0.46f); g.TranslateTransform(-12, -13);
            using (var p = Line(Paper, 2.9f)) BinIcons.Arrows(g, p, 1);
            g.Restore(st);
            Oval(g, "#2B2F3A", 15, 17.8f, 5.8f, 5.8f); Oval(g, "#C9D1DB", 16.9f, 19.7f, 2, 2);
        }

        /// <summary>A blue basket for crumpled paper.</summary>
        static void Basket(Graphics g, bool full)
        {
            float top = full ? 10 : 5.4f;
            if (full)
            {
                Poly(g, Pink, 11.6f, 5.6f, 14.4f, 3.2f, 18.2f, 3.8f, 20, 6.8f, 18.6f, 11, 12, 11); Poly(g, Yellow, 4, 7, 6.2f, 4, 9.6f, 4.2f, 11.6f, 7, 10.8f, 11, 5, 11);
                Poly(g, Paper, 8, 4, 10, 0.8f, 13.6f, 0.6f, 15.8f, 3.4f, 15, 7.4f, 11.6f, 8.8f, 8.6f, 7.4f); Stroke(g, "#B9C4D4", 0.9f, 10.2f, 3, 12, 4.4f, 11.4f, 6.4f); Stroke(g, "#B9C4D4", 0.9f, 12, 4.4f, 14, 3.4f);
            }
            Body(g, "#2F6BFF", top, 3.4f, 20.6f, 23, 2.4f);
            var st = g.Save();
            using (var clip = BinIcons.Bucket(top + 0.4f, 3.9f, 20.1f, 22.4f, 2.4f, 2.2f)) using (var p = Line("#9CC2FF", 1.1f)) { g.SetClip(clip, CombineMode.Intersect); for (int i = -4; i < 7; i++) { g.DrawLine(p, i * 4f, top, i * 4f + 16, top + 16); g.DrawLine(p, i * 4f + 16, top, i * 4f, top + 16); } }
            g.Restore(st);
            if (full) { Box(g, "#5B8DFF", 2.4f, top - 1, 19.2f, 2.6f, 1.3f); return; }
            Oval(g, "#5B8DFF", 2.6f, 2.6f, 18.8f, 6.2f); Oval(g, "#163B99", 4.6f, 3.8f, 14.8f, 3.8f);
        }

        /// <summary>Happy when empty; alarmed, with a red light, when full.</summary>
        static void Robot(Graphics g, bool full)
        {
            string shell = "#3EC6E0", dark = "#1B8AA6", lamp = full ? "#FF4D4F" : "#4ADE80", eye = full ? "#FFB020" : "#7CFFB2";
            if (full) { Poly(g, Paper, 3.8f, 8, 3, 1.6f, 8, 1, 8.8f, 8); Poly(g, Yellow, 15.4f, 8, 16.4f, 1.8f, 21, 2.6f, 20, 8); Stroke(g, "#9FB2C8", 0.9f, 4.8f, 3.6f, 6.8f, 3.4f); }
            Stroke(g, dark, 1.6f, 12, 6, 12, 3.4f); Oval(g, lamp, 10, 0.4f, 4, 4);
            Box(g, dark, 0.8f, 11.4f, 4, 6.4f, 1.8f); Box(g, dark, 19.2f, 11.4f, 4, 6.4f, 1.8f); Box(g, dark, 6, 20, 4.4f, 3.6f, 1.2f); Box(g, dark, 13.6f, 20, 4.4f, 3.6f, 1.2f);
            Box(g, shell, 3, 6, 18, 15.6f, 3.6f); Box(g, "#8BE9F7", 2.4f, 5.2f, 19.2f, 2.8f, 1.4f);
            Box(g, "#10233B", 5.4f, 9.6f, 13.2f, 9, 2.4f);
            if (full) { Oval(g, eye, 7, 11, 3.8f, 3.8f); Oval(g, eye, 13.2f, 11, 3.8f, 3.8f); Oval(g, eye, 10.7f, 15.2f, 2.6f, 2.6f); return; }
            Arc(g, eye, 1.6f, 7.2f, 11.8f, 3.4f, 3.4f, 190, 160); Arc(g, eye, 1.6f, 13.4f, 11.8f, 3.4f, 3.4f, 190, 160); Arc(g, eye, 1.6f, 9.4f, 12.8f, 5.2f, 4, 20, 140);
        }

        /// <summary>Calm and violet; glowing, with bits of paper around it, when it has something to swallow.</summary>
        static void Hole(Graphics g, bool full)
        {
            string outer = full ? "#FF6A13" : "#6D4BFF", mid = full ? "#FFB020" : "#4CC9F0", glow = full ? "#FFE27A" : "#B79CFF";
            var st = g.Save(); g.TranslateTransform(12, 12); g.RotateTransform(-22);
            Arc(g, outer, 3, -10.2f, -3.6f, 20.4f, 7.2f, 180, 180); Arc(g, glow, 1.3f, -6.3f, -6.3f, 12.6f, 12.6f, 0, 359);
            Oval(g, "#0B0716", -5.7f, -5.7f, 11.4f, 11.4f);
            Arc(g, outer, 3, -10.2f, -3.6f, 20.4f, 7.2f, 0, 180); Arc(g, mid, 1.3f, -9.8f, -3.2f, 19.6f, 6.6f, 5, 170);
            g.Restore(st);
            if (!full) { Oval(g, Paper, 3.6f, 3.6f, 1.4f, 1.4f); Oval(g, Paper, 19.4f, 19, 1.2f, 1.2f); return; }
            Poly(g, Paper, 2, 3.6f, 5.6f, 2, 6.8f, 5.2f, 3.4f, 6.4f); Poly(g, Sky, 18, 18.6f, 21, 17.6f, 22, 20.6f, 19, 21.6f); Poly(g, Pink, 9.8f, 0.6f, 12, 0.8f, 11.6f, 3, 9.6f, 2.8f); Poly(g, Yellow, 5.4f, 20, 7.8f, 20.6f, 7.2f, 23, 4.8f, 22.4f);
        }

        /// <summary>An empty box; as everyone knows, it doesn't stay empty.</summary>
        static void Cat(Graphics g, bool full)
        {
            if (full)
            {
                Poly(g, "#F58A1F", 4.8f, 7.4f, 5, 0.6f, 10.4f, 3.8f); Poly(g, "#F58A1F", 19.2f, 7.4f, 19, 0.6f, 13.6f, 3.8f); Poly(g, "#FFC2D1", 6.2f, 5, 6.3f, 2.6f, 8.4f, 3.9f); Poly(g, "#FFC2D1", 17.8f, 5, 17.7f, 2.6f, 15.6f, 3.9f);
                Oval(g, "#FF9F2E", 4.4f, 2.6f, 15.2f, 13.4f); Stroke(g, "#D96C0A", 1.2f, 12, 3.4f, 12, 5.4f); Stroke(g, "#D96C0A", 1.2f, 9.8f, 3.9f, 10.1f, 5.3f); Stroke(g, "#D96C0A", 1.2f, 14.2f, 3.9f, 13.9f, 5.3f);
                Oval(g, "#B9F56B", 6.4f, 6.4f, 4.2f, 4.2f); Oval(g, "#B9F56B", 13.4f, 6.4f, 4.2f, 4.2f); Oval(g, Ink, 7.8f, 6.7f, 1.5f, 3.6f); Oval(g, Ink, 14.7f, 6.7f, 1.5f, 3.6f);
                Oval(g, Paper, 9.4f, 9.8f, 5.2f, 3.6f); Poly(g, "#FF6B8B", 11, 10, 13, 10, 12, 11.4f);
            }
            else { Poly(g, "#8A5A2B", 3, 12.4f, 5, 8.6f, 19, 8.6f, 21, 12.4f); }
            Poly(g, "#E9B877", 3, 12.4f, 0.6f, 15.8f, 4.4f, 16.4f, 5, 12.4f); Poly(g, "#E9B877", 21, 12.4f, 23.4f, 15.8f, 19.6f, 16.4f, 19, 12.4f);
            Box(g, "#D39A55", 3, 12.2f, 18, 10.8f, 1); Box(g, "#F3D3A2", 10.2f, 12.2f, 3.6f, 10.8f, 0.2f);
            if (full) { Oval(g, "#FFB453", 5.2f, 11, 4.4f, 3.6f); Oval(g, "#FFB453", 14.4f, 11, 4.4f, 3.6f); }
            else { Stroke(g, "#A8743A", 1.1f, 15.6f, 20.4f, 18.8f, 20.4f); }
        }
    }
}
