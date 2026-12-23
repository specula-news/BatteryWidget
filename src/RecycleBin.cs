// RecycleBin.cs – Windows' Recycle Bin as a small widget, made for the taskbar: shows whether it's full, a click opens it,
// a right-click offers Empty and Open, and files dropped on it go into it. Its settings are in the tray icon's menu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace BatteryWidget
{
    public struct BinState
    {
        public long Items, Bytes;
        public bool Known;
        public bool Full => Items > 0;
        public string Count => !Known ? "…" : Items <= 0 ? "Empty" : Items == 1 ? "1 item" : Items.ToString("#,0", CultureInfo.InvariantCulture) + " items";
        public string Size => SizeText(Bytes);
        public bool Same(BinState o) => o.Known == Known && o.Items == Items && o.Bytes == Bytes;
        public static string SizeText(long bytes)
        {
            double v = Math.Max(0, bytes); int u = 0; string[] names = { "bytes", "KB", "MB", "GB", "TB" };
            while (v >= 1024 && u < names.Length - 1) { v /= 1024; u++; }
            return v.ToString(u == 0 || v >= 100 ? "0" : v >= 10 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + " " + names[u];
        }
    }

    /// <summary>The Windows functions behind it. Windows packs these structures differently in 32-bit programs, hence two of each.</summary>
    public static class RecycleBin
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Info32 { public int Size; public long Bytes, Items; }
        [StructLayout(LayoutKind.Sequential, Pack = 8)] struct Info64 { public int Size; public long Bytes, Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int Query32(string root, ref Info32 i);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int Query64(string root, ref Info64 i);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")] static extern int EmptyW(IntPtr owner, string root, uint flags);

        [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
        struct Op32 { public IntPtr Owner; public uint Func; public string From, To; public ushort Flags; public int Aborted; public IntPtr Names; public string Title; }
        [StructLayout(LayoutKind.Sequential, Pack = 8, CharSet = CharSet.Unicode)]
        struct Op64 { public IntPtr Owner; public uint Func; public string From, To; public ushort Flags; public int Aborted; public IntPtr Names; public string Title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int File32(ref Op32 op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int File64(ref Op64 op);

        static bool Ask(string root, out BinState s)
        {
            s = new BinState(); int hr;
            if (IntPtr.Size == 8) { var i = new Info64 { Size = Marshal.SizeOf(typeof(Info64)) }; hr = Query64(root, ref i); s.Items = i.Items; s.Bytes = i.Bytes; }
            else { var i = new Info32 { Size = Marshal.SizeOf(typeof(Info32)) }; hr = Query32(root, ref i); s.Items = i.Items; s.Bytes = i.Bytes; }
            s.Known = hr == 0;
            return s.Known;
        }

        /// <summary>What's in the bin, all drives together. Can take a while when there is a lot in it: not on the UI thread.</summary>
        public static BinState Query()
        {
            BinState s;
            if (!Native.OnWindows) return new BinState();
            if (Ask(null, out s)) return s;
            var sum = new BinState();                                        // it wants to be asked drive by drive
            foreach (var d in DriveInfo.GetDrives())
                if (d.DriveType == DriveType.Fixed && Ask(d.Name, out s)) { sum.Items += s.Items; sum.Bytes += s.Bytes; sum.Known = true; }
            return sum;
        }

        /// <summary>Empties it, with Windows' own question first if asked for. 0 = done.</summary>
        public static int Empty(bool ask) => Native.OnWindows ? EmptyW(IntPtr.Zero, null, ask ? 0u : 1u /* SHERB_NOCONFIRMATION */) : 0;

        public static void Open() { try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }); } catch { } }

        /// <summary>Only real files and folders can go in: never a whole drive.</summary>
        public static List<string> Allowed(IEnumerable<string> paths) => paths.Where(p =>
        {
            try { return !string.IsNullOrEmpty(p) && Path.IsPathRooted(p) && Path.GetPathRoot(p).TrimEnd('\\', '/') != p.TrimEnd('\\', '/') && Path.GetFileName(p.TrimEnd('\\', '/')) != ""; }
            catch { return false; }
        }).ToList();

        /// <summary>Moves files to the bin (they can be put back). If something can't go there – too big, or a drive without a bin –
        /// Windows says so and asks before it is deleted for good.</summary>
        public static int Throw(List<string> paths)
        {
            const uint Delete = 3; const ushort AllowUndo = 0x40, WarnIfGone = 0x4000;
            string from = string.Join("\0", paths) + "\0";                   // each ends with a zero, the list with one more (added on the way)
            if (!Native.OnWindows || paths.Count == 0) return 0;
            if (IntPtr.Size == 8) { var op = new Op64 { Func = Delete, From = from, Flags = AllowUndo | WarnIfGone }; return File64(ref op); }
            else { var op = new Op32 { Func = Delete, From = from, Flags = AllowUndo | WarnIfGone }; return File32(ref op); }
        }
    }

    public class BinView : WidgetWindow
    {
        public static Dictionary<string, object> Defaults() => new Dictionary<string, object> {
            { "theme", "Auto" }, { "accent", null }, { "mode", "taskbar" }, { "scale", 1.0 }, { "opacity", 1.0 }, { "stacking", "bottom" },
            { "tb_background", false }, { "tb_offset", null }, { "tb_embed", true }, { "tb_hide_fullscreen", true }, { "locked", false }, { "pos", null },
            { "show_labels", false }, { "ask", true }, { "background", true }, { "icon", 0 }, { "icon_color", null }, { "style", "device" } };

        public BinState State;
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        volatile bool _stop;
        bool _busy;
        DateTime _opened = DateTime.MinValue;
        RectangleF _icon;
        float _u = 1;

        public BinView(Cfg cfg) : base(cfg) { Text = "Recycle Bin"; }

        // ---- what's in it ------------------------------------------------------------------------
        /// <summary>Looks every other second, on its own thread; less often when Windows needs long to count.</summary>
        public void Watch()
        {
            var t = new Thread(() =>
            {
                while (!_stop)
                {
                    var took = Stopwatch.StartNew(); var s = new BinState();
                    try { s = RecycleBin.Query(); } catch (Exception ex) { Program.Log(ex); _stop = true; }
                    if (s.Known && !s.Same(State)) Suite?.OnUi(() => Show(s));
                    _wake.WaitOne((int)Math.Max(2000, Math.Min(60000, took.ElapsedMilliseconds * 25)));
                }
            }) { IsBackground = true, Name = "Recycle bin" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public void Show(BinState s) { if (IsDisposed || s.Same(State)) return; State = s; Relayout(); }
        public override void RefreshNow() => _wake.Set();
        public override void Shutdown() { _stop = true; _wake.Set(); base.Shutdown(); }

        // ---- what it does ------------------------------------------------------------------------
        protected override bool HoverPads => true;
        protected override bool HandCursor => true;
        protected override void OnCellClick(Cell c) { OpenBin(); }
        void OpenBin()
        {
            if ((DateTime.UtcNow - _opened).TotalSeconds < 1) return;       // a double-click opens one window, not two
            _opened = DateTime.UtcNow;
            RecycleBin.Open();
        }

        void Work(Func<int> job, Action<int, BinState> done)
        {
            if (_busy) return;
            _busy = true;
            var t = new Thread(() =>
            {
                int r; var now = new BinState();
                try { r = job(); now = RecycleBin.Query(); } catch (Exception ex) { Program.Log(ex); r = -1; }
                Suite?.OnUi(() => { _busy = false; if (now.Known) Show(now); done(r, now); });
            }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);                        // Windows shows its questions and progress from this thread
            t.Start();
        }

        public void EmptyBin()
        {
            var had = State;
            Work(() => RecycleBin.Empty(C.Bool("ask", true)), (r, now) =>
            {
                if (now.Known && !now.Full && had.Full) Toast.Show("bin:" + IconNo, "Recycle Bin emptied", "Freed " + had.Size + ".", MenuTheme, 3500);
            });
        }

        void ThrowAway(IEnumerable<string> dropped)
        {
            var all = dropped.ToList(); var paths = RecycleBin.Allowed(all);
            if (paths.Count < all.Count) Toast.Show("bin:" + IconNo, "A whole drive can't go in the bin", "Drop files and folders on it.", MenuTheme, 4000);
            if (paths.Count > 0) Work(() => RecycleBin.Throw(paths), (r, now) => { });
        }

        // ---- dropping files on it ------------------------------------------------------------------
        [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr h, bool on);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint DragQueryFileW(IntPtr drop, uint i, System.Text.StringBuilder name, uint size);
        [DllImport("shell32.dll")] static extern void DragFinish(IntPtr drop);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint msg, uint action, IntPtr info);
        const int WM_DROPFILES = 0x233;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!Native.OnWindows) return;
            try
            {
                if (!Native.IsAdmin) { AllowDrop = true; return; }
                // Run as administrator, Windows only lets files from Explorer in the older way, and only when we say so.
                foreach (uint m in new uint[] { WM_DROPFILES, 0x4A, 0x49 }) ChangeWindowMessageFilterEx(Handle, m, 1, IntPtr.Zero);
                DragAcceptFiles(Handle, true);
            }
            catch (Exception ex) { Program.Log(ex); }                       // only the dropping doesn't work then
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DROPFILES)
            {
                var names = new List<string>();
                uint n = DragQueryFileW(m.WParam, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < n; i++)
                {
                    var sb = new System.Text.StringBuilder((int)DragQueryFileW(m.WParam, i, null, 0) + 1);
                    DragQueryFileW(m.WParam, i, sb, (uint)sb.Capacity); names.Add(sb.ToString());
                }
                DragFinish(m.WParam);
                ThrowAway(names);
                return;
            }
            base.WndProc(ref m);
        }

        static bool CanTake(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop) && (e.AllowedEffect & DragDropEffects.Move) != 0;
        protected override void OnDragEnter(DragEventArgs e) { e.Effect = CanTake(e) ? DragDropEffects.Move : DragDropEffects.None; Hover(e.Effect != DragDropEffects.None); }
        protected override void OnDragOver(DragEventArgs e) { e.Effect = CanTake(e) ? DragDropEffects.Move : DragDropEffects.None; }
        protected override void OnDragLeave(EventArgs e) { Hover(false); }
        protected override void OnDragDrop(DragEventArgs e)
        {
            Hover(false);
            var files = CanTake(e) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
            e.Effect = DragDropEffects.None;                                // we move them ourselves: "Move" here tells Explorer to delete them
            if (files != null) ThrowAway(files);
        }
        void Hover(bool on) { string k = on ? "bin" : null; if (k != HoverKey) { HoverKey = k; Relayout(); } }

        // ---- layout and paint ------------------------------------------------------------------------
        string Tip => "Recycle Bin\n" + (State.Full ? State.Count + ", " + State.Size : State.Count) + "\nClick to open · right-click to empty";
        void AddBin(RectangleF r) => Cells.Add(new Cell { R = r, Key = "bin", Kind = "bin", Tip = Tip });
        bool Labels => C.Bool("show_labels");
        public int IconNo => BinIcons.Valid(C.Int("icon", 0));
        /// <summary>The battery widget when it's in the taskbar too: the bin then looks like the devices there.</summary>
        BatteryView Neighbor => TaskbarMode && Suite?.Battery != null && Suite.Battery.TaskbarMode && Suite.IsOn(Suite.Battery) ? Suite.Battery : null;
        /// <summary>Drawn by the battery widget as one more device, in the look chosen there; else just the icon.</summary>
        bool LikeDevice => Neighbor != null && Tb != null && Tb.Horizontal && (C.Str("style", "device") != "icon" || Neighbor.SolidIcons);
        BinReading Reading => new BinReading(State, IconNo, OwnColor);
        RectangleF _part; float _zoom = 1;                      // where the battery widget draws it, and how much bigger than the devices

        protected override SizeF DoLayout(Graphics g)
        {
            if (!TaskbarMode)
            {
                float s = S; _icon = new RectangleF(26 * s, 13 * s, 40 * s, 40 * s);
                AddBin(new RectangleF(0, 0, 92 * s, 80 * s));
                return new SizeF(92 * s, 80 * s);
            }
            float T = Tb.Thickness, u = Math.Min(Math.Min(T / 48f, 1.26f * Dpi) * (float)C.Num("scale", 1), (T - 6 * Dpi) / 27f), grip = C.Bool("locked") ? 0 : 14 * Dpi;
            if (LikeDevice)
            {
                _zoom = Math.Min((float)C.Num("scale", 1), Math.Max(1, (T - 4 * Dpi) / Neighbor.BinHeight));
                _part = new RectangleF(8 * Dpi + grip, 0, Neighbor.BinWidth(g, Reading), T);
                AddBin(new RectangleF(_part.X, 0, _part.Width * _zoom, T));
                if (grip > 0) GripRect = new RectangleF(3 * Dpi, T * 0.2f, grip - 2 * Dpi, T * 0.6f);
                return new SizeF(_part.X + _part.Width * _zoom + 8 * Dpi, T);
            }
            float like = Neighbor?.TaskbarIconPx ?? 0, d = (float)Math.Round(Math.Min(T - 6 * Dpi, like > 0 ? like * (float)C.Num("scale", 1) : 20 * u)), side = 4 * Dpi;
            _u = u = d / 20;                                               // the text goes with the icon
            if (!Tb.Horizontal)
            {
                _icon = new RectangleF((float)Math.Round((T - d) / 2), (float)Math.Round(8 * Dpi + grip), d, d);
                AddBin(new RectangleF(0, _icon.Y - side / 2, T, d + side));
                if (grip > 0) GripRect = new RectangleF(T * 0.2f, 3 * Dpi, T * 0.6f, grip - 2 * Dpi);
                return new SizeF(T, _icon.Bottom + 8 * Dpi);
            }
            _icon = new RectangleF((float)Math.Round(6 * Dpi + side + grip), (float)Math.Round((T - d) / 2), d, d);
            float w = d + 2 * side;
            if (Labels) w += 6 * u + Math.Max(Fonts.Width(g, State.Count, Fonts.Get(12 * u, FontStyle.Regular, false, true)), State.Full ? Fonts.Width(g, State.Size, Fonts.Get(11 * u)) : 0);
            AddBin(new RectangleF(_icon.X - side, 0, w, T));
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
            if (TaskbarMode && LikeDevice)
            {
                var st = g.Save();
                g.TranslateTransform(_part.X, Tb.Thickness / 2f); g.ScaleTransform(_zoom, _zoom); g.TranslateTransform(-_part.X, -Tb.Thickness / 2f);
                if (HoverKey == null) Catch(g, Neighbor.BinIconBox(_part));
                Neighbor.PaintBin(g, Reading, _part);
                g.Restore(st);
                return;
            }
            if (HoverKey == null) Catch(g, _icon);
            BinIcons.Paint(g, _icon, IconColor, Content, IconNo, State.Full);
            if (!TaskbarMode)
            {
                var f = Fonts.Get(11.5f * S); string t = State.Count;
                using (var b = new SolidBrush(Pal.Sub)) Fonts.Text(g, t, f, b, (LayoutSize.Width - Fonts.Width(g, t, f)) / 2, 69 * S);
            }
            else if (Labels && Tb.Horizontal)
            {
                float u = _u, x = _icon.Right + 6 * u, cy = Tb.Thickness / 2f;
                var f1 = Fonts.Get(12 * u, FontStyle.Regular, false, true); var f2 = Fonts.Get(11 * u);
                Func<Font, float, float> at = (f, y) => y + (Fonts.Ascent(f) - Fonts.Descent(f)) / 2;
                using (var b = new SolidBrush(Pal.Text)) Fonts.Text(g, State.Count, f1, b, x, at(f1, State.Full ? cy - 8 * u : cy));
                if (State.Full) using (var b = new SolidBrush(Pal.Sub)) Fonts.Text(g, State.Size, f2, b, x, at(f2, cy + 8 * u));
            }
        }
        public override float VisualRadius => 18 * S;

        // ---- menu ----------------------------------------------------------------------------------
        void Set(string key, object value) { C[key] = value; Save(); InvalidateTheme(); Relayout(); Suite?.ThemeChanged(this, key, value); }
        void SetMode(string mode) { if (C.Str("mode") == mode) return; C["mode"] = mode; C["tb_offset"] = null; Save(); Suite?.RestartAll(); }

        /// <summary>The color chosen for it, else the screen button's next to it; none: the text color, like the devices.</summary>
        Color? OwnColor
        {
            get
            {
                string own = C.Str("icon_color", ""), c = !string.IsNullOrEmpty(own) ? own : Neighbor == null ? null : Cfg.S(Neighbor.C.Dict("kind_colors"), "screen");
                if (!string.IsNullOrEmpty(c)) try { return Theme.C(c); } catch { }
                return null;
            }
        }
        Color IconColor => OwnColor ?? Draw.A(Pal.Text, (int)(Pal.Text.A * 0.92));
        /// <summary>What's in it has the color of the battery levels.</summary>
        Color Content => Suite?.Battery != null ? Suite.Battery.BinContent(OwnColor) : Pal.Good;
        public Bitmap MenuIcon(int icon, Theme t) => BinIcons.Preview(icon, Color.FromArgb(255, OwnColor ?? t.Text), Color.FromArgb(255, Content));
        public void IconItems(ToolStripItemCollection it, Theme t)
        {
            for (int i = 0; i < BinIcons.Names.Length; i++) { int v = i; Menus.Item(it, BinIcons.Names[i] + (IconNo == v ? "   ✓" : ""), () => Set("icon", v), null, true, MenuIcon(v, t)); }
            Menus.Sep(it);
            bool can = Neighbor != null && Tb != null && Tb.Horizontal && !Neighbor.SolidIcons;
            Menus.Item(it, "Like the devices, with the number", () => Set("style", "device"), LikeDevice, can);
            Menus.Item(it, "Just the icon", () => Set("style", "icon"), !LikeDevice, can);
        }
        public void PickColor()
        {
            using (var dlg = new ColorDialog { Color = Color.FromArgb(255, IconColor), FullOpen = true }) if (dlg.ShowDialog() == DialogResult.OK) Set("icon_color", Theme.Hex(dlg.Color));
        }

        /// <summary>A right-click on the bin: just the two things you do with it. All its settings are in the tray icon's menu.</summary>
        public override void FillMenu(ContextMenuStrip menu, bool common)
        {
            var t = MenuTheme; var it = menu.Items; bool ask = C.Bool("ask", true);
            if (common)
            {
                Menus.Item(it, "Empty", EmptyBin, null, (State.Full || !State.Known) && !_busy);
                Menus.Item(it, "Open", OpenBin);
                return;
            }
            Menus.Item(it, "Recycle Bin · " + (State.Full ? State.Count + ", " + State.Size : State.Count.ToLowerInvariant()), null, null, false);
            Menus.Sep(it);
            Menus.Item(it, "Open Recycle Bin", OpenBin);
            Menus.Item(it, ask ? "Empty Recycle Bin…" : "Empty Recycle Bin", EmptyBin, null, (State.Full || !State.Known) && !_busy);
            Menus.Item(it, "Ask before emptying", () => Set("ask", !ask), ask);
            Menus.Sep(it);
            var mode = Menus.Sub(it, "Show as", t);
            Menus.Item(mode.DropDownItems, "Desktop widget", () => SetMode("desktop"), !TaskbarMode);
            Menus.Item(mode.DropDownItems, "On the taskbar", () => SetMode("taskbar"), TaskbarMode);
            var th = Menus.Sub(it, "Theme", t);
            foreach (var name in Themes.All.Keys) { string n = name; Menus.Item(th.DropDownItems, n == "Auto" ? "Auto (follow Windows)" : n, () => Set("theme", n), C.Str("theme", "Auto") == n); }
            Suite?.LinkItem(th.DropDownItems);
            IconItems(Menus.Sub(it, "Icon", t).DropDownItems, t);
            var look = Menus.Sub(it, "Look", t); var li = look.DropDownItems;
            Menus.Item(li, "Icon color…", PickColor);
            if (!string.IsNullOrEmpty(C.Str("icon_color", ""))) Menus.Item(li, "Same color as the other icons", () => Set("icon_color", null));
            Menus.Sep(li);
            if (TaskbarMode)
            {
                Menus.Item(li, "Show number and size", () => Set("show_labels", !Labels), Labels, !LikeDevice && (Tb == null || Tb.Horizontal));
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
            Menus.Item(pi, "Lock position", () => Set("locked", !C.Bool("locked")), C.Bool("locked"));
        }
    }
}
