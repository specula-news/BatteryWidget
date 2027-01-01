// WidgetMenus.cs – the menus. Every widget's has the same shape, so that a thing is always in the same place:
//   what you do with it
//   what it shows
//   Look · Position · Lock position · Hide this widget
//   Other widgets · Tools · Program and updates · Quit
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace BatteryWidget
{
    /// <summary>A submenu that is only made when it is opened: every widget can be reached from every menu, and none of that costs anything until somebody looks.</summary>
    public sealed class LazyItem : ToolStripMenuItem
    {
        readonly Action<ToolStripItemCollection> _fill; bool _done;
        public LazyItem(string text, Action<ToolStripItemCollection> fill) : base(text) { _fill = fill; DropDownItems.Add(new ToolStripMenuItem("…") { Enabled = false }); DropDownOpening += (s, e) => Fill(); }
        public LazyItem Fill() { if (_done) return this; _done = true; var old = DropDownItems[0]; DropDownItems.Clear(); old.Dispose(); _fill(DropDownItems); return this; }
    }

    public abstract partial class WidgetWindow
    {
        // ---- what is different from widget to widget ------------------------------------------------------
        /// <summary>What you do with it.</summary>
        protected virtual void Actions(ToolStripItemCollection it, Theme t) { }
        /// <summary>What it shows and tells.</summary>
        protected virtual void Shows(ToolStripItemCollection it, Theme t) { }
        /// <summary>Its designs.</summary>
        protected virtual void Styles(ToolStripItemCollection it, Theme t) { }
        /// <summary>Its own colors and icons.</summary>
        protected virtual void Colors(ToolStripItemCollection it, Theme t) { }
        /// <summary>Parts of it that can be left out: names, the background.</summary>
        protected virtual void Parts(ToolStripItemCollection it, Theme t) { }
        /// <summary>Saves a setting and draws the widget again.</summary>
        protected abstract void Change(string key, object value);
        /// <summary>Chooses its accent color; null: this widget has none of its own.</summary>
        protected virtual Action AccentPicker => null;
        /// <summary>It can also float above the taskbar, for a PC whose taskbar doesn't take it in.</summary>
        protected virtual bool CanFloat => false;
        /// <summary>What Shift + drag moves; null: nothing.</summary>
        protected virtual string Sortable => null;

        // ---- what is the same -----------------------------------------------------------------------------
        /// <summary>A group of lines with a line under it, if there are any.</summary>
        static void Group(ToolStripItemCollection it, Action fill) { int n = it.Count; fill(); if (it.Count > n) Menus.Sep(it); }

        /// <summary>All of this widget's own lines: in its menu, and under its name in the menus of the others and of the tray icon.</summary>
        public virtual void OwnMenu(ToolStripItemCollection it, Theme t)
        {
            Group(it, () => Actions(it, t)); Group(it, () => Shows(it, t));
            LookMenu(it, t); PositionMenu(it, t);
            Menus.Item(it, "Lock position", () => Change("locked", !C.Bool("locked")), C.Bool("locked"));
            Menus.Item(it, "Hide this widget", () => Suite?.Show(this, false));
        }
        /// <summary>A right-click on it. common: with the lines for everything else.</summary>
        public virtual void FillMenu(ContextMenuStrip menu, bool common)
        {
            OwnMenu(menu.Items, MenuTheme); if (common && Suite != null) { Menus.Sep(menu.Items); Suite.FillCommon(menu.Items, MenuTheme, this); }
        }

        void LookMenu(ToolStripItemCollection it, Theme t)
        {
            var li = Menus.Sub(it, "Look", t).DropDownItems; var st = Menus.Sub(li, "Style", t); Styles(st.DropDownItems, t); if (st.DropDownItems.Count == 0) { li.Remove(st); st.Dispose(); }
            var th = Menus.Sub(li, "Theme", t).DropDownItems; string now = C.Str("theme", "Auto");
            foreach (var name in Themes.All.Keys) { string n = name; Menus.Item(th, n == "Auto" ? "Auto (follow Windows)" : n, () => Change("theme", n), now == n); }
            Menus.Sep(th); Suite?.LinkItem(th);
            if (AccentPicker != null) { Menus.Item(th, "Accent color…", AccentPicker); if (C.Str("accent", "") != "") Menus.Item(th, "The theme's own accent color", () => Change("accent", null)); }
            Colors(li, t); Menus.Sep(li); Group(li, () => Parts(li, t));
            var size = Menus.Sub(li, "Size", t).DropDownItems; foreach (var v0 in new[] { 0.8, 0.9, 1.0, 1.15, 1.3, 1.5 }) { double v = v0; Menus.Item(size, Math.Round(v * 100) + "%", () => Change("scale", v), Math.Abs(C.Num("scale", 1) - v) < 0.01); }
            var op = Menus.Sub(li, "Opacity", t).DropDownItems; foreach (var v0 in new[] { 1.0, 0.9, 0.8, 0.7, 0.6 }) { double v = v0; Menus.Item(op, Math.Round(v * 100) + "%", () => { C["opacity"] = v; Save(); ApplyOpacity(); }, Math.Abs(C.Num("opacity", 1) - v) < 0.01); }
        }
        /// <summary>The background, the same words everywhere.</summary>
        protected void Backgrounds(ToolStripItemCollection it, bool plain = true)
        {
            string key = TaskbarMode ? "tb_background" : "background"; bool on = C.Bool(key, !TaskbarMode);
            if (plain) Menus.Item(it, "Background", () => Change(key, !on), on);
            if (!TaskbarMode) Menus.Item(it, "Blend with the wallpaper (frosted glass)", () => Change("blend", !C.Bool("blend")), C.Bool("blend"));
        }

        protected void GoTo(string mode) { if (C.Str("mode", "desktop") == mode) return; C["mode"] = mode; C["tb_offset"] = null; Save(); Suite?.RestartAll(); }
        void Float(bool on) { if (C.Bool("tb_embed", true) != on) return; C["tb_embed"] = !on; C["tb_again"] = 1; Save(); Suite?.RestartAll(); }

        void PositionMenu(ToolStripItemCollection it, Theme t)
        {
            var pi = Menus.Sub(it, "Position", t).DropDownItems;
            Menus.Item(pi, "On the taskbar", () => GoTo("taskbar"), TaskbarMode);
            Menus.Item(pi, "On the desktop", () => GoTo("desktop"), !TaskbarMode);
            Menus.Sep(pi);
            if (TaskbarMode)
            {
                Menus.Item(pi, "Back to its usual spot", ResetTaskbarSpot);
                var f = Menus.Sub(pi, "Higher or lower", t).DropDownItems; Menus.Item(f, "A little higher", () => Nudge(-2)); Menus.Item(f, "A little lower", () => Nudge(2)); Menus.Item(f, "In the middle", () => Nudge(0), Math.Abs(C.Num("tb_cross", 0)) < 0.1);
                if (CanFloat)
                {
                    bool inside = C.Bool("tb_embed", true); Menus.Sep(pi); Menus.Item(pi, "Inside the taskbar (recommended)", () => Float(false), inside); Menus.Item(pi, "Floating above the taskbar", () => Float(true), !inside);
                    if (!inside) Menus.Item(pi, "Hide during full-screen games and video", () => Change("tb_hide_fullscreen", !C.Bool("tb_hide_fullscreen", true)), C.Bool("tb_hide_fullscreen", true));
                }
                Menus.Sep(pi); Menus.Item(pi, "Drag the handle (the line) to move it; up out of the taskbar puts it on the desktop", null, null, false);
            }
            else
            {
                foreach (var p in new[] { new[] { "wallpaper", "Part of the wallpaper (behind desktop icons)" }, new[] { "bottom", "Behind windows" }, new[] { "normal", "Like a window" }, new[] { "top", "Always on top" } })
                { string k = p[0]; Menus.Item(pi, p[1], () => { C["stacking"] = k; Save(); Suite?.RestartAll(); }, C.Str("stacking", "bottom") == k); }
                Menus.Sep(pi); Menus.Item(pi, "Drag anywhere to move it; widgets snap together (not with Alt)", null, null, false);
            }
            if (Sortable != null) Menus.Item(pi, "Shift + drag " + Sortable + " to change the order", null, null, false);
        }
    }

    public partial class Suite
    {
        /// <summary>Switches a widget on or off.</summary>
        public void Show(WidgetWindow w, bool on) { if (w is BatteryView) SetBattery(on); else if (w is SystemView) SetSystem(on); else if (w is WeatherView) SetWeather(on); else if (w is BinView) SetBin(on); else if (w is StreamView) SetStream(on); }

        /// <summary>Everything that can be on the screen. One that is on has its whole menu here; one that is off comes with a click. but: the widget whose menu this is.</summary>
        void WidgetList(ToolStripItemCollection it, Theme t, WidgetWindow but)
        {
            Action<string, WidgetWindow, bool, Action<bool>> one = (name, w, on, set) =>
            {
                if (w != null && w == but) return;
                if (on && w != null) Menus.Lazy(it, name, t, x => w.OwnMenu(x, t)).Checked = true; else Menus.Item(it, name, () => set(true), false);
            };
            one("Batteries", Battery, Cfg.Bool("show_battery", true), SetBattery); one("System monitor", System, Cfg.Bool("show_system", true), SetSystem); one("Weather", Weather, Cfg.Bool("show_weather", true), SetWeather);
            one("Recycle bin", Bin, BinOn, SetBin); one("Streaming", Stream, StreamOn, SetStream);
            if (Overlay != null) Menus.Lazy(it, "In-game overlay", t, x => Overlay.Menu(x, t)).Checked = Overlay.On;
        }

        /// <summary>The last lines of every menu.</summary>
        public void FillCommon(ToolStripItemCollection it, Theme t, WidgetWindow from)
        {
            if (from != null) Menus.Lazy(it, "Other widgets", t, x => WidgetList(x, t, from));
            Menus.Lazy(it, "Tools", t, x => { if (Overclock != null) { Menus.Item(x, "Cloud settings…", OpenCloud); Menus.Item(x, "Overclock…", OpenOverclock); } Pin?.Menu(x, t); });
            Menus.Lazy(it, "Program and updates", t, x => ProgramItems(x, t));
            Menus.Item(it, "Quit", QuitAll);
        }

        void ProgramItems(ToolStripItemCollection it, Theme t)
        {
            string repo = Updater.Repo(Cfg); bool quiet = Cfg.Bool("update_check", true);
            Menus.Item(it, "Battery Widget " + Program.Version, null, null, false);
            Menus.Item(it, "Check for updates now", () => CheckUpdates(true));
            Menus.Item(it, "Check quietly at every start", () => { Cfg["update_check"] = !quiet; Cfg.Save(); }, quiet);
            Menus.Item(it, repo != "" ? "Updates come from github.com/" + repo + "…" : "Set where updates come from…", SetUpdateSource);
            if (!Native.OnWindows) return;
            Menus.Sep(it);
            Menus.Item(it, "Start with Windows", () => ToggleAutostart(), WinUtil.AutostartOn(Program.AppId));
            Menus.Item(it, "Run as administrator (CPU temperature, FPS, overclocking)", ToggleAdmin, Cfg.Bool("run_as_admin") && Native.IsAdmin);
        }

        /// <summary>The tray icon's menu: the widgets, and the same last lines.</summary>
        public void FillTray(ContextMenuStrip menu)
        {
            foreach (var old in menu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();      // also frees the submenus that were opened
            menu.Items.Clear(); var t = Battery.MenuTheme; Menus.Style(menu, t);
            WidgetList(menu.Items, t, null); Menus.Sep(menu.Items); FillCommon(menu.Items, t, null);
        }
    }
}
