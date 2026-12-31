// The streaming button: the invite link, the sealing (the same as the page's), the button, its place, its menus and the counting of messages.
using System; using System.Collections.Generic; using System.Drawing; using System.Linq; using System.Reflection; using System.Windows.Forms; using BatteryWidget;
static class ST {
  static int bad, n;
  static void Ok(bool ok, string what) { n++; if (!ok) { bad++; Console.WriteLine("FAIL " + what); } }
  static FieldInfo F(object o, string name) { for (var t = o.GetType(); t != null; t = t.BaseType) { var f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly); if (f != null) return f; } throw new Exception(name); }
  static Cfg Mk(Dictionary<string, object> def, params object[] kv) { var d = Cfg.DeepCopy(def); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return new Cfg(d, "/tmp/st-unused.json") { Persist = false }; }
  static ChatMsg M(string id, double at, bool mine = false) => new ChatMsg { Id = id, At = at, Name = "Anna", Text = "hello " + id, Mine = mine };
  [STAThread] static int Main() {
    Application.SetCompatibleTextRenderingDefault(false);
    var l = StreamLink.Parse(" https://example.com/streaming/index.html?x=1#r=abcdefghijklmnopqrstuvwx&k=a%2Bb%2F&n=Bo&a=share ");
    Ok(l != null && l.Base == "https://example.com/streaming/", "an old link: only the address is left: " + l?.Base);
    foreach (var good in new[] { "https://example.com/streaming", "https://example.com/streaming/", "example.com/streaming", " example.com/streaming/ ", "https://example.com/streaming/index.html" }) Ok(StreamLink.Parse(good)?.Base == "https://example.com/streaming/", "an address: " + good);
    Ok(StreamLink.Parse("example.com:8443/a/b")?.Base == "https://example.com:8443/a/b/", "with a port"); Ok(StreamLink.Parse("http://localhost:5055/streaming/") != null, "this PC, for tests");
    Ok(l.Page("Åsa & Bo", "dev1", "live") == "https://example.com/streaming/#n=%C3%85sa%20%26%20Bo&d=dev1&a=live", "what is opened " + l.Page("Åsa & Bo", "dev1", "live"));
    foreach (var b in new[] { null, "", "hej", "hej du/", "https://example.com/", "https://example.com", "example.com", "http://example.com/s/", "file:///c:/x/", "javascript:alert(1)/x", "ftp://example.com/s/" }) Ok(StreamLink.Parse(b) == null, "not an address: " + b);
    Ok(l.Room == "008d83362f7ce34131f774ed", "the same room as the page makes of it: " + l.Room);
    var v = l.Unseal("c", "bJzsxEJBICvi7YTcTUZ+eK9od1mjLO8jimFmFrljWFqNoGboHfwbylbyxzz88fIzW2KfvGFR/EN4Q47rZRIIaeaNCR65lr05HRNLWLZPnwVqaaixRSaGk0R23bEStfkVUgPNRQBg4cnfnr0OOYpSAw=="); Ok(v != null && Cfg.S(v, "name") == "Åsa" && Cfg.S(v, "text") == "Hej 🍿", "what the page has sealed can be read");
    string x = l.Seal("c", new Dictionary<string, object> { { "text", "åäö" } }); Ok(Cfg.S(l.Unseal("c", x), "text") == "åäö", "there and back"); Ok(l.Unseal("s", x) == null, "a message can't be used as something else");
    var raw = Convert.FromBase64String(x); for (int i = 0; i < raw.Length; i += 7) { var c = (byte[])raw.Clone(); c[i] ^= 1; Ok(l.Unseal("c", Convert.ToBase64String(c)) == null, "changed at " + i); }
    Ok(l.Unseal("c", "") == null && l.Unseal("c", "???") == null && l.Unseal("c", null) == null, "rubbish");
    // which of the chosen windows is in front, for the studio
    Ok(l.Studio("dev1") == "https://example.com/streaming/youtube.html#d=dev1", "the studio's address " + l.Studio("dev1"));
    { long last = 0; Func<long[], long, long, string> front = (open, f, root) => string.Join(",", WindowEyes.Pick(open.ToList(), new[] { f, root }, ref last));
      Ok(front(new long[] { 5, 7 }, 7, 7) == "7,5", "the one with the keyboard comes first"); Ok(front(new long[] { 5, 7 }, 99, 99) == "7,5", "something else is used: the last one stays"); Ok(front(new long[] { 5 }, 99, 99) == "5", "it was minimised: the other one");
      Ok(front(new long[0], 99, 99) == "", "both are minimised: nothing"); Ok(front(new long[] { 5, 7 }, 99, 99) == "5,7", "both are back: the one on top"); Ok(front(new long[] { 5, 7 }, 42, 7) == "7,5", "a dialog of a window counts as the window"); }
    // bars without the page's name: only the look, and only when there is one while you stream
    { const string C = "Chrome_WidgetWin_1"; const int top = 0x8, plain = 0x06080000, popup = unchecked((int)0x86000000);
      Ok(ShareBar.Like(C, new Size(520, 62), plain, top, 1) && ShareBar.Like(C, new Size(700, 48), plain, top | 0x80, 1) && ShareBar.Like(C, new Size(900, 120), plain, top, 2), "a bar"); Ok(!ShareBar.Like(C, new Size(520, 62), popup, top, 1), "not a menu"); Ok(!ShareBar.Like(C, new Size(520, 62), plain, 0, 1), "not when it isn't on top"); Ok(!ShareBar.Like(C, new Size(480, 270), plain, top, 1) && !ShareBar.Like(C, new Size(1920, 1040), plain, top, 1) && !ShareBar.Like(C, new Size(120, 20), plain, top, 1), "not picture-in-picture, a window, a tip"); Ok(!ShareBar.Like("Notepad", new Size(520, 62), plain, top, 1), "not another program");
      Func<string, bool, string> mine = (l0, live) => string.Concat(ShareBar.Mine(l0.ToList(), z => z == 'o', live)); Ok(mine("xox", true) == "o" && mine("x", true) == "x" && mine("x", false) == "" && mine("xx", true) == "", "ours, else the only one while you stream"); }
    // Chrome's bar "… is sharing a window": only that, and only for this page
    { Func<string, int, int, string, bool> bar = (t, w, h, c) => ShareBar.Is(c, t, new Size(w, h), "stream.example.com", 1); const string C1 = "Chrome_WidgetWin_1";
      Ok(bar("stream.example.com is sharing a window.", 480, 44, C1) && bar("stream.example.com is sharing your screen.", 520, 44, C1) && bar("https://stream.example.com is sharing a window and audio.", 560, 60, C1), "the bar");
      Ok(bar("stream.example.com delar ett fönster.", 480, 44, C1) && bar("stream.example.com:8443 is sharing a window.", 480, 44, C1) && ShareBar.Is(C1, "stream.example.com is sharing a window.", new Size(1100, 96), "stream.example.com", 2), "in Swedish, with a port, on a sharp screen");
      Ok(!bar("meet.google.com is sharing a window.", 480, 44, C1) && !bar("evil-stream.example.com is sharing a window.", 480, 44, C1) && !bar("stream.example.com.evil.org is sharing a window.", 480, 44, C1) && !bar("x.stream.example.com is sharing a window.", 480, 44, C1), "another site's bar stays");
      Ok(!bar("Live on YouTube - stream.example.com - Google Chrome", 1600, 900, C1) && !bar("stream.example.com", 1200, 700, C1) && !bar("stream.example.com is sharing a window.", 480, 44, "Notepad") && !bar("", 480, 44, C1) && !bar(null, 480, 44, C1), "no other window"); }
    // messages: a number, and none for what has been read or what I wrote
    WidgetWindow.Dpi = 1; var sv = new StreamView(Mk(StreamView.Defaults(), "popups", false, "seen", 100.0));
    sv.Arrived(M("old", 90)); Ok(sv.Unread == 0 && sv.Messages.Count == 1, "read before"); sv.Arrived(M("a", 110)); sv.Arrived(M("a", 110)); sv.Arrived(M("b", 111)); Ok(sv.Unread == 2 && sv.Messages.Count == 3, "two new, none twice: " + sv.Unread);
    sv.Arrived(M("mine", 112, true)); Ok(sv.Unread == 0 && sv.C.Num("seen", 0) == 112, "I answered, so I have read them"); for (int i = 0; i < 150; i++) sv.Arrived(M("m" + i, 200 + i)); Ok(sv.Messages.Count == 100 && sv.Unread == 150, "a hundred are kept"); sv.Seen(); Ok(sv.Unread == 0, "read"); sv.Dispose();
    // every look: the theme's color, red while streaming, a dot for new messages; next to the bin and never on top of anything
    var rnd = new Random(3); WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 1032, 1920, 48) };
    foreach (var look in BatteryView.Looks) for (int k = 0; k < 12; k++) {
      Func<object> off = () => rnd.Next(2) == 0 ? (object)null : (double)(300 + rnd.Next(900));
      var cfg = Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_look", look[0], "theme", "Gold", "tb_offset", k == 0 ? null : off());
      var s = new Suite(cfg, true) { Battery = new BatteryView(cfg, null) { SimLight = false }, Bin = new BinView(Mk(BinView.Defaults(), "theme", "Gold", "tb_offset", k == 0 ? null : off())) { SimLight = false }, Stream = new StreamView(Mk(StreamView.Defaults(), "theme", "Gold", "show_labels", k % 3 == 1)) { SimLight = false } };
      foreach (var w in s.Widgets) w.Suite = s; s.Battery.OnReadings(Demo.Readings()); s.Bin.Show(Demo.Bin); s.Bin.Relayout(); s.Stream.Relayout();
      double at = s.TaskbarSlot(s.Stream, WinUtil.SimTaskbar).Value; int len = s.Stream.LayoutSize.Width;
      foreach (var w in new WidgetWindow[] { s.Battery, s.Bin }) { double o = w.C.NumOrNull("tb_offset") ?? s.TaskbarSlot(w, WinUtil.SimTaskbar).Value; bool own = w.C.NumOrNull("tb_offset") == null || true; Ok(at + len <= o || at >= o + w.LayoutSize.Width, look[0] + ": not on top of " + w.GetType().Name + ": " + at + "+" + len + ", " + o + "+" + w.LayoutSize.Width); }
      if (k == 0) {
        Func<int[]> col = () => { using (var b = s.Stream.RenderToBitmap()) { int gold = 0, red = 0, white = 0; for (int y = 0; y < b.Height; y++) for (int q = 16; q < b.Width; q++) { var p = b.GetPixel(q, y); if (p.R > 200 && p.G > 200 && p.B > 190) white++; else if (p.R > p.G + 60 && Math.Abs(p.G - p.B) < 25) red++; else if (p.R > p.B + 60 && p.G > p.B + 40) gold++; } return new[] { gold, red, white }; } };
        var idle = col(); var live = F(s.Stream, "<Live>k__BackingField"); live.SetValue(s.Stream, true); var on = col(); F(s.Stream, "<Unread>k__BackingField").SetValue(s.Stream, 3); var dot = col();
        Ok(idle[0] > 20 && idle[1] == 0 && idle[2] == 0, look[0] + ": gold when idle " + string.Join(" ", idle)); Ok(on[1] > 8 && on[0] == 0, look[0] + ": red when streaming " + string.Join(" ", on)); Ok(dot[2] > 10, look[0] + ": a dot when somebody wrote " + string.Join(" ", dot)); }
      foreach (var w in s.Widgets.ToList()) w.Dispose(); }
    // menus
    { var cfg = Mk(BatteryView.Defaults(), "mode", "taskbar"); var s = new Suite(cfg, true) { Battery = new BatteryView(cfg, null) { SimLight = false }, Stream = new StreamView(Mk(StreamView.Defaults())) { SimLight = false } }; foreach (var w in s.Widgets) w.Suite = s; s.Battery.OnReadings(Demo.Readings());
      Func<bool, List<string>> menu = c => { var m = s.Stream.NewMenu(); s.Stream.FillMenu(m, c); return m.Items.OfType<ToolStripMenuItem>().Select(i => i.Text + (i.Enabled ? "" : " -")).ToList(); };
      Ok(string.Join("|", menu(true)) == "Set up streaming…|Menu", "before it is set up: " + string.Join("|", menu(true)));
      F(s.Stream, "_link").SetValue(s.Stream, l); Ok(string.Join("|", menu(true)) == "Start stream|Menu", "a right-click: " + string.Join("|", menu(true)));
      Func<List<string>> more = () => { var m = s.Stream.NewMenu(); s.Stream.FillMenu(m, true); return ((ToolStripMenuItem)m.Items[1]).DropDownItems.OfType<ToolStripMenuItem>().Select(i => i.Text + (i.Enabled ? "" : " -")).ToList(); };
      Ok(string.Join("|", more()).StartsWith("Nobody else is here -|Open the page|Stream to YouTube|Write a message…|Copy the address|Pop up when somebody writes|") && more().Contains("Remove the browser's sharing bar") && more().Contains("Address, name and browser…") && more().Contains("Hide this button") && more().Contains("Look"), "the menu has the rest: " + string.Join("|", more()));
      F(s.Stream, "<Live>k__BackingField").SetValue(s.Stream, true); Ok(string.Join("|", menu(true)) == "Stop stream|Menu", "while you stream: " + string.Join("|", menu(true))); Ok(menu(false).Contains("Stop stream") && menu(false).Contains("Open the page"), "in the tray too"); F(s.Stream, "_stopping").SetValue(s.Stream, true); Ok(menu(true)[0] == "Stopping… -", "not twice"); F(s.Stream, "_stopping").SetValue(s.Stream, false);
      Ok(menu(false).Contains("Look") && menu(false).Contains("Position") && menu(false).Contains("Lock position"), "the tray menu has the rest"); { var q = s.Stream.NewMenu(); s.Stream.FillMenu(q, true); var sub = q.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Menu").DropDownItems.OfType<ToolStripMenuItem>().ToList(); Ok(new[] { "Show as", "Theme", "Look", "Position", "Lock position", "Widgets", "Quit" }.All(want => sub.Any(i => i.Text == want)), "Menu: " + string.Join("|", sub.Select(i => i.Text))); sub.First(i => i.Text == "Lock position").PerformClick(); Ok(s.Stream.C.Bool("locked"), "locked from its menu"); }
      var tray = new ContextMenuStrip(); s.FillTray(tray); Ok(tray.Items.OfType<ToolStripMenuItem>().Count(i => i.Text == "Streaming") == 2, "the tray menu has its switch and its menu"); s.Stream.Dispose(); s.Battery.Dispose(); }
    Console.WriteLine((bad == 0 ? "PASS " : "FAILED " + bad + " of ") + n + " checks"); return bad == 0 ? 0 : 1;
  } }
