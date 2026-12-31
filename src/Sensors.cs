// Sensors.cs – values for the system monitor: LibreHardwareMonitor (built in) + Windows' own counters.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace BatteryWidget
{
    public class Metric
    {
        public string Key, Name, Group, Kind, Unit = "", Source = "", Device = "";
        public double? Value, VMin, VMax;
        public Metric(string key, string name, string group, string kind, double? value, string unit, double? vmin = null, double? vmax = null,
                      string source = "", string device = "")
        { Key = key; Name = name; Group = group; Kind = kind; Value = value; Unit = unit; VMin = vmin; VMax = vmax; Source = source; Device = device; }
    }

    /// <summary>Loads the LibreHardwareMonitor DLLs that are packed inside the exe (or sit in a "lhm" folder next to it).</summary>
    public static class Embedded
    {
        static bool _hooked;
        public static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                string shortName = new AssemblyName(e.Name).Name;
                foreach (var dir in new[] { Path.Combine(Cfg.AppDir, "lhm"), Extracted() })
                {
                    if (dir == null) continue;
                    string p = Path.Combine(dir, shortName + ".dll");
                    if (File.Exists(p)) return Assembly.LoadFrom(p);
                }
                return null;
            };
        }
        static string _dir;
        /// <summary>The sensor library unpacked next to the settings (once per version) – it runs from files, as it was built to.</summary>
        static string Extracted()
        {
            if (_dir != null) return _dir;
            var me = Assembly.GetExecutingAssembly();
            var names = me.GetManifestResourceNames().Where(n => n.StartsWith("lhm.")).ToList();
            if (names.Count == 0) return null;
            foreach (var root in new[] { Cfg.DataDir, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryWidget") })
            {
                try
                {
                    string dir = Path.Combine(root, "lhm-0.9.6");
                    Directory.CreateDirectory(dir);
                    foreach (var n in names)
                        using (var st = me.GetManifestResourceStream(n))
                        {
                            string p = Path.Combine(dir, n.Substring(4));
                            if (File.Exists(p) && new FileInfo(p).Length == st.Length) continue;
                            using (var f = File.Create(p)) st.CopyTo(f);
                        }
                    return _dir = dir;
                }
                catch { }
            }
            return null;
        }

        public static bool HasLhm =>
            Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains("lhm.LibreHardwareMonitorLib.dll") ||
            File.Exists(Path.Combine(Cfg.AppDir, "lhm", "LibreHardwareMonitorLib.dll"));
    }

    public static class Pawn
    {
        public const string Url = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
        public const string Sha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
        public static bool Installed
        {
            get
            {
                try { using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO")) return k != null; }
                catch { return false; }
            }
        }
        /// <summary>Downloads the official PawnIO installer, checks its checksum and starts it (it asks for permission itself).</summary>
        public static void Install()
        {
            System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
            byte[] data;
            using (var wc = new System.Net.WebClient()) { wc.Headers["User-Agent"] = "BatteryWidget"; data = wc.DownloadData(Url); }
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                string got = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
                if (got != Sha256) throw new Exception("PawnIO_setup.exe isn't the expected file – not started");
            }
            string path = Path.Combine(Path.GetTempPath(), "PawnIO_setup.exe");
            File.WriteAllBytes(path, data);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
    }

    /// <summary>How often each piece of hardware is asked. Some answer in a millisecond; a drive that sleeps has to wake up first, and everything
    /// else that wants that drive waits meanwhile. So drives are asked seldom, and whatever is slow gets a rest that is as much longer.</summary>
    public class Turns
    {
        class One { public DateTime Next; public bool Read; }
        readonly Dictionary<string, One> _all = new Dictionary<string, One>();
        public bool Due(string id, DateTime now) { One o; return !_all.TryGetValue(id, out o) || now >= o.Next; }
        /// <summary>part: what it is, live: a value that changes all the time is shown (a drive's speed), ms: how long it took.</summary>
        public void Done(string id, Part part, bool live, double ms, DateTime now)
        {
            One o; if (!_all.TryGetValue(id, out o)) _all[id] = o = new One();
            double least = part == Part.Storage ? (live ? 5 : 30) : 0, most = part == Part.Storage ? 120 : part == Part.Cpu || part == Part.Gpu ? 4 : 30;
            double rest = o.Read ? ms * 20 / 1000 : 0;                     // the first time everything is slow; that says nothing
            o.Read = true; o.Next = now.AddSeconds(rest < 0.5 && least == 0 ? 0 : Math.Min(most, Math.Max(least, rest)));
        }
        public void Clear() => _all.Clear();
    }
    [Flags] public enum Part { None = 0, Cpu = 1, Gpu = 2, Memory = 4, Board = 8, Battery = 16, Storage = 32, Controllers = 64, Psu = 128, All = 255 }

    /// <summary>CPU, GPU, motherboard, memory, drive, PSU and cooler sensors. Only this class touches LHM types.</summary>
    public class LhmSource
    {
        object _computer;              // LibreHardwareMonitor.Hardware.Computer (kept as object so nothing loads early)
        public string State = "not started";
        bool _tried, _pawnThen; Part _open; readonly Turns _turns = new Turns();
        /// <summary>Among the values that are shown: ask all the hardware that has been opened, whatever its names are.</summary>
        public const string Every = "lhm:*";
        /// <summary>For the tests: an IList of IHardware instead of this PC's.</summary>
        public Func<object> Sim;

        public void Restart()
        {
            try { if (_computer != null) Close(); } catch { }
            _computer = null; _tried = false; _open = Part.None; _turns.Clear();
        }

        void Close() { ((LibreHardwareMonitor.Hardware.Computer)_computer).Close(); }

        void Load(Part need)
        {
            _tried = true;
            if (!Native.OnWindows) { State = "Windows only"; return; }
            if (!Embedded.HasLhm) { State = "missing"; return; }
            Embedded.Hook();
            _pawnThen = Pawn.Installed;
            Open(need);
        }

        /// <summary>The kinds of hardware that these values come from. Drives, fan controllers and power supplies are left in peace unless one of theirs is shown.</summary>
        public static Part PartsOf(IEnumerable<string> keys)
        {
            var p = Part.None;
            foreach (var k in keys) if (k != null && k.StartsWith("lhm:/", StringComparison.Ordinal))
            {
                int end = k.IndexOf('/', 5); string n = (end < 0 ? k.Substring(5) : k.Substring(5, end - 5)).ToLowerInvariant();
                p |= n.StartsWith("gpu") ? Part.Gpu | Part.Cpu : n.EndsWith("cpu") ? Part.Cpu : n == "ram" || n == "vram" || n == "memory" ? Part.Memory : n == "lpc" || n == "motherboard" ? Part.Board
                    : n == "nvme" || n == "ssd" || n == "hdd" ? Part.Storage : n == "battery" ? Part.Battery : Part.Controllers | Part.Psu;      // (graphics inside the processor are found through the processor)
            }
            return p;
        }

        void Open(Part need)
        {
            LibreHardwareMonitor.Hardware.Storage.StorageDevice.ThrottleInterval = TimeSpan.FromSeconds(4);
            var c = new LibreHardwareMonitor.Hardware.Computer { IsCpuEnabled = (need & Part.Cpu) != 0, IsGpuEnabled = (need & Part.Gpu) != 0 };
            c.Open();
            _computer = c; _open = need & (Part.Cpu | Part.Gpu);
            State = "on";
        }
        /// <summary>One more kind of hardware, the quick ones first. One at a time, so that what is there already goes on being shown.</summary>
        void More(Part need)
        {
            var c = (LibreHardwareMonitor.Hardware.Computer)_computer;
            foreach (Part p in new[] { Part.Cpu, Part.Gpu, Part.Memory, Part.Board, Part.Battery, Part.Storage, Part.Controllers, Part.Psu })
            {
                if ((need & p) == 0 || (_open & p) != 0) continue; _open |= p;
                try
                {
                    if (p == Part.Cpu) c.IsCpuEnabled = true; else if (p == Part.Gpu) c.IsGpuEnabled = true; else if (p == Part.Memory) c.IsMemoryEnabled = true; else if (p == Part.Board) c.IsMotherboardEnabled = true;
                    else if (p == Part.Battery) c.IsBatteryEnabled = true; else if (p == Part.Storage) c.IsStorageEnabled = true; else if (p == Part.Controllers) c.IsControllerEnabled = true; else c.IsPsuEnabled = true;
                }
                catch (Exception ex) { Program.Log(ex); }
                return;
            }
        }
        /// <summary>Not everything that is needed has been opened yet.</summary>
        public bool Looking { get; private set; }

        static readonly Dictionary<string, string[]> Types = new Dictionary<string, string[]> {
            { "Temperature", new[] { "temp", "°C" } }, { "Load", new[] { "usage", "%" } }, { "Clock", new[] { "clock", "MHz" } },
            { "Power", new[] { "power", "W" } }, { "Fan", new[] { "fan", "RPM" } }, { "Voltage", new[] { "voltage", "V" } },
            { "Current", new[] { "current", "A" } }, { "Data", new[] { "data", "GB" } }, { "SmallData", new[] { "data", "MB" } },
            { "Throughput", new[] { "rate", "MB/s" } }, { "Control", new[] { "usage", "%" } }, { "Level", new[] { "usage", "%" } },
            { "Frequency", new[] { "other", "Hz" } }, { "Flow", new[] { "other", "L/h" } }, { "Factor", new[] { "other", "" } },
            { "Energy", new[] { "other", "mWh" } }, { "TimeSpan", new[] { "other", "s" } }, { "Noise", new[] { "other", "dBA" } },
            { "Humidity", new[] { "usage", "%" } } };
        static readonly Dictionary<string, string> Devices = new Dictionary<string, string> {
            { "Cpu", "CPU" }, { "GpuNvidia", "GPU" }, { "GpuAmd", "GPU" }, { "GpuIntel", "GPU" }, { "Memory", "RAM" }, { "Storage", "Disk" },
            { "Motherboard", "Board" }, { "SuperIO", "Board" }, { "EmbeddedController", "Board" }, { "Cooler", "Cooler" }, { "Psu", "PSU" },
            { "Battery", "Battery" }, { "Network", "Net" } };

        /// <summary>Without the driver the processor answers with zeros (0 °C, 0 MHz, 1.55 V on every core).
        /// Those aren't readings – they become "no value", and the state says what's missing.</summary>
        public static string Sanitize(List<Metric> ms, bool admin, bool pawnInstalled)
        {
            var cpuTemps = ms.Where(m => m.Device == "CPU" && m.Kind == "temp").ToList();
            bool cpuOk = cpuTemps.Count == 0 || cpuTemps.Any(m => m.Value > 1);
            if (!cpuOk)
                foreach (var m in ms)
                    if ((m.Device == "CPU" && m.Kind != "usage") || m.Device == "Board")
                        m.Value = null;
            foreach (var m in ms)
                if (m.Kind == "temp" && m.Value.HasValue && m.Value <= 0) m.Value = null;          // 0 °C is never real
            int n = ms.Count;
            if (cpuOk) return $"on · {n} sensors";
            if (!admin) return $"on · {n} sensors · no admin rights (no CPU/board sensors)";
            if (!pawnInstalled) return $"on · {n} sensors · PawnIO driver missing (no CPU/board sensors)";
            return $"on · {n} sensors · driver not responding (no CPU/board sensors)";
        }

        public static Metric Convert(string group, string hwType, string stype, string name, string ident, float? v, float? mn, float? mx)
        {
            string[] ku; if (!Types.TryGetValue(stype, out ku)) ku = new[] { "other", "" };
            double? val = v, vmin = mn, vmax = mx;
            if (stype == "Throughput") { val /= 1048576.0; vmin /= 1048576.0; vmax /= 1048576.0; }
            if (val.HasValue && (double.IsNaN(val.Value) || Math.Abs(val.Value) > 1e12)) val = null;
            string dev; Devices.TryGetValue(hwType, out dev);
            return new Metric("lhm:" + ident, name, group, ku[0], val, ku[1], vmin, vmax, "lhm", dev ?? "");
        }

        static Part PartOf(LibreHardwareMonitor.Hardware.IHardware hw)
        {
            string t = hw.HardwareType.ToString();
            return t == "Cpu" ? Part.Cpu : t.StartsWith("Gpu") ? Part.Gpu : t == "Memory" ? Part.Memory : t == "Storage" ? Part.Storage : t == "Battery" ? Part.Battery : t == "Psu" ? Part.Psu : t == "Motherboard" || t == "SuperIO" ? Part.Board : Part.Controllers;
        }
        static void Update(LibreHardwareMonitor.Hardware.IHardware hw) { hw.Update(); foreach (var sub in hw.SubHardware) Update(sub); }
        static void Collect(LibreHardwareMonitor.Hardware.IHardware hw, string parent, List<Metric> outp)
        {
            string group = parent != null ? parent + " › " + hw.Name : hw.Name;
            foreach (var s in hw.Sensors)
                outp.Add(Convert(group, hw.HardwareType.ToString(), s.SensorType.ToString(), s.Name, s.Identifier.ToString(), s.Value, s.Min, s.Max));
            foreach (var sub in hw.SubHardware) Collect(sub, hw.Name, outp);
        }
        static IEnumerable<string> Ids(LibreHardwareMonitor.Hardware.IHardware hw) { yield return "lhm:" + hw.Identifier + "/"; foreach (var sub in hw.SubHardware) foreach (var i in Ids(sub)) yield return i; }

        /// <summary>Only what is shown is asked, and only when it is its turn; the rest keeps the value it had.</summary>
        List<Metric> ReadAll(HashSet<string> shown)
        {
            var outp = new List<Metric>(); var all = Sim != null ? (IList<LibreHardwareMonitor.Hardware.IHardware>)Sim() : ((LibreHardwareMonitor.Hardware.Computer)_computer).Hardware;
            foreach (var hw in all)
                try
                {
                    string id = hw.Identifier.ToString(); var ids = Ids(hw).ToList(); var mine = shown == null || shown.Contains(Every) ? null : shown.Where(k => ids.Any(i => k.StartsWith(i, StringComparison.Ordinal))).ToList();
                    if ((mine == null || mine.Count > 0) && _turns.Due(id, DateTime.UtcNow))
                    {
                        var part = PartOf(hw); bool live = mine != null && mine.Any(k => k.Contains("/throughput/") || k.Contains("/load/")); var w = System.Diagnostics.Stopwatch.StartNew();
                        try { Update(hw); } finally { _turns.Done(id, part, live, w.Elapsed.TotalMilliseconds, DateTime.UtcNow); }
                    }
                    Collect(hw, null, outp);
                }
                catch { }
            return outp;
        }

        // ---- a driver that doesn't answer ----
        // Another program can hold the bus for a moment, and at logon or right after it was installed the driver may not be there yet. A
        // moment's silence isn't shown, and after a longer one the sensors are opened again, three times. Only then is it said.
        readonly Dictionary<string, double> _last = new Dictionary<string, double>(); DateTime _goodAt = DateTime.MinValue, _badAt = DateTime.MaxValue, _again; int _tries;
        static readonly int[] Wait = { 12, 45, 180 };
        /// <summary>state: what Sanitize made of it. True: open everything again.</summary>
        public bool Silent(List<Metric> ms, ref string state, DateTime now)
        {
            bool bad = state.Contains("not responding");
            if (!bad)
            {
                if (!state.Contains("no CPU/board") && ms.Any(m => m.Device == "CPU" && m.Kind == "temp" && m.Value.HasValue)) { _goodAt = now; _badAt = DateTime.MaxValue; _tries = 0; _last.Clear(); foreach (var m in ms) if ((m.Device == "CPU" || m.Device == "Board") && m.Value.HasValue) _last[m.Key] = m.Value.Value; }
                return false;
            }
            if (_badAt == DateTime.MaxValue) { _badAt = now; _again = now.AddSeconds(Wait[Math.Min(_tries, Wait.Length - 1)]); }
            string ok = state.Substring(0, state.IndexOf("driver", StringComparison.Ordinal)).TrimEnd(' ', '·');
            if ((now - _goodAt).TotalSeconds < 10) { foreach (var m in ms) { double v; if (!m.Value.HasValue && _last.TryGetValue(m.Key, out v)) m.Value = v; } state = ok; return false; }
            if (_tries >= Wait.Length) return false;                       // it has been tried: say it
            state = ok + " · driver starting (no CPU/board sensors)";
            if (now < _again) return false; _tries++; _badAt = DateTime.MaxValue; return true;
        }

        /// <summary>shown: the values that are on the widget; null = all there are, for the list to choose from.</summary>
        public List<Metric> Read(HashSet<string> shown = null)
        {
            var need = shown == null ? Part.All : PartsOf(shown);
            if (Sim == null)
            {
                if (_computer == null)
                {
                    if (_tried) return new List<Metric>();
                    if (need == Part.None) { State = "on"; Looking = false; return new List<Metric>(); }      // only Windows' own values are shown: nothing to open
                    try { Load(need); } catch (Exception ex) { State = "error: " + ex.GetType().Name + ": " + ex.Message; _computer = null; }
                    if (_computer == null) { Looking = false; return new List<Metric>(); }
                }
                else More(need);
                Looking = (need & ~_open) != 0;
            }
            var outp = ReadAll(shown); bool pawn = Pawn.Installed;
            string st = Sanitize(outp, Native.IsAdmin, pawn);
            if (Silent(outp, ref st, DateTime.UtcNow) || (pawn && !_pawnThen && Sim == null && st.Contains("no CPU/board"))) { Restart(); _pawnThen = pawn; }      // (installed while this was running)
            State = st;
            return outp;
        }
    }

    /// <summary>Windows performance counters by their English names (works on Swedish Windows too).</summary>
    class Pdh
    {
        readonly IntPtr _q;
        readonly Dictionary<string, IntPtr> _c = new Dictionary<string, IntPtr>();
        public Pdh() { if (Native.PdhOpenQuery(null, IntPtr.Zero, out _q) != 0) throw new Exception("PDH unavailable"); }
        public bool Add(string name, string path)
        {
            IntPtr h;
            if (Native.PdhAddEnglishCounter(_q, path, IntPtr.Zero, out h) != 0) return false;
            _c[name] = h; return true;
        }
        public void Collect() => Native.PdhCollectQueryData(_q);
        const uint Fmt = 0x200 | 0x8000;     // double, no 100 % cap
        public double? Value(string name)
        {
            IntPtr h; if (!_c.TryGetValue(name, out h)) return null;
            Native.PDH_FMT_COUNTERVALUE v;
            return Native.PdhGetFormattedCounterValue(h, Fmt, IntPtr.Zero, out v) == 0 && (v.CStatus == 0 || v.CStatus == 1) ? v.doubleValue : (double?)null;
        }
        public double? Total(string name)
        {
            IntPtr h; if (!_c.TryGetValue(name, out h)) return null;
            int size = 0, count;
            Native.PdhGetFormattedCounterArray(h, Fmt, ref size, out count, IntPtr.Zero);
            if (size <= 0) return 0;
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (Native.PdhGetFormattedCounterArray(h, Fmt, ref size, out count, buf) != 0) return null;
                int step = Marshal.SizeOf(typeof(Native.PDH_FMT_COUNTERVALUE_ITEM));
                double sum = 0;
                for (int i = 0; i < count; i++)
                {
                    var it = (Native.PDH_FMT_COUNTERVALUE_ITEM)Marshal.PtrToStructure(buf + i * step, typeof(Native.PDH_FMT_COUNTERVALUE_ITEM));
                    if (it.FmtValue.CStatus == 0 || it.FmtValue.CStatus == 1) sum += it.FmtValue.doubleValue;
                }
                return sum;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
    }

    public class WindowsSource
    {
        Pdh _pdh;
        double? _base;
        ulong _idle, _kern, _user;
        long _rx = -1, _tx = -1;
        DateTime _netAt;

        bool _counters;
        /// <summary>Windows loads every program's counters for this. It can take many seconds on some PCs, so never on the window's thread.</summary>
        void Counters()
        {
            _counters = true;
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    if (k != null) _base = System.Convert.ToDouble(k.GetValue("~MHz"));
            }
            catch { }
            try
            {
                _pdh = new Pdh();
                _pdh.Add("perf", @"\Processor Information(_Total)\% Processor Performance");
                _pdh.Add("gpu3d", @"\GPU Engine(*engtype_3D)\Utilization Percentage");
                _pdh.Add("dread", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
                _pdh.Add("dwrite", @"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
                _pdh.Collect();
            }
            catch { _pdh = null; }
        }

        /// <summary>quick: only what Windows knows at once.</summary>
        public List<Metric> Read(bool quick = false)
        {
            var o = new List<Metric>();
            if (!Native.OnWindows) return ReadPortable(o);
            if (!quick && !_counters) Counters();
            const string cpu = "CPU (Windows)", mem = "Memory (Windows)", dsk = "Drives (Windows)", net = "Network (Windows)";
            try { _pdh?.Collect(); } catch { }
            FILETIME fi, fk, fu;
            if (Native.GetSystemTimes(out fi, out fk, out fu))
            {
                ulong di = fi.Value - _idle, dk = fk.Value - _kern, du = fu.Value - _user;
                if (_kern != 0 && dk + du > 0) o.Add(new Metric("sys:cpu.usage", "CPU load", cpu, "usage", Math.Max(0, Math.Min(100, (1 - di / (double)(dk + du)) * 100)), "%", source: "windows"));
                _idle = fi.Value; _kern = fk.Value; _user = fu.Value;
            }
            var perf = _pdh?.Value("perf");
            if (perf.HasValue && _base.HasValue && perf > 0) o.Add(new Metric("sys:cpu.clock", "CPU clock", cpu, "clock", _base * perf / 100, "MHz", source: "windows"));
            var g = _pdh?.Total("gpu3d");
            if (g.HasValue) o.Add(new Metric("sys:gpu.usage", "GPU load (3D)", "GPU (Windows)", "usage", Math.Min(100, g.Value), "%", source: "windows"));
            var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (Native.GlobalMemoryStatusEx(ref ms))
            {
                o.Add(new Metric("sys:ram.pct", "Memory used", mem, "usage", ms.dwMemoryLoad, "%", source: "windows"));
                o.Add(new Metric("sys:ram.used", "Memory used", mem, "data", (ms.ullTotalPhys - ms.ullAvailPhys) / 1073741824.0, "GB", 0, ms.ullTotalPhys / 1073741824.0, "windows"));
            }
            Drives(o, dsk);
            var dr = _pdh?.Value("dread"); var dw = _pdh?.Value("dwrite");
            if (dr.HasValue) o.Add(new Metric("sys:disk.read", "Disk read", dsk, "rate", dr / 1048576.0, "MB/s", source: "windows"));
            if (dw.HasValue) o.Add(new Metric("sys:disk.write", "Disk write", dsk, "rate", dw / 1048576.0, "MB/s", source: "windows"));
            Network(o, net);
            try
            {
                var ps = System.Windows.Forms.SystemInformation.PowerStatus;
                if (ps.BatteryChargeStatus != System.Windows.Forms.BatteryChargeStatus.NoSystemBattery && ps.BatteryLifePercent <= 1)
                    o.Add(new Metric("sys:battery", "Battery", "Battery (Windows)", "usage", Math.Round(ps.BatteryLifePercent * 100), "%", source: "windows"));
            }
            catch { }
            return o;
        }

        List<Metric> ReadPortable(List<Metric> o)       // for previews/tests on other systems
        {
            Drives(o, "Drives (Windows)");
            Network(o, "Network (Windows)");
            return o;
        }

        List<Metric> _drives; DateTime _drivesAt;
        /// <summary>How full they are changes slowly, and asking can wake a drive that sleeps: every ten seconds.</summary>
        void Drives(List<Metric> o, string dsk)
        {
            if (_drives == null || (DateTime.UtcNow - _drivesAt).TotalSeconds >= 10) { _drives = new List<Metric>(); ReadDrives(_drives, dsk); _drivesAt = DateTime.UtcNow; }
            o.AddRange(_drives);
        }
        static void ReadDrives(List<Metric> o, string dsk)
        {
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize <= 0) continue;
                    string letter = d.Name.TrimEnd('\\', '/');
                    if (letter == "") letter = "/";
                    string tag = new string(letter.Where(char.IsLetterOrDigit).ToArray());
                    if (tag == "") tag = "root";
                    if (!Native.OnWindows && tag != "root") continue;
                    double total = d.TotalSize, free = d.AvailableFreeSpace;
                    o.Add(new Metric($"sys:disk.{tag}.pct", letter + " used", dsk, "usage", (total - free) * 100 / total, "%", source: "windows"));
                    o.Add(new Metric($"sys:disk.{tag}.free", letter + " free", dsk, "data", free / 1073741824.0, "GB", 0, total / 1073741824.0, "windows"));
                }
                catch { }
            }
        }

        void Network(List<Metric> o, string net)
        {
            long rx = 0, tx = 0;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var s = ni.GetIPStatistics();
                    rx += s.BytesReceived; tx += s.BytesSent;
                }
            }
            catch { return; }
            var now = DateTime.UtcNow;
            if (_rx >= 0)
            {
                double dt = Math.Max(0.001, (now - _netAt).TotalSeconds);
                o.Add(new Metric("sys:net.down", "Download", net, "rate", Math.Max(0, (rx - _rx) / dt / 1048576.0), "MB/s", source: "windows"));
                o.Add(new Metric("sys:net.up", "Upload", net, "rate", Math.Max(0, (tx - _tx) / dt / 1048576.0), "MB/s", source: "windows"));
            }
            _rx = rx; _tx = tx; _netAt = now;
        }
    }

    public class SensorHub
    {
        public WindowsSource Windows;
        public readonly LhmSource Lhm = new LhmSource();
        public Dictionary<string, string> Status = new Dictionary<string, string>();
        public readonly object Lock = new object();
        /// <summary>The values that the widget shows; null = all there are (while the list to choose from is open).</summary>
        public volatile HashSet<string> Shown = new HashSet<string>();
        /// <summary>Values that something else wants too (the in-game overlay), whether the widget shows them or not.</summary>
        public volatile HashSet<string> Also;
        bool _begun; Dictionary<string, Metric> _last; DateTime _lastAt;

        /// <summary>What was read just now, or a new reading when that is older.</summary>
        public Dictionary<string, Metric> Latest(int ms) { lock (Lock) { if (_last != null && (DateTime.UtcNow - _lastAt).TotalMilliseconds < ms) return _last; } return ReadAll(); }
        HashSet<string> Wanted() { var a = Also; var s = Shown; if (s == null || a == null) return s; s = new HashSet<string>(s); s.UnionWith(a); return s; }

        public virtual Dictionary<string, Metric> ReadAll()
        {
            lock (Lock)
            {
                var m = new Dictionary<string, Metric>();
                var st = new Dictionary<string, string>(); bool first = !_begun; _begun = true;
                if (Windows == null) Windows = new WindowsSource();
                if (first) Lhm.State = "starting";                         // what Windows knows is shown at once; the sensors take their time
                else try { foreach (var x in Lhm.Read(Wanted())) m[x.Key] = x; } catch (Exception ex) { Lhm.State = "error: " + ex.Message; }
                st["lhm"] = Lhm.State;
                st["looking"] = !first && Lhm.Looking ? "yes" : "no";
                st["admin"] = Native.IsAdmin ? "yes" : "no";
                st["pawnio"] = Pawn.Installed ? "yes" : "no";
                try { var w = Windows.Read(first); foreach (var x in w) m[x.Key] = x; st["windows"] = w.Count + " readings"; }
                catch (Exception ex) { st["windows"] = "error: " + ex.Message; }
                Status = st; _last = m; _lastAt = DateTime.UtcNow;
                return m;
            }
        }
    }
}
