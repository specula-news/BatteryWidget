// Overclock.cs – the graphics card's clocks, power limit, temperature limit and fan, with presets. Something new goes back by itself
// unless you keep it, and after a crash nothing is set at the start.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace BatteryWidget
{
    /// <summary>Shared: it is to be on the server too. By: under this name; null = the user's.</summary>
    public class Preset { public string Name, By; public Tune Tune; public bool Shared; }

    /// <summary>What is set on the card and what is kept of it. Used from one thread at a time (Lock).</summary>
    public class Overclock
    {
        public const int TrialSeconds = 20;
        public static Dictionary<string, object> Defaults() => new Dictionary<string, object> { { "presets", new List<object>() }, { "start", false } };
        /// <summary>Presets that come with the program, each for one kind of card only.</summary>
        static readonly Tuple<string, string, Tune>[] Ready = { Tuple.Create("Lolish", "RTX 4080 SUPER", new Tune { Core = 145, Mem = 1300, Power = 80, Temp = 77 }) };

        public readonly Cfg C; public readonly object Lock = new object(); readonly Func<ICard> _open; ICard _card; bool _tried;
        public string Why { get; private set; }
        /// <summary>For the tests: when this PC was started.</summary>
        public Func<DateTime> Booted = () => DateTime.UtcNow - TimeSpan.FromMilliseconds(GetTickCount64());
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();

        public Overclock(Cfg c, Func<ICard> open = null) { C = c; _open = open; }
        public ICard Card
        {
            get
            {
                if (_tried) return _card; _tried = true; string why = null;
                try { _card = _open != null ? _open() : Native.OnWindows ? NvCard.Open(out why) : null; } catch (Exception ex) { why = ex.Message; }
                Why = _card == null ? why ?? "Only for NVIDIA cards." : null;
                if (_card != null && C.Int("ready") < 2)                   // once: what somebody deletes stays deleted
                {
                    var all = Presets(); foreach (var r in Ready) if (_card.Name.IndexOf(r.Item2, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var p = all.FirstOrDefault(x => x.Name == r.Item1); if (p == null && C.Int("ready") == 0) all.Add(p = new Preset { Name = r.Item1, Tune = r.Item3 });
                        if (p != null && p.Tune.Same(r.Item3)) { p.Shared = true; p.By = r.Item1; }      // (since the server keeps them: this one too)
                    }
                    Presets(all); C["ready"] = 2; C.Save();
                }
                return _card;
            }
        }

        // ---- presets ----
        public List<Preset> Presets() => C.List("presets").OfType<Dictionary<string, object>>().Select(d => new Preset { Name = Cfg.S(d, "name", ""), Tune = Tune.Load(d), Shared = d.ContainsKey("share") && d["share"] is bool b && b, By = Cfg.S(d, "by") }).Where(p => p.Name != "" && p.Tune != null).ToList();
        void Presets(List<Preset> all) => C["presets"] = all.Select(p => { var d = p.Tune.Save(); d["name"] = p.Name; if (p.Shared) d["share"] = true; if (p.By != null) d["by"] = p.By; return (object)d; }).ToList();
        public void SavePreset(string name, Tune t, bool share = false) { var all = Presets(); all.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)); all.Add(new Preset { Name = name, Tune = t.Copy(), Shared = share }); Presets(all); C.Save(); }
        public void Share(string name, bool on) { var all = Presets(); foreach (var p in all.Where(p => p.Name == name)) p.Shared = on; Presets(all); C.Save(); }
        /// <summary>Where the shared ones are kept; null: no address is known.</summary>
        public Func<PresetServer> Server = () => null;
        /// <summary>The name that goes with them.</summary>
        public Func<string> UsualName = () => Environment.UserName;
        public string Me { get { string s = C.Str("me").Trim(); return s != "" ? s : UsualName(); } set { C["me"] = value.Trim(); C.Save(); } }
        /// <summary>Somebody else's numbers, held to what this card can do.</summary>
        public Tune Fit(Tune t) => new Tune { Core = Card.Core.Can ? Near(Card.Core, 500, 500).In(t.Core) : 0, Mem = Card.Mem.Can ? Near(Card.Mem, 1000, 3000).In(t.Mem) : 0, Power = Card.Power.In(t.Power), Temp = Card.Temp.Can ? Card.Temp.In(t.Temp > 0 ? t.Temp : Card.Temp.Usual) : 0, Fan = t.Fan.HasValue && Card.Fan.Can ? (int?)Card.Fan.In(t.Fan.Value) : null };
        /// <summary>The driver allows more than any card can do: sliders that go that far can't be aimed.</summary>
        public static Range Near(Range r, int down, int up) => r.Can ? new Range { Min = Math.Max(r.Min, -down), Max = Math.Min(r.Max, up) } : r;
        public void DropPreset(string name) { var all = Presets(); all.RemoveAll(p => p.Name == name); Presets(all); C.Save(); }
        public Tune Standard => new Tune { Temp = Card?.Temp.Usual ?? 0 };

        // ---- trying, keeping, going back ----
        Tune _before;
        /// <summary>On the card, but not kept yet.</summary>
        public Tune Trial { get; private set; }
        public Tune Kept => Tune.Load(C["kept"]);
        public bool AtStart { get { return C.Bool("start"); } set { C["start"] = value; C.Save(); } }

        /// <summary>Sets the card, for now. "" or what didn't work.</summary>
        public string Try(Tune t)
        {
            lock (Lock)
            {
                if (Trial == null) _before = Card.Set();
                C["trial"] = t.Save(); C.Save();                           // on the disk before the card gets it: a PC that freezes now can't write any more
                Trial = t.Copy(); return Card.Apply(t);
            }
        }
        public void Keep()
        {
            lock (Lock)
            {
                if (Trial == null) return; var t = Trial; Trial = null; C["trial"] = null;
                if (t.Same(Standard)) { C["kept"] = null; C["start"] = false; Mark(false); } else { C["kept"] = t.Save(); Mark(true); }
                C.Save();
            }
        }
        public string Back()
        {
            lock (Lock) { if (Trial == null) return ""; Trial = null; string no = Card.Apply(_before); C["trial"] = null; C.Save(); return no; }
        }

        /// <summary>From somebody's shared settings, and wanted: the window tries it. After ten minutes it is forgotten, so that it never comes as a surprise.</summary>
        public Tune Wanted
        {
            get { var at = C.NumOrNull("wanted_at"); return at != null && Math.Abs((DateTime.UtcNow - new DateTime(2020, 1, 1)).TotalSeconds - at.Value) < 600 ? Tune.Load(C["wanted"]) : null; }
            set { C["wanted"] = value?.Save(); C["wanted_at"] = value == null ? null : (object)Math.Round((DateTime.UtcNow - new DateTime(2020, 1, 1)).TotalSeconds); C.Save(); }
        }
        /// <summary>Puts back what was kept before somebody's overclock was (null: nothing). "" or what didn't work.</summary>
        public string Return(Tune was)
        {
            lock (Lock)
            {
                if (Trial != null) Back(); string no = Card.Apply(was ?? Standard); if (no != "") return no;
                C["kept"] = was?.Save(); if (was == null) C["start"] = false; Mark(was != null); C.Save(); return "";
            }
        }

        // ---- the mark: these settings are on the card since that start of the PC. It is taken away when the PC is shut down as it should be. ----
        void Mark(bool on) => C["mark"] = on ? (object)Math.Round((Booted() - new DateTime(2020, 1, 1)).TotalSeconds) : null;
        bool Marked => C.NumOrNull("mark") != null;
        /// <summary>The PC was started again without having been shut down: it froze, crashed, or lost its power.</summary>
        bool Crashed { get { var m = C.NumOrNull("mark"); return m != null && Math.Abs((Booted() - new DateTime(2020, 1, 1)).TotalSeconds - m.Value) > 120; } }

        /// <summary>When the program starts. What to tell the user, or null. set: whether it was put on the card.</summary>
        public string Begin(out bool set)
        {
            set = false;
            lock (Lock)
            {
                var trial = Tune.Load(C["trial"]);
                if (trial != null)
                {
                    bool same = !Crashed && Card != null; C["trial"] = null; C["start"] = false; Mark(false); C.Save();
                    if (same && trial.Same(Card.Set())) Card.Apply(Standard);      // only this program stopped: the card still has them
                    return "The last overclock (" + trial.Say() + ") was never kept: the PC or this program stopped while it was tried. The card runs at its standard clocks.";
                }
                if (Kept == null) return null;
                if (Crashed) { Mark(false); C.Save(); return AtStart ? "The PC wasn't shut down properly the last time, so the overclock isn't used now. If it was a crash, use a little less. Tray icon › Tools › Overclock… sets it again." : null; }
                if (!AtStart || Card == null) return null;
                if (!Native.IsAdmin && _open == null) return "The overclock wasn't set: Battery Widget has to run as administrator for that.";
                string no = Card.Set().Same(Kept) ? "" : Card.Apply(Kept); set = no == ""; if (set) Mark(true); C.Save();
                return no == "" ? null : "The overclock wasn't set completely: " + no;
            }
        }

        /// <summary>Now and then: is it still so? After sleep it is set again; if the driver started again by itself, it isn't.</summary>
        public string Look(bool slept)
        {
            lock (Lock)
            {
                var k = Kept; if (Trial != null || k == null || !Marked || Card == null) return null;
                var now = Card.Set(); if (now.Core != 0 || now.Mem != 0 || (k.Core == 0 && k.Mem == 0)) return null;
                if (slept) { Card.Apply(k); return null; }
                Mark(false); C.Save(); return "The graphics card went back to its standard clocks. The driver was started again, often because the overclock was a little too much.";
            }
        }

        /// <summary>The program or the PC stops as it should. quit: nobody looks after a fan with a fixed speed any more.</summary>
        public void Leave(bool quit)
        {
            if (!Monitor.TryEnter(Lock, 1500)) return;
            try
            {
                if (Trial != null) Back(); if (!Marked) return;
                if (quit && _card != null && Kept?.Fan != null) { var t = _card.Set(); t.Fan = null; _card.Apply(t); }
                Mark(false); C.Save();
            }
            catch { } finally { Monitor.Exit(Lock); }
        }

        /// <summary>Other programs that set the card: two of them take turns in undoing each other.</summary>
        public static string Other()
        {
            foreach (var x in new[] { new[] { "MSIAfterburner", "MSI Afterburner" }, new[] { "PrecisionX_x64", "EVGA Precision" }, new[] { "GPUTweakIII", "ASUS GPU Tweak" }, new[] { "FireStorm", "ZOTAC FireStorm" }, new[] { "ThunderMaster", "ThunderMaster" } })
                try { var ps = Process.GetProcessesByName(x[0]); foreach (var p in ps) p.Dispose(); if (ps.Length > 0) return x[1]; } catch { }
            return null;
        }
    }

    /// <summary>A line with a name, a slider and its value. Mouse, wheel, arrow keys; a double click is the standard value.</summary>
    public class Slide : Control
    {
        readonly Theme T; readonly string _name; readonly Func<int, string> _say; readonly Range R; readonly int _step; int _v; bool _drag, _hot;
        public event Action Moved;
        public Slide(Theme t, string name, Range r, int step, Func<int, string> say)
        {
            T = t; _name = name; R = r; _step = step; _say = say; _v = r.In(r.Usual); Enabled = r.Can; TabStop = r.Can; Size = new Size(540, 40); Cursor = r.Can ? Cursors.Hand : Cursors.Default; AccessibleName = name; AccessibleRole = AccessibleRole.Slider;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        }
        public int Value { get { return _v; } set { int v = R.In(value); if (v == _v) return; _v = v; Invalidate(); Moved?.Invoke(); } }
        public bool Off { get { return _off; } set { _off = value; Invalidate(); } } bool _off;
        RectangleF Track => new RectangleF(Width * 0.36f, Height / 2f - Height * 0.05f, Width * 0.44f, Height * 0.1f);
        float At(int v) => Track.Left + Track.Width * (R.Can ? (v - R.Min) / (float)(R.Max - R.Min) : 0);
        void To(int x) { float p = Math.Max(0, Math.Min(1, (x - Track.Left) / Track.Width)); int v = (int)Math.Round((R.Min + p * (R.Max - R.Min)) / _step) * _step; if (R.Usual >= R.Min && Math.Abs(At(R.Usual) - x) < Height * 0.12f) v = R.Usual; Value = v; }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left || !R.Can) return; Focus(); _drag = true; if (e.Clicks == 2) { _drag = false; Value = R.Usual; } else if (e.X > Track.Left - Height / 2f) To(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_drag && e.X > 0) To(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _drag = false; }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = false; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Focused) Value += Math.Sign(e.Delta) * _step; }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || k == Keys.Home || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Left) Value -= _step; else if (e.KeyCode == Keys.Right) Value += _step; else if (e.KeyCode == Keys.Home) Value = R.Usual; else base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; bool on = R.Can && !Off; Color text = Color.FromArgb(255, T.Text), sub = Menus.Solid(T, T.Sub), acc = Color.FromArgb(255, T.Accent);
            using (var f = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) using (var b = new SolidBrush(on ? text : sub))
            {
                g.DrawString(_name, Font, b, new RectangleF(0, 0, Width * 0.35f, Height), f); f.Alignment = StringAlignment.Far;
                g.DrawString(!R.Can ? "not on this card" : _say(_v), Font, b, new RectangleF(Width * 0.8f - (R.Can ? 0 : Width * 0.2f), 0, Width * 0.2f + (R.Can ? 0 : Width * 0.2f), Height), f);
            }
            if (!R.Can) return; var t = Track; float r = Height * 0.19f, x = At(_v), z = At(R.Usual);
            using (var p = Draw.Round(t, t.Height / 2)) using (var b = new SolidBrush(Menus.Solid(T, T.Track))) g.FillPath(b, p);
            if (on && Math.Abs(x - z) > 1) using (var p = Draw.Round(new RectangleF(Math.Min(x, z), t.Top, Math.Abs(x - z), t.Height), t.Height / 2)) using (var b = new SolidBrush(acc)) g.FillPath(b, p);
            if (R.Usual >= R.Min) using (var b = new SolidBrush(sub)) g.FillRectangle(b, z - 1, t.Top - t.Height, 2, t.Height * 3);      // the standard value
            using (var b = new SolidBrush(on ? acc : sub)) g.FillEllipse(b, x - r, Height / 2f - r, 2 * r, 2 * r);
            if (Focused || _hot) using (var p = new Pen(Color.FromArgb(Focused ? 200 : 90, text), Math.Max(1, Height * 0.04f))) g.DrawEllipse(p, x - r, Height / 2f - r, 2 * r, 2 * r);
        }
    }

    public class OverclockForm : ThemedForm
    {
        readonly Overclock O; readonly Suite _suite; readonly Label _live, _note, _where; readonly FlowLayoutPanel _presets, _theirs; readonly Slide _core, _mem, _power, _temp, _fan; readonly CheckBox _auto, _start; readonly Button _apply, _keep, _back;
        readonly System.Windows.Forms.Timer _tick = new System.Windows.Forms.Timer { Interval = 1000 }; int _left; bool _busy, _reading; Tune _now; readonly bool _may;

        public OverclockForm(Suite s, Overclock o, Theme t, bool? may = null) : base(t)
        {
            O = o; _suite = s; _may = may ?? Native.IsAdmin; Text = "Overclock – Battery Widget"; ClientSize = new Size(600, 546); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(26, 16, 26, 12), BackColor = BgSolid }; Controls.Add(root);
            var card = o.Card; root.Controls.Add(Lbl(card == null ? "Overclock" : card.Name.Replace("NVIDIA ", ""), false, 16, true));
            if (card == null) { root.Controls.Add(Lbl(o.Why, true)); ClientSize = new Size(600, 130); return; }
            _live = Lbl(" ", true); _live.Margin = new Padding(3, 2, 3, 8); root.Controls.Add(_live);
            _presets = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(548, 0), MinimumSize = new Size(548, 34), Margin = new Padding(0, 0, 0, 4) }; root.Controls.Add(_presets);
            _where = Lbl("On the server", true, 8.75f); _where.Margin = new Padding(3, 2, 3, 4); root.Controls.Add(_where);
            _theirs = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(548, 0), MinimumSize = new Size(548, 34), Margin = new Padding(0, 0, 0, 8) }; root.Controls.Add(_theirs);
            Func<int, string> plus = v => (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v) + " MHz"; Func<string, Range, int, Func<int, string>, Slide> slide = (n, r, step, say) => { var x = new Slide(t, n, r, step, say) { BackColor = BgSolid, Margin = new Padding(3, 0, 3, 0) }; x.Moved += Changed; root.Controls.Add(x); return x; };
            _core = slide("Core clock", Overclock.Near(card.Core, 500, 500), 5, plus); _mem = slide("Memory clock", Overclock.Near(card.Mem, 1000, 3000), 25, plus);
            _power = slide("Power limit", card.Power, 1, v => v + " %"); _temp = slide("Temperature limit", card.Temp, 1, v => v + " °C"); _fan = slide("Fan", card.Fan, 1, v => _auto != null && _auto.Checked ? "automatic" : v + " %");
            _auto = Tick("Automatic fan: the card decides"); _auto.Enabled = card.Fan.Can; _auto.CheckedChanged += (x, e) => { _fan.Off = _auto.Checked; Changed(); }; root.Controls.Add(_auto);
            _start = Tick("Set what is kept at every start (not after a crash)"); _start.CheckedChanged += (x, e) => { if (O.AtStart != _start.Checked) O.AtStart = _start.Checked; }; root.Controls.Add(_start);
            _note = Lbl("", true); _note.MaximumSize = new Size(548, 0); _note.Margin = new Padding(3, 10, 3, 6); root.Controls.Add(_note);
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) }; root.Controls.Add(bar);
            _apply = Btn(_may ? "Apply" : "Run as administrator to change it…", true); _keep = Btn("Keep", true); _back = Btn("Go back"); bar.Controls.AddRange(new Control[] { _apply, _keep, _back }); _keep.Visible = _back.Visible = false;
            _apply.Click += (x, e) => { if (_may) Go(); else { _later = true; Close(); _suite.EnableAdmin(" --overclock"); } }; _keep.Click += (x, e) => { O.Keep(); Idle(null); Fill(); }; _back.Click += (x, e) => GoBack("The settings from before are on the card again.");
            _tick.Tick += (x, e) => Second(); FormClosing += (x, e) => { if (O.Trial != null) O.Back(); if (_wanted != null && !_later) Wish(null); _tick.Stop(); };      // closed without "Keep"
            _server = o.Server(); lock (O.Lock) _now = card.Set(); _wanted = O.Wanted; Show(O.Trial ?? (_wanted != null ? O.Fit(_wanted) : _now)); Fill(); Idle(_wanted != null && !_may ? "These are the numbers from the settings you loaded. Setting them needs administrator rights." : null); _tick.Start();
        }
        /// <summary>From somebody's shared settings, and wanted: tried as soon as the window is there, with the same 20 seconds as always.</summary>
        Tune _wanted; bool _later;
        void Wish(Tune t) { _wanted = t; O.Wanted = t; }

        CheckBox Tick(string text) => new CheckBox { Text = text, AutoSize = true, ForeColor = ForeColor, BackColor = BgSolid, FlatStyle = FlatStyle.Standard, Margin = new Padding(3, 6, 3, 0) };

        public Tune Wanted => new Tune { Core = _core.Value, Mem = _mem.Value, Power = _power.Value, Temp = O.Card.Temp.Can ? _temp.Value : 0, Fan = _auto.Checked || !O.Card.Fan.Can ? (int?)null : _fan.Value };
        void Show(Tune t) { _core.Value = t.Core; _mem.Value = t.Mem; _power.Value = t.Power; if (t.Temp > 0) _temp.Value = t.Temp; _auto.Checked = t.Fan == null; _fan.Off = _auto.Checked; if (t.Fan != null) _fan.Value = t.Fan.Value; }

        int _row; bool _open;
        Button Sized(Button b) => _open ? Fit(b) : b;                      // the first ones grow with the window
        Button One(FlowLayoutPanel to, string text, Tune tune, string tip, Action<ToolStripItemCollection> menu)
        {
            var b = Sized(Btn(text, tune.Same(Wanted))); b.UseMnemonic = false; b.Tag = tune; b.Margin = new Padding(3, 0, 5, 5); b.Click += (s, e) => { Show(tune); Mark(); }; _tips.SetToolTip(b, tip);
            if (menu != null) { var m = new ContextMenuStrip(); Menus.Style(m, T); menu(m.Items); b.ContextMenuStrip = m; }
            to.Controls.Add(b); return b;
        }
        readonly ToolTip _tips = new ToolTip(); PresetServer _server;
        /// <summary>The preset that the sliders show has the color.</summary>
        void Mark()
        {
            var w = Wanted; foreach (var b in _presets.Controls.OfType<Button>().Concat(_theirs.Controls.OfType<Button>())) { var t = b.Tag as Tune; if (t != null) Look(b, t.Same(w)); }
        }
        void Look(Button b, bool on) { using (var like = Btn("", on)) { b.BackColor = like.BackColor; b.ForeColor = like.ForeColor; b.FlatAppearance.BorderColor = like.FlatAppearance.BorderColor; } }
        static void Empty(FlowLayoutPanel p) { foreach (Control c in p.Controls.Cast<Control>().ToList()) { p.Controls.Remove(c); c.Dispose(); } }

        void Fill()                                                       // the presets
        {
            SuspendLayout(); _tips.RemoveAll(); Empty(_presets); Empty(_theirs); var card = O.Card.Name; bool server = _server != null;
            One(_presets, "Standard", O.Standard, O.Standard.Say(), null);
            foreach (var p0 in O.Presets())
            {
                var p = p0; One(_presets, p.Name, p.Tune, p.Tune.Say() + (p.Shared && server ? "\nOn the server too" : "") + "\nRight-click: " + (server ? "the server, delete" : "delete"), it =>
                {
                    if (server) Menus.Item(it, "On the server, for everybody with this card", () => { O.Share(p.Name, !p.Shared); if (p.Shared) Remove(_all.Where(x => x.Mine && x.Card == card && string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase)).ToList()); else Sync(); Fill(); }, p.Shared);
                    Menus.Item(it, "Delete " + p.Name, () => { O.DropPreset(p.Name); if (p.Shared) Remove(_all.Where(x => x.Mine && x.Card == card && string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase)).ToList()); Fill(); });
                });
            }
            var save = Sized(Btn("Save as…")); save.Margin = new Padding(3, 0, 5, 5); save.Click += (s, e) => { using (var f = new PresetName(T, server ? O.Me : null)) if (f.ShowDialog(this) == DialogResult.OK) { if (f.Me != null && f.Me != O.Me) O.Me = f.Me; O.SavePreset(f.Value, Wanted, f.Share); Fill(); Sync(); } }; _presets.Controls.Add(save);

            // what everybody put there for the same card
            var here = _all.Where(x => x.Card == card).ToList(); int more = _all.Count - here.Count;
            foreach (var x0 in here.Take(12)) { var x = x0; var t = O.Fit(x.Tune); One(_theirs, x.Name + (x.By == "" || x.By == x.Name ? "" : "  ·  " + x.By), t, t.Say() + (x.By == "" ? "" : "\nFrom " + x.By), !x.Mine ? null : (Action<ToolStripItemCollection>)(it => Menus.Item(it, "Take it off the server", () => { O.Share(x.Name, false); Remove(new List<SharedPreset> { x }); Fill(); }))); }
            _where.Text = !server ? "On the server: to share presets with friends, fill in the address of your streaming page (the widget's Streaming button)." : _trouble != null ? "On the server: " + char.ToLowerInvariant(_trouble[0]) + _trouble.Substring(1) : !_read ? "On the server: looking…"
                : here.Count == 0 ? "On the server: nothing for this card yet. Save as… puts yours there." + (more > 0 ? $" ({more} for other cards)" : "") : "On the server, from everybody with this card" + (more > 0 ? $" ({more} more for other cards)" : "");
            _theirs.Visible = here.Count > 0; ResumeLayout(true);
            int high = _presets.Height + (here.Count > 0 ? _theirs.Height : 0) + _where.Height, grow = high - _row; if (_row > 0 && grow != 0) ClientSize = new Size(ClientSize.Width, ClientSize.Height + grow); _row = high;      // more rows: a taller window
        }

        // ---- the server ----
        List<SharedPreset> _all = new List<SharedPreset>(); bool _read, _syncing, _again; string _trouble; int _since;
        /// <summary>In the background: puts there what is to be there, and gets what the others have.</summary>
        void Sync()
        {
            var s = _server = O.Server(); if (s == null) return; if (_syncing) { _again = true; return; } _syncing = true; _since = 0; var own = O.Presets(); string card = O.Card.Name, me = O.Me;
            new Thread(() =>
            {
                List<SharedPreset> all = null; string no = null; try { all = s.Sync(card, own, me); } catch (Exception ex) { no = StreamRoom.Why(ex); }
                OnUi(() =>
                {
                    _syncing = false; if (_again) { _again = false; Sync(); return; }
                    bool same = _read && no == _trouble && (all == null || all.Select(x => x.Doc + x.At).SequenceEqual(_all.Select(x => x.Doc + x.At))); _read = true; _trouble = no; if (all != null) _all = all; if (!same) Fill();
                });
            }) { IsBackground = true, Name = "presets" }.Start();
        }
        void Remove(List<SharedPreset> l)
        {
            var s = _server; if (s == null || l.Count == 0) return; _all = _all.Except(l).ToList();
            new Thread(() => { try { foreach (var x in l) s.Drop(x.Doc); } catch { } OnUi(Sync); }) { IsBackground = true, Name = "presets" }.Start();
        }

        bool _filling;
        void Changed()
        {
            if (_auto == null || _presets == null || _filling || !IsHandleCreated) return;
            _filling = true; BeginInvoke((Action)(() => { _filling = false; if (!IsDisposed) { Mark(); if (O.Trial == null) Idle(null); } }));
        }

        void Can(bool on) { _apply.Enabled = on; _apply.BackColor = on ? Color.FromArgb(255, T.Accent) : CardSolid; _apply.FlatAppearance.BorderColor = on ? _apply.BackColor : BorderSolid; }

        void Idle(string say)
        {
            _keep.Visible = _back.Visible = false; _apply.Visible = true; Can(!_busy && (!_may || !Wanted.Same(_now))); _start.Checked = O.AtStart;
            string other = Overclock.Other(); _note.ForeColor = SubSolid;
            _note.Text = say ?? (other != null ? other + " is running. Close it first, and switch off its own overclock at start-up: otherwise the two undo each other." : O.Kept != null && O.Kept.Same(_now) ? "Kept: " + O.Kept.Say() + "." : "New settings go back by themselves after " + Overclock.TrialSeconds + " seconds unless you press Keep. Too much makes the picture flicker or a game crash; nothing is saved in the card itself.");
        }

        void Go()
        {
            var t = Wanted; _busy = true; Can(false); _note.Text = "Setting the card…";
            new Thread(() =>
            {
                string no; try { no = O.Try(t); } catch (Exception ex) { no = ex.Message; }
                OnUi(() => { _busy = false; _now = t; _left = Overclock.TrialSeconds; _apply.Visible = false; _keep.Visible = _back.Visible = true; _no = no; Count(); });
            }) { IsBackground = true }.Start();
        }
        string _no = "";
        void Count() { _note.ForeColor = ForeColor; _note.Text = (_no == "" ? "On the card now. " : "Not everything worked: " + _no + ". ") + "Is the picture fine? It goes back in " + _left + " seconds."; }
        void GoBack(string say) { string no = O.Back(); lock (O.Lock) _now = O.Card.Set(); Show(_now); Fill(); Idle(no == "" ? say : "Going back didn't work completely: " + no); }

        protected override void OnShown(EventArgs e) { base.OnShown(e); _open = true; if (_live == null) return; _row = _presets.Height + (_theirs.Visible ? _theirs.Height : 0) + _where.Height; Second(); Sync(); if (_wanted != null && _may) { Wish(null); if (!Wanted.Same(_now)) Go(); } }
        void Second()
        {
            if (O.Trial == null && ++_since >= 30) Sync();                // somebody may have put a new one there
            if (O.Trial != null && !_busy && --_left <= 0) GoBack("It went back by itself: Keep wasn't pressed."); else if (O.Trial != null && !_busy) Count();
            if (_reading) return; _reading = true;
            new Thread(() => { CardNow r = null; try { r = O.Card.Read(); } catch { } OnUi(() => { _reading = false; if (r != null) _live.Text = $"{r.Clock:0} MHz  ·  memory {r.MemClock:0} MHz  ·  {r.Temp:0} °C  ·  {r.Watts:0} W  ·  fan {r.Fan:0} %"; }); }) { IsBackground = true }.Start();
        }
        protected override void Dispose(bool disposing) { if (disposing) { _tick.Dispose(); _tips.Dispose(); } base.Dispose(disposing); }
    }

    public class PresetName : ThemedForm
    {
        public string Value, Me; public bool Share;
        /// <summary>me: the name that goes with it on the server; null: there is no server to put it on.</summary>
        public PresetName(Theme t, string me) : base(t)
        {
            Text = "Save preset"; ClientSize = new Size(380, me == null ? 130 : 220); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent;
            var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(20, 14, 20, 10), BackColor = BgSolid };
            Func<string, string, int, TextBox> box = (text, v, most) => { root.Controls.Add(Lbl(text, true)); var b = new TextBox { Text = v, Width = 332, MaxLength = most, BorderStyle = BorderStyle.FixedSingle, BackColor = CardSolid, ForeColor = ForeColor, Font = new Font(Fonts.Ui, 10f), AccessibleName = text }; root.Controls.Add(b); return b; };
            var name = box("Name", "", 24); CheckBox share = null; TextBox who = null;
            if (me != null) { share = new CheckBox { Text = "On the server too, for everybody with this card", Checked = true, AutoSize = true, ForeColor = ForeColor, BackColor = BgSolid, Margin = new Padding(3, 8, 3, 6) }; root.Controls.Add(share); who = box("Your name there", me, 30); share.CheckedChanged += (s, e) => who.Enabled = share.Checked; }
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) }; var ok = Btn("Save", true); var no = Btn("Cancel"); bar.Controls.AddRange(new Control[] { ok, no }); root.Controls.Add(bar); Controls.Add(root); AcceptButton = ok; CancelButton = no; no.DialogResult = DialogResult.Cancel;
            ok.Click += (s, e) => { Value = name.Text.Trim(); if (Value == "" || Value == "Standard") { name.Focus(); return; } Share = share != null && share.Checked; Me = who != null && who.Text.Trim() != "" ? who.Text.Trim() : null; DialogResult = DialogResult.OK; };
        }
    }

    /// <summary>A card that isn't there: for --demo, the pictures and the tests.</summary>
    public class DemoCard : ICard
    {
        public string Name { get; set; } = "NVIDIA GeForce RTX 4080 SUPER"; public Tune On = new Tune { Temp = 83 }; public string Refuse = ""; public List<Tune> Asked = new List<Tune>();
        public Range Core { get; set; } = new Range { Min = -1000, Max = 1000 }; public Range Mem { get; set; } = new Range { Min = -1000, Max = 3000 }; public Range Power { get; set; } = new Range { Min = 47, Max = 110, Usual = 100 }; public Range Temp { get; set; } = new Range { Min = 65, Max = 88, Usual = 83 }; public Range Fan { get; set; } = new Range { Min = 30, Max = 100 };
        public CardNow Read() => new CardNow { Temp = 54, Load = 62, Clock = 2765 + On.Core, MemClock = 11501 + On.Mem, Watts = 194.5, Fan = On.Fan ?? 33, MemUsed = 9.8, MemTotal = 16 };
        public Tune Set() => On.Copy();
        public string Apply(Tune t) { Asked.Add(t.Copy()); if (Refuse != "") return Refuse; On = t.Copy(); if (On.Temp == 0) On.Temp = 83; return ""; }
    }
}
