// Presets.cs – overclock presets that everybody with the same graphics card can use: kept on your own Li'Server, in the same room as the
// streaming page's chat, and sealed like it. Only names and the numbers of the preset go there, and only for what you put there.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace BatteryWidget
{
    public class SharedPreset
    {
        public string Doc, Dev, By, Card, Name; public Tune Tune; public double At; public bool Mine;
        /// <summary>For the same card, the same name and the same numbers: no matter who put it there.</summary>
        public bool Like(SharedPreset o) => Card == o.Card && string.Equals(Name, o.Name, StringComparison.OrdinalIgnoreCase) && Tune.Same(o.Tune);
    }

    public class PresetServer
    {
        const string Kind = "p"; readonly StreamLink _l; readonly string _dev;
        public PresetServer(StreamLink l, string dev) { _l = l; _dev = dev; }
        string Url => _l.Base + "_db/" + Kind + "-" + _l.Room;

        /// <summary>All there are, for every card; the newest first. Throws when the server can't be reached.</summary>
        public List<SharedPreset> Read() => (StreamRoom.Call("GET", Url + "?limit=1000") as IEnumerable ?? new object[0]).OfType<Dictionary<string, object>>().Select(Open).Where(p => p != null).OrderByDescending(p => p.At).ToList();

        /// <summary>One document; null when it isn't a preset. What others wrote is not trusted: names are cut, and the numbers are held to the card's limits when they are used.</summary>
        SharedPreset Open(Dictionary<string, object> d)
        {
            var v = _l.Unseal(Kind, Cfg.S(Cfg.SubDict(d, "data"), "x") ?? ""); if (v == null) return null; var t = Tune.Load(v.ContainsKey("tune") ? v["tune"] : null); string name = Clean(Cfg.S(v, "preset"), 24), card = Clean(Cfg.S(v, "card"), 80), doc = Cfg.S(d, "id");
            if (t == null || name == "" || card == "" || doc == null) return null;
            string dev = Cfg.S(v, "dev", ""); return new SharedPreset { Doc = doc, Dev = dev, Mine = dev != "" && dev == _dev, By = Clean(Cfg.S(v, "name"), 30), Card = card, Name = name, Tune = t, At = Cfg.N(d, "updated") ?? 0 };
        }
        static string Clean(string s, int most) { s = new string((s ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return s.Length > most ? s.Substring(0, most) : s; }

        /// <summary>Puts it there, or changes the one that this PC put there before.</summary>
        public SharedPreset Put(SharedPreset p)
        {
            string body = Cfg.ToJson(new Dictionary<string, object> { { "x", _l.Seal(Kind, new Dictionary<string, object> { { "v", 1 }, { "dev", _dev }, { "name", p.By }, { "card", p.Card }, { "preset", p.Name }, { "tune", p.Tune.Save() } }) } });
            return Open((p.Doc == null ? StreamRoom.Call("POST", Url, body) : StreamRoom.Call("PUT", Url + "/" + p.Doc, body)) as Dictionary<string, object>);
        }
        public void Drop(string doc) => StreamRoom.Call("DELETE", Url + "/" + doc);

        /// <summary>Brings the server up to date with the presets that are to be there, and gives back all there are.</summary>
        public List<SharedPreset> Sync(string card, IEnumerable<Preset> own, string me)
        {
            var all = Read();
            foreach (var p in own.Where(p => p.Shared))
            {
                var want = new SharedPreset { Card = card, Name = p.Name, Tune = p.Tune, By = p.By ?? me }; var mine = all.FirstOrDefault(x => x.Mine && x.Card == card && string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase));
                if (mine != null ? mine.Tune.Same(p.Tune) && mine.By == want.By : all.Any(x => x.Like(want))) continue;      // there already
                want.Doc = mine?.Doc; var done = Put(want); if (mine != null) all.Remove(mine); if (done != null) all.Insert(0, done);
            }
            return all;
        }
    }
}
