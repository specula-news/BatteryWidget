// The taskbar looks and the recycle bin: every look on every kind of taskbar, and the bin's texts and rules.
using System; using System.Collections.Generic; using System.Drawing; using System.Linq; using System.Reflection; using System.Windows.Forms; using BatteryWidget;
static class L {
  static int bad, n;
  static void Ok(bool ok, string what) { n++; if (!ok) { bad++; Console.WriteLine("FAIL " + what); } }
  static T Get<T>(object o, string name) { for (var t = o.GetType(); t != null; t = t.BaseType) { var f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); if (f != null) return (T)f.GetValue(o); } throw new Exception(name); }
  static Cfg Mk(Dictionary<string, object> def, params object[] kv) { var d = Cfg.DeepCopy(def); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return new Cfg(d, "/tmp/looks-unused.json") { Persist = false }; }
  [STAThread] static int Main() {
    Application.SetCompatibleTextRenderingDefault(false);
    string[] kinds = { "mouse", "keyboard", "headset", "controller", "other" };
    var rnd = new Random(4); int drawn = 0;
    foreach (float dpi in new[] { 1f, 1.25f, 1.5f, 2f }) foreach (int thick in new[] { 30, 40, 48, 60, 96 }) foreach (double scale in new[] { 0.8, 1, 1.5 }) foreach (var look in BatteryView.Looks) foreach (int count in new[] { 1, 2, 3, 4, 7 }) {
      WidgetWindow.Dpi = dpi; int T = (int)(thick * dpi);
      WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 2000 - T, 3000, T) };
      var w = new BatteryView(Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_look", look[0], "scale", scale, "theme", rnd.Next(2) == 0 ? "Gold" : "Dark", "locked", rnd.Next(3) == 0), null) { SimLight = rnd.Next(2) == 0 };
      w.OnReadings(Enumerable.Range(0, count).Select(i => new Reading("k" + i, "Device number " + i, kinds[(i + count) % 5], rnd.Next(6) == 0 ? (int?)null : rnd.Next(4) == 0 ? 100 : rnd.Next(101), rnd.Next(3) == 0, rnd.Next(4) != 0)).ToList());
      string id = look[0] + " dpi " + dpi + " bar " + thick + " size " + scale + " devices " + count;
      var cells = Get<List<Cell>>(w, "Cells"); var moon = Get<RectangleF?>(w, "MoonRect"); var grip = Get<RectangleF?>(w, "GripRect");
      var all = cells.Select(c => c.R).ToList(); if (moon.HasValue) all.Add(moon.Value); if (grip.HasValue) all.Add(grip.Value);
      Ok(cells.Count == count, id + ": a part for every device");
      Ok(w.LayoutSize.Height == T, id + ": as tall as the taskbar");
      Ok(all.All(r => r.X >= 0 && r.Y >= -0.5f && r.Right <= w.LayoutSize.Width + 0.5f && r.Bottom <= T + 0.5f), id + ": inside the widget");
      for (int i = 0; i < all.Count; i++) for (int j = i + 1; j < all.Count; j++) { var x = RectangleF.Intersect(all[i], all[j]); Ok(x.Width < 0.6f || x.Height < 0.6f, id + ": nothing on top of something else"); }
      using (var b = w.RenderToBitmap()) { drawn++; if (drawn % 37 == 0 && look[0] != "rings") {          // nothing is cut off at the top or the bottom
        var bg = b.GetPixel(b.Width - 1, 0); int hit = 0; for (int x = (int)(grip?.Right ?? 0) + 1; x < b.Width; x++) if (b.GetPixel(x, 0).ToArgb() != bg.ToArgb() || b.GetPixel(x, T - 1).ToArgb() != bg.ToArgb()) hit++; Ok(hit == 0, id + ": not cut off"); } }
      w.Dispose();
    }
    // the menu of every look opens, and vertical taskbars and unknown looks fall back to the rings
    WidgetWindow.Dpi = 1;
    foreach (var bar in new[] { new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 1032, 1920, 48) }, new TaskbarInfo { Edge = "left", Rect = new Rectangle(0, 0, 62, 1080) } }) foreach (string look in BatteryView.Looks.Select(x => x[0]).Concat(new[] { "nonsense" })) {
      WinUtil.SimTaskbar = bar;
      var w = new BatteryView(Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_look", look), null) { SimLight = false }; w.OnReadings(Demo.Readings());
      Ok(Get<string>(w, "_look") == (bar.Edge == "left" || look == "nonsense" ? "rings" : look), look + " on a " + bar.Edge + " taskbar");
      using (w.RenderToBitmap()) { } var m = w.NewMenu(); w.FillMenu(m, false);
      var li = m.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Look").DropDownItems.OfType<ToolStripMenuItem>().ToList();
      Ok(BatteryView.Looks.All(x => li.Any(i => i.Text == x[1])), "all looks are in the menu"); Ok(li.Any(i => i.Text.StartsWith("Screen button")), "the screen button is in the menu"); m.Dispose();
      var none = new BatteryView(Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_look", look), null) { SimLight = false }; none.OnReadings(new List<Reading>()); using (none.RenderToBitmap()) { }
      Ok(Get<List<Cell>>(none, "Cells").Single().Kind == "__scan__", look + ": without devices it offers to find some");
      foreach (bool labels in new[] { false, true }) {
        var b = new BinView(Mk(BinView.Defaults(), "show_labels", labels)) { SimLight = false }; b.Show(Demo.Bin); using (b.RenderToBitmap()) { }
        var c = Get<List<Cell>>(b, "Cells").Single(); Ok(c.R.Right <= b.LayoutSize.Width && c.R.Bottom <= b.LayoutSize.Height && c.Tip.Contains("12 items, 356 MB"), "bin on a " + bar.Edge + " taskbar");
        var bm = b.NewMenu(); b.FillMenu(bm, false); Func<string, ToolStripMenuItem> item = t => bm.Items.OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith(t));
        Ok(item("Empty Recycle Bin").Enabled && item("Open Recycle Bin").Enabled && item("Ask before").Checked, "the bin's menu when it's full");
        b.Show(new BinState { Known = true }); var em = b.NewMenu(); b.FillMenu(em, false); Ok(!em.Items.OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith("Empty")).Enabled, "an empty bin can't be emptied");
      } }
    WinUtil.SimTaskbar = null;
    var desk = new BinView(Mk(BinView.Defaults(), "mode", "desktop")); desk.Show(Demo.Bin); using (var b = desk.RenderToBitmap()) b.Save("/tmp/bin_desktop.png");
    // the bin takes a free spot, wherever the others are; and the part under the mouse gets its pad
    WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 1032, 1920, 48) };
    for (int k = 0; k < 400; k++) {
      Func<object> off = () => rnd.Next(2) == 0 ? (object)null : (double)(300 + rnd.Next(900));
      var cfg = Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_offset", off(), "tb_look", BatteryView.Looks[k % 9][0]);
      var suite = new Suite(cfg, true) { Battery = new BatteryView(cfg, null) { SimLight = false }, Weather = rnd.Next(2) == 0 ? null : new WeatherView(Mk(WeatherView.Defaults(), "mode", "taskbar", "tb_offset", off())) { SimLight = false }, Bin = new BinView(Mk(BinView.Defaults())) { SimLight = false } };
      foreach (var x in suite.Widgets) x.Suite = suite;
      suite.Battery.OnReadings(Demo.Readings()); suite.Weather?.Arrived(Demo.WeatherJson(), new Place { Name = "Stockholm" }, null); suite.Bin.Show(Demo.Bin);
      double at = suite.TaskbarSlot(suite.Bin, WinUtil.SimTaskbar).Value; int len = suite.Bin.LayoutSize.Width; Ok(at >= 300, "the bin is left of the clock");
      foreach (var x in suite.Widgets.Where(x => x != suite.Bin)) { double o = x.C.NumOrNull("tb_offset") ?? suite.TaskbarSlot(x, WinUtil.SimTaskbar).Value; Ok(at + len <= o || at >= o + x.LayoutSize.Width, "the bin is not on top of " + x.GetType().Name + ": " + at + "+" + len + " and " + o + "+" + x.LayoutSize.Width); }
      if (k < 9) {
        var move = typeof(WidgetWindow).GetMethod("OnMouseMove", BindingFlags.Instance | BindingFlags.NonPublic); var leave = typeof(WidgetWindow).GetMethod("OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic);
        foreach (WidgetWindow x in new WidgetWindow[] { suite.Battery, suite.Bin }) { var c = Get<List<Cell>>(x, "Cells")[0]; move.Invoke(x, new object[] { new MouseEventArgs(MouseButtons.None, 0, (int)(c.R.X + 4), (int)(c.R.Y + c.R.Height / 2), 0) });
          Ok(Get<string>(x, "HoverKey") == c.Key, "the pad under the mouse"); var before = x.RenderToBitmap(); leave.Invoke(x, new object[] { EventArgs.Empty }); var after = x.RenderToBitmap(); Ok(Get<string>(x, "HoverKey") == null, "the pad goes away");
          int diff = 0; for (int px = 0; px < before.Width; px++) if (before.GetPixel(px, (int)(c.R.Y + 5 + 0)).ToArgb() != after.GetPixel(px, (int)(c.R.Y + 5)).ToArgb()) diff++; Ok(diff > c.R.Width * 0.5, "the pad is as wide as the part: " + diff + " of " + c.R.Width); }
        var tray = new ContextMenuStrip(); suite.FillTray(tray); Ok(tray.Items.OfType<ToolStripMenuItem>().Count(i => i.Text == "Recycle bin") == 2, "the tray menu has the bin's switch and its menu"); }
      foreach (var x in suite.Widgets.ToList()) x.Dispose();
    }
    WinUtil.SimTaskbar = null;
    // icons
    foreach (var d in Draw.DeviceIcons.Select(x => new { K = x[0], V = int.Parse(x[1]) }).Concat(Enumerable.Range(0, Draw.ScreenIcons.Length).Select(i => new { K = "screen", V = i }))) using (var b = new Bitmap(40, 40)) {
      Func<float, int> painted = lv => { using (var g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); Draw.Solid(g, d.K, new RectangleF(4, 4, 32, 32), Color.White, d.V, lv); } int c = 0; for (int y = 0; y < 40; y++) for (int x = 0; x < 40; x++) if (b.GetPixel(x, y).A > 100) c++; return c; };
      int full = painted(1), half = painted(0.5f), none = painted(0); Ok(full > 120 && half > full * 0.2 && half < full * 0.85 && none == 0, "solid " + d.K + d.V + " fills up: " + none + " " + half + " " + full); }
    // the bin next to the battery widget: as big as the screen button's icon, all of it can be clicked, and nothing shows between its lines
    WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 1032, 1920, 48) };
    foreach (bool light in new[] { false, true }) foreach (var look in BatteryView.Looks) for (int v = -1; v <= BinIcons.Names.Length + 7; v++) foreach (bool full in new[] { false, true }) {
      var cfg = Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_look", look[0]);
      var suite = new Suite(cfg, true) { Battery = new BatteryView(cfg, null) { SimLight = light }, Bin = new BinView(Mk(BinView.Defaults(), "icon", v, "style", "icon")) { SimLight = light } };
      foreach (var x in suite.Widgets) x.Suite = suite;
      suite.Battery.OnReadings(Demo.Readings()); suite.Bin.Show(new BinState { Known = true, Items = full ? 3 : 0 }); suite.Bin.Relayout();
      if (look[0] == "fill") continue; string id = look[0] + ", bin " + v + (full ? " full" : " empty") + (light ? " light" : ""); var ic = Rectangle.Round(Get<RectangleF>(suite.Bin, "_icon"));
      Ok(Math.Abs(ic.Width - suite.Battery.TaskbarIconPx) <= 0.51f, id + ": as big as the others: " + ic.Width + " and " + suite.Battery.TaskbarIconPx);
      Func<WidgetWindow, Rectangle, int[]> look2 = (w, r) => { using (var b = w.RenderToBitmap()) { var key = Get<Color>(w, "Key"); int holes = 0, faint = 0, ink = 0; for (int y = r.Top; y < r.Bottom; y++) for (int x = r.Left; x < r.Right; x++) { var p = b.GetPixel(x, y); int d = Math.Max(Math.Abs(p.R - key.R), Math.Max(Math.Abs(p.G - key.G), Math.Abs(p.B - key.B))); if (p.ToArgb() == Color.FromArgb(255, key).ToArgb()) holes++; else if (d <= 2) faint++; else if (d > 100) ink++; } return new[] { holes, faint, ink }; } };
      var c1 = look2(suite.Bin, ic); Ok(c1[0] == 0, id + ": can be clicked everywhere: " + string.Join(" ", c1)); Ok(c1[2] > ic.Width * 2, id + ": it shows: " + string.Join(" ", c1)); Ok(c1[1] > ic.Width * 2, id + ": nothing between the lines: " + string.Join(" ", c1));
      if (v == 0) { var m = Get<RectangleF?>(suite.Battery, "MoonRect").Value; float px = suite.Battery.TaskbarIconPx; var c2 = look2(suite.Battery, Rectangle.Round(new RectangleF(m.X + (m.Width - px) / 2, m.Y + (m.Height - px) / 2, px, px))); Ok(c2[0] == 0, id + ": the screen button can be clicked everywhere: " + string.Join(" ", c2)); }
      if (v == 0 && !light) {                                              // a right-click: Empty and Open, nothing else
        var rm = suite.Bin.NewMenu(); suite.Bin.FillMenu(rm, true); Ok(string.Join(",", rm.Items.Cast<ToolStripItem>().Select(i => i.Text)) == "Empty,Open", "right-click on the bin"); Ok(rm.Items[0].Enabled == full && rm.Items[1].Enabled, "Empty only when there is something");
        var tm = suite.Bin.NewMenu(); suite.Bin.FillMenu(tm, false); var icons = tm.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Icon").DropDownItems; Ok(icons.Count == BinIcons.Names.Length + 3 && icons.OfType<ToolStripMenuItem>().Count(i => i.Text.EndsWith("✓")) == 1, "the icons in the tray menu");
        icons.OfType<ToolStripMenuItem>().First(i => i.Text == "Basket").PerformClick(); Ok(suite.Bin.C.Int("icon", 0) == 3, "choosing an icon"); int wide = suite.Bin.LayoutSize.Width; icons.OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith("Like the devices")).PerformClick(); Ok(suite.Bin.C.Str("style") == "device" && suite.Bin.LayoutSize.Width != wide, "like the devices: " + wide + " " + suite.Bin.LayoutSize.Width); 
        var bm = suite.Battery.NewMenu(); suite.Battery.FillMenu(bm, true); var th = bm.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Theme").DropDownItems.OfType<ToolStripMenuItem>().ToList();
        Ok(th.First(i => i.Text == "Icons").DropDownItems.OfType<ToolStripMenuItem>().Any(i => i.Text == "Recycle bin") && th.First(i => i.Text == "Icon colors").DropDownItems.OfType<ToolStripMenuItem>().Any(i => i.Text == "Recycle bin…"), "the bin is with the other icons"); }
      foreach (var x in suite.Widgets.ToList()) x.Dispose();
    }
    WinUtil.SimTaskbar = null;
    // the bin as one more device: every look, taskbar and size
    int parts = 0;
    foreach (float dpi in new[] { 1f, 1.25f, 1.5f, 2f }) foreach (int thick in new[] { 30, 40, 48, 60, 96 }) foreach (double bs in new[] { 0.8, 1, 1.5 }) foreach (double scale in new[] { 0.8, 1, 1.5 }) foreach (var look in BatteryView.Looks) {
      WidgetWindow.Dpi = dpi; int T = (int)(thick * dpi); WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 2000 - T, 3000, T) };
      var cfg = Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_look", look[0], "scale", bs);
      var suite = new Suite(cfg, true) { Battery = new BatteryView(cfg, null) { SimLight = false }, Bin = new BinView(Mk(BinView.Defaults(), "scale", scale, "icon", rnd.Next(6))) { SimLight = false } }; foreach (var x in suite.Widgets) x.Suite = suite;
      suite.Battery.OnReadings(Demo.Readings()); long items = new long[] { 0, 7, 999, 54321, 2000000 }[rnd.Next(5)]; suite.Bin.Show(new BinState { Known = true, Items = items }); suite.Bin.Relayout();
      string id = "bin like " + look[0] + " dpi " + dpi + " bar " + thick + " sizes " + bs + " " + scale + " items " + items; var c = Get<List<Cell>>(suite.Bin, "Cells").Single();
      Ok(c.R.Right <= suite.Bin.LayoutSize.Width && suite.Bin.LayoutSize.Height == T && c.R.Width > 7 * dpi, id + ": inside");
      using (var b = suite.Bin.RenderToBitmap()) { var key = Color.FromArgb(255, Get<Color>(suite.Bin, "Key")).ToArgb(); int cut = 0, ink = 0; for (int x = 0; x < b.Width; x++) { if (b.GetPixel(x, 0).ToArgb() != key || b.GetPixel(x, T - 1).ToArgb() != key) cut++; if (x >= c.R.X && Math.Abs(b.GetPixel(x, T / 2).R - 32) > 20) ink++; } for (int y = 0; y < T; y++) if (b.GetPixel(b.Width - 1, y).ToArgb() != key) cut++; Ok(cut == 0, id + ": not cut off: " + cut); parts++; }
      foreach (var x in suite.Widgets.ToList()) x.Dispose(); }
    WidgetWindow.Dpi = 1; WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 1032, 1920, 48) };
    foreach (var look in BatteryView.Looks) {                              // the look changes, the bin goes with it; gold when full, like the batteries; never the red of a low battery
      var cfg = Mk(BatteryView.Defaults(), "mode", "taskbar", "tb_look", "rings", "theme", "Gold"); var suite = new Suite(cfg, true) { Battery = new BatteryView(cfg, null) { SimLight = false }, Bin = new BinView(Mk(BinView.Defaults(), "theme", "Gold")) { SimLight = false } }; foreach (var x in suite.Widgets) x.Suite = suite;
      suite.Battery.OnReadings(Demo.Readings().Take(1).ToList()); var m = suite.Battery.NewMenu(); suite.Battery.FillMenu(m, true); m.Items.OfType<ToolStripMenuItem>().First(i => i.Text == "Look").DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == look[1]).PerformClick();
      Func<int[]> colors = () => { using (var b = suite.Bin.RenderToBitmap()) { int gold = 0, red = 0; for (int y = 0; y < 48; y++) for (int x = 0; x < b.Width; x++) { var p = b.GetPixel(x, y); if (p.R > p.B + 35 && p.G > p.B + 15) gold++; else if (p.R > p.G + 60) red++; } return new[] { gold, red, b.Width }; } };
      suite.Bin.Show(new BinState { Known = true }); var e = colors(); suite.Bin.Show(new BinState { Known = true, Items = 12 }); var f = colors(); Ok(e[0] == 0 && e[1] == 0 && f[0] > 25 && f[1] == 0, look[0] + ": colors empty " + string.Join(" ", e) + ", full " + string.Join(" ", f));
      Ok(Get<List<Cell>>(suite.Bin, "Cells").Single().R.Width == Get<RectangleF>(suite.Bin, "_part").Width, look[0] + ": the bin follows the look");
      foreach (var x in suite.Widgets.ToList()) x.Dispose(); }
    WinUtil.SimTaskbar = null;
    // texts and rules
    Func<long, long, string> txt = (i, b) => { var s = new BinState { Known = true, Items = i, Bytes = b }; return s.Count + "|" + s.Size; };
    Ok(txt(0, 0) == "Empty|0 bytes", "empty"); Ok(txt(1, 1536) == "1 item|1.5 KB", txt(1, 1536)); Ok(txt(12345, 5L << 30) == "12,345 items|5 GB", txt(12345, 5L << 30)); Ok(txt(2, 1234567890123) == "2 items|1.12 TB", txt(2, 1234567890123)); Ok(new BinState().Count == "…", "not known yet");
    System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("sv-SE"); Ok(txt(12345, 1536) == "12,345 items|1.5 KB", "the same on a Swedish computer: " + txt(12345, 1536));
    var ok = RecycleBin.Allowed(new[] { "/home/a.txt", "/", "", null, "relative.txt", "/home/folder/" }); Ok(string.Join(",", ok) == "/home/a.txt,/home/folder/", "never a whole drive: " + string.Join(",", ok));
    Console.WriteLine((bad == 0 ? "PASS " : "FAILED " + bad + " of ") + n + " checks, " + drawn + " pictures"); return bad == 0 ? 0 : 1;
  } }
