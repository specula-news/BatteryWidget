// RecycleBin.cs – Windows' Recycle Bin as a small widget, made for the taskbar: shows whether it's full, a click opens it,
// a right-click offers Empty, Open and Menu (its settings), and files dropped on it go into it.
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

    public class BinView : IconView
    {
        public static Dictionary<string, object> Defaults() { var d = IconDefaults(); d["ask"] = true; d["icon"] = 0; return d; }

        public BinState State;
        readonly AutoResetEvent _wake = new AutoResetEvent(false);
        volatile bool _stop;
        bool _busy;
        DateTime _opened = DateTime.MinValue;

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

        // ---- how it looks ------------------------------------------------------------------------------
        protected override string Id => "bin";
        protected override string Tip => "Recycle Bin\n" + (State.Full ? State.Count + ", " + State.Size : State.Count) + "\nClick to open · right-click to empty";
        protected override string Label => State.Count;
        protected override string SubLabel => State.Full ? State.Size : null;
        public int IconNo => BinIcons.Valid(C.Int("icon", 0));
        /// <summary>What's in it has the color of the battery levels.</summary>
        Color Content => Suite?.Battery != null ? Suite.Battery.BinContent(OwnColor) : Pal.Good;
        protected override void PaintIcon(Graphics g, RectangleF r, bool solid)
        {
            if (solid) BinIcons.PaintSolid(g, r, Draw.A(Pal.Text, Pal.Text.GetBrightness() > 0.5f ? 80 : 62), Content, IconNo, State.Full);
            else BinIcons.Paint(g, r, IconColor, Content, IconNo, State.Full);
        }

        // ---- menu ----------------------------------------------------------------------------------
        public Bitmap MenuIcon(int icon, Theme t) => BinIcons.Preview(icon, Color.FromArgb(255, OwnColor ?? t.Text), Color.FromArgb(255, Content));

        // ---- the menu ----------------------------------------------------------------------------------------
        protected override string LabelsText => "Number and size";
        protected override void Actions(ToolStripItemCollection it, Theme t)
        {
            if (Brief) return;
            Menus.Item(it, "Recycle Bin · " + (State.Full ? State.Count + ", " + State.Size : State.Count.ToLowerInvariant()), null, null, false);
            Menus.Item(it, "Empty", EmptyBin, null, (State.Full || !State.Known) && !_busy); Menus.Item(it, "Open", OpenBin);
        }
        protected override void Shows(ToolStripItemCollection it, Theme t) { bool ask = C.Bool("ask", true); Menus.Item(it, "Ask before emptying", () => Set("ask", !ask), ask); }
        protected override void Colors(ToolStripItemCollection it, Theme t)
        {
            var ic = Menus.Sub(it, "Icon", t).DropDownItems; for (int i = 0; i < BinIcons.Names.Length; i++) { int v = i; Menus.Item(ic, BinIcons.Names[i] + (IconNo == v ? "   ✓" : ""), () => Set("icon", v), null, true, MenuIcon(v, t)); }
            base.Colors(it, t);
        }
        /// <summary>A right-click on the bin: the two things you do with it, and the menu with everything else.</summary>
        public override void FillMenu(ContextMenuStrip menu, bool common)
        {
            if (!common) { base.FillMenu(menu, false); return; }
            var t = MenuTheme; var it = menu.Items; Menus.Item(it, "Empty", EmptyBin, null, (State.Full || !State.Known) && !_busy); Menus.Item(it, "Open", OpenBin); MenuSub(it, t);
        }
    }
}
