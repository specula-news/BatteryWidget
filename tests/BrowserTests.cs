// Which browser the streaming page is opened in: the list, the question at the button, and what is remembered.
using System; using System.Collections.Generic; using System.Drawing; using System.IO; using System.Linq; using System.Reflection; using System.Windows.Forms; using BatteryWidget;
static class BR {
  static int bad, n; static void Ok(bool ok, string what) { n++; if (!ok) { bad++; Console.WriteLine("FAIL " + what); } }
  static FieldInfo F(object o, string name) { for (var t = o.GetType(); t != null; t = t.BaseType) { var f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly); if (f != null) return f; } throw new Exception(name); }
  static Cfg Mk(Dictionary<string, object> def, params object[] kv) { var d = Cfg.DeepCopy(def); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return new Cfg(d, "/tmp/br-unused.json") { Persist = false }; }
  static string dir = "/tmp/br-" + Guid.NewGuid().ToString("N").Substring(0, 6), log;
  static void Wait(int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(10); } }
  static string Opened() { for (int i = 0; i < 60 && !File.Exists(log); i++) Wait(50); Wait(60); string s = File.Exists(log) ? File.ReadAllText(log).Trim() : ""; File.Delete(log); return s; }
  static string Make(string file) { string p = dir + "/" + file; File.WriteAllText(p, "#!/bin/sh\necho \"" + file + " $# $1\" >> " + log + "\n"); System.Diagnostics.Process.Start("chmod", "+x " + p).WaitForExit(); return p; }
  [STAThread] static int Main(string[] a) {
    Application.SetCompatibleTextRenderingDefault(false); Directory.CreateDirectory(dir); log = dir + "/log";
    Ok(Browsers.ExeOf("\"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe\"") == "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe", "quoted");
    Ok(Browsers.ExeOf("\"C:\\a b\\msedge.exe\" --x \"y\"") == "C:\\a b\\msedge.exe" && Browsers.ExeOf("C:\\Program Files\\Mozilla Firefox\\firefox.exe -osint") == "C:\\Program Files\\Mozilla Firefox\\firefox.exe", "with more behind it");
    foreach (var b in new[] { null, "", " ", "\"", "\"\"", "\"C:\\x", "cmd /c start", "\"C:\\x\\y.bat\"" }) Ok(Browsers.ExeOf(b) == null, "nothing usable: " + b);
    Ok(Browsers.Called("Google Chrome", "x", "c.exe") == "Google Chrome" && Browsers.Called("@C:\\x.dll,-1", "Opera", "o.exe") == "Opera" && Browsers.Called(null, "", "C:\\p\\vivaldi.exe") == "Vivaldi" && Browsers.Called(" ", "@x", "") == "Browser", "names");
    var chrome = new Browser { Id = "Google Chrome", Name = "Google Chrome", Exe = Make("chrome.exe") }; var edge = new Browser { Id = "Microsoft Edge", Name = "Microsoft Edge", Exe = Make("msedge.exe") }; var fox = new Browser { Id = "Firefox-308046B0AF4A39CB", Name = "Mozilla Firefox", Exe = Make("firefox.exe"), Standard = true }; var brave = new Browser { Id = "Brave", Name = "Brave", Exe = Make("brave.exe") };
    Ok(fox.Weak && !chrome.Weak && !edge.Weak && new Browser { Exe = "C:\\Program Files\\Mozilla Firefox\\Firefox.exe" }.Weak && !new Browser().Weak, "Firefox is known");
    var here = new List<Browser> { fox, edge, brave, chrome }; Browsers.Sim = () => here.ToList(); Ok(string.Join(",", Browsers.All().Select(b => b.Name)) == "Google Chrome,Microsoft Edge,Brave,Mozilla Firefox", "the order");

    WidgetWindow.Dpi = 1; WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 1032, 1920, 48) }; var link = StreamLink.Parse("https://example.com/streaming/"); int ln = link.Base.Length;
    var cfg = Mk(BatteryView.Defaults(), "mode", "desktop"); var s = new Suite(cfg, true) { Battery = new BatteryView(cfg, null) { SimLight = false }, Stream = new StreamView(Mk(StreamView.Defaults(), "mode", "desktop", "name", "Bo & Co", "dev", "d1", "pos", new List<object> { 300, 300 })) { SimLight = false } };
    foreach (var w in s.Widgets) w.Suite = s; var v = s.Stream; F(v, "_link").SetValue(v, link); v.Show(); Wait(300);
    var click = typeof(StreamView).GetMethod("OnCellClick", BindingFlags.Instance | BindingFlags.NonPublic);
    Action press = () => { F(v, "_opened").SetValue(v, DateTime.MinValue); click.Invoke(v, new object[] { null }); Wait(250); }; Func<ContextMenuStrip> menu = () => (ContextMenuStrip)F(v, "_lastMenu").GetValue(v); Func<string> items = () => string.Join("|", menu().Items.OfType<ToolStripMenuItem>().Select(i => i.Text + (i.Enabled ? "" : " -") + (i.Checked ? " x" : "")));
    Func<string, ToolStripMenuItem> it = t => menu().Items.OfType<ToolStripMenuItem>().First(i => i.Text.StartsWith(t)); Action gone = () => { menu()?.Close(); F(v, "_asked").SetValue(v, DateTime.MinValue); Wait(50); };
    const string LIVE = "https://example.com/streaming/#n=Bo%20%26%20Co&d=d1&a=live";
    // pressed: it asks, and opens the one that is picked, whole address and all
    press(); Ok(menu() != null && menu().Visible, "it asks"); Ok(items() == "Go live in -|Google Chrome|Microsoft Edge|Brave|Mozilla Firefox – poor quality|Always use the one I pick", items());
    if (a.Length > 0) { Wait(200); System.Diagnostics.Process.Start("import", "-window root " + a[0]).WaitForExit(); }
    it("Microsoft").PerformClick(); var o = Opened(); Ok(o == "msedge.exe 1 " + LIVE, "Edge: " + o); Ok(v.C.Str("browser", "") == "", "nothing is remembered"); gone();
    // asked again next time; the tick stays in the menu, and then it is remembered
    press(); Ok(menu().Visible && items().EndsWith("I pick"), "asked again"); var c0 = typeof(ToolStrip).GetMethod("OnItemClicked", BindingFlags.Instance | BindingFlags.NonPublic); it("Always").PerformClick(); Wait(80); Ok(it("Always").Checked, "ticked"); it("Always").PerformClick(); Ok(!it("Always").Checked, "and off again"); it("Always").PerformClick(); gone(); press(); Ok(it("Always").Checked, "still ticked when it was closed without a choice");
    it("Google").PerformClick(); o = Opened(); Ok(o == "chrome.exe 1 " + LIVE && v.C.Str("browser", "") == "Google Chrome" && !(bool)F(v, "_keep").GetValue(v), "Chrome, for good: " + o); gone();
    var was = menu(); press(); o = Opened(); Ok(o == "chrome.exe 1 " + LIVE && menu() == was, "straight to Chrome: " + o);
    v.OpenPage(false); Wait(50); Ok(Opened() == "", "twice in two seconds: one page");
    F(v, "_opened").SetValue(v, DateTime.MinValue); v.OpenStudio(); o = Opened(); Ok(o == "chrome.exe 1 https://example.com/streaming/youtube.html#d=d1", "the studio too: " + o);
    // the menu in a right-click
    Func<ToolStripMenuItem> sub = () => { var m = v.NewMenu(); v.FillMenu(m, true); return m.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i => i.Text == "Browser"); }; Func<string> subs = () => string.Join("|", sub().DropDownItems.OfType<ToolStripMenuItem>().Select(i => i.Text + (i.Checked ? " x" : "")));
    Ok(subs() == "Ask each time|Google Chrome x|Microsoft Edge|Brave|Mozilla Firefox|The one Windows uses (now Mozilla Firefox)", subs()); sub().DropDownItems.OfType<ToolStripMenuItem>().First().PerformClick(); Ok(v.C.Str("browser", "x") == "" && subs().StartsWith("Ask each time x"), "ask again");
    sub().DropDownItems.OfType<ToolStripMenuItem>().First(i => i.Text == "Mozilla Firefox").PerformClick(); press(); Ok(Opened() == "firefox.exe 1 " + LIVE, "Firefox when he wants it");
    // the studio can't be used in Firefox: it asks for one of the others
    F(v, "_opened").SetValue(v, DateTime.MinValue); v.OpenStudio(); Wait(250); Ok(menu().Visible && items() == "Stream to YouTube in -|Google Chrome|Microsoft Edge|Brave|Always use the one I pick", "the studio: " + items()); gone();
    v.C["browser"] = "standard"; press(); Ok(menu() != null && !menu().Visible && v.C.Str("browser", "") == "standard", "the one Windows uses: not asked"); gone(); F(v, "_opened").SetValue(v, DateTime.MinValue); v.OpenStudio(); Wait(250); Ok(menu().Visible && items().StartsWith("Stream to YouTube in"), "but Windows uses Firefox, so the studio asks"); gone();
    // the browser is not there any more; only one; none
    here.Remove(chrome); v.C["browser"] = "Google Chrome"; press(); Ok(menu().Visible && items() == "Go live in -|Microsoft Edge|Brave|Mozilla Firefox – poor quality|Always use the one I pick", "it is gone: asks"); gone(); Ok(subs().StartsWith("Ask each time x"), "and the menu says so");
    press(); var open = menu(); open.Close(); Wait(20); click.Invoke(v, new object[] { null }); Wait(200); Ok(menu() == open && !open.Visible, "pressed again: the menu only goes away"); Wait(300);
    here.Clear(); here.Add(edge); v.C["browser"] = ""; Ok(sub() == null, "one browser: nothing to choose"); here.Clear(); Ok(sub() == null && Browsers.All().Count == 0, "none found");
    // from another menu, and for watching
    here.AddRange(new[] { edge, fox }); F(v, "_opened").SetValue(v, DateTime.MinValue); v.OpenPage(false); Wait(250); Ok(items() == "Open the page in -|Microsoft Edge|Mozilla Firefox|Always use the one I pick", "only watching: " + items()); it("Mozilla").PerformClick(); o = Opened(); Ok(o.StartsWith("firefox.exe 1 ") && o.EndsWith("a=watch"), o); gone();
    v.Dispose(); s.Battery.Dispose(); try { Directory.Delete(dir, true); } catch { }
    Console.WriteLine((bad == 0 ? "PASS " : "FAILED " + bad + " of ") + n + " checks"); return bad == 0 ? 0 : 1;
  } }
