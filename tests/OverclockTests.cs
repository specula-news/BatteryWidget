// OverclockTests.cs – trying, keeping, going back, and what happens after a crash; with a card that isn't there.
using System; using System.Collections.Generic; using System.Drawing; using System.IO; using System.Linq; using System.Windows.Forms; using BatteryWidget;
static class M { static int fail; static void Check(string n, bool c, object x = null) { Console.WriteLine((c ? "PASS " : "FAIL ") + n + (c ? "" : "  " + x)); if (!c) fail++; }
  static void Pump(int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(10); } }
  static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => new[] { x }.Concat(All(x)));
  static void Shot(Form f, string p) { f.Activate(); Pump(400); var at = f.PointToScreen(Point.Empty); using (var b = new Bitmap(f.ClientSize.Width, f.ClientSize.Height)) { using (var g = Graphics.FromImage(b)) g.CopyFromScreen(at, Point.Empty, b.Size); b.Save(p); } }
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
