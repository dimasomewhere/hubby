using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace EdgeMixer
{
    /// <summary>One collection of a HID device, as Windows lists it.</summary>
    internal interface IHidPort
    {
        ushort Vendor { get; }
        ushort Product { get; }
        int Interface { get; }
        ushort Page { get; }
        ushort Usage { get; }
        /// <summary>The lengths of the reports with their number, 0: there are none.</summary>
        int In { get; }
        int Out { get; }
        int Feature { get; }
        /// <summary>What the device calls itself.</summary>
        string Title { get; }
        /// <summary>It declares the standard field of HID for a charge, "Battery Strength". Known without asking the device.</summary>
        bool HasStrength { get; }
        /// <summary>Asks for that field; null if the device refuses.</summary>
        int? ReadStrength();
        /// <summary>Null if Windows does not let us in.</summary>
        /// <param name="features">Only the feature reports are needed: Windows allows that also on a mouse or keyboard it holds itself.</param>
        IHidLink Open(bool features = false);
    }

    internal interface IHidLink : IDisposable
    {
        /// <summary>False: it was opened for reading or for the feature reports only.</summary>
        bool MayWrite { get; }
        /// <summary>False if this collection does not take the report.</summary>
        bool Write(byte[] report);
        /// <summary>The next report with its number in byte 0, null when the time is over.</summary>
        byte[] Read(TimeSpan wait);
        bool SetFeature(byte[] report);
        /// <summary>Null if the device refuses.</summary>
        byte[] GetFeature(byte number);
        /// <summary>Asks for the current input report, null if the device refuses.</summary>
        byte[] GetInput(byte number);
    }

    /// <summary>Something that is looked at once and kept. If that fails (null), it is tried again, at first soon, then once a minute: a device that has
    /// just been plugged in may not be ready yet.</summary>
    internal sealed class Patient<T> where T : class
    {
        static readonly int[] Waits = { 2, 10, 60 };
        static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        readonly Func<T> _look;
        readonly Func<TimeSpan> _now;
        T _value;
        TimeSpan _next;
        int _failed;

        public Patient(Func<T> look, Func<TimeSpan> now = null) => (_look, _now) = (look, now ?? (() => Clock.Elapsed));

        public T Value
        {
            get
            {
                lock (_look)
                {
                    if (_value == null && !(_now() < _next) && (_value = _look()) == null)
                        _next = _now() + TimeSpan.FromSeconds(Waits[Math.Min(_failed++, Waits.Length - 1)]);
                    return _value;
                }
            }
        }
    }

    /// <summary>What a device has said about its charge.</summary>
    internal sealed record HidCharge(int Percent, bool Charging, bool Off = false)
    {
        /// <summary>For one of several devices behind a receiver, which says itself what they are. Null: the name of the model.</summary>
        public string Name { get; init; }
        public DeviceKind? Kind { get; init; }
        public static readonly HidCharge Gone = new HidCharge(0, false, true);
        /// <summary>Null if there is no such level.</summary>
        public static HidCharge Of(double percent, bool charging) => percent is >= 0 and <= 100 ? new HidCharge((int)Math.Round(percent), charging) : null;
    }

    /// <summary>A conversation with one device that takes more than a request and an answer. It knows its ports and closes what it opened.</summary>
    internal sealed class HidTalk : IDisposable
    {
        readonly Dictionary<(IHidPort, bool), IHidLink> _links = new Dictionary<(IHidPort, bool), IHidLink>();
        readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
        readonly TimeSpan _whole;
        public readonly IReadOnlyList<IHidPort> Ports;
        public readonly Action<int> Pause;
        /// <summary>An answer that could not be used, and what went wrong without one: for the log.</summary>
        public byte[] Odd;
        public string Trouble = "no collection to ask";
        /// <summary>The receiver itself says that its device is away: nothing to log.</summary>
        public bool Away;
        /// <summary>The self-test: nothing more will come, do not wait for it.</summary>
        public bool Quick;
        /// <summary>What was learned about this device before, kept as long as Hubby runs.</summary>
        public Dictionary<string, object> Memory = new Dictionary<string, object>();
        /// <summary>When the conversation began, by the clock of the reader.</summary>
        public DateTime Now;
        IHidPort _chosen;

        public ushort Product => Ports[0].Product;

        /// <summary>Its device is off or asleep.</summary>
        public HidCharge Gone() { Away = true; return null; }

        /// <summary>Hidapi's way, which most descriptions of these protocols use: a report without a number has no 00 in front.</summary>
        public static byte[] Bare(byte[] a) => a.Length > 0 && a[0] == 0 ? a[1..] : a;

        /// <summary>A request to the first collection that takes it, the maker's own ones first, and the answer without the 00 in front.</summary>
        public byte[] Say(Func<IHidPort, bool> fits, byte[] request, Func<byte[], bool> answers, int ms = 500, bool orFeature = false)
        {
            var ports = _chosen != null && fits(_chosen) ? new[] { _chosen } : Ports.Where(p => p.In > 0 && p.Out >= request.Length && fits(p)).OrderByDescending(p => p.Page >= 0xFF00).ToArray();
            foreach (var port in ports)
            {
                var link = Link(port);
                if (link == null) continue;
                if (!link.Write((byte[])request.Clone()) && !(orFeature && Link(port, true)?.SetFeature((byte[])request.Clone()) == true)) { Trouble = "request not taken"; continue; }
                _chosen = port;
                return Hear(link, ms, a => Bare(a) is var d && answers(d) ? d : null);
            }
            return null;
        }

        /// <summary>A request as a feature report, and the answer read back from the same report until <paramref name="answers"/> takes it.</summary>
        public byte[] Feat(IHidPort port, byte[] request, int pause, int tries, Func<byte[], bool> answers)
        {
            if (Link(port, true) is not IHidLink link) return null;
            if (!link.SetFeature((byte[])request.Clone())) { Trouble = "request not taken"; return null; }
            Trouble = "no answer";
            for (int i = 0; i < tries && !Over; i++)
            {
                Pause(pause);
                if (link.GetFeature(request[0]) is not byte[] a) return null;
                if (answers(a)) return a;
                Odd = a;
            }
            return null;
        }

        /// <summary>For devices that tell their charge by themselves: nothing is sent.</summary>
        public byte[] Listen(IHidPort port, int ms, Func<byte[], bool> fits) => Link(port) is IHidLink link ? Hear(link, ms, a => fits(a) ? a : null) : null;

        public IHidPort Port(Func<IHidPort, bool> fits) => Ports.FirstOrDefault(fits);

        public HidTalk(IReadOnlyList<IHidPort> ports, TimeSpan whole, Action<int> pause) => (Ports, _whole, Pause) = (ports, whole, pause);

        TimeSpan Left => _whole - _clock.Elapsed;
        public bool Over => Left <= TimeSpan.Zero;

        public IHidLink Link(IHidPort port, bool features = false)
        {
            if (port == null) return null;
            if (_links.TryGetValue((port, features), out var link)) return link;
            link = _links[(port, features)] = port.Open(features);
            if (link == null) Trouble = "not opened";
            return link;
        }

        /// <summary>Waits for the report that <paramref name="read"/> can use; others, like presses of buttons, are passed over.</summary>
        public T Hear<T>(IHidLink from, int ms, Func<byte[], T> read) where T : class
        {
            Trouble = "no answer";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!Over)
            {
                var left = TimeSpan.FromMilliseconds(ms) - clock.Elapsed;
                if (left > Left) left = Left;
                if (left <= TimeSpan.Zero || from.Read(left) is not byte[] a) return null;
                if (read(a) is T t) return t;
                Odd = a;
            }
            return null;
        }

        /// <summary>A request and its answer on one collection.</summary>
        public T Ask<T>(IHidPort port, byte[] request, int ms, Func<byte[], T> read) where T : class
        {
            var link = Link(port);
            if (link == null) return null;
            if (!link.Write((byte[])request.Clone())) { Trouble = "request not taken"; return null; }
            return Hear(link, ms, read);
        }

        public void Dispose() { foreach (var l in _links.Values) l?.Dispose(); }
    }

    /// <summary>A model that may be asked. Nothing else is.</summary>
    /// <param name="Group">The receiver and the cable of one device share it: they are one row.</param>
    /// <param name="Interface">-1: not known, any with a page of the maker.</param>
    /// <param name="Page">0: any page of the maker (FF00 and above).</param>
    /// <param name="Read">Takes the answer apart; null if it is not the one that was asked for.</param>
    internal sealed record HidModel(ushort Vendor, ushort Product, string Name, string Group, DeviceKind Kind, bool Cable, int Interface, ushort Page, ushort Usage, byte[] Ask, Func<byte[], HidCharge> Read)
    {
        /// <summary>Takes the place of <see cref="Ask"/> and <see cref="Read"/> where one request is not enough.</summary>
        public Func<HidTalk, HidCharge> Talk { get; init; }
        /// <summary>In place of <see cref="Talk"/> for a receiver with several devices.</summary>
        public Func<HidTalk, IEnumerable<HidCharge>> Many { get; init; }
        /// <summary>Read by the maker's program where it runs, then nothing is sent.</summary>
        public bool GHub { get; init; }
        /// <summary>How long it is left alone after an answer: a question can keep a keyboard from falling asleep.</summary>
        public TimeSpan Rest { get; init; }
        /// <summary>Several models have these numbers: what the device calls itself is shown, <see cref="Name"/> only if that says nothing.</summary>
        public bool ByTitle { get; init; }
        /// <summary>The numbers belong to a maker of chips, other things have them too: silence is not worth a line in the log.</summary>
        public bool Common { get; init; }
        public bool Fits(IHidPort p) => p.Vendor == Vendor && p.Product == Product && (Interface < 0 || p.Interface == Interface)
            && (Page == 0 ? p.Page >= 0xFF00 : p.Page == Page && p.Usage == Usage);
    }

    /// <summary>
    /// The charge of mice, keyboards and headsets that Windows does not know, asked for over HID: the models in the lists of the
    /// HidModels files, and every device that declares the standard field for it. Only requests that read the charge
    /// or whether the device is there are ever sent. A device is asked at most once a minute. One that has fallen asleep
    /// keeps its last level for a few minutes, so its row does not come and go.
    /// </summary>
    internal sealed partial class HidBattery
    {
        static readonly TimeSpan Every = TimeSpan.FromMinutes(1), Hold = TimeSpan.FromMinutes(5), Stranger = TimeSpan.FromMinutes(10), Answer = TimeSpan.FromMilliseconds(300), Whole = TimeSpan.FromSeconds(5);
        const ushort CompX = 0x3554, Atk = 0x373B, SteelSeries = 0x1038;

        public static readonly IReadOnlyList<HidModel> Models = List().Concat(CompXModels()).Concat(BrandModels()).Concat(MiceModels()).Concat(KeyboardModels()).Concat(HeadsetModels()).Concat(PadModels()).Concat(HubModels()).ToList();
        static readonly Dictionary<(ushort, ushort), HidModel> Known = Models.ToDictionary(m => (m.Vendor, m.Product));

        static IEnumerable<HidModel> List()
        {
            var ask = new byte[17];
            (ask[0], ask[1], ask[16]) = (0x08, 0x04, 0x49);
            HidModel Mouse(ushort vendor, ushort pid, string name, bool cable, string group = null) =>
                new HidModel(vendor, pid, name, group ?? name, DeviceKind.Mouse, cable, -1, 0xFF02, 0x0002, ask, ReadCompX);
            yield return Mouse(CompX, 0xF58A, "VXE R1 PRO", false);
            yield return Mouse(CompX, 0xF58C, "VXE R1 PRO", true);
            yield return Mouse(Atk, 0x1272, "VXE R1 PRO MAX", true, "VXE R1 PRO");
            yield return Mouse(CompX, 0xF58E, "VXE R1 SE", false);
            yield return Mouse(CompX, 0xF58F, "VXE R1 SE", true);
            yield return Mouse(Atk, 0x1085, "VXE R1 SE", false);

            HidModel Steel(ushort pid, string name, DeviceKind kind, bool cable, int face, ushort page, ushort usage, Func<byte[], HidCharge> read, params byte[] request) =>
                new HidModel(SteelSeries, pid, "SteelSeries " + name, name, kind, cable, face, page, usage, request, read);
            HidModel Aerox(ushort pid, string name, bool cable, bool second = false)
            {
                byte cmd = cable ? (byte)0x92 : (byte)0xD2;
                return Steel(pid, name, DeviceKind.Mouse, cable, 3, 0, 0, second ? a => ReadAerox2(a, cmd) : a => ReadAerox(a, cmd), 0x00, cmd);
            }
            foreach (var (name, air, wire) in new (string, ushort[], ushort[])[]
            {
                ("Aerox 3", new ushort[] { 0x1838, 0x1878 }, new ushort[] { 0x183A, 0x187A }),
                ("Aerox 5", new ushort[] { 0x1852, 0x185C, 0x1860 }, new ushort[] { 0x1854, 0x185E, 0x1862 }),
                ("Aerox 9", new ushort[] { 0x1858, 0x1874 }, new ushort[] { 0x185A, 0x1876 }),
                ("Prime", new ushort[] { 0x1840 }, new ushort[] { 0x1842 }),
                ("Prime Mini", new ushort[] { 0x1848 }, new ushort[] { 0x184A }),
            })
            {
                foreach (ushort pid in air) yield return Aerox(pid, name, false);
                foreach (ushort pid in wire) yield return Aerox(pid, name, true);
            }
            yield return Aerox(0x1890, "Aerox 3 Gen 2", false, true);
            yield return Aerox(0x1892, "Aerox 3 Gen 2", true, true);
            HidModel Rival(ushort pid, string name, bool cable, int face, bool tells) =>
                Steel(pid, name, DeviceKind.Mouse, cable, face, 0, 0, a => ReadRival(a, tells), 0x00, 0xAA, 0x01);
            yield return Rival(0x1830, "Rival 3", false, 3, true);
            yield return Rival(0x1872, "Rival 3 Gen 2", false, 3, false);
            yield return Rival(0x1726, "Rival 650", false, 0, true);
            yield return Rival(0x172B, "Rival 650", true, 0, true);

            HidModel Headset(ushort pid, string name, int face, ushort page, ushort usage, Func<byte[], HidCharge> read, params byte[] request) =>
                Steel(pid, name, DeviceKind.Headphones, false, face, page, usage, a => read(Bare(a)), request);
            foreach (var (pid, name) in new (ushort, string)[] { (0x12B3, "Arctis 1"), (0x12B6, "Arctis 1"), (0x12D7, "Arctis 7X"), (0x12D5, "Arctis 7P") })
                yield return Headset(pid, name, 3, 0xFF43, 0x0202, ReadArctis1, 0x06, 0x12);
            foreach (var (pid, name) in new (ushort, string)[] { (0x1260, "Arctis 7"), (0x12AD, "Arctis 7"), (0x1252, "Arctis Pro"), (0x1280, "Arctis Pro") })
                yield return Headset(pid, name, 5, 0, 0, ReadArctis7, 0x06, 0x18);
            foreach (ushort pid in new ushort[] { 0x12C2, 0x12C4 }) yield return Headset(pid, "Arctis 9", -1, 0, 0, ReadArctis9, 0x00, 0x20);
            foreach (var (pid, name) in new (ushort, string)[] { (0x220E, "Arctis 7+"), (0x2212, "Arctis 7P+"), (0x2216, "Arctis 7X+"), (0x2236, "Arctis 7+") })
                yield return Headset(pid, name, 3, 0xFFC0, 0x0001, ReadArctis7Plus, 0x00, 0xB0);
            foreach (ushort pid in new ushort[] { 0x2202, 0x2206, 0x220A, 0x223A, 0x227A, 0x22A4 }) yield return Headset(pid, "Arctis Nova 7", 3, 0xFFC0, 0x0001, a => ReadNova7(a, 25), 0x00, 0xB0);
            foreach (ushort pid in new ushort[] { 0x22A1, 0x227E, 0x2258, 0x229E, 0x22AD, 0x22A9, 0x22A5, 0x22A7, 0x2298 }) yield return Headset(pid, "Arctis Nova 7", 3, 0xFFC0, 0x0001, a => ReadNova7(a, 1), 0x00, 0xB0);
            foreach (var (pid, name) in new (ushort, string)[] { (0x2232, "Arctis Nova 5"), (0x2253, "Arctis Nova 5"), (0x2269, "Arctis Nova 3P"), (0x226D, "Arctis Nova 3P") })
                yield return Headset(pid, name, 3, 0xFFC0, 0x0001, ReadNova5, 0x00, 0xB0);
            yield return Headset(0x230A, "Arctis GameBuds", 3, 0xFFC0, 0x0001, ReadGameBuds, 0x00, 0xB0);
            foreach (ushort pid in new ushort[] { 0x12E0, 0x12E5, 0x225D }) yield return Headset(pid, "Arctis Nova Pro Wireless", 4, 0, 0, ReadNovaPro, 0x06, 0xB0);
            foreach (ushort pid in new ushort[] { 0x2244, 0x2246, 0x2249, 0x2270 }) yield return Headset(pid, "Arctis Nova Elite", 3, 0, 0, ReadNovaElite, 0x01, 0xB0);
        }

        // ---- the answers ----

        /// <summary>The value of the standard field in percent. Without a range (a byte of 255 reads as -1) it is a percentage.</summary>
        internal static int? Strength(long raw, int min, int max)
        {
            if (max <= min) (min, max) = (0, 100);
            double percent = Math.Round((raw - min) * 100.0 / ((double)max - min));
            return percent is >= 0 and <= 100 ? (int)percent : null;
        }

        static HidCharge ReadCompX(byte[] a)
        {
            if (a.Length != 17 || a[0] != 0x08 || a[1] != 0x04 || a[2] != 0 || a[5] is 0 or > 10 || (byte)a.Sum(b => b) != 0x55) return null;
            bool charging = a[5] > 1 && a[7] != 0;
            return a[6] == 0 && !charging ? null : HidCharge.Of(a[6], charging);
        }

        static HidCharge ReadAerox(byte[] a, byte cmd)
        {
            if (a.Length < 3 || a[1] != cmd) return null;
            int level = a[2] & 0x7F;
            return HidCharge.Of(level == 0x7F ? 100 : (level - 1) * 5, (a[2] & 0x80) != 0);
        }

        static HidCharge ReadAerox2(byte[] a, byte cmd) => a.Length < 4 || a[1] != cmd || a[2] > 2 ? null : HidCharge.Of(a[3], a[2] == 1);

        static HidCharge ReadRival(byte[] a, bool tells)
        {
            if (a.Length < 4) return null;
            bool charging = tells && a[3] != 0;
            return a[1] == 0 && !charging ? null : HidCharge.Of(a[1], charging);
        }

        /// <summary>Windows puts a 0 in front of a report that has no number.</summary>
        static byte[] Bare(byte[] a) => a.Length > 0 && a[0] == 0 ? a[1..] : a;

        static HidCharge ReadArctis1(byte[] a) => a.Length < 4 || a[0] != 0x06 || a[1] != 0x12 ? null : a[2] == 1 ? HidCharge.Gone : HidCharge.Of(a[3], false);
        static HidCharge ReadArctis7(byte[] a) => a.Length < 3 || a[0] != 0x06 || a[1] != 0x18 || a[2] == 0 ? null : HidCharge.Of(a[2], false);
        static HidCharge ReadArctis9(byte[] a) => a.Length < 5 ? null : a[4] == 0xFF ? HidCharge.Gone : HidCharge.Of((a[3] - 0x64) * 100.0 / (0x9A - 0x64), a[4] == 1);
        static HidCharge ReadArctis7Plus(byte[] a) => a.Length < 4 || a[0] != 0xB0 ? null : a[1] == 1 ? HidCharge.Gone : HidCharge.Of(a[2] * 25, a[3] == 1);
        static HidCharge ReadNova7(byte[] a, int step) => a.Length < 4 || a[0] != 0xB0 ? null : a[3] == 0 ? HidCharge.Gone : HidCharge.Of(a[2] * step, a[3] is 1 or 2);
        static HidCharge ReadNova5(byte[] a) => a.Length < 5 || a[0] != 0xB0 ? null : a[1] == 2 ? HidCharge.Gone : HidCharge.Of(a[3], a[4] == 1);

        static HidCharge ReadGameBuds(byte[] a)
        {
            if (a.Length < 7 || a[0] != 0xB0) return null;
            var worn = new[] { (a[3], a[5]), (a[4], a[6]) }.Where(b => b.Item1 != 3).Select(b => (int)b.Item2).ToList();
            return worn.Count == 0 ? HidCharge.Gone : worn.Any(l => l > 100) ? null : HidCharge.Of(worn.Min(), false);
        }

        static HidCharge ReadNovaPro(byte[] a) => a.Length < 16 || a[0] != 0x06 || a[1] != 0xB0 ? null : a[15] == 1 ? HidCharge.Gone : HidCharge.Of(a[6] * 12.5, a[15] == 2);
        static HidCharge ReadNovaElite(byte[] a) => a.Length < 16 || a[0] != 0x01 || a[1] != 0xB0 ? null : a[14] == 1 || a[6] == 0 && a[15] != 2 ? HidCharge.Gone : HidCharge.Of(a[6], a[15] == 2);   // one that is off does not always say so, but then it has 0

        // ---- asking ----

        readonly Func<IEnumerable<IHidPort>> _ports;
        internal Func<DateTime> Now = () => DateTime.UtcNow;
        internal Action<string> Tell = Log.Note;
        internal Action<int> Pause = Thread.Sleep;
        internal bool Quick;
        /// <summary>Logitech's program runs: it knows its devices better, and they are not asked twice.</summary>
        internal Func<bool> GHubRuns = () => false;
        readonly System.Collections.Concurrent.ConcurrentDictionary<(ushort, ushort), Dictionary<string, object>> _memory = new System.Collections.Concurrent.ConcurrentDictionary<(ushort, ushort), Dictionary<string, object>>();
        readonly object _gate = new object();
        /// <summary>When each may be asked again.</summary>
        readonly Dictionary<(ushort, ushort), DateTime> _next = new Dictionary<(ushort, ushort), DateTime>();
        readonly HashSet<(ushort, ushort)> _known = new HashSet<(ushort, ushort)>();
        readonly Dictionary<(ushort, ushort), (Device Of, Task<List<HidCharge>> Task)> _asking = new Dictionary<(ushort, ushort), (Device, Task<List<HidCharge>>)>();
        readonly Dictionary<string, (Device From, HidCharge Charge, DateTime At)> _last = new Dictionary<string, (Device, HidCharge, DateTime)>();
        readonly HashSet<string> _told = new HashSet<string>();

        /// <summary>A listed model as it is connected here, with the name it is shown under.</summary>
        sealed record Device(HidModel Model, string Name, string Group, List<IHidPort> Ports)
        {
            public (ushort, ushort) Id => (Model.Vendor, Model.Product);
        }

        public HidBattery(Func<IEnumerable<IHidPort>> ports) => _ports = ports;

        public List<BatteryDevice> Read()
        {
            lock (_gate)
            {
                var here = new List<Device>();
                foreach (var g in _ports().GroupBy(p => (p.Vendor, p.Product)))
                {
                    var ports = g.ToList();
                    if ((Known.TryGetValue(g.Key, out var m) ? m : Standard(ports)) is HidModel model) here.Add(Recognize(model, ports));
                    else TellUnknown(g.Key.Vendor, g.Key.Product, ports);
                }

                if (here.Any(d => d.Model.GHub) && GHubRuns()) here.RemoveAll(d => d.Model.GHub);

                var now = Now();
                foreach (var d in here)
                {
                    if (_asking.ContainsKey(d.Id) || _next.TryGetValue(d.Id, out var at) && now < at) continue;
                    // numbers that others have too, and never an answer: perhaps a keyboard of somebody else
                    _next[d.Id] = now + (d.Model.Rest > Every && d.Model.Common && !_known.Contains(d.Id) ? Stranger : Every);
                    _asking[d.Id] = (d, Task.Run(() => Ask(d)));
                }
                // one that takes longer is heard the next time: the others do not wait for it
                if (_asking.Count > 0) Task.WaitAll(_asking.Values.Select(a => (Task)a.Task).ToArray(), Answer + Answer);
                var done = _asking.Where(a => a.Value.Task.IsCompleted).ToList();
                foreach (var a in done)
                {
                    _asking.Remove(a.Key);
                    if (a.Value.Task.Result.Count == 0) continue;
                    _known.Add(a.Key);
                    if (a.Value.Of.Model.Rest > Every) _next[a.Key] = now + a.Value.Of.Model.Rest;
                }
                foreach (var group in done.SelectMany(a => a.Value.Task.Result.Select(c => (a.Value.Of, Charge: c))).GroupBy(a => a.Charge.Name ?? a.Of.Group))
                {
                    // a mouse on its cable is no longer heard by its receiver: the cable knows better
                    var level = group.Where(g => !g.Charge.Off).OrderByDescending(g => g.Of.Model.Cable).FirstOrDefault();
                    if (level.Of != null) _last[group.Key] = (level.Of, level.Charge, now);
                    else _last.Remove(group.Key);
                }

                var res = new List<(Device From, BatteryDevice Row)>();
                foreach (var (group, l) in _last.OrderBy(l => here.FindIndex(d => d.Group == l.Key || d.Id == l.Value.From.Id)))
                {
                    if (now - l.At > Hold + l.From.Model.Rest || !here.Any(d => d.Group == group || d.Id == l.From.Id)) continue;
                    var m = l.From.Model;
                    bool unplugged = m.Cable && here.All(d => d.Id != l.From.Id);
                    res.Add((l.From, new BatteryDevice { Name = l.Charge.Name ?? l.From.Name, Kind = l.Charge.Kind ?? m.Kind, Vendor = m.Vendor.ToString("X4"), Percent = l.Charge.Percent, Charging = l.Charge.Charging && !unplugged, At = l.At }));
                }
                // a receiver that only knows its brand: a mouse of the brand that is on its cable is the one
                bool Bare(Device d) => d.Model.ByTitle && !d.Model.Cable && d.Name == d.Model.Name && !d.Name.Contains(' ');
                res.RemoveAll(r => Bare(r.From) && res.Any(o => o.From.Model.Cable && o.From.Name.StartsWith(r.From.Name + " ", StringComparison.OrdinalIgnoreCase)));
                return res.Select(r => r.Row).ToList();
            }
        }

        static Device Recognize(HidModel m, List<IHidPort> ports)
        {
            if (!m.ByTitle) return new Device(m, m.Name, m.Group, ports);
            string name = NameOf(m.Name, ports.Select(p => p.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)), m.Kind);
            // the cable of several models: the receiver of this one is in the list under its name
            var same = Models.FirstOrDefault(o => o != m && !o.ByTitle && o.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return new Device(m, name, same?.Group ?? m.Group, ports);
        }

        static readonly Regex Filler = new Regex(@"\b(wireless|wired|dongle(-\w)?|receiver|nano|mouse|mice|keyboard|gaming|usb|hid|device|composite|[1248]k(hz)?|2[.,]4\s*g(hz)?|(dual|tri|\d)[\s-]?modes?|compx|nordic\w*|\w*nordicmouse|turbo)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>What a shared receiver says about its mouse, without the words about the radio. <paramref name="listed"/> is one word: the brand, the title counts
        /// only if it has it; empty: nothing is known.</summary>
        internal static string NameOf(string listed, string title, DeviceKind kind = DeviceKind.Mouse)
        {
            string said = Regex.Replace(Filler.Replace(title ?? "", " "), @"\s+", " ").Trim(' ', '-', '_', '.', ',');
            bool tells = said.Count(char.IsLetter) >= 3;
            if (listed == "") return tells ? said : kind == DeviceKind.Keyboard ? Loc.S("Клавиатура", "Keyboard") : Loc.S("Мышь", "Mouse");
            if (listed.Contains(' ')) return tells ? said : listed;
            return tells && said.Length > listed.Length + 1 && said.Contains(listed, StringComparison.OrdinalIgnoreCase) ? said : listed;
        }

        /// <summary>Makers whose devices have a source of their own, or tell in this field something else.</summary>
        static readonly ushort[] NotStandard = { 0x1532, SteelSeries, 0x046D, 0x054C, 0x03F0, 0x0951, 0x1B1C };

        /// <summary>Any device with the standard field for the charge, which Windows does not show.</summary>
        static HidModel Standard(List<IHidPort> ports)
        {
            if (NotStandard.Contains(ports[0].Vendor) || ports.FirstOrDefault(p => p.HasStrength) is not IHidPort port) return null;
            var kind = ports.Where(p => p.Page == 1).Select(p => p.Usage switch { 2 => DeviceKind.Mouse, 6 => DeviceKind.Keyboard, 4 or 5 => DeviceKind.Gamepad, _ => DeviceKind.Other }).FirstOrDefault(k => k != DeviceKind.Other, DeviceKind.Other);
            string name = port.Title is string t && t.Any(char.IsLetter) ? t.Trim() : $"HID {port.Vendor:X4}:{port.Product:X4}";
            return new HidModel(port.Vendor, port.Product, name, $"{port.Vendor:X4}:{port.Product:X4}", kind, false, -1, 0, 0, null, null)
            {
                Common = true,
                Talk = t => t.Ports.First(p => p.HasStrength).ReadStrength() is int level and > 0 ? HidCharge.Of(level, false) : null,
            };
        }

        /// <returns>Nothing if it sleeps, does not let us in or answers something else.</returns>
        List<HidCharge> Ask(Device d)
        {
            var found = new List<HidCharge>();
            var m = d.Model;
            using var talk = new HidTalk(d.Ports, m.Ask != null ? Answer : Whole, Pause) { Quick = Quick, Now = Now(), Memory = _memory.GetOrAdd(d.Id, _ => new Dictionary<string, object>()) };
            try
            {
                if (m.Many != null) foreach (var c in m.Many(talk)) found.Add(c);   // one by one: those before a failure stay
                else if (m.Talk != null) { if (m.Talk(talk) is HidCharge c) found.Add(c); }
                else
                    foreach (var port in d.Ports.Where(m.Fits))
                    {
                        if (talk.Ask(port, m.Ask, (int)Answer.TotalMilliseconds, m.Read) is HidCharge c) { found.Add(c); break; }
                        if (talk.Trouble == "no answer") break;   // it was the right one. Otherwise nothing was sent
                    }
            }
            catch (Exception ex) { talk.Trouble = ex.GetType().Name; }
            if (found.Count == 0 && !talk.Away && !m.Common)
                Once($"{m.Vendor:X4}:{m.Product:X4}", $"HID {m.Vendor:X4}:{m.Product:X4} ({d.Name}): " + (talk.Odd is byte[] odd ? "answer " + BitConverter.ToString(odd, 0, Math.Min(odd.Length, 17)).Replace('-', ' ') : talk.Trouble));
            return found;
        }

        /// <summary>Makers of much more than wireless devices: what is not listed says nothing.</summary>
        static readonly ushort[] Broad = { SteelSeries, Hp, Kingston, Logitech, Asus, Razer, Sony, Harman, Nvidia, Lenovo };

        /// <summary>Makers of the listed devices whose numbers are their own. A device of theirs that is not in the list is left alone; the log says what it is, so
        /// that it can be added.</summary>
        static readonly HashSet<ushort> Makers = Models.Where(m => !m.Common && !Broad.Contains(m.Vendor)).Select(m => m.Vendor).ToHashSet();

        void TellUnknown(ushort vendor, ushort product, List<IHidPort> ports)
        {
            if (!Makers.Contains(vendor)) return;
            string id = $"{vendor:X4}:{product:X4}";
            lock (_told) if (_told.Contains(id)) return;
            try
            {
                if (ports.All(p => p.Page < 0xFF00)) return;   // nothing of the maker's own to ask
                string title = new string((ports.Select(p => p.Title).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "?").Where(c => !char.IsControl(c)).Take(60).ToArray());
                Once(id, $"HID {id} \"{title}\" is not in the list: " + string.Join(" ", ports.Select(p => $"{p.Page:X4}:{p.Usage:X4}").Distinct()));
            }
            catch (Exception ex) { Once(id, $"HID {id} is not in the list: {ex.GetType().Name}"); }
        }

        void Once(string id, string text)
        {
            lock (_told) if (!_told.Add(id)) return;
            Tell(text);
        }
    }

    public static partial class BatteryService
    {
        static readonly HidBattery Mice = new HidBattery(HidPorts) { GHubRuns = () => GHubProcess() };

        static IEnumerable<IHidPort> HidPorts() =>
            HidPort.All(HidPaths("vid"));

        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, byte[] caps, ref ushort count, IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, IntPtr data, byte[] report, int len);
        const int FeatureReport = 2, HidOk = 0x00110000, ValueCapsSize = 72;

        /// <summary>Opened only when it is looked at, and looked at once: listing the ports costs next to nothing.</summary>
        sealed class HidPort : IHidPort
        {
            static readonly Regex Ids = new Regex(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})(?:&mi_([0-9a-f]{2}))?", RegexOptions.IgnoreCase);
            /// <summary>Over the older Bluetooth the numbers are written in another way. Only gamepads are taken from there, Windows knows the charge of the rest.</summary>
            static readonly Regex Blue = new Regex(@"\{00001124-[^}]*\}_vid&[0-9a-f]{4}([0-9a-f]{4})_pid&([0-9a-f]{4})", RegexOptions.IgnoreCase);
            static Dictionary<string, HidPort> _seen = new Dictionary<string, HidPort>();
            sealed record Facts(HIDP_CAPS Caps, byte Strength, bool HasStrength, int Min, int Max);
            readonly string _path;
            readonly Patient<Facts> _about;
            readonly Patient<string> _title;
            static readonly Facts Nothing = new Facts(new HIDP_CAPS(), 0, false, 0, 0);
            Facts About => _about.Value ?? Nothing;
            public ushort Vendor { get; private init; }
            public ushort Product { get; private init; }
            public int Interface { get; private init; }
            public ushort Page => About.Caps.UsagePage;
            public ushort Usage => About.Caps.Usage;
            public int In => About.Caps.InputReportByteLength;
            public int Out => About.Caps.OutputReportByteLength;
            public int Feature => About.Caps.FeatureReportByteLength;
            public string Title => _title.Value;
            // over Bluetooth LE (its HID service is 1812) Windows reads the charge itself
            public bool HasStrength => About.HasStrength && !_path.Contains("{00001812-", StringComparison.OrdinalIgnoreCase);

            HidPort(string path) { _path = path; _about = new Patient<Facts>(Look); _title = new Patient<string>(Called); }

            /// <summary>The same objects for the same paths, so that a device is looked at only once while it is connected.</summary>
            public static List<HidPort> All(List<string> paths)
            {
                lock (Listing) return Listed(paths);   // more than one source asks at once
            }
            static readonly object Listing = new object();

            static List<HidPort> Listed(List<string> paths)
            {
                var old = _seen;
                var now = new Dictionary<string, HidPort>();
                foreach (string p in paths)
                    if ((old.TryGetValue(p, out var known) ? known : Of(p)) is HidPort port) now[p] = port;
                _seen = now;
                return now.Values.ToList();
            }

            static HidPort Of(string path)
            {
                var m = Ids.Match(path);
                if (!m.Success && !((m = Blue.Match(path)).Success && HidBattery.OnBluetooth((ushort)Hex(m.Groups[1]), (ushort)Hex(m.Groups[2])))) return null;
                static int Hex(Group g) => g.Success ? Convert.ToInt32(g.Value, 16) : 0;
                return new HidPort(path) { Vendor = (ushort)Hex(m.Groups[1]), Product = (ushort)Hex(m.Groups[2]), Interface = Hex(m.Groups[3]) };
            }

            /// <returns>Null if Windows did not let us look: that is tried again.</returns>
            Facts Look()
            {
                var caps = new HIDP_CAPS();
                using var h = CreateFileW(_path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);   // access 0: allowed on everything, reads and writes nothing
                if (h.IsInvalid || !HidD_GetPreparsedData(h, out var data)) return null;
                try
                {
                    if (HidP_GetCaps(data, ref caps) != HidOk) return null;
                    ushort n = caps.NumberFeatureValueCaps;
                    var all = new byte[n * ValueCapsSize];
                    if (n > 0 && HidP_GetValueCaps(FeatureReport, all, ref n, data) == HidOk)
                        for (int at = 0; at < n * ValueCapsSize; at += ValueCapsSize)   // HIDP_VALUE_CAPS: the page at 0, the report 2, a range? 12, the limits 40 and 44, the usage 56 (to 58)
                        {
                            ushort first = BitConverter.ToUInt16(all, at + 56), last = all[at + 12] != 0 ? BitConverter.ToUInt16(all, at + 58) : first;
                            if (BitConverter.ToUInt16(all, at) == 0x06 && first <= 0x20 && last >= 0x20)
                                return new Facts(caps, all[at + 2], true, BitConverter.ToInt32(all, at + 40), BitConverter.ToInt32(all, at + 44));
                        }
                }
                finally { HidD_FreePreparsedData(data); }
                return new Facts(caps, 0, false, 0, 0);
            }

            string Called()
            {
                using var h = CreateFileW(_path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                var sb = new StringBuilder(128);
                return h.IsInvalid ? null : HidD_GetProductString(h, sb, sb.Capacity * 2) ? sb.ToString().Trim() : "";   // "": it has no name
            }

            public int? ReadStrength()
            {
                var about = About;
                using var h = CreateFileW(_path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h.IsInvalid || Feature == 0 || !HidD_GetPreparsedData(h, out var data)) return null;
                try
                {
                    var report = new byte[Feature];
                    report[0] = about.Strength;
                    return HidD_GetFeature(h, report, report.Length) && HidP_GetUsageValue(FeatureReport, 0x06, 0, 0x20, out uint raw, data, report, report.Length) == HidOk
                        ? HidBattery.Strength(raw, about.Min, about.Max) : null;
                }
                finally { HidD_FreePreparsedData(data); }
            }

            public IHidLink Open(bool features)
            {
                const uint readWrite = 0xC0000000, read = 0x80000000, overlapped = 0x40000000;
                SafeFileHandle Try(uint access, uint flags) { var h = CreateFileW(_path, access, 3, IntPtr.Zero, 3, flags, IntPtr.Zero); if (!h.IsInvalid) return h; h.Dispose(); return null; }
                if (features) return Feature > 0 && Try(0, 0) is SafeFileHandle f ? new Link(f, this, 0) : null;
                if (In == 0) return null;
                if (Out > 0 && Try(readWrite, overlapped) is SafeFileHandle both) return new Link(both, this, FileAccess.ReadWrite);
                return Try(read, overlapped) is SafeFileHandle one ? new Link(one, this, FileAccess.Read) : null;
            }

            sealed class Link : IHidLink
            {
                readonly SafeFileHandle _h;
                readonly FileStream _io;
                readonly FileAccess _may;
                readonly int _in, _out, _feature;
                /// <param name="may">0: the feature reports only</param>
                public Link(SafeFileHandle h, HidPort port, FileAccess may)
                {
                    (_h, _may, _in, _out, _feature) = (h, may, port.In, port.Out, port.Feature);
                    if (may != 0) _io = new FileStream(h, may, 0, true);
                }

                public bool SetFeature(byte[] report)
                {
                    if (report.Length > _feature) return false;
                    Array.Resize(ref report, _feature);
                    return HidD_SetFeature(_h, report, report.Length);
                }

                public byte[] GetFeature(byte number)
                {
                    if (_feature == 0) return null;
                    var report = new byte[_feature];
                    report[0] = number;
                    return HidD_GetFeature(_h, report, report.Length) ? report : null;
                }

                public byte[] GetInput(byte number)
                {
                    var report = new byte[_in];
                    if (_in == 0) return null;
                    report[0] = number;
                    return HidD_GetInputReport(_h, report, report.Length) ? report : null;
                }

                public bool MayWrite => _may == FileAccess.ReadWrite;

                public bool Write(byte[] report)
                {
                    if (_may != FileAccess.ReadWrite || report.Length > _out) return false;
                    Array.Resize(ref report, _out);   // Windows takes only whole reports
                    try
                    {
                        using var stop = new CancellationTokenSource(300);
                        _io.WriteAsync(report, 0, report.Length, stop.Token).GetAwaiter().GetResult();
                        return true;
                    }
                    catch (OperationCanceledException) { return false; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return HidD_SetOutputReport(_h, report, report.Length); }
                }

                public byte[] Read(TimeSpan wait)
                {
                    if (_io == null || wait <= TimeSpan.Zero) return null;
                    try
                    {
                        var buf = new byte[_in];
                        using var stop = new CancellationTokenSource(wait);
                        int n = _io.ReadAsync(buf, 0, buf.Length, stop.Token).GetAwaiter().GetResult();
                        return n > 0 ? buf[..n] : null;
                    }
                    catch (OperationCanceledException) { return null; }
                }

                public void Dispose() { _io?.Dispose(); _h.Dispose(); }
            }
        }
    }
}
