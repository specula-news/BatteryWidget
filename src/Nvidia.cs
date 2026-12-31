// Nvidia.cs – the NVIDIA driver's own library (nvml.dll, the one behind nvidia-smi): reading the card, and its clocks, power and heat limits.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace BatteryWidget
{
    /// <summary>What the card does now. NaN: it didn't say.</summary>
    public class CardNow { public double Temp = double.NaN, Load = double.NaN, Clock = double.NaN, MemClock = double.NaN, Watts = double.NaN, Fan = double.NaN, MemUsed = double.NaN, MemTotal = double.NaN; }

    /// <summary>Settings of a card. Core and Mem in MHz more than standard, Power in % of standard, Temp in °C, Fan in % (null: the card decides).</summary>
    public class Tune
    {
        public int Core, Mem, Power = 100, Temp; public int? Fan;
        public Tune Copy() => (Tune)MemberwiseClone();
        public bool Same(Tune o) => o != null && Core == o.Core && Mem == o.Mem && Power == o.Power && Temp == o.Temp && Fan == o.Fan;
        public Dictionary<string, object> Save() => new Dictionary<string, object> { { "core", Core }, { "mem", Mem }, { "power", Power }, { "temp", Temp }, { "fan", Fan } };
        public static Tune Load(object o)
        {
            var d = o as Dictionary<string, object>; if (d == null) return null;
            Func<string, double, int> n = (k, def) => (int)Math.Round(Cfg.N(d, k) ?? def); double? fan = Cfg.N(d, "fan");
            return new Tune { Core = n("core", 0), Mem = n("mem", 0), Power = n("power", 100), Temp = n("temp", 0), Fan = fan.HasValue ? (int?)Math.Round(fan.Value) : null };
        }
        static string Plus(int v) => (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v);
        public string Say() => $"core {Plus(Core)} MHz, memory {Plus(Mem)} MHz, power {Power} %" + (Temp > 0 ? $", {Temp} °C" : "") + (Fan.HasValue ? $", fan {Fan} %" : ", fan automatic");
    }

    /// <summary>How far each setting goes on this card. Min == Max: it can't be changed.</summary>
    public class Range { public int Min, Max, Usual; public bool Can => Max > Min; public int In(int v) => Math.Max(Min, Math.Min(Max, v)); }

    public interface ICard
    {
        string Name { get; }
        CardNow Read();
        Range Core { get; } Range Mem { get; } Range Power { get; } Range Temp { get; } Range Fan { get; }
        /// <summary>As the card is set now, whoever did that.</summary>
        Tune Set();
        /// <summary>Changes the card; what didn't work, in words ("" = everything did).</summary>
        string Apply(Tune t);
    }

    public class NvCard : ICard
    {
        static class Nvml                                                   // System32: the driver's, never one that lies next to this program
        {
            [StructLayout(LayoutKind.Sequential)] public struct Offset { public uint Version; public int Clock, State, MHz, Min, Max; }
            [StructLayout(LayoutKind.Sequential)] public struct Busy { public uint Gpu, Memory; }
            [StructLayout(LayoutKind.Sequential)] public struct Memory { public ulong Total, Free, Used; }
            const string D = "nvml.dll"; const DllImportSearchPath S = DllImportSearchPath.System32;
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlInit_v2();
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetCount_v2(out uint n);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr dev);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetName(IntPtr dev, byte[] name, uint len);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetTemperature(IntPtr dev, int sensor, out uint c);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetUtilizationRates(IntPtr dev, out Busy b);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetClockInfo(IntPtr dev, int clock, out uint mhz);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetPowerUsage(IntPtr dev, out uint mw);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetFanSpeed(IntPtr dev, out uint pct);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetMemoryInfo(IntPtr dev, out Memory m);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetClockOffsets(IntPtr dev, ref Offset o);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceSetClockOffsets(IntPtr dev, ref Offset o);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetPowerManagementLimit(IntPtr dev, out uint mw);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr dev, out uint mw);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetPowerManagementLimitConstraints(IntPtr dev, out uint min, out uint max);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceSetPowerManagementLimit(IntPtr dev, uint mw);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetTemperatureThreshold(IntPtr dev, int which, out uint c);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceSetTemperatureThreshold(IntPtr dev, int which, ref int c);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetNumFans(IntPtr dev, out uint n);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetMinMaxFanSpeed(IntPtr dev, out uint min, out uint max);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetFanControlPolicy_v2(IntPtr dev, uint fan, out int policy);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceGetTargetFanSpeed(IntPtr dev, uint fan, out uint pct);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceSetFanSpeed_v2(IntPtr dev, uint fan, uint pct);
            [DllImport(D), DefaultDllImportSearchPaths(S)] public static extern int nvmlDeviceSetDefaultFanSpeed_v2(IntPtr dev, uint fan);
        }
        const int Graphics = 0, Memory = 2, TargetMin = 4, TargetNow = 5, TargetMax = 6, NoRights = 4;
        const uint OffsetV1 = 24 | 1 << 24;                                // its size and the version
        /// <summary>The driver counts the memory's offset double: +2600 there is +1300 in clock speed, what Afterburner shows too.</summary>
        const int MemTwice = 2;

        IntPtr _dev; int _fans; uint _usualMw;
        public string Name { get; private set; }
        public Range Core { get; private set; } public Range Mem { get; private set; } public Range Power { get; private set; } public Range Temp { get; private set; } public Range Fan { get; private set; }

        /// <summary>A function that this driver doesn't have counts as "no".</summary>
        static int Try(Func<int> f) { try { return f(); } catch (EntryPointNotFoundException) { return 13; } }

        /// <summary>The first NVIDIA card; null and the reason when there is none.</summary>
        public static NvCard Open(out string why)
        {
            why = null;
            try
            {
                int rc = Nvml.nvmlInit_v2(); if (rc != 0) { why = "The NVIDIA driver doesn't answer (" + rc + ")."; return null; }
                uint n; IntPtr d; if (Nvml.nvmlDeviceGetCount_v2(out n) != 0 || n == 0 || Nvml.nvmlDeviceGetHandleByIndex_v2(0, out d) != 0) { why = "No NVIDIA card was found."; return null; }
                var c = new NvCard { _dev = d }; c.Learn(); return c;
            }
            catch (DllNotFoundException) { why = "Only for NVIDIA cards: no NVIDIA driver was found."; }
            catch (Exception ex) { why = "The NVIDIA driver is too old for this (" + ex.GetType().Name + ")."; }
            return null;
        }

        void Learn()
        {
            var b = new byte[96]; Nvml.nvmlDeviceGetName(_dev, b, (uint)b.Length); int z = Array.IndexOf(b, (byte)0); Name = Encoding.ASCII.GetString(b, 0, z < 0 ? b.Length : z);
            var o = Off(Graphics); Core = o == null ? new Range() : new Range { Min = o.Value.Min, Max = o.Value.Max };
            o = Off(Memory); Mem = o == null ? new Range() : new Range { Min = o.Value.Min / MemTwice, Max = o.Value.Max / MemTwice };
            uint lo, hi; Power = new Range { Min = 100, Max = 100, Usual = 100 };
            if (Try(() => Nvml.nvmlDeviceGetPowerManagementDefaultLimit(_dev, out _usualMw)) == 0 && _usualMw > 0)
            {
                uint l = 0, h = 0;
                if (Try(() => Nvml.nvmlDeviceGetPowerManagementLimitConstraints(_dev, out l, out h)) == 0 && h > l) Power = new Range { Min = (int)Math.Ceiling(l * 100.0 / _usualMw), Max = (int)Math.Floor(h * 100.0 / _usualMw), Usual = 100 };
            }
            lo = hi = 0; Temp = new Range();
            if (Try(() => Nvml.nvmlDeviceGetTemperatureThreshold(_dev, TargetMin, out lo)) == 0 && Try(() => Nvml.nvmlDeviceGetTemperatureThreshold(_dev, TargetMax, out hi)) == 0 && hi > lo && lo >= 30 && hi <= 110)
            {
                int usual = NvApi.UsualTarget(); Temp = new Range { Min = (int)lo, Max = (int)hi, Usual = usual >= lo && usual <= hi ? usual : Math.Min(83, (int)hi) };
            }
            uint f = 0; Fan = new Range(); lo = hi = 0;
            if (Try(() => Nvml.nvmlDeviceGetNumFans(_dev, out f)) == 0 && f > 0 && Try(() => Nvml.nvmlDeviceGetMinMaxFanSpeed(_dev, out lo, out hi)) == 0 && hi > lo) { _fans = (int)f; Fan = new Range { Min = (int)lo, Max = (int)Math.Min(100, hi) }; }
        }

        Nvml.Offset? Off(int clock)
        {
            var o = new Nvml.Offset { Version = OffsetV1, Clock = clock };
            return Try(() => Nvml.nvmlDeviceGetClockOffsets(_dev, ref o)) == 0 ? o : (Nvml.Offset?)null;
        }
        int Off(int clock, int mhz) { var o = new Nvml.Offset { Version = OffsetV1, Clock = clock, MHz = mhz }; return Try(() => Nvml.nvmlDeviceSetClockOffsets(_dev, ref o)); }

        public CardNow Read()
        {
            var r = new CardNow(); uint v; Nvml.Busy b; Nvml.Memory m;
            if (Nvml.nvmlDeviceGetTemperature(_dev, 0, out v) == 0) r.Temp = v;
            if (Nvml.nvmlDeviceGetUtilizationRates(_dev, out b) == 0) r.Load = b.Gpu;
            if (Nvml.nvmlDeviceGetClockInfo(_dev, Graphics, out v) == 0) r.Clock = v;
            if (Nvml.nvmlDeviceGetClockInfo(_dev, Memory, out v) == 0) r.MemClock = v;
            if (Nvml.nvmlDeviceGetPowerUsage(_dev, out v) == 0) r.Watts = v / 1000.0;
            if (Nvml.nvmlDeviceGetFanSpeed(_dev, out v) == 0) r.Fan = v;
            if (Nvml.nvmlDeviceGetMemoryInfo(_dev, out m) == 0) { r.MemUsed = m.Used / 1073741824.0; r.MemTotal = m.Total / 1073741824.0; }
            return r;
        }

        public Tune Set()
        {
            var t = new Tune(); uint v = 0; var o = Off(Graphics); if (o != null) t.Core = o.Value.MHz;
            o = Off(Memory); if (o != null) t.Mem = o.Value.MHz / MemTwice;
            if (_usualMw > 0 && Try(() => Nvml.nvmlDeviceGetPowerManagementLimit(_dev, out v)) == 0) t.Power = (int)Math.Round(v * 100.0 / _usualMw);
            if (Temp.Can && Try(() => Nvml.nvmlDeviceGetTemperatureThreshold(_dev, TargetNow, out v)) == 0) t.Temp = (int)v;
            int policy = 0; if (_fans > 0 && Try(() => Nvml.nvmlDeviceGetFanControlPolicy_v2(_dev, 0, out policy)) == 0 && policy == 1 && Try(() => Nvml.nvmlDeviceGetTargetFanSpeed(_dev, 0, out v)) == 0) t.Fan = (int)v;
            return t;
        }

        public string Apply(Tune t)
        {
            var no = new List<string>(); Action<string, int> ask = (what, rc) => { if (rc != 0) no.Add(what + (rc == NoRights ? " (needs administrator rights)" : rc == 3 || rc == 13 ? " (this driver doesn't allow it)" : " (the driver said " + rc + ")")); };
            var was = Set();
            // The limits first: with more speed the card shouldn't run into the old ones.
            if (Power.Can && t.Power != was.Power) ask("power limit", Try(() => Nvml.nvmlDeviceSetPowerManagementLimit(_dev, t.Power == 100 ? _usualMw : (uint)Math.Round(_usualMw * (Power.In(t.Power) / 100.0)))));
            if (Temp.Can && t.Temp > 0 && t.Temp != was.Temp) { int c = Temp.In(t.Temp); ask("temperature limit", Try(() => Nvml.nvmlDeviceSetTemperatureThreshold(_dev, TargetNow, ref c))); }
            if (Core.Can && t.Core != was.Core) ask("core clock", Off(Graphics, Core.In(t.Core)));
            if (Mem.Can && t.Mem != was.Mem) ask("memory clock", Off(Memory, Mem.In(t.Mem) * MemTwice));
            if (_fans > 0 && t.Fan != was.Fan)
            {
                int rc = 0; for (uint i = 0; i < _fans && rc == 0; i++) { uint f = i; rc = t.Fan.HasValue ? Try(() => Nvml.nvmlDeviceSetFanSpeed_v2(_dev, f, (uint)Fan.In(t.Fan.Value))) : Try(() => Nvml.nvmlDeviceSetDefaultFanSpeed_v2(_dev, f)); }
                ask("fan", rc);
            }
            if (no.Count == 0)                                             // it said yes: is it so?
            {
                var now = Set();
                if (Core.Can && now.Core != Core.In(t.Core) && Off(Graphics, Core.In(t.Core)) == 0) now = Set();      // (some drivers set the core back when the memory is set)
                if (Core.Can && now.Core != Core.In(t.Core)) no.Add("core clock (it stayed at " + now.Core + ")");
                if (Mem.Can && now.Mem != Mem.In(t.Mem)) no.Add("memory clock (it stayed at " + now.Mem + ")");
                if (Power.Can && Math.Abs(now.Power - Power.In(t.Power)) > 1) no.Add("power limit (it stayed at " + now.Power + " %)");
                if (Temp.Can && t.Temp > 0 && Math.Abs(now.Temp - Temp.In(t.Temp)) > 1) no.Add("temperature limit (it stayed at " + now.Temp + " °C)");
            }
            return string.Join(", ", no);
        }
    }

    /// <summary>One thing nvml.dll doesn't say: the temperature limit the card came with. Only read, never set.</summary>
    static class NvApi
    {
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr Ask(uint id);
        delegate int Plain(); delegate int Cards([Out] IntPtr[] cards, out int n); delegate int Get(IntPtr card, [In, Out] byte[] data);
        static T F<T>(uint id) where T : class { var p = Ask(id); return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T)); }
        public static int UsualTarget()
        {
            try
            {
                if (!Native.OnWindows || IntPtr.Size != 8 || F<Plain>(0x0150E828)?.Invoke() != 0) return 0;
                var cards = new IntPtr[64]; int n; var list = F<Cards>(0xE5AC921F); if (list == null || list(cards, out n) != 0 || n < 1) return 0;
                var b = new byte[104]; BitConverter.GetBytes(104 | 2 << 16).CopyTo(b, 0); var info = F<Get>(0x0D258BB5);
                if (info == null || info(cards[0], b) != 0 || b[4] < 1) return 0;
                return BitConverter.ToInt32(b, 8 + 12) >> 8;               // the first limit: who, ?, lowest, usual, highest, ? – in 1/256 °C
            }
            catch { return 0; }
        }
    }
}
