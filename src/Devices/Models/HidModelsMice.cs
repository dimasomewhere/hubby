using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>Mice of smaller brands. Most have commands that nobody else uses. Receivers of a platform that many brands buy are shown under what they call themselves. See docs/hid-charge.md.</summary>
    internal sealed partial class HidBattery
    {
        const ushort PixArt = 0x093A, Nordic = 0x1915, Telink = 0x248A, Keychron = 0x3434, MchoseNew = 0x3837, MchoseOld = 0x5253, Rapoo = 0x24AE, Xenta = 0x1D57, Ajazz = 0x363C;

        /// <summary>A level of 0 without a charger is a mouse that is off: its receiver answers for it.</summary>
        static HidCharge Awake(int level, bool charging) => level == 0 && !charging ? null : HidCharge.Of(level, charging);
        /// <summary>The top bit is the charger, the rest the level.</summary>
        static HidCharge PowerByte(byte b) => Awake(b & 0x7F, b > 0x7F);
        static int Low(byte[] a, int at) => a[at] | a[at + 1] << 8;
        static bool Begins(byte[] a, params byte[] with) => a.Length > with.Length && a.AsSpan(0, with.Length).SequenceEqual(with);
        static byte[] Padded(int length, params byte[] with) { Array.Resize(ref with, length); return with; }

        static IEnumerable<HidModel> MiceModels()
        {
            IEnumerable<HidModel> Mice(ushort vendor, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Row(vendor, DeviceKind.Mouse, name, air, wire, talk);
            // numbers of a maker of chips, or of a maker of many other things
            IEnumerable<HidModel> Chip(ushort vendor, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Mice(vendor, name, air, wire, talk).Select(m => m with { Common = true });
            // one receiver for several mice
            IEnumerable<HidModel> Titled(ushort vendor, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Mice(vendor, name, air, wire, talk).Select(m => m with { ByTitle = true, Group = $"{vendor:X4}:{m.Product:X4}" });
            IEnumerable<HidModel> Sharing(IEnumerable<HidModel> all) => all.Select(m => m with { Common = true });
            return new[]
            {
                Mice(0x3057, "VAXEE", Ids(0x0005, 0x1001, 0x1002, 0x2001, 0x2002), None, Vaxee),
                Vaxees.SelectMany(v => Mice(0x3057, v.Name, None, Ids(v.Pid), Vaxee)),
                Chip(Nordic, "Ninjutso Sora V2", Ids(0xAE1C), Ids(0xAE11), t => Status15(t, false)),
                Chip(Nordic, "Sprime PM1", Ids(0xAC1C), Ids(0xAC11, 0xAC12, 0xAC13), t => Status15(t, true)),
                Chip(PixArt, "Ninjutso Ten / Ten Air", Ids(0xEB01), Ids(0xE020), NinjutsoTen),
                Mice(0x3367, "Endgame Gear OP1w / XM2w 4k", Ids(0x1970), Ids(0x1972, 0x1984, 0x1968, 0x1982), Endgame),
                Chip(0x2516, "Cooler Master MM712 / MM731", Ids(0x01B7), Ids(0x0169, 0x0167), CoolerMaster),
                Chip(0x04A5, "ZOWIE EC-CW", Ids(0x8006), Ids(0x8005), Zowie),
                Mice(0x1E7D, "ROCCAT Kone Pro Air", Ids(0x2C8E), None, t => t.Say(At(0xFF00, 1, 2), new byte[] { 0, 0x90, 0x0A }, d => d.Length > 10 && Begins(d, 0x90, 0x0A)) is not byte[] a ? null
                    : a[2] != 4 || a[5] != a[10] || a[5] == 0 ? t.Gone() : HidCharge.Of(a[5], false)),   // two descriptions find the level in two places: it counts when they agree
                Mice(0x361D, "Finalmouse UltralightX", Ids(0x0100), None, Finalmouse),

                Mice(Keychron, "Keychron 4K", Ids(0xD038), None, Keychron4K),
                Keychrons.Where(k => k.Wire).SelectMany(k => Mice(Keychron, "Keychron " + k.Name, None, Ids(k.Pid), Keychron8K)),
                Mice(Keychron, "Keychron Nape Pro", None, Ids(0x0440), Nape),
                Ids(0xD026, 0xD028, 0xD029, 0xD030, 0xD031).Select(p => new HidModel(Keychron, (ushort)p, "Keychron", $"{Keychron:X4}:{p:X4}", DeviceKind.Mouse, false, -1, 0, 0, null, null) { Talk = KeychronLink }),
                Chip(Telink, "Machenike L7", Ids(0xFF4C), Ids(0xFF4E), MachenikeL7),
                Chip(Telink, "Darmoshark M3", Ids(0xFF30), Ids(0xFF12), t => Darmoshark(t, 0xFF12)),
                Chip(Telink, "Darmoshark M3S", Ids(0xFF31), None, t => Darmoshark(t, 0xFF18)),
                Chip(Nordic, "Darmoshark M3S Pro", Ids(0x0723), None, t => t.Say(p => p.Page == 0xFF0A && p.Usage == 1 && p.Interface == 3 && p.In == 65, NordicFrame(0x41, 1),
                    d => d.Length >= 64 && d[0] == 0x41 && d[2] == 0x8C && d[3] == 1 && (byte)d.Take(64).Sum(b => b) == 0xA1) is byte[] a ? Awake(a[6], false) : null),
                Mice(0x3710, "Pulsar", Ids(0x5402, 0x5403), None, PulsarSonix),
                Mice(0x3710, "Pulsar X2 V3", None, Ids(0x3402), PulsarSonix),
                Mice(0x3710, "Pulsar X2 V3 eS", None, Ids(0x3406), PulsarSonix),
                Titled(MchoseOld, "MCHOSE", Ids(0x1020), Ids(0x0031), MchoseTurned),
                Titled(MchoseNew, "MCHOSE", Ids(0x100B, 0x100C, 0x1001), Ids(0x4015, 0x4018, 0x4019, 0x4021, 0x4023), MchoseTurned),
                Titled(MchoseNew, "MCHOSE", Ids(0x1014, 0x1018, 0x1016, 0x102C, 0x102D), Ids(0x4026, 0x4027, 0x4028, 0x4029, 0x402A, 0x4030, 0x4031, 0x4032, 0x4033, 0x4034, 0x4035, 0x4036, 0x4037, 0x4038), t => MchoseInfo(t, At(0xFF01, 1), null)),
                Mice(MchoseNew, "MCHOSE G3 V2", Ids(0x4245), Ids(0x418C), t => Mouse2255(t, 2, 1)),
                Sharing(Titled(0xA8A5, "", Ids(0x2255), None, t => Mouse2255(t, 0, 1))),
                Sharing(Titled(0xA8A4, "", None, Ids(0x2255), t => Mouse2255(t, 0, 1))),
                Mice(Atk, "ATK / VXE NearLink", Ids(0x1216), None, t => BitMouse(t, false)),
                Mice(Atk, "ATK ZERO", Ids(0x1155, 0x124F), Ids(0x1154), t => BitMouse(t, true)),
                Chip(0x0DB0, "MSI VERSA 300 ELITE WIRELESS", Ids(0x9E22), None, t => Msi(t, At(0xFF0D, 0xB0, 1))),
                Chip(0x0DB0, "MSI CLUTCH GM31 LIGHTWEIGHT WIRELESS", Ids(0x0D3C), Ids(0x0D3B), t => Msi(t, At(0xFF00, 1, 1))),
                Chip(0x249A, "AJAZZ AJ179", Ids(0x5C2F), None, Aj179),
                Chip(Telink, "AJAZZ AJ179", None, Ids(0x5C2E, 0x5D2E, 0x5E2E), Aj179),
                Chip(0x089D, "AULA SC580", Ids(0x062F), None, Sc580),
                Chip(0x088D, "AULA SC580", None, Ids(0x062E), Sc580),
                Chip(Telink, "Delux M800 Pro", Ids(0x5B2F), Ids(0x5B2E), DeluxM800),
                Chip(Telink, "Niceboy MW400", Ids(0xFA02), None, Niceboy),
                Sharing(Titled(0x258A, "", Ids(0x002F), None, Sinowealth)),
                Mice(Dareu, "Dareu A980 Pro", Ids(0x1131), Ids(0x1148), Togran),
                Chip(0x2E3C, "Royal Kludge MG6 Pro", Ids(0x00A6, 0x00E6), Ids(0x00A5, 0x00E5), Mg6),
                Mice(0x38EE, "Akko V9 Dash Pro", Ids(0x000C), None, t => Evision(t, CherryWay)),
                Mice(0x38EE, "Akko Dash V9 Ultra", Ids(0x000F), None, t => Evision(t, CherryWay)),
                AjazzHub.SelectMany(m => Mice(Ajazz, m.Name, m.Air, Ids(m.Wire), AjazzOwn)),
                Rongyuan.SelectMany(r => r.Pids.Select(p => new HidModel((ushort)r.Vendor, (ushort)p, "", $"{r.Vendor:X4}:{p:X4}", DeviceKind.Mouse, false, -1, 0, 0, null, null) { ByTitle = true, Common = r.Vendor is 0x0DB0 or 0x145F or 0x14A5, Many = RongyuanReceiver })),

                // these tell by themselves and are only listened to
                Rapoos.SelectMany(r => Mice(Rapoo, "Rapoo " + r.Name, Ids(r.Pid), Ids(r.Pid + (r.Pid >= 0x1B00 ? 0x3000 : 0x3200)), t => RapooTells(t, true))),
                new[] { ("VT9 Pro", 0x1205, 0x4405), ("VT3 Pro", 0x1215, 0x4415), ("VT1 Pro Max", 0x1233, 0x4433) }.SelectMany(r => Mice(Rapoo, "Rapoo " + r.Item1, Ids(r.Item2), Ids(r.Item3), t => RapooTells(t, false))),
                Mice(Rapoo, "Rapoo VT3 Pro Max", Ids(0x1244), None, t => RapooTells(t, false)),
                Titled(Xenta, "", Ids(0xFA60, 0xFA65), None, XentaTells),
                Sharing(Titled(PixArt, "Incott", Ids(0x522C), Ids(0x622C), IncottTells)),
            }.SelectMany(m => m);
        }

        static (string Name, int Pid)[] Vaxees => new[]
        {
            ("VAXEE XE Wireless", 0x1003), ("ZYGEN NP-01S Wireless", 0x1004), ("VAXEE AX Wireless", 0x1005), ("ZYGEN NP-01 Wireless", 0x1006), ("VAXEE XE-S Wireless", 0x1007), ("VAXEE XE-S-L Wireless", 0x1008),
            ("VAXEE x NINJUTSO Sora Wireless", 0x1009), ("VAXEE E1 Wireless", 0x1010), ("ZYGEN NP-01S V2 Wireless", 0x1011), ("VAXEE XE V2 Wireless", 0x1012), ("ZYGEN NP-01S Ergo Wireless", 0x1013),
            ("ZYGEN NP-01S V3 Wireless", 0x1014), ("ZYGEN NP-01 Ergo Wireless", 0x1015),
        };

        static HidCharge Vaxee(HidTalk t)
        {
            // the report keeps what was put there last: an answer to another question is an old one
            int Get(byte what) => t.Feat(t.Port(At(0xFF05, 1)), Padded(64, 0x0E, 0xA5, what, 1, 1), 100, 1, a => a.Length > 5 && a[0] == 0x0E && a[1] == 0xA5 && a[2] == what && a[4] == 1) is byte[] r ? r[5] : -1;
            for (int i = 0; i < 2; i++)
            {
                if (i > 0) t.Pause(300);
                int steps = Get(0x0B), power = Get(0x10);
                if (steps is >= 0 and <= 20 && power >= 0) return HidCharge.Of(steps * 5, power != 0);
            }
            return null;
        }

        static HidCharge Status15(HidTalk t, bool tellsFull)
        {
            bool cable = t.Product is 0xAE11 or 0xAC11 or 0xAC12 or 0xAC13;
            for (int i = 0; i < 4; i++)
            {
                if (i > 0) t.Pause(90);   // a mouse that has just woken up is reported as missing once or twice
                if (t.Feat(t.Port(p => p.Page == 0xFFA0 && p.Usage == 1 && p.Feature >= 32), Padded(32, 5, 0x15, 0, 0, 1), 15, 1, a => a.Length > 12 && a[0] == 5 && a[1] == 0x15 && a[9] <= 100) is not byte[] r) continue;
                if (!cable && r[12] == 0) { t.Away = true; continue; }
                return tellsFull && r[11] != 0 ? HidCharge.Of(100, false) : r[9] == 0 ? t.Gone() : HidCharge.Of(r[9], r[10] != 0);
            }
            return null;
        }

        static HidCharge NinjutsoTen(HidTalk t)
        {
            int Get(byte what) => t.Feat(t.Port(p => p.Page == 0xFF01 && p.Usage == 1 && p.Feature == 16), Padded(16, 6, what, 0, 0, 1), 30, 3, a => a.Length > 8 && a[0] == 6 && a[1] == what) is byte[] r ? r[8] : -1;
            int there = Get(0x13);
            if (there != 1) return there < 0 ? null : t.Gone();
            int level = Get(0x12);
            return level > 0 ? HidCharge.Of(level, Get(0x11) > 0) : null;
        }

        static HidCharge Endgame(HidTalk t)
        {
            bool cable = t.Product != 0x1970;
            byte[] Get(byte what, byte whom = 0) => t.Feat(t.Port(At(0xFF01, 2)), Padded(64, 0xA1, what, whom), 200, 6, a => a.Length > 20 && a[0] == 0xA1 && a[1] != 3);   // 3: busy
            // the answer does not say what it is about, and an old one can come: it is about the mouse when it has the number of its maker
            int Who() => Get(0x0E) is byte[] a && a[1] == 1 && a[16] == 0x67 && a[17] == 0x33 ? Low(a, 18) : 0;
            int pid = Who();
            // after a mouse that slept the receiver is silent until it was asked whether it is there itself
            if (pid == 0 && !cable && Get(0x0F, 0x0F) is byte[] up && up[1] == 1) pid = Who();
            if (pid == 0) return t.Gone();
            if (Get(0xB4) is not byte[] r || r[1] != 1 || r[16] > 100) return null;
            if (cable && r[16] < 100) return t.Gone();   // on the cable it follows the charger, not the battery
            string name = pid switch { 0x1972 => "OP1w 4k", 0x1984 => "OP1w 4k v2", 0x1968 => "XM2w 4k", 0x1982 => "XM2w 4k v2", _ => null };
            return HidCharge.Of(r[16], false) with { Name = name == null ? null : "Endgame Gear " + name };
        }

        static HidCharge CoolerMaster(HidTalk t)
        {
            if (t.Say(At(0xFF0A, 1, 3), new byte[] { 0, 0x46, 0x81, 0 }, d => d.Length > 12 && Begins(d, 0x47, 0x81), 600) is not byte[] a) return null;
            string name = (t.Product, a[2]) switch { (0x0169, _) or (_, 0x50) => "MM712", (0x0167, _) or (_, 0x70) => "MM731", _ => null };
            return a[10] == 0 ? t.Gone() : HidCharge.Of(a[10], a[11] != 0) is HidCharge c ? c with { Name = name == null ? null : "Cooler Master " + name } : null;
        }

        static HidCharge Zowie(HidTalk t)
        {
            // A5 03 and nothing else: its neighbours restart the receiver and forget the mouse
            if (t.Say(p => (p.Page >= 0xFF00 || p.Page == 0xFF) && p.Out == 65, new byte[] { 0, 0xA5, 0x03 }, d => d.Length > 3 && d[3] == 0xEC && Low(d, 0) is 0 or >= 3000 and <= 4500, 1000) is not byte[] a) return null;
            return Low(a, 0) == 0 || a[2] == 0 ? t.Gone() : HidCharge.Of(a[2], false);
        }

        static HidCharge Finalmouse(HidTalk t)
        {
            byte[] Get(byte what, int least) => t.Say(At(0xFF00, 1), Padded(64, 4, 2, (byte)(0x80 | what), 0), d => d.Length >= 4 + least && d[0] == 5 && (d[2] & 0x7F) == what && d[3] >= least, 350) is byte[] a ? a[4..] : null;
            if (Get(36, 1) is not byte[] link) return null;
            if (link[0] == 0) return t.Gone();
            bool charging = Get(37, 1) is byte[] c && c[0] == 1;
            if (Get(38, 3) is byte[] own && own[0] <= 100) return HidCharge.Of(own[0], charging);
            if (charging) return t.Gone();
            return Get(5, 2) is byte[] v ? Volts(Low(v, 0), false, (4380, 100), (4170, 75), (3880, 50), (3740, 25), (3660, 10), (3620, 5), (3000, 0)) : null;
        }

        // ---- Keychron and the receivers of the same platforms ----

        /// <summary>The mice as a receiver tells their numbers. Wire: the same number answers on the cable.</summary>
        static (string Name, int Pid, bool Wire)[] Keychrons => new[]
        {
            ("M3", 0xD032, false), ("M3", 0xD033, false), ("M1", 0xD035, false), ("M3 Mini", 0xD036, false), ("M3 Mini", 0xD03E, false), ("M2", 0xD03B, false), ("M2 Mini", 0xD03D, false), ("M6", 0xD03F, false), ("M7", 0xD044, false),
            ("M5 8K", 0xD048, true), ("M6 8K", 0xD049, true), ("M3 8K", 0xD050, true), ("M3 Mini 8K", 0xD051, true), ("M2 8K", 0xD052, true), ("M4 8K", 0xD053, true), ("M1 8K", 0xD054, true), ("M2 Mini 8K", 0xD055, true),
            ("M7 8K", 0xD056, true), ("M6", 0xD060, true),
        };

        /// <summary>64 bytes that add up to A1.</summary>
        static byte[] NordicFrame(byte command, byte what)
        {
            var a = new byte[65];
            (a[1], a[3], a[4]) = (command, 0x81, what);
            a[64] = (byte)(0xA1 - a.Sum(b => b));
            return a;
        }

        static HidCharge Keychron4K(HidTalk t)
        {
            byte[] Get(byte command, byte what) => t.Say(At(0xFF0A, 1), NordicFrame(command, what), d => d.Length > 12 && d[0] == command && d[3] == what, 600);
            if (Get(0x01, 0x01) is not byte[] own || Low(own, 6) is Keychron or 0x362D) return null;   // another protocol, which has the level elsewhere
            if (Get(0x41, 0x01) is not byte[] a || Awake(a[6], a[5] is 1 or 3) is not HidCharge c) return t.Gone();
            string name = Get(0x40, 0x00) is byte[] m ? Low(m, 4) switch { 0x0620 or 0x0622 => "M3 Mini 4K", 0x0621 => "M4 4K", 0x0623 => "M2 4K", 0x0624 => "M6 4K", 0x07A0 => "M3 4K", _ => null } : null;
            return c with { Name = name == null ? null : "Keychron " + name };
        }

        static HidCharge Keychron8K(HidTalk t) => t.Say(p => p.Page == 0xFFC1 && p.Usage == 1 && p.Out >= 21, new byte[] { 0xB3, 0x06 }, d => d.Length > 20 && Begins(d, 0xB4, 0x06), 600) is byte[] a ? PowerByte(a[20]) : null;

        static bool Via(IHidPort p) => p.Page == 0xFF60 && p.Usage == 0x61 && p.In == 33 && p.Out == 33;
        static HidCharge Nape(HidTalk t) => t.Say(Via, new byte[] { 0, 0xA7, 0x31 }, d => d.Length > 3 && Begins(d, 0xA7, 0x31), 600) is byte[] a ? Awake(a[2], a[3] == 1) : null;

        static IHidPort DmsPort(HidTalk t) => t.Port(p => p.Page == 0x8C && p.Usage == 1 && p.Feature >= 21);
        /// <summary>The report 51 of receivers with a chip of Telink. Until the command comes back it has the answer before.</summary>
        static byte[] Dms(HidTalk t, byte command) => t.Feat(DmsPort(t), Padded(21, 0x51, command), 30, 15, a => a.Length > 12 && a[0] == 0x51 && a[1] == command);

        /// <summary>What a receiver has paired: vendor, product, connected. Five bytes each.</summary>
        static List<(int Vendor, int Product, bool There)> Pairs(byte[] a, int from, bool bigEnd = false)
        {
            var res = new List<(int, int, bool)>();
            for (int i = from; a != null && res.Count < 3 && i + 5 <= a.Length; i += 5)
                res.Add(bigEnd ? (a[i] << 8 | a[i + 1], a[i + 2] << 8 | a[i + 3], a[i + 4] == 1) : (Low(a, i), Low(a, i + 2), a[i + 4] == 1));
            return res;
        }

        /// <summary>These receivers come with keyboards too, which do not answer: first the receiver says whether a mouse is there.</summary>
        static HidCharge KeychronLink(HidTalk t)
        {
            string Called(int pid) => Keychrons.FirstOrDefault(k => k.Pid == pid).Name is string n ? "Keychron " + n : null;
            if (t.Product == 0xD026)
            {
                var paired = Pairs(t.Say(Via, new byte[] { 0, 0xB2 }, d => d.Length > 16 && d[0] == 0xB2, 600), 2, true);
                return paired.Any(p => p == (Keychron, 0x4004, true)) ? Nape(t) is HidCharge n ? n with { Name = "Keychron Nape Pro" } : null : t.Gone();
            }
            if (t.Product is 0xD028 or 0xD029)
            {
                var paired = Pairs(t.Say(p => p.Page == 0xFFC1 && p.Usage == 1 && p.Out >= 21, new byte[] { 0xB5, 0x03 }, d => d.Length > 17 && d[1] == 0x03, 600), 3);
                var mouse = paired.FirstOrDefault(p => p.Vendor == Keychron && p.There && (Called(p.Product) != null || t.Product == 0xD028 && p.Product >> 8 == 0xD0));
                return mouse.There ? Keychron8K(t) is HidCharge c ? c with { Name = Called(mouse.Product) } : null : t.Gone();
            }
            if (!Pairs(Dms(t, 0x03), 3).Any(p => p.Vendor == Keychron && p.There && Called(p.Product) != null)) return t.Gone();
            return Dms(t, 0x06) is byte[] a && a[2] == 1 && Low(a, 4) == Keychron && Called(Low(a, 6)) is string name && Awake(a[11], (a[12] & 3) == 1) is HidCharge l ? l with { Name = name } : null;
        }

        static HidCharge MachenikeL7(HidTalk t)
        {
            if (DmsPort(t)?.Title?.Contains("L7 Mix", StringComparison.OrdinalIgnoreCase) != true || Dms(t, 0x06) is not byte[] a || a[2] != 1) return null;
            bool cable = t.Product == 0xFF4E;
            // bit 8 is the connection; when it is clear the level is an old one
            if (Low(a, 4) != Telink || Low(a, 6) != 0xFF4E || (a[10] & 7) != (cable ? 0 : 1) || a[12] > 1 || !cable && (a[10] & 8) == 0) return t.Gone();
            return HidCharge.Of(a[11], a[12] == 1);
        }

        static HidCharge Darmoshark(HidTalk t, int mouse)
        {
            // the receiver answers the first question itself; that it came back in between makes the second answer a new one
            if (t.Product != mouse && !Pairs(Dms(t, 0x03), 3).Contains((Telink, mouse, true))) return t.Gone();
            return Dms(t, 0x06) is byte[] a && a[2] == 1 && Low(a, 4) == Telink && Low(a, 6) == mouse ? Awake(a[11], false) : null;
        }

        // ---- other platforms ----

        static HidCharge PulsarSonix(HidTalk t)
        {
            var ask = Padded(65, 0, 0, 0x08, 0x81, 0x01);
            ask[1] = 0;
            (ask[63], ask[64]) = (0x8A, 0);   // the sum
            // the collection is there twice, one of them refuses
            foreach (var port in t.Ports.Where(p => p.Page == 0xFFFF && p.Usage == 1 && p.Feature >= 65))
                for (int i = 0; i < 3 && !t.Over; i++)
                {
                    if (t.Feat(port, ask, 50, 6, a => a.Length > 64 && a[1] == 1 && a[2] == 0x08 && a[3] == 0x81 && a[4] == 1) is byte[] r) return Awake(r[7], t.Product is 0x3402 or 0x3406);
                    if (t.Trouble == "request not taken") break;
                }
            return null;
        }

        /// <summary>The older mice of MCHOSE: every bit is turned over.</summary>
        static HidCharge MchoseTurned(HidTalk t)
        {
            var port = t.Port(At(0xFF01, 1));
            foreach (int length in new[] { 21, 65 })
            {
                var ask = Enumerable.Repeat((byte)0xFF, length).ToArray();
                (ask[0], ask[1]) = ((byte)(length == 21 ? 0x11 : 0x12), 0xF9);
                if (port == null || port.Feature < length) continue;
                byte[] before = null;
                // about every second answer has something in it, and one can be half written: the same twice, or the last
                for (int i = 0; i < 6 && !t.Over; i++)
                {
                    byte[] now = null;
                    if (t.Feat(port, ask, 100, 1, a => a.Length > 12 && a[1] == 0xF9 && (now = a[2..13].Select(b => (byte)~b).ToArray()) is { }) == null) { if (t.Trouble == "request not taken") break; continue; }
                    if (now.All(b => b == 0)) { t.Away = true; continue; }
                    if (Low(now, 0) is not (0x5253 or 0x3837 or 0x41E4 or 0x0BDA) || now[9] > 100) continue;
                    bool same = before != null && now.SequenceEqual(before);
                    before = now;
                    if (same) break;
                }
                if (before == null) continue;
                string name = Low(before, 2) switch { 0x0031 => "M7 Ultra", 0x00B0 => "L7 Pro", 0x4015 => "L7 Pro+", 0x4018 => "A7 V2 Pro", 0x4019 => "A7 V2 Ultra", 0x4021 => "A7 V2 Ultra+", 0x4023 => "A7 V2 Pro+", _ => null };
                return Awake(before[9], before[10] != 0) is HidCharge c ? c with { Name = name == null ? null : "MCHOSE " + name } : null;
            }
            return null;
        }

        /// <summary>The newer devices of MCHOSE. <paramref name="model"/>: only this one, another has the same receiver.</summary>
        static HidCharge MchoseInfo(HidTalk t, Func<IHidPort, bool> where, int? model)
        {
            static byte[] Data(byte[] d)
            {
                if (d.Length < 10 || d[0] != 0x4D || d[4] != 0 || d[5] != 9 || d.Length <= 8 + d[3]) return null;
                var data = d[8..(8 + d[3])];
                return data.Length == 1 && data[0] == 0xFF || data.Length >= 14 && Low(data, 0) == MchoseNew && d[8 + d[3]] == Xor(d, 2, 8 + d[3]) ? data : null;
            }
            for (int i = 0; i < 2; i++)
            {
                if (t.Say(where, new byte[] { 0x4D, 1, 1, 0, 0, 9, 0, 0, 8 }, d => Data(d) != null, 1500) is not byte[] a) return null;
                var r = Data(a);
                if (r.Length == 1) { t.Away = true; continue; }   // it does not reach its device now
                if (model is int only && Low(r, 2) != only) return null;
                return r[10] == 0 ? t.Gone() : Awake(r[12], r[11] == 1);
            }
            return null;
        }

        /// <summary>AJAZZ AJ139 V2, K-Snake, Noir, MCHOSE G7 Pro and others with one pair of numbers. The question is known in three forms.</summary>
        static HidCharge Mouse2255(HidTalk t, params int[] forms)
        {
            static byte[] Form(int f) => f switch { 0 => new byte[] { 0, 0x55, 0x30, 0xA5, 0x2E, 0x2E }, 1 => new byte[] { 0, 0x55, 0x30, 0xA5, 0x0B, 0x2E, 1, 1 }, 3 => new byte[] { 0, 0x55, 0x30, 0xA5, 0x0B, 0x0A, 1, 1, 1 }, _ => new byte[] { 0, 0x55, 0x30, 0xA5, 0x0B, 0x2E, 1, 1, 1 } };
            if (t.Memory.TryGetValue("form", out var knows)) forms = new[] { (int)knows };
            foreach (int f in forms)
                if (t.Say(p => p.Page == 0xFF01 && p.Usage == 0x10 && p.In >= 65 && p.Out >= 65, Form(f), d => d.Length > 9 && Begins(d, 0xAA, 0x30), 700) is byte[] a)
                {
                    t.Memory["form"] = f;
                    return Awake(a[8], a[9] != 0) ?? t.Gone();
                }
            return null;
        }

        static HidCharge BitMouse(HidTalk t, bool zero, bool cable = false)
        {
            byte whom = (byte)(cable || t.Product == 0x1154 ? 0 : 1);
            int Get(byte what)
            {
                var ask = Padded(64, 8, 0, 0x72, 2, 0, whom, what, 1);
                ask[1] = (byte)ask.Skip(2).Sum(b => b);
                return t.Say(At(0xFF05, 1), ask, d => d.Length > 7 && d[0] == 8 && d[1] == 0x72 && d[5] == what, 700) is byte[] a && (zero ? a[2] == 0 && a[6] == 1 : a[2] != 0xFF && a[6] > 0) ? a[7] : -1;
            }
            int level = Get(0x07);
            return level > 0 ? HidCharge.Of(level, Get(0x0F) == 1) : null;
        }

        /// <summary>Only this question. The maker's program sends another before it, which takes the mouse over; that one is never sent.</summary>
        static HidCharge Msi(HidTalk t, Func<IHidPort, bool> where) => t.Say(where, new byte[] { 0, 0x0F, 0x20 }, d => d.Length > 14 && Begins(d, 0x0F, 0x20), 1000) is byte[] a ? PowerByte(a[14]) : null;

        static byte[] DeviceInfo(HidTalk t, Func<IHidPort, bool> where, byte command, byte packets)
        {
            for (int i = 0; i < 3; i++)
            {
                if (t.Say(where, new byte[] { 0, command, 0, packets }, d => d.Length >= 32 && d[0] == command, 400) is not byte[] a) return null;
                if (a[1] == 2) { t.Away = true; return null; }
                if (a[1] == 0 && a[31] == (byte)a.Skip(4).Take(27).Sum(b => b)) return a;
                t.Pause(150);
            }
            return null;
        }

        static HidCharge Aj179(HidTalk t)
        {
            if (DeviceInfo(t, p => p.Interface == 2 && p.In == 33 && p.Out == 33, 0x10, 0) is not byte[] a) return null;
            if (t.Product == 0x5C2F && a[14] == 0) return t.Gone();
            string model = System.Text.Encoding.ASCII.GetString(a, 4, 4);   // other brands have the same numbers
            return Awake(a[13], a[12] != 0) is HidCharge c ? c with { Name = model switch { "M179" => null, "M603" => "AJAZZ", _ => NameOf("", t.Ports[0].Title) } } : null;
        }

        static HidCharge Sc580(HidTalk t) => DeviceInfo(t, At(0xFF02, 0), 0x30, 1) is not byte[] a ? null : a[14] == 0 || a[12] == 1 ? t.Gone() : Awake(a[13], false);   // while it charges it says 100

        static HidCharge DeluxM800(HidTalk t)
        {
            for (int i = 0; i < 2; i++)
            {
                byte number = (byte)((t.Memory.TryGetValue("number", out var n) ? (byte)n : 0) + 1);   // the same number twice is not answered
                t.Memory["number"] = number;
                if (t.Feat(t.Port(p => p.Page == 0xFF00 && p.Usage == 1 && p.Feature >= 33), new byte[] { 0x0C, 1, 0x20, 0, number }, 20, 1, a => a.Length > 19 && a[0] == 0x0C && a[2] == 0x20) is not byte[] r) continue;
                if (t.Product == 0x5B2F && r[6] == 0) { t.Away = true; continue; }
                string name = System.Text.Encoding.ASCII.GetString(r, 8, 4) == "M802" ? null : NameOf("", t.Ports[0].Title);
                return (r[19] == 2 ? HidCharge.Of(100, false) : Awake(r[18], r[19] == 1)) is HidCharge c ? c with { Name = name } : null;
            }
            return null;
        }

        static HidCharge Niceboy(HidTalk t)
        {
            if (t.Say(p => (p.Interface == 0 || p.Vendor == 0x331A) && p.Page == 1 && p.Usage == 0 && p.In == 33 && p.Out == 33, new byte[] { 5, 0x24, 0xFA, 0x48 }, d => d.Length > 6 && d[0] == 5 && d[2] == 0xFA && d[3] == 0x48) is not byte[] a) return null;
            int mv = Low(a, 4) * 990 / 240;
            if (mv is < 2500 or > 4500) return t.Gone();
            foreach (var (from, percent) in new[] { (4200, 100), (4100, 90), (4000, 80), (3900, 70), (3800, 60), (3700, 50), (3500, 40), (3400, 30), (3200, 20), (0, 10) })
                if (mv >= from) return HidCharge.Of(percent, a[6] != 0);
            return null;
        }

        static HidCharge Sinowealth(HidTalk t)
        {
            byte[] Get(byte what) => t.Feat(t.Port(p => p.Interface == 1 && p.Page == 0xFF00 && p.Usage == 1 && p.Feature == 8 && p.In == 0 && p.Out == 0), new byte[] { 5, what }, 100, 1, a => a.Length > 3 && a[0] == 5 && a[1] == what);
            if (Get(0x80) is not byte[] link || link[2] != 1) return t.Gone();   // the level is there even when the mouse is off
            return Get(0x90) is byte[] a && a[2] == 0x11 ? Awake(a[3], false) : null;
        }

        static HidCharge Togran(HidTalk t)
        {
            byte[] Get(int slot, byte length, byte kind, byte command) => t.Feat(t.Port(p => p.Page == 0x0C && p.Usage == 1 && p.Feature == 65), new byte[] { 0x0A, (byte)(slot << 4), length, kind, command }, 30, 15,
                a => a.Length > 10 && a[0] == 0x0A && (a[1] & 15) == 2 && a[3] == kind && a[4] == command);
            int slot = 0, pid = 0x1148;
            if (t.Product != 0x1148)
            {
                if (Get(0, 6, 0, 0xA0) is not byte[] list) return null;
                for (int i = 0; i < Math.Min((int)list[7], 5) && slot == 0; i++) if (list[8 + 3 * i] != 0) (slot, pid) = (i + 1, list[9 + 3 * i] << 8 | list[10 + 3 * i]);
                if (slot == 0) return t.Gone();
            }
            if (Get(slot, 4, 7, 0x80) is not byte[] a) return null;
            return Awake(a[8] * 100 / (a[9] == 0 ? 100 : a[9]), a[7] == 1) is HidCharge c ? c with { Name = pid == 0x1148 ? null : "Dareu" } : null;
        }

        static HidCharge Mg6(HidTalk t)
        {
            bool cable = t.Product is 0x00A5 or 0x00E5;
            if (t.Say(p => p.Page == (cable ? 0xFFF2 : 0xFF00) && p.Usage == 1 && p.In == 65 && p.Out == 65, new byte[] { 0, 1, 1, 2, 1 }, d => d.Length > 10 && (d[0] & 0x1F) == 1 && (d[1] & 15) == 1 && d[2] == 2, 600) is not byte[] a) return null;
            return (a[3] & 0x10) == 0 ? t.Gone() : Awake(Low(a, 6), cable || a[10] != 0);   // without that bit the receiver answered for a mouse that sleeps
        }

        static (string Name, int Wire, int[] Air)[] AjazzHub => new[]
        {
            ("AJAZZ AJ200 NL AI MC", 0xED03, Ids(0xED05)), ("AJAZZ AJ200P NL AI MC", 0xED06, Ids(0xED00)), ("AJAZZ AJ200 NL AI Pro+", 0xED07, Ids(0xED08, 0xFC08)),
            ("AJAZZ AJ200P NL AI Ultra", 0xED09, Ids(0xED0A, 0xFC0A)), ("AJAZZ AJ200P NL AI Ultra+", 0xED0B, Ids(0xED0C, 0xFC0C)), ("AJAZZ AJ200P NL AI Ultra-3955", 0xED1D, Ids(0xED1E, 0xFC1E)),
            ("AJAZZ AJ200P AI Master", 0xED1B, Ids(0xED1C, 0xFC1C)), ("AJAZZ AJ200P NL AI S Ultra", 0xED25, Ids(0xED26, 0xFC26)), ("AJAZZ AJ139 V4 AI MC", 0xED52, Ids(0xED53)),
            ("AJAZZ AJ139 V4 AI MC", 0xED54, Ids(0xED55)), ("AJAZZ AJ139 V4 AI Pro", 0xED56, Ids(0xED57)), ("AJAZZ AJ139 V4 AI Ultra", 0xED58, Ids(0xED59)),
            ("AJAZZ AJ139 V4 AI S Ultra", 0xED5C, Ids(0xED5D)), ("AJAZZ AJ139 V4 AI Master", 0xED5A, Ids(0xED5B)), ("AJAZZ AJ139 V4 AI Master", 0xED5E, Ids(0xED5F)),
            ("AJAZZ AJ139P V3 Pro", 0xED0E, Ids(0xED0F)), ("AJAZZ AJ139P V3 Ultra", 0xED10, Ids(0xED11)), ("AJAZZ AJ139P NL AI V3 Pro", 0xED27, Ids(0xED28)),
            ("AJAZZ AJ139P NL AI V3 Ultra", 0xED29, Ids(0xED2A)), ("AJAZZ AJ159 V2 Ultra", 0xED2B, Ids(0xED2C)), ("AJAZZ AJ159 V3 NL AI Neo", 0xED21, Ids(0xED22)),
            ("AJAZZ AJ159 V3 NL AI Ultra", 0xED15, Ids(0xED16)), ("AJAZZ AJ159S V3 Pro", 0xED12, Ids(0xED13)), ("AJAZZ AJ159S V3 Ultra Plus", 0xED17, Ids(0xED18)),
            ("AJAZZ T520", 0xED01, Ids(0xED02)), ("AJAZZ T520 AI Ultra", 0xED50, Ids(0xED51)), ("BOW MB163P", 0xEF01, Ids(0xEF02)),
        };

        static HidCharge AjazzOwn(HidTalk t)
        {
            bool cable = AjazzHub.Any(m => m.Wire == t.Product);
            byte[] Get(byte what) => t.Say(p => p.Page == 0xFFA0 && p.Usage == 2 && p.In >= 64 && p.Out >= 64, Padded(64, 0x0B, what), d => d.Length > 20 && d[0] == 0x0A && d[1] == what && d[3] == 0, 700);
            if (Get(0x13) is not byte[] a) return null;
            if (!cable && (a[20] != 1 || Get(0x14) is byte[] sleep && sleep[4] == 0)) return t.Gone();
            return Awake(a[18], a[17] == 1);
        }

        // ---- the receivers of Rongyuan: Attack Shark, Royuan, Akko and many others ----

        static (int Vendor, int[] Pids)[] Rongyuan => new[]
        {
            (0x0DB0, Ids(0x197E, 0x8E9A)), (0x145F, Ids(0x0376, 0x038D)),
            (0x14A5, Ids(0xC045)), (0x046A, Ids(0x012F)), (0x25AA, Ids(0x2008, 0x4008, 0x4018)),
            (0x3151, Ids(0x4011, 0x4014, 0x4017, 0x4021, 0x4027, 0x402D, 0x4038, 0x5006, 0x5007, 0x5008, 0x5020, 0x5026, 0x502B, 0x5031, 0x5037, 0x5038, 0x503D, 0x503F, 0x5040, 0x5042, 0x5045, 0x504B, 0x504E, 0x5050, 0x5052, 0x5055, 0x505A)), (0x342D, Ids(0xE3E0, 0xE3E1, 0xE3E2, 0xE3E6, 0xE3E7, 0xE3E8, 0xE3F5, 0xE3F6, 0xE3F7, 0xE3FB, 0xE3FC, 0xE3FD)),
            (0x347A, Ids(0xA302, 0xA305)), (0x374A, Ids(0xA205, 0xA217, 0xA220, 0xA223, 0xA226, 0xA229, 0xA234, 0xA237, 0xA251, 0xA263, 0xA268, 0xA272, 0xA311, 0xA314, 0xA319, 0xA322, 0xA329, 0xA334, 0xA355)),
            (0x379A, Ids(0x1803, 0x1804, 0x1807)), (0x38A9, Ids(0x0002)),
            (0x38EE, Ids(0x0000, 0x0002, 0x0039, 0x0004)), (0x391D, Ids(0x1A04, 0x1A08, 0x1A0E, 0x1A13, 0x1A25, 0x1A2B, 0x1A34, 0x2017, 0x2A05, 0x2A07)),
            (0x39AB, Ids(0x7000, 0x7003, 0x7006, 0x7007, 0x7008, 0x7009)),
        };

        static IEnumerable<HidCharge> RongyuanReceiver(HidTalk t)
        {
            var port = t.Port(p => p.Interface == 2 && p.Page == 0xFFFF && p.Usage == 2 && p.Feature >= 7);
            byte[] a = null;
            for (int i = 0; i < 3 && a == null; i++) a = t.Feat(port, new byte[] { 0, 0xF7 }, i == 0 ? 20 : 100, 1, r => r.Length > 6 && r[1] != 0xF7 && (r[2] | r[3] | r[4] | r[5] | r[6]) != 0);   // zeros: not filled yet
            if (a == null) yield break;
            t.Away = true;
            string title = t.Ports.Select(p => p.Title).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            if (a[5] == 0 && a[3] > 0 && HidCharge.Of(a[3], false) is HidCharge mouse) yield return mouse with { Name = NameOf(t.Ports[0].Vendor == 0x3151 && t.Product == 0x402D ? "Attack Shark R3" : "", title), Kind = DeviceKind.Mouse };
            if (a[4] == 0 && a[2] > 0 && HidCharge.Of(a[2], false) is HidCharge board) yield return board with { Name = Loc.S("Клавиатура", "Keyboard"), Kind = DeviceKind.Keyboard };
        }

        // ---- mice that tell by themselves ----

        static (string Name, int Pid)[] Rapoos => new[]
        {
            ("VT0", 0x1410), ("VT0 Air MAX", 0x14A1), ("VT0 MAX", 0x1420), ("VT0 MAX MASTER", 0x144A), ("VT1", 0x1415), ("VT1 MAX", 0x1444),
            ("VT1S MAX V2", 0x1B0A), ("VT1S V2", 0x146A), ("VT2", 0x1422), ("VT2 Air MAX V2", 0x1B12), ("VT2 MAX", 0x1423), ("VT2 MAX MASTER V2", 0x1475),
            ("VT2 MAX V2", 0x1B09), ("VT2 V2", 0x1468), ("VT2K MAX", 0x14A4), ("VT2S Air MAX V2", 0x1B13), ("VT2S MAX MASTER V2", 0x1476), ("VT2S MAX V2", 0x1B04),
            ("VT2S V2", 0x145D), ("VT3", 0x1412), ("VT3 Air MAX V2", 0x1B0C), ("VT3 MAX", 0x1417), ("VT3 MAX MASTER V2", 0x146D), ("VT3 MAX V2", 0x1B06),
            ("VT3 PRO V2", 0x14A5), ("VT3 V2", 0x1462), ("VT3S", 0x1411), ("VT3S Air Max", 0x14A2), ("VT3S Air MAX V2", 0x1B0D), ("VT3S MAX", 0x1421),
            ("VT3S MAX MASTER", 0x144B), ("VT3S MAX MASTER V2", 0x146E), ("VT3S MAX V2", 0x1B07), ("VT3S PRO V2", 0x14A6), ("VT3S V2", 0x1464), ("VT4 Air MAX V2", 0x1B14),
            ("VT4 MAX MASTER V2", 0x1477), ("VT4 MAX V2", 0x1B03), ("VT4 V2", 0x145B), ("VT6", 0x1451), ("VT6 MAX", 0x1452), ("VT7", 0x1413),
            ("VT7 Air MAX V2", 0x1B0E), ("VT7 MAX", 0x1416), ("VT7 MAX MASTER V2", 0x1470), ("VT7 MAX V2", 0x1B05), ("VT7 PRO V2", 0x14A7), ("VT7 V2", 0x1460),
            ("VT7S Air MAX V2", 0x1B0F), ("VT7S MAX MASTER V2", 0x1471), ("VT7S MAX V2", 0x1B02), ("VT7S PRO V2", 0x14A8), ("VT7S V2", 0x1459), ("VT8 Air MAX V2", 0x1B15),
            ("VT8 MAX MASTER V2", 0x1478), ("VT8 MAX V2", 0x1B0B), ("VT8 V2", 0x146C), ("VT9", 0x1414), ("VT9 Air MAX V2", 0x1B10), ("VT9 MAX", 0x1418),
            ("VT9 MAX MASTER V2", 0x1473), ("VT9 MAX V2", 0x1B08), ("VT9 PRO V2", 0x14A9), ("VT9 V2", 0x1466), ("VT9S Air MAX V2", 0x1B11), ("VT9S MAX MASTER V2", 0x1474),
            ("VT9S MAX V2", 0x1B01), ("VT9S PRO V2", 0x14AA), ("VT9S V2", 0x1453),
        };

        static HidCharge RapooTells(HidTalk t, bool newer)
        {
            // about every 3 seconds while the mouse is awake
            var port = t.Port(p => p.Page == 0xFF00 && p.Usage == 2 && (newer ? p.In is >= 9 and <= 64 : p.In == 7));
            if (port == null) return null;
            if (!newer)
                return t.Listen(port, 4000, a => a.Length > 6 && a[0] == 0xBB && a[1] == 0xB0 && a[5] is 1 or 2) is byte[] o && o[6] is > 0 and <= 100 ? HidCharge.Of(o[6], o[5] == 2) : t.Gone();
            if (t.Listen(port, 4000, a => a.Length > 8 && a[0] == 7 && (a[1] & 15) <= 2 && a[7] is >= 1 and <= 3 && a[8] <= 100) is not byte[] r) return t.Gone();
            int link = r[1] & 15;
            if (r[8] == 0 || link == 0 && r.Length > 18 && (r[18] & 0x80) == 0 || link == 2 && r[7] != 1 && r[8] == 1) return t.Gone();   // not measured yet, not connected, switched off on its cable
            int own = r.Length > 14 ? Low(r, 13) : 0;
            string name = own >= 0x4000 ? Rapoos.FirstOrDefault(m => m.Pid + (m.Pid >= 0x1B00 ? 0x3000 : 0x3200) == own).Name : null;
            return HidCharge.Of(r[8], r[7] != 1) with { Name = name == null ? null : "Rapoo " + name };
        }

        static string XentaBrand(byte code) => code switch
        {
            0x55 or 0x4E or 0xE5 or 0x10 or 0x07 or 0x08 or 0x24 or 0x0E or 0x01 or 0x4D or 0x85 or 0xB1 or 0xBE or 0x02 or 0x06 or 0xEA => "Attack Shark",
            0x20 or 0x30 or 0x50 or 0x3D => "Delux",
            0x73 or 0x74 or 0x95 or 0x41 or 0x92 or 0x42 or 0x90 or 0x93 or 0x99 => "Inphic",
            0x66 or 0x05 or 0xC2 or 0xC3 or 0xC9 or 0x77 or 0x9F => "FURYCUBE",
            0x47 => "IO Nova",
            0xBC => "MAMBASNAKE",
            _ => null,
        };

        static HidCharge XentaTells(HidTalk t)
        {
            var port = t.Port(p => p.Page == 0x0A && p.In >= 5) ?? (t.Product == 0xFA65 ? t.Port(p => p.Page == 0xFF00 && p.Usage == 1 && p.In >= 5) : null);
            static bool Tells(byte[] a) => a.Length > 4 && a[0] == 3 && a[2] is 0x40 or 0x41 or 0x43;
            if (port == null) return null;
            if (t.Listen(port, 2400, Tells) is not byte[] a) return t.Gone();
            bool tens = a[1] == 0x10;
            // connecting it says "full" once whatever it has
            if (a[4] == (tens ? 10 : 100) && (t.Listen(port, 2400, Tells) is not byte[] again || again[4] != a[4])) return t.Gone();
            if (XentaBrand(a[1]) is not string brand) { (t.Odd, t.Trouble) = (a, "unknown model"); return null; }
            if (a[4] == 0 || !tens && a[3] != 1) return t.Gone();   // on the charger the level stands still
            if (a[1] is 0x24 or 0x85 && a[4] <= 10) return t.Gone();   // perhaps tens, nobody has seen
            return HidCharge.Of(tens ? a[4] * 10 : a[4], false) is HidCharge c ? c with { Name = brand } : null;
        }

        static HidCharge IncottTells(HidTalk t)
        {
            // only while it is used; other brands have the same numbers
            foreach (var port in t.Ports.Where(p => p.Page == 0xFF05 && p.Usage == 1 && p.In >= 8))
                if (t.Listen(port, 2000, a => a.Length > 2 && a[0] == 9) is byte[] r) return PowerByte(r[1]);
            return t.Gone();
        }
    }
}
