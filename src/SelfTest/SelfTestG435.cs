using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>A G435 receiver that does not exist. It answers like the real one: a false level unless it was put into the remote mode first.</summary>
    sealed class FakeG435 : IHidPort, IHidLink
    {
        public ushort Vendor => 0x046D;
        public ushort Product { get; set; } = G435Receiver.Receiver;
        public int Interface => 3;
        public ushort Page { get; set; } = G435Receiver.Page;
        public ushort Usage => 1;
        public int In => 64;
        public int Out => 64;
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
        public bool Locked, Silent, Known;
        public Action<string> OnSent = _ => { };
        bool _remote;
        public G435Receiver Reader;

        public FakeG435() { Ports.Add(this); Start(); }
        /// <summary>The program starts anew, the file stays.</summary>
        public void Start(bool on = true) => Reader = new G435Receiver(() => Ports, () => ++Looks < LoudFrom, File) { Now = () => Time, Tell = Told.Add, Pause = ms => Time = Time.AddMilliseconds(ms), On = on };

        public IHidLink Open(bool features) { Opened++; return Locked ? null : this; }
        static readonly (string Name, byte[] Frame)[] Frames = { ("enter", G435Receiver.Enter), ("remote", G435Receiver.Remote), ("charge", G435Receiver.Charge), ("local", G435Receiver.Local), ("leave", G435Receiver.Leave) };
        public bool SetFeature(byte[] a)
        {
            string name = Frames.FirstOrDefault(f => a.Length == 64 && a.Take(f.Frame.Length).SequenceEqual(f.Frame) && a.Skip(f.Frame.Length).All(b => b == 0)).Name ?? "UNKNOWN";
            if (name == "enter") MarkAtEntry = System.IO.File.ReadAllText(File).Split(' ')[0];
            int n = Sent.Count;
            Sent.Add(name);
            OnSent(name);
            if (n == Breaks) throw new InvalidOperationException("driver");
            if (n == Refuses || name == Always) return false;
            if (name == "remote") _remote = true;
            if (name == "local") _remote = false;
            return true;
        }
        public byte[] GetFeature(byte number)
        {
            Sent.Add("read");
            if (Silent) return null;
            var a = new byte[64];
            int mv = Sent.Contains("charge") && _remote ? Volts : 102;
            new byte[] { 0x06, 0x04, 0x03, 0x06, 0x80, 0x00, (byte)mv, (byte)(mv >> 8) }.CopyTo(a, 0);
            return a;
        }
        public bool Write(byte[] report) { Sent.Add("UNKNOWN"); return false; }
        public byte[] Read(TimeSpan wait) => null;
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
        public string Way => string.Join(" ", Sent.Where(s => s != "read"));
        public string Mark => System.IO.File.Exists(File) ? System.IO.File.ReadAllText(File).Split(' ')[0] : "";
    }

    public sealed partial class OverlayWindow
    {
        static void G435Checks(Action<string, bool> check)
        {
            const string Whole = "enter remote charge local leave";
            var made = new List<FakeG435>();
            FakeG435 New(Action<FakeG435> with = null) { var f = new FakeG435(); with?.Invoke(f); made.Add(f); return f; }

            var g = New();
            check("G435: the frames in their order, the first answer is thrown away, the way back at the end", g.Scan() == "Logitech G435 65" && string.Join(" ", g.Sent) == "enter read remote charge read local leave" && g.Mark == "done" && g.MarkAtEntry == "open" && g.Told.Count == 1);
            check("G435: ten seconds of silence first", g.Looks == 11 && g.Time - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) > TimeSpan.FromSeconds(10));
            int sent = g.Sent.Count;
            check("G435: at most once in 15 minutes", g.Scan(14) == "Logitech G435 65" && g.Sent.Count == sent && g.Scan(1.1) == "Logitech G435 65" && g.Sent.Count == sent * 2);
            g.LoudFrom = 0;
            check("G435: with sound the last level stays for 30 minutes, then nothing", g.Scan(29) == "Logitech G435 65" && g.Scan(2) == "" && g.Sent.Count == sent * 2);
            var again = New(); again.Scan(); again.Start(); again.Scan(5); bool waits = again.Way == Whole; again.Scan(11);
            check("G435: the 15 minutes hold over a restart too", waits && again.Way == Whole + " " + Whole);

            check("G435: a failure at any step still leads back", Enumerable.Range(0, 7).All(n => new[] { true, false }.All(breaks =>
            {
                var f = New(x => { if (breaks) x.Breaks = n; else x.Refuses = n; });
                f.Scan();
                return f.Sent.Contains("local") && f.Sent.Last() == "leave" && f.Sent.IndexOf("local") < f.Sent.LastIndexOf("leave") && f.Mark == "done" && !f.Sent.Contains("UNKNOWN");
            })));
            check("G435: the way back is tried again, and a receiver that never takes it is left alone", Stuck());
            bool Stuck()
            {
                var f = New(x => x.Always = "leave");
                f.Scan();
                bool tried = f.Way == Whole + " leave leave" && f.Mark == "open" && f.Told.Count == 1;
                f.Scan(20); f.Scan(20);
                return tried && f.Way == Whole + " leave leave";
            }
            check("G435: without the remote mode there is no question, and the false level is not shown", New(x => x.Always = "remote") is var no && no.Scan() == "" && no.Way == "enter remote local leave" && G435Receiver.Volts(new byte[] { 6, 0x80, 0, 102, 0, 0 }) == null);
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
            var other = New(x => x.Product = G435Receiver.OtherReceiver); other.Scan(); other.Scan(20);
            check("G435: the receiver 0ADF is only named in the log, once", other.Opened == 0 && other.Told.Count == 1 && other.Told[0].Contains("0ADF"));
            check("G435: another page is not asked, a locked one is passed over", New(x => x.Page = 0xFF00) is var page && page.Scan() == "" && page.Opened == 0 && New(x => x.Locked = true) is var locked && locked.Scan() == "" && locked.Sent.Count == 0 && locked.Told.Count == 0 && locked.Mark == "");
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
                return halt.Wait(5000) && !early && f.Way == Whole && f.Sent.Count(s => s == "read") <= 2 && f.Mark == "done";
            }

            check("G435: from millivolts to percent", new[] { (4300, 100), (4200, 100), (4100, 90), (4000, 80), (3900, 65), (3800, 50), (3750, 40), (3700, 30), (3650, 20), (3600, 10), (3500, 5), (3300, 0), (3100, 0), (3850, 58), (4150, 95) }.All(p => G435Receiver.Percent(p.Item1) == p.Item2));
            foreach (var f in made) try { Directory.Delete(Path.GetDirectoryName(f.File), true); } catch (IOException) { }
        }
    }
}
