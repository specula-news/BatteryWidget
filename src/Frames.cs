// Frames.cs – how many pictures a second a game shows. Windows notes every picture that a program hands over (event tracing, the same
// notes that PresentMon reads); this counts them. Nothing goes into the game and its memory isn't read.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace BatteryWidget
{
    /// <summary>The pictures of each program, by the time they were handed over.</summary>
    public class FrameCounter
    {
        /// <summary>Who noted it: DirectX 10-12, DirectX 9, or the kernel (everything, also Vulkan and OpenGL).</summary>
        public enum By { Dxgi, D3d9, Kernel }
        class Ring { public readonly long[] T = new long[Size]; public long N; public long Newest => T[(N - 1) % Size]; }
        const int Size = 8192, Programs = 200;
        readonly Dictionary<long, Ring> _all = new Dictionary<long, Ring>();
        readonly long _second;
        public FrameCounter(long ticksPerSecond) { _second = ticksPerSecond; }

        public void Frame(int pid, By by, long at)
        {
            long id = ((long)pid << 2) | (long)by;
            lock (_all)
            {
                Ring r;
                if (!_all.TryGetValue(id, out r)) { if (_all.Count >= Programs) _all.Clear(); _all[id] = r = new Ring(); }
                if (r.N > 0 && at <= r.Newest) return;                     // notes of two processors can come in the wrong order
                r.T[r.N++ % Size] = at;
            }
        }
        public void Clear() { lock (_all) _all.Clear(); }

        /// <summary>Pictures a second over the newest second of this program; null when it shows none. The notes come up to a second late.</summary>
        public double? Fps(int pid, long now)
        {
            double low; return Fps(pid, now, out low);
        }
        /// <summary>low: the pace of the slowest one in a hundred, over up to half a minute ("1 % low"); 0 when there aren't enough yet.</summary>
        public double? Fps(int pid, long now, out double low)
        {
            low = 0;
            lock (_all)
            {
                Ring best = null; double fps = 0;
                foreach (By by in new[] { By.Dxgi, By.D3d9, By.Kernel })
                {
                    Ring r; if (!_all.TryGetValue(((long)pid << 2) | (long)by, out r) || now - r.Newest > _second * 5 / 2) continue;
                    double f = Pace(r); if (f > fps) { best = r; fps = f; }
                    if (best != null && by == By.D3d9) break;              // the kernel notes those too, some of them twice
                }
                if (best == null) return null;
                low = Low(best); return fps;
            }
        }

        double Pace(Ring r)
        {
            long newest = r.Newest, first = newest; int n = 0;
            for (long i = r.N - 1; i >= 0 && i > r.N - Size; i--) { long t = r.T[i % Size]; if (newest - t > _second) break; first = t; n++; }
            return n < 2 || first == newest ? 0 : (n - 1) * (double)_second / (newest - first);
        }

        /// <summary>How long the pictures of the last seconds took, in ms, old to new: the longest one in each of so many equal parts. null: too few.</summary>
        public double[] Graph(int pid, int seconds = 8, int parts = 80)
        {
            lock (_all)
            {
                Ring r = null; foreach (By by in new[] { By.Dxgi, By.D3d9, By.Kernel }) { Ring x; if (_all.TryGetValue(((long)pid << 2) | (long)by, out x) && (r == null || x.Newest > r.Newest + _second)) r = x; }
                if (r == null || r.N < 20) return null; long from = r.Newest - _second * seconds, after = r.Newest; var ms = new double[parts];
                for (long i = r.N - 2; i >= 0 && i > r.N - Size; i--) { long t = r.T[i % Size]; if (after <= from) break; int k = (int)Math.Min(parts - 1, Math.Max(0, (after - from) * parts / (_second * seconds))); ms[k] = Math.Max(ms[k], (after - t) * 1000.0 / _second); after = t; }
                for (int i = parts - 2; i >= 0; i--) if (ms[i] == 0) ms[i] = ms[i + 1];      // (fewer pictures than parts, or the game is young)
                return ms;
            }
        }

        double Low(Ring r)
        {
            var ms = new List<long>(); long after = r.Newest;
            for (long i = r.N - 2; i >= 0 && i > r.N - Size && r.Newest - r.T[i % Size] < _second * 30; i--) { long t = r.T[i % Size]; if (after - t < _second * 2) ms.Add(after - t); after = t; }     // (longer: it was away, not slow)
            if (ms.Count < 200) return 0;
            ms.Sort(); int k = Math.Max(1, ms.Count / 100); double sum = 0; for (int i = ms.Count - k; i < ms.Count; i++) sum += ms[i];
            return sum > 0 ? _second * (double)k / sum : 0;
        }
    }

    /// <summary>Windows' notes about pictures, as they come. Needs an administrator (or the group "Performance Log Users").</summary>
    public class FrameWatch : IDisposable
    {
        const string Name = "BatteryWidget frames";
        public readonly FrameCounter Counter = new FrameCounter(Stopwatch.Frequency);
        /// <summary>"" while it runs; else why not: "admin", or Windows' number.</summary>
        public string Trouble { get; private set; } = "off";
        public bool On { get; private set; }

        static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3d9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9"), Kernel = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        delegate void OnEvent(IntPtr record);
        OnEvent _hear;                                                     // held here: Windows only has its address
        ulong _session; Thread _reader; volatile bool _stop; int _run;

        // ---- advapi32; the layouts of 64-bit Windows, by offset (evntrace.h, evntcons.h) ----
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern uint StartTraceW(out ulong session, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern uint ControlTraceW(ulong session, string name, IntPtr props, uint what);
        [DllImport("advapi32.dll", ExactSpelling = true)] static extern uint EnableTraceEx2(ulong session, ref Guid provider, uint what, byte level, ulong any, ulong all, uint timeout, IntPtr more);
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)] static extern ulong OpenTraceW(IntPtr log);
        [DllImport("advapi32.dll", ExactSpelling = true)] static extern uint ProcessTrace(ulong[] traces, uint n, IntPtr from, IntPtr to);
        [DllImport("advapi32.dll", ExactSpelling = true)] static extern uint CloseTrace(ulong trace);
        const uint Stop1 = 1, Flush3 = 3, AlreadyThere = 183, Denied = 5;

        class Mem : IDisposable
        {
            public readonly IntPtr P;
            public Mem(int size) { P = Marshal.AllocHGlobal(size); for (int i = 0; i < size; i++) Marshal.WriteByte(P, i, 0); }
            public Mem I(int at, int v) { Marshal.WriteInt32(P, at, v); return this; }
            public Mem U(int at, uint v) => I(at, unchecked((int)v));
            public Mem Ptr(int at, IntPtr v) { Marshal.WriteIntPtr(P, at, v); return this; }
            public Mem S(int at, short v) { Marshal.WriteInt16(P, at, v); return this; }
            public Mem B(int at, byte v) { Marshal.WriteByte(P, at, v); return this; }
            public void Dispose() => Marshal.FreeHGlobal(P);
        }
        const int PropSize = 120 + 2048;
        static Mem Props() => new Mem(PropSize).I(0, PropSize).I(40, 1).U(44, 0x00020000)       // EVENT_TRACE_PROPERTIES: size, the clock of Stopwatch, "traced"
            .I(48, 64).I(52, 16).I(56, 128).U(64, 0x00000100).I(68, 1).I(116, 120);              // 64 KB buffers, 16 to 128; real time; at the latest every second; where the name goes

        public bool Start()
        {
            if (On) return true;
            if (!Native.OnWindows || IntPtr.Size != 8) { Trouble = "64-bit Windows only"; return false; }
            try
            {
                uint err = AlreadyThere;
                for (int i = 0; i < 10 && err == AlreadyThere; i++)        // one that was left behind by a crash: Windows keeps it
                    using (var p = Props())
                    {
                        err = StartTraceW(out _session, Name, p.P);
                        if (err == AlreadyThere) { Control(Stop1); Thread.Sleep(80); }
                    }
                if (err != 0) { Trouble = err == Denied ? "admin" : "Windows said " + err; return false; }
                uint a = Enable(Dxgi, 0x8000000000000002, 42, 55), b = Enable(D3d9, 0x8000000000000002, 1), c = Enable(Kernel, Environment.OSVersion.Version.Build >= 22000 ? 0x8000001UL : 1UL, 184);
                if (a != 0 && b != 0 && c != 0) { Control(Stop1); Trouble = "Windows said " + a; return false; }
                _stop = false; if (_hear == null) _hear = Hear; int run = ++_run;
                ulong trace;
                using (var log = new Mem(448))                             // EVENT_TRACE_LOGFILEW
                {
                    IntPtr n = Marshal.StringToHGlobalUni(Name);
                    try { log.Ptr(8, n).U(28, 0x00000100 | 0x10000000 | 0x00001000).Ptr(424, Marshal.GetFunctionPointerForDelegate(_hear)); trace = OpenTraceW(log.P); }
                    finally { Marshal.FreeHGlobal(n); }
                }
                if (trace == ulong.MaxValue) { uint e = (uint)Marshal.GetLastWin32Error(); Control(Stop1); Trouble = "Windows said " + e; return false; }
                On = true; Trouble = "";
                _reader = new Thread(() => { try { ProcessTrace(new[] { trace }, 1, IntPtr.Zero, IntPtr.Zero); CloseTrace(trace); } catch { } if (run == _run) On = false; }) { IsBackground = true, Name = "frames", Priority = ThreadPriority.BelowNormal };
                _reader.Start();
                return true;
            }
            catch (Exception ex) { Trouble = ex.GetType().Name; return false; }
        }

        uint Enable(Guid provider, ulong words, params short[] ids)
        {
            int size = 4 + 2 * ids.Length;                                 // only these notes, please: the kernel writes thousands of others
            using (var f = new Mem(size).B(0, 1).S(2, (short)ids.Length)) using (var d = new Mem(16)) using (var more = new Mem(48))
            {
                for (int i = 0; i < ids.Length; i++) f.S(4 + 2 * i, ids[i]);
                Marshal.WriteInt64(d.P, 0, f.P.ToInt64()); d.I(8, size).U(12, 0x80000200);
                more.I(0, 2).Ptr(32, d.P).I(40, 1);
                return EnableTraceEx2(_session, ref provider, 1, 5, words, 0, 0, more.P);
            }
        }

        static uint Control(uint what) { using (var p = Props()) return ControlTraceW(0, Name, p.P, what); }

        void Hear(IntPtr r)
        {
            try
            {
                if (_stop) return;
                int id = (ushort)Marshal.ReadInt16(r, 40), first = Marshal.ReadInt32(r, 24); FrameCounter.By by;
                if (first == unchecked((int)0xCA11C036))
                {
                    by = FrameCounter.By.Dxgi; if (id != 42 && id != 55) return;
                    int at = (Marshal.ReadInt16(r, 4) & 0x20) != 0 ? 4 : 8, len = (ushort)Marshal.ReadInt16(r, 86);
                    if (len >= at + 4 && (Marshal.ReadInt32(Marshal.ReadIntPtr(r, 96), at) & 1) != 0) return;       // "would you take a picture?" isn't one
                }
                else if (first == 0x783ACA0A) { by = FrameCounter.By.D3d9; if (id != 1) return; }
                else if (first == unchecked((int)0x802EC45A)) { by = FrameCounter.By.Kernel; if (id != 184) return; }
                else return;
                Counter.Frame(Marshal.ReadInt32(r, 12), by, Marshal.ReadInt64(r, 16));
            }
            catch { }
        }

        /// <summary>What Windows has noted so far, now rather than in a second.</summary>
        public void Hurry() { if (On) try { Control(Flush3); } catch { } }

        public void Dispose()
        {
            if (!On && Trouble != "") return;
            _stop = true; Trouble = "off";
            try { Control(Stop1); } catch { }
            On = false; Counter.Clear();
        }
    }
}
