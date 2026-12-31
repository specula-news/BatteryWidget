// Streaming.cs – the streaming button: opens your own streaming page to share the screen, turns red while you stream, and pops up
// what the others write in the room, with a box to answer in.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace BatteryWidget
{
    /// <summary>A small transmitter, on the same 24 x 24 grid and with the same lines as the other icons.</summary>
    public static class StreamIcon
    {
        /// <summary>wave: -1 = still, else 0–1: how far the waves have come.</summary>
        public static void Paint(Graphics g, RectangleF r, Color c, bool bold, float wave = -1)
        {
            var st = g.Save();
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 24f, r.Height / 24f);
            float w = bold ? 2.7f : 1.9f, dot = bold ? 2.9f : 2.3f;
            using (var b = new SolidBrush(c)) g.FillEllipse(b, 12 - dot, 12 - dot, 2 * dot, 2 * dot);
            for (int i = 0; i < 2; i++)
            {
                float rad = i == 0 ? 5.5f : 9.6f, on = wave < 0 ? 1 : (float)(0.35 + 0.65 * Math.Max(0, Math.Cos((wave - 0.22 - i * 0.3) * 2 * Math.PI)));
                using (var p = new Pen(Draw.A(c, (int)(c.A * on)), w) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    foreach (float from in new[] { -44f, 136f }) g.DrawArc(p, 12 - rad, 12 - rad, 2 * rad, 2 * rad, from, 88);
            }
            g.Restore(st);
        }
        public static void Dot(Graphics g, RectangleF r, Color c, Color around)
        {
            float d = r.Width * 0.36f; var o = new RectangleF(r.Right - d * 0.8f, r.Y - d * 0.15f, d, d);
            using (var b = new SolidBrush(around)) g.FillEllipse(b, RectangleF.Inflate(o, d * 0.2f, d * 0.2f)); using (var b = new SolidBrush(c)) g.FillEllipse(b, o);
        }
    }

    public class StreamView : IconView
    {
        public static Dictionary<string, object> Defaults()
        {
            var d = IconDefaults(); d["link"] = ""; d["name"] = ""; d["dev"] = ""; d["popups"] = true; d["hide_bar"] = true; d["browser"] = ""; d["seen"] = 0.0; return d;
        }

        public readonly List<ChatMsg> Messages = new List<ChatMsg>();
        public int Unread { get; private set; }
        public bool Live { get; private set; }
        StreamLink _link; StreamRoom _room; ChatPopup _popup; ShareBar _bar;
        readonly System.Windows.Forms.Timer _t = new System.Windows.Forms.Timer { Interval = 5000 };
        List<string> _others = new List<string>(), _othersLive = new List<string>(); bool _there, _online; string _problem;

        public StreamView(Cfg cfg) : base(cfg)
        {
            Text = "Streaming";
            if (C.Str("dev", "") == "") C["dev"] = Guid.NewGuid().ToString("N").Substring(0, 16);
            _t.Tick += (s, e) => { if (Live) { Wave(); if (++_slow % 8 == 0) _bar?.Sweep(true); if (_slow % 40 != 0) return; } LookAgain(); };      // also notices who is gone without having said so
        }
        int _slow;
        public string PersonName { get { string n = C.Str("name", ""); return n != "" ? n : Environment.UserName; } }
        string Dev => C.Str("dev");
        public bool Ready => _link != null;

        // ---- the room ------------------------------------------------------------------------------
        public void Connect()
        {
            _room?.Stop(); _room = null; _link = StreamLink.Parse(C.Str("link", "")); lock (Messages) Messages.Clear(); Unread = 0;
            if (_link != null && C.Str("link") != _link.Base) { C["link"] = _link.Base; Fresh(); Save(); }      // a link from before 4.1.13 had a room of its own
            LookAgain(); Bar();
            if (_link == null) return;
            var r = _room = new StreamRoom(_link, Dev);
            r.Changed += () => Suite?.OnUi(() => { if (r == _room) LookAgain(); });
            r.Message += (m, fresh) => Suite?.OnUi(() => { if (r == _room) Arrived(m); });
            r.Start(); _t.Start();
        }

        /// <summary>Chrome's "… is sharing a window" bar goes away by itself, for this page only.</summary>
        void Bar() { _bar?.Dispose(); _bar = _link != null && C.Bool("hide_bar", true) ? new ShareBar(_link.Base) : null; }

        /// <summary>What was written before now is not news.</summary>
        void Fresh() => C["seen"] = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;

        /// <summary>What the room looks like now; draws only when something changed.</summary>
        void LookAgain()
        {
            var r = _room; bool live = r != null && r.ImLive, there = r != null && r.ImThere, online = r != null && r.Online; var o = r?.Others ?? new List<string>(); var ol = r?.OthersLive ?? new List<string>();
            _problem = r?.Problem;
            if (live == Live && there == _there && online == _online && o.SequenceEqual(_others) && ol.SequenceEqual(_othersLive)) return;
            bool was = Live; Live = live; _there = there; _online = online; _others = o; _othersLive = ol;
            _t.Interval = Live ? 125 : 5000;                               // the waves move while you stream
            if (!IsDisposed) Relayout();
        }
        void Wave() { if (!IsDisposed && Visible) Redraw(); }

        public void Arrived(ChatMsg m)
        {
            if (IsDisposed || Messages.Any(x => x.Id == m.Id)) return;
            Messages.Add(m); if (Messages.Count > 100) Messages.RemoveAt(0);
            if (m.At <= C.Num("seen", 0)) return;
            if (m.Mine || (_room != null && _room.ChatInFront)) { Seen(); _popup?.Fill(); return; }
            if (_popup != null && _popup.InUse) { _popup.Fill(); Seen(); return; }
            Unread++; Relayout();
            if (C.Bool("popups", true)) Pop(false);
        }
        /// <summary>Everything up to now has been read.</summary>
        public void Seen()
        {
            double last = Messages.Count == 0 ? 0 : Messages.Max(x => x.At); if (last > C.Num("seen", 0)) { C["seen"] = last; Save(); }
            if (Unread != 0) { Unread = 0; if (!IsDisposed) Relayout(); }
        }
        void Pop(bool toWrite)
        {
            if (_popup == null || _popup.IsDisposed) _popup = new ChatPopup(this, MenuTheme);
            _popup.Appear(toWrite);
        }
        public void Send(string text, Action<string> done)
        {
            var r = _room; string name = PersonName; if (r == null) { done("The room isn't set up."); return; }
            new Thread(() => { string err = null; try { r.Send(name, text); } catch (Exception ex) { err = StreamRoom.Why(ex); } Suite?.OnUi(() => done(err)); }) { IsBackground = true }.Start();
        }

        // ---- what it does --------------------------------------------------------------------------
        protected override void OnCellClick(Cell c)
        {
            if (_link == null) { SetUp(); return; }
            if (Unread > 0) { Pop(true); Seen(); return; }
            if (Live) { Pop(true); return; }                               // streaming already: write to the others
            OpenPage(true);
        }
        public void OpenPage(bool live)
        {
            if (_link == null) { SetUp(); return; }
            Ask(live ? "Start stream in" : "Open the page in", live ? 1 : 0, () => _link.Page(PersonName, Dev, live ? "live" : "watch", Word));
        }
        public void OpenStudio()
        {
            if (_link == null) { SetUp(); return; }
            Ask("Stream to YouTube in", 2, () => _link.Studio(Dev));
        }

        // ---- in which browser ----------------------------------------------------------------------
        public const string Usual = "standard";                                   // "browser": "" = ask, this = the one Windows uses, else the Id of one
        DateTime _opened = DateTime.MinValue, _asked = DateTime.MinValue; bool _keep;
        /// <summary>Opens it in the browser that was chosen for good, or asks with a small menu at the button. screen: 0 = only watching, 1 = the
        /// screen will be shared, 2 = that and nothing works in Firefox.</summary>
        void Ask(string title, int screen, Func<string> url)
        {
            string set = C.Str("browser", ""); var all = Browsers.All(); var one = all.FirstOrDefault(b => b.Id == set);
            if (screen == 2 && all.Any(b => !b.Weak)) { if (set == Usual ? all.Any(b => b.Standard && b.Weak) : one != null && one.Weak) { one = null; set = ""; } all.RemoveAll(b => b.Weak); }
            if (set == Usual || one != null || all.Count < 2) { Launch(url(), one ?? (screen == 2 && all.Count == 1 ? all[0] : null)); return; }
            if ((DateTime.UtcNow - _asked).TotalMilliseconds < 300) return;      // pressed again while the menu was there: it only goes away
            AtButton(m =>
            {
                Menus.Item(m.Items, title, null, null, false); ToolStripMenuItem keep = null; bool stay = false;
                foreach (var b in all)
                {
                    var br = b; Menus.Item(m.Items, br.Name + (screen == 1 && br.Weak ? " – poor quality" : ""), () => { if (_keep) { _keep = false; C["browser"] = br.Id; Save(); } Launch(url(), br); }, null, true, br.Icon());
                }
                Menus.Sep(m.Items); keep = Menus.Item(m.Items, "Always use the one I pick", null, _keep);
                m.ItemClicked += (s, e) => stay = e.ClickedItem == keep;
                keep.Click += (s, e) => keep.Checked = _keep = !_keep;
                m.Closing += (s, e) => { if ((stay || keep.Selected) && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; stay = false; };      // a tick doesn't close it
                m.Closed += (s, e) => _asked = DateTime.UtcNow;
            });
        }
        void Launch(string url, Browser b)
        {
            if ((DateTime.UtcNow - _opened).TotalSeconds < 2) return; _opened = DateTime.UtcNow;     // a double-click opens one page
            if (b != null) try { Process.Start(new ProcessStartInfo(b.Exe, "\"" + url + "\"") { UseShellExecute = true }); return; } catch (Exception ex) { Program.Log(ex); }      // it is gone: the one Windows uses
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { Program.Log(ex); }
        }
        void BrowserMenu(ToolStripItemCollection it, Theme t)
        {
            var all = Browsers.All(); if (all.Count < 2) return; string set = C.Str("browser", ""); if (set != Usual && all.All(b => b.Id != set)) set = "";
            Action<string> use = v => { C["browser"] = v; Save(); }; var m = Menus.Sub(it, "Browser", t).DropDownItems;
            Menus.Item(m, "Ask each time", () => use(""), set == ""); Menus.Sep(m);
            foreach (var b in all) { var br = b; Menus.Item(m, br.Name, () => use(br.Id), set == br.Id); }
            var std = all.FirstOrDefault(b => b.Standard); Menus.Sep(m); Menus.Item(m, "The one Windows uses" + (std == null ? "" : " (now " + std.Name + ")"), () => use(Usual), set == Usual);
        }
        /// <summary>The address for somebody new: from where this program was downloaded, or one that was just copied. Null: neither.</summary>
        public static string Found(string from, string copied = null)
        {
            if (!string.IsNullOrEmpty(from) && StreamLink.Parse(from) != null) return from;
            if (copied == null) try { copied = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch { }
            return Origin.Copied(copied);
        }

        public void SetUp()
        {
            string found = _link != null ? null : Found(Suite?.Cfg.Str("from", ""));
            using (var f = new StreamSetup(MenuTheme, _link?.Base ?? found ?? "", PersonName, found != null, _link == null ? null : C.Str("browser", "")))
            {
                if (f.ShowDialog() != DialogResult.OK) return;
                C["link"] = f.Link.Base; C["name"] = f.PersonName; C["browser"] = f.Browser; if (_link == null || _link.Base != f.Link.Base) Fresh(); Save(); Connect();
                Toast.Show("stream", "Streaming is ready", "Click the button to go live.", MenuTheme, 4500);
            }
        }
        public override void RefreshNow() { }
        public override void Shutdown() { _t.Stop(); _room?.Stop(); _bar?.Dispose(); _bar = null; try { _popup?.Dispose(); } catch { } base.Shutdown(); }
        protected override void Dispose(bool d) { if (d) { _t.Dispose(); _room?.Stop(); _bar?.Dispose(); _popup?.Dispose(); } base.Dispose(d); }

        // ---- how it looks --------------------------------------------------------------------------
        protected override string Id => "stream";
        protected override string Label => _link == null ? "Streaming" : Live ? "Live" : _othersLive.Count > 0 ? _othersLive[0] : "Streaming";
        protected override string Tip => "Streaming\n" + (_link == null ? "Click to set it up" : _problem != null && !_online ? _problem : (Live ? "You are streaming" : _othersLive.Count > 0 ? string.Join(", ", _othersLive) + (_othersLive.Count == 1 ? " is" : " are") + " streaming" : _others.Count > 0 ? "Here: " + string.Join(", ", _others) : "Nobody is streaming") + (Unread > 0 ? "\n" + (Unread == 1 ? "1 new message" : Unread + " new messages") : "") + "\n" + (Unread > 0 || _there ? "Click to write" : "Click to share your screen"));
        /// <summary>The theme's color, or the one chosen; red while you stream.</summary>
        protected override Color? OwnColor { get { string own = C.Str("icon_color", ""); if (own != "") try { return Theme.C(own); } catch { } return Color.FromArgb(255, Pal.Accent); } }
        public static readonly Color Red = Color.FromArgb(240, 62, 62);
        protected override void PaintIcon(Graphics g, RectangleF r, bool solid)
        {
            StreamIcon.Paint(g, r, Live ? Red : IconColor, solid, Live ? (float)(Environment.TickCount & 0x7fffffff) % 1500 / 1500f : -1);
            if (Unread > 0) StreamIcon.Dot(g, r, Color.FromArgb(255, Pal.Text), TaskbarMode && !C.Bool("tb_background") ? Color.FromArgb(255, Key) : Color.FromArgb(255, Pal.Bg));
        }

        // ---- menu ----------------------------------------------------------------------------------
        protected override void Settings(ToolStripItemCollection it, Theme t) => LookMenus(it, t, null, "Show who is streaming");
        /// <summary>A right-click on the button: start or stop, and the menu with everything else.</summary>
        public override void FillMenu(ContextMenuStrip menu, bool common)
        {
            var t = MenuTheme; var it = menu.Items;
            if (!common) { Everything(it, t, true); Menus.Sep(it); Settings(it, t); return; }
            if (_link == null) Menus.Item(it, "Set up streaming…", SetUp);
            else if (_stopping) Menus.Item(it, "Stopping…", null, null, false);
            else if (Live) Menus.Item(it, "Stop stream", StopLive);
            else Menus.Item(it, "Start stream", () => OpenPage(true));
            MenuSub(it, t, m => { Everything(m, t, false); Menus.Item(m, "Hide this button", () => Suite?.SetStream(false)); });
        }
        void Everything(ToolStripItemCollection it, Theme t, bool start)
        {
            if (_link == null) { if (start) Menus.Item(it, "Set up streaming…", SetUp); return; }
            Menus.Item(it, _problem != null && !_online ? "Not connected: " + _problem : Live ? "You are streaming" : _othersLive.Count > 0 ? "Streaming now: " + string.Join(", ", _othersLive) : _others.Count > 0 ? "Here: " + string.Join(", ", _others) : "Nobody else is here", null, null, false);
            Menus.Sep(it);
            if (start) { if (Live) Menus.Item(it, "Stop stream", StopLive, null, !_stopping); else Menus.Item(it, "Start stream", () => OpenPage(true)); }
            Menus.Item(it, "Open the page", () => OpenPage(false));
            Menus.Item(it, "Stream to YouTube", OpenStudio);
            Menus.Item(it, "Write a message…", () => { Pop(true); Seen(); });
            Menus.Item(it, "Copy the address", () => { try { Clipboard.SetText(_link.Base); Toast.Show("stream", "Address copied", "Everybody who opens it can watch and write.", MenuTheme, 4500); } catch { } });
            Menus.Sep(it);
            Menus.Item(it, "Pop up when somebody writes", () => Set("popups", !C.Bool("popups", true)), C.Bool("popups", true));
            BrowserMenu(it, t);
            Menus.Item(it, "Remove the browser's sharing bar", () => { Set("hide_bar", !C.Bool("hide_bar", true)); Bar(); }, C.Bool("hide_bar", true));
            Menus.Item(it, "Address, name and browser…", SetUp);
        }

        // ---- stop ----------------------------------------------------------------------------------
        volatile bool _stopping;
        /// <summary>What this widget and the page that it opened know, and nobody else.</summary>
        string Word { get { string w = C.Str("word", ""); if (w == "") { var b = new byte[24]; using (var r = System.Security.Cryptography.RandomNumberGenerator.Create()) r.GetBytes(b); C["word"] = w = string.Concat(b.Select(x => x.ToString("x2"))); Save(); } return w; } }

        /// <summary>First the page is asked. One that was opened before it could do that, or without the widget, is stopped with the browser's own "Stop sharing".</summary>
        public void StopLive()
        {
            var r = _room; if (r == null || _stopping) return; _stopping = true; string word = Word; Func<int, bool> over = ms => { var end = DateTime.UtcNow.AddMilliseconds(ms); while (r.ImLive && DateTime.UtcNow < end) Thread.Sleep(100); return !r.ImLive; };
            new Thread(() =>
            {
                string note = null; try { note = r.Stop(word); } catch (Exception ex) { Program.Log(ex); }
                bool done = over(note == null ? 0 : 3000); if (!done) { Suite?.OnUi(() => { if (_bar != null) _bar.StopSharing(); else if (_link != null) using (var b = new ShareBar(_link.Base)) b.StopSharing(); }); done = over(5000); } r.Forget(note);
                Action end = () => { _stopping = false; if (IsDisposed || r != _room) return; LookAgain(); if (!done) Toast.Show("stream", "The stream is still on", "It couldn't be stopped from here. Press Stop on the page.", MenuTheme, 7000); };
                if (Suite != null) Suite.OnUi(end); else end();
            }) { IsBackground = true, Name = "stream-stop" }.Start();
        }
    }

    /// <summary>The chat, small and in the corner: shows itself when somebody writes, without taking the keyboard, and goes away again.</summary>
    public class ChatPopup : ThemedForm
    {
        readonly StreamView V; readonly FlowLayoutPanel _log; readonly TextBox _text; readonly Button _send; readonly Label _err;
        readonly System.Windows.Forms.Timer _hide = new System.Windows.Forms.Timer { Interval = 500 };
        DateTime _until; bool _sending;
        const int W0 = 340, H0 = 270;

        public ChatPopup(StreamView v, Theme t) : base(t)
        {
            V = v; Text = "Streaming chat"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; ClientSize = new Size(W0, H0); KeyPreview = true; Padding = new Padding(1);
            var head = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = BgSolid };
            var title = new Label { Text = "Streaming chat", Font = new Font(Fonts.Ui, 10f, FontStyle.Bold), AutoSize = true, Location = new Point(12, 9), BackColor = Color.Transparent };
            var close = Flat("✕", 34); close.Dock = DockStyle.Right; close.Click += (s, e) => Hide();
            var open = Flat("Open", 56); open.Dock = DockStyle.Right; open.Click += (s, e) => { Hide(); V.OpenPage(false); };
            head.Controls.AddRange(new Control[] { title, open, close });
            _log = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = BgSolid, Padding = new Padding(10, 2, 0, 6) };
            var foot = new Panel { Size = new Size(W0, 46), Dock = DockStyle.Bottom, BackColor = BgSolid };
            _text = new TextBox { BorderStyle = BorderStyle.FixedSingle, BackColor = CardSolid, ForeColor = ForeColor, Font = new Font(Fonts.Ui, 10f), Location = new Point(12, 9), Width = W0 - 24 - 62, MaxLength = 2000, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            _send = Btn("Send", true); _send.AutoSize = false; _send.Padding = Padding.Empty; _send.SetBounds(W0 - 66, 8, 54, 28); _send.Anchor = AnchorStyles.Right | AnchorStyles.Top; _send.Click += (s, e) => Say();
            foot.Controls.AddRange(new Control[] { _text, _send });
            _err = new Label { Dock = DockStyle.Bottom, Height = 0, ForeColor = Color.FromArgb(255, t.Bad), BackColor = BgSolid, Padding = new Padding(12, 0, 12, 0), UseMnemonic = false };
            Controls.AddRange(new Control[] { _log, _err, foot, head }); BackColor = Color.FromArgb(255, BorderSolid);
            _text.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Say(); } };
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Hide(); };
            _hide.Tick += (s, e) => { if (InUse || _text.TextLength > 0) _until = DateTime.UtcNow.AddSeconds(4); else if (DateTime.UtcNow > _until) Hide(); };
            VisibleChanged += (s, e) => { if (!Visible) _hide.Stop(); };
        }
        Button Flat(string text, int w) { var b = new Button { Text = text, Width = w, FlatStyle = FlatStyle.Flat, BackColor = BgSolid, ForeColor = SubSolid, Cursor = Cursors.Hand, TabStop = false }; b.FlatAppearance.BorderSize = 0; return b; }

        // on top of everything, but it never takes the keyboard from a game or what you are writing
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= (int)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST); return cp; } }
        /// <summary>The mouse is on it, or you are writing in it.</summary>
        public bool InUse => Visible && (ContainsFocus || Bounds.Contains(Cursor.Position));

        public void Appear(bool toWrite)
        {
            Fill(); _until = DateTime.UtcNow.AddSeconds(toWrite ? 20 : 10);
            var wa = Screen.PrimaryScreen.WorkingArea; int m = (int)(12 * WidgetWindow.Dpi);
            if (!Visible) Show();
            Location = new Point(wa.Right - Width - m, wa.Bottom - Height - m);
            if (Native.OnWindows) WinUtil.SetTopmost(Handle);
            _hide.Start(); if (toWrite) { Activate(); _text.Focus(); }
        }
        public void Fill()
        {
            _log.SuspendLayout(); foreach (Control c in _log.Controls.Cast<Control>().ToList()) c.Dispose(); _log.Controls.Clear();
            float d = _log.IsHandleCreated ? WidgetWindow.Dpi : 1; int w = (int)((W0 - 40) * (IsHandleCreated ? WidgetWindow.Dpi : 1));
            var last = V.Messages.Skip(Math.Max(0, V.Messages.Count - 12)).ToList();
            if (last.Count == 0) _log.Controls.Add(new Label { Text = "Nothing is written yet.", AutoSize = true, ForeColor = SubSolid, Margin = new Padding(3, 8, 3, 3) });
            foreach (var m in last)
            {
                _log.Controls.Add(new Label { Text = (m.Mine ? "You" : m.Name) + "  " + m.Time.ToString("HH:mm"), AutoSize = true, UseMnemonic = false, ForeColor = m.Mine ? SubSolid : Color.FromArgb(255, T.Accent), Font = new Font(Fonts.Ui, 8.5f, FontStyle.Bold), Margin = new Padding(3, 6, 3, 0) });
                var body = new LinkLabel { Text = m.Text, AutoSize = true, UseMnemonic = false, MaximumSize = new Size(w, 0), ForeColor = ForeColor, LinkColor = Color.FromArgb(255, T.Accent), ActiveLinkColor = ForeColor, Font = new Font(Fonts.Ui, 9.75f), Margin = new Padding(3, 0, 3, 0) }; body.Links.Clear();
                foreach (Match u in Regex.Matches(m.Text, @"https?://[^\s<>""]+")) body.Links.Add(u.Index, u.Length, u.Value);
                body.LinkClicked += (s, e) => { Uri u; if (Uri.TryCreate(e.Link.LinkData as string, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http")) try { Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { } };
                _log.Controls.Add(body);
            }
            _log.ResumeLayout(true); if (_log.Controls.Count > 0) _log.ScrollControlIntoView(_log.Controls[_log.Controls.Count - 1]);
        }
        void Say()
        {
            string t = _text.Text.Trim(); if (t == "" || _sending) return; _sending = true; _send.Enabled = false; Problem(null);
            V.Send(t, err => { if (IsDisposed) return; _sending = false; _send.Enabled = true; if (err == null) { _text.Clear(); V.Seen(); Fill(); } else Problem("Not sent. " + err); });
        }
        void Problem(string s) { _err.Text = s ?? ""; _err.Height = s == null ? 0 : (int)(34 * WidgetWindow.Dpi); }
        protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } base.OnFormClosing(e); }
        protected override void Dispose(bool d) { if (d) _hide.Dispose(); base.Dispose(d); }
        public Bitmap Preview() { CreateControl(); Fill(); PerformLayout(); var b = new Bitmap(Width, Height); DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); return b; }
    }

    /// <summary>Where the page is, and what the others call you.</summary>
    public class StreamSetup : ThemedForm
    {
        sealed class Way { public string Id, Text; public override string ToString() => Text; }
        public StreamLink Link; public string PersonName, Browser;
        /// <summary>filled: the address wasn't written by the user but found, so all that is left is the name. browser: as in the settings; null = never chosen.</summary>
        public StreamSetup(Theme t, string link, string name, bool filled = false, string browser = null) : base(t)
        {
            Text = "Streaming – Battery Widget"; ClientSize = new Size(560, 285); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(22, 16, 22, 12), BackColor = BgSolid };
            Func<string, TextBox> box = v => new TextBox { Text = v, Width = 510, BorderStyle = BorderStyle.FixedSingle, BackColor = CardSolid, ForeColor = ForeColor, Font = new Font(Fonts.Ui, 10f), Margin = new Padding(3, 3, 3, 8) };
            root.Controls.Add(Lbl("Streaming", false, 16, true));
            root.Controls.Add(Lbl(filled ? "The address is filled in already. Check your name and press Save: a click on the button then goes live there under it, and what the others write pops up in the corner."
                : "The address of your streaming page on Li'Server, like https://example.com/streaming. A click on the button then goes live there under your name, and what the others write pops up in the corner.", true));
            var l1 = Lbl("Address"); l1.Margin = new Padding(3, 12, 3, 0); root.Controls.Add(l1); var url = box(link); root.Controls.Add(url);
            var two = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 2, Margin = new Padding(0) }; root.Controls.Add(two);
            two.Controls.Add(Lbl("Your name"), 0, 0); var who = box(name); who.Width = 240; who.MaxLength = 30; two.Controls.Add(who, 0, 1);
            // the browser: Chrome or Edge from the start, those that make a good stream
            Browser = browser ?? ""; var all = Browsers.All(); ComboBox pick = null; if (all.Count > 1)
            {
                var std = all.FirstOrDefault(b => b.Standard); var lb = Lbl("Open it in"); lb.Margin = new Padding(18, 0, 3, 0); two.Controls.Add(lb, 1, 0);
                pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = CardSolid, ForeColor = ForeColor, Width = 252, Margin = new Padding(18, 3, 3, 8), Font = new Font(Fonts.Ui, 10f) }; two.Controls.Add(pick, 1, 1);
                foreach (var b in all) pick.Items.Add(new Way { Id = b.Id, Text = b.Name + (b.Weak ? " – poor quality" : "") });
                pick.Items.Add(new Way { Id = StreamView.Usual, Text = "The one Windows uses" + (std == null ? "" : " (" + std.Name + ")") }); pick.Items.Add(new Way { Id = "", Text = "Ask each time" });
                string want = browser ?? all.FirstOrDefault(b => !b.Weak)?.Id ?? StreamView.Usual; pick.SelectedItem = pick.Items.Cast<Way>().FirstOrDefault(w => w.Id == want) ?? pick.Items.Cast<Way>().Last();
            }
            var bar = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 6, 0, 0), WrapContents = false }; var ok = Btn("Save", true); var no = Btn("Cancel"); var st = Lbl("", true); st.Margin = new Padding(10, 8, 0, 0); st.MaximumSize = new Size(330, 0);
            bar.Controls.AddRange(new Control[] { ok, no, st }); root.Controls.Add(bar); Controls.Add(root); AcceptButton = ok; CancelButton = no; no.DialogResult = DialogResult.Cancel;
            Shown += (s, e) => { var first = url.Text == "" ? url : who; first.Focus(); first.SelectAll(); };
            ok.Click += (s, e) =>
            {
                var l = StreamLink.Parse(url.Text); if (l == null) { st.Text = "That isn't the address of a page. It looks like https://example.com/streaming"; return; }
                PersonName = who.Text.Trim() == "" ? Environment.UserName : who.Text.Trim().Split('@')[0]; if (pick != null) Browser = ((Way)pick.SelectedItem).Id; ok.Enabled = false; st.Text = "Checking…";
                new Thread(() => { string err = null; try { new StreamRoom(l, "check").Check(); } catch (Exception ex) { err = StreamRoom.Why(ex); } OnUi(() => { ok.Enabled = true; if (err != null) { st.Text = err; return; } Link = l; DialogResult = DialogResult.OK; }); }) { IsBackground = true }.Start();
            };
        }
    }
}
