// IconView.cs – a widget that is one icon, made for the taskbar: the recycle bin and the streaming button. As big as the icons
// in the battery widget next to it, and drawn in the same way.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BatteryWidget
{
    public abstract class IconView : WidgetWindow
    {
        protected static Dictionary<string, object> IconDefaults() => new Dictionary<string, object> {
            { "theme", "Auto" }, { "accent", null }, { "mode", "taskbar" }, { "scale", 1.0 }, { "opacity", 1.0 }, { "stacking", "bottom" },
            { "tb_background", false }, { "tb_offset", null }, { "tb_embed", true }, { "tb_hide_fullscreen", true }, { "locked", false }, { "pos", null },
            { "show_labels", false }, { "background", true }, { "icon_color", null } };

        protected IconView(Cfg cfg) : base(cfg) { }

        protected abstract string Id { get; }
        protected abstract string Tip { get; }
        /// <summary>Under the icon on the desktop, and next to it in the taskbar if chosen.</summary>
        protected abstract string Label { get; }
        protected virtual string SubLabel => null;
        /// <summary>solid: in the look with filled icons.</summary>
        protected abstract void PaintIcon(Graphics g, RectangleF r, bool solid);

        RectangleF _icon;
        float _u = 1;
        protected override bool HoverPads => true;
        protected override bool HandCursor => true;
        bool Labels => C.Bool("show_labels");
        void AddIcon(RectangleF r) => Cells.Add(new Cell { R = r, Key = Id, Kind = Id, Tip = Tip });
        /// <summary>The battery widget when it's in the taskbar too: the icon is then as big as the ones there.</summary>
        protected BatteryView Neighbor => TaskbarMode && Suite?.Battery != null && Suite.Battery.TaskbarMode && Suite.IsOn(Suite.Battery) ? Suite.Battery : null;

        protected override SizeF DoLayout(Graphics g)
        {
            if (!TaskbarMode)
            {
                float s = S; _icon = new RectangleF(26 * s, 13 * s, 40 * s, 40 * s);
                AddIcon(new RectangleF(0, 0, 92 * s, 80 * s));
                return new SizeF(92 * s, 80 * s);
            }
            float T = Tb.Thickness, u = Math.Min(Math.Min(T / 48f, 1.26f * Dpi) * (float)C.Num("scale", 1), (T - 6 * Dpi) / 27f), grip = C.Bool("locked") ? 0 : 14 * Dpi;
            float like = Neighbor?.TaskbarIconPx ?? 0, d = (float)Math.Round(Math.Min(T - 6 * Dpi, like > 0 ? like * (float)C.Num("scale", 1) : 20 * u)), side = 4 * Dpi;
            _u = u = d / 20;                                               // the text goes with the icon
            if (!Tb.Horizontal)
            {
                _icon = new RectangleF((float)Math.Round((T - d) / 2), (float)Math.Round(8 * Dpi + grip), d, d);
                AddIcon(new RectangleF(0, _icon.Y - side / 2, T, d + side));
                if (grip > 0) GripRect = new RectangleF(T * 0.2f, 3 * Dpi, T * 0.6f, grip - 2 * Dpi);
                return new SizeF(T, _icon.Bottom + 8 * Dpi);
            }
            _icon = new RectangleF((float)Math.Round(6 * Dpi + side + grip), (float)Math.Round((T - d) / 2), d, d);
            float w = d + 2 * side;
            if (Labels) w += 6 * u + Math.Max(Fonts.Width(g, Label, Fonts.Get(12 * u, FontStyle.Regular, false, true)), SubLabel != null ? Fonts.Width(g, SubLabel, Fonts.Get(11 * u)) : 0);
            AddIcon(new RectangleF(_icon.X - side, 0, w, T));
            if (grip > 0) GripRect = new RectangleF(3 * Dpi, T * 0.2f, grip - 2 * Dpi, T * 0.6f);
            return new SizeF(_icon.X - side + w + 6 * Dpi, T);
        }

        protected override void DoPaint(Graphics g)
        {
            if (TaskbarMode) PaintTaskbarBackground(g);
            else if (C.Bool("background", true))
            {
                var rect = new RectangleF(0.5f, 0.5f, LayoutSize.Width - 1, LayoutSize.Height - 1);
                using (var path = Draw.Round(rect, 18 * S))
                {
                    if (!Backdrop(g, path, rect)) using (var b = new SolidBrush(Pal.Bg)) g.FillPath(b, path);
                    using (var p = new Pen(Pal.Metal ? Draw.A(Pal.Accent, 150) : Pal.Border, 1)) g.DrawPath(p, path);
                }
            }
            if (HoverKey == null) Catch(g, _icon);
            PaintIcon(g, _icon, Neighbor != null && Neighbor.SolidIcons);
            if (!TaskbarMode)
            {
                var f = Fonts.Get(11.5f * S); string t = Label;
                using (var b = new SolidBrush(Pal.Sub)) Fonts.Text(g, t, f, b, (LayoutSize.Width - Fonts.Width(g, t, f)) / 2, 69 * S);
            }
            else if (Labels && Tb.Horizontal)
            {
                float u = _u, x = _icon.Right + 6 * u, cy = Tb.Thickness / 2f; bool two = SubLabel != null;
                var f1 = Fonts.Get(12 * u, FontStyle.Regular, false, true); var f2 = Fonts.Get(11 * u);
                Func<Font, float, float> at = (f, y) => y + (Fonts.Ascent(f) - Fonts.Descent(f)) / 2;
                using (var b = new SolidBrush(Pal.Text)) Fonts.Text(g, Label, f1, b, x, at(f1, two ? cy - 8 * u : cy));
                if (two) using (var b = new SolidBrush(Pal.Sub)) Fonts.Text(g, SubLabel, f2, b, x, at(f2, cy + 8 * u));
            }
        }
        public override float VisualRadius => 18 * S;

        // ---- colors and menus -------------------------------------------------------------------------
        /// <summary>The color chosen for it, else the screen button's next to it; none: the text color, like the devices.</summary>
        protected virtual Color? OwnColor
        {
            get
            {
                string own = C.Str("icon_color", ""), c = !string.IsNullOrEmpty(own) ? own : Neighbor == null ? null : Cfg.S(Neighbor.C.Dict("kind_colors"), "screen");
                if (!string.IsNullOrEmpty(c)) try { return Theme.C(c); } catch { }
                return null;
            }
        }
        protected virtual Color IconColor => OwnColor ?? Draw.A(Pal.Text, (int)(Pal.Text.A * 0.92));
        public void PickColor()
        {
            using (var dlg = new ColorDialog { Color = Color.FromArgb(255, IconColor), FullOpen = true }) if (dlg.ShowDialog() == DialogResult.OK) Set("icon_color", Theme.Hex(dlg.Color));
        }

        protected void Set(string key, object value) { C[key] = value; Save(); InvalidateTheme(); Relayout(); Suite?.ThemeChanged(this, key, value); }
        void SetMode(string mode) { if (C.Str("mode") == mode) return; C["mode"] = mode; C["tb_offset"] = null; Save(); Suite?.RestartAll(); }

        /// <summary>The button's own settings: in "Menu" when it is right-clicked, and in the tray icon's menu.</summary>
        protected abstract void Settings(ToolStripItemCollection it, Theme t);
        /// <summary>The line "Menu" in a right-click on the button: its settings, and what every widget has in its menu.</summary>
        protected void MenuSub(ToolStripItemCollection it, Theme t, Action<ToolStripItemCollection> first = null)
        {
            var m = Menus.Sub(it, "Menu", t).DropDownItems; if (first != null) { first(m); Menus.Sep(m); }
            Settings(m, t);
            if (Suite == null) return;
            Menus.Sep(m); Suite.FillCommon(m, t);
        }

        /// <summary>Show as, Theme, Look, Position and the lock. labels: what "Show …" is called here, or null.</summary>
        protected void LookMenus(ToolStripItemCollection it, Theme t, Action afterTheme, string labels)
        {
            var mode = Menus.Sub(it, "Show as", t);
            Menus.Item(mode.DropDownItems, "Desktop widget", () => SetMode("desktop"), !TaskbarMode);
            Menus.Item(mode.DropDownItems, "On the taskbar", () => SetMode("taskbar"), TaskbarMode);
            var th = Menus.Sub(it, "Theme", t);
            foreach (var name in Themes.All.Keys) { string n = name; Menus.Item(th.DropDownItems, n == "Auto" ? "Auto (follow Windows)" : n, () => Set("theme", n), C.Str("theme", "Auto") == n); }
            Suite?.LinkItem(th.DropDownItems);
            afterTheme?.Invoke();
            var look = Menus.Sub(it, "Look", t); var li = look.DropDownItems;
            Menus.Item(li, "Icon color…", PickColor);
            if (!string.IsNullOrEmpty(C.Str("icon_color", ""))) Menus.Item(li, "Standard color", () => Set("icon_color", null));
            Menus.Sep(li);
            if (TaskbarMode)
            {
                if (labels != null) Menus.Item(li, labels, () => Set("show_labels", !Labels), Labels, Tb == null || Tb.Horizontal);
                Menus.Item(li, "Background", () => Set("tb_background", !C.Bool("tb_background")), C.Bool("tb_background"));
            }
            else
            {
                Menus.Item(li, "Background", () => Set("background", !C.Bool("background", true)), C.Bool("background", true));
                Menus.Item(li, "Blend with the wallpaper (frosted glass)", () => Set("blend", !C.Bool("blend")), C.Bool("blend"));
            }
            Menus.Sep(li);
            var size = Menus.Sub(li, "Size", t);
            foreach (var v0 in new[] { 0.8, 0.9, 1.0, 1.15, 1.3, 1.5 }) { double v = v0; Menus.Item(size.DropDownItems, Math.Round(v * 100) + "%", () => Set("scale", v), Math.Abs(C.Num("scale", 1) - v) < 0.01); }
            var op = Menus.Sub(li, "Opacity", t);
            foreach (var v0 in new[] { 1.0, 0.9, 0.8, 0.7, 0.6 }) { double v = v0; Menus.Item(op.DropDownItems, Math.Round(v * 100) + "%", () => { C["opacity"] = v; Save(); ApplyOpacity(); }, Math.Abs(C.Num("opacity", 1) - v) < 0.01); }
            var pos = Menus.Sub(it, "Position", t); var pi = pos.DropDownItems;
            if (TaskbarMode)
            {
                Menus.Item(pi, "Drag it, or the handle (the line), to move it", null, null, false);
                Menus.Item(pi, "Move to the default spot", ResetTaskbarSpot);
                CrossItems(pi);
            }
            else foreach (var p in new[] { new[] { "wallpaper", "Part of the wallpaper (behind desktop icons)" }, new[] { "bottom", "On the desktop (behind windows)" }, new[] { "normal", "Normal" }, new[] { "top", "Always on top" } })
                { string k = p[0]; Menus.Item(pi, p[1], () => { C["stacking"] = k; Save(); Suite?.RestartAll(); }, C.Str("stacking", "bottom") == k); }
            Menus.Item(it, "Lock position", () => Set("locked", !C.Bool("locked")), C.Bool("locked"));
        }
    }
}
