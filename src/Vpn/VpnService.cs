using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace EdgeMixer
{
    /// <summary>A VPN program that takes orders by links of its own: incy://connect, happ://disconnect.</summary>
    public sealed class VpnClient
    {
        public string Id, Name, Folder;
        /// <summary>The network adapters it makes in the tunnel mode.</summary>
        public string[] Adapters;
    }

    /// <summary>
    /// INCY and Happ: which of them is installed, which one is on, and the order to connect or to disconnect. The programs do
    /// not tell their state, Windows does: the system proxy leads to a port of the program, or its tunnel adapter is up.
    /// INCY in its server mode does neither: there the port of its settings is open while it is connected.
    /// The servers of INCY, their choice and the test of their delay are here too (see <see cref="IncyServers"/>).
    /// </summary>
    public sealed class VpnService
    {
        static readonly VpnClient[] Known =
        {
            new VpnClient { Id = "incy", Name = "INCY", Adapters = new[] { "incy", "wintun" } },
            new VpnClient { Id = "happ", Name = "Happ", Adapters = new[] { "happ" } },
        };

        static readonly TimeSpan Patience = TimeSpan.FromSeconds(15), PatienceStart = TimeSpan.FromSeconds(45);   // INCY starts anew for another server

        readonly DispatcherTimer _timer;
        bool _looking, _watched;
        DateTime _asked;
        TimeSpan _patience = Patience;

        /// <summary>Those installed.</summary>
        public List<VpnClient> Clients { get; private set; } = new List<VpnClient>();
        /// <summary>The one that is connected now, or null.</summary>
        public VpnClient On { get; private set; }
        /// <summary>What was asked for and has not happened yet.</summary>
        public bool? Wanted { get; private set; }
        public event Action Changed;

        /// <summary>Gives the order. The checks put their own here.</summary>
        public Action<string> Open = link => Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();

        // ------------------------------------------------------------------ the servers of INCY

        /// <summary>All servers INCY has, in its order.</summary>
        public List<VpnServer> Servers { get; private set; } = new List<VpnServer>();
        string _current, _picked;
        bool _tunnel, _throughAdapter;
        /// <summary>INCY is on its way to another server: 1 it disconnects, 2 it is closed and started again.</summary>
        int _move;
        (DateTime, DateTime, DateTime) _stamp;

        /// <summary>The server INCY uses, or will use when it is switched on.</summary>
        public VpnServer Server => Servers.FirstOrDefault(s => s.Id == (_picked ?? _current));

        /// <summary>Chooses the server while INCY is closed, then tells whether it worked. The checks put their own here.</summary>
        public Action<VpnClient, string, Action<bool>> Choose = async (incy, id, done) => done(await Task.Run(() => IncyServers.Choose(incy, id)));

        /// <summary>The delay of a server in ms, or null without an answer. The checks put their own here.</summary>
        public Func<VpnServer, Task<int?>> Probe = Ask;

        readonly Dictionary<string, int?> _delays = new Dictionary<string, int?>();
        bool _testing;

        /// <summary>"48": measured; null: no answer; false: not measured yet.</summary>
        public bool Measured(VpnServer server, out int? ms) => _delays.TryGetValue(server.Id, out ms);

        public void TellServers(List<VpnServer> servers, string current, bool tunnel)
        {
            (Servers, _current, _tunnel) = (servers, current, tunnel);
            if (_move == 0 && (_picked == current || servers.All(s => s.Id != _picked))) _picked = null;
            Changed?.Invoke();
        }

        /// <summary>Goes over to this server: at once if INCY is connected, else the next time it is switched on.</summary>
        public void Use(VpnServer server)
        {
            if (Wanted != null || server.Id == Server?.Id) return;
            _picked = server.Id == _current ? null : server.Id;
            if (_picked != null && On?.Id == "incy" && Order("incy://disconnect", true)) _move = 1;
            Changed?.Invoke();
        }

        /// <summary>INCY is disconnected: it gets its new server and connects.</summary>
        void Restart()
        {
            var incy = Clients.FirstOrDefault(c => c.Id == "incy");
            if (incy == null) { (_move, _picked, Wanted) = (0, null, null); return; }
            _move = 2;
            string id = _picked;
            Choose(incy, id, ok =>
            {
                if (ok) _current = id;
                (_move, _picked) = (0, null);   // if it did not work, the VPN comes back with the server it had
                if (!Order("incy://connect", true)) Wanted = null;
                _patience = PatienceStart;
                Changed?.Invoke();
            });
        }

        /// <summary>Measures the delay of these servers, all at once; the rest is up to <paramref name="then"/>.</summary>
        public async void Test(IEnumerable<VpnServer> servers, Action then = null)
        {
            var list = servers.Where(s => s != null).Distinct().ToList();
            // through a tunnel it would be the delay of the VPN itself
            if (_testing || list.Count == 0 || On != null && _throughAdapter) { then?.Invoke(); return; }
            _testing = true;
            try
            {
                using var room = new SemaphoreSlim(16);
                async Task One(VpnServer s)
                {
                    await room.WaitAsync();
                    try { _delays[s.Id] = await Probe(s); }
                    finally { room.Release(); }
                    Changed?.Invoke();
                }
                var all = Task.WhenAll(list.Select(One).ToList());
                if (then != null && _tunnel) await Task.WhenAny(all, Task.Delay(1000));   // the tunnel comes after the answers
                then?.Invoke();
                then = null;
                await all;
            }
            catch (Exception ex) { Log.Error("vpn test", ex); then?.Invoke(); }
            finally { _testing = false; }
        }

        static async Task<int?> Ask(VpnServer server)
        {
            using var limit = new CancellationTokenSource(2000);
            try
            {
                var ip = (await Dns.GetHostAddressesAsync(server.Address, limit.Token)).OrderBy(a => a.AddressFamily != AddressFamily.InterNetwork).First();
                if (server.Udp)
                {
                    using var ping = new Ping();
                    var reply = await ping.SendPingAsync(ip, 2000);
                    return reply.Status == IPStatus.Success ? Math.Max(1, (int)reply.RoundtripTime) : null;
                }
                int best = int.MaxValue;
                for (int i = 0; i < 2; i++)
                {
                    using var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                    var watch = Stopwatch.StartNew();
                    await socket.ConnectAsync(new IPEndPoint(ip, server.Port), limit.Token);
                    best = Math.Min(best, Math.Max(1, (int)Math.Round(watch.Elapsed.TotalMilliseconds)));
                }
                return best;
            }
            catch (Exception) { return null; }   // no answer; what went wrong would name the address
        }

        public VpnService(Dispatcher dispatcher)
        {
            _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, __) => Look(), dispatcher) { IsEnabled = false };
        }

        /// <summary>Looks once a second while the panel is open.</summary>
        public void Watch(bool on)
        {
            _watched = on;
            if (on) Look();
            _timer.IsEnabled = on || Wanted != null;   // an order is seen through with the panel closed too
        }

        async void Look()
        {
            if (_looking) return;
            _looking = true;
            try
            {
                var known = _stamp;
                var (clients, on, adapter, stamp) = await Task.Run(() =>
                {
                    var found = Installed();
                    bool byAdapter = false;
                    var client = found.Count == 0 ? null : Connected(found, out byAdapter);
                    return (found, client, byAdapter, IncyServers.Stamp);
                });
                _throughAdapter = adapter;
                Tell(clients, on, DateTime.Now);
                if (stamp != known && _move == 0)
                {
                    _stamp = stamp;   // once for every change, even if it cannot be read
                    var (servers, current, tunnel) = clients.Any(c => c.Id == "incy") ? await Task.Run(IncyServers.Read) : (new List<VpnServer>(), null, false);
                    TellServers(servers, current, tunnel);
                }
                if (!_watched && Wanted == null) _timer.IsEnabled = false;
            }
            catch (Exception ex) { Log.Error("vpn", ex); }
            finally { _looking = false; }
        }

        public void Tell(List<VpnClient> clients, VpnClient on, DateTime now)
        {
            if (_move == 1 && on == null)
            {
                (Clients, On) = (clients, null);
                Restart();
                Changed?.Invoke();
                return;
            }
            if (_move == 1 && now - _asked > _patience) (_move, _picked, Wanted) = (0, null, null);   // it stays connected as it was
            bool? wanted = _move > 0 ? Wanted : Wanted == (on != null) || now - _asked > _patience ? null : Wanted;
            if (on == On && wanted == Wanted && clients.SequenceEqual(Clients)) return;
            (Clients, On, Wanted) = (clients, on, wanted);
            Changed?.Invoke();
        }

        /// <summary>Connects through this program, or disconnects the one that is on.</summary>
        /// <param name="test">the servers whose delay is measured on the way</param>
        public void Switch(VpnClient chosen, IEnumerable<VpnServer> test = null)
        {
            if (Wanted != null) return;   // the last order is still being carried out
            var client = On ?? chosen;
            if (client == null) return;
            bool connect = On == null;
            void Go()
            {
                if (connect && client.Id == "incy" && _picked != null)
                {
                    (Wanted, _asked) = (true, DateTime.Now);
                    Restart();
                }
                else Order(client.Id + (connect ? "://connect" : "://disconnect"), connect);
                Changed?.Invoke();
            }
            if (!connect || client.Id != "incy" || test == null) { Go(); return; }
            (Wanted, _asked, _patience) = (true, DateTime.Now, Patience);   // the button answers at once
            Changed?.Invoke();
            Test(test, Go);
        }

        bool Order(string link, bool wanted)
        {
            try { Open(link); }
            catch (Exception ex) { Log.Error("vpn", ex); Wanted = null; return false; }
            (Wanted, _asked, _patience) = (wanted, DateTime.Now, Patience);
            return true;
        }

        static List<VpnClient> Installed()
        {
            var found = new List<VpnClient>();
            foreach (var c in Known)
            {
                using var key = Registry.ClassesRoot.OpenSubKey(c.Id + @"\shell\open\command");
                if (Program(key?.GetValue(null) as string) is not string exe || !File.Exists(exe)) continue;
                c.Folder = Path.GetDirectoryName(exe);
                found.Add(c);
            }
            return found;
        }

        /// <summary>The program in a command line like "C:\…\incy.exe" "%1".</summary>
        public static string Program(string command) =>
            command == null ? null : Regex.Match(command, "^\\s*(?:\"([^\"]+)\"|(\\S+))") is { Success: true } m ? m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value : null;

        /// <summary>The port of a proxy on this computer, or 0.</summary>
        public static int LocalPort(string proxy) =>
            proxy != null && Regex.Match(proxy, @"(?:127\.0\.0\.1|localhost|\[::1\]):(\d{1,5})", RegexOptions.IgnoreCase) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

        /// <summary>Whose process this is: by its folder, or by its name where Windows does not tell the folder.</summary>
        public static VpnClient Whose(string path, string name, IEnumerable<VpnClient> clients) =>
            clients.FirstOrDefault(c => path != null ? path.StartsWith(c.Folder + "\\", StringComparison.OrdinalIgnoreCase) : name != null && name.StartsWith(c.Id, StringComparison.OrdinalIgnoreCase));

        /// <summary>Which program is on, and whether through its adapter, from what Windows shows.</summary>
        /// <param name="systemPort">the port of the system proxy on this computer, 0 if it is off</param>
        /// <param name="serverPort">the port of INCY in its server mode, 0 in the other modes</param>
        /// <param name="owner">whose process listens on a port</param>
        public static (VpnClient On, bool ByAdapter) State(IReadOnlyList<VpnClient> clients, int systemPort, IReadOnlyCollection<string> adaptersUp, int serverPort, Func<int, VpnClient> owner)
        {
            if (systemPort > 0 && owner(systemPort) is VpnClient byProxy) return (byProxy, false);
            if (clients.FirstOrDefault(c => adaptersUp.Any(n => c.Adapters.Any(a => n.StartsWith(a, StringComparison.OrdinalIgnoreCase)))) is VpnClient tunnel) return (tunnel, true);
            // an open window of INCY is not enough: the port is there only while its core runs, and it must be its own
            return (serverPort > 0 && owner(serverPort) is { Id: "incy" } server ? server : null, false);
        }

        static VpnClient Connected(List<VpnClient> clients, out bool byAdapter)
        {
            int system = 0;
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
            {
                if (key?.GetValue("ProxyEnable") is 1) system = LocalPort(key.GetValue("ProxyServer") as string);
            }
            var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).Select(n => n.Name).ToList();
            (var client, byAdapter) = State(clients, system, up, clients.Any(c => c.Id == "incy") ? IncyServers.ServerPort() : 0,
                                            port => Listener(port) is int pid ? Whose(AudioService.ProcessPath(pid), NameOf(pid), clients) : null);
            return client;
        }

        static string NameOf(int pid)
        {
            try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
            catch (Exception) { return null; }   // it has just ended
        }

        [DllImport("iphlpapi.dll")]
        static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool sorted, int family, int kind, uint reserved);

        /// <summary>The process that listens on this port.</summary>
        public static int? Listener(int port)
        {
            const int inet = 2, listeners = 3, row = 24;   // state, address, port, far address, far port, process: 4 bytes each
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, inet, listeners, 0);
            for (int tries = 0; tries < 3; tries++)   // the table may grow between the two calls
            {
                IntPtr table = Marshal.AllocHGlobal(size);
                try
                {
                    uint error = GetExtendedTcpTable(table, ref size, false, inet, listeners, 0);
                    if (error == 122) continue;
                    if (error != 0) return null;
                    for (int i = 0, n = Marshal.ReadInt32(table); i < n; i++)
                    {
                        int at = 4 + i * row;
                        if ((Marshal.ReadByte(table, at + 8) << 8 | Marshal.ReadByte(table, at + 9)) == port) return Marshal.ReadInt32(table, at + 20);
                    }
                    return null;
                }
                finally { Marshal.FreeHGlobal(table); }
            }
            return null;
        }
    }
}
