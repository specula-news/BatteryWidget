// ShareBar.cs – while a page shares the screen, Chrome keeps a bar at the bottom on top of everything, in the stream too: "example.com is
// sharing your screen. Stop sharing | Hide". It has no setting for it. This takes it away, only for your own streaming page.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace BatteryWidget
{
    /// <summary>Used on the window thread. It listens for windows that appear; while you stream it also looks once a second (Sweep).</summary>
    public sealed class ShareBar : IDisposable
    {
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        const uint Shown = 0x8002; const int Hide = 0, Minimize = 7;       // 7: minimised, and what you use keeps the keyboard
        static readonly string[] Browsers = { "chrome", "msedge", "brave", "vivaldi", "opera", "chromium" };

        readonly string _host; IntPtr _hook; readonly Native.WinEventProc _proc; readonly Timer _later = new Timer { Interval = 250 }; int _looks;
        /// <summary>The bars that were taken away, and how often: a bar that doesn't go is moved out of sight.</summary>
        readonly Dictionary<IntPtr, int> _gone = new Dictionary<IntPtr, int>();
        /// <summary>address: your streaming page.</summary>
        public ShareBar(string address)
        {
            Uri u; _host = Uri.TryCreate(address, UriKind.Absolute, out u) ? u.Host : ""; _proc = OnEvent;
            _later.Tick += (s, e) => { if (++_looks > 16) _later.Stop(); Sweep(false); };
            if (_host == "" || !Native.OnWindows) return;
            _hook = Native.SetWinEventHook(Shown, Shown, IntPtr.Zero, _proc, 0, 0, 2);      // 2: not this program's own
            Sweep(false);                                                  // one that is there already
        }
        void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || child != 0 || !ClassOf(h).StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return;
            var b = Look(h); if (b != null && b.Ours) Away(h);
            if (Styled(GetWindowLong(h, -16), GetWindowLong(h, -20))) { _looks = 0; _later.Start(); }      // its text and its place can come a moment after the window
        }
        static string ClassOf(IntPtr h) { var b = new StringBuilder(64); Native.GetClassName(h, b, b.Capacity); return b.ToString(); }

        class Bar { public IntPtr H; public bool Ours; }
        /// <summary>null: not a bar. Ours: it names your page's server.</summary>
        Bar Look(IntPtr h)
        {
            try
            {
                string cls = ClassOf(h); if (!cls.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return null;
                var t = new StringBuilder(300); PinNative.GetWindowText(h, t, t.Capacity); RECT r; if (!Native.GetWindowRect(h, out r)) return null; var size = new Size(r.Right - r.Left, r.Bottom - r.Top);
                bool ours = Is(cls, t.ToString(), size, _host, WidgetWindow.Dpi); if (!ours && !Like(cls, size, GetWindowLong(h, -16), GetWindowLong(h, -20), WidgetWindow.Dpi)) return null;
                uint pid; Native.GetWindowThreadProcessId(h, out pid); string exe; using (var p = Process.GetProcessById((int)pid)) exe = p.ProcessName;
                return Browsers.Contains(exe.ToLowerInvariant()) ? new Bar { H = h, Ours = ours } : null;
            }
            catch (Exception ex) { Program.Log(ex); return null; }
        }

        /// <summary>Looks at all windows. live: you are streaming right now, so there is a bar for it. When there is only one, that is it, whatever it says.</summary>
        public void Sweep(bool live)
        {
            if (_host == "" || !Native.OnWindows) return; foreach (var h in _gone.Keys.Where(h => !IsWindow(h)).ToList()) _gone.Remove(h);
            var bars = new List<Bar>(); DeskNative.EnumWindows((h, l) => { if (Native.IsWindowVisible(h) && !PinNative.IsIconic(h)) { var b = Look(h); if (b != null) bars.Add(b); } return true; }, IntPtr.Zero);
            foreach (var b in Mine(bars, x => x.Ours, live && _gone.Count == 0)) Away(b.H);
        }
        /// <summary>Those that name the page; if none does while you stream, the only one there is.</summary>
        public static List<T> Mine<T>(List<T> bars, Func<T, bool> ours, bool live) { var l = bars.Where(ours).ToList(); return l.Count == 0 && live && bars.Count == 1 ? bars : l; }

        void Away(IntPtr h)
        {
            int n; _gone.TryGetValue(h, out n); _gone[h] = ++n;
            if (n <= 3 || n % 5 == 0) ShowWindowAsync(h, Hide);
            else Native.SetWindowPos(h, IntPtr.Zero, -32000, -32000, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | 0x4 | 0x4000);      // no change of order; and it doesn't wait for the browser
        }

        /// <summary>The bar's own "Stop sharing": the browser ends the sharing when its bar is closed.</summary>
        public bool StopSharing()
        {
            Sweep(true); var l = _gone.Keys.Where(IsWindow).ToList(); if (l.Count != 1) return false;      // two: the studio shares something as well, and nobody knows which is which
            PostMessage(l[0], 0x10, IntPtr.Zero, IntPtr.Zero); return true;
        }

        /// <summary>The bar and nothing else: low and wide, and its text names your page's server. A browser window is far higher, and
        /// another site's bar has another name in it.</summary>
        public static bool Is(string cls, string title, Size size, string host, float dpi)
        {
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(title) || cls == null || !cls.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return false;
            int at = title.IndexOf(host, StringComparison.OrdinalIgnoreCase); if (at < 0) return false;
            Func<int, bool> part = i => i >= 0 && i < title.Length && (char.IsLetterOrDigit(title[i]) || title[i] == '-' || (title[i] == '.' && i + 1 < title.Length && char.IsLetterOrDigit(title[i + 1])));
            if (part(at - 1) || (at > 1 && title[at - 1] == '.') || part(at + host.Length)) return false;      // not "evil-example.com" and not "example.com.evil.org"
            float k = Math.Max(1f, dpi); return size.Height > 0 && size.Height <= 130 * Math.Max(k, 2f) && size.Width >= size.Height * 2;
        }
        /// <summary>Looks like such a bar, whatever its text: always on top, no menu or tip (those are pop-up windows), very low and very wide.</summary>
        public static bool Like(string cls, Size size, int style, int ex, float dpi)
        {
            if (cls == null || !cls.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal) || !Styled(style, ex)) return false;
            float k = Math.Max(1f, dpi); return size.Height >= 28 && size.Height <= 100 * Math.Max(k, 1.5f) && size.Width >= size.Height * 4 && size.Width >= 260;
        }
        static bool Styled(int style, int ex) => (ex & 0x8) != 0 && (style & unchecked((int)0xC0000000)) == 0;
        /// <summary>The bars that are still there come back, minimised.</summary>
        public void Dispose()
        {
            if (_hook != IntPtr.Zero) { Native.UnhookWinEvent(_hook); _hook = IntPtr.Zero; } _later.Dispose();
            if (Native.OnWindows) foreach (var h in _gone.Keys.Where(IsWindow)) ShowWindowAsync(h, Minimize); _gone.Clear();
        }
    }
}
