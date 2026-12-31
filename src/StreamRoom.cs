// StreamRoom.cs – the streaming page's room, seen from here: who is streaming, and the chat. What is written there is sealed
// (AES-256 + HMAC-SHA256) the same way as the page does it. And for its YouTube studio: which of the chosen windows is in front.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace BatteryWidget
{
    /// <summary>Whose streaming page a new user means. There is no address in this program: Windows writes down where a file was downloaded from, and
    /// when that was a Li'Server's own download page, its streaming page is the one. Else an address of one that was just copied.</summary>
    public static class Origin
    {
        public static string Here()
        {
            if (!Native.OnWindows) return null;
            try
            {
                IntPtr h = Native.CreateFile(WinUtil.ExePath + ":Zone.Identifier", Native.GENERIC_READ, Native.FILE_SHARE_RW, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero); if (h == new IntPtr(-1)) return null;
                using (var f = new System.IO.FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(h, true), System.IO.FileAccess.Read)) { var b = new byte[4096]; int n = f.Read(b, 0, b.Length); return From(Encoding.UTF8.GetString(b, 0, n)); }
            }
            catch { return null; }
        }
        /// <summary>note: what Windows wrote (HostUrl = the file, ReferrerUrl = the page with the link).</summary>
        public static string From(string note)
        {
            Func<string, Uri> line = k => { var m = Regex.Match(note ?? "", "^" + k + @"=(\S+)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase); Uri u; return m.Success && Uri.TryCreate(m.Groups[1].Value, UriKind.Absolute, out u) ? u : null; };
            var file = line("HostUrl"); if (file != null && file.AbsolutePath.StartsWith("/releases/batterywidget/", StringComparison.OrdinalIgnoreCase))
            {
                var page = Regex.Match(Uri.UnescapeDataString(file.Query), @"[?&]page=(/[\w-]{1,60}/)(?:&|$)"); return StreamLink.Parse(file.GetLeftPart(UriPartial.Authority) + (page.Success ? page.Groups[1].Value : "/streaming/"))?.Base;
            }
            return Copied(line("ReferrerUrl")?.AbsoluteUri);
        }
        /// <summary>The text is the address of a streaming page and nothing else, or null.</summary>
        public static string Copied(string text) => Regex.IsMatch((text ?? "").Trim(), @"^https://[^/\s@]+/streaming(/|/index\.html)?([?#]\S*)?$", RegexOptions.IgnoreCase) ? StreamLink.Parse(text)?.Base : null;
    }

    /// <summary>The address of a streaming page. Everybody who has the page open is in the same room, so the address is all there is to know.</summary>
    public class StreamLink
    {
        const string Open = "open-room-of-this-page";                      // the same word as in the page
        public string Base, Room;
        byte[] _aes, _mac;

        /// <summary>https://server/page/, also without https:// or the last slash. What comes after # (older links) is left out.</summary>
        public static StreamLink Parse(string text)
        {
            try
            {
                text = (text ?? "").Trim(); int cut = text.IndexOfAny(new[] { '#', '?' }); if (cut >= 0) text = text.Substring(0, cut);
                if (Regex.IsMatch(text, @"^[\w-]+(\.[\w-]+)+(:\d+)?/\S+$")) text = "https://" + text;
                var u = new Uri(text); if (u.Scheme != "https" && !(u.Scheme == "http" && u.IsLoopback)) return null;
                string path = u.AbsolutePath; if (!path.EndsWith("/")) path = path.Substring(path.LastIndexOf('/')).Contains(".") ? path.Substring(0, path.LastIndexOf('/') + 1) : path + "/";
                if (path == "/") return null;                              // the server itself, not a page on it
                var l = new StreamLink { Base = u.GetLeftPart(UriPartial.Authority) + path };
                using (var h = new HMACSHA256(Encoding.UTF8.GetBytes(Open)))
                {
                    Func<string, byte[]> part = s => h.ComputeHash(Encoding.UTF8.GetBytes(s));
                    l.Room = string.Concat(part("room").Take(12).Select(b => b.ToString("x2"))); l._aes = part("encrypt"); l._mac = part("sign");
                }
                return l;
            }
            catch { return null; }
        }

        /// <summary>what: "live" asks for the screen at once, "watch" only opens the page.</summary>
        /// word: what this widget signs with when it stops the stream (behind the #: a browser doesn't send that to a server).
        public string Page(string name, string dev, string what, string word = null) => Base + "#n=" + Uri.EscapeDataString(name) + "&d=" + Uri.EscapeDataString(dev) + (string.IsNullOrEmpty(word) ? "" : "&c=" + word) + "&a=" + what;

        /// <summary>The page for streaming to YouTube; it asks this widget which of the chosen windows is in front.</summary>
        public string Studio(string dev) => Base + "youtube.html#d=" + Uri.EscapeDataString(dev);

        public string Seal(string kind, object o)
        {
            byte[] iv = new byte[16], ct; using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(iv);
            using (var aes = Aes.Create()) { aes.Key = _aes; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; var p = Encoding.UTF8.GetBytes(Cfg.ToJson(o)); using (var e = aes.CreateEncryptor()) ct = e.TransformFinalBlock(p, 0, p.Length); }
            return Convert.ToBase64String(iv.Concat(ct).Concat(Mac(kind, iv, ct)).ToArray());
        }
        public Dictionary<string, object> Unseal(string kind, string x)
        {
            try
            {
                var u = Convert.FromBase64String(x); if (u.Length < 64) return null;
                byte[] iv = u.Take(16).ToArray(), ct = u.Skip(16).Take(u.Length - 48).ToArray(), mac = Mac(kind, iv, ct); int bad = 0;
                for (int i = 0; i < 32; i++) bad |= mac[i] ^ u[u.Length - 32 + i];
                if (bad != 0) return null;
                using (var aes = Aes.Create()) { aes.Key = _aes; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; using (var d = aes.CreateDecryptor()) return Cfg.FromJson(Encoding.UTF8.GetString(d.TransformFinalBlock(ct, 0, ct.Length))) as Dictionary<string, object>; }
            }
            catch { return null; }
        }
        byte[] Mac(string kind, byte[] iv, byte[] ct) { using (var h = new HMACSHA256(_mac)) return h.ComputeHash(Encoding.UTF8.GetBytes(kind + "|").Concat(iv).Concat(ct).ToArray()); }
    }

    public class ChatMsg { public string Id, Name, Text; public bool Mine; public double At; public DateTime Time => new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(At).ToLocalTime(); }

    /// <summary>Follows a room. Nothing here is on the UI thread; the events come from the threads that listen.</summary>
    public class StreamRoom
    {
        class Person { public string Dev, Name, Key; public bool Live, Chat; public double At; }
        readonly StreamLink _l; readonly string _dev;
        readonly Dictionary<string, Person> _people = new Dictionary<string, Person>();       // by document
        readonly HashSet<string> _known = new HashSet<string>();                              // chat messages already told about
        readonly CancellationTokenSource _stop = new CancellationTokenSource();
        readonly object _lock = new object();
        double _server; DateTime _serverAt = DateTime.UtcNow;                                  // the server's clock
        /// <summary>Somebody came, went, or started or stopped streaming.</summary>
        public event Action Changed;
        /// <summary>A message; the second one is false for those that were there from the start.</summary>
        public event Action<ChatMsg, bool> Message;
        public volatile bool Online; public volatile string Problem;

        public StreamRoom(StreamLink l, string dev) { _l = l; _dev = dev; }
        public void Start() { Listen("s", 200, OnPerson, () => { lock (_lock) _people.Clear(); }); Listen("c", 50, OnChat, () => { }); Listen("w", 20, OnAsk, () => { lock (_lock) _asks.Clear(); }); }
        public void Stop() { _stop.Cancel(); }

        // ---- "Follow my windows" in the studio -----------------------------------------------------
        // The studio writes down which windows its owner chose (their numbers in Windows, nothing else) and gets back which of them are
        // open, the one in front first. Other windows are never told about, and nothing is looked at when nobody asks.
        class Ask { public string Id; public HashSet<long> Watch; public double At; public long Last; public string Said; public DateTime SaidAt; public string Doc; }
        readonly Dictionary<string, Ask> _asks = new Dictionary<string, Ask>(); Thread _eyes;

        void OnAsk(Dictionary<string, object> d, bool fresh)
        {
            string id = Cfg.S(d, "id"); double at = Cfg.N(d, "updated") ?? 0; var v = _l.Unseal("w", Cfg.S(Cfg.SubDict(d, "data"), "x") ?? ""); if (id == null || v == null) return;
            Saw(at); if (Cfg.N(v, "ask") != 1 || Cfg.S(v, "dev") != _dev || Now - at > 65) return;
            var w = new HashSet<long>(); foreach (var x in ((v.ContainsKey("watch") ? v["watch"] : null) as IEnumerable ?? new object[0]).OfType<string>().Take(20)) { long n; if (long.TryParse(x, out n)) w.Add(n); }
            lock (_lock)
            {
                Ask a; if (!_asks.TryGetValue(id, out a)) _asks[id] = a = new Ask { Id = Cfg.S(v, "id") };
                a.Watch = w; a.At = at;
                if (_eyes == null || !_eyes.IsAlive) { _eyes = new Thread(Look) { IsBackground = true, Name = "stream-windows" }; _eyes.Start(); }
            }
        }
        void Look()
        {
            while (!_stop.IsCancellationRequested)
            {
                List<Ask> now; List<Ask> gone;
                lock (_lock) { gone = _asks.Values.Where(a => Now - a.At > 65).ToList(); foreach (var k in _asks.Where(p => gone.Contains(p.Value)).Select(p => p.Key).ToList()) _asks.Remove(k); now = _asks.Values.ToList(); if (now.Count == 0) _eyes = null; }
                foreach (var a in now)
                    try
                    {
                        var open = WindowEyes.Open(a.Watch, ref a.Last); string say = string.Join(",", open);
                        if (say == a.Said && (DateTime.UtcNow - a.SaidAt).TotalSeconds < 20) continue;
                        string body = Cfg.ToJson(new Dictionary<string, object> { { "x", _l.Seal("w", new Dictionary<string, object> { { "v", 1 }, { "to", a.Id }, { "front", open.Select(h => h.ToString()).ToArray() } }) } });
                        if (a.Doc != null) try { Call("PUT", Url("w") + "/" + a.Doc, body); } catch (WebException ex) when ((ex.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound) { a.Doc = null; }
                        if (a.Doc == null) a.Doc = Cfg.S(Call("POST", Url("w"), body) as Dictionary<string, object>, "id");
                        a.Said = say; a.SaidAt = DateTime.UtcNow;
                    }
                    catch (Exception) { if (_stop.Token.WaitHandle.WaitOne(1500)) return; }
                foreach (var a in gone) Away(a);
                if (now.Count == 0 || _stop.Token.WaitHandle.WaitOne(100)) return;
            }
        }
        void Away(Ask a) { if (a.Doc != null) try { Call("DELETE", Url("w") + "/" + a.Doc); } catch (Exception) { } }

        double Now => _server + (DateTime.UtcNow - _serverAt).TotalSeconds;
        void Saw(double t) { if (t > Now) { _server = t; _serverAt = DateTime.UtcNow; } }
        List<Person> Here() { lock (_lock) return _people.Values.Where(p => Now - p.At < 65).ToList(); }
        public bool ImThere => Here().Any(p => p.Dev == _dev);
        public bool ImLive => Here().Any(p => p.Dev == _dev && p.Live);
        /// <summary>Asks my own page to stop. The note is for this one stream only, and signed: nobody else in the room can do it. Gives back the note's place, for Forget.</summary>
        public string Stop(string word)
        {
            string k = Here().Where(p => p.Dev == _dev && p.Live).Select(p => p.Key).FirstOrDefault(); if (k == null) return null;
            string sig; using (var h = new HMACSHA256(Encoding.UTF8.GetBytes(word))) sig = string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes("stop|" + k)).Select(b => b.ToString("x2")));
            return Cfg.S(Call("POST", Url("w"), Cfg.ToJson(new Dictionary<string, object> { { "x", _l.Seal("w", new Dictionary<string, object> { { "v", 1 }, { "stop", _dev }, { "k", k }, { "sig", sig } }) } })) as Dictionary<string, object>, "id");
        }
        public void Forget(string note) { if (note != null) try { Call("DELETE", Url("w") + "/" + note); } catch (Exception) { } }
        /// <summary>The page is in front of me with its chat open: no need to pop up as well.</summary>
        public bool ChatInFront => Here().Any(p => p.Dev == _dev && p.Chat);
        public List<string> OthersLive => Here().Where(p => p.Dev != _dev && p.Live).Select(p => p.Name == "" ? "Somebody" : p.Name).Distinct().ToList();
        /// <summary>The others with the page open: names, and how many without one.</summary>
        public List<string> Others
        {
            get
            {
                var o = Here().Where(p => p.Dev != _dev).GroupBy(p => p.Dev).Select(g => g.First().Name).ToList(); int guests = o.Count(n => n == "");
                var l = o.Where(n => n != "").Distinct().ToList(); if (guests > 0) l.Add(guests == 1 ? "1 guest" : guests + " guests"); return l;
            }
        }

        string Url(string kind) => _l.Base + "_db/" + kind + "-" + _l.Room;
        public static object Call(string method, string url, string body = null)
        {
            var r = (HttpWebRequest)WebRequest.Create(url); r.Method = method; r.Timeout = 15000; r.ReadWriteTimeout = 15000; r.UserAgent = "BatteryWidget";
            if (body != null) { var b = Encoding.UTF8.GetBytes(body); r.ContentType = "application/json"; r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
            using (var a = r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) return Cfg.FromJson(s.ReadToEnd());
        }
        public static string Why(Exception ex)
        {
            var h = (ex as WebException)?.Response as HttpWebResponse; int code = h == null ? 0 : (int)h.StatusCode;
            return code == 403 ? "The page isn't open yet. Its owner opens it by going there once, signed in to Li'Server." : code == 404 ? "There is no streaming page at that address." : code == 429 ? "The server is busy. Try again in a moment." : "The server can't be reached.";
        }
        /// <summary>Asks the server once; throws when there is no streaming page.</summary>
        public void Check() => Call("GET", Url("c") + "?limit=1");

        /// <summary>Sends a message to the room; throws when it didn't get there.</summary>
        public ChatMsg Send(string name, string text)
        {
            var d = Call("POST", Url("c"), Cfg.ToJson(new Dictionary<string, object> { { "x", _l.Seal("c", new Dictionary<string, object> { { "v", 1 }, { "dev", _dev }, { "name", name }, { "text", text } }) } })) as Dictionary<string, object>;
            OnChat(d, true); return new ChatMsg { Id = Cfg.S(d, "id"), Name = name, Text = text, Mine = true, At = Cfg.N(d, "created") ?? 0 };
        }

        void OnPerson(Dictionary<string, object> d, bool fresh)
        {
            string id = Cfg.S(d, "id"); double at = Cfg.N(d, "updated") ?? 0; var v = _l.Unseal("s", Cfg.S(Cfg.SubDict(d, "data"), "x") ?? ""); if (id == null || v == null) return;
            Saw(at); lock (_lock) _people[id] = new Person { Dev = Cfg.S(v, "dev"), Name = Short(Cfg.S(v, "name"), ""), Live = Cfg.SubDict(v, "live").Count > 0, Key = Cfg.S(Cfg.SubDict(v, "live"), "k"), Chat = Cfg.N(v, "chat") == 1, At = at };
            Changed?.Invoke();
        }
        void OnChat(Dictionary<string, object> d, bool fresh)
        {
            string id = Cfg.S(d, "id"); lock (_lock) if (id == null || !_known.Add(id)) return;
            var v = _l.Unseal("c", Cfg.S(Cfg.SubDict(d, "data"), "x") ?? ""); string text = v == null ? null : Cfg.S(v, "text"); if (string.IsNullOrEmpty(text)) return;
            if (text.Length > 2000) text = text.Substring(0, 2000);
            Message?.Invoke(new ChatMsg { Id = id, Name = Short(Cfg.S(v, "name"), "Guest"), Text = text, Mine = Cfg.S(v, "dev") == _dev, At = Cfg.N(d, "created") ?? 0 }, fresh);
        }
        static string Short(string s, string none) => string.IsNullOrEmpty(s) ? none : s.Length > 40 ? s.Substring(0, 40) : s;
        void Gone(string id) { bool was; lock (_lock) was = _people.Remove(id); if (was) Changed?.Invoke(); }

        /// <summary>Keeps a line open to one of the room's collections. After every new connection the whole list is read, so nothing is missed.</summary>
        void Listen(string kind, int limit, Action<Dictionary<string, object>, bool> onDoc, Action clear)
        {
            new Thread(() =>
            {
                int wait = 2000; bool first = true;
                while (!_stop.IsCancellationRequested)
                {
                    try
                    {
                        using (var ws = new ClientWebSocket())
                        {
                            string url = "ws" + Url(kind).Substring(4) + "/_ws";
                            if (!ws.ConnectAsync(new Uri(url), _stop.Token).Wait(20000, _stop.Token)) throw new TimeoutException();
                            var list = Call("GET", Url(kind) + "?limit=" + limit) as IEnumerable; clear();
                            foreach (var d in (list ?? new object[0]).OfType<Dictionary<string, object>>().Reverse()) onDoc(d, !first);
                            first = false; wait = 2000; if (kind != "w") { Online = true; Problem = null; Changed?.Invoke(); }
                            var buf = new byte[65536];
                            while (ws.State == WebSocketState.Open)
                            {
                                using (var ms = new MemoryStream())
                                {
                                    WebSocketReceiveResult r;
                                    do { var t = ws.ReceiveAsync(new ArraySegment<byte>(buf), _stop.Token); t.Wait(_stop.Token); r = t.Result; if (r.MessageType == WebSocketMessageType.Close) throw new IOException("closed"); ms.Write(buf, 0, r.Count); if (ms.Length > 8 << 20) throw new IOException("too much"); } while (!r.EndOfMessage);
                                    var e = Cfg.FromJson(Encoding.UTF8.GetString(ms.ToArray())) as Dictionary<string, object>; if (e == null) continue;
                                    string type = Cfg.S(e, "type");
                                    if (type == "delete")
                                    {
                                        if (kind == "w") { Ask a = null; string k = Cfg.S(e, "doc_id"); lock (_lock) if (k != null && _asks.TryGetValue(k, out a)) _asks.Remove(k); if (a != null) Away(a); }
                                        if (kind != "s") continue;
                                        if (e.ContainsKey("doc_id")) Gone(Cfg.S(e, "doc_id")); else { clear(); foreach (var d in ((Call("GET", Url(kind) + "?limit=" + limit) as IEnumerable) ?? new object[0]).OfType<Dictionary<string, object>>()) onDoc(d, true); Changed?.Invoke(); }     // an older server doesn't say who
                                    }
                                    else if (type == "clear") { clear(); Changed?.Invoke(); }
                                    else { var d = Cfg.SubDict(e, "doc"); if (d.ContainsKey("big")) d = Call("GET", Url(kind) + "/" + Cfg.S(d, "id")) as Dictionary<string, object>; if (d != null) onDoc(d, true); }
                                }
                            }
                        }
                    }
                    catch (OperationCanceledException) { break; }
                    catch (Exception ex)
                    {
                        if (_stop.IsCancellationRequested) break; if (kind == "w") { if (_stop.Token.WaitHandle.WaitOne(wait)) break; wait = Math.Min(60000, wait * 2); continue; }
                        var w = (ex as AggregateException)?.GetBaseException() ?? ex; if (w is WebException) Problem = Why(w); else if (!(w is IOException) && Problem == null) Problem = "The server can't be reached.";
                    }
                    Online = false; Changed?.Invoke();
                    if (_stop.Token.WaitHandle.WaitOne(wait)) break;
                    wait = Math.Min(60000, wait * 2);
                }
            }) { IsBackground = true, Name = "stream-" + kind }.Start();
        }
    }

    /// <summary>Which of some windows are open, and which one is in front. A minimised one is not, and neither is one on another desktop.</summary>
    public static class WindowEyes
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
        /// <summary>For tests: the open windows from the front to the back, and the one that has the keyboard.</summary>
        public static Func<ICollection<long>, KeyValuePair<List<long>, long[]>> Sim;

        public static List<long> Open(ICollection<long> watch, ref long last)
        {
            KeyValuePair<List<long>, long[]> now;
            if (Sim != null) now = Sim(watch);
            else if (!Native.OnWindows || watch.Count == 0) return new List<long>();
            else
            {
                var order = new List<long>(); DeskNative.EnumWindows((h, l) => { if (watch.Contains(h.ToInt64()) && Shown(h)) order.Add(h.ToInt64()); return true; }, IntPtr.Zero);      // Windows gives them from the front to the back
                IntPtr f = Native.GetForegroundWindow(); now = new KeyValuePair<List<long>, long[]>(order, new[] { DeskNative.GetAncestor(f, 2).ToInt64(), DeskNative.GetAncestor(f, 3).ToInt64() });      // the window itself, and the one that a dialog belongs to
            }
            return Pick(now.Key, now.Value, ref last);
        }
        static bool Shown(IntPtr h) { int cloaked; return Native.IsWindowVisible(h) && !PinNative.IsIconic(h) && !(DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0); }

        /// <summary>The one I use is first. When I use something else (the studio, the chat), the one I used last stays first for as long as it is open.</summary>
        public static List<long> Pick(List<long> open, long[] used, ref long last)
        {
            long first = used.FirstOrDefault(open.Contains), l = last; if (first == 0 && open.Contains(l)) first = l; if (first == 0) first = open.FirstOrDefault();
            if (first != 0) last = first;
            return first == 0 ? new List<long>() : new[] { first }.Concat(open.Where(h => h != first)).ToList();
        }
    }
}
