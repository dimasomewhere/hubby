using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeMixer
{
    /// <summary>
    /// The charge of Razer's mice and keyboards: HID feature reports, the protocol OpenRazer documents. Each is asked once a minute, however often the
    /// list is read, and one that sleeps or misses a question keeps its last level for five minutes.
    /// </summary>
    internal sealed class RazerBattery
    {
        const ushort Razer = 0x1532;
        const int Length = 91, Tries = 8;   // report number 0 and the 90 bytes of the report
        static readonly TimeSpan Every = TimeSpan.FromMinutes(1), Hold = TimeSpan.FromMinutes(5), Whole = TimeSpan.FromSeconds(5);
        /// <summary>It differs by model, so the usual ones are tried in turn. The one that was right is the first the next time.</summary>
        static readonly byte[] Ids = { 0x1F, 0x3F, 0xFF, 0x08, 0x9F };

        sealed record Said(int Percent, bool Charging, string Name, byte Id);
        sealed class Device { public Task<Said> Task; public Said Last; public DateTime At, Next; public bool Fresh; }

        readonly Func<IEnumerable<IHidPort>> _ports;
        readonly Dictionary<ushort, Device> _all = new Dictionary<ushort, Device>();
        internal Func<DateTime> Now = () => DateTime.UtcNow;
        internal Action<int> Pause = Thread.Sleep;
        internal TimeSpan Wait = TimeSpan.FromMilliseconds(600);

        public RazerBattery(Func<IEnumerable<IHidPort>> ports) => _ports = ports;

        public List<BatteryDevice> Read()
        {
            lock (_all)
            {
                // others of Razer have shorter reports and are in the lists of HidBattery
                var here = _ports().Where(p => p.Vendor == Razer && p.Feature == Length).GroupBy(p => p.Product).ToDictionary(g => g.Key, g => g.ToList());
                foreach (var gone in _all.Keys.Where(k => !here.ContainsKey(k)).ToList()) _all.Remove(gone);
                var now = Now();
                foreach (var (product, ports) in here)
                {
                    if (!_all.TryGetValue(product, out var d)) _all[product] = d = new Device();
                    if (d.Task != null || now < d.Next) continue;
                    d.Next = now + Every;
                    byte? id = d.Last?.Id;
                    d.Task = Task.Run(() => Ask(ports, id));
                }
                // one that takes longer is heard the next time: the others do not wait for it
                Task.WaitAll(_all.Values.Where(d => d.Task != null).Select(d => (Task)d.Task).ToArray(), Wait);
                foreach (var d in _all.Values.Where(d => d.Task?.IsCompleted == true))
                {
                    var said = d.Task.Result;
                    d.Task = null;
                    d.Fresh = said != null;
                    if (said != null) (d.Last, d.At) = (said, now);
                }
                // the receiver and the cable of one mouse have the same name: the one that still answers knows better
                return _all.Values.Where(d => d.Last != null && now - d.At <= Hold).GroupBy(d => d.Last.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.OrderByDescending(d => d.Fresh).ThenByDescending(d => d.Last.Charging).ThenByDescending(d => d.At).First())
                    .Select(d => new BatteryDevice { Name = d.Last.Name, Vendor = "1532", Percent = d.Last.Percent, Charging = d.Last.Charging, Kind = BatteryService.Guess(d.Last.Name, null, 0), At = d.At }).ToList();
            }
        }

        /// <returns>Null if it sleeps, has no battery or does not let us in.</returns>
        Said Ask(List<IHidPort> ports, byte? known)
        {
            var clock = Stopwatch.StartNew();
            foreach (var port in ports)
                try
                {
                    // the feature reports only: Windows allows that also on mice and keyboards it holds itself
                    using var link = port.Open(true);
                    if (link == null) continue;
                    foreach (byte id in known is byte k ? Ids.OrderByDescending(i => i == k) : (IEnumerable<byte>)Ids)
                    {
                        if (clock.Elapsed > Whole) return null;
                        if (Query(link, id, 0x07, 0x80) is not byte level) continue;   // 0..255
                        return new Said((int)Math.Round(level * 100 / 255.0), Query(link, id, 0x07, 0x84) == 1, NameOf(port.Title), id);
                    }
                }
                catch (Exception) { }   // pulled out in the middle
            return null;
        }

        static string NameOf(string title)
        {
            string name = string.IsNullOrWhiteSpace(title) ? "Razer" : title.Replace(" Dongle", "").Replace(" Receiver", "").Trim();
            return name.StartsWith("Razer", StringComparison.OrdinalIgnoreCase) ? name : "Razer " + name;
        }

        /// <summary>One "get" command: status, transaction id, packets (2), protocol, size, class, command, 80 bytes, the sum of bytes 2..87, reserved.
        /// Returns the second of the 80 bytes of a right answer.</summary>
        byte? Query(IHidLink link, byte id, byte cls, byte command)
        {
            var ask = new byte[Length];   // the report starts at 1
            (ask[2], ask[6], ask[7], ask[8]) = (id, 2, cls, command);
            ask[89] = Sum(ask);
            bool send = true;
            for (int i = 0; i < Tries; i++)
            {
                if (send && !link.SetFeature((byte[])ask.Clone())) return null;
                Pause(i == 0 ? 15 : 40);
                send = true;
                // Synapse uses the same report: what is not exactly the answer to this question is not taken
                if (link.GetFeature(0) is not byte[] a || a.Length < Length || !a.AsSpan(2, 7).SequenceEqual(ask.AsSpan(2, 7)) || a[89] != Sum(a)) continue;
                if (a[1] == 2) return a[10];
                if (a[1] is 3 or 5) return null;   // failed, not known
                send = a[1] != 1;   // busy: only listen again. Otherwise it is not there at the moment, or has not begun yet
            }
            return null;
        }

        internal static byte Sum(byte[] a) { byte x = 0; for (int i = 3; i < 89; i++) x ^= a[i]; return x; }
    }
}
