using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>A G435 receiver that does not exist. The older one answers as BatteryHub and logitech-g435-battery have recorded it: only in its mode
    /// for new firmware, a false level unless it was put into the remote mode first, nothing at all if the charge is the first question. The newer one knows no such mode.</summary>
    sealed class FakeG435 : IHidPort, IHidLink
    {
        public ushort Vendor => 0x046D;
        public ushort Product { get; set; } = G435Receiver.Receiver;
        public int Interface => 3;
        public ushort Page { get; set; } = G435Receiver.Page;
        public ushort Usage => 1;
        public int In => New ? 65 : 64;
        public int Out => New ? 65 : 515;
        bool New => Product == G435Receiver.NewReceiver;
        public int Feature => 64;
        public string Title => "G435";
        public bool HasStrength => false;
        public int? ReadStrength() => null;

        public readonly string File = Path.Combine(Path.GetTempPath(), "hubby-g435-" + Guid.NewGuid().ToString("N"), "g435.txt");
        public readonly List<string> Sent = new List<string>(), Told = new List<string>();
        public readonly List<IHidPort> Ports = new List<IHidPort>();
        public DateTime Time = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public int Volts = 3900, Looks, Opened, LoudFrom = int.MaxValue;
        /// <summary>The frame, by its number, that is refused or breaks; <see cref="Always"/>: every one like it.</summary>
        public int Refuses = -1, Breaks = -1;
        public string Always, MarkAtEntry;
        /// <summary>The frame, by its name, that the receiver takes but does not confirm.</summary>
        public string Unconfirmed;
        /// <summary>Silent: the headset is on and does not say its charge. Off: it is switched off.</summary>
        public bool Locked, Silent, Known, Off, ReadOnly;
        public Action<string> OnSent = _ => { };
        bool _remote, _firmware, _hung;
        int _asked;
        readonly Queue<byte[]> _in = new Queue<byte[]>(), _answers = new Queue<byte[]>();
        public G435Receiver Reader;

        public FakeG435() { Ports.Add(this); Start(); }
        /// <summary>The program starts anew, the file stays.</summary>
        public void Start(bool on = true) => Reader = new G435Receiver(() => Ports, () => ++Looks < LoudFrom, File) { Now = () => Time, Tell = Told.Add, Pause = ms => Time = Time.AddMilliseconds(ms), On = on };

        public IHidLink Open(bool features) { Opened++; return Locked ? null : this; }
        static readonly (string Name, byte[] Frame)[] Old = { ("enter", G435Receiver.Enter), ("linked", G435Receiver.Linked), ("remote", G435Receiver.Remote), ("charge", G435Receiver.Charge), ("local", G435Receiver.Local), ("leave", G435Receiver.Leave) },
            Newer = { ("open", G435Receiver.Open), ("start", G435Receiver.Start), ("begins", G435Receiver.Begins), ("mode", G435Receiver.Mode), ("remote", G435Receiver.NewRemote), ("mode", G435Receiver.ModeAgain), ("charge", G435Receiver.NewCharge), ("local", G435Receiver.NewLocal), ("close", G435Receiver.Close) };
        public bool MayWrite => !ReadOnly;
        public bool Write(byte[] a)
        {
            string name = (New ? Newer : Old).FirstOrDefault(f => a.SequenceEqual(f.Frame)).Name ?? "UNKNOWN";
            if (name == "enter") MarkAtEntry = System.IO.File.ReadAllText(File).Split(' ')[0];
            int n = Sent.Count;
            Sent.Add(name);
            OnSent(name);
            if (n == Breaks) throw new InvalidOperationException("driver");
            if (n == Refuses || name == Always || ReadOnly) return false;
            if (name == "enter") (_firmware, _asked) = (true, 0);
            if (name == "leave") { _firmware = false; _answers.Clear(); }
            if (name == "remote") _remote = true;
            if (name == "local") _remote = false;
            if (New) { if (name == "charge" && _remote && !Off && !Silent) _in.Enqueue(Said(0x00, 0x50, 0x49, 0x06, 0x00, 0x07, 0x00, 0x06, 0x05, 0x00, (byte)Volts, (byte)(Volts >> 8))); return true; }
            _in.Enqueue(new byte[] { 0x03, 0x01, 0x00 });   // a volume key in between
            if (name != Unconfirmed) _in.Enqueue(new byte[] { 0x06, 0x5A, 0, 0, 0, 0, 0, 0 });
            if (!_firmware || name is "enter" or "leave") return true;
            _hung |= name == "charge" && _asked == 0;
            _asked++;
            if (_hung) return true;
            if (name == "linked") _answers.Enqueue(Said(0x06, 0x50, 0x49, 0x0E, 0xC2, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0xE3, (byte)(Off ? 0 : 1)));
            int mv = _remote ? Volts : 234;
            if (name == "charge" && !(_remote && (Off || Silent))) _answers.Enqueue(Said(0x06, 0x50, 0x49, 0x01, 0xC3, 0xBC, 0xFB, 0x17, 0x02, 0x07, 0x00, 0x06, 0x83, 0x00, (byte)mv, (byte)(mv >> 8)));
            return true;
        }
        byte[] Said(params byte[] a) { int n = a.Length; Array.Resize(ref a, New ? 65 : 64); if (!New) a[63] = (byte)(n - 1); return a; }
        public byte[] Read(TimeSpan wait) => _in.TryDequeue(out var a) ? a : null;
        public byte[] GetFeature(byte number) { if (_answers.TryDequeue(out var a)) return a; a = new byte[64]; Array.Fill(a, (byte)0xFF); a[0] = 6; return a; }
        public bool SetFeature(byte[] report) { Sent.Add("UNKNOWN"); return false; }
        public byte[] GetInput(byte number) => null;
        public void Dispose() { }

        /// <summary>A scan, the reading it began to its end, and the scan after it.</summary>
        public string Scan(double minutes = 0)
        {
            Time = Time.AddMinutes(minutes);
            Reader.Read(Known);
            Reader.Settle();
            return Shown();
        }
        public string Shown() { bool on = Reader.On; Reader.On = false; var d = Reader.Read(Known); Reader.On = on; return d == null ? "" : d.Name + " " + d.Percent; }
        public string Way => string.Join(" ", Sent);
        public string Mark => System.IO.File.Exists(File) ? System.IO.File.ReadAllText(File).Split(' ')[0] : "";
    }

    public sealed partial class OverlayWindow
    {
        static void G435Checks(Action<string, bool> check)
        {
            const string Whole = "enter linked remote charge local leave", Newer = "open start begins mode remote mode charge local close";
            var made = new List<FakeG435>();
            FakeG435 New(Action<FakeG435> with = null) { var f = new FakeG435(); with?.Invoke(f); made.Add(f); return f; }

            var g = New();
            check("G435: the frames in their order, first whether the headset is on, the way back at the end", g.Scan() == "Logitech G435 65" && g.Way == Whole && g.Mark == "done" && g.MarkAtEntry == "open" && g.Told.Count == 1);
            check("G435: ten seconds of silence first", g.Looks == 11 && g.Time - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) >= TimeSpan.FromSeconds(10));
            int sent = g.Sent.Count;
            check("G435: at most once in 15 minutes", g.Scan(14) == "Logitech G435 65" && g.Sent.Count == sent && g.Scan(1.1) == "Logitech G435 65" && g.Sent.Count == sent * 2);
            g.LoudFrom = 0;
            check("G435: with sound the last level stays for 30 minutes, then nothing", g.Scan(29) == "Logitech G435 65" && g.Scan(2) == "" && g.Sent.Count == sent * 2);
            var again = New(); again.Scan(); again.Start(); again.Scan(5); bool waits = again.Way == Whole; again.Scan(11);
            check("G435: the 15 minutes hold over a restart too", waits && again.Way == Whole + " " + Whole);

            check("G435: a failure at any step still leads back, out of the remote mode too", Enumerable.Range(0, 6).All(n => new[] { "breaks", "refuses", "unconfirmed" }.All(how =>
            {
                var f = New(x => { if (how == "breaks") x.Breaks = n; else if (how == "refuses") x.Refuses = n; else x.Unconfirmed = n == 5 ? null : Whole.Split(' ')[n]; });
                f.Scan();
                return f.Sent.Last() == "leave" && f.Mark == "done" && !f.Sent.Contains("UNKNOWN") && f.Sent.Contains("remote") == f.Sent.Contains("local") && f.Sent.LastIndexOf("remote") <= f.Sent.IndexOf("local");
            })));
            check("G435: the way back is tried again, and a receiver that never takes it is left alone", Stuck(x => x.Always = "leave"));
            check("G435: the way back counts only when the receiver confirms it", Stuck(x => x.Unconfirmed = "leave"));
            bool Stuck(Action<FakeG435> with)
            {
                var f = New(with);
                f.Scan();
                bool tried = f.Way == Whole + " leave leave" && f.Mark == "open" && f.Told.Count == 1;
                f.Scan(20); f.Scan(20);
                return tried && f.Way == Whole + " leave leave";
            }
            check("G435: an entry that is not confirmed: no question, only the way out", New(x => x.Unconfirmed = "enter") is var shut && shut.Scan() == "" && shut.Way == "enter leave");
            check("G435: without the remote mode there is no question, and the false level is not shown", New(x => x.Always = "remote") is var no && no.Scan() == "" && no.Way == "enter linked remote local leave" && G435Receiver.Volts(new byte[] { 6, 7, 0, 6, 0x82, 0, 0xEA, 0, 0 }) == null);

            var off0 = New(x => x.Off = true);
            for (int i = 0; i < 20; i++) off0.Scan(16);
            check("G435: a headset that is off is only asked whether it is on, and that is no failure", off0.Way == string.Join(" ", Enumerable.Repeat("enter linked leave", 20)) && off0.Mark == "done" && off0.Shown() == "" && !off0.Told.Any(s => s.Contains("not asked again")));
            off0.Off = false; off0.Sent.Clear();
            check("G435: switched on after five hours its level comes back by itself", off0.Scan(16) == "Logitech G435 65" && off0.Way == Whole);
            var between = New(x => x.Silent = true); between.Scan(); between.Off = true; between.Scan(16); between.Off = false; between.Scan(16); between.Silent = false;
            check("G435: a headset that is off ends the row of failures", between.Scan(16) == "Logitech G435 65");
            check("G435: the answers recorded by BatteryHub", G435Receiver.Volts(FakeHid.Bytes("06 50 49 01 C3 BC FB 17 02 07 00 06 84 00 D2 0F 00 00")) == 4050 && G435Receiver.Volts(FakeHid.Bytes("06 50 49 01 C0 39 84 2D 02 07 00 06 82 00 EA 00 00 00")) == null && Linked(12, 1) == true && Linked(12, 0) == false && Linked(11, 0) == null && Linked(12, 0xFF) == null);
            bool? Linked(byte length, byte on) { var a = new byte[64]; FakeHid.Bytes("06 50 49 0E C2 00 00 00 00 02 00 E3").CopyTo(a, 0); (a[12], a[63]) = (on, length); return G435Receiver.IsOn(a); }

            check("G435: a level no battery has is not shown", New(x => x.Volts = 102) is var odd && odd.Scan() == "" && odd.Way == Whole && New(x => x.Volts = 4400).Scan() == "");

            check("G435: sound, or a call in silence, before or during the ten seconds or right before the entry: nothing is sent", new[] { 1, 5, 11 }.All(n =>
            {
                var f = New(x => x.LoudFrom = n);
                return f.Scan() == "" && f.Sent.Count == 0 && f.Looks == n && f.Mark is "" or "done";
            }));
            var late = New(x => x.LoudFrom = 11); late.Scan(); late.LoudFrom = int.MaxValue;
            check("G435: the next silence is used then", late.Scan(1) == "Logitech G435 65" && late.Way == Whole);

            check("G435: a mark left by a crash: the way out, once, and nothing else for 15 minutes", Crash());
            bool Crash()
            {
                var f = New();
                Directory.CreateDirectory(Path.GetDirectoryName(f.File));
                File.WriteAllText(f.File, "open " + f.Time.AddHours(-1).ToString("O"));
                f.Scan();
                bool once = f.Way == "leave" && f.Mark == "done" && f.Looks == 0;
                f.Scan(1); f.Start(); f.Scan(1);
                return once && f.Way == "leave" && f.Scan(15) != "" && f.Way == "leave " + Whole;
            }

            check("G435: two failures in a row are enough, until it is connected anew", Twice());
            bool Twice()
            {
                var f = New(x => x.Silent = true);
                f.Scan(); f.Scan(16); f.Scan(16); f.Scan(16);
                bool two = f.Way == Whole + " " + Whole && f.Told.Count == 2;
                f.Silent = false;
                f.Ports.Clear(); f.Scan(1.5); f.Ports.Add(f);
                return two && f.Scan(1) == "Logitech G435 65";
            }
            var known = New(x => x.Known = true);
            check("G435: over Bluetooth Windows knows it, the receiver is left alone", known.Scan() == "" && known.Opened == 0 && known.Looks == 0);
            FakeG435 Fresh(Action<FakeG435> with = null) => New(x => { x.Product = G435Receiver.NewReceiver; x.Page = G435Receiver.NewPage; with?.Invoke(x); });
            var other = Fresh(x => x.LoudFrom = 0);
            check("G435, newer receiver: the level in a usual session, with sound too", other.Scan() == "Logitech G435 65" && other.Way == Newer && other.Looks == 0 && other.Mark == "");
            check("G435, newer receiver: at most once in 15 minutes", other.Scan(14) == "Logitech G435 65" && other.Way == Newer && other.Scan(1.1) == "Logitech G435 65" && other.Way == Newer + " " + Newer);
            var frames = new[] { G435Receiver.Open, G435Receiver.Start, G435Receiver.Begins, G435Receiver.Mode, G435Receiver.NewRemote, G435Receiver.ModeAgain, G435Receiver.NewCharge, G435Receiver.NewLocal, G435Receiver.Close };
            check("G435, newer receiver: no frame of the mode for new firmware, and every sum is right", frames.All(a => a.Length == 65 && a[0] == 0 && a[1] is 0x80 or 0x84 or 0x85 && Sum(a)) && G435Receiver.Sum(System.Text.Encoding.ASCII.GetBytes("123456789")) == 0x31C3);
            bool Sum(byte[] a) { var b = a[1..]; int sum = b[2] | b[3] << 8; b[2] = b[3] = 0; return G435Receiver.Sum(b) == sum; }
            check("G435, newer receiver: a failure at any step closes the session and the remote mode", Enumerable.Range(0, 9).All(n => new[] { true, false }.All(breaks =>
            {
                var f = Fresh(x => { if (breaks) x.Breaks = n; else x.Refuses = n; });
                f.Scan();
                return f.Sent.Last() == "close" && f.Sent.Contains("remote") == f.Sent.Contains("local") && f.Sent.LastIndexOf("remote") <= f.Sent.IndexOf("local") && !f.Sent.Contains("UNKNOWN") && (n < 7 ? f.Shown() == "" : f.Shown() == "Logitech G435 65");
            })));
            var broken = Fresh(x => x.Always = "charge"); broken.Scan(); broken.Scan(16); int tries = broken.Sent.Count; broken.Scan(16);
            check("G435, newer receiver: two real failures in a row are enough, until it is connected anew", broken.Sent.Count == tries && Anew());
            bool Anew() { broken.Always = null; broken.Ports.Clear(); broken.Scan(1.5); broken.Ports.Add(broken); return broken.Scan(1) == "Logitech G435 65"; }
            var away = Fresh(x => x.Off = true); for (int i = 0; i < 20; i++) away.Scan(16);
            bool asked = away.Way == string.Join(" ", Enumerable.Repeat(Newer, 40)); away.Off = false;
            check("G435, newer receiver: off for five hours, asked twice each time, and the level comes back when it is on", asked && away.Scan(16) == "Logitech G435 65");
            check("G435, newer receiver: known over Bluetooth, held by another program, closing: nothing is sent", new[] { Fresh(x => x.Known = true), Fresh(x => x.ReadOnly = true), Fresh(x => x.Reader.Halt()) }.All(f => f.Scan() == "" && f.Sent.Count == 0));
            var middle = Fresh(); middle.OnSent = name => { if (name == "remote") System.Threading.Tasks.Task.Run(middle.Reader.Halt).Wait(100); };
            check("G435, newer receiver: closing in the middle ends the session first", middle.Scan() == "" && middle.Way == "open start begins mode remote local close");
            check("G435: another page is not asked, a locked one is passed over", New(x => x.Page = 0xFF00) is var page && page.Scan() == "" && page.Opened == 0 && New(x => x.Locked = true) is var locked && locked.Scan() == "" && locked.Sent.Count == 0 && locked.Told.Count == 0 && locked.Mark == "");
            var held = New(x => x.ReadOnly = true); held.Scan(); held.Scan(16); held.Scan(16); held.ReadOnly = false;
            check("G435: while another program holds the receiver nothing is sent, afterwards it is asked", held.Sent.Count == 0 && held.Scan(16) == "Logitech G435 65");
            var off = New(); off.Start(on: false);
            check("G435: a run for diagnostics never asks", off.Scan() == "" && off.Opened == 0 && off.Looks == 0);

            var closing = New(); closing.Reader.Halt();
            check("G435: closing, sleep, an update: nothing begins; after sleep it goes on", closing.Scan() == "" && closing.Sent.Count == 0 && Resumed());
            bool Resumed() { closing.Reader.Resume(); closing.Scan(); return closing.Sent.Count == 0 && closing.Scan(1.1) == "Logitech G435 65"; }
            check("G435: closing in the middle waits for the way back", Closing());
            bool Closing()
            {
                var f = New(x => x.Silent = true);
                System.Threading.Tasks.Task halt = null;
                bool early = false;
                f.OnSent = name =>
                {
                    if (name == "charge") { halt = System.Threading.Tasks.Task.Run(f.Reader.Halt); System.Threading.Thread.Sleep(100); early |= halt.IsCompleted; }
                    if (name == "leave") early |= halt.IsCompleted;
                };
                f.Scan();
                return halt.Wait(5000) && !early && f.Way == Whole && f.Mark == "done";
            }

            check("G435: from millivolts to percent", new[] { (4300, 100), (4200, 100), (4100, 90), (4000, 80), (3900, 65), (3800, 50), (3750, 40), (3700, 30), (3650, 20), (3600, 10), (3500, 5), (3300, 0), (3100, 0), (3850, 58), (4150, 95) }.All(p => G435Receiver.Percent(p.Item1) == p.Item2));
            foreach (var f in made) try { Directory.Delete(Path.GetDirectoryName(f.File), true); } catch (IOException) { }
        }
    }
}
