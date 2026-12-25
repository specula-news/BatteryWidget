// MenuTests.cs – where menus open (always on their own screen), and what a new installation starts with.
using System; using System.Collections.Generic; using System.Drawing; using System.IO; using System.Linq; using System.Windows.Forms; using BatteryWidget;
static class M { static int fail; static void Check(string n, bool c, object x = null) { Console.WriteLine((c ? "PASS " : "FAIL ") + n + (c ? "" : "  " + x)); if (!c) fail++; }
  static readonly Rectangle One = new Rectangle(0, 0, 1920, 1040), Two = new Rectangle(1920, 0, 2560, 1400), Zero = new Rectangle(-1600, 100, 1600, 860);
  static Rectangle R(int x, int y, int w = 0, int h = 0) => new Rectangle(x, y, w, h);
  static bool In(Rectangle a, Point p, Size s) => a.Contains(new Rectangle(p, s));
  [STAThread] static int Main() {
    var s = new Size(300, 420);
    Check("in the middle: down and right", Menus.Place(One, R(800, 300), s, 0) == new Point(800, 300));
    var p = Menus.Place(One, R(1900, 1030), s, 0); Check("bottom right corner, another screen to the right: up and left", p == new Point(1600, 610), p);
    p = Menus.Place(One, R(1700, 300), s, 0); Check("near the right edge: left of the pointer", p == new Point(1400, 300), p);
    p = Menus.Place(One, R(1500, 1070), s, 0); Check("in the taskbar (outside the area): just over it", p == new Point(1500, 620), p);
    p = Menus.Place(Two, R(1925, 10), s, 0); Check("the second screen's left corner: stays there", p == new Point(1925, 10), p);
    p = Menus.Place(Zero, R(-10, 900), s, 0); Check("a screen left of the main one", p == new Point(-310, 480) && In(Zero, p, s), p);
    p = Menus.Place(One, R(1880, 1000, 30, 30), s, 4); Check("at a button in the corner: over it, right edges together", p == new Point(1610, 576), p);
    p = Menus.Place(One, R(100, 600), new Size(300, 900), 0); Check("too tall for either way: still on the screen", p == new Point(100, 0) || In(One, p, new Size(300, 900)), p);
    var rnd = new Random(5); bool all = true; foreach (var a in new[] { One, Two, Zero }) for (int i = 0; i < 20000; i++) { var z = new Size(rnd.Next(50, 700), rnd.Next(50, 800)); all &= In(a, Menus.Place(a, R(rnd.Next(a.Left, a.Right), rnd.Next(a.Top, a.Bottom + 40), rnd.Next(0, 60), rnd.Next(0, 60)), z, rnd.Next(0, 6)), z); } Check("60,000 places: never outside", all);
    Check("submenu: right while there is room", !Menus.ToLeft(One, R(800, 300, 300, 400), 250, false)); Check("submenu at the edge: left, not on the other screen", Menus.ToLeft(One, R(1600, 300, 300, 400), 250, false));
    Check("the next one goes on to the left", Menus.ToLeft(One, R(1350, 300, 250, 400), 250, true)); Check("until there is no room there", !Menus.ToLeft(One, R(100, 300, 250, 400), 250, true)); Check("no room at all: the larger side", Menus.ToLeft(One, R(1200, 0, 600, 400), 1300, false) && !Menus.ToLeft(One, R(100, 0, 600, 400), 1300, true));

    // real menus, in the corner of every screen there is here
    var t = Themes.Resolve("Dark", "", false, true); Console.WriteLine("screens: " + string.Join("  ", Screen.AllScreens.Select(x => x.Bounds.ToString())));
    foreach (var scr in Screen.AllScreens) foreach (var c in new[] { new Point(scr.Bounds.Right - 3, scr.Bounds.Bottom - 3), new Point(scr.Bounds.Right - 3, scr.Bounds.Top + 3), new Point(scr.Bounds.Left + 3, scr.Bounds.Bottom - 3) }) {
      var m = new ContextMenuStrip(); Menus.Style(m, t); ToolStripMenuItem last = null; var items = m.Items; var subs = new List<ToolStripMenuItem>();
      for (int d = 0; d < 3; d++) { for (int i = 0; i < 6; i++) Menus.Item(items, "Something to choose " + i, () => { }); last = Menus.Sub(items, "More", t); subs.Add(last); items = last.DropDownItems; } Menus.Item(items, "The end of it", () => { });
      Menus.Open(m, new Rectangle(c, Size.Empty), 0); Application.DoEvents(); bool ok = scr.Bounds.Contains(m.Bounds) && (Math.Abs(m.Right - c.X) < 5 || Math.Abs(m.Left - c.X) < 5); string say = m.Bounds.ToString();
      foreach (var u in subs) { u.ShowDropDown(); Application.DoEvents(); var over = Rectangle.Intersect(u.DropDown.Bounds, u.Owner.Bounds); ok &= scr.Bounds.Contains(u.DropDown.Bounds) && over.Width < 16; say += " > " + u.DropDownDirection + u.DropDown.Bounds; }
      Check("a menu with two submenus at " + c, ok, say); m.Close(); m.Dispose(); }

    // a new installation, and one from before
    string dir = Path.GetDirectoryName(System.Reflection.Assembly.GetAssembly(typeof(Cfg)).Location), f = Path.Combine(dir, "MenuTest.json"); if (File.Exists(f)) File.Delete(f);
    Func<Cfg> load = () => { var x = Cfg.Load("MenuTest.json", BatteryView.Defaults()); x.WasOn("show_system", "show_weather"); return x; };
    var n = load(); Check("new: only the battery widget", n.Bool("show_battery") && !n.Bool("show_system") && !n.Bool("show_weather") && !n.Bool("run_as_admin")); n.Save(); n = load(); Check("and it stays so", !n.Bool("show_system") && !n.Bool("show_weather"));
    File.WriteAllText(f, "{\"theme\":\"Gold\"}"); n = load(); Check("from before, never written down: stays on", n.Bool("show_system") && n.Bool("show_weather") && n.Str("theme") == "Gold");
    File.WriteAllText(f, "{\"show_system\":true,\"show_weather\":false,\"run_as_admin\":true}"); n = load(); Check("from before: as you chose", n.Bool("show_system") && !n.Bool("show_weather") && n.Bool("run_as_admin")); File.Delete(f);
    Console.WriteLine(fail == 0 ? "ALL OK" : fail + " FAILED"); return fail; } }
