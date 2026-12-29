using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>HID devices that do not exist: what they are asked is written down, the answers are made up.</summary>
    sealed class FakeHid
    {
        public sealed class Port : IHidPort, IHidLink
        {
            public ushort Vendor { get; init; }
            public ushort Product { get; init; }
            public int Interface { get; init; }
            public ushort Page { get; init; }
            public ushort Usage { get; init; }
            public string Title { get; init; } = "Mouse";
            public byte[][] Answers = Array.Empty<byte[]>();
            public bool Refuses, Fails;
            /// <summary>The standard field, null: not declared.</summary>
            public int? Strength;
            public int In { get; set; } = 64;
            public int Out { get; set; } = 64;
            public int Feature { get; set; }
            /// <summary>Request (its beginning) → the answer; an answer to a feature report comes back from the same report, or on <see cref="Beside"/>.</summary>
            public readonly List<(string Ask, string Answer)> Script = new List<(string, string)>();
            public Port Beside;
            byte[] _feature;
            public bool HasStrength => Strength != null;
            public int? ReadStrength() => Strength;
            bool Scripted(byte[] report)
            {
                string said = BitConverter.ToString(report).Replace('-', ' ');
                var line = Script.FirstOrDefault(s => said.StartsWith(s.Ask, StringComparison.OrdinalIgnoreCase));
                if (Script.Count == 0) return false;
                var to = Beside ?? this;
                to.Answers = line.Answer == null ? Array.Empty<byte[]>() : line.Answer.Split('|').Select(Bytes).ToArray();
                to._next = 0;
                if (Feature > 0) _feature = line.Answer == null ? report : Pad(to.Answers[0]);
                return true;
            }
            byte[] Pad(byte[] a) { Array.Resize(ref a, Math.Max(a.Length, Feature)); return a; }
            public bool SetFeature(byte[] report) { if (Refuses || Feature == 0) return false; Asked.Add(report); Scripted(report); return true; }
            public byte[] GetFeature(byte number) => _feature;
            public byte[] GetInput(byte number) => _next < Answers.Length ? Answers[_next++] : new byte[Math.Max(In, 2)];
            public readonly List<byte[]> Asked = new List<byte[]>();
            int _next;
            public IHidLink Open(bool features) { _next = 0; return this; }
            public bool MayWrite => true;
            public bool Write(byte[] report) { if (Fails) throw new InvalidOperationException("driver"); if (Refuses) return false; Asked.Add(report); if (!Scripted(report)) _next = 0; return true; }
            public byte[] Read(TimeSpan wait) => _next < Answers.Length ? Answers[_next++] : null;
            public void Dispose() { }
        }

        public readonly List<Port> Ports = new List<Port>();
        public readonly List<string> Told = new List<string>();
        public DateTime Time = new DateTime(2026, 1, 1);
        public readonly HidBattery Reader;
        public FakeHid() => Reader = new HidBattery(() => Ports) { Now = () => Time, Tell = Told.Add, Pause = _ => { }, Quick = true };

        /// <summary>The port of a listed model that would be asked.</summary>
        public Port Add(ushort vendor, ushort product, params string[] answers)
        {
            var m = HidBattery.Models.Single(x => x.Vendor == vendor && x.Product == product);
            var p = new Port { Vendor = vendor, Product = product, Interface = Math.Max(0, m.Interface), Page = m.Page == 0 ? (ushort)0xFF00 : m.Page, Usage = m.Usage, Answers = answers.Select(Bytes).ToArray() };
            Ports.Add(p);
            return p;
        }

        public static byte[] Bytes(string hex) => hex.Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray();

        /// <summary>The answer of a VXE mouse with a right sum.</summary>
        public static string Vxe(int percent, bool charging = false)
        {
            var a = new byte[17];
            (a[0], a[1], a[5], a[6], a[7]) = (0x08, 0x04, 2, (byte)percent, (byte)(charging ? 1 : 0));
            a[16] = (byte)(0x55 - a.Sum(b => b));
            return BitConverter.ToString(a).Replace('-', ' ');
        }

        public string Read() => string.Join(", ", Reader.Read().Select(d => $"{d.Name} {d.Percent}{(d.Charging ? "+" : "")}"));
        public string After(double seconds) { Time = Time.AddSeconds(seconds); return Read(); }
    }

    public sealed partial class OverlayWindow
    {
        /// <summary>The recorded answers are the ones their owners have published, see docs/hid-charge.md.</summary>
        static void CompXChecks(Action<string, bool> check)
        {
            FakeHid Frame(ushort vendor, ushort pid, string title, string there, string power)
            {
                var h = new FakeHid();
                var p = new FakeHid.Port { Vendor = vendor, Product = pid, Page = 0xFF02, Usage = 2, In = 17, Out = 17, Title = title };
                if (there != null) p.Script.Add(("08 03", there));
                p.Script.Add(("08 04", power));
                h.Ports.Add(p);
                return h;
            }
            const string Here = "08 03 00 00 00 01 01 A5 7C 2D 00 00 00 00 00 00 FA", Gone = "08 03 00 00 00 01 00 A5 7C 2D 00 00 00 00 00 00 FB";
            const string Full = "08 04 00 00 00 02 64 00 10 5D 00 00 00 00 00 00 76", Wired = "08 04 00 00 00 02 5F 01 10 7A 00 00 00 00 00 00 5D";
            check("charge, 17 bytes: a VXE MAD R on its receiver and on its cable", Frame(0x373B, 0x104D, "MAD 1K Dongle", Here, Full).Read() == "VXE MAD R 100" && Frame(0x373B, 0x103F, "MAD R", null, Wired).Read() == "VXE MAD R 95+");
            var away = Frame(0x373B, 0x104D, "MAD 1K Dongle", Gone, Full);
            check("charge, 17 bytes: a receiver without its mouse has no charge to tell, that is no error", away.Read() == "" && away.Told.Count == 0 && away.Ports[0].Asked.Count == 1);
            check("charge, 17 bytes: one that does not know the question is asked for the charge anyway", Frame(0x33E4, 0x3854, "2.4G Wireless", null, "08 04 00 00 00 02 50 00 0F AD 00 00 00 00 00 00 3B").Read() == "G-Wolves 80");
            check("charge, 17 bytes: ATK recorded: battery, charging, full", new[] { ("08 04 00 00 00 02 19 00 0E 46 00 00 00 00 00 00 DA", "25"), ("08 04 00 00 00 02 2D 01 0F 06 00 00 00 00 00 00 04", "45+"), ("08 04 00 00 00 02 64 01 10 8E 00 00 00 00 00 00 44", "100+") }
                .All(r => Frame(0x373B, 0x1017, "", null, r.Item1).Read() == "ATK X1 Pro Max " + r.Item2));
            check("charge, 17 bytes: the level without a byte for the charger", Frame(0x3554, 0xF515, "", null, "08 04 00 00 00 01 2A 01 00 00 00 00 00 00 00 00 1D").Read() == "Scyrox V8S 42");
            check("charge, 17 bytes: the shorter of two collections is asked", TwoPages());
            bool TwoPages()
            {
                var h = Frame(0x373B, 0x1115, "", null, Full);
                var longer = new FakeHid.Port { Vendor = 0x373B, Product = 0x1115, Page = 0xFF02, Usage = 2, In = 19, Out = 19 };
                h.Ports.Insert(0, longer);
                return h.Read() == "ATK A9 Plus 100" && longer.Asked.Count == 0;
            }
            FakeHid Side(ushort vendor, ushort pid, params (string, string)[] script)
            {
                var h = new FakeHid();
                var ear = new FakeHid.Port { Vendor = vendor, Product = pid, Interface = 1, Page = 0xFF01, Usage = 2, In = 17, Out = 0, Title = "2.4G Wireless Receiver" };
                var mouth = new FakeHid.Port { Vendor = vendor, Product = pid, Interface = 1, Page = 0xFF02, Usage = 2, In = 0, Out = 0, Feature = 17, Beside = ear, Title = ear.Title };
                mouth.Script.AddRange(script);
                h.Ports.Add(ear); h.Ports.Add(mouth);
                return h;
            }
            string noName = Loc.S("Мышь", "Mouse");
            check("charge, Areson: tens and percent", Side(0x25A7, 0xFA4A, ("08 04", "09 04 00 00 00 02 07 00 00 00 00 00 00 00 00 00 3F")).Read() == noName + " 70" && Side(0x25A7, 0xFA07, ("08 04", "09 04 00 00 00 02 08 00 00 00 00 00 00 00 00 00 3E")).Read() == noName + " 80"
                && Side(0x260D, 0x1074, ("08 04", "09 04 00 00 00 02 5A 00 00 00 00 00 00 00 00 00 EC")).Read() == "Dareu EM901X / A950 90");
            string level = "09 04 00 00 00 02 5A 00 00 00 00 00 00 00 00 00 EC";
            check("charge, Areson: a receiver that repeats the last level must say that the mouse is there", Side(0x3367, 0x1961, ("08 04", level)).Read() == "" && Side(0x3367, 0x1961, ("08 04", level), ("08 03", "09 03 00 00 00 01 00 00 00 00 00 00 00 00 00 00 48")).Read() == ""
                && Side(0x3367, 0x1961, ("08 04", level), ("08 03", "09 03 00 00 00 01 01 00 00 00 00 00 00 00 00 00 47")).Read() == "Endgame Gear XM2we / OP1we 90");

            // names of shared receivers
            check("charge: a shared receiver is named by what it says, or by its brand", HidBattery.NameOf("ATK", "ATK Mouse 8K Dongle") == "ATK" && HidBattery.NameOf("ATK", "Wireless mouse 8k dongle-L") == "ATK" && HidBattery.NameOf("ATK", "NK mouse NANO dongle") == "ATK"
                && HidBattery.NameOf("Redragon", "3-mode mouse") == "Redragon" && HidBattery.NameOf("Chimera V2", "2.4G Wireless Receiver") == "Chimera V2" && HidBattery.NameOf("", "2.4G Dual Mode Mouse") == noName && HidBattery.NameOf("", null) == noName
                && HidBattery.NameOf("", "Nova Ergo Mouse") == "Nova Ergo" && HidBattery.NameOf("Pulsar", "Pulsar X2 CrazyLight 8K Dongle") == "Pulsar X2 CrazyLight" && HidBattery.NameOf("", "Compx 2.4G Wireless 8K") == noName);
            var kiro = Frame(0x3554, 0xFB5A, "Red Square Kiro 1K Receiver", Here, Full);
            kiro.Ports.AddRange(Frame(0x3554, 0xF511, "Red Square Kiro", null, Wired).Ports);
            check("charge: a mouse known by its title on a shared cable is the one of its receiver", kiro.Read() == "Red Square Kiro 95+");

            // the feature report of 64 bytes
            FakeHid Page(ushort vendor, ushort pid, string ask, string answer, string title = "", ushort page = 0xFFFF)
            {
                var h = new FakeHid();
                var p = new FakeHid.Port { Vendor = vendor, Product = pid, Page = page, Feature = 65, In = 0, Out = 0, Title = title };
                p.Script.Add((ask, answer));
                h.Ports.Add(p);
                return h;
            }
            const string Get = "00 00 00 02 02 00 83", Old = "00 00 02 8F";
            check("charge, page command: Glorious, LAMZU, WLmouse recorded", Page(0x258A, 0x2019, Get, "00 A1 00 02 02 00 83 00 64").Read() == "Glorious Model O 2 PRO 100" && Page(0x37B0, 0x0009, Get, "00 A1 00 02 02 00 83 01 2A").Read() == "LAMZU Inca 42+" && Page(0x36A7, 0xA883, Get, "00 A1 00 02 02 00 83 00 4C").Read() == "WLmouse Beast X 76");
            check("charge, page command: three are asked as the device itself", Page(0x373E, 0x006A, "00 00 00 00 02 00 83", "00 A1 00 00 02 00 83 00 64").Read() == "CRDRAKO KO-ONE 100");
            check("charge, page command: G-Wolves ask the older way, by receiver or cable", Page(0x33E4, 0x3517, Old + " 01", "00 A1 02 8F 01 00 4C").Read() == "G-Wolves Fenrir 76" && Page(0x33E4, 0x3508, Old + " 00", "00 A1 02 8F 00 01 64").Read() == "G-Wolves Fenrir 100+");
            check("charge, page command: asleep, busy, refused, another command, no such level: nothing", new[] { "00 A4 00 02 02 00 83 00 00", "00 02 00 02 02 00 83 00 00", "00 A0 00 02 02 00 83 00 00", "00 A2 00 02 02 00 83 00 50", "00 A1 00 02 06 00 81 00 00 07 02", "00 A1 00 02 02 01 83 00 64", "00 A1 00 02 02 00 83 00 65",
                "00 A1 00 02 02 00 83 00 00", "00 A1 00 02 01 00 83 00 64", "04 A1 00 02 02 00 83 00 64", null }.All(a => Page(0x36A7, 0xA883, Get, a).Read() == ""));
            var other = Page(0x258A, 0x2019, Get, "00 A1 00 02 02 00 83 00 64", page: 1);
            check("charge, page command: a keyboard with the numbers of the chip maker is left alone, without a word", other.Read() == "" && other.Ports[0].Asked.Count == 0 && other.Told.Count == 0);
            check("charge, page command: a shared receiver shows its brand", Page(0x37B0, 0x0001, Get, "00 A1 00 02 02 00 83 00 64", "8K Receiver").Read() == "LAMZU 100");
        }

        static void HidBatteryChecks(Action<string, bool> check)
        {
            const ushort X = 0x3554, A = 0x373B, S = 0x1038;
            string One(ushort vendor, ushort pid, params string[] answers) { var h = new FakeHid(); h.Add(vendor, pid, answers); return h.Read(); }

            check("charge over HID: every model once, each with one short request", HidBattery.Models.GroupBy(m => (m.Vendor, m.Product)).All(g => g.Count() == 1) && HidBattery.Models.All(m => (m.Talk != null || m.Many != null) != (m.Ask?.Length is 2 or 3 or 17)));
            var hid = new FakeHid(); var vxe = hid.Add(X, 0xF58A, FakeHid.Vxe(64));
            check("charge over HID: a VXE R1 PRO on its receiver", hid.Read() == "VXE R1 PRO 64" && vxe.Asked.Count == 1 && vxe.Asked[0].SequenceEqual(FakeHid.Bytes("08 04 00 00 00 00 00 00 00 00 00 00 00 00 00 00 49")) && hid.Told.Count == 0);
            check("charge over HID: VXE charging, and an ATK receiver", One(X, 0xF58C, FakeHid.Vxe(0, true)) == "VXE R1 PRO 0+" && One(A, 0x101A, FakeHid.Vxe(9)) == "ATK 9");
            string good = FakeHid.Vxe(64);
            check("charge over HID: a spoilt VXE answer is thrown away", new[] { good[..^2] + "00", good + " 00", good.Replace("08 04", "08 05"), good[..^3], FakeHid.Vxe(101), FakeHid.Vxe(0), "08 04 01 00 00 02 40 00 00 00 00 00 00 00 00 00 06" }.All(a => One(X, 0xF58A, a) == ""));
            check("charge over HID: the right answer is found among others", One(X, 0xF58A, "08 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 4C", good) == "VXE R1 PRO 64");

            // SteelSeries mice
            check("charge over HID: Aerox and Prime", One(S, 0x1838, "00 D2 0B") == "SteelSeries Aerox 3 50" && One(S, 0x183A, "00 92 8B") == "SteelSeries Aerox 3 50+" && One(S, 0x1840, "00 D2 7F") == "SteelSeries Prime 100"
                && One(S, 0x1838, "00 92 0B") == "" && One(S, 0x1838, "00 D2 00") == "" && One(S, 0x1838, "00 D2 20") == "" && One(S, 0x1838, "00 D2") == "");
            check("charge over HID: Aerox 3 Gen 2", One(S, 0x1890, "00 D2 00 2A") == "SteelSeries Aerox 3 Gen 2 42" && One(S, 0x1892, "00 92 01 2A") == "SteelSeries Aerox 3 Gen 2 42+" && One(S, 0x1890, "00 D2 00 FF") == "");
            check("charge over HID: Rival", One(S, 0x1830, "00 32 00 01") == "SteelSeries Rival 3 50+" && One(S, 0x1872, "00 32 00 01") == "SteelSeries Rival 3 Gen 2 50" && One(S, 0x1726, "00 32 00 00") == "SteelSeries Rival 650 50" && One(S, 0x1830, "00 65 00 00") == "");

            // SteelSeries headsets: level, charging, switched off, spoilt
            string rest = string.Join(" ", Enumerable.Repeat("00", 8));
            foreach (var (pid, name, level, off, odd) in new (ushort, string, string, string, string)[]
            {
                (0x12B3, "Arctis 1 80", "06 12 03 50", "06 12 01 50", "06 13 03 50"),
                (0x12AD, "Arctis 7 80", "06 18 50", "06 18 00", "06 18 65"),
                (0x12C2, "Arctis 9 50+", "00 AA 01 00 7F 01", "00 AA 01 00 7F FF", "00 AA 01 00 9B 00"),
                (0x220E, "Arctis 7+ 75+", "00 B0 03 03 01", "00 B0 01 03 00", "00 B0 03 05 00"),
                (0x2202, "Arctis Nova 7 50", "00 B0 03 02 03", "00 B0 03 02 00", "00 B1 03 02 03"),
                (0x22A1, "Arctis Nova 7 62+", "00 B0 03 3E 01", "00 B0 03 3E 00", "00 B0 03 65 03"),
                (0x2232, "Arctis Nova 5 62+", "00 B0 03 00 3E 01", "00 B0 02 00 3E 00", "00 B0 03 00 65 00"),
                (0x230A, "Arctis GameBuds 40", "00 B0 00 00 01 01 50 28", "00 B0 00 00 03 03 50 28", "00 B0 00 00 01 01 50 65"),
                (0x12E0, "Arctis Nova Pro Wireless 50+", "06 B0 00 00 00 00 04 " + rest + " 02", "06 B0 00 00 00 00 04 " + rest + " 01", "06 B0 00 00 00 00 09 " + rest + " 08"),
                (0x2244, "Arctis Nova Elite 50+", "01 B0 00 00 00 00 32 " + rest + " 02", "01 B0 00 00 00 00 32 00 00 00 00 00 00 00 01 00", "01 B1 00 00 00 00 32 " + rest + " 08"),
            })
                check("charge over HID: SteelSeries " + name, One(S, pid, level) == "SteelSeries " + name && One(S, pid, off) == "" && One(S, pid, odd) == "");
            check("charge over HID: one earbud in the case does not count", One(S, 0x230A, "00 B0 00 00 01 03 50 28") == "SteelSeries Arctis GameBuds 80");

            // how often, and sleep
            hid = new FakeHid(); vxe = hid.Add(X, 0xF58A, good); hid.Read(); hid.After(30);
            check("charge over HID: asked once a minute at most", vxe.Asked.Count == 1 && hid.After(31) == "VXE R1 PRO 64" && vxe.Asked.Count == 2);
            vxe.Answers = Array.Empty<byte[]>();
            check("charge over HID: a short sleep does not take the row away, a long one does", hid.After(61) == "VXE R1 PRO 64" && hid.After(180) == "VXE R1 PRO 64" && hid.After(120) == "");
            check("charge over HID: it has not answered: the log says so once", hid.Told.Count == 1 && hid.Told[0].Contains("3554:F58A") && hid.Told[0].Contains("no answer"));
            vxe.Answers = new[] { FakeHid.Bytes(good) }; string woke = hid.After(61); hid.Ports.Clear();
            check("charge over HID: awake it is back, unplugged it is gone at once", woke == "VXE R1 PRO 64" && hid.Read() == "");
            hid = new FakeHid(); var cans = hid.Add(S, 0x22A1, "00 B0 03 3E 03"); string on = hid.Read(); cans.Answers = new[] { FakeHid.Bytes("00 B0 03 3E 00") };
            check("charge over HID: a headset that is switched off leaves", on.EndsWith("62") && hid.After(61) == "" && hid.Told.Count == 0);

            // the receiver and the cable
            hid = new FakeHid(); vxe = hid.Add(X, 0xF58A, good); hid.Read(); var wire = hid.Add(X, 0xF58C, FakeHid.Vxe(70, true));
            check("charge over HID: receiver and cable are one row, the cable knows better", hid.Read() == "VXE R1 PRO 70+" && hid.After(61) == "VXE R1 PRO 70+" && vxe.Asked.Count == 2);
            hid.Ports.Remove(wire);
            check("charge over HID: off the cable the row stays and does not charge", hid.Read() == "VXE R1 PRO 70");
            hid = new FakeHid(); hid.Add(A, 0x101A, FakeHid.Vxe(20)); hid.Add(A, 0x11B6, FakeHid.Vxe(21, true));
            check("charge over HID: an ATK mouse on its cable takes the place of the nameless receiver", hid.Read() == "ATK A9 Ultimate 21+");

            // one bad device, and strangers
            hid = new FakeHid(); hid.Add(S, 0x1838, "00 D2 0B").Fails = true; hid.Add(X, 0xF58A, good);
            check("charge over HID: one that fails does not hide the others", hid.Read() == "VXE R1 PRO 64" && hid.Told.Count == 1);
            hid = new FakeHid(); var shut = new FakeHid.Port { Vendor = S, Product = 0x12E0, Interface = 4, Page = 0xFF00, Usage = 1, Refuses = true }; hid.Ports.Add(shut); hid.Add(S, 0x12E0, "06 B0 00 00 00 00 04 " + rest + " 08");
            check("charge over HID: the collection that takes the request is found", hid.Read() == "SteelSeries Arctis Nova Pro Wireless 50" && hid.Told.Count == 0);
            hid = new FakeHid(); var other = new[] { new FakeHid.Port { Vendor = X, Product = 0xABCD, Page = 1, Usage = 2, Title = "VXE New\n" }, new FakeHid.Port { Vendor = X, Product = 0xABCD, Interface = 1, Page = 0xFF02, Usage = 2 }, new FakeHid.Port { Vendor = S, Product = 0xABCD, Interface = 3, Page = 0xFFC0, Usage = 1 } };
            hid.Ports.AddRange(other); hid.Read(); hid.After(61);
            check("charge over HID: an unknown model is never asked, the log names it once", other.All(p => p.Asked.Count == 0) && hid.Told.Count == 1 && hid.Told[0] == "HID 3554:ABCD \"VXE New\" is not in the list: 0001:0002 FF02:0002");
            hid = new FakeHid(); var wrong = new FakeHid.Port { Vendor = X, Product = 0xF58A, Page = 1, Usage = 2 }; hid.Ports.Add(wrong);
            check("charge over HID: nor is another collection of a known one", hid.Read() == "" && wrong.Asked.Count == 0);

            // the standard field of HID
            hid = new FakeHid(); var plain = new FakeHid.Port { Vendor = 0x1234, Product = 1, Page = 1, Usage = 6, Title = "Some Keyboard", Strength = 85 }; hid.Ports.Add(plain);
            check("charge over HID: any device with the standard field is shown, and never written to", hid.Read() == "Some Keyboard 85" && hid.Reader.Read()[0].Kind == DeviceKind.Keyboard && plain.Asked.Count == 0);
            check("charge over HID: the standard field by its range", HidBattery.Strength(128, 0, 255) == 50 && HidBattery.Strength(64, 0, -1) == 64 && HidBattery.Strength(101, 0, 100) == null);
            hid = new FakeHid(); hid.Ports.Add(new FakeHid.Port { Vendor = 0x1234, Product = 2, Strength = 0 }); hid.Ports.Add(new FakeHid.Port { Vendor = 0x046D, Product = 3, Strength = 50 });
            check("charge over HID: nothing from an empty field, nor from a maker with a source of its own", hid.Read() == "" && hid.Told.Count == 0);

            CompXChecks(check);
            G435Checks(check);
            RazerChecks(check);
            LookChecks(check);
            BrandChecks(check);
            MiceAndBoardChecks(check);
            HeadsetAndPadChecks(check);
            HubChecks(check);

            var twice = BatteryService.Together(new[] { new List<BatteryDevice> { new BatteryDevice { Name = "vxe r1 pro", Percent = 50 } }, new List<BatteryDevice> { new BatteryDevice { Name = "VXE R1 PRO", Percent = 64 }, new BatteryDevice { Name = "b", Percent = 1 } } });
            check("charge over HID: a name that G HUB has listed already is not shown twice", twice.Count == 2 && twice[0].Percent == 50);
        }
    }
}
