// OverlayTests.cs – the in-game overlay: frames counted right, only in games, and what it looks like.
using System; using System.Collections.Generic; using System.Drawing; using System.IO; using System.Linq; using System.Windows.Forms; using BatteryWidget;
static class M { static int fail; static void Check(string n, bool c, object x = null) { Console.WriteLine((c ? "PASS " : "FAIL ") + n + (c ? "" : "  " + x)); if (!c) fail++; }
  static Metric Me(string key, string name, string dev, string kind, double v, string group = "x") => new Metric(key, name, group, kind, v, "", null, null, key.StartsWith("lhm") ? "lhm" : "win", dev);
  [STAThread] static int Main(string[] args) {
    string dir = args.Length > 0 ? args[0] : "out/shots"; Directory.CreateDirectory(dir);
    // ---- frames
    const long S = 10000000; var c = new FrameCounter(S); long t = 0; for (int i = 0; i < 400; i++) { t += S / 144; c.Frame(7, FrameCounter.By.Dxgi, t); c.Frame(7, FrameCounter.By.Kernel, t + 100); }
    double low; var fps = c.Fps(7, t, out low); Check("144 frames a second, told by two at once: 144", fps > 142 && fps < 146, fps); Check("evenly: the slowest are the same", low > 138 && low < 150, low);
    Check("another program has none", c.Fps(8, t) == null || c.Fps(8, t) == 0, c.Fps(8, t));
    for (int i = 0; i < 300; i++) { t += i % 50 == 0 ? S / 20 : S / 100; c.Frame(9, FrameCounter.By.Kernel, t); } fps = c.Fps(9, t, out low); Check("hitches: the slowest 1 % is far lower", fps > 80 && low < 30, fps + " / " + low);
    Check("a game that stands still for 3 seconds: 0", (c.Fps(9, t + 3 * S) ?? 0) == 0, c.Fps(9, t + 3 * S));

    // ---- which window is a game
    var none = new List<string>(); var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"D:\Odd\mygame.exe" };
    Func<string, bool, bool, Front> F = (path, full, ex) => new Front { Pid = 5, Path = path, Exe = Path.GetFileNameWithoutExtension(path.Replace('\\', '/')), Full = full, Exclusive = ex };
    Func<Front, bool, double?, bool> game = (f, counting, n) => { bool k = Games.Known(f.Path, known); return Games.Maybe(f, k, none, none) && Games.Is(f, k, false, counting, n); };
    string st = @"C:\Program Files (x86)\Steam\steamapps\common\Some Game\bin\game.exe";
    Check("Steam game in a window, drawing", game(F(st, false, false), true, 90)); Check("Steam game without administrator rights (no counting)", game(F(st, false, false), false, null));
    Check("a known game whose pictures can't be counted is still a game", game(F(st, true, false), true, null)); Check("on Windows' own list", game(F(@"d:\odd\MyGame.exe", false, false), false, null)); Check("unknown, whole screen, drawing", game(F(@"E:\x\foo.exe", true, false), true, 60));
    Check("unknown, whole screen, no counting: no", !game(F(@"E:\x\foo.exe", true, false), false, null)); Check("unknown, exclusive, no counting: yes", game(F(@"E:\x\foo.exe", true, true), false, null));
    Check("unknown in a window: no", !game(F(@"E:\x\foo.exe", false, false), true, 144)); Check("whole screen but standing still (a picture viewer): no", !game(F(@"E:\x\foo.exe", true, false), true, 3));
    foreach (var p in new[] { "chrome", "firefox", "vlc", "JellyfinMediaPlayer", "explorer", "POWERPNT", "rustdesk", "Discord", "MSIAfterburner", "BatteryWidget" }) Check("never: " + p, !game(F(@"C:\p\" + p + ".exe", true, true), true, 144));
    Check("a launcher in a game's folder: no", !game(F(@"C:\Epic Games\X\XLauncher.exe", false, false), false, null)); Check("no window", !Games.Maybe(null, false, none, none));
    Check("you said never", !Games.Maybe(F(st, true, true), true, none, new List<string> { "game" })); Check("you said always", Games.Maybe(F(@"C:\p\chrome.exe", false, false), false, new List<string> { "chrome" }, none));

    // ---- names
    foreach (var x in new[] { new[] { "AMD Ryzen 7 9850X3D 8-Core Processor", "9850X3D" }, new[] { "AMD Ryzen 7 9800X3D 8-Core Processor", "9800X3D" }, new[] { "Intel(R) Core(TM) i7-13700K", "13700K" }, new[] { "13th Gen Intel(R) Core(TM) i9-13900H", "13900H" }, new[] { "Intel(R) Core(TM) i5-6600K CPU @ 3.50GHz", "6600K" }, new[] { "Intel(R) Core(TM) Ultra 7 265K", "265K" }, new[] { "AMD Ryzen 5 PRO 5650U with Radeon Graphics", "5650U" }, new[] { "AMD Ryzen AI 9 HX 370 w/ Radeon 890M", "370" }, new[] { "Something", "CPU" }, new[] { null, "CPU" } }) Check(x[0] + " = " + x[1], OvPaint.ShortCpu(x[0]) == x[1], OvPaint.ShortCpu(x[0]));
    foreach (var x in new[] { new[] { "NVIDIA GeForce RTX 4080 SUPER", "4080 S" }, new[] { "NVIDIA GeForce RTX 4070 Ti SUPER", "4070 TI S" }, new[] { "NVIDIA GeForce RTX 3060 Laptop GPU", "3060" }, new[] { "AMD Radeon RX 7900 XTX", "7900 XTX" }, new[] { "Intel(R) Arc(TM) A770 Graphics", "A770" }, new[] { "AMD Radeon(TM) Graphics", "GPU" }, new[] { null, "GPU" } }) Check(x[0] + " = " + x[1], OvPaint.ShortGpu(x[0]) == x[1], OvPaint.ShortGpu(x[0]));

    // ---- the values out of the sensors
    var ms = new Dictionary<string, Metric>(); foreach (var m in new[] { Me("lhm:/amdcpu/0/temperature/2", "Core (Tctl/Tdie)", "CPU", "temp", 58.6), Me("lhm:/amdcpu/0/temperature/3", "CCD1 (Tdie)", "CPU", "temp", 51), Me("lhm:/amdcpu/0/load/0", "CPU Total", "CPU", "usage", 23.4), Me("lhm:/amdcpu/0/power/0", "Package", "CPU", "power", 71.23),
      Me("lhm:/amdcpu/0/clock/1", "Core #1", "CPU", "clock", 5210), Me("lhm:/amdcpu/0/clock/2", "Core #2", "CPU", "clock", 5605), Me("lhm:/amdcpu/0/clock/0", "Bus Speed", "CPU", "clock", 100), Me("sys:cpu.usage", "CPU", "CPU", "usage", 9), Me("sys:ram.used", "RAM", "RAM", "size", 17.4), Me("sys:ram.pct", "RAM", "RAM", "usage", 27),
      Me("lhm:/gpu-nvidia/0/temperature/0", "GPU Core", "GPU", "temp", 49, "NVIDIA GeForce RTX 4080 SUPER"), Me("lhm:/gpu-nvidia/0/load/0", "GPU Core", "GPU", "usage", 97, "NVIDIA GeForce RTX 4080 SUPER"), Me("lhm:/gpu-amd/0/temperature/0", "GPU Core", "GPU", "temp", 41, "AMD Radeon(TM) Graphics"), Me("lhm:/gpu-amd/0/power/0", "GPU Core", "GPU", "power", 12, "AMD Radeon(TM) Graphics"), Me("lhm:/gpu-nvidia/0/clock/0", "GPU Core", "GPU", "clock", 2910, "NVIDIA GeForce RTX 4080 SUPER"), Me("lhm:/gpu-nvidia/0/power/0", "GPU Package", "GPU", "power", 251.7, "NVIDIA GeForce RTX 4080 SUPER") }) ms[m.Key] = m;
    var v = Overlay.From(ms); Check("CPU values", v.CpuTemp == 58.6 && v.CpuLoad == 23.4 && v.CpuWatts == 71.23 && v.CpuClock == 5605, v.CpuTemp + " " + v.CpuLoad + " " + v.CpuWatts + " " + v.CpuClock);
    Check("card values", v.Gpu.Temp == 49 && v.Gpu.Load == 97 && v.Gpu.Clock == 2910 && v.Gpu.Watts == 251.7 && v.GpuName == "4080 S", v.GpuName);
    var bare = Overlay.From(ms.Where(x => x.Key.StartsWith("sys:")).ToDictionary(x => x.Key, x => x.Value)); Check("no driver for the CPU: Windows' load, no temperature", bare.CpuLoad == 9 && double.IsNaN(bare.CpuTemp));

    // ---- the picture
    var cfg = Cfg.Load("OverlayTest.json", Overlay.Defaults()); cfg.Persist = false; var o = new Overlay(null, cfg, null); v.Cpu = "9850X3D"; v.Gpu.MemUsed = 9.8; v.Gpu.MemTotal = 16;
    Check("off for everybody at first", !o.On);
    var rows = o.Rows(v, 143.8, 112); Check("three lines: CPU, card, FPS", rows.Count == 3 && rows[0].Label == "9850X3D" && rows[1].Label == "4080 S" && rows[2].Cells[0].Text == "144" && rows[0].Cells.Count == 4 && rows[0].Cells[3].Text == "71.2");
    Check("no counting: no line with FPS", o.Rows(v, null, 0).Count == 2);
    // Every design, on snow and in the dark: with everything, with little, without a plate.
    var graph = Enumerable.Range(0, 80).Select(i => 6.9 + (i * 7 % 10) * 0.08 + (i == 22 ? 6 : i == 57 ? 3.5 : 0)).ToArray();
    Action<string, float, bool?, bool> shot = (n, h, plate, dark) => { using (var b = OvLooks.Draw(o.Design, o.Rows(v, 143.8, 112), h, plate ?? o.Plate, graph)) using (var bg = new Bitmap(b.Width + 40, b.Height + 30)) { using (var g = Graphics.FromImage(bg)) { using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, bg.Width, bg.Height), dark ? Color.FromArgb(24, 30, 26) : Color.FromArgb(110, 140, 120), dark ? Color.FromArgb(60, 52, 70) : Color.FromArgb(235, 232, 222), 20f)) g.FillRectangle(br, 0, 0, bg.Width, bg.Height); g.DrawImage(b, 20, 15, b.Width, b.Height); } bg.Save(Path.Combine(dir, n + ".png")); } };
    foreach (var d in OvLooks.All.Select(x => x[0])) {
      cfg["design"] = d; foreach (var k in new[] { "low", "vram", "ram" }) cfg[k] = false; cfg["colors"] = "classic"; shot("ov-" + d, 15, null, false); shot("ov-" + d + "-large", 30, null, true);
      cfg["low"] = true; shot("ov-" + d + "-low", 15, null, true); cfg["vram"] = cfg["ram"] = true; shot("ov-" + d + "-all", 15, null, false); shot("ov-" + d + "-bare", 15, !o.Plate, false); cfg["colors"] = "heat"; shot("ov-" + d + "-heat", 15, null, true);
      cfg["colors"] = "classic"; cfg["low"] = cfg["vram"] = cfg["ram"] = false; cfg["clock"] = cfg["watts"] = false; shot("ov-" + d + "-short", 15, null, true); cfg["temp"] = false; shot("ov-" + d + "-load", 15, null, true); cfg["load"] = false; cfg["temp"] = true; shot("ov-" + d + "-temp", 15, null, true);
      cfg["temp"] = false; shot("ov-" + d + "-names", 15, null, true); cfg["cpu"] = cfg["gpu"] = false; shot("ov-" + d + "-fps", 15, null, true); cfg["fps"] = false; using (var b = OvLooks.Draw(d, o.Rows(v, 100, 0), 15, true, null)) Check(d + ": nothing chosen, still something", b.Width > 10); foreach (var k in new[] { "cpu", "gpu", "fps", "temp", "load", "clock", "watts" }) cfg[k] = true;
      v.CpuTemp = 58.6; v.CpuLoad = 5; v.CpuClock = 5605; v.CpuWatts = 71.2; v.Gpu.Temp = 49; v.Gpu.Load = 97; v.Gpu.Clock = 910; v.Gpu.Watts = 251.7; Size a; using (var b = OvLooks.Draw(d, o.Rows(v, 60, 0), 15, true, graph)) a = b.Size;
      v.CpuTemp = 101; v.CpuLoad = 100; v.CpuClock = 999; v.CpuWatts = 142.8; v.Gpu.Load = 0; v.Gpu.Watts = 8.1; v.Gpu.Clock = 2910; using (var b = OvLooks.Draw(d, o.Rows(v, 240, 0), 15, true, graph)) Check(d + ": other values, just as large: nothing jumps", a == b.Size, a + " " + b.Size); Check(d + ": small on his screen", a.Width < 900 && a.Height < 180, a);
      var none2 = new Overlay.Values0(); using (var b = OvLooks.Draw(d, o.Rows(none2, null, 0), 15, true, null)) Check(d + ": no values at all", b.Width > 50); v.CpuTemp = 58.6; v.CpuLoad = 23; v.CpuClock = 5605; v.CpuWatts = 71.2; v.Gpu.Load = 97; v.Gpu.Watts = 251.7; }
    cfg["design"] = "glass"; foreach (var k in new[] { "name_cpu", "name_gpu", "name_vram", "name_ram", "name_game" }) cfg[k] = "My " + k.Substring(5); cfg["vram"] = cfg["ram"] = true; Check("every line has your name", string.Join(",", o.Rows(v, 100, 0).Select(r => r.Label)) == "My cpu,My gpu,My vram,My ram,My game", string.Join(",", o.Rows(v, 100, 0).Select(r => r.Label))); shot("ov-renamed", 15, null, true);
    Check("the plate: as the design has it, until you say", o.Plate && !(bool)cfg.Bool("plate")); cfg["plate"] = false; Check("said", !o.Plate); cfg["plate"] = null; cfg["design"] = "classic"; Check("classic has none", !o.Plate);
    var c3 = new FrameCounter(S); t = 0; for (int i = 0; i < 2000; i++) { t += i == 1500 ? S / 10 : S / 200; c3.Frame(3, FrameCounter.By.Dxgi, t); } var gr = c3.Graph(3); Check("the graph: flat, with the hitch", gr.Length == 80 && Math.Abs(gr[79] - 5) < 0.1 && Math.Abs(gr.Max() - 100) < 1 && gr.Count(x => x > 6) == 1, string.Join(" ", gr.Select(x => x.ToString("0")))); Check("no pictures, no graph", c3.Graph(4) == null);
    var ar = new Rectangle(100, 50, 1000, 700); var z = new Size(200, 60); Func<string, Point> at = k => { cfg["corner"] = k; return o.Corner(ar, z); };
    Check("corners", at("tc") == new Point(500, 56) && at("bc") == new Point(500, 684) && at("tl") == new Point(106, 56) && at("tr") == new Point(894, 56) && at("bl") == new Point(106, 684) && at("br") == new Point(894, 684));
    Console.WriteLine(fail == 0 ? "ALL GOOD" : fail + " FAILED"); return fail; } }
