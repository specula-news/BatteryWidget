// NvidiaTests.cs – what is asked of the NVIDIA driver, with a made-up driver that is compiled against NVIDIA's own header (sizes, versions and order of everything must fit).
using System; using System.Runtime.InteropServices; using BatteryWidget;
static class M { static int fail; static void Check(string n, bool c, object x = null) { Console.WriteLine((c ? "PASS " : "FAIL ") + n + (c ? "" : "  " + x)); if (!c) fail++; }
  [DllImport("libnvml.so")] static extern int fake_sets(); [DllImport("libnvml.so")] static extern void fake_admin(int a); [DllImport("libnvml.so")] static extern int fake_get(int w);
  static int Main() {
    string why; var c = NvCard.Open(out why); Check("found", c != null && c.Name == "NVIDIA GeForce RTX 4080 SUPER", why); if (c == null) return 1;
    Check("ranges", c.Core.Min == -1000 && c.Core.Max == 1000 && c.Mem.Min == -1000 && c.Mem.Max == 3000 && c.Power.Min == 47 && c.Power.Max == 110 && c.Temp.Min == 65 && c.Temp.Max == 88 && c.Fan.Min == 30 && c.Fan.Max == 100, c.Mem.Max + " " + c.Power.Min + " " + c.Power.Max);
    var r = c.Read(); Check("values", r.Temp == 54 && r.Load == 97 && r.Clock == 2910 && r.MemClock == 12801 && r.Watts == 251.7 && r.Fan == 33 && r.MemUsed == 10 && r.MemTotal == 16);
    var lolish = new Tune { Core = 145, Mem = 1300, Power = 80, Temp = 77 }; Check("a card that Afterburner has set is read as Lolish", c.Set().Same(lolish), c.Set().Say()); Check("reading sets nothing", fake_sets() == 0);
    Check("the same again: nothing is sent", c.Apply(lolish) == "" && fake_sets() == 0); var std = new Tune { Temp = 83 };
    Check("standard", c.Apply(std) == "" && fake_get(0) == 0 && fake_get(1) == 0 && fake_get(2) == 320000 && fake_get(3) == 83 && c.Set().Same(std), c.Set().Say()); int n = fake_sets(); Check("four things changed, four sent, the fan left alone", n == 4, n);
    Check("Lolish", c.Apply(lolish) == "" && fake_get(0) == 145 && fake_get(1) == 2600 && fake_get(2) == 256000 && fake_get(3) == 77, fake_get(1) + " " + fake_get(2));
    var fan = lolish.Copy(); fan.Fan = 60; Check("all three fans fixed", c.Apply(fan) == "" && fake_get(4) == 60 && fake_get(6) == 60 && fake_get(12) == 1 && c.Set().Fan == 60); Check("automatic again", c.Apply(lolish) == "" && fake_get(10) == 0 && fake_get(12) == 0 && c.Set().Fan == null);
    Check("too much is held back at the card's limits", c.Apply(new Tune { Core = 5000, Mem = 9000, Power = 300, Temp = 150, Fan = 5 }) == "" && fake_get(0) == 1000 && fake_get(1) == 6000 && fake_get(2) == 352000 && fake_get(3) == 88 && fake_get(4) == 30); c.Apply(std);
    fake_admin(0); var no = c.Apply(lolish); Check("without administrator rights: says so, nothing changed", no.Contains("administrator") && c.Set().Same(std), no);
    Console.WriteLine(fail == 0 ? "ALL GOOD" : fail + " FAILED"); return fail; } }
