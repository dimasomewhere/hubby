using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>A Razer receiver that does not exist, by the description of the protocol.</summary>
    sealed class FakeRazer : IHidPort, IHidLink
    {
        public ushort Vendor => 0x1532;
        public ushort Product { get; set; } = 0x00AB;
        public int Interface => 0;
        public ushort Page => 1;
        public ushort Usage => 2;
        public int In => 8;
        public int Out => 0;
        public int Feature { get; set; } = 91;
        public string Title { get; set; } = "Razer Viper Dongle";
        public bool HasStrength => false;
        public int? ReadStrength() => null;

        public byte Id = 0x1F, Level = 128;
        public bool Charging, Asleep, Locked, Wired;
        /// <summary>What happens to an answer before it is heard, with its number since the last question for the level: null leaves it as it is.</summary>
        public Func<int, byte[], byte[]> Spoil = (_, _) => null;
        public readonly List<byte[]> Asked = new List<byte[]>();
        int _heard;

        public IHidLink Open(bool features) => Locked || !features ? null : this;
        public bool MayWrite => false;
        public bool Write(byte[] report) => throw new InvalidOperationException("only feature reports");
        public byte[] Read(TimeSpan wait) => null;
        public byte[] GetInput(byte number) => null;
        public bool SetFeature(byte[] report) { Asked.Add(report); return true; }
        public byte[] GetFeature(byte number)
        {
            var a = (byte[])Asked[^1].Clone();
            bool level = a[8] == 0x80;
            a[1] = (byte)(Wired || a[2] != Id ? 5 : Asleep ? 4 : 2);
            if (a[1] == 2) a[10] = level ? Level : (byte)(Charging ? 1 : 0);
            a[89] = RazerBattery.Sum(a);
            return Spoil(_heard++, a) ?? a;
        }
        public void Dispose() { }
    }

    public sealed partial class OverlayWindow
    {
        static void RazerChecks(Action<string, bool> check)
        {
            var time = new DateTime(2026, 1, 1);
            (RazerBattery Reader, List<IHidPort> Ports) Of(params FakeRazer[] all)
            {
                var ports = all.ToList<IHidPort>();
                return (new RazerBattery(() => ports) { Now = () => time, Pause = _ => { }, Wait = TimeSpan.FromSeconds(20) }, ports);
            }
            string Say(RazerBattery r, double seconds = 0) { time = time.AddSeconds(seconds); return string.Join(", ", r.Read().Select(d => $"{d.Name} {d.Percent}{(d.Charging ? "+" : "")}")); }

            var mouse = new FakeRazer { Charging = true };
            var (reader, ports) = Of(mouse);
            bool right = Say(reader) == "Razer Viper 50+" && reader.Read()[0].At == time && mouse.Asked.Count == 2;
            check("charge, Razer mice: the level and the charger", right && mouse.Asked.All(a => a.Length == 91 && a[2] == 0x1F && a[6] == 2 && a[7] == 7 && a[89] == RazerBattery.Sum(a)));
            for (int i = 0; i < 19; i++) Say(reader, 3);
            check("charge, Razer mice: an open card asks once a minute, not every three seconds", mouse.Asked.Count == 2 && Say(reader, 4) == "Razer Viper 50+" && mouse.Asked.Count == 4);
            mouse.Asleep = true;
            check("charge, Razer mice: one that sleeps keeps its level for five minutes, then it goes", Say(reader, 61) == "Razer Viper 50+" && Say(reader, 230) == "Razer Viper 50+" && Say(reader, 61) == "");
            mouse.Asleep = false; mouse.Level = 51;
            check("charge, Razer mice: it is back within a minute after it wakes up", Say(reader, 61) == "Razer Viper 20+");
            ports.Clear();
            check("charge, Razer mice: pulled out, it goes at once, and connected anew it is asked at once", Say(reader, 1) == "" && Add() == "Razer Viper 20+");
            string Add() { ports.Add(mouse); return Say(reader, 1); }

            check("charge, Razer mice: every known number of a question is tried, 08 too, and the right one is remembered", new byte[] { 0x1F, 0x3F, 0xFF, 0x08, 0x9F }.All(id =>
            {
                var m = new FakeRazer { Id = id }; var r = Of(m).Reader;
                bool first = Say(r) == "Razer Viper 50"; int n = m.Asked.Count;
                return first && Say(r, 61) == "Razer Viper 50" && m.Asked.Count == n + 2 && m.Asked[^1][2] == id;
            }));
            byte[] With(byte[] a, int at, byte value, bool sum = true) { a[at] = value; if (sum) a[89] = RazerBattery.Sum(a); return a; }
            string Once(Func<int, byte[], byte[]> spoil) => Say(Of(new FakeRazer { Spoil = spoil }).Reader);
            check("charge, Razer mice: busy, not begun yet, away for a moment: it is heard or asked again", new byte[] { 0, 1, 4 }.All(s => Once((n, a) => n < 5 ? With(a, 1, s) : null) == "Razer Viper 50"));
            var busy = new FakeRazer { Spoil = (n, a) => n < 5 ? With(a, 1, 1) : null }; Say(Of(busy).Reader);
            check("charge, Razer mice: while it is busy it is not asked again", busy.Asked.Count == 2);
            check("charge, Razer mice: an answer to another question or with a wrong sum is not taken, the right one after it is", new[] { 2, 3, 4, 5, 6, 7, 8 }.All(at => Once((n, a) => n < 3 ? With(With(a, 10, 255), at, 0x55) : null) == "Razer Viper 50" && Once((n, a) => With(a, at, 0x55)) == "")
                && Once((n, a) => n < 3 ? With(a, 10, 255, false) : null) == "Razer Viper 50" && Once((n, a) => With(a, 10, 255, false)) == "" && Once((n, a) => new byte[20]) == "");
            var wired = new FakeRazer { Wired = true };
            var other = new FakeRazer { Feature = 64 };
            check("charge, Razer mice: one without a battery is not listed, a locked one neither, a shorter report is not asked", Say(Of(wired).Reader) == "" && wired.Asked.Count == 5 && Say(Of(new FakeRazer { Locked = true }).Reader) == "" && Say(Of(other).Reader) == "" && other.Asked.Count == 0);

            var air = new FakeRazer(); var cable = new FakeRazer { Product = 0x00AA, Title = "Razer Viper", Level = 255, Charging = true };
            var (both, two) = Of(air);
            Say(both); air.Asleep = true; two.Add(cable);
            check("charge, Razer mice: on its cable the mouse is one row, with what the cable says", Say(both, 61) == "Razer Viper 100+");
        }

        /// <summary>A device that Windows did not let us look at the first time.</summary>
        static void LookChecks(Action<string, bool> check)
        {
            var time = TimeSpan.Zero; int looks = 0; string there = null;
            var it = new Patient<string>(() => { looks++; return there; }, () => time);
            bool none = it.Value == null && it.Value == null && looks == 1;
            time += TimeSpan.FromSeconds(2.1); none &= it.Value == null && looks == 2;
            for (int i = 0; i < 100; i++) { time += TimeSpan.FromSeconds(6); _ = it.Value; }
            check("a device that could not be looked at is looked at again: soon, then once a minute at most", none && looks is > 9 and <= 13);
            there = "found"; time += TimeSpan.FromSeconds(61); int before = looks;
            check("a device that was looked at is not looked at again", it.Value == "found" && it.Value == "found" && looks == before + 1);
            // the whole way: a port without its description is no reason to give up the device
            var h = new FakeHid(); var p = h.Add(0x373B, 0x1017, FakeHid.Vxe(80)); int full = p.In;
            (p.In, p.Out) = (0, 0); p.Refuses = true; string first = h.Read();
            (p.In, p.Out) = (full, full); p.Refuses = false;
            check("a device whose description comes later shows its charge within a minute", first == "" && h.After(61).EndsWith(" 80"));
        }
    }
}
