// ShareBar.cs – while a page shares a window, Chrome keeps a bar on top of everything: "example.com is sharing a window.
// Stop sharing | Hide". It has no setting for it. This presses its Hide, only for your own streaming page.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace BatteryWidget
{
    /// <summary>Used on the window thread. It listens for windows that appear, so nothing runs while nothing happens.</summary>
    public sealed class ShareBar : IDisposable
    {
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        const uint Shown = 0x8002; const int Minimize = 7;                 // 7: minimised, and what you use keeps the keyboard
        static readonly string[] Browsers = { "chrome", "msedge", "brave", "vivaldi", "opera", "chromium" };

        readonly string _host; IntPtr _hook; readonly Native.WinEventProc _proc; readonly Timer _later = new Timer { Interval = 400 }; readonly System.Collections.Generic.List<IntPtr> _again = new System.Collections.Generic.List<IntPtr>();
        /// <summary>address: your streaming page.</summary>
        public ShareBar(string address)
        {
            Uri u; _host = Uri.TryCreate(address, UriKind.Absolute, out u) ? u.Host : ""; _proc = OnEvent;
            _later.Tick += (s, e) => { _later.Stop(); var l = _again.Distinct().ToList(); _again.Clear(); foreach (var h in l) Look(h); };
            if (_host == "" || !Native.OnWindows) return;
            _hook = Native.SetWinEventHook(Shown, Shown, IntPtr.Zero, _proc, 0, 0, 2);      // 2: not this program's own
            DeskNative.EnumWindows((h, l) => { if (Native.IsWindowVisible(h)) Look(h); return true; }, IntPtr.Zero);      // one that is there already
        }
        void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || child != 0 || !ClassOf(h).StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return;
            if (!Look(h)) { _again.Add(h); _later.Start(); }               // its text can come a moment after the window
        }
        static string ClassOf(IntPtr h) { var b = new StringBuilder(64); Native.GetClassName(h, b, b.Capacity); return b.ToString(); }

        bool Look(IntPtr h)
        {
            try
            {
                string cls = ClassOf(h); if (!cls.StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return false;
                var t = new StringBuilder(300); PinNative.GetWindowText(h, t, t.Capacity); RECT r; if (!Native.GetWindowRect(h, out r)) return false;
                if (!Is(cls, t.ToString(), new Size(r.Right - r.Left, r.Bottom - r.Top), _host, WidgetWindow.Dpi)) return false;
                uint pid; Native.GetWindowThreadProcessId(h, out pid); string exe; using (var p = Process.GetProcessById((int)pid)) exe = p.ProcessName;
                if (!Browsers.Contains(exe.ToLowerInvariant())) return false;
                ShowWindowAsync(h, Minimize); return true;
            }
            catch (Exception ex) { Program.Log(ex); return false; }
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
        public void Dispose() { if (_hook != IntPtr.Zero) { Native.UnhookWinEvent(_hook); _hook = IntPtr.Zero; } _later.Dispose(); }
    }
}
