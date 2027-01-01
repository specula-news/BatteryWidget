// OverlayLooks.cs – five more designs for the in-game overlay. All of them show the same lines and values, with the same settings.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace BatteryWidget
{
    public static class OvLooks
    {
        public static readonly string[][] All = { new[] { "classic", "Classic" }, new[] { "line", "One line" }, new[] { "rings", "Rings" }, new[] { "glass", "Glass" }, new[] { "big", "Big FPS" }, new[] { "hud", "HUD" } };
        /// <summary>Does this design come with a dark plate behind it?</summary>
        public static bool Plate(string design) => design != "classic";

        /// <summary>The picture, see-through where there is nothing. h: the height of a figure of the first design. graph: how long each picture took (ms), old to new; null: not known.</summary>
        public static Bitmap Draw(string design, List<OvRow> rows, float h, bool plate, double[] graph = null)
        {
            if (design == "classic" || All.All(a => a[0] != design) || rows.Count == 0) return OvPaint.Draw(rows, h, plate);
            var art = new Art { H = h, Plate = plate, Rows = rows, Graph = graph != null && graph.Length > 3 ? graph : null }; SizeF s;
            using (var one = new Bitmap(1, 1)) using (var g = Graphics.FromImage(one)) s = art.Go(g, design, false);      // first only measured
            var bmp = new Bitmap(Math.Max(1, (int)Math.Ceiling(s.Width)), Math.Max(1, (int)Math.Ceiling(s.Height)), System.Drawing.Imaging.PixelFormat.Format32bppArgb); art.S = bmp.Size;
            using (var g = Graphics.FromImage(bmp)) art.Go(g, design, true);
            return bmp;
        }

        class Art
        {
            public float H; public bool Plate; public List<OvRow> Rows; public double[] Graph; public SizeF S; Graphics G; bool _on;
            static readonly Color Dim = Color.FromArgb(255, 176, 184, 200), Track = Color.FromArgb(58, 255, 255, 255);

            public SizeF Go(Graphics g, string design, bool draw)
            {
                G = g; _on = draw; g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                return design == "line" ? OneLine() : design == "rings" ? Rings() : design == "glass" ? Glass() : design == "big" ? Big() : Hud();
            }

            // ---- small things -------------------------------------------------------------------------------
            Font F(float k, bool strong = false) => Fonts.Get(H * k, FontStyle.Regular, true, strong);
            float W(string s, Font f) => Fonts.Width(G, s, f);
            /// <summary>Text with its baseline at y; align: 0 from x, 1 up to x, 2 around x. Without a plate it gets a dark edge, to be read on snow too.</summary>
            float T(string s, Font f, Color c, float x, float y, int align = 0)
            {
                if (string.IsNullOrEmpty(s)) return 0; float w = W(s, f); if (align > 0) x -= align == 1 ? w : w / 2; if (!_on) return w;
                if (!Plate) using (var p = new GraphicsPath()) using (var pen = new Pen(Color.FromArgb(210, 0, 0, 0), Math.Max(2, Math.Min(H * 0.32f, f.Size * 0.17f))) { LineJoin = LineJoin.Round })
                { p.AddString(s, f.FontFamily, (int)f.Style, f.Size, new PointF(x, y - Fonts.Ascent(f)), Fonts.Typo); G.DrawPath(pen, p); }
                using (var b = new SolidBrush(c)) Fonts.Text(G, s, f, b, x, y); return w;
            }
            /// <summary>What a value of this kind takes at most: nothing moves when a figure comes or goes.</summary>
            float Room(OvCell c, Font f) { string s = c.Kind == "clock" ? "5555" : c.Kind == "watts" || c.Kind == "size" ? "55.5" : "555"; return Math.Max(W(c.Short, f), W(s, f)); }
            /// <summary>A value and its unit, small; the value ends where its room ends.</summary>
            float V(OvCell c, Font f, Font unit, float x, float y) { float r = Room(c, f); T(c.Short, f, c.Color, x + r, y, 1); float u = T(c.Unit, unit, Dim, x + r + f.Size * 0.12f, y); return r + f.Size * 0.12f + u; }
            void Back(float radius, int alpha = 165) { if (!_on || !Plate) return; using (var p = BatteryWidget.Draw.Round(new RectangleF(0.5f, 0.5f, S.Width - 1, S.Height - 1), radius)) using (var b = new SolidBrush(Color.FromArgb(alpha, 12, 14, 19))) G.FillPath(b, p); }
            void Line(float x1, float y1, float x2, float y2, Color c, float w) { if (_on) using (var p = new Pen(c, w)) G.DrawLine(p, x1, y1, x2, y2); }
            void Bar(RectangleF r, double pct, Color c)
            {
                if (!_on) return; float rad = r.Height / 2; if (!Plate) using (var p = BatteryWidget.Draw.Round(RectangleF.Inflate(r, 1.5f, 1.5f), rad + 1.5f)) using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) G.FillPath(b, p);
                using (var p = BatteryWidget.Draw.Round(r, rad)) using (var b = new SolidBrush(Track)) G.FillPath(b, p);
                float w = r.Width * (float)(Math.Max(0, Math.Min(100, pct)) / 100); if (double.IsNaN(pct) || w < 0.5f) return;
                using (var p = BatteryWidget.Draw.Round(new RectangleF(r.X, r.Y, Math.Max(r.Height, w), r.Height), rad)) using (var b = new SolidBrush(c)) G.FillPath(b, p);
            }
            /// <summary>How long the pictures took: a flat line is smooth, a peak is a hitch.</summary>
            void Frames(RectangleF r, Color c)
            {
                if (!_on || Graph == null) return; double top = Math.Max(Graph.Average() * 2.2, Graph.Max() * 1.05); if (top <= 0) return;
                var l = Graph.Select((v, i) => new PointF(r.X + r.Width * i / (Graph.Length - 1), r.Bottom - (float)(v / top) * r.Height)).ToArray(); float w = Math.Max(1.2f, H * 0.11f);
                using (var p = new GraphicsPath()) { p.AddLines(l); p.AddLine(l[l.Length - 1], new PointF(r.Right, r.Bottom)); p.AddLine(r.Right, r.Bottom, r.X, r.Bottom); p.CloseFigure(); using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(120, c), Color.FromArgb(10, c), 90f)) G.FillPath(b, p); }
                if (!Plate) using (var p = new Pen(Color.FromArgb(170, 0, 0, 0), w + 2) { LineJoin = LineJoin.Round }) G.DrawLines(p, l);
                using (var p = new Pen(c, w) { LineJoin = LineJoin.Round }) G.DrawLines(p, l);
            }

            // ---- one line -----------------------------------------------------------------------------------
            SizeF OneLine()
            {
                Back(H * 0.6f); Font f = F(1.2f), n = F(1.2f, true), u = F(0.78f); float x = H * 0.9f, y = H * 1.55f, gap = H * 0.7f;
                for (int i = 0; i < Rows.Count; i++)
                {
                    var r = Rows[i]; if (i > 0) { x += gap * 0.5f; Line(x, H * 0.65f, x, H * 1.65f, Color.FromArgb(Plate ? 70 : 130, 255, 255, 255), Math.Max(1, H * 0.07f)); x += gap * 1.3f; }
                    if (r.Kind != "fps") x += T(r.Label, n, r.Name, x, y) + gap;
                    foreach (var c in r.Cells) x += V(c, c.Kind == "fps" ? n : f, u, x, y) + gap;
                }
                return new SizeF(x - gap + H * 0.9f, H * 2.3f);
            }

            // ---- rings --------------------------------------------------------------------------------------
            SizeF Rings()
            {
                Back(H * 0.9f); Font f = F(0.98f), n = F(1.02f, true), u = F(0.74f); float pad = Plate ? H * 0.8f : H * 0.3f, d = H * 3.9f, x = pad, y = pad;
                foreach (var r in Rows)
                {
                    if (x > pad) x += H * 1.1f;
                    if (r.Kind == "fps")
                    {
                        var v = r.Cells[0]; var big = F(3.1f, true); float w = Math.Max(W(v.Short, big), W("555", big)); T(v.Short, big, v.Color, x + w / 2, y + d * 0.62f, 2);
                        if (r.Cells.Count > 1) { T(r.Label + "  ·  1 %  " + r.Cells[1].Short, u, Dim, x + w / 2, y + d * 0.95f, 2); w = Math.Max(w, W(r.Label + "  ·  1 %  555", u)); } else T(r.Label, u, r.Name, x + w / 2, y + d * 0.95f, 2);
                        x += w; continue;
                    }
                    var load = r["load"]; var mid = r["temp"] ?? load; double arc = load != null ? load.Num : mid != null ? mid.Num : double.NaN;
                    if (mid != null)
                    {
                        float s = H * 0.3f; var c = new RectangleF(x + s / 2, y + s / 2, d - s, d - s);
                        if (_on)
                        {
                            if (!Plate) using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) G.FillEllipse(b, x - 1, y - 1, d + 2, d + 2);
                            using (var p = new Pen(Track, s)) G.DrawEllipse(p, c); if (arc > 0.5) using (var p = new Pen(load != null || mid.Color.ToArgb() == Color.White.ToArgb() ? r.Tint : mid.Color, s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) G.DrawArc(p, c, -90, (float)Math.Min(359.9, arc * 3.6));
                        }
                        T(mid.Short + (mid.Kind == "temp" ? "°" : "%"), F(mid.Kind == "temp" ? 1.45f : 1.15f, true), mid.Color, x + d / 2 + (mid.Kind == "temp" ? H * 0.12f : 0), y + d / 2 + H * (mid.Kind == "temp" ? 0.52f : 0.42f), 2); x += d + H * 0.55f;
                    }
                    var rest = r.Cells.Where(c => c != mid).ToList(); float wide = T(r.Label, n, r.Name, x, y + d * 0.27f);
                    // Two short ones share a line: the load and the watts.
                    var l1 = rest.Where(c => c.Kind != "clock").ToList(); var l2 = rest.Where(c => c.Kind == "clock").ToList(); float yy = y + d * 0.6f;
                    foreach (var l in new[] { l1, l2 }) { if (l.Count == 0) continue; float a = x; foreach (var c in l) { a += T(c.Short, f, c.Color, a, yy); a += T(c.Unit, u, Dim, a + H * 0.12f, yy) + H * 0.6f; } yy += d * 0.32f; }
                    wide = Math.Max(wide, l1.Sum(c => Room(c, f) + W(c.Unit, u) + H * 0.12f) + H * 0.6f * Math.Max(0, l1.Count - 1)); if (l2.Count > 0) wide = Math.Max(wide, Room(l2[0], f) + W(l2[0].Unit, u) + H * 0.12f); x += wide;
                }
                return new SizeF(x + pad, d + 2 * pad);
            }

            // ---- glass --------------------------------------------------------------------------------------
            SizeF Glass()
            {
                if (_on && Plate)
                    using (var p = BatteryWidget.Draw.Round(new RectangleF(0.5f, 0.5f, S.Width - 1, S.Height - 1), H * 0.95f))
                    {
                        using (var b = new LinearGradientBrush(new RectangleF(0, -1, S.Width, S.Height + 2), Color.FromArgb(178, 58, 68, 88), Color.FromArgb(196, 13, 15, 21), 65f)) G.FillPath(b, p);
                        using (var b = new LinearGradientBrush(new RectangleF(0, -1, S.Width, S.Height + 2), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(22, 255, 255, 255), 65f)) using (var pen = new Pen(b, 1)) G.DrawPath(pen, p);
                    }
                Font f = F(1.12f, true), small = F(0.86f), u = F(0.76f); float pad = H * 1.0f, wide = H * 12.4f, x = pad, right = pad + wide, y = pad * 0.9f; bool first = true;
                foreach (var r in Rows.OrderBy(r => r.Kind == "fps" ? 0 : 1))
                {
                    if (!first) y += H * 0.75f; first = false;
                    if (r.Kind == "fps")
                    {
                        var big = F(2.7f, true); y += H * 1.95f; float w = T(r.Cells[0].Short, big, r.Cells[0].Color, x - H * 0.1f, y); T(r.Label, u, r.Name, x + w + H * 0.25f, y);
                        if (r.Cells.Count > 1) { T(r.Cells[1].Short, f, r.Cells[1].Color, right, y - H * 0.95f, 1); T("1 % low", u, Dim, right, y, 1); }
                        if (Graph != null) { y += H * 0.35f; Frames(new RectangleF(x, y, wide, H * 0.95f), r.Tint); y += H * 0.95f; }
                        continue;
                    }
                    var top = r["temp"] ?? r["size"]; var load = r["load"]; y += H * 0.85f; T(r.Label, f, r.Name, x, y); if (top != null) { float w = T(top.Unit, u, Dim, right, y, 1); T(top.Short, f, top.Color, right - w - H * 0.12f, y, 1); }
                    if (load != null) { y += H * 0.42f; Bar(new RectangleF(x, y, wide, H * 0.24f), load.Num, r.Tint); y += H * 0.24f; }
                    var low = r.Cells.Where(c => c != top).ToList(); if (low.Count == 0) continue; y += H * 1.0f;
                    for (int i = 0; i < low.Count; i++)
                    {
                        float a = Room(low[i], small), b = W(low[i].Unit, u) + H * 0.12f, at = low.Count == 1 || i == 0 ? x : i == low.Count - 1 ? right - a - b : x + (wide - a - b) / 2;
                        if (i == 0) { float w = T(low[i].Short, small, low[i].Color, x, y); T(low[i].Unit, u, Dim, x + w + H * 0.12f, y); } else V(low[i], small, u, at, y);
                    }
                }
                return new SizeF(wide + 2 * pad, y + pad * 0.95f);
            }

            // ---- big FPS ------------------------------------------------------------------------------------
            SizeF Big()
            {
                Back(H * 0.7f, 150); Font n = F(0.95f, true), f = F(0.95f), u = F(0.68f); float pad = H * 0.9f, x = pad, y = pad * 0.6f, wide = 0; var fps = Rows.FirstOrDefault(r => r.Kind == "fps"); var chips = Rows.Where(r => r != fps).ToList();
                float names = chips.Count == 0 ? 0 : chips.Max(r => W(r.Label, n)) + H * 0.7f; int cols = chips.Count == 0 ? 0 : chips.Max(r => r.Cells.Count);
                var col = Enumerable.Range(0, cols).Select(c => chips.Where(r => r.Cells.Count > c).Max(r => Room(r.Cells[c], f) + f.Size * 0.12f + W(r.Cells[c].Unit, u))).ToArray(); wide = Math.Max(names + col.Sum() + H * 0.55f * Math.Max(0, cols - 1), H * 9);
                if (fps != null) wide = Math.Max(wide, W("555", F(4.6f, true)) + W(fps.Label, n) + H * 0.2f + (fps.Cells.Count > 1 ? Math.Max(W("555", F(1.5f, true)), W("1 % low", u)) + H * 0.8f : 0));
                if (fps != null)
                {
                    var big = F(4.6f, true); var v = fps.Cells[0]; y += H * 3.35f; T(v.Short, big, v.Color, x - H * 0.2f, y); float a = x + W(v.Short, big) + H * 0.15f; T(fps.Label, n, fps.Name, a, y);
                    if (fps.Cells.Count > 1) { T(fps.Cells[1].Short, F(1.5f, true), fps.Cells[1].Color, x + wide, y - H * 1.0f, 1); T("1 % low", u, Dim, x + wide, y, 1); }
                    if (Graph != null) { y += H * 0.5f; Frames(new RectangleF(x, y, wide, H * 1.7f), fps.Tint); y += H * 1.7f; }
                    y += H * 0.35f;
                }
                foreach (var r in chips) { y += H * 1.32f; T(r.Label, n, r.Name, x, y); float a = x + names; for (int c = 0; c < r.Cells.Count; c++) { float cw = Room(r.Cells[c], f) + f.Size * 0.12f + W(r.Cells[c].Unit, u); V(r.Cells[c], f, u, a + (r.Cells.Count > c ? 0 : col[c] - cw), y); a += col[c] + H * 0.55f; } }
                return new SizeF(wide + 2 * pad, y + pad * 0.85f);
            }

            // ---- HUD ----------------------------------------------------------------------------------------
            /// <summary>The letters of the first design, without their black edge on a plate.</summary>
            float L(string s, float k, Color c, float x, float y, int align = 0)
            {
                float h = H * k, w = OvFont.Width(s, h); if (align == 1) x -= w; if (!_on || s == "") return w; float t = Math.Max(1.2f, h * 0.13f);
                using (var p = OvFont.Path(s, x, y - h, h, t))
                {
                    if (!Plate) using (var pen = new Pen(Color.FromArgb(225, 0, 0, 0), t + Math.Max(2, h * 0.15f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Square, EndCap = LineCap.Square }) G.DrawPath(pen, p);
                    using (var pen = new Pen(c, t) { LineJoin = LineJoin.Miter, MiterLimit = 2, StartCap = LineCap.Square, EndCap = LineCap.Square }) G.DrawPath(pen, p);
                }
                return w;
            }
            PointF[] Cut(float x, float y, float w, float h, float cut) => new[] { new PointF(x + cut, y), new PointF(x + w, y), new PointF(x + w, y + h - cut), new PointF(x + w - cut, y + h), new PointF(x, y + h), new PointF(x, y + cut) };

            SizeF Hud()
            {
                float row = H * 2.25f, gap = H * 0.32f, x0 = 1, names = Math.Max(4, Rows.Max(r => r.Label.Length)) * OvFont.Step(H * 0.95f), meter = H * 6.6f; Func<OvCell, float> room = c => Math.Max(c.Short.Length, c.Kind == "clock" || c.Kind == "watts" || c.Kind == "size" ? 4 : 3) * OvFont.Step(H * 0.95f) + OvFont.Width(c.Unit, H * 0.52f) + H * 1.1f;
                bool bars = Rows.Any(r => r["load"] != null) || (Graph != null && Rows.Any(r => r.Kind == "fps")); int cols = Rows.Max(r => r.Cells.Count); var col = Enumerable.Range(0, cols).Select(c => Rows.Where(r => r.Cells.Count > c).Max(r => room(r.Cells[c]))).ToArray();
                float wide = H * 1.25f + names + H * 0.6f + (bars ? meter + H * 0.3f : 0) + col.Sum() + H * 0.7f, y = 1;
                foreach (var r in Rows)
                {
                    if (_on)
                    {
                        var shape = Cut(x0, y, wide, row, H * 0.6f);
                        if (Plate) { using (var b = new LinearGradientBrush(new RectangleF(x0 - 1, y - 1, wide + 2, row + 2), Color.FromArgb(190, 8, 12, 18), Color.FromArgb(120, 8, 12, 18), 0f)) G.FillPolygon(b, shape); using (var p = new Pen(Color.FromArgb(90, r.Tint), Math.Max(1, H * 0.06f))) G.DrawPolygon(p, shape); }
                        using (var b = new SolidBrush(r.Tint)) G.FillPolygon(b, new[] { new PointF(x0, y + H * 0.6f), new PointF(x0 + H * 0.28f, y + H * 0.32f), new PointF(x0 + H * 0.28f, y + row), new PointF(x0, y + row) });
                    }
                    float x = x0 + H * 0.95f, b0 = y + row / 2 + H * 0.475f; L(r.Label.ToUpperInvariant(), 0.95f, r.Name, x, b0); x += names + H * 0.6f;
                    if (bars)
                    {
                        var load = r["load"];
                        if (load != null)
                        {
                            const int N = 14; float s = meter / N, h = H * 0.95f, lean = H * 0.3f; int lit = double.IsNaN(load.Num) ? 0 : (int)Math.Round(load.Num / 100 * N); if (lit == 0 && load.Num >= 1) lit = 1;
                            if (_on) for (int i = 0; i < N; i++) { float a = x + i * s; var q = new[] { new PointF(a + lean, b0 - h), new PointF(a + lean + s * 0.62f, b0 - h), new PointF(a + s * 0.62f, b0), new PointF(a, b0) }; if (!Plate) using (var pen = new Pen(Color.FromArgb(150, 0, 0, 0), 2)) G.DrawPolygon(pen, q); using (var b = new SolidBrush(i < lit ? r.Tint : Track)) G.FillPolygon(b, q); }
                        }
                        else if (r.Kind == "fps") Frames(new RectangleF(x, y + H * 0.4f, meter, row - H * 0.8f), r.Tint);
                        x += meter + H * 0.3f;
                    }
                    for (int c = 0; c < r.Cells.Count; c++) { var v = r.Cells[c]; float uw = OvFont.Width(v.Unit, H * 0.52f), end = x + col[c] - H * 0.4f - uw; L(v.Short, 0.95f, v.Color, end, b0, 1); L(v.Unit, 0.52f, Dim, end + H * 0.28f, b0 - H * 0.43f); x += col[c]; }
                    y += row + gap;
                }
                return new SizeF(wide + 2 + x0, y - gap + 1);
            }
        }
    }
}
