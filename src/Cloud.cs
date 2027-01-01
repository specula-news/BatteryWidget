// Cloud.cs – whole sets of settings that everybody can use: yours under your name, and what the others put there. They are kept on the
// server of the streaming page, in the same room as its chat and sealed like it. Everybody can write there, so nothing in a set is
// trusted: only the settings named below are taken over, and only with values that the menus could have given them.
// What never goes along: your devices, where you are, the address of your streaming page, and where the widgets lie.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace BatteryWidget
{
    /// <summary>One set: part of the program ("battery", "system"…) → its settings. Card and Tune: an overclock that goes with it, and for which card.</summary>
    public class CloudSet
    {
        public string Doc, Dev, By, Card; public double At; public bool Mine; public Tune Tune;
        public Dictionary<string, object> S = new Dictionary<string, object>();
        public Dictionary<string, object> Part(string k) => S.ContainsKey(k) ? S[k] as Dictionary<string, object> : null;
        public DateTime Time => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(At).ToLocalTime();
        public static string Short(string card) => Regex.Replace(card ?? "", "NVIDIA |GeForce ", "").Trim();
    }

    /// <summary>Which settings go along, and what they may be.</summary>
    public static class CloudRules
    {
        /// <summary>Not a value this setting can have.</summary>
        public static readonly object No = new object();
        delegate object Rule(object v);
        static double? Number(object v) { if (v == null || v is bool || v is string) return null; try { double d = Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture); return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d; } catch { return null; } }
        static readonly Rule Yes = v => v is bool ? v : No;
        static Rule Num(double min, double max) => v => { var d = Number(v); return d == null ? No : Math.Max(min, Math.Min(max, d.Value)); };
        static Rule Whole(int min, int max) => v => { var d = Number(v); return d == null ? No : (object)(int)Math.Round(Math.Max(min, Math.Min(max, d.Value))); };
        static Rule One(params string[] all) => v => v is string s && all.Contains(s) ? v : No;
        static readonly Rule Color = v => v is string s && Regex.IsMatch(s, "^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$") ? v : No;
        static Rule OrNone(Rule r) => v => v == null || v is string s && s == "" ? null : r(v);
        static Rule Text(int most) => v => v is string s ? Clean(s, most) : No;
        static Rule Each(int most, Rule r) => v =>
        {
            var d = v as Dictionary<string, object>; if (d == null) return No; var o = new Dictionary<string, object>();
            foreach (var x in d.Take(most)) { var y = r(x.Value); if (Regex.IsMatch(x.Key, "^[a-z]{1,16}$") && y != No && y != null) o[x.Key] = y; }
            return o;
        };
        public static string Clean(string s, int most) { s = new string((s ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c) && (c < '\u202a' || c > '\u202e') && (c < '\u2066' || c > '\u2069')).ToArray()).Trim(); return s.Length > most ? s.Substring(0, most) : s; }

        static Dictionary<string, Rule> Look(params object[] more)
        {
            var d = new Dictionary<string, Rule> {
                { "theme", One(Themes.All.Keys.ToArray()) }, { "accent", OrNone(Color) }, { "blend", Yes }, { "mode", One("taskbar", "desktop") }, { "scale", Num(0.5, 2) }, { "opacity", Num(0.3, 1) },
                { "stacking", One("wallpaper", "bottom", "normal", "top") }, { "background", Yes }, { "tb_background", Yes }, { "show_labels", Yes } };
            for (int i = 0; i < more.Length; i += 2) d[(string)more[i]] = (Rule)more[i + 1]; return d;
        }
        static readonly Dictionary<string, Dictionary<string, Rule>> All = new Dictionary<string, Dictionary<string, Rule>> {
            { "battery", Look("layout", One("horizontal", "vertical"), "show_names", Yes, "show_moon", Yes, "tb_look", One(BatteryView.Looks.Select(x => x[0]).ToArray()), "ring_mode", One("level", "accent", "icon", "custom"), "ring_color", Color,
                "kind_colors", Each(20, Color), "icon_variants", Each(20, Whole(0, 20)), "low_threshold", Whole(5, 50), "notify", Yes, "link_themes", Yes, "show_battery", Yes, "show_system", Yes, "show_weather", Yes, "show_bin", Yes, "show_stream", Yes) },
            { "system", Look("style", One("card", "rings", "text", "minimal", "lines", "tiles"), "columns", Whole(0, 8), "tb_rows", Whole(1, 2), "tb_style", One("icons", "labels", "ringsc", "rings"), "tb_max", Whole(0, 60),
                "ring_mode", One("level", "accent", "custom"), "ring_color", Color, "show_moon", Yes, "interval_ms", Whole(500, 10000)) },
            { "weather", Look("style", One("card", "compact"), "fahrenheit", Yes, "wind", One("ms", "kmh", "mph"), "interval_min", Whole(15, 60)) },
            { "bin", Look("icon_color", OrNone(Color), "icon", Whole(0, 60)) },
            { "stream", Look("icon_color", OrNone(Color), "popups", Yes, "hide_bar", Yes) },
            { "overlay", new Dictionary<string, Rule> { { "on", Yes }, { "design", One(OvLooks.All.Select(x => x[0]).ToArray()) }, { "corner", One("tl", "tc", "tr", "bl", "bc", "br", "free") }, { "x", Num(0, 1) }, { "y", Num(0, 1) }, { "stay", Yes },
                { "size", Num(0.5, 3) }, { "every", Whole(500, 5000) }, { "colors", One("classic", "heat", "theme", "white") }, { "margin", Whole(0, 60) }, { "plate", OrNone(Yes) }, { "cpu", Yes }, { "gpu", Yes }, { "fps", Yes }, { "ram", Yes }, { "vram", Yes }, { "low", Yes },
                { "temp", Yes }, { "load", Yes }, { "clock", Yes }, { "watts", Yes }, { "name_cpu", Text(16) }, { "name_gpu", Text(16) }, { "name_vram", Text(16) }, { "name_ram", Text(16) }, { "name_game", Text(16) } } } };
        public static IEnumerable<string> Parts => All.Keys;
        public static IEnumerable<string> Keys(string part) => All[part].Keys;

        /// <summary>The settings of one part that go along. Something that was never chosen goes along as what it is then.</summary>
        public static Dictionary<string, object> Take(string part, Cfg c)
        {
            var o = new Dictionary<string, object>();
            foreach (var r in All[part]) { object v = c[r.Key] ?? (r.Key == "blend" ? (object)false : null); v = r.Value(v); if (v != No) o[r.Key] = v; }
            return o;
        }
        /// <summary>Puts the settings of a set in; everything else stays as it is.</summary>
        public static void Put(string part, Dictionary<string, object> from, Cfg c)
        {
            if (from == null) return; var on = new[] { "show_battery", "show_system", "show_weather", "show_bin", "show_stream" }; bool blank = part == "battery" && !on.Any(k => from.ContainsKey(k) && from[k] is bool b && b);      // nothing would be on the screen
            foreach (var r in All[part]) if (from.ContainsKey(r.Key) && !(blank && on.Contains(r.Key))) { var v = r.Value(from[r.Key]); if (v != No) c[r.Key] = v; }
            if (part == "overlay" && from.ContainsKey("corner")) c["screen"] = "";      // another screen is another one on another PC
        }

        // ---- what the system monitor shows ----
        // A sensor is called something else on every PC ("lhm:/amdcpu/0/temperature/2"), so what it measures goes along.
        public static List<object> TakeItems(IEnumerable<Dictionary<string, object>> items, Dictionary<string, Metric> ms)
        {
            var o = new List<object>();
            foreach (var it in items)
            {
                var d = Item(it); if (d == null) continue; Metric m; string key = (string)d["key"];
                if (!key.StartsWith("sys:") && ms != null && ms.TryGetValue(key, out m)) d["is"] = new Dictionary<string, object> { { "dev", Fmt.Device(m) }, { "kind", m.Kind }, { "name", Clean(m.Name, 60) } };
                o.Add(d);
            }
            return o;
        }
        /// <summary>One line of it with nothing but what belongs there; null when it isn't one.</summary>
        static Dictionary<string, object> Item(Dictionary<string, object> it)
        {
            string key = Cfg.S(it, "key"); if (key == null || key.Length > 160 || !(key.StartsWith("sys:") || key.StartsWith("lhm:/"))) return null;
            var d = new Dictionary<string, object> { { "key", key } }; string label = Clean(Cfg.S(it, "label"), 40), icon = Cfg.S(it, "icon", ""), color = Cfg.S(it, "color", "");
            if (label != "") d["label"] = label; if (Regex.IsMatch(icon, "^[a-z]{1,16}$")) d["icon"] = icon; if (Color(color) != No) d["color"] = color;
            foreach (var k in new[] { "max", "warn", "crit" }) if (it.ContainsKey(k)) { var n = Number(it[k]); if (n != null) d[k] = n.Value; else if (it[k] == null && k != "max") d[k] = null; }
            var what = it.ContainsKey("is") ? it["is"] as Dictionary<string, object> : null;
            if (what != null) d["is"] = new Dictionary<string, object> { { "dev", Clean(Cfg.S(what, "dev"), 20) }, { "kind", Clean(Cfg.S(what, "kind"), 20) }, { "name", Clean(Cfg.S(what, "name"), 60) } };
            return d;
        }
        public static List<Dictionary<string, object>> Items(Dictionary<string, object> system) =>
            ((system != null && system.ContainsKey("items") ? system["items"] : null) as IEnumerable ?? new object[0]).OfType<Dictionary<string, object>>().Take(60).Select(Item).Where(x => x != null).ToList();

        /// <summary>A name with a number in it is mostly a model ("9850X3D"): right on the PC it comes from, wrong on any other.</summary>
        static bool Model(string s) => (s ?? "").Any(char.IsDigit);

        /// <summary>The same things on this PC. own: it is a set from this PC, so its names stay. left: what there is no sensor for here.</summary>
        public static List<object> Fit(List<Dictionary<string, object>> items, Dictionary<string, Metric> ms, bool own, List<string> left = null)
        {
            var o = new List<object>(); var used = new HashSet<string>(); var usual = Fmt.Suggest(ms);
            foreach (var it0 in items)
            {
                var it = new Dictionary<string, object>(it0); string key = (string)it["key"], put = null; var what = it.ContainsKey("is") ? (Dictionary<string, object>)it["is"] : null; it.Remove("is");
                if (key.StartsWith("sys:")) { if (!key.StartsWith("sys:disk.") || ms.ContainsKey(key) || !ms.Keys.Any(k => k.StartsWith("sys:disk."))) put = key; }      // a drive that isn't here
                else if (what == null) { if (ms.ContainsKey(key)) put = key; }
                else
                {
                    string dev = Cfg.S(what, "dev"), kind = Cfg.S(what, "kind"), name = Cfg.S(what, "name"); Func<Metric, bool> like = m => m.Kind == kind && Fmt.Device(m) == dev; Metric same;
                    if (ms.TryGetValue(key, out same) && like(same) && same.Name == name) put = key;
                    else
                    {
                        var all = ms.Values.Where(m => !m.Key.StartsWith("sys:") && like(m) && !used.Contains(m.Key)).ToList();
                        put = (all.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) ?? (dev == "" ? null : all.FirstOrDefault(m => usual.Contains(m.Key)) ?? all.FirstOrDefault()))?.Key;
                        if (put == null && (kind == "usage" || kind == "clock")) { string win = "sys:" + dev.ToLowerInvariant() + "." + kind; if (ms.ContainsKey(win)) put = win; }      // what Windows knows by itself
                    }
                    if (put == null) left?.Add(dev != "" && kind != "" ? dev + " " + (kind == "temp" ? "temperature" : kind == "usage" ? "load" : kind) : name);
                }
                if (put == null || !used.Add(put)) continue; it["key"] = put; if (!own && Model(Cfg.S(it, "label")) && !key.StartsWith("sys:")) it.Remove("label"); o.Add(it);
            }
            return o;
        }
        /// <summary>Somebody else's own names for the processor and the graphics card.</summary>
        public static void Foreign(Dictionary<string, object> overlay) { if (overlay != null) foreach (var k in new[] { "name_cpu", "name_gpu" }) if (Model(Cfg.S(overlay, k))) overlay[k] = ""; }

        /// <summary>In words, for the list.</summary>
        public static string Say(CloudSet s)
        {
            var b = s.Part("battery") ?? new Dictionary<string, object>(); var o = s.Part("overlay"); Func<Dictionary<string, object>, string, bool> on = (d, k) => d != null && d.ContainsKey(k) && d[k] is bool x && x;
            var w = new[] { new[] { "show_battery", "batteries" }, new[] { "show_system", "system monitor" }, new[] { "show_weather", "weather" }, new[] { "show_bin", "recycle bin" }, new[] { "show_stream", "streaming" } }.Where(x => on(b, x[0])).Select(x => x[1]).ToList();
            var l = new List<string> { Cfg.S(b, "theme", "Dark") + ", on the " + (Cfg.S(b, "mode") == "taskbar" ? "taskbar" : "desktop"), string.Join(", ", w) };
            if (on(o, "on")) l.Add((OvLooks.All.FirstOrDefault(x => x[0] == Cfg.S(o, "design")) ?? OvLooks.All[0])[1] + " overlay");
            return string.Join("  ·  ", l);
        }
    }

    /// <summary>Where the sets are: one document each, sealed with the page's own key.</summary>
    public class CloudServer
    {
        const string Kind = "set"; readonly StreamLink _l; readonly string _dev;
        public CloudServer(StreamLink l, string dev) { _l = l; _dev = dev; }
        string Url => _l.Base + "_db/" + Kind + "-" + _l.Room;

        /// <summary>All there are, the newest first. Throws when the server can't be reached.</summary>
        public List<CloudSet> Read() => (StreamRoom.Call("GET", Url + "?limit=200") as IEnumerable ?? new object[0]).OfType<Dictionary<string, object>>().Select(Open).Where(x => x != null).OrderByDescending(x => x.At).ToList();

        CloudSet Open(Dictionary<string, object> d)
        {
            string x = Cfg.S(Cfg.SubDict(d, "data"), "x") ?? "", doc = Cfg.S(d, "id"); if (x.Length > 200000 || doc == null || !Regex.IsMatch(doc, @"^[\w.-]{1,80}$")) return null; var v = _l.Unseal(Kind, x); if (v == null) return null;
            var set = new CloudSet { Doc = doc, Dev = Cfg.S(v, "dev", ""), By = CloudRules.Clean(Cfg.S(v, "name"), 30), At = Cfg.N(d, "updated") ?? 0 }; set.Mine = set.Dev != "" && set.Dev == _dev; if (set.By == "") return null;
            var s = v.ContainsKey("s") ? v["s"] as Dictionary<string, object> : null; if (s == null) return null;
            foreach (var k in CloudRules.Parts) { var p = s.ContainsKey(k) ? s[k] as Dictionary<string, object> : null; if (p != null) set.S[k] = p; }
            if (set.Part("battery") == null) return null;
            var g = v.ContainsKey("gpu") ? v["gpu"] as Dictionary<string, object> : null; string card = CloudRules.Clean(Cfg.S(g, "card"), 80); var t = g == null || !g.ContainsKey("tune") ? null : Tune.Load(g["tune"]); if (t != null && card != "") { set.Card = card; set.Tune = t; }
            return set;
        }

        /// <summary>Puts it there, or changes the one that is there (Doc).</summary>
        public CloudSet Put(CloudSet s)
        {
            var o = new Dictionary<string, object> { { "v", 1 }, { "dev", _dev }, { "name", s.By }, { "app", Program.Version }, { "s", s.S } }; if (s.Tune != null) o["gpu"] = new Dictionary<string, object> { { "card", s.Card }, { "tune", s.Tune.Save() } };
            string body = Cfg.ToJson(new Dictionary<string, object> { { "x", _l.Seal(Kind, o) } });
            return Open((s.Doc == null ? StreamRoom.Call("POST", Url, body) : StreamRoom.Call("PUT", Url + "/" + s.Doc, body)) as Dictionary<string, object>);
        }
        public void Drop(string doc) => StreamRoom.Call("DELETE", Url + "/" + doc);
    }

    public partial class Suite
    {
        CloudForm _cloud;
        public void OpenCloud()
        {
            if (_cloud != null && !_cloud.IsDisposed) { _cloud.Activate(); return; }
            _cloud = new CloudForm(this, Battery.MenuTheme); _cloud.Show();
        }
        /// <summary>null: no address of a streaming page is known.</summary>
        public Func<CloudServer> CloudAt { get { return _cloudAt ?? (_cloudAt = () => { string dev; var l = _demo ? null : Room(out dev); return l == null ? null : new CloudServer(l, _dev); }); } set { _cloudAt = value; } } Func<CloudServer> _cloudAt; string _dev;
        /// <summary>The room of the streaming page, and what this PC is called in it.</summary>
        StreamLink Room(out string dev)
        {
            dev = null; var sc = StreamSettings(); var l = StreamLink.Parse(sc.Str("link") != "" ? sc.Str("link") : Cfg.Str("from")); if (l == null) return null;
            dev = sc.Str("dev") != "" ? sc.Str("dev") : Overclock.C.Str("dev"); if (dev == "") { Overclock.C["dev"] = dev = Guid.NewGuid().ToString("N").Substring(0, 16); Overclock.C.Save(); }
            _dev = dev; return l;
        }

        /// <summary>What belongs to the shared settings and isn't one itself: the name, the settings from before.</summary>
        public Cfg Cloud => _cloudCfg ?? (_cloudCfg = LoadCloud()); Cfg _cloudCfg;
        Cfg LoadCloud() { var c = Cfg.Load("Cloud.json", new Dictionary<string, object>()); if (_demo || !Cfg.Persist) c.Persist = false; return c; }
        /// <summary>The name for yours: the one from the last time, else the one that goes with your presets and your stream.</summary>
        public string CloudName
        {
            get { string s = Cloud.Str("name"); if (s != "") return s; s = Overclock.Me; return Overclock.Presets().Select(p => p.By).FirstOrDefault(b => string.Equals(b, s, StringComparison.OrdinalIgnoreCase)) ?? s; }
            set { Cloud["name"] = value; Cloud.Save(); }
        }

        /// <summary>The settings of each part, whether it is on the screen or not.</summary>
        Dictionary<string, Cfg> PartCfgs() => new Dictionary<string, Cfg> {
            { "battery", Cfg }, { "system", System?.C ?? LoadSystemCfg() }, { "weather", Weather?.C ?? Cfg.Load("Weather.json", WeatherView.Defaults()) },
            { "bin", Bin?.C ?? Cfg.Load("RecycleBin.json", BinView.Defaults()) }, { "stream", StreamSettings() }, { "overlay", Overlay.C } };

        /// <summary>The settings as they are now. whole: for going back to on this PC.</summary>
        public Dictionary<string, object> Pack(bool whole = false)
        {
            var o = new Dictionary<string, object>();
            foreach (var p in PartCfgs())
            {
                var d = CloudRules.Take(p.Key, p.Value);
                if (p.Key == "battery") { d["show_battery"] = Cfg.Bool("show_battery", true); d["show_system"] = Cfg.Bool("show_system", true); d["show_weather"] = Cfg.Bool("show_weather", true); d["show_bin"] = BinOn; d["show_stream"] = StreamOn; d["link_themes"] = Cfg.Bool("link_themes", true); }
                if (p.Key == "system") d["items"] = whole ? p.Value.List("items").ToList() : CloudRules.TakeItems(p.Value.List("items").OfType<Dictionary<string, object>>(), System?.Metrics);
                if (p.Key == "overlay" && whole) d["screen"] = p.Value.Str("screen");
                o[p.Key] = d;
            }
            return Cfg.DeepCopy(o);
        }

        /// <summary>The sensors that somebody else's system monitor shows are looked for too.</summary>
        public volatile HashSet<string> AlsoLook;
        /// <summary>What can be measured here, as far as the set needs it. Takes some seconds: not on the UI thread.</summary>
        public Dictionary<string, Metric> Around(List<Dictionary<string, object>> items)
        {
            var keys = new HashSet<string>(items.Select(i => (string)i["key"]).Where(k => k.StartsWith("lhm:"))); var ms = Hub.Latest(1500); if (keys.Count == 0) return ms;
            keys.Add(LhmSource.Every); var was = Hub.Shown; AlsoLook = keys;
            try
            {
                for (int i = 0; i < 24; i++)
                {
                    if (System == null) Hub.Shown = keys; ms = Hub.ReadAll(); string st, look; Hub.Status.TryGetValue("lhm", out st); Hub.Status.TryGetValue("looking", out look);
                    if (i > 1 && look != "yes" && st != "starting" || _demo) break; Thread.Sleep(500);
                }
            }
            finally { AlsoLook = null; if (System == null && was != null) Hub.Shown = was; }
            return ms;
        }

        /// <summary>Takes a set over. ms: see Around. What was there before is kept until you say that you want to keep the new one. Gives back what is missing here.</summary>
        public List<string> Use(CloudSet s, Dictionary<string, Metric> ms)
        {
            var left = new List<string>(); if (Cloud.Str("now") == "" || Cloud["before"] == null) Cloud["before"] = Pack(true);
            Cloud["now"] = s.By; Cloud.Save(); var set = Cfg.DeepCopy(s.S); if (!s.Mine) CloudRules.Foreign(set.ContainsKey("overlay") ? set["overlay"] as Dictionary<string, object> : null);
            Put(set, c => { var items = CloudRules.Fit(CloudRules.Items(set.ContainsKey("system") ? set["system"] as Dictionary<string, object> : null), ms, s.Mine, left); if (items.Count > 0) { c["items"] = items; c["first_run"] = false; } });
            return left;
        }
        void Put(Dictionary<string, object> set, Action<Cfg> items)
        {
            foreach (var p in PartCfgs())
            {
                var d = set.ContainsKey(p.Key) ? set[p.Key] as Dictionary<string, object> : null; if (d == null) continue; CloudRules.Put(p.Key, d, p.Value);
                if (p.Key == "system") items(p.Value); if (p.Key == "bin" || p.Key == "stream") p.Value["v"] = 1;      // (otherwise a new one takes its look from the batteries)
                if (_demo) p.Value.Persist = false; p.Value.Save();
            }
        }
        /// <summary>The settings from before the first set was taken over.</summary>
        public void UseBefore()
        {
            var b = Cloud["before"] as Dictionary<string, object>; if (b == null) return; b = Cfg.DeepCopy(b); var sy = Cfg.SubDict(b, "system"); var ov = Cfg.SubDict(b, "overlay");
            Put(b, c => { if (sy.ContainsKey("items")) c["items"] = sy["items"]; }); Overlay.C["screen"] = Cfg.S(ov, "screen", ""); if (!_demo) Overlay.C.Save();
            var oc = Cloud["oc"] as Dictionary<string, object>; var kept = Overclock.Kept; string no = ""; Tune now = oc == null || !oc.ContainsKey("new") ? null : Tune.Load(oc["new"]);
            if (now != null && kept != null && kept.Same(now) && Overclock.Card != null) no = Overclock.Return(oc.ContainsKey("was") ? Tune.Load(oc["was"]) : null);      // the overclock came with them and was kept: it goes too
            CloudDone(); if (no != "") { Cloud["note"] = "Your settings are back, but not the graphics card's: " + no + ". Look at Tools › Overclock."; Cloud.Save(); }
        }
        public void CloudDone() { Cloud["before"] = Cloud["oc"] = null; Cloud["now"] = Cloud["note"] = ""; Cloud.Save(); }
        /// <summary>After a set was taken over: the program starts again with it. more: what is opened then.</summary>
        public Action<string> StartAgain { get { return _startAgain ?? (m => RestartAll("--restarted" + m)); } set { _startAgain = value; } } Action<string> _startAgain;
    }

    public class CloudForm : ThemedForm
    {
        readonly Suite S; readonly FlowLayoutPanel _list; readonly Panel _now; readonly Label _say; readonly TextBox _name; readonly ComboBox _gpu; readonly Button _save; readonly System.Windows.Forms.Timer _tick = new System.Windows.Forms.Timer { Interval = 30000 };
        List<CloudSet> _all = new List<CloudSet>(); bool _read, _busy, _reading, _open; string _trouble, _card; CloudServer _server;
        sealed class Oc { public string Text; public Tune Tune; public override string ToString() => Text; }

        public CloudForm(Suite s, Theme t) : base(t)
        {
            S = s; Text = "Cloud settings – Battery Widget"; ClientSize = new Size(660, 640); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            var title = Lbl("Cloud settings", false, 16, true); title.Location = new Point(22, 14); Controls.Add(title);
            var sub = Lbl("Whole sets of settings: pick somebody's look, or put yours here for the others.", true); sub.Location = new Point(25, 46); Controls.Add(sub);
            _now = new Panel { Location = new Point(22, 74), Size = new Size(616, 40), BackColor = CardSolid, Visible = false }; Controls.Add(_now);
            _list = new FlowLayoutPanel { Location = new Point(22, 74), Size = new Size(624, 408), AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = BgSolid }; Controls.Add(_list);

            var own = new Panel { Location = new Point(22, 492), Size = new Size(616, 136), BackColor = CardSolid }; own.Paint += (x, e) => { using (var p = new Pen(BorderSolid)) e.Graphics.DrawRectangle(p, 0, 0, own.Width - 1, own.Height - 1); }; Controls.Add(own);
            var l1 = Lbl("Your settings, under the name", false, 9.75f, true); l1.Location = new Point(14, 15); own.Controls.Add(l1);
            _name = new TextBox { Text = s.CloudName, Location = new Point(248, 12), Width = 182, MaxLength = 30, BorderStyle = BorderStyle.FixedSingle, BackColor = BgSolid, ForeColor = ForeColor, Font = new Font(Fonts.Ui, 10f), AccessibleName = "Name" }; own.Controls.Add(_name);
            _save = Btn("Put mine here", true, 160); _save.Location = new Point(442, 10); own.Controls.Add(_save); _save.Click += (x, e) => Save(); _name.TextChanged += (x, e) => Saves();
            var l2 = Lbl("Overclock that goes along", true); l2.Location = new Point(14, 52); own.Controls.Add(l2);
            _gpu = new ComboBox { Location = new Point(248, 48), Width = 354, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = BgSolid, ForeColor = ForeColor, Font = new Font(Fonts.Ui, 9.25f), AccessibleName = "Overclock that goes along" }; _gpu.Items.Add(new Oc { Text = "None" }); _gpu.SelectedIndex = 0; own.Controls.Add(_gpu);
            _say = Lbl(Usual, true, 8.75f); _say.AutoSize = false; _say.MaximumSize = Size.Empty; _say.Location = new Point(14, 82); _say.Size = new Size(590, 48); own.Controls.Add(_say);
            _tick.Tick += (x, e) => Look(); _server = s.CloudAt(); Now();
        }
        Button Btn(string text, bool primary, int w, int h = 30) { var b = Btn(text, primary); b.AutoSize = false; b.Padding = Padding.Empty; b.Size = new Size(w, h); return b; }
        const string Usual = "What goes along: which widgets are on, their look and size, what the system monitor shows, and the in-game overlay. Not your devices, where you are, or the address of your stream. Everybody who has the streaming page's address can see and use it.";

        protected override void OnShown(EventArgs e) { base.OnShown(e); _open = true; Fill(); Look(); Cards(); _tick.Start(); }
        protected override void Dispose(bool d) { if (d) { _tick.Dispose(); foreach (var b in _pics.Values) b.Dispose(); _pics.Clear(); } base.Dispose(d); }
        void Say(string text, bool bad = false) { _say.Text = text; _say.ForeColor = bad ? Color.FromArgb(255, T.Bad) : SubSolid; }

        // ---- the graphics card, looked up in the background ----
        void Cards() => Work(() =>
        {
            var o = S.Overclock; var card = o.Card; if (card == null) return null; Tune now; lock (o.Lock) now = card.Set(); var std = o.Standard; var kept = o.Kept; string name = card.Name; var l = new List<Oc>(); int at = 0;
            foreach (var p in o.Presets()) { l.Add(new Oc { Text = p.Name + ": " + p.Tune.Say(), Tune = p.Tune }); if (p.Tune.Same(kept ?? now)) at = l.Count; else if (at == 0 && string.Equals(p.Name, S.CloudName, StringComparison.OrdinalIgnoreCase)) at = -l.Count; }
            var use = kept ?? (now.Same(std) ? null : now); if (at <= 0 && use != null && !l.Any(x => x.Tune.Same(use))) { l.Insert(0, new Oc { Text = "As it is now: " + use.Say(), Tune = use }); at = 1; }
            return (Action)(() => { _card = name; _gpu.Items.Clear(); _gpu.Items.Add(new Oc { Text = "None" }); foreach (var x in l) _gpu.Items.Add(x); _gpu.SelectedIndex = Math.Abs(at); });
        }, null);

        /// <summary>Does it in the background and then, on the window's own thread, what it gave back.</summary>
        void Work(Func<Action> job, Action<Exception> wrong) => new Thread(() => { Action then = null; try { then = job(); } catch (Exception ex) { if (wrong != null) then = () => wrong(ex); } if (then != null) OnUi(then); }) { IsBackground = true, Name = "cloud" }.Start();

        // ---- the list ----
        void Look()
        {
            var s = _server = S.CloudAt(); if (s == null || _reading) { if (s == null) Fill(); return; } _reading = true;
            Work(() => { var all = s.Read(); return () => { _reading = false; bool same = _read && _trouble == null && all.Select(x => x.Doc + x.At).SequenceEqual(_all.Select(x => x.Doc + x.At)); _read = true; _trouble = null; _all = all; if (!same) Fill(); }; }, ex => { _reading = false; _read = true; _trouble = StreamRoom.Why(ex); Fill(); });
        }
        T0 Row<T0>(T0 c) where T0 : Control => _open ? Fit(c) : c;
        static void Empty(Control p) { foreach (Control c in p.Controls.Cast<Control>().ToList()) { p.Controls.Remove(c); c.Dispose(); } }

        void Fill()
        {
            if (!_open) return; _list.SuspendLayout(); int at = -_list.AutoScrollPosition.Y; Empty(_list);
            string say = _server == null ? "To see the others' settings, fill in the address of the streaming page." : _trouble ?? (!_read ? "Looking…" : _all.Count == 0 ? "Nobody has put settings here yet. Be the first: give them a name below." : null);
            if (say != null) { var l = Lbl(say, true, 10.5f); l.Margin = new Padding(4, 10, 3, 10); _list.Controls.Add(l); }
            if (_server == null) { var b = Btn("Fill in the address…", true); b.Margin = new Padding(4, 0, 3, 3); b.Click += (x, e) => { if (S.Stream == null) S.SetStream(true); S.Stream?.SetUp(); _name.Text = S.CloudName; Look(); }; _list.Controls.Add(Row(b)); }
            foreach (var x in _all.Take(60)) _list.Controls.Add(Row(One(x)));
            _list.ResumeLayout(true); _list.AutoScrollPosition = new Point(0, at); Saves();
        }

        Panel One(CloudSet x)
        {
            var p = new Panel { Size = new Size(600, 128), BackColor = CardSolid, Margin = new Padding(0, 0, 0, 8), Tag = x }; p.Paint += (s, e) => { using (var pen = new Pen(S.Cloud.Str("now") == x.By ? Color.FromArgb(255, T.Accent) : BorderSolid)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
            var n = Lbl(x.By, false, 12, true); n.UseMnemonic = false; n.Location = new Point(12, 9); p.Controls.Add(n);
            var when = Lbl((x.Mine ? "yours  ·  " : "") + x.Time.ToString(x.Time.Year == DateTime.Now.Year ? "d MMM" : "d MMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("en-GB")) + (x.Tune != null ? "  ·  with an overclock for " + CloudSet.Short(x.Card) : ""), true, 8.75f); when.UseMnemonic = false; when.AutoSize = false; when.MaximumSize = Size.Empty; when.AutoEllipsis = true; when.Size = new Size(x.Mine ? 375 : 475, 18); when.Location = new Point(13, 32); p.Controls.Add(when);
            var use = Btn("Load", true, 92); use.Location = new Point(496, 12); use.AccessibleName = "Load " + x.By; use.Click += (s, e) => Pick(x); p.Controls.Add(use);
            if (x.Mine) { var gone = Btn("Remove", false, 92); gone.Location = new Point(396, 12); gone.AccessibleName = "Remove " + x.By; gone.Click += (s, e) => Drop(x); p.Controls.Add(gone); }
            var pic = new PictureBox { Location = new Point(12, 54), Size = new Size(576, 44), SizeMode = PictureBoxSizeMode.Normal, BackColor = CardSolid }; p.Controls.Add(pic);
            try { pic.Image = Picture(x, (int)(576 * WidgetWindow.Dpi), (int)(44 * WidgetWindow.Dpi)); } catch (Exception ex) { Program.Log(ex); }
            var d = Lbl(CloudRules.Say(x), true, 8.75f); d.UseMnemonic = false; d.AutoSize = false; d.MaximumSize = Size.Empty; d.AutoEllipsis = true; d.Location = new Point(12, 103); d.Size = new Size(576, 18); p.Controls.Add(d);
            return p;
        }

        // ---- what it looks like: the widgets themselves, with made-up values ----
        readonly Dictionary<string, Bitmap> _pics = new Dictionary<string, Bitmap>();
        Bitmap Picture(CloudSet x, int w, int h)
        {
            string id = x.Doc + "|" + x.At; Bitmap done; if (_pics.TryGetValue(id, out done)) return done;
            return _pics[id] = Portrait(x, w, h, CardSolid);
        }
        public static Bitmap Portrait(CloudSet x, int w, int h, Color back)
        {
            var b = x.Part("battery"); bool bar = Cfg.S(b, "mode") == "taskbar"; Func<string, bool> on = k => b.ContainsKey(k) && b[k] is bool v && v; var was = WinUtil.SimTaskbar; var all = new List<Bitmap>();
            Func<string, Dictionary<string, object>, Cfg> cfg = (part, std) => { var c = new Cfg(Cfg.DeepCopy(std), "unused.json") { Persist = false }; CloudRules.Put(part, x.Part(part), c); if (c.Str("stacking") == "wallpaper") c["stacking"] = "bottom"; c["locked"] = true; return c; };
            Func<string, bool> here = part => (Cfg.S(x.Part(part), "mode") == "taskbar") == bar;      // what is on the taskbar, or what is on the desktop; not both in one picture
            try
            {
                if (bar) WinUtil.SimTaskbar = new TaskbarInfo { Edge = "bottom", Rect = new Rectangle(0, 1080 - (int)(48 * WidgetWindow.Dpi), 1920, (int)(48 * WidgetWindow.Dpi)) };
                if (on("show_system") && x.Part("system") != null && here("system"))
                {
                    var c = cfg("system", SystemView.Defaults()); var hub = new Demo.Hub(); var ms = hub.ReadAll(); var items = CloudRules.Fit(CloudRules.Items(x.Part("system")), ms, true); c["first_run"] = false;
                    c["items"] = items.Count > 0 ? items : Fmt.Suggest(ms).Select(k => (object)new Dictionary<string, object> { { "key", k } }).ToList();
                    using (var v = new SystemView(c, null) { SimLight = bar ? (bool?)false : null }) { for (int i = 0; i < 24; i++) { hub.Offset = i * 0.7; v.OnMetrics(hub.ReadAll()); } all.Add(v.RenderToBitmap()); }
                }
                if (on("show_weather") && x.Part("weather") != null && here("weather")) using (var v = new WeatherView(cfg("weather", WeatherView.Defaults())) { SimLight = bar ? (bool?)false : null }) { v.Arrived(Demo.WeatherJson(), new Place { Name = "Stockholm" }, null); all.Add(v.RenderToBitmap()); }
                if (on("show_battery")) using (var v = new BatteryView(cfg("battery", BatteryView.Defaults()), null) { SimLight = bar ? (bool?)false : null }) { v.OnReadings(Demo.Readings()); all.Add(v.RenderToBitmap()); }
            }
            finally { WinUtil.SimTaskbar = was; }
            var o = new Bitmap(w, h); using (var g = Graphics.FromImage(o))
            {
                var bg = bar ? Color.FromArgb(255, 28, 29, 33) : back; g.Clear(back); g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                if (bar) using (var p = Draw.Round(new RectangleF(0, 0, w, h), h * 0.14f)) using (var br = new SolidBrush(bg)) g.FillPath(br, p);
                if (all.Count == 0) return o; float gap = h * 0.25f, pad = bar ? h * 0.1f : 0; Func<Bitmap, float> size = i => Math.Min(1, (h - 2 * pad) / i.Height); float wide = all.Sum(i => i.Width * size(i)), k = Math.Min(1, (w - 2 * pad - gap * (all.Count - 1)) / wide), left = bar ? w - pad - wide * k - gap * (all.Count - 1) : 0;
                foreach (var i in all) { float z = size(i) * k; Clear(i, bar); g.DrawImage(i, new RectangleF(left, (h - i.Height * z) / 2, i.Width * z, i.Height * z)); left += i.Width * z + gap; i.Dispose(); }
            }
            return o;
        }
        /// <summary>On the taskbar a widget is drawn on one color, which Windows then takes away.</summary>
        static void Clear(Bitmap b, bool bar) { if (!bar || b.Width < 2 || b.Height < 2) return; var c = b.GetPixel(0, 0); if (c.A == 255) b.MakeTransparent(c); }

        // ---- yours ----
        CloudSet Own => _all.FirstOrDefault(x => x.Mine && string.Equals(x.By, _name.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        void Saves() { _save.Text = Own != null ? "Update mine" : "Put mine here"; _save.Enabled = _server != null && !_busy && _name.Text.Trim() != ""; }

        void Save()
        {
            string name = CloudRules.Clean(_name.Text, 30); if (name == "" || _server == null || _busy) return;
            if (_all.Any(x => !x.Mine && string.Equals(x.By, name, StringComparison.OrdinalIgnoreCase)) && Own == null) { Say("Somebody else's settings are called " + name + " already. Take another name.", true); _name.Focus(); return; }
            var oc = _gpu.SelectedItem as Oc; var s = new CloudSet { By = name, S = S.Pack(), Doc = Own?.Doc, Tune = oc?.Tune, Card = oc?.Tune == null ? null : _card }; var to = _server; _busy = true; Saves(); S.CloudName = name; Say("Saving…");
            Work(() => { var done = to.Put(s); return () => { _busy = false; if (done != null) { _all.RemoveAll(x => x.Doc == done.Doc); _all.Insert(0, done); } Say(done == null ? "That didn't work. Try again." : "Done: everybody can load " + name + " now." + (done.Tune != null ? " The overclock goes along; whoever loads it is asked first." : ""), done == null); Fill(); }; }, ex => { _busy = false; Say(StreamRoom.Why(ex), true); Saves(); });
        }
        void Drop(CloudSet x)
        {
            if (!Ask.Yes(this, T, "Remove " + x.By + "?", "The others can't load it any more. The settings on your own PC stay as they are.", "Remove", "Cancel")) return; var s = _server; _all.Remove(x); Fill();
            Work(() => { s.Drop(x.Doc); return () => Say(x.By + " is removed."); }, ex => { Say(StreamRoom.Why(ex), true); Look(); });
        }

        // ---- somebody's ----
        void Pick(CloudSet x)
        {
            if (_busy) return; var o = S.Overclock; _busy = true; Saves(); Say("Looking for the same sensors on this PC…"); _list.Enabled = false; var items = CloudRules.Items(x.Part("system")); bool mon = x.Part("battery").ContainsKey("show_system") && x.Part("battery")["show_system"] is bool b && b;
            Work(() => { var ms = S.Around(mon ? items : new List<Dictionary<string, object>>()); ICard card = null; if (x.Tune != null) card = o.Card; return () => Take(x, ms, card); }, ex => { Program.Log(ex); _busy = false; _list.Enabled = true; Say("That didn't work: " + ex.Message, true); Saves(); });
        }
        void Take(CloudSet x, Dictionary<string, Metric> ms, ICard card)
        {
            bool gpu = false;
            if (x.Tune != null && card != null)                            // never without asking: numbers that are fine on one card can crash another
            {
                string theirs = CloudSet.Short(x.Card), mine = CloudSet.Short(card.Name); bool same = string.Equals(x.Card, card.Name, StringComparison.OrdinalIgnoreCase); var t = S.Overclock.Fit(x.Tune);
                gpu = Ask.Yes(this, T, "Apply the GPU overclock for " + theirs + " too?", (same ? x.By + "'s settings come with an overclock for the same graphics card as yours:\n\n" + t.Say() + "\n\nNo two cards are quite alike, so it can still be too much for yours."
                    : x.By + "'s settings come with an overclock that was made for another graphics card.\n\nMade for:  " + theirs + "\nYour card:  " + mine + "\n\n" + t.Say() + "\n\nOn another card these numbers can make the picture flicker, or games and the PC crash. It is better to say no.")
                    + "\n\nIf you say yes, it is tried first: it goes back by itself after " + Overclock.TrialSeconds + " seconds unless you press Keep.\n\nEverything else is loaded either way.", same ? "Yes, overclock my " + mine : "Apply it anyway", "No, leave my card alone", !same);
            }
            if (gpu) { S.Overclock.Wanted = x.Tune; if (S.Cloud["oc"] == null) S.Cloud["oc"] = new Dictionary<string, object> { { "was", S.Overclock.Kept?.Save() } }; ((Dictionary<string, object>)S.Cloud["oc"])["new"] = S.Overclock.Fit(x.Tune).Save(); }
            _busy = false; _list.Enabled = true; var left = S.Use(x, ms); string miss = string.Join(", ", left.Distinct().Take(6));
            S.Cloud["note"] = ((miss != "" ? "Not on this PC, so left out: " + miss + (Native.OnWindows && !Native.IsAdmin && miss.Contains("CPU") ? " (the processor's temperature and watts need \"Run as administrator\")" : "") + ". " : "") + (x.Tune != null && card == null ? "The overclock for " + CloudSet.Short(x.Card) + " was left out: there is no NVIDIA card here." : "")).Trim(); S.Cloud.Save();
            S.StartAgain(" --cloud" + (gpu ? " --overclock" : ""));
        }

        /// <summary>While somebody's set is tried: whose it is, and the way back.</summary>
        void Now()
        {
            string who = S.Cloud.Str("now"), note = S.Cloud.Str("note"); if (note != "") Say(note); bool on = who != "" && S.Cloud["before"] != null; Empty(_now); _now.Visible = on; if (!on) { if (note != "") { S.Cloud["note"] = ""; S.Cloud.Save(); } return; }
            var l = Lbl("You use the settings of " + who + ".", false, 9.75f, true); l.UseMnemonic = false; l.AutoSize = false; l.MaximumSize = Size.Empty; l.AutoEllipsis = true; l.Location = new Point(12, 11); l.Size = new Size(300, 20); _now.Controls.Add(l);
            var back = Btn("Go back to mine", false, 140, 28); back.Location = new Point(330, 6); back.Click += (x, e) => { S.UseBefore(); S.StartAgain(" --cloud"); }; _now.Controls.Add(back);
            var keep = Btn("Keep these", true, 126, 28); keep.Location = new Point(480, 6); keep.Click += (x, e) => { S.CloudDone(); _now.Visible = false; int down = _list.Top - _now.Top; _list.Top = _now.Top; _list.Height += down; Fill(); }; _now.Controls.Add(keep);
            _list.Top = _now.Bottom + 8; _list.Height -= _now.Height + 8;
        }
    }

    /// <summary>A question with two answers that say what they do. Enter and Esc are the careful one when careful is set.</summary>
    public class Ask : ThemedForm
    {
        /// <summary>For the tests: who answers instead of a window.</summary>
        public static Func<string, string, bool> Answer;
        public static bool Yes(Form over, Theme t, string title, string text, string yes, string no, bool careful = false)
        {
            if (Answer != null) return Answer(title, text); using (var f = new Ask(t, title, text, yes, no, careful)) return f.ShowDialog(over) == DialogResult.Yes;
        }
        public Ask(Theme t, string title, string text, string yes, string no, bool careful) : base(t)
        {
            Text = "Battery Widget"; ClientSize = new Size(470, 200); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            var root = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(22, 16, 18, 14), BackColor = BgSolid, MaximumSize = new Size(470, 0), MinimumSize = new Size(470, 0) }; Controls.Add(root);
            var h = Lbl(title, false, 13, true); h.UseMnemonic = false; root.Controls.Add(h); var b = Lbl(text); b.UseMnemonic = false; b.Margin = new Padding(3, 8, 3, 14); root.Controls.Add(b);
            var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) }; var y = Btn(yes, !careful); var n = Btn(no, careful); y.UseMnemonic = n.UseMnemonic = false; y.DialogResult = DialogResult.Yes; n.DialogResult = DialogResult.No; bar.Controls.AddRange(careful ? new Control[] { n, y } : new Control[] { y, n }); root.Controls.Add(bar);
            AcceptButton = careful ? n : y; CancelButton = n; root.PerformLayout(); ClientSize = new Size(470, root.PreferredSize.Height);
        }
    }
}
