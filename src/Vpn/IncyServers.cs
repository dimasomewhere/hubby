using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace EdgeMixer
{
    /// <summary>A server in the list of INCY. The address is only for the test of its delay: it is never shown, kept or logged.</summary>
    public sealed class VpnServer
    {
        public string Id, Name, Address;
        public int Port;
        public bool Favorite;
        /// <summary>It does not answer on a TCP port (Hysteria, WireGuard).</summary>
        public bool Udp;
    }

    /// <summary>
    /// What INCY keeps on this computer: its servers (SQLite), those marked as favourites and the chosen one (preferences.json).
    /// It has no link that chooses a server, so another one is written there while INCY is closed.
    /// </summary>
    static class IncyServers
    {
        static readonly string Prefs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "incy", "preferences.json");
        static readonly string Base = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "incy", "incy.db");

        const string Chosen = "(\"selectedServerId\"\\s*:\\s*)(null|\"(?:[^\"\\\\]|\\\\.)*\")";

        /// <summary>Changes when INCY has written something.</summary>
        public static (DateTime, DateTime, DateTime) Stamp => (File.GetLastWriteTimeUtc(Prefs), File.GetLastWriteTimeUtc(Base), File.GetLastWriteTimeUtc(Base + "-wal"));

        /// <summary>The servers in the order of INCY, the id of the chosen one, and whether INCY takes all traffic (its tunnel).</summary>
        public static (List<VpnServer> Servers, string Current, bool Tunnel) Read()
        {
            if (!File.Exists(Prefs) || !File.Exists(Base)) return (new List<VpnServer>(), null, false);
            using var stream = new FileStream(Prefs, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var prefs = JsonDocument.Parse(stream);
            string Text(string name) => prefs.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var marks = prefs.RootElement.TryGetProperty("favoriteFingerprints", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()).ToHashSet() : new HashSet<string>();
            return (Servers(Base, marks), Text("selectedServerId"), Mode(prefs.RootElement).Tunnel);
        }

        /// <summary>How INCY takes the traffic: SYSTEM_PROXY, TUN or PROXY_ONLY ("Server" in its window). In the last one it changes
        /// nothing in Windows and only opens the port of its settings; that port is told here, 0 in the other modes.</summary>
        public static (bool Tunnel, int ServerPort) Mode(JsonElement prefs)
        {
            string mode = prefs.TryGetProperty("tunnelMode", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            bool server = mode == "PROXY_ONLY";
            return (mode != null && mode != "SYSTEM_PROXY" && !server,
                    server && prefs.TryGetProperty("socksPort", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int port) && port is > 0 and < 65536 ? port : 0);
        }

        static DateTime _portStamp;
        static int _port;

        /// <summary>The port INCY opens in its server mode when it is connected, 0 in the other modes. Read anew when its settings change.</summary>
        public static int ServerPort()
        {
            var stamp = File.GetLastWriteTimeUtc(Prefs);
            if (stamp == _portStamp) return _port;
            try
            {
                using var stream = new FileStream(Prefs, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var prefs = JsonDocument.Parse(stream);
                (_port, _portStamp) = (Mode(prefs.RootElement).ServerPort, stamp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }   // INCY is writing it: the next look reads it
            return _port;
        }

        static readonly string[] Columns =
        {
            "id", "name", "address", "port", "subscriptionId", "proxyProtocol", "security", "publicKey", "sni", "uuid", "password", "username", "network",
            "path", "host", "headerType", "serviceName", "xhttpMode", "flow", "xhttpExtra", "amneziaConfText", "fullConfigJson",
        };

        /// <summary>INCY tells a favourite by a line made of the settings of the server; the same line is made here.</summary>
        public static string Mark(Func<string, string> field)
        {
            string F(string name) => field(name) ?? "";
            string Low(string name) => F(name).ToLowerInvariant();
            string from = field("subscriptionId") ?? "manual";
            if (field("fullConfigJson") != null) return from + ":fullconfig:" + F("name").Trim().ToLowerInvariant();
            string own = field("amneziaConfText") is string conf ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(conf))).ToLowerInvariant() : "";
            string who = string.IsNullOrWhiteSpace(field("uuid")) ? F("password") : F("uuid");
            return string.Join(":", from, Low("address"), F("port"), F("proxyProtocol"), Low("security"), Low("publicKey"), Low("sni"), who, F("username"), Low("network"),
                               F("path"), Low("host"), F("headerType"), F("serviceName"), F("xhttpMode"), F("flow"), F("xhttpExtra"), own);
        }

        /// <summary>Without flags and other pictures: Windows draws flags as two letters.</summary>
        public static string Plain(string name)
        {
            var sb = new StringBuilder();
            foreach (var rune in (name ?? "").EnumerateRunes())
                if (!(rune.Value >= 0x1F000 || rune.Value is >= 0x2600 and <= 0x27BF or 0xFE0F or 0x200D or 0x20E3)) sb.Append(rune.ToString());
            string text = Regex.Replace(sb.ToString(), @"\s+", " ").Trim().Trim('|', '-', '·', '•').Trim();
            return text.Length > 0 ? text : name;
        }

        static List<VpnServer> Servers(string file, HashSet<string> marks)
        {
            var found = new List<VpnServer>();
            IntPtr db = IntPtr.Zero, query = IntPtr.Zero;
            try
            {
                Need(sqlite3_open_v2(Utf8(file), out db, 1, IntPtr.Zero));   // read only
                sqlite3_busy_timeout(db, 500);
                string sql = "SELECT " + string.Join(",", Columns.Select(c => "s." + c)) + " FROM servers s LEFT JOIN subscriptions g ON g.id = s.subscriptionId"
                             + " WHERE g.id IS NULL OR g.isEnabled <> 0 ORDER BY g.id IS NULL, g.orderIndex, g.createdAt, s.orderIndex";
                Need(sqlite3_prepare_v2(db, Utf8(sql), -1, out query, IntPtr.Zero));
                int step;
                while ((step = sqlite3_step(query)) == 100)
                {
                    string Field(string name) => Marshal.PtrToStringUTF8(sqlite3_column_text(query, Array.IndexOf(Columns, name)));
                    if (Field("id") is not string id) continue;
                    string net = (Field("network") + " " + Field("proxyProtocol")).ToLowerInvariant();
                    found.Add(new VpnServer
                    {
                        Id = id, Name = Plain(Field("name")), Address = Field("address"), Port = int.TryParse(Field("port"), out int port) ? port : 0, Favorite = marks.Contains(Mark(Field)),
                        Udp = new[] { "hysteria", "hy2", "wireguard", "awg", "amnezia", "tuic", "kcp", "quic" }.Any(net.Contains),
                    });
                }
                if (step != 101) throw new InvalidOperationException("SQLite " + step);
            }
            finally
            {
                if (query != IntPtr.Zero) sqlite3_finalize(query);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
            return found;
        }

        /// <summary>The settings of INCY with another chosen server, everything else as it was; null if there is no such line in them.</summary>
        public static string Rewrite(string prefs, string server) =>
            Regex.IsMatch(server ?? "", @"^[\w-]+$") && Regex.Matches(prefs, Chosen).Count == 1 ? Regex.Replace(prefs, Chosen, m => m.Groups[1].Value + "\"" + server + "\"") : null;

        /// <summary>Closes INCY and chooses this server for its next start. Only while its VPN is off: closing it would cut the connection.</summary>
        public static bool Choose(VpnClient incy, string server)
        {
            try
            {
                if (Rewrite(File.ReadAllText(Prefs), server) == null || !Close(incy)) return false;
                string text = Rewrite(File.ReadAllText(Prefs), server);   // INCY may have written while it closed
                if (text == null) return false;
                string aside = Prefs + ".hubby";
                File.WriteAllText(aside, text);   // UTF-8 without a mark, as INCY writes it
                File.Move(aside, Prefs, true);
                return true;
            }
            catch (Exception ex) { Log.Error("vpn server", ex); return false; }
        }

        static bool Close(VpnClient incy)
        {
            var running = Process.GetProcessesByName(incy.Id).Where(p => VpnService.Whose(AudioService.ProcessPath(p.Id), p.ProcessName, new[] { incy }) != null).ToList();
            bool Gone(int ms)
            {
                var until = Stopwatch.StartNew();
                while (running.Any(p => !p.HasExited)) { if (until.ElapsedMilliseconds > ms) return false; Thread.Sleep(50); }
                return true;
            }
            try
            {
                if (running.Count == 0) return true;
                Thread.Sleep(500);   // it writes that it has disconnected
                foreach (var p in running) if (!p.HasExited) p.CloseMainWindow();
                if (Gone(3000)) return true;
                foreach (var p in running) if (!p.HasExited) p.Kill();   // with a tray icon it only hides its window
                return Gone(3000);
            }
            finally { foreach (var p in running) p.Dispose(); }
        }

        static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");
        static void Need(int result) { if (result != 0) throw new InvalidOperationException("SQLite " + result); }

        // SQLite is a part of Windows
        const string Lib = "winsqlite3.dll";
        [DllImport(Lib)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr query, IntPtr tail);
        [DllImport(Lib)] static extern int sqlite3_step(IntPtr query);
        [DllImport(Lib)] static extern IntPtr sqlite3_column_text(IntPtr query, int column);
        [DllImport(Lib)] static extern int sqlite3_finalize(IntPtr query);
        [DllImport(Lib)] static extern int sqlite3_close(IntPtr db);
    }
}
