// Browsers.cs – the web browsers on this PC, so that the streaming page can be opened in the one you choose.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace BatteryWidget
{
    public sealed class Browser
    {
        /// <summary>Its name in Windows' own list, which stays the same when the browser is updated.</summary>
        public string Id, Name, Exe;
        /// <summary>The one that Windows opens links in.</summary>
        public bool Standard;
        /// <summary>Firefox and those built on it: a shared screen is made on the processor there, so a game becomes blurry and slow for those who watch.</summary>
        public bool Weak => Browsers.FirefoxKind.Contains((Path.GetFileNameWithoutExtension((Exe ?? "").Replace('\\', '/')) ?? "").ToLowerInvariant());
        public Image Icon()
        {
            try { using (var i = System.Drawing.Icon.ExtractAssociatedIcon(Exe)) return i?.ToBitmap(); } catch { return null; }
        }
    }

    public static class Browsers
    {
        internal static readonly string[] FirefoxKind = { "firefox", "waterfox", "librewolf", "floorp", "zen", "palemoon" };
        /// <summary>For the tests.</summary>
        public static Func<List<Browser>> Sim;

        /// <summary>Those that can be started, as Windows lists them. Chrome and Edge first, the Firefox kind last.</summary>
        public static List<Browser> All()
        {
            var l = new List<Browser>();
            if (Sim != null) l = Sim(); else if (Native.OnWindows) l = Read();
            Func<Browser, int> place = b => b.Weak ? 9 : b.Name.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : b.Name.IndexOf("Edge", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 2;
            return l.OrderBy(place).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static List<Browser> Read()
        {
            var l = new List<Browser>(); string mine = "";
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice")) mine = k?.GetValue("ProgId") as string ?? ""; } catch { }
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    try
                    {
                        using (var root = RegistryKey.OpenBaseKey(hive, view)) using (var all = root.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet"))
                            foreach (var id in all?.GetSubKeyNames() ?? new string[0])
                                try
                                {
                                    using (var k = all.OpenSubKey(id)) using (var c = k?.OpenSubKey(@"shell\open\command")) using (var cap = k?.OpenSubKey("Capabilities")) using (var url = cap?.OpenSubKey("URLAssociations"))
                                    {
                                        string exe = ExeOf(c?.GetValue(null) as string); if (exe == null || !File.Exists(exe)) continue;
                                        if (string.Equals(Path.GetFileName(exe), "iexplore.exe", StringComparison.OrdinalIgnoreCase)) continue;      // opens Edge or nothing
                                        if (l.Any(b => string.Equals(b.Exe, exe, StringComparison.OrdinalIgnoreCase))) continue;
                                        l.Add(new Browser { Id = id, Exe = exe, Name = Called(k.GetValue(null) as string, cap?.GetValue("ApplicationName") as string, exe), Standard = mine != "" && string.Equals(url?.GetValue("https") as string, mine, StringComparison.OrdinalIgnoreCase) });
                                    }
                                }
                                catch { }
                    }
                    catch { }
            return l;
        }

        /// <summary>The program in a command from the registry: "C:\…\chrome.exe" --something. Null: nothing usable.</summary>
        public static string ExeOf(string command)
        {
            string s = (command ?? "").Trim(); if (s == "") return null;
            if (s[0] == '"') { int end = s.IndexOf('"', 1); s = end > 1 ? s.Substring(1, end - 1) : ""; }
            else { int exe = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (exe > 0) s = s.Substring(0, exe + 4); }
            s = Environment.ExpandEnvironmentVariables(s); return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s : null;
        }
        /// <summary>What people call it. Some have a reference to a text in a file ("@…") or nothing at all in place of a name.</summary>
        public static string Called(string name, string other, string exe)
        {
            foreach (var n in new[] { name, other }) if (!string.IsNullOrWhiteSpace(n) && n.Trim()[0] != '@') return n.Trim();
            string f = Path.GetFileNameWithoutExtension((exe ?? "").Replace('\\', '/')); return f == "" ? "Browser" : char.ToUpperInvariant(f[0]) + f.Substring(1);
        }
    }
}
