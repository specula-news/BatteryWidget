// StreamRoom.cs – the streaming page's room, seen from here: who is streaming, and the chat. What is written there is sealed
// (AES-256 + HMAC-SHA256) the same way as the page does it.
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
        public string Page(string name, string dev, string what) => Base + "#n=" + Uri.EscapeDataString(name) + "&d=" + Uri.EscapeDataString(dev) + "&a=" + what;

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
        class Person { public string Dev, Name; public bool Live, Chat; public double At; }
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
        public void Start() { Listen("s", 200, OnPerson, () => { lock (_lock) _people.Clear(); }); Listen("c", 50, OnChat, () => { }); }
        public void Stop() { _stop.Cancel(); }

        double Now => _server + (DateTime.UtcNow - _serverAt).TotalSeconds;
        void Saw(double t) { if (t > Now) { _server = t; _serverAt = DateTime.UtcNow; } }
        List<Person> Here() { lock (_lock) return _people.Values.Where(p => Now - p.At < 65).ToList(); }
        public bool ImThere => Here().Any(p => p.Dev == _dev);
        public bool ImLive => Here().Any(p => p.Dev == _dev && p.Live);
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
        object Call(string method, string url, string body = null)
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
            Saw(at); lock (_lock) _people[id] = new Person { Dev = Cfg.S(v, "dev"), Name = Short(Cfg.S(v, "name"), ""), Live = Cfg.SubDict(v, "live").Count > 0, Chat = Cfg.N(v, "chat") == 1, At = at };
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
                            first = false; wait = 2000; Online = true; Problem = null; Changed?.Invoke();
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
                        if (_stop.IsCancellationRequested) break;
                        var w = (ex as AggregateException)?.GetBaseException() ?? ex; if (w is WebException) Problem = Why(w); else if (!(w is IOException) && Problem == null) Problem = "The server can't be reached.";
                    }
                    Online = false; Changed?.Invoke();
                    if (_stop.Token.WaitHandle.WaitOne(wait)) break;
                    wait = Math.Min(60000, wait * 2);
                }
            }) { IsBackground = true, Name = "stream-" + kind }.Start();
        }
    }
}
