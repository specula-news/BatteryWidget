// TaskbarLooks.cs – the other ways the battery widget can look inside a horizontal taskbar (Look → …).
// Rings, the first look, is in BatteryView.cs; it is also used on vertical taskbars.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace BatteryWidget
{
    public partial class BatteryView
    {
        public static readonly string[][] Looks = {
            new[] { "rings", "Rings" }, new[] { "line", "Line under the icon" }, new[] { "battery", "Battery" }, new[] { "fill", "Filled icon" },
            new[] { "rows", "Two rows" }, new[] { "segments", "Segments" }, new[] { "lowest", "Lowest first" }, new[] { "capsules", "Capsules" }, new[] { "gauges", "Upright gauges" } };

        /// <summary>How tall each look is on a normal taskbar (48 px), and the size of its device icons.</summary>
        static readonly Dictionary<string, float[]> LookSize = new Dictionary<string, float[]> {
            { "line", new[] { 44f, 22f } }, { "battery", new[] { 22f, 18f } }, { "fill", new[] { 34f, 30f } }, { "rows", new[] { 39f, 16f } },
            { "segments", new[] { 20f, 20f } }, { "lowest", new[] { 34f, 17f } }, { "capsules", new[] { 32f, 18f } }, { "gauges", new[] { 34f, 18f } } };

        string _look = "rings", _bigKey;
        float _u = 1, _iconPx, _divider;                          // _u: one pixel of a normal taskbar at this size
        /// <summary>The recycle bin next to it uses the same kind of icons.</summary>
        public bool SolidIcons => TaskbarMode && _look == "fill";
        /// <summary>How big the screen button's icon is in the taskbar, next to device icons of the same kind.</summary>
        public float TaskbarIconPx => !TaskbarMode || Tb == null ? 0 : _look == "rings" ? Math.Max(18 * Dpi, _d * 0.92f) * 0.7f : Math.Min(Math.Max(18 * _u, _iconPx), Tb.Thickness - 2 * Dpi - 8 * _u);

        static string Num(Reading r) => r is BinReading b ? b.Number : r.Percent == null ? "–" : r.Percent.Value.ToString();
        bool IsLow(Reading r) => !(r is BinReading) && r.Percent.HasValue && r.Online && !r.Charging && r.Percent <= C.Int("low_threshold", 15);
        Font LookFont(float px) => Fonts.Get(px * _u, FontStyle.Regular, true, true);
        /// <summary>The one to charge next: the lowest that's on (else the lowest known).</summary>
        static Reading Lowest(List<Reading> items) =>
            items.Where(r => r.Percent.HasValue).OrderBy(r => r.Online ? 0 : 1).ThenBy(r => r.Percent.Value).FirstOrDefault() ?? items[0];
        string LowestText(Reading r) => r.Percent == null ? "–" : (r.Approx ? "~" : "") + r.Percent + (r.Charging && r.Online ? "% charging" : "% left");

        // ---- layout -----------------------------------------------------------------------------------
        SizeF LayoutLook(Graphics g, List<Reading> items, float grip, bool screen)
        {
            float T = Tb.Thickness;
            var size = LookSize[_look];
            _u = Math.Min(T / 48f, 1.26f * Dpi) * (float)C.Num("scale", 1);
            _u = Math.Max(0.55f * Dpi, Math.Min(_u, (T - 4 * Dpi) / size[0]));
            float u = _u, x = 8 * Dpi + grip;
            _iconPx = size[1] * u;
            if (_look == "rows")
            {
                float h = 19 * u, top = (T - 2 * h - u) / 2;
                for (int i = 0; i < items.Count; i += 2)
                {
                    var col = items.Skip(i).Take(2).ToList();
                    float w = col.Max(r => CellWidth(g, r));
                    for (int k = 0; k < col.Count; k++) AddCell(new RectangleF(x, items.Count == 1 ? (T - h) / 2 : top + k * (h + u), w, h), col[k]);
                    x += w + 12 * u;
                }
                x -= 12 * u;
            }
            else if (_look == "lowest")
            {
                var low = Lowest(items); _bigKey = low.Key;
                float w = 34 * u + Math.Max(Fonts.Width(g, Fonts.Elide(g, low.Name, Fonts.Get(11 * u), 104 * u), Fonts.Get(11 * u)), Fonts.Width(g, LowestText(low), LookFont(14.5f)));
                float small = x + w + 24 * u;
                _divider = items.Count > 1 ? x + w + 12 * u : 0;
                foreach (var r in items)                               // the cells keep the devices' own order (for Shift + drag)
                    if (r.Key == _bigKey) AddCell(new RectangleF(x, 0, w, T), r);
                    else { AddCell(new RectangleF(small, 0, 17 * u, T), r); small += 26 * u; }
                x = items.Count > 1 ? small - 9 * u : x + w;
            }
            else
            {
                float gap = (_look == "line" ? 8 : _look == "fill" || _look == "gauges" ? 13 : _look == "segments" ? 15 : _look == "capsules" ? 6 : 14) * u;
                foreach (var r in items)
                {
                    float w = CellWidth(g, r);
                    AddCell(new RectangleF(x, 0, w, T), r);
                    x += w + gap;
                }
                x -= gap;
            }
            if (screen)
            {
                float m = Math.Min(Math.Max(18 * u, _iconPx) + 8 * u, T - 2 * Dpi);        // as big as the other icons, with room around it
                MoonRect = new RectangleF(x + 9 * u, (T - m) / 2, m, m); x += 9 * u + m - 4 * u;
            }
            if (grip > 0) GripRect = new RectangleF(3 * Dpi, T * 0.2f, grip - 2 * Dpi, T * 0.6f);
            return new SizeF(x + 8 * Dpi, T);
        }

        /// <summary>How wide a device is in the chosen look.</summary>
        float CellWidth(Graphics g, Reading r)
        {
            float u = _u, n; bool plug = r.Charging && r.Online;
            switch (_look)
            {
                case "line": return Math.Max(38 * u, 26 * u + (IsLow(r) ? 3 * u + Fonts.Width(g, Num(r), LookFont(13)) : plug ? 12 * u : 0));
                case "battery": return 67 * u;
                case "rows": return 21 * u + Fonts.Width(g, Num(r), LookFont(13)) + (Sign(r) ? Fonts.Width(g, "%", Fonts.Get(9 * u, FontStyle.Regular, true)) + u : 0) + (plug ? 12 * u : 0);
                case "segments": return 54 * u + (plug ? 14 * u : 0);
                case "lowest": return 17 * u;
                case "capsules": return 43 * u + Fonts.Width(g, Num(r), LookFont(14)) + (plug ? 13 * u : 0);
                case "gauges": n = Fonts.Width(g, Num(r), LookFont(12)) + (plug ? 8 * u : 0); return 11 * u + Math.Max(18 * u, n);
                case "rings": return _d + _gap + Fonts.Width(g, Num(r), Fonts.Get(_fp, FontStyle.Regular, true, true));
            }
            return 30 * u;
        }
        static bool Sign(Reading r) => r.Percent != null && !(r is BinReading);

        // ---- the recycle bin next to it, drawn like one more device -----------------------------------
        /// <summary>Changes when the bin has to be drawn again.</summary>
        string BinLook => _look + "|" + _u + "|" + _d + "|" + _fp;
        string _binLook;
        void SyncBin() { if (TaskbarMode && _binLook != BinLook) { _binLook = BinLook; Suite?.Bin?.Relayout(); } }
        /// <summary>How tall it is.</summary>
        public float BinHeight => _look == "rings" ? _d : _look == "line" ? Tb.Thickness - 8 * _u : LookSize[_look][0] * _u;      // the line is always at the edge
        public float BinWidth(Graphics g, BinReading b) => CellWidth(g, b);
        public void PaintBin(Graphics g, BinReading b, RectangleF r) { if (_look == "rings") PaintChip(g, r, b); else PaintDevice(g, b, r); }
        /// <summary>Where its icon is in that part.</summary>
        public RectangleF BinIconBox(RectangleF r)
        {
            float u = _u, cy = r.Y + r.Height / 2, s = _look == "rings" ? _d : LookSize[_look][1] * u, x = r.X;
            if (_look == "line") { x += (r.Width - s) / 2; cy -= 2.5f * u; }
            else if (_look == "lowest") cy -= 3.5f * u;
            else if (_look == "gauges") { x += 11 * u + (r.Width - 11 * u - s) / 2; cy -= 8 * u; }
            else if (_look == "capsules") x += 9 * u;
            return new RectangleF(x, cy - s / 2, s, s);
        }
        /// <summary>The color of what's in it: the same as a full battery.</summary>
        public Color BinContent(Color? icon) => RingColor(new BinReading(new BinState { Known = true, Items = 1 }, 0, icon));

        // ---- paint -------------------------------------------------------------------------------------
        void Mid(Graphics g, string s, Font f, Color c, float x, float cy)
        {
            using (var b = new SolidBrush(c)) Fonts.Text(g, s, f, b, x, cy + (Fonts.Ascent(f) - Fonts.Descent(f)) / 2);
        }
        void Pill(Graphics g, float x, float y, float w, float h, Color c, float radius = -1)
        {
            if (w <= 0 || h <= 0) return;
            using (var b = new SolidBrush(c)) using (var p = Draw.Round(new RectangleF(x, y, w, h), radius < 0 ? Math.Min(w, h) / 2 : Math.Min(radius, Math.Min(w, h) / 2))) g.FillPath(b, p);
        }

        void PaintLook(Graphics g)
        {
            float u = _u, T = Tb.Thickness;
            if (_look == "lowest" && _divider > 0) using (var b = new SolidBrush(Pal.Track)) g.FillRectangle(b, (float)Math.Round(_divider), (T - 24 * u) / 2, Math.Max(1, (float)Math.Round(u)), 24 * u);
            foreach (var cell in Cells) PaintDevice(g, (Reading)cell.Item, cell.R);
        }

        void PaintDevice(Graphics g, Reading r, RectangleF R)
        {
            float u = _u, T = Tb.Thickness;
            bool dark = Pal.Text.GetBrightness() > 0.5f;
            {
                float fade = r.Online ? 1f : 0.5f, x = R.X, cy = R.Y + R.Height / 2, pct = Math.Max(0, Math.Min(100, r.Percent ?? 0)) / 100f;
                int variant; Color? custom; IconSpec(r, out variant, out custom); var bin = r as BinReading;
                Func<Color, Color> F = c => Fade(c, fade);
                Color icon = F(custom ?? Draw.A(Pal.Text, (int)(Pal.Text.A * 0.92))), level = F(r.Percent == null || bin != null && !bin.Full ? Pal.Sub : RingColor(r)), track = F(Pal.Track);
                Color num = F(IsLow(r) ? Pal.Bad : Pal.Text), soft = Draw.A(level, (int)(level.A * (dark ? 0.42 : 0.36))), good = F(Pal.Good);
                bool plug = r.Charging && r.Online;
                Action<float, float, float, Color> dev = (ix, icy, px, c) =>
                {
                    if (bin != null) BinIcons.Paint(g, new RectangleF(ix, icy - px / 2, px, px), c, level, variant, bin.Full);
                    else Draw.DeviceIcon(g, r.Kind, new RectangleF(ix, icy - px / 2, px, px), c, variant);
                };
                Action<float, float, float, Color> bolt = (bx, bcy, h, c) => Draw.Bolt(g, new RectangleF(bx, bcy - h / 2, h * 0.64f, h), c);
                switch (_look)
                {
                    case "line":
                    {
                        string n = Num(r); var f = LookFont(13); bool low = IsLow(r);
                        float extra = low ? 3 * u + Fonts.Width(g, n, f) : plug ? 12 * u : 0, ix = x + (R.Width - 22 * u - extra) / 2, icy = cy - 2.5f * u, ly = T - 7 * u;
                        dev(ix, icy, 22 * u, icon);
                        if (low) Mid(g, n, f, num, ix + 25 * u, icy); else if (plug) bolt(ix + 25 * u, icy, 13 * u, good);
                        Pill(g, x, ly, R.Width, 3 * u, track); if (pct > 0) Pill(g, x, ly, Math.Max(3 * u, R.Width * pct), 3 * u, level);
                        break;
                    }
                    case "battery":
                    {
                        dev(x, cy, 18 * u, icon);
                        var body = new RectangleF(x + 23 * u, cy - 10.5f * u, 40 * u, 21 * u); Color edge = F(IsLow(r) ? Pal.Bad : Pal.Sub);
                        if (pct > 0) Pill(g, body.X + 2.6f * u, body.Y + 2.6f * u, Math.Max(3 * u, (body.Width - 5.2f * u) * pct), body.Height - 5.2f * u, soft, 3.4f * u);
                        using (var p = new Pen(edge, 1.3f * u)) using (var path = Draw.Round(RectangleF.Inflate(body, -0.65f * u, -0.65f * u), 5.5f * u)) g.DrawPath(p, path);
                        Pill(g, body.Right + 1.4f * u, cy - 4 * u, 2.5f * u, 8 * u, edge, 1.2f * u);
                        string n = Num(r); var f = LookFont(12.5f); float w = Fonts.Width(g, n, f) + (plug ? 9 * u : 0), nx = body.X + (body.Width - w) / 2;
                        if (plug) { bolt(nx, cy, 11 * u, num); nx += 9 * u; }
                        Mid(g, n, f, num, nx, cy);
                        break;
                    }
                    case "fill":
                    {
                        var box = new RectangleF(x, cy - 15 * u, 30 * u, 30 * u);
                        Draw.Solid(g, r.Kind, box, F(Draw.A(Pal.Text, dark ? 80 : 62)), variant);
                        if (pct > 0) Draw.Solid(g, r.Kind, box, level, variant, Math.Max(0.06f, pct));
                        if (plug)
                        {
                            var badge = new RectangleF(box.Right - 10 * u, box.Bottom - 12 * u, 14 * u, 14 * u);
                            using (var b = new SolidBrush(Pal.Good)) g.FillEllipse(b, badge);
                            Draw.Bolt(g, RectangleF.Inflate(badge, -3.9f * u, -2.6f * u), Pal.Good.GetBrightness() > 0.47f ? Color.FromArgb(20, 22, 28) : Color.White);
                        }
                        break;
                    }
                    case "rows":
                    {
                        dev(x, cy, 16 * u, bin != null && !bin.Full ? icon : level);
                        string n = Num(r); var f = LookFont(13); var fs = Fonts.Get(9 * u, FontStyle.Regular, true); float nx = x + 21 * u, by = cy + (Fonts.Ascent(f) - Fonts.Descent(f)) / 2;
                        using (var b = new SolidBrush(num)) Fonts.Text(g, n, f, b, nx, by);
                        nx += Fonts.Width(g, n, f);
                        if (Sign(r)) { using (var b = new SolidBrush(F(Pal.Sub))) Fonts.Text(g, "%", fs, b, nx + u, by); nx += u + Fonts.Width(g, "%", fs); }
                        if (plug) bolt(nx + 5 * u, cy, 11 * u, good);
                        break;
                    }
                    case "segments":
                    {
                        dev(x, cy, 20 * u, icon);
                        int lit = pct <= 0 ? 0 : Math.Max(1, (int)Math.Round(pct * 5));
                        for (int i = 0; i < 5; i++) Pill(g, x + (26 + i * 6) * u, cy - 8 * u, 4 * u, 16 * u, i < lit ? level : track, 1.5f * u);
                        if (plug) bolt(x + 60 * u, cy, 13 * u, good);
                        break;
                    }
                    case "lowest":
                        if (r.Key == _bigKey)
                        {
                            dev(x, cy, 26 * u, level);
                            var f = Fonts.Get(11 * u);
                            Mid(g, Fonts.Elide(g, r.Name, f, 104 * u), f, F(Pal.Sub), x + 34 * u, cy - 9 * u);
                            Mid(g, LowestText(r), LookFont(14.5f), num, x + 34 * u, cy + 7 * u);
                        }
                        else
                        {
                            dev(x, cy - 3.5f * u, 17 * u, icon);
                            Pill(g, x, cy + 9 * u, R.Width, 3 * u, track); if (pct > 0) Pill(g, x, cy + 9 * u, Math.Max(3 * u, R.Width * pct), 3 * u, level);
                        }
                        break;
                    case "capsules":
                    {
                        var box = new RectangleF(x, cy - 16 * u, R.Width, 32 * u); Color chip = F(Draw.A(Pal.Text, dark ? 22 : 18));
                        var edge = RectangleF.Inflate(box, 1, 1);                     // a brush that starts just outside, so it never wraps around
                        using (var path = Draw.Round(box, 9 * u))
                        using (var lg = new LinearGradientBrush(edge, soft, chip, LinearGradientMode.Horizontal))
                        {
                            float at = (box.Width * pct + 1) / edge.Width;
                            if (pct <= 0) using (var b = new SolidBrush(chip)) g.FillPath(b, path);
                            else if (pct >= 1) using (var b = new SolidBrush(soft)) g.FillPath(b, path);
                            else
                            {
                                lg.InterpolationColors = new ColorBlend { Colors = new[] { soft, soft, chip, chip }, Positions = new[] { 0, at, Math.Min(0.999f, at + 0.008f), 1 } };
                                g.FillPath(lg, path);
                            }
                        }
                        dev(x + 9 * u, cy, 18 * u, icon);
                        string n = Num(r); var f = LookFont(14); Mid(g, n, f, num, x + 33 * u, cy);
                        if (plug) bolt(x + 38 * u + Fonts.Width(g, n, f), cy, 13 * u, num);
                        break;
                    }
                    case "gauges":
                    {
                        Pill(g, x, cy - 17 * u, 5 * u, 34 * u, track);
                        if (pct > 0) { float h = Math.Max(5 * u, 34 * u * pct); Pill(g, x, cy + 17 * u - h, 5 * u, h, level); }
                        string n = Num(r); var f = LookFont(12); float cx = x + 11 * u + (R.Width - 11 * u) / 2, w = Fonts.Width(g, n, f) + (plug ? 8 * u : 0);
                        dev(cx - 9 * u, cy - 8 * u, 18 * u, icon);
                        if (plug) bolt(cx - w / 2, cy + 10 * u, 10 * u, good);
                        Mid(g, n, f, num, cx - w / 2 + (plug ? 8 * u : 0), cy + 10 * u);
                        break;
                    }
                }
            }
        }

        /// <summary>The screen button (screen-off timer), drawn like the device icons of the chosen look.</summary>
        protected override void PaintScreenButton(Graphics g, RectangleF box, bool hover)
        {
            string c = Cfg.S(C.Dict("kind_colors"), "screen");
            int variant = (int)(Cfg.N(C.Dict("icon_variants"), "screen") ?? 0);
            Color icon = Draw.A(Pal.Text, (int)(Pal.Text.A * (hover ? 1 : 0.92)));
            if (!string.IsNullOrEmpty(c)) try { icon = Theme.C(c); } catch { }
            float px = _look == "rings" ? box.Width * 0.7f : box.Width - 8 * _u;
            var r = new RectangleF(box.X + (box.Width - px) / 2, box.Y + (box.Height - px) / 2, px, px);
            if (!hover) Catch(g, r);
            if (SolidIcons) Draw.Solid(g, "screen", r, icon, variant); else Draw.DeviceIcon(g, "screen", r, icon, variant);
        }
    }
}
