// Overlay.cs – temperatures, load, clocks, watts and frames per second over a game, in the corner of the screen. Only while a game is in front.
// It is a window of its own on top of the game: nothing goes into the game. Mouse and keyboard don't notice it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace BatteryWidget
{
    /// <summary>One value. Kind: temp, load, clock, watts, size (GB), fps, low. Num: the number itself, for rings and bars.</summary>
    public class OvCell
    {
        public string Kind, Text, Unit; public double Num; public Color Color;
        /// <summary>For the designs with little room: watts without a decimal.</summary>
        public string Short;
        public OvCell(string kind, double v, int dec, string unit, Color c) { Kind = kind; Num = v; Unit = unit; Color = c; Text = N(v, dec); Short = kind == "watts" ? N(v, 0) : Text; }
        static string N(double v, int d) => double.IsNaN(v) ? "–" : v.ToString("F" + d, CultureInfo.InvariantCulture);
    }
    /// <summary>One line: cpu, gpu, vram, ram or fps. Name: the color of its name, Tint: of its ring or bar.</summary>
    public class OvRow { public string Kind = "", Label = ""; public Color Name, Tint; public List<OvCell> Cells = new List<OvCell>(); public OvCell this[string kind] => Cells.FirstOrDefault(c => c.Kind == kind); }

    /// <summary>Letters like the ones of on-screen displays, drawn as lines: narrow, square, a zero with a stroke. No font has to be installed.</summary>
    public static class OvFont
    {
        // A field of 8 x 12; capitals and figures fill it. Lines are separated by |
        static readonly Dictionary<char, string> Shapes = new Dictionary<char, string> {
            { '0', "1,0 7,0 8,1 8,11 7,12 1,12 0,11 0,1 1,0 2,0|1.8,9.4 6.2,2.6" }, { '1', "0.8,1.8 4,0 4,12|0.6,12 7.4,12" }, { '2', "0,1.4 1,0 7,0 8,1 8,5 7,6 1,6.4 0,7.4 0,12 8,12" },
            { '3', "0,1 1,0 7,0 8,1 8,5 7,6 8,7 8,11 7,12 1,12 0,11|2.6,6 7,6" }, { '4', "1,0 0,1.6 0,8 8,8|6,3.4 6,12" }, { '5', "8,0 0,0 0,5 7,5 8,6 8,11 7,12 1,12 0,11" },
            { '6', "7.4,0 1,0 0,1 0,11 1,12 7,12 8,11 8,6.4 7,5.4 0,5.4" }, { '7', "0,0 8,0 8,2.4 3.4,12" }, { '8', "1,0 7,0 8,1 8,5 7,6 8,7 8,11 7,12 1,12 0,11 0,7 1,6 0,5 0,1 1,0 2,0|1,6 7,6" },
            { '9', "8,6.6 1,6.6 0,5.6 0,1 1,0 7,0 8,1 8,11 7,12 0.6,12" }, { 'A', "0,12 0,2 2,0 6,0 8,2 8,12|0,7 8,7" }, { 'B', "0,6 6.6,6 7.6,5 7.6,1 6.6,0 0,0 0,12 7,12 8,11 8,7 6.6,6" },
            { 'C', "8,1.6 7,0 1,0 0,1 0,11 1,12 7,12 8,10.4" }, { 'D', "0,0 6,0 8,2 8,10 6,12 0,12 0,0 1,0" }, { 'E', "8,0 0,0 0,12 8,12|0,6 6,6" }, { 'F', "8,0 0,0 0,12|0,6 6,6" },
            { 'G', "8,1.6 7,0 1,0 0,1 0,11 1,12 7,12 8,11 8,7 5,7" }, { 'H', "0,0 0,12|8,0 8,12|0,6 8,6" }, { 'I', "1,0 7,0|4,0 4,12|1,12 7,12" }, { 'J', "3,0 8,0|7,0 7,11 6,12 1,12 0,11 0,9" },
            { 'K', "0,0 0,12|8,0 1,6 8,12" }, { 'L', "0,0 0,12 8,12" }, { 'M', "0,12 0,0 4,5 8,0 8,12" }, { 'N', "0,12 0,0 8,12 8,0" }, { 'O', "1,0 7,0 8,1 8,11 7,12 1,12 0,11 0,1 1,0 2,0" },
            { 'P', "0,12 0,0 7,0 8,1 8,6 7,7 0,7" }, { 'Q', "1,0 7,0 8,1 8,11 7,12 1,12 0,11 0,1 1,0 2,0|5,9 8.6,12.8" }, { 'R', "0,12 0,0 7,0 8,1 8,6 7,7 0,7|4,7 8,12" },
            { 'S', "8,1.4 7,0 1,0 0,1 0,5 1,6 7,6 8,7 8,11 7,12 1,12 0,10.6" }, { 'T', "0,0 8,0|4,0 4,12" }, { 'U', "0,0 0,11 1,12 7,12 8,11 8,0" }, { 'V', "0,0 4,12 8,0" }, { 'W', "0,0 1.4,12 4,5 6.6,12 8,0" },
            { 'X', "0,0 8,12|8,0 0,12" }, { 'Y', "0,0 4,6 8,0|4,6 4,12" }, { 'Z', "0,0 8,0 0,12 8,12" }, { 'z', "1,4.6 7,4.6 1,12 7,12" }, { 'm', "0,12 0,4.6|0,5.6 1,4.6 3,4.6 4,5.6 4,12|4,5.6 5,4.6 7,4.6 8,5.6 8,12" },
            { 's', "7.4,4.6 1,4.6 0,5.6 0,7.4 1,8.2 7,8.2 8,9.2 8,11 7,12 0.6,12" }, { '°', "2.4,0 5.6,0 5.6,4 2.4,4 2.4,0 3,0" }, { '%', "0.6,0 3,0 3,3 0.6,3 0.6,0 1,0|8,0 0,12|5,9 7.4,9 7.4,12 5,12 5,9 6,9" },
            { '.', "4,11.6 4,12" }, { ',', "4.4,11.4 3.4,13.6" }, { ':', "4,4 4,4.4|4,11.6 4,12" }, { '-', "1,6 7,6" }, { '–', "1,6 7,6" }, { '+', "0.6,6 7.4,6|4,2.6 4,9.4" }, { '/', "8,0 0,12" }, { '\'', "4,0 4,3" },
            { '(', "5.6,0 3,3 3,9 5.6,12" }, { ')', "2.4,0 5,3 5,9 2.4,12" }, { '#', "2.6,0 1.6,12|6.4,0 5.4,12|0,4 8,4|0,8 8,8" }, { '_', "0,12 8,12" }, { '&', "8,12 1,3 1,1 2,0 5,0 6,1 6,3 0,8 0,11 1,12 5,12 8,7" } };
        static readonly Dictionary<char, PointF[][]> _lines = new Dictionary<char, PointF[][]>();
        static PointF[][] Lines(char c)
        {
            PointF[][] l; if (_lines.TryGetValue(c, out l)) return l;
            string s; if (!Shapes.TryGetValue(c, out s) && !Shapes.TryGetValue(char.ToUpperInvariant(c), out s) && !Shapes.TryGetValue(Plain(c), out s)) s = "";
            return _lines[c] = s.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(' ').Select(q => { var a = q.Split(','); return new PointF(float.Parse(a[0], CultureInfo.InvariantCulture), float.Parse(a[1], CultureInfo.InvariantCulture)); }).ToArray()).ToArray();
        }
        static char Plain(char c) { var d = c.ToString().Normalize(NormalizationForm.FormD); return d.Length > 0 ? char.ToUpperInvariant(d[0]) : ' '; }      // Ä is A

        /// <summary>The step from one letter to the next for letters this high.</summary>
        public static float Step(float h) => h * 11f / 15f;
        public static float Width(string s, float h) => s.Length == 0 ? 0 : Step(h) * s.Length - h * 1.4f / 15f;
        /// <summary>Lines for the text with its top left corner there. h: the height of a capital.</summary>
        public static GraphicsPath Path(string s, float x, float y, float h, float thick)
        {
            var path = new GraphicsPath(); float fx = (Step(h) - h * 1.4f / 15f - thick) / 8f, fy = (h - thick) / 12f;
            foreach (char c in s)
            {
                foreach (var l in Lines(c)) { path.StartFigure(); path.AddLines(l.Select(p => new PointF(x + thick / 2 + p.X * fx, y + thick / 2 + p.Y * fy)).ToArray()); }
                x += Step(h);
            }
            return path;
        }
    }

    public static class OvPaint
    {
        /// <summary>The colors of the display that everybody knows.</summary>
        public static readonly Color Cpu = Theme.C("#0080C0"), Gpu = Theme.C("#008040"), Game = Theme.C("#C08080"), Ram = Theme.C("#9070C0"), Value = Theme.C("#FF8000"), Fps = Color.White;
        /// <summary>The same, lighter: for the designs on a dark plate.</summary>
        public static readonly Color Cpu2 = Theme.C("#4DB2FF"), Gpu2 = Theme.C("#3DDC84"), Game2 = Theme.C("#FFA45C"), Ram2 = Theme.C("#B79BFF");
        const float Unit = 0.54f;

        /// <summary>The rows as a picture, see-through where there is nothing. h: the height of a figure in pixels.</summary>
        public static Bitmap Draw(List<OvRow> rows, float h, bool plate)
        {
            float step = OvFont.Step(h), u = h * Unit, thick = Math.Max(1.3f, h * 0.16f), thin = Math.Max(1.1f, u * 0.17f), edge = Math.Max(1f, h * 0.075f), pad = (float)Math.Ceiling(edge + (plate ? h * 0.45f : 1));
            int cols = rows.Count == 0 ? 0 : rows.Max(r => r.Cells.Count); float names = rows.Count == 0 ? 0 : Math.Max(4, rows.Max(r => r.Label.Length)) * step;
            // All columns are equally wide, for five figures and the longest unit: nothing jumps when a value gets longer.
            float unit = rows.SelectMany(r => r.Cells).Select(c => OvFont.Width(c.Unit, u)).DefaultIfEmpty(0).Max(), pitch = Math.Max(5, rows.SelectMany(r => r.Cells).Select(c => c.Text.Length).DefaultIfEmpty(0).Max()) * step + h * 0.65f + unit;
            var right = Enumerable.Range(0, cols).Select(c => names + 5 * step + c * pitch).ToArray(); float x = cols == 0 ? names : right[cols - 1] + h * 0.45f + rows.Where(r => r.Cells.Count == cols).Max(r => OvFont.Width(r.Cells[cols - 1].Unit, u));
            float line = h * 1.4f; var bmp = new Bitmap(Math.Max(1, (int)Math.Ceiling(x + 2 * pad)), Math.Max(1, (int)Math.Ceiling(line * rows.Count - (line - h) + 2 * pad)), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (plate) using (var p = BatteryWidget.Draw.Round(new RectangleF(0, 0, bmp.Width, bmp.Height), h * 0.35f)) using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillPath(b, p);
                float y = pad;
                foreach (var r in rows)
                {
                    Ink(g, r.Label.ToUpperInvariant(), pad, y, h, thick, edge, r.Name);      // (the small m, s and z are for units)
                    for (int c = 0; c < r.Cells.Count; c++)
                    {
                        var cell = r.Cells[c];
                        Ink(g, cell.Text, pad + right[c] - OvFont.Width(cell.Text, h), y, h, thick, edge, cell.Color);
                        Ink(g, cell.Unit, pad + right[c] + h * 0.42f, y, u, thin, edge, cell.Color);
                    }
                    y += line;
                }
            }
            return bmp;
        }

        static void Ink(Graphics g, string s, float x, float y, float h, float thick, float edge, Color c)
        {
            if (string.IsNullOrEmpty(s)) return;
            using (var p = OvFont.Path(s, x, y, h, thick))
            {
                using (var black = new Pen(Color.FromArgb(235, 0, 0, 0), thick + 2 * edge) { LineJoin = LineJoin.Round, StartCap = LineCap.Square, EndCap = LineCap.Square }) g.DrawPath(black, p);
                using (var ink = new Pen(c, thick) { LineJoin = LineJoin.Miter, MiterLimit = 2, StartCap = LineCap.Square, EndCap = LineCap.Square }) g.DrawPath(ink, p);
            }
        }

        /// <summary>"AMD Ryzen 7 9850X3D 8-Core Processor" is 9850X3D.</summary>
        public static string ShortCpu(string full)
        {
            foreach (var w in Regex.Replace(full ?? "", @"\((R|TM|C)\)|@.*$", " ", RegexOptions.IgnoreCase).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            { var m = Regex.Match(w, @"^(?:i\d-|[wW]\d?-|[a-zA-Z]{1,2}-?)?(\d{3,5}[A-Za-z0-9]{0,4})$"); if (m.Success) return m.Groups[1].Value.ToUpperInvariant(); }
            return "CPU";
        }
        /// <summary>"NVIDIA GeForce RTX 4080 SUPER" is 4080 S.</summary>
        public static string ShortGpu(string full)
        {
            string s = Regex.Replace(full ?? "", @"\((R|TM|C)\)|\b(NVIDIA|GeForce|RTX|GTX|AMD|ATI|Radeon|RX|Intel|Arc|Graphics|Laptop|GPU|Max-Q)\b", " ", RegexOptions.IgnoreCase);
            s = Regex.Replace(Regex.Replace(s, @"\bSUPER\b", "S", RegexOptions.IgnoreCase), @"\s+", " ").Trim().ToUpperInvariant();
            return s == "" || s.Length > 12 ? "GPU" : s;
        }
    }

    /// <summary>What is known about the window in front.</summary>
    public class Front { public IntPtr Wnd; public int Pid; public string Exe = "", Path = ""; public Rectangle Area; public bool Full, Exclusive; }

    /// <summary>Is that a game?</summary>
    public static class Games
    {
        static readonly HashSet<string> Never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "chromium", "librewolf", "zen", "arc", "msedgewebview2",
            "vlc", "mpv", "mpc-hc", "mpc-hc64", "mpc-be64", "potplayermini64", "jellyfinmediaplayer", "jellyfin desktop", "jellyfin", "plex", "plexamp", "plex htpc", "kodi", "stremio", "wmplayer", "microsoft.media.player", "video.ui", "netflix", "spotify",
            "obs64", "obs32", "streamlabs obs", "discord", "slack", "teams", "ms-teams", "zoom", "viber", "telegram", "whatsapp", "skype", "rustdesk", "anydesk", "teamviewer", "mstsc", "parsecd", "moonlight", "vmware", "virtualboxvm", "vmconnect",
            "powerpnt", "winword", "excel", "acrobat", "photos", "microsoft.photos", "photoshop", "illustrator", "resolve", "premiere", "afterfx", "blender", "devenv", "code", "cursor", "windowsterminal", "cmd", "powershell", "notepad", "taskmgr", "mmc",
            "steam", "steamwebhelper", "epicgameslauncher", "battle.net", "eadesktop", "ubisoftconnect", "upc", "galaxyclient", "riotclientux", "riotclientservices", "leagueclientux", "xboxapp", "xboxpcapp", "gamebar", "nvidia app", "qbittorrent", "claude",
            "explorer", "dwm", "applicationframehost", "lockapp", "logonui", "searchhost", "startmenuexperiencehost", "shellexperiencehost", "textinputhost", "widgets", "widgetboard", "scrnsave", "photoscreensaver", "msiafterburner", "rtss", "batterywidget" };
        static readonly string[] Homes = { @"\steamapps\common\", @"\epic games\", @"\riot games\", @"\xboxgames\", @"\gog galaxy\games\", @"\gog games\", @"\ea games\", @"\origin games\", @"\ubisoft game launcher\games\", @"\battle.net\games\", @"\rockstar games\" };

        /// <summary>known: Windows has it on its own list of games.</summary>
        public static bool Known(string path, ICollection<string> known) => path != "" && (known.Contains(path) || Homes.Any(h => path.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0)) && !Helper(path);
        static bool Helper(string path) { string n = System.IO.Path.GetFileNameWithoutExtension(path.Replace('\\', '/')).ToLowerInvariant(); return new[] { "launcher", "setup", "install", "crash", "updater", "anticheat", "easyanticheat", "redist" }.Any(n.Contains); }

        /// <summary>Worth a closer look: it fills the screen, or it is known as a game. yes, no: what you said about it.</summary>
        public static bool Maybe(Front f, bool known, ICollection<string> yes, ICollection<string> no)
        {
            if (f == null || f.Exe == "" || no.Contains(f.Exe.ToLowerInvariant())) return false;
            if (yes.Contains(f.Exe.ToLowerInvariant())) return true;
            return !Never.Contains(f.Exe) && (known || f.Full || f.Exclusive);
        }
        /// <summary>counting: Windows tells how many pictures it shows (fps; null = none). Then something unknown that fills the screen is a game if it draws all the time by itself; a browser or a player has others do that.</summary>
        public static bool Is(Front f, bool known, bool saidYes, bool counting, double? fps) => saidYes || known || f.Exclusive || (counting && fps >= 12);
    }

    public class OverlayWindow : Form
    {
        public OverlayWindow() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Text = "Battery Widget overlay"; }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= (int)(Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST); if (!Moving) cp.ExStyle |= (int)Native.WS_EX_TRANSPARENT; return cp; }
        }
        protected override bool ShowWithoutActivation => true;

        // ---- moving it: for that time it takes the mouse, has a frame, and a line that says what to do ----
        /// <summary>The user let go of it (true: pressed "Done").</summary>
        public event Action<bool> Dropped;
        /// <summary>A right-click on it.</summary>
        public event Action Asked;
        public bool Held => _held;
        public bool Moving { get; private set; }
        Point _grab; bool _held, _press; Rectangle _done; Size _pic; int _above;
        /// <summary>Where the overlay itself is, without the frame.</summary>
        public Rectangle Inner => new Rectangle(Left + Frame, Top + Frame + _above, _pic.Width, _pic.Height);
        const int Frame = 10;
        public void MoveMode(bool on)
        {
            if (Moving == on) return; Moving = on; _held = _press = false; Capture = false; Cursor = on ? Cursors.SizeAll : Cursors.Default;
            if (Native.OnWindows && IsHandleCreated) { long ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE); Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, on ? ex & ~(long)Native.WS_EX_TRANSPARENT : ex | (long)Native.WS_EX_TRANSPARENT); }
        }
        /// <summary>The overlay in its frame: dark enough to be seen and caught everywhere.</summary>
        public Bitmap Framed(Bitmap pic, Color accent, Point at)
        {
            float k = WidgetWindow.Dpi; var f = Fonts.Get(13 * k, FontStyle.Regular, true); const string hint = "Drag it  ·  right-click: style", done = "Done"; int line = (int)(30 * k), w, hw, dw; using (var one = new Bitmap(1, 1)) using (var g = Graphics.FromImage(one)) { hw = (int)Math.Ceiling(Fonts.Width(g, hint, f)); dw = (int)(Math.Ceiling(Fonts.Width(g, done, f)) + 26 * k); }
            w = Math.Max(pic.Width, (int)(hw + dw + 18 * k)); var scr = Screen.FromPoint(at).Bounds; if (!_held) _above = at.Y + pic.Height + Frame + line > scr.Bottom ? line : 0; _pic = pic.Size;      // at the bottom of the screen the line is over it
            var b = new Bitmap(w + 2 * Frame, pic.Height + 2 * Frame + line, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; var all = new RectangleF(1, 1, b.Width - 2, b.Height - 2);
                using (var p = Draw.Round(all, 10)) { using (var br = new SolidBrush(Color.FromArgb(150, 14, 16, 22))) g.FillPath(br, p); using (var pen = new Pen(accent, Math.Max(1.5f, 1.5f * k)) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p); }
                g.DrawImage(pic, new Rectangle(Frame, Frame + _above, pic.Width, pic.Height)); int y = _above > 0 ? Frame / 2 : Frame + pic.Height + Frame / 2; float mid = y + line / 2f + Fonts.Ascent(f) * 0.36f;
                using (var br = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) Fonts.Text(g, hint, f, br, Frame + 2, mid);
                _done = new Rectangle(b.Width - Frame - dw, y + (int)(3 * k), dw, line - (int)(6 * k)); using (var p = Draw.Round(_done, _done.Height / 2f)) using (var br = new SolidBrush(accent)) g.FillPath(br, p);
                using (var br = new SolidBrush(accent.GetBrightness() > 0.6f ? Color.Black : Color.White)) Fonts.Text(g, done, f, br, _done.X + 13 * k, mid);
            }
            return b;
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if (!Moving) return;
            if (e.Button != MouseButtons.Left) return; if (_done.Contains(e.Location)) { _press = true; return; }
            _held = true; _grab = e.Location; Capture = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (!Moving || _press) return; if (!_held) { Cursor = _done.Contains(e.Location) ? Cursors.Hand : Cursors.SizeAll; return; }
            var m = PointToScreen(e.Location); var at = new Point(m.X - _grab.X, m.Y - _grab.Y); var inner = new Rectangle(at.X + Frame, at.Y + Frame + _above, _pic.Width, _pic.Height);
            if ((ModifierKeys & Keys.Alt) == 0) { var d = Overlay.Snap(Screen.FromPoint(m).Bounds, inner, (int)(14 * WidgetWindow.Dpi), 6); at.Offset(d); }
            if (at != Location) { if (Native.OnWindows) Native.SetWindowPos(Handle, IntPtr.Zero, at.X, at.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 0x4); else Location = at; }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e); if (!Moving) return; if (e.Button == MouseButtons.Right) { if (!_held && !_press) Asked?.Invoke(); return; } if (e.Button != MouseButtons.Left) return;
            if (_press) { _press = false; if (_done.Contains(e.Location)) Dropped?.Invoke(true); return; }        // (when it is let go of, like every button: the click must not end in the game)
            if (!_held) return; _held = false; Capture = false; Dropped?.Invoke(false);
        }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (_held && !Capture) { _held = false; Dropped?.Invoke(false); } }

        /// <summary>at: where its top left corner goes; while it is moved, where the overlay without the frame is. keep: it stays where the mouse has it. raise: over everything else.</summary>
        public void Put(Bitmap bmp, Point at, bool keep = false, bool raise = true)
        {
            if (keep && Visible) at = Location; else if (Moving) at = new Point(at.X - Frame, at.Y - Frame - _above);
            if (Native.OnWindows)
            {
                IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = bmp.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(mem, hb);
                try
                {
                    var size = new SIZE(bmp.Width, bmp.Height); var src = new POINT(0, 0); var pos = new POINT(at.X, at.Y); var blend = new BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
                    Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, Native.ULW_ALPHA);
                }
                finally { Native.SelectObject(mem, old); Native.DeleteObject(hb); Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen); }
            }
            if (!Visible) Show();
            if (Native.OnWindows && raise) Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);      // a game that comes to the front goes over it otherwise
        }
    }

    public class Overlay : IDisposable
    {
        static class Win
        {
            [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
            [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
            [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "QueryFullProcessImageNameW")] public static extern bool ImageName(IntPtr p, uint flags, StringBuilder name, ref int size);
        }

        public static Dictionary<string, object> Defaults() => new Dictionary<string, object> {
            { "on", false }, { "design", "classic" }, { "corner", "tl" }, { "x", 0.0 }, { "y", 0.0 }, { "screen", "" }, { "stay", true }, { "size", 1.0 }, { "every", 1000 }, { "colors", "classic" }, { "margin", 6 },
            { "cpu", true }, { "gpu", true }, { "fps", true }, { "ram", false }, { "vram", false }, { "low", false },
            { "temp", true }, { "load", true }, { "clock", true }, { "watts", true }, { "name_cpu", "" }, { "name_gpu", "" }, { "name_vram", "" }, { "name_ram", "" }, { "name_game", "" },
            { "yes", new List<object>() }, { "no", new List<object>() } };

        public readonly Cfg C; readonly Suite _suite; readonly SensorHub _hub; readonly FrameWatch _frames = new FrameWatch();
        readonly AutoResetEvent _wake = new AutoResetEvent(false); Thread _thread; volatile bool _stop; OverlayWindow _window;
        ICard _card; bool _cardTried; string _cpuName; DateTime _showUntil = DateTime.MinValue;
        /// <summary>The last game it was shown in.</summary>
        public string Last { get; private set; } = "";
        public Overlay(Suite s, Cfg c, SensorHub hub) { _suite = s; C = c; _hub = hub; }
        public bool On => C.Bool("on");

        public void Start()
        {
            if (_thread != null || !(On || _showUntil > DateTime.UtcNow)) return;
            _stop = false; _thread = new Thread(Loop) { IsBackground = true, Name = "overlay", Priority = ThreadPriority.BelowNormal }; _thread.Start();
        }
        public string Design => C.Str("design", "classic");
        public bool Plate => C.Bool("plate", OvLooks.Plate(Design));
        /// <summary>For this long it is there without a game too.</summary>
        public void Show(int seconds) { _showUntil = DateTime.UtcNow.AddSeconds(seconds); if (_thread == null) Start(); else _wake.Set(); }
        /// <summary>A setting; what it changes is there to be seen for a moment.</summary>
        public void Set(string key, object v) { C[key] = v; C.Save(); if (key == "on" && !On) { Done(); _showUntil = DateTime.MinValue; _wake.Set(); } else { Show(8); Now(); } }

        // ---- who is in front --------------------------------------------------------------------------------
        static readonly uint Me = (uint)Process.GetCurrentProcess().Id;
        static Front Look(IntPtr h)
        {
            if (!Native.OnWindows || h == IntPtr.Zero) return null;
            uint pid; Native.GetWindowThreadProcessId(h, out pid); if (pid == 0 || pid == Me) return null;
            RECT r; var p = new POINT(0, 0); if (!Win.GetClientRect(h, out r) || r.Width < 320 || r.Height < 240 || !Win.ClientToScreen(h, ref p)) return null;
            var f = new Front { Wnd = h, Pid = (int)pid, Area = new Rectangle(p.X, p.Y, r.Width, r.Height) }; var scr = Screen.FromRectangle(f.Area).Bounds;
            f.Full = f.Area.Left <= scr.Left && f.Area.Top <= scr.Top && f.Area.Right >= scr.Right && f.Area.Bottom >= scr.Bottom;
            int state; f.Exclusive = f.Full && Native.SHQueryUserNotificationState(out state) == 0 && state == 3;
            IntPtr proc = Win.OpenProcess(0x1000, false, pid);              // only its name: what every program may ask
            if (proc != IntPtr.Zero) try { var sb = new StringBuilder(1024); int n = sb.Capacity; if (Win.ImageName(proc, 0, sb, ref n)) f.Path = sb.ToString(); } finally { Native.CloseHandle(proc); }
            if (f.Path != "") f.Exe = System.IO.Path.GetFileNameWithoutExtension(f.Path); else try { using (var q = Process.GetProcessById((int)pid)) f.Exe = q.ProcessName; } catch { }
            return f;
        }

        HashSet<string> _known = new HashSet<string>(StringComparer.OrdinalIgnoreCase); DateTime _knownAt;
        /// <summary>Windows' own list of games (the Game Bar's).</summary>
        HashSet<string> KnownGames()
        {
            if ((DateTime.UtcNow - _knownAt).TotalSeconds < 60) return _known; _knownAt = DateTime.UtcNow;
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                    if (k != null) { var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var n in k.GetSubKeyNames()) using (var c = k.OpenSubKey(n)) { var v = c?.GetValue("MatchedExeFullPath") as string; if (!string.IsNullOrEmpty(v)) all.Add(v); } _known = all; }
            }
            catch { }
            return _known;
        }

        /// <summary>Can the place of the overlay be seen, or does another window lie over the game there? This program's own windows, the taskbar and the Start menu don't count.</summary>
        static bool Seen(Front g, Rectangle spot)
        {
            if (!g.Area.IntersectsWith(spot)) return true;                  // it was put next to the game, on another screen say
            IntPtr game = DeskNative.GetAncestor(g.Wnd, 2); int covered = 0, n = 0;
            foreach (var p in new[] { new Point(spot.Left + 4, spot.Top + 4), new Point(spot.Right - 4, spot.Top + 4), new Point(spot.Left + spot.Width / 2, spot.Top + spot.Height / 2), new Point(spot.Left + 4, spot.Bottom - 4), new Point(spot.Right - 4, spot.Bottom - 4) })
            {
                if (!g.Area.Contains(p)) continue; n++; IntPtr h = DeskNative.GetAncestor(DeskNative.WindowFromPoint(new POINT(p.X, p.Y)), 2); if (h == game || h == IntPtr.Zero || WinUtil.InTaskbar(h)) continue;
                uint pid; Native.GetWindowThreadProcessId(h, out pid); if (pid != Me && pid != (uint)g.Pid) covered++;
            }
            return covered * 2 <= n;
        }

        // ---- the work ---------------------------------------------------------------------------------------
        static readonly HashSet<string> Need = new HashSet<string> { "lhm:/amdcpu/0/", "lhm:/intelcpu/0/" }, NeedGpu = new HashSet<string> { "lhm:/amdcpu/0/", "lhm:/intelcpu/0/", "lhm:/gpu-amd/0/", "lhm:/gpu-amd/1/", "lhm:/gpu-intel/0/", "lhm:/gpu-nvidia/0/" };

        Front _game; Rectangle _spot; volatile bool _moving; Rectangle _base;
        void Loop()
        {
            int shown = 0; DateTime lastMaybe = DateTime.MinValue, tryFrames = DateTime.MinValue;
            while (!_stop)
            {
                try
                {
                    bool demo = _moving || _showUntil > DateTime.UtcNow; if (!On && !demo) break;
                    var f = Look(Native.OnWindows ? Native.GetForegroundWindow() : IntPtr.Zero); bool known = f != null && Games.Known(f.Path, KnownGames()); var yes = C.Strings("yes"); var never = C.Strings("no"); bool maybe = On && Games.Maybe(f, known, yes, never); var now = DateTime.UtcNow;
                    var behind = On && (_moving || C.Bool("stay", true)) ? Behind(never) : null;
                    if (maybe || behind != null || demo)
                    {
                        lastMaybe = now; if (!_frames.On && now >= tryFrames && C.Bool("fps", true) && !_frames.Start()) tryFrames = now.AddSeconds(60);
                        _hub.Also = Card() == null ? NeedGpu : Need;       // (stays until the overlay is switched off: finding the sensors anew would take its time at the start of every game)
                        _frames.Hurry(); if (_frames.On) Thread.Sleep(40);
                    }
                    else if (_frames.On && (now - lastMaybe).TotalSeconds > 30) _frames.Dispose();
                    double low = 0; double? fps = f != null && _frames.On ? _frames.Counter.Fps(f.Pid, Stopwatch.GetTimestamp(), out low) : null;
                    bool show = maybe && (shown == f.Pid || Games.Is(f, known, yes.Contains(f.Exe.ToLowerInvariant()), _frames.On, fps));
                    // Another window is in front: the game that was there before can still be seen, next to it or on another screen.
                    if (show) _game = f; else if (behind != null) { f = behind; fps = _frames.On ? _frames.Counter.Fps(f.Pid, Stopwatch.GetTimestamp(), out low) : null; show = _moving || _spot.IsEmpty || Seen(f, _spot); }
                    shown = show ? f.Pid : 0; if (show) Last = f.Exe;
                    if (show || demo)
                    {
                        var area = show ? f.Area : Screen.PrimaryScreen.Bounds;
                        var vals = Values(); var graph = show ? (_frames.On ? _frames.Counter.Graph(f.Pid) : null) : Made();
                        _suite.OnUi(() => { _vals = vals; _fps = show ? fps : 144; _low = show ? low : 112; _graph = graph; Paint(area); });
                    }
                    else _suite.OnUi(() => _window?.Hide());
                    _wake.WaitOne(show || demo ? Math.Max(250, C.Int("every", 1000)) : 1000);
                }
                catch (Exception ex) { Program.Log(ex); _wake.WaitOne(5000); }
            }
            _hub.Also = null; _frames.Dispose(); _suite.OnUi(() => _window?.Hide()); _thread = null;
        }
        /// <summary>The game that was in front before: null when it was closed, is minimised, or isn't wanted any more.</summary>
        Front Behind(List<string> never)
        {
            var g = _game; if (g == null) return null; uint pid; Native.GetWindowThreadProcessId(g.Wnd, out pid); if (pid != (uint)g.Pid || never.Contains(g.Exe.ToLowerInvariant())) { _game = null; return null; }
            if (!Native.IsWindowVisible(g.Wnd) || PinNative.IsIconic(g.Wnd)) return null; return Look(g.Wnd);
        }

        // what was read last
        Values0 _vals; double? _fps = 144; double _low = 112; double[] _graph;
        /// <summary>Shows a change at once, with the values of a moment ago: reading them all again can take a second, and a click that does nothing for a second looks broken.</summary>
        void Now()
        {
            bool there = _window != null && _window.Visible; if (!there && !_moving) return;
            if (_vals == null) _vals = new Values0 { Cpu = OvPaint.ShortCpu(CpuFull()) }; Paint(there && !_base.IsEmpty ? _base : (On ? Behind(C.Strings("no"))?.Area : null) ?? Screen.PrimaryScreen.Bounds);
        }

        void Paint(Rectangle area)
        {
            var rows = Rows(_vals, _fps, _low); var graph = _graph ?? Made();
            if (_stop) return; _base = area; if (_window == null) { _window = new OverlayWindow(); _window.Dropped += Dropped; _window.Asked += Ask; }
            using (var bmp = OvLooks.Draw(Design, rows, Height(area), Plate, graph))
            {
                var at = Spot(area, bmp.Size); if (_window.Moving != _moving) _window.MoveMode(_moving);
                if (!_moving) { _spot = new Rectangle(at, bmp.Size); _window.Put(bmp, at); return; }
                var t = _suite?.Battery?.MenuTheme; bool held = _window.Held;      // in the hand: where the mouse has it; else where it was put, also when it has just got another size
                using (var b = _window.Framed(bmp, t != null ? Color.FromArgb(255, t.Accent) : OvPaint.Cpu2, held ? _window.Inner.Location : at)) _window.Put(b, at, held, _ask == null || _ask.IsDisposed || !_ask.Visible);
            }
        }

        // ---- putting it somewhere with the mouse --------------------------------------------------------------
        /// <summary>It can be dragged, and right-clicked for its look, until "Done".</summary>
        public void MoveIt() { _moving = true; _moved = DateTime.UtcNow; Watch(++_watch); if (_thread == null) Start(); else _wake.Set(); Now(); }
        DateTime _moved; int _watch; ContextMenuStrip _ask;
        void Watch(int n) => WidgetWindow.Later(5000, () => { if (!_moving || n != _watch) return; if (_ask != null && !_ask.IsDisposed && _ask.Visible) _moved = DateTime.UtcNow; if ((DateTime.UtcNow - _moved).TotalSeconds > 120) Done(); else Watch(n); });      // forgotten: it doesn't stay in the way of the mouse
        void Done() { if (!_moving) return; _moving = false; _showUntil = DateTime.UtcNow.AddSeconds(4); Now(); _wake.Set(); }
        void Dropped(bool done) { if (!_moving || _window == null) return; _moved = DateTime.UtcNow; if (done) { Done(); return; } Keep(_window.Inner, _base); Now(); }
        void Ask()
        {
            var b = _suite?.Battery; if (b == null) return; _moved = DateTime.UtcNow; try { _ask?.Dispose(); } catch { }
            _ask = b.NewMenu(); Quick(_ask.Items, b.MenuTheme); Menus.Open(_ask, new Rectangle(Cursor.Position, Size.Empty), 0);
        }
        /// <summary>Remembers the place: as a part of the game's window (or the main screen), so that it is right in every size; or of another screen, if it was put there.</summary>
        public void Keep(Rectangle r, Rectangle area)
        {
            var mid = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2); string screen = ""; if (!area.Contains(mid)) { var s = Screen.FromPoint(mid); area = s.Bounds; screen = s.DeviceName; }
            Func<int, int, int, double> part = (at, from, room) => room <= 0 ? 0 : Math.Max(0, Math.Min(1, Math.Round((at - from) / (double)room, 5)));
            C["corner"] = "free"; C["screen"] = screen; C["x"] = part(r.Left, area.Left, area.Width - r.Width); C["y"] = part(r.Top, area.Top, area.Height - r.Height); C.Save();
        }
        /// <summary>How far to move it so that it lies at an edge or in the middle of the screen, when it is close to that.</summary>
        public static Point Snap(Rectangle scr, Rectangle r, int near, int margin)
        {
            Func<int[], int> best = l => { int b = l.OrderBy(Math.Abs).First(); return Math.Abs(b) <= near ? b : 0; };
            return new Point(best(new[] { scr.Left + margin - r.Left, scr.Right - margin - r.Right, scr.Left + (scr.Width - r.Width) / 2 - r.Left }), best(new[] { scr.Top + margin - r.Top, scr.Bottom - margin - r.Bottom, scr.Top + (scr.Height - r.Height) / 2 - r.Top }));
        }

        /// <summary>Something to show while there is no game.</summary>
        static double[] Made() { var r = new Random(4); return Enumerable.Range(0, 80).Select(i => 6.9 + r.NextDouble() * 0.9 + (i == 22 ? 6 : i == 57 ? 3.5 : 0)).ToArray(); }

        float Height(Rectangle area) => (float)Math.Round(Math.Max(13, Math.Max(area.Height, Screen.FromRectangle(area).Bounds.Height * 0.6) * 15 / 1600.0) * C.Num("size", 1));
        /// <summary>Where it goes: a corner of the game, or the place it was put.</summary>
        public Point Spot(Rectangle a, Size s)
        {
            if (C.Str("corner", "tl") != "free") return Corner(a, s); string name = C.Str("screen", ""); var other = name == "" ? null : Screen.AllScreens.FirstOrDefault(x => x.DeviceName == name); if (other != null) a = other.Bounds;
            return new Point(a.Left + (int)Math.Round(C.Num("x", 0) * Math.Max(0, a.Width - s.Width)), a.Top + (int)Math.Round(C.Num("y", 0) * Math.Max(0, a.Height - s.Height)));
        }
        public Point Corner(Rectangle a, Size s)
        {
            int m = C.Int("margin", 6); string c = C.Str("corner", "tl");
            return new Point(c.EndsWith("r") ? a.Right - s.Width - m : c.EndsWith("c") ? a.Left + (a.Width - s.Width) / 2 : a.Left + m, c.StartsWith("b") ? a.Bottom - s.Height - m : a.Top + m);
        }

        ICard Card()
        {
            if (_card != null || _cardTried) return _card; _cardTried = true;
            string why; if (Native.OnWindows) _card = NvCard.Open(out why); return _card;
        }

        public class Values0 { public double CpuTemp = double.NaN, CpuLoad = double.NaN, CpuClock = double.NaN, CpuWatts = double.NaN, RamUsed = double.NaN, RamPct = double.NaN; public CardNow Gpu = new CardNow(); public string Cpu = "CPU", GpuName = "GPU"; }

        Values0 Values()
        {
            var v = From(_hub.Latest(900)); if (_cpuName == null) _cpuName = OvPaint.ShortCpu(CpuFull()); v.Cpu = _cpuName;
            var card = Card(); if (card != null) { v.Gpu = card.Read(); v.GpuName = OvPaint.ShortGpu(card.Name); }
            return v;
        }
        static string CpuFull() { try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) return k?.GetValue("ProcessorNameString") as string; } catch { return null; } }

        /// <summary>The values out of everything that was read.</summary>
        public static Values0 From(Dictionary<string, Metric> ms)
        {
            // Two graphics cards (often one is inside the processor): the one that works.
            var v = new Values0(); var card = ms.Values.Where(m => m.Device == "GPU" && m.Source == "lhm").GroupBy(m => m.Group).OrderByDescending(g => g.Where(m => m.Kind == "power").Select(m => m.Value ?? 0).DefaultIfEmpty(0).Max()).FirstOrDefault()?.Key;
            Func<string, string, string[], double> first = (dev, kind, names) =>
            {
                var c = ms.Values.Where(m => m.Source == "lhm" && m.Device == dev && m.Kind == kind && m.Value.HasValue && (dev != "GPU" || m.Group == card)).ToList();
                foreach (var n in names) { var m = c.FirstOrDefault(x => x.Name.StartsWith(n, StringComparison.OrdinalIgnoreCase)); if (m != null) return m.Value.Value; }
                return double.NaN;
            };
            Func<string, double> win = k => { Metric m; return ms.TryGetValue(k, out m) && m.Value.HasValue ? m.Value.Value : double.NaN; };
            v.CpuTemp = first("CPU", "temp", new[] { "Core (Tctl/Tdie)", "CPU Package", "Core (Tctl)", "Core (Tdie)", "Package", "Core Max", "Core Average", "CPU" });
            v.CpuLoad = first("CPU", "usage", new[] { "CPU Total" }); if (double.IsNaN(v.CpuLoad)) v.CpuLoad = win("sys:cpu.usage");
            v.CpuWatts = first("CPU", "power", new[] { "Package", "CPU Package" });
            var cores = ms.Values.Where(m => m.Device == "CPU" && m.Source == "lhm" && m.Kind == "clock" && m.Value > 200 && Regex.IsMatch(m.Name, @"core.*#\s*\d+", RegexOptions.IgnoreCase) && m.Name.IndexOf("effective", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            v.CpuClock = cores.Count > 0 ? cores.Max(m => m.Value.Value) : win("sys:cpu.clock");       // the fastest core, as others show it
            v.RamUsed = win("sys:ram.used"); v.RamPct = win("sys:ram.pct");
            v.Gpu.Temp = first("GPU", "temp", new[] { "GPU Core", "GPU" }); v.Gpu.Load = first("GPU", "usage", new[] { "GPU Core", "D3D 3D" }); if (double.IsNaN(v.Gpu.Load)) v.Gpu.Load = win("sys:gpu.usage");
            v.Gpu.Clock = first("GPU", "clock", new[] { "GPU Core" }); v.Gpu.Watts = first("GPU", "power", new[] { "GPU Package", "GPU Total", "GPU Core", "GPU" });
            if (card != null) v.GpuName = OvPaint.ShortGpu(card);
            return v;
        }

        string Name(string key, string def) { string s = C.Str(key, "").Trim(); return s == "" ? def : s.Length > 16 ? s.Substring(0, 16) : s; }

        /// <summary>Cool is green, warm is yellow, hot is red.</summary>
        static Color Heat(double v, double cool, double warm, double hot)
        {
            Color g = Theme.C("#4ADE80"), y = Theme.C("#FACC15"), r = Theme.C("#FF5C5C"); if (double.IsNaN(v)) return Color.White;
            return v <= cool ? g : v <= warm ? BatteryWidget.Draw.Mix(g, y, (v - cool) / (warm - cool)) : BatteryWidget.Draw.Mix(y, r, Math.Min(1, (v - warm) / (hot - warm)));
        }

        public List<OvRow> Rows(Values0 v, double? fps, double low)
        {
            string colors = C.Str("colors", "classic"); bool first = Design == "classic", white = colors == "white", theme = colors == "theme", heat = colors == "heat"; var t = _suite?.Battery?.MenuTheme; if (t == null) theme = false; Color accent = theme ? Color.FromArgb(255, t.Accent) : OvPaint.Value;
            Func<Color, Color, Color> tint = (a, b) => white ? Color.White : theme ? accent : first ? a : b; Color val = white || heat ? Color.White : first ? accent : Color.White; var rows = new List<OvRow>();
            Func<string, string, Color, Color, OvRow> row = (kind, label, a, b) => { var r = new OvRow { Kind = kind, Label = label, Tint = tint(a, b), Name = theme ? Color.White : tint(a, b) }; rows.Add(r); return r; };
            Action<OvRow, string, double, int, string> cell = (r, kind, x, dec, unit) => r.Cells.Add(new OvCell(kind, x, dec, unit, heat && kind == "temp" ? Heat(x, 50, 72, 88) : heat && kind == "load" ? Heat(x, 60, 90, 110) : r.Kind == "fps" ? OvPaint.Fps : val));
            Action<string, string, Color, Color, double, double, double, double> chip = (kind, label, a, b, temp, load, clock, watts) =>
            {
                var r = row(kind, label, a, b); if (heat && C.Bool("load", true)) r.Tint = Heat(load, 60, 90, 110);
                if (C.Bool("temp", true)) cell(r, "temp", temp, 0, "°C"); if (C.Bool("load", true)) cell(r, "load", load, 0, "%"); if (C.Bool("clock", true)) cell(r, "clock", clock, 0, "MHz"); if (C.Bool("watts", true)) cell(r, "watts", watts, 1, "W");
            };
            if (C.Bool("cpu", true)) chip("cpu", Name("name_cpu", v.Cpu), OvPaint.Cpu, OvPaint.Cpu2, v.CpuTemp, v.CpuLoad, v.CpuClock, v.CpuWatts);
            if (C.Bool("gpu", true)) chip("gpu", Name("name_gpu", v.GpuName), OvPaint.Gpu, OvPaint.Gpu2, v.Gpu.Temp, v.Gpu.Load, v.Gpu.Clock, v.Gpu.Watts);
            if (C.Bool("vram") && !double.IsNaN(v.Gpu.MemUsed)) { var r = row("vram", Name("name_vram", "VRAM"), OvPaint.Ram, OvPaint.Ram2); cell(r, "size", v.Gpu.MemUsed, 1, "GB"); cell(r, "load", v.Gpu.MemTotal > 0 ? v.Gpu.MemUsed * 100 / v.Gpu.MemTotal : double.NaN, 0, "%"); }
            if (C.Bool("ram") && !double.IsNaN(v.RamUsed)) { var r = row("ram", Name("name_ram", "RAM"), OvPaint.Ram, OvPaint.Ram2); cell(r, "size", v.RamUsed, 1, "GB"); cell(r, "load", v.RamPct, 0, "%"); }
            if (C.Bool("fps", true) && (_frames.On || fps.HasValue || rows.Count == 0))
            {
                bool label = Design == "classic" || Design == "hud"; var r = row("fps", Name("name_game", label ? "GAME" : "FPS"), OvPaint.Game, OvPaint.Game2); cell(r, "fps", fps ?? 0, 0, label ? "FPS" : r.Label);
                if (C.Bool("low")) cell(r, "low", low > 0 ? low : double.NaN, 0, "1%");
            }
            return rows;
        }

        // ---- the menu ---------------------------------------------------------------------------------------
        /// <summary>The same shape as the widgets' menus.</summary>
        public void Menu(ToolStripItemCollection mi, Theme t)
        {
            Menus.Item(mi, "Show it in games", () => Set("on", !On), On);
            Menus.Item(mi, "Show it now for 10 seconds", () => Show(10));
            Menus.Item(mi, "Move it with the mouse…", MoveIt);
            if (Native.OnWindows && !Native.IsAdmin) Menus.Item(mi, "For FPS and CPU temperature: run as administrator…", () => _suite.EnableAdmin());
            else if (On && Native.OnWindows && !Pawn.Installed) Menus.Item(mi, "No CPU temperature: the PawnIO driver is missing", null, null, false);
            else if (On && _frames.Trouble != "" && _frames.Trouble != "off") Menus.Item(mi, "No FPS: " + _frames.Trouble, null, null, false);
            Menus.Sep(mi);
            Shows(mi, t); Names(mi, t);
            var ev = Menus.Sub(mi, "Check every", t).DropDownItems; foreach (var x0 in new[] { 500, 1000, 2000 }) { int x = x0; Menus.Item(ev, x == 500 ? "half second" : x == 1000 ? "second" : "2 seconds", () => Set("every", x), C.Int("every", 1000) == x); }
            var ga = Menus.Sub(mi, "Games", t).DropDownItems; Tick(ga, "Keep it when I click outside the game", "stay", true); var no = C.Strings("no"); if (Last != "" || no.Count > 0) Menus.Sep(ga);
            if (Last != "") { string l = Last; Menus.Item(ga, "Never in " + l, () => { var s = C.Strings("no"); s.Add(l.ToLowerInvariant()); C.SetStrings("no", s.Distinct()); Last = ""; _game = null; Set("on", On); }); }
            foreach (var n0 in no) { string n = n0; Menus.Item(ga, "Not in " + n + " (click: show it there again)", () => { C.SetStrings("no", C.Strings("no").Where(x => x != n)); Set("on", On); }, true); }
            Menus.Sep(mi);
            var lo = Menus.Sub(mi, "Look", t).DropDownItems; Styles(Menus.Sub(lo, "Style", t).DropDownItems); Looks(lo, t);
            string here = C.Str("corner", "tl"); var co = Menus.Sub(mi, "Position", t).DropDownItems; foreach (var x0 in new[] { new[] { "tl", "Top left" }, new[] { "tc", "Top middle" }, new[] { "tr", "Top right" }, new[] { "bl", "Bottom left" }, new[] { "bc", "Bottom middle" }, new[] { "br", "Bottom right" } }) { var x = x0; Menus.Item(co, x[1], () => Set("corner", x[0]), here == x[0]); }
            Menus.Sep(co); Menus.Item(co, "Anywhere: move it with the mouse…", MoveIt);
        }
        /// <summary>A right-click on the overlay while it is moved: the styles first.</summary>
        public void Quick(ToolStripItemCollection mi, Theme t) { Styles(mi); Menus.Sep(mi); Looks(mi, t); Menus.Sep(mi); Shows(mi, t); Names(mi, t); Menus.Sep(mi); Menus.Item(mi, "Done", Done); }

        void Tick(ToolStripItemCollection p, string text, string key, bool def) => Menus.Item(p, text, () => Set(key, !C.Bool(key, def)), C.Bool(key, def));
        void Styles(ToolStripItemCollection mi) { foreach (var x0 in OvLooks.All) { var x = x0; Menus.Item(mi, x[1], () => { C["plate"] = null; Set("design", x[0]); }, Design == x[0]); } }
        void Names(ToolStripItemCollection mi, Theme t) => Menus.Item(mi, "Names…", () => { using (var f = new OverlayNames(t, this)) f.ShowDialog(); });
        void Looks(ToolStripItemCollection mi, Theme t)
        {
            var cl = Menus.Sub(mi, "Colors", t).DropDownItems; foreach (var x0 in new[] { new[] { "classic", "The style's own" }, new[] { "heat", "By heat: green, yellow, red" }, new[] { "theme", "The widgets' theme" }, new[] { "white", "White" } }) { var x = x0; Menus.Item(cl, x[1], () => Set("colors", x[0]), C.Str("colors", "classic") == x[0]); }
            var si = Menus.Sub(mi, "Size", t).DropDownItems; foreach (var z0 in new[] { 0.8, 1.0, 1.25, 1.5, 2.0 }) { double z = z0; Menus.Item(si, Math.Round(z * 100) + "%", () => Set("size", z), Math.Abs(C.Num("size", 1) - z) < 0.01); }
            Menus.Item(mi, "Background", () => Set("plate", !Plate), Plate);
        }
        void Shows(ToolStripItemCollection mi, Theme t)
        {
            var li = Menus.Sub(mi, "What it shows", t).DropDownItems; Tick(li, "CPU", "cpu", true); Tick(li, "Graphics card", "gpu", true); Tick(li, "Graphics memory", "vram", false); Tick(li, "Memory", "ram", false); Tick(li, "FPS", "fps", true); Tick(li, "FPS: also the slowest 1 %", "low", false);
            Menus.Sep(li); Tick(li, "Temperature", "temp", true); Tick(li, "Load", "load", true); Tick(li, "Clock", "clock", true); Tick(li, "Watts", "watts", true);
        }

        public void Dispose()
        {
            _stop = true; _wake.Set(); _frames.Dispose();                   // Windows would go on noting frames for a program that is gone
            try { _window?.Close(); } catch { }
        }
    }

    public class OverlayNames : ThemedForm
    {
        public OverlayNames(Theme t, Overlay o) : base(t)
        {
            Text = "Names – In-game overlay"; ClientSize = new Size(420, 268); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            var root = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(22, 16, 22, 12), BackColor = BgSolid }; var boxes = new Dictionary<string, TextBox>();
            foreach (var x in new[] { new[] { "name_cpu", "CPU" }, new[] { "name_gpu", "Graphics card" }, new[] { "name_vram", "Graphics memory" }, new[] { "name_ram", "Memory" }, new[] { "name_game", "FPS" } })
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) }; var l = Lbl(x[1], true); l.AutoSize = false; l.Size = new Size(140, 24); l.TextAlign = ContentAlignment.MiddleLeft; l.Margin = new Padding(3, 3, 3, 3);
                var b = new TextBox { Text = o.C.Str(x[0], ""), Width = 210, MaxLength = 16, BorderStyle = BorderStyle.FixedSingle, BackColor = CardSolid, ForeColor = ForeColor, Font = new Font(Fonts.Ui, 10f), Margin = new Padding(3, 3, 3, 3), AccessibleName = x[1] }; boxes[x[0]] = b; row.Controls.Add(l); row.Controls.Add(b); root.Controls.Add(row);
            }
            var hint = Lbl("Empty: the usual name, like 9850X3D.", true); hint.Margin = new Padding(3, 6, 3, 4); root.Controls.Add(hint);
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 0) }; var ok = Btn("Save", true); var no = Btn("Cancel"); bar.Controls.AddRange(new Control[] { ok, no }); root.Controls.Add(bar); Controls.Add(root); AcceptButton = ok; CancelButton = no;
            ok.Click += (s, e) => { foreach (var b in boxes) o.C[b.Key] = b.Value.Text.Trim(); o.Set("on", o.On); if (!o.On) o.Show(8); Close(); }; no.Click += (s, e) => Close();
        }
    }
}
