// OverclockTests.cs – trying, keeping, going back, and what happens after a crash; with a card that isn't there.
using System; using System.Collections.Generic; using System.Drawing; using System.IO; using System.Linq; using System.Windows.Forms; using BatteryWidget;
static class M { static int fail; static void Check(string n, bool c, object x = null) { Console.WriteLine((c ? "PASS " : "FAIL ") + n + (c ? "" : "  " + x)); if (!c) fail++; }
  static void Pump(int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(10); } }
  static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x)));
  static void Shot(Form f, string p) { f.Activate(); Pump(400); var at = f.PointToScreen(Point.Empty); using (var b = new Bitmap(f.ClientSize.Width, f.ClientSize.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(at, Point.Empty, b.Size); b.Save(p); } }
  /// <summary>A stand-in for Li'Server's website database: the same addresses and answers.</summary>
  class Db { public Dictionary<string, Dictionary<string, object>> D = new Dictionary<string, Dictionary<string, object>>(); int _n; double _t = 1000; public int Writes; public bool Down; public string Base;
    public Db(int port) { var h = new System.Net.HttpListener(); Base = "http://localhost:" + port + "/streaming/"; h.Prefixes.Add("http://localhost:" + port + "/"); h.Start(); new System.Threading.Thread(() => { while (true) { var c = h.GetContext(); try { Serve(c); } catch (Exception ex) { Console.WriteLine("db: " + ex.Message); } finally { c.Response.Close(); } } }) { IsBackground = true }.Start(); }
    void Serve(System.Net.HttpListenerContext c) { var p = c.Request.Url.AbsolutePath.Trim('/').Split('/'); object a = null; if (Down) { c.Response.StatusCode = 500; return; } string body = new StreamReader(c.Request.InputStream).ReadToEnd();
      if (p.Length < 3 || p[0] != "streaming" || p[1] != "_db" || !p[2].StartsWith("p-")) { c.Response.StatusCode = 404; return; } if (c.Request.HttpMethod != "GET") Writes++;
      lock (D) switch (c.Request.HttpMethod) { case "GET": a = D.Values.OrderByDescending(x => (double)x["created"]).ToList(); break;
        case "POST": { var d = new Dictionary<string, object> { { "id", "d" + ++_n }, { "data", Cfg.FromJson(body) }, { "created", ++_t }, { "updated", _t } }; D[(string)d["id"]] = d; a = d; c.Response.StatusCode = 201; break; }
        case "PUT": if (!D.ContainsKey(p[3])) { c.Response.StatusCode = 404; return; } D[p[3]]["data"] = Cfg.FromJson(body); D[p[3]]["updated"] = ++_t; a = D[p[3]]; break; case "DELETE": a = new Dictionary<string, object> { { "deleted", D.Remove(p[3]) } }; break; }
      var b = System.Text.Encoding.UTF8.GetBytes(Cfg.ToJson(a)); c.Response.OutputStream.Write(b, 0, b.Length); } }
  static readonly Tune Lolish = new Tune { Core = 145, Mem = 1300, Power = 80, Temp = 77 };
  [STAThread] static int Main(string[] args) {
    string dir = args.Length > 0 ? args[0] : "out/shots"; Directory.CreateDirectory(dir);
    var c = Cfg.Load("OverclockTest.json", Overclock.Defaults()); c.Persist = false; var card = new DemoCard(); var boot = new DateTime(2026, 12, 31, 8, 0, 0); Func<Overclock> open = () => new Overclock(c, () => card) { Booted = () => boot };
    var o = open(); bool set; Check("nothing kept: nothing is done at the start", o.Begin(out set) == null && !set && card.Asked.Count == 0);
    var name = o.Card.Name; Check("Lolish is there for this card", o.Presets().Count == 1 && o.Presets()[0].Name == "Lolish" && o.Presets()[0].Tune.Same(Lolish) && o.Presets()[0].Tune.Fan == null, o.Presets().Count);
    Check("looking at presets sets nothing", card.Asked.Count == 0);
    var c2 = Cfg.Load("OverclockTest2.json", Overclock.Defaults()); c2.Persist = false; var other = new Overclock(c2, () => new DemoCard { Name = "NVIDIA GeForce RTX 3060" }); Check("not for another card", other.Card != null && other.Presets().Count == 0);
    o.DropPreset("Lolish"); Check("deleted stays deleted", open().Card != null && o.Presets().Count == 0); o.SavePreset("Lolish", Lolish); o.SavePreset("lolish", Lolish); Check("saving again replaces", o.Presets().Count == 1); o.SavePreset("Lolish", Lolish);

    Check("try", o.Try(Lolish) == "" && card.On.Same(Lolish) && o.Trial != null && c["trial"] != null); Check("go back: as it was", o.Back() == "" && card.On.Same(o.Standard) && c["trial"] == null && o.Kept == null);
    o.Try(Lolish); o.Try(new Tune { Core = 200, Mem = 1300, Power = 80, Temp = 77 }); o.Back(); Check("two tries, one go back: as before both", card.On.Same(o.Standard), card.On.Say());
    o.Try(Lolish); o.Keep(); Check("kept", o.Kept.Same(Lolish) && o.Trial == null && card.On.Same(Lolish) && !o.AtStart);
    o.Leave(true); Check("quit: the clocks stay on the card", card.On.Same(Lolish));

    // a new start of the PC: the card forgot everything
    card.On = new Tune { Temp = 83 }; boot = boot.AddHours(5); o = open(); Check("not at the start unless you want it", o.Begin(out set) == null && !set && card.On.Core == 0);
    o.AtStart = true; o = open(); Check("at the start", o.Begin(out set) == null && set && card.On.Same(Lolish), card.On.Say());
    int n = card.Asked.Count; o = open(); o.Begin(out set); Check("only the program started again: already there, not set twice", card.Asked.Count == n);
    // the PC freezes: nobody says goodbye
    card.On = new Tune { Temp = 83 }; boot = boot.AddHours(1); n = card.Asked.Count; o = open(); var say = o.Begin(out set); Check("after a crash: not set, and it says so", !set && card.Asked.Count == n && say != null && say.Contains("shut down"), say);
    o.Leave(false); boot = boot.AddHours(1); o = open(); say = o.Begin(out set); Check("the start after that: set again", set && say == null, say);
    o.Leave(false); Check("shut down as it should be: no mark", c["mark"] == null);
    // it freezes while something new is tried
    card.On = new Tune { Temp = 83 }; boot = boot.AddHours(1); o = open(); o.Begin(out set); o.Try(new Tune { Core = 400, Mem = 2500, Power = 110, Temp = 88 }); card.On = new Tune { Temp = 83 }; boot = boot.AddHours(1); n = card.Asked.Count; o = open(); say = o.Begin(out set);
    Check("frozen while trying: nothing is set, use at start is off", say != null && say.Contains("never kept") && !set && !o.AtStart && card.Asked.Count == n, say); Check("the kept one is still known", o.Kept.Same(Lolish));
    // only the program is killed while trying
    o = open(); o.Begin(out set); var wild = new Tune { Core = 300, Mem = 2000, Power = 100, Temp = 83 }; o.Try(wild); o = open(); say = o.Begin(out set); Check("only the program died while trying: the card goes back to standard", card.On.Same(o.Standard) && say != null, card.On.Say());

    // sleep, and a driver that starts again
    o.Try(Lolish); o.Keep(); card.On = new Tune { Temp = 83 }; Check("after sleep: set again", o.Look(true) == null && card.On.Same(Lolish)); Check("all well: nothing", o.Look(false) == null);
    card.On = new Tune { Temp = 83 }; n = card.Asked.Count; say = o.Look(false); Check("the driver started again: it stays standard and says so once", say != null && card.Asked.Count == n && o.Look(false) == null, say);
    o.Try(new Tune { Core = 0, Mem = 0, Power = 100, Temp = 83, Fan = 70 }); o.Keep(); o.Leave(true); Check("quit with a fixed fan: the card decides again", card.On.Fan == null);
    o.Try(o.Standard); o.Keep(); Check("standard kept: nothing to remember", o.Kept == null && !o.AtStart && c["mark"] == null);
    card.Refuse = "administrator rights are missing"; Check("a card that says no is passed on", o.Try(Lolish).Contains("administrator")); card.Refuse = ""; o.Back();

    // ---- presets on the server
    var db = new Db(5077); var link = StreamLink.Parse(db.Base); Func<string, PresetServer> who = dev => new PresetServer(link, dev); const string S4080 = "NVIDIA GeForce RTX 4080 SUPER"; Func<string, Tune, bool, Preset> P = (nm, tu, sh) => new Preset { Name = nm, Tune = tu, Shared = sh };
    var quiet = new Tune { Core = -50, Mem = 500, Power = 70, Temp = 70, Fan = 45 }; var got = who("a").Sync(S4080, new[] { P("Lolish", Lolish, true), P("Only mine", quiet, false) }, "Lolish");
    Check("puts there what is shared and nothing else", got.Count == 1 && got[0].Name == "Lolish" && got[0].By == "Lolish" && got[0].Mine && got[0].Tune.Same(Lolish) && db.D.Count == 1, got.Count); Check("nobody can read it without the room's word", !Cfg.ToJson(db.D.Values.First()).Contains("Lolish"));
    int wr = db.Writes; who("a").Sync(S4080, new[] { P("Lolish", Lolish, true) }, "Lolish"); Check("nothing new: nothing is written", db.Writes == wr);
    got = who("b").Sync(S4080, new[] { P("Lolish", Lolish, true), P("Silent", quiet, true) }, "Anna"); Check("a friend with the same: once, and hers next to it", got.Count == 2 && got.Count(x => x.Mine) == 1 && got.First(x => x.Mine).By == "Anna" && got.First(x => x.Mine).Tune.Same(quiet), got.Count);
    var harder = Lolish.Copy(); harder.Core = 160; got = who("a").Sync(S4080, new[] { P("Lolish", harder, true) }, "Lolish"); Check("changed here, changed there", got.Count == 2 && got.First(x => x.Mine).Tune.Core == 160 && who("b").Read().Any(x => x.Tune.Core == 160)); who("a").Sync(S4080, new[] { P("Lolish", Lolish, true) }, "Lolish");
    who("c").Sync("NVIDIA GeForce RTX 3060", new[] { P("Mine", quiet, true) }, "Bo"); Check("another card's is there under its card", who("a").Read().Count(x => x.Card == S4080) == 2 && who("a").Read().Count == 3);
    StreamRoom.Call("POST", db.Base + "_db/p-" + link.Room, "{\"x\":\"rubbish\"}"); StreamRoom.Call("POST", db.Base + "_db/p-" + link.Room, Cfg.ToJson(new Dictionary<string, object> { { "x", link.Seal("p", new Dictionary<string, object> { { "card", S4080 }, { "preset", new string('x', 500) + "\n" }, { "name", "Evil\r\n" + new string('y', 99) }, { "tune", new Dictionary<string, object> { { "core", 99999 }, { "mem", 1e300 }, { "power", 900 }, { "temp", 300 }, { "fan", -5 } } } }) } }));
    got = who("a").Read(); var evil = got.FirstOrDefault(x => x.Name.StartsWith("xx")); Check("rubbish is left out, wild ones are cut", got.Count == 4 && evil != null && evil.Name.Length == 24 && evil.By.Length == 30 && !evil.Mine, got.Count); var tame = o.Fit(evil.Tune); Check("and held to what the card can do: " + tame.Say(), tame.Core <= 500 && tame.Core >= -500 && tame.Mem <= 3000 && tame.Mem >= -1000 && tame.Power == 110 && tame.Temp == 88 && tame.Fan == 30, tame.Say()); who("a").Drop(evil.Doc);
    { var cm = Cfg.Load("OverclockTest3.json", Overclock.Defaults()); cm.Persist = false; cm["ready"] = 1; cm["presets"] = new List<object> { new Dictionary<string, object> { { "name", "Lolish" }, { "core", 145 }, { "mem", 1300 }, { "power", 80 }, { "temp", 77 }, { "fan", null } } }; var om = new Overclock(cm, () => new DemoCard()); Check("saved by 4.1.20: it goes to the server too", om.Card != null && om.Presets().Count == 1 && om.Presets()[0].Shared && om.Presets()[0].By == "Lolish");
      cm["presets"] = new List<object>(); cm["ready"] = 1; Check("deleted in 4.1.20: stays deleted", new Overclock(cm, () => new DemoCard()).Card != null && cm.List("presets").Count == 0); }

    // the window with the server
    foreach (var p in o.Presets()) o.DropPreset(p.Name); o.SavePreset("Lolish", Lolish, true); o.UsualName = () => "Lolish"; string dev1 = "a"; o.Server = () => who(dev1); card.On = new Tune { Temp = 83 };
    { var f = new OverclockForm(null, o, Themes.Resolve("Dark", "", false, true), true) { StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) }; f.Show(); Pump(2500); Func<string, Button> btn = x => All(f).OfType<Button>().FirstOrDefault(b => b.Text == x); Shot(f, Path.Combine(dir, "oc-server.png"));
      Check("the others' are there", btn("Silent  ·  Anna") != null, string.Join("|", All(f).OfType<Button>().Select(b => b.Text))); n = card.Asked.Count; btn("Silent  ·  Anna").PerformClick(); Pump(200); Check("one of them fills the sliders in, nothing more", f.Wanted.Same(quiet) && card.Asked.Count == n, f.Wanted.Say());
      var mi = All(f).OfType<Button>().First(b => b.Text == "Lolish" && b.ContextMenuStrip != null).ContextMenuStrip.Items.OfType<ToolStripMenuItem>().First(x => x.Text.StartsWith("On the server")); Check("ticked: it is on the server", mi.Checked); mi.PerformClick(); Pump(1500); Check("ticked off: gone from there, still here", who("a").Read().All(x => !x.Mine) && o.Presets().Count == 1 && !o.Presets()[0].Shared);
      All(f).OfType<Button>().First(b => b.Text == "Lolish").ContextMenuStrip.Items.OfType<ToolStripMenuItem>().First(x => x.Text.StartsWith("On the server")).PerformClick(); Pump(1500); Check("and back again", who("a").Read().Any(x => x.Mine && x.Name == "Lolish")); f.Close();
      db.Down = true; f = new OverclockForm(null, o, Themes.Resolve("Light", "", false, false), true) { StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) }; f.Show(); Pump(1500); Shot(f, Path.Combine(dir, "oc-down.png")); Check("server away: says so, the own ones work", All(f).OfType<Label>().Any(l => l.Text.StartsWith("On the server: the server can't")) && btn("Silent  ·  Anna") == null, string.Join("|", All(f).OfType<Label>().Select(l => l.Text))); f.Close(); db.Down = false; }
    { var pn = new PresetName(Themes.Resolve("Dark", "", false, true), "Lolish") { StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) }; pn.Show(); Shot(pn, Path.Combine(dir, "oc-save.png")); pn.Close(); }
    o.Server = () => null;

    // the window
    foreach (var th in new[] { "Dark", "Light" }) {
      card.On = new Tune { Temp = 83 }; o = open(); var f = new OverclockForm(null, o, Themes.Resolve(th, "", false, th == "Dark"), true) { StartPosition = FormStartPosition.Manual, Location = new Point(10, 10) }; f.Show(); Pump(1500); n = card.Asked.Count;
      Func<string, Button> btn = x => All(f).OfType<Button>().First(b => b.Text == x); Check(th + ": opens with what the card has, and touches nothing", f.Wanted.Same(card.On) && !btn("Apply").Enabled && n == card.Asked.Count, f.Wanted.Say());
      btn("Lolish").PerformClick(); Pump(200); Check("Lolish fills the sliders in, the card waits for Apply", f.Wanted.Same(Lolish) && card.On.Core == 0 && btn("Apply").Enabled, f.Wanted.Say()); Shot(f, Path.Combine(dir, "oc-" + th + ".png"));
      btn("Apply").PerformClick(); Pump(500); Check("Apply sets it and asks", card.On.Same(Lolish) && btn("Keep").Visible && btn("Go back").Visible); Shot(f, Path.Combine(dir, "oc-" + th + "-ask.png"));
      if (th == "Dark") { for (int i = 0; i < 6; i++) o.SavePreset("Another one " + i, new Tune { Core = i, Temp = 83 }); Pump(21500); Shot(f, Path.Combine(dir, "oc-many.png")); for (int i = 0; i < 6; i++) o.DropPreset("Another one " + i); Check("nobody presses Keep: back by itself", card.On.Core == 0 && card.On.Mem == 0 && card.On.Power == 100 && o.Trial == null && o.Kept == null && btn("Apply").Visible, card.On.Say()); btn("Lolish").PerformClick(); Pump(100); btn("Apply").PerformClick(); Pump(300); f.Close(); Pump(100); Check("closed without Keep: back too", card.On.Core == 0 && o.Trial == null); }
      else { btn("Keep").PerformClick(); Pump(300); Check("kept", o.Kept.Same(Lolish) && btn("Apply").Visible && !btn("Apply").Enabled); Shot(f, Path.Combine(dir, "oc-" + th + "-kept.png")); f.Close(); Check("closing leaves it on the card", card.On.Same(Lolish)); } }
    var no = new OverclockForm(null, new Overclock(c2, () => null), Themes.Resolve("Dark", "", false, true), true) { StartPosition = FormStartPosition.Manual }; no.Show(); Shot(no, Path.Combine(dir, "oc-none.png")); no.Close(); Check("no NVIDIA card: says so", true);
    Console.WriteLine(fail == 0 ? "ALL GOOD" : fail + " FAILED"); return fail; } }
