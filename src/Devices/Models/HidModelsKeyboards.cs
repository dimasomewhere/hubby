using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>
    /// Wireless keyboards. A question can count as use and keep a keyboard awake, so after an answer they are left alone for minutes, those
    /// that are known for it for longer than they need to fall asleep. See docs/hid-charge.md.
    /// </summary>
    internal sealed partial class HidBattery
    {
        const ushort Apple = 0x05AC, Evis = 0x320F;

        static IEnumerable<HidModel> KeyboardModels()
        {
            TimeSpan rest = TimeSpan.FromMinutes(5), longer = TimeSpan.FromMinutes(35);
            IEnumerable<HidModel> Boards(ushort vendor, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Row(vendor, DeviceKind.Keyboard, name, air, wire, talk).Select(m => m with { Rest = rest });
            IEnumerable<HidModel> Chip(ushort vendor, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Boards(vendor, name, air, wire, talk).Select(m => m with { Common = true });
            IEnumerable<HidModel> Titled(ushort vendor, string name, params int[] pids) => Chip(vendor, name, pids, None, SonixOrBy).Select(m => m with { ByTitle = true, Group = $"{vendor:X4}:{m.Product:X4}" });
            IEnumerable<HidModel> Sleepy(IEnumerable<HidModel> all) => all.Select(m => m.Cable ? m : m with { Rest = longer });
            return new[]
            {
                Chip(0x046A, "CHERRY MX 3.0S Wireless", Ids(0x00EA), Ids(0x00E3), t => Evision(t, CherryWay)),
                Chip(0x046A, "CHERRY PIXIU 75", Ids(0x01E4), None, t => Evision(t, CherryWay)),
                Chip(0x046A, "CHERRY MX 2.0S Wireless", Ids(0x01AC), None, t => Evision(t, CherryTwo)),
                Chip(0x046A, "CHERRY MX 2.0S WL Pro", Ids(0x01E0), Ids(0x01DE), t => Evision(t, CherryTwo)),
                Sleepy(Chip(Evis, "Evision", Ids(0x5088), Ids(0x5055), Evision5088)),
                Sleepy(Chip(Atk, "ATK Z87", Ids(0x1012), None, t => t.Ports.Any(p => p.Title?.Trim().Equals("ATK Z87 Dongle", StringComparison.OrdinalIgnoreCase) == true) ? Evision(t, AtkWay) : null)),
                Sleepy(Chip(Evis, "AJAZZ AK992", Ids(0x50C3), None, t => t.Ports.Any(p => EvisionPort(p, 64) && p.Interface == 1 && p.Feature == 0) ? Evision(t, AtkWay) : null)),
                Row(Evis, DeviceKind.Mouse, "AULA X9 Ultra / V9 Max+", Ids(0x22A0), None, Aula8K).Select(m => m with { Common = true }),
                Chip(0x1A2C, "Semico", Ids(0x8FFF), None, t => Semico(t, Loc.S("Клавиатура", "Keyboard"))),
                Chip(0x1A2C, "Attack Shark X98", None, Ids(0xA034), t => Semico(t, null)),
                Chip(0x1A2C, "AJAZZ AK820 Max Plus", None, Ids(0xA036), t => Semico(t, null)),
                Chip(0x36B0, "URX Core75", Ids(0x3002), None, Core75),
                Sleepy(Chip(MchoseNew, "MCHOSE K87 V3", Ids(0x1015), None, t => MchoseInfo(t, p => p.Page == 0xFF80 && p.Usage == 1 && p.In == 64 && p.Out == 64, 0x2023))),
                Chip(0x413C, "Alienware Pro Wireless Gaming Keyboard", Ids(0x211D), None, Alienware),
                Boards(SteelSeries, "SteelSeries Apex Pro TKL Wireless Gen 3", Ids(0x1644), Ids(0x1646), ApexPro),
                Titled(0x0C45, "", 0xFEFE, 0xFDFD, 0xFEFC),
                Titled(Apple, "", 0x024F),
                Titled(CompX, "", 0xFA09, 0xFB40),
                Titled(0x41E4, "MCHOSE", 0x2001),
                Titled(0x258A, "VGN V98 Pro V3", 0x024F, 0x027F),
                Titled(0x258A, "VGN V87 V2", 0x027B),
                Titled(0x258A, "", 0x01BB),
                Titled(0x391D, "VGN N75 V2", 0x2A01),
                Titled(0x391D, "VGN V108", 0x2A02),
            }.SelectMany(m => m);
        }

        // ---- Evision ----

        /// <summary>How the program of a brand asks. Tag: what it puts in front, the sum (0), nothing (1) or a counter (2). Echo: the answer has it again.</summary>
        sealed record EvisionWay(int Tag, byte[] With, bool Echo, int Wait, int Tries);
        static EvisionWay CherryWay => new EvisionWay(0, new byte[] { 3, 0, 0, 0x55 }, false, 400, 2);
        static EvisionWay CherryTwo => new EvisionWay(0, new byte[] { 6 }, true, 1500, 1);
        static EvisionWay AtkWay => new EvisionWay(2, Array.Empty<byte>(), true, 1000, 1);
        static EvisionWay VgnWay => new EvisionWay(1, new byte[] { 6 }, true, 2500, 1);

        static bool EvisionPort(IHidPort p, int least) => p.Page == 0xFF1C && p.Usage == 0x92 && p.In >= least && p.Out >= least;

        static HidCharge Evision(HidTalk t, EvisionWay way)
        {
            for (int i = 0; i < way.Tries; i++)
            {
                int tag = 0;
                if (way.Tag == 0) tag = 0x1A + way.With.Sum(b => b);
                if (way.Tag == 2) t.Memory["tag"] = tag = (t.Memory.TryGetValue("tag", out var last) ? (int)last : 0) % 0xFFFF + 1;
                var ask = new byte[] { 4, (byte)tag, (byte)(tag >> 8), 0x1A }.Concat(way.With).ToArray();
                bool Mine(byte[] d) => d.Length > 9 && d[0] == 4 && (!way.Echo ? d[3] == 0x1A
                    : Low(d, 1) == tag && (d[3] == 0xFF || d[3] == 0x1A && (way.With.Length == 0 || d[4] == way.With[0]) && d[5] == 0 && d[6] == 0));
                if (t.Say(p => EvisionPort(p, 32), ask, Mine, way.Wait) is not byte[] a) continue;
                if (a[3] == 0xFF) return t.Gone();
                return a[8] == 0 || way.Echo && a[9] > 2 ? null : HidCharge.Of(a[8], a[9] != 0);
            }
            return null;
        }

        /// <summary>Many keyboards have these numbers and not all of them answer: only those with a name that the programs of ATK and VGN know.</summary>
        static HidCharge Evision5088(HidTalk t)
        {
            string title = (t.Port(p => EvisionPort(p, 32))?.Title ?? "").Trim();
            if (title.EndsWith(" 2.4G Dongle", StringComparison.OrdinalIgnoreCase)) title = title[..^12];
            string name = title.ToUpperInvariant() switch
            {
                "ATK V75X" => "ATK V75X", "VGN S99" => "VGN S99", "VGN V98PRO V2" => "VGN V98 Pro V2", "VGN V98 PRO" or "VGN V98PRO" => "VGN V98 Pro", "VGN N75 PRO" => "VGN N75 Pro",
                "VGN VXE75 V2" => "VGN VXE75 V2", "VGN VXE75" => "VGN VXE75", "VXE V87" or "VXE V87 RGB" => "VXE V87", "WIRELESS GAMING KEYBOARD" => Loc.S("Клавиатура", "Keyboard"), _ => null,
            };
            return name != null && Evision(t, name[0] == 'V' ? VgnWay : AtkWay) is HidCharge c ? c with { Name = name } : null;
        }

        /// <summary>A question wakes this mouse, and its receiver answers from memory. So it is asked only after it has said by itself that the mouse is in use.</summary>
        static HidCharge Aula8K(HidTalk t) => Aula8K(t, title => title.Equals("AULA-8K Dongle", StringComparison.OrdinalIgnoreCase));
        static HidCharge Aula8K(HidTalk t, Func<string, bool> ours)
        {
            var port = t.Port(p => p.Interface == 1 && EvisionPort(p, 64) && ours(p.Title?.Trim() ?? ""));
            if (port == null || t.Listen(port, 800, a => a.Length > 8 && a[0] == 4 && a[1] == 0xAA && a[2] == 0 && a[3] == 0xAA) is not byte[] link || link[8] != 0xFF) return null;
            return t.Say(p => p == port, new byte[] { 4, 0, 0, 0x1A }, d => d.Length > 9 && Begins(d, 4, 0, 0, 0x1A, 0, 0, 0, 0)) is byte[] r && r[8] > 0 && r[9] <= 2 ? HidCharge.Of(r[8], r[9] == 1) : null;
        }

        // ---- one protocol each ----

        /// <summary>Only this frame: its neighbours change the lights and the sleep, and one forgets the settings.</summary>
        static HidCharge Semico(HidTalk t, string name)
        {
            if (t.Say(p => p.Interface == 0 && p.Page == 0xFF02 && p.Usage == 2 && p.In == 65 && p.Out == 65, new byte[] { 0, 0xAA, 0x55, 0xCC, 0x33, 0x0E }, d => d.Length > 6 && Begins(d, 0xAA, 0x55, 0xCC, 0x33, 0x0E), 600) is not byte[] a) return null;
            return a[6] is 0 or > 3 || a[5] == 0 ? t.Gone() : HidCharge.Of(a[5], false) is HidCharge c ? c with { Name = name } : null;
        }

        static HidCharge Core75(HidTalk t)
        {
            for (int i = 0; i < 2; i++)
                if (t.Say(p => p.Interface == 1 && Via(p) && p.Title?.Trim().StartsWith("urx core75", StringComparison.OrdinalIgnoreCase) == true, new byte[] { 0, 8, 0, 7 }, d => d.Length > 3 && Begins(d, 8, 0, 7), 600) is byte[] a) return Awake(a[3], false);
            return null;
        }

        static HidCharge Alienware(HidTalk t)
        {
            var port = t.Port(At(0xFF00, 1));
            // opened before the question: the answer comes as an input report
            if (t.Link(port) is not IHidLink ear || t.Link(port, true)?.SetFeature(Padded(Math.Max(3, port.Feature), 0, 0x0E, 0xA1)) != true) return null;
            return t.Hear(ear, 1500, a => HidTalk.Bare(a) is var d && d.Length > 3 && Begins(d, 0x0E, 0xA1) ? d : null) is byte[] r ? Awake(r[2], r[3] == 4) : null;
        }

        static HidCharge ApexPro(HidTalk t)
        {
            byte cmd = t.Product == 0x1646 ? (byte)0x92 : (byte)0xD2;
            for (int i = 0; i < 3; i++)   // a busy one lets an answer fall
                if (t.Say(p => p.Page == 0xFFC0, new byte[] { 0, cmd }, d => d.Length > 1 && d[0] == cmd, 300) is byte[] a)
                {
                    int level = (a[1] & 0x7F) * 5 - 5;
                    return level < 0 ? t.Gone() : HidCharge.Of(level, a[1] > 0x7F && level < 100);
                }
            return null;
        }

        // ---- receivers with the numbers of others: SONiX and the 20 bytes of CompX ----

        static HidCharge SonixOrBy(HidTalk t)
        {
            // keyboards with any firmware have the first page too: only the interface and the lengths of these receivers
            var sonix = t.Port(p => p.In == 33 && p.Out == 33 && (t.Product == 0xFEFC ? p.Page == 0xFF80 && p.Usage == 1 : p.Page == 0xFF60 && p.Usage == 0x61) && (p.Vendor == 0x0C45 || p.Vendor == Apple && p.Interface == 3));
            if (sonix != null) return SonixBoard(t, sonix);
            var by = t.Port(p => p.Page == 0xFF02 && p.Usage == 2 && p.In == 20 && p.Out == 20);
            if (by != null) return ByBoard(t, by);
            // IO Aurora Pro, a mouse with the numbers of these keyboards
            return t.Ports[0].Vendor == CompX && t.Product == 0xFB40 && AskFrame(t, Ping.Before, 1, false) is HidCharge c ? c with { Name = "IO Aurora Pro", Kind = DeviceKind.Mouse } : null;
        }

        static HidCharge SonixBoard(HidTalk t, IHidPort port)
        {
            var ask = Padded(33, 0, 0x20, 0x01);
            ask[32] = 0x21;
            int First() => t.Say(p => p == port, ask, d => d.Length > 3 && Begins(d, 0x20, 0x01, 0)) is byte[] a ? a[3] : 0;
            int Second() => t.Say(p => p == port, new byte[] { 0, 0xAA, 0x10, 0x18 }, d => d.Length > 25 && Begins(d, 0x55, 0x10)) is byte[] a ? a[25] : 0;
            // one that has answered is asked in that form alone
            int form = t.Memory.TryGetValue("form", out var knows) ? (int)knows : 0, level = 0;
            if (form != 2 && (level = First()) is > 0 and <= 100) form = 1;
            else if (form != 1 && (level = Second()) is > 0 and <= 100) form = 2;
            if (form != 0) t.Memory["form"] = form;
            return Awake(level, false);
        }

        static HidCharge ByBoard(HidTalk t, IHidPort port)
        {
            byte[] Get(byte command)
            {
                var ask = Padded(20, 0x13, command, 1);
                ask[19] = (byte)ask.Sum(b => b);
                return t.Say(p => p == port, ask, d => d.Length >= 20 && d[0] == 0x13 && (d[1] & 0x7F) == command && d.Skip(4).Take(15).Any(b => b != 0), 2400);
            }
            if (Get(0x4A) is not byte[] a || a[5] == 0 || HidCharge.Of(a[5], a[6] >> 4 == 1) is not HidCharge c) return null;
            // the makers' programs ask which keyboard it is only on these receivers
            if (!t.Memory.TryGetValue("model", out var model) && (t.Product is 0xFA09 or 0x2001 or 0x01BB || t.Ports[0].Vendor == Apple) && Get(0x05) is byte[] m)
                t.Memory["model"] = model = ByModel(m, 5) ?? ByModel(m, 4) ?? "";
            string ByModel(byte[] d, int at) => (t.Product == 0x01BB, d[at], d[at + 1] | d[at + 2] | d[at + 3], d[at + 4] << 8 | d[at + 5]) switch
            {
                (true, 0x0A, 0, 0x12) => "iLovBee B75", (true, _, _, _) => null,
                (_, 3, 0, 0x021C) => "MCHOSE G87", (_, 3, 0, 0x0077) => "MCHOSE K99", (_, 3, 0, 0x01DF) => "MCHOSE K99 V2", (_, 3, 0, 0x0132) => "MCHOSE G98", (_, 3, 0, 0x00D6) => "MCHOSE X75", (_, 0x0A, 0, 0x0003) => "MCHOSE G98 Pro",
                (_, 3, 0, 0x01C6) => "MCHOSE X75 V2", (_, 3, 0, 0x0115) => "MCHOSE G75 Pro", (_, 0x0A, 0, 0x0018) => "MCHOSE G98 V2", (_, 0x0A, 0, 0x002B) => "MCHOSE UT98", (_, 0x0A, 0, 0x0001) => "MCHOSE Z75", (_, 0x0A, 0, 0x0009) => "MCHOSE Z75S",
                (_, 3, 0, 0x01C7) => "MCHOSE KX75", (_, 3, 0, 0x0174) => "MCHOSE GX87", (_, 3, 0, 0x01ED) => "MCHOSE GX87 V2", (_, 3, 0, 0x0135) => "MCHOSE K87", (_, 3, 0, 0x0335) => "MCHOSE G75 V2", (_, 0x0A, 0, 0x0034) => "MCHOSE G87 V2",
                (_, 3, 0, 0x006A) => "Redragon Horus Pro", (_, 3, 0, 0x03DA) => "Redragon Horus Pro V2", _ => null,
            };
            return model is string { Length: > 0 } name ? c with { Name = name } : c;
        }
    }
}
