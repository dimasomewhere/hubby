using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace EdgeMixer
{
    /// <summary>Headsets of other brands on their receivers. See docs/hid-charge.md.</summary>
    internal sealed partial class HidBattery
    {
        const ushort Sony = 0x054C, Harman = 0x0ECB, Audeze = 0x3329, Jabra = 0x0B0E, Lenovo = 0x17EF, Dell = 0x413C;

        static IEnumerable<HidModel> HeadsetModels()
        {
            IEnumerable<HidModel> Set(ushort vendor, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Row(vendor, DeviceKind.Headphones, name, air, wire, talk);
            IEnumerable<HidModel> Shared(IEnumerable<HidModel> all) => all.Select(m => m with { Common = true });
            Func<HidTalk, HidCharge> quantum = JblInfo, older = JblKept;
            return new[]
            {
                Set(Audeze, "Audeze Maxwell", Ids(0x4B19, 0x4B18), Ids(0x4B1A), Maxwell),
                Set(Audeze, "Audeze Maxwell 2", Ids(0x4B29, 0x4B28), None, t => Airoha(t, false)),
                Set(Harman, "AKG N9 Hybrid", Ids(0x20D9), None, t => Airoha(t, false)),
                Set(0x34F0, "Skullcandy PLYR", Ids(0x3210), None, t => Airoha(t, false)),
                Set(0x34F0, "Skullcandy Crusher PLYR 720", Ids(0x5310), None, t => Airoha(t, false)),
                Shared(Set(Dell, "Alienware AW920H", Ids(0xA515), None, Aw920)),

                Set(Jabra, "Jabra", Ids(0x24C7, 0x24C8, 0x24C9, 0x24CA), None, t => JabraAsk(t, 1, 4)),
                Set(Jabra, "Jabra", Ids(0x2E50, 0x2E51, 0x2E56, 0x2E57), None, t => JabraAsk(t, 5, 4)),
                Set(Jabra, "Jabra Evolve2 65 Flex", None, Ids(0x2517, 0x2518, 0x2519), t => JabraAsk(t, 1, 8)),
                Set(Jabra, "Jabra Evolve3 75", None, Ids(0x2546, 0x2547, 0x2548), t => JabraAsk(t, 5, 8)),
                Set(0x1395, "EPOS H3PRO Hybrid", Ids(0x0303), Ids(0x0101), Epos),

                Shared(Set(Harman, "JBL Quantum 650 Wireless", Ids(0x2125), Ids(0x2126), quantum)),
                Shared(Set(Harman, "JBL Quantum 650X Wireless", Ids(0x213B), Ids(0x213D), quantum)),
                Shared(Set(Harman, "JBL Quantum 950 Wireless", Ids(0x2127), Ids(0x2128), quantum)),
                Shared(Set(Harman, "JBL Quantum 950X Wireless", Ids(0x213E), Ids(0x2140), quantum)),
                Shared(Set(Harman, "JBL Quantum 520 Wireless", Ids(0x218D), Ids(0x218E), quantum)),
                Shared(Set(Harman, "JBL Quantum 520X Wireless", Ids(0x21A7), Ids(0x21A9), quantum)),
                Shared(Set(Harman, "JBL Quantum 850 Wireless", Ids(0x219A), Ids(0x219B), quantum)),
                Shared(Set(Harman, "JBL Quantum 350 Wireless", Ids(0x206B), None, older)),
                Shared(Set(Harman, "JBL Quantum 360 Wireless", Ids(0x2115), None, older)),
                Shared(Set(Harman, "JBL Quantum 610 Wireless", Ids(0x205C), None, older)),
                Shared(Set(Harman, "JBL Quantum 810 Wireless", Ids(0x2069), None, older)),
                Shared(Set(Harman, "JBL Quantum 910 Wireless", Ids(0x2088), None, older)),

                Set(Asus, "ASUS ROG Pelta", Ids(0x1B84), None, RogHeadset),
                Set(Asus, "ASUS ROG Delta II", Ids(0x1AFA, 0x1D41), None, RogHeadset),
                Set(Asus, "ASUS ROG Cetra True Wireless SpeedNova", Ids(0x1AD3), None, RogHeadset),
                Set(Asus, "ASUS ROG Cetra Open Wireless", Ids(0x1CAC), None, RogHeadset),
                Shared(Set(0x36BC, "Fractal Design Scape", Ids(0x0001), Ids(0x2001), Fractal)),
                Shared(Set(0x35D8, "MOONDROP GM01 Pro", Ids(0x0133), None, t => t.Say(p => p.Page == 0x0C && p.Usage == 1 && p.Out >= 4 && p.In >= 10, new byte[] { 0x4B, 0x80, 0x27, 0 },
                    d => d.Length >= 10 && Begins(d, 0x4B, 0x80, 0x27), 600) is byte[] a && a[3] >= 6 && a[8] != 0 ? Awake(a[9], false) : t.Gone())),

                Set(Sony, "Sony INZONE H5", Ids(0x0EBF), None, Inzone),
                Set(Sony, "Sony INZONE H9 II", Ids(0x0FA8), None, Inzone),
                Set(Sony, "Sony INZONE Buds", Ids(0x0EC2), None, Inzone),
                Set(MchoseNew, "MCHOSE X9", Ids(0x6045), None, t => CMedia(t, At(0xFF90, 1), false)),
                Set(0x3142, "FIFINE HT6", Ids(0x00C3), None, t => CMedia(t, At(0xFF90, 1), false)),
                Set(Atk, "ATK N9 V2 Ultimate", Ids(0x1262), None, t => CMedia(t, At(0xFF90, 1), false)),
                Set(Atk, "ATK N9 V2 Pro", Ids(0x12D4), None, t => CMedia(t, At(0xFF90, 1), false)),
                Set(Atk, "ATK N9 V2 Ultra", Ids(0x12D6), None, t => CMedia(t, At(0xFF90, 1), false)),
                // an S9 Pro has the same numbers and no charge to tell
                Shared(Set(0x291D, "MCHOSE V9 Pro", Ids(0x385D), None, t => t.Ports.Any(p => p.Title?.Contains("S9", StringComparison.OrdinalIgnoreCase) == true) ? null : CMedia(t, p => p.Page >= 0xFF00, true))),
                Set(MchoseNew, "MCHOSE V9 Pro 2", Ids(0x6011), None, V9Pro2),
                Set(0x372E, "VGN OMNISOUND", Ids(0x10BB), None, t => t.Say(p => p.Page == 0x0C && p.Usage == 1 && p.Out >= 64, Padded(64, 0x55, 0x65, 1), d => d.Length > 2 && Begins(d, 0x55, 0x65), 1000) is byte[] a ? Awake(a[2], false) ?? t.Gone() : null),
                Set(Lenovo, "Lenovo Wireless VoIP Headset", Ids(0xA07D), None, t => Beside(t, At(0xFF07, 0x0222, 3), new byte[] { 0x24, 1 }, d => d.Length > 7 && Begins(d, 0x27, 1), 1000) is byte[] a ? a[2] == 0 ? Awake(a[7], false) : t.Gone() : null),
                Set(SteelSeries, "SteelSeries Arctis Pro Wireless", Ids(0x1290), None, ArctisPro),
                Set(SteelSeries, "SteelSeries Arctis Nova Pro Omni", Ids(0x2290), None, NovaOmni),
            }.SelectMany(m => m);
        }

        /// <summary>Asked with a feature report, answered with an input report: it is listened to before the question.</summary>
        static byte[] Beside(HidTalk t, Func<IHidPort, bool> fits, byte[] request, Func<byte[], bool> answers, int ms)
        {
            var port = t.Port(p => fits(p) && p.In > 0 && p.Feature >= request.Length);
            if (t.Link(port) is not IHidLink ear || t.Link(port, true) is not IHidLink mouth) return null;
            if (!mouth.SetFeature(request)) { t.Trouble = "request not taken"; return null; }
            return t.Hear(ear, ms, a => HidTalk.Bare(a) is var d && answers(d) ? d : null);
        }

        // ---- receivers with a chip of Airoha ----

        /// <summary>A question as report 06; the answer waits in report 07 until it is fetched. What the receiver still has from before is fetched first, and a report that
        /// does not change is not believed until there was an empty one.</summary>
        static HidCharge Fetched(HidTalk t, Func<IHidPort, bool> fits, byte[] request, int tries, int times, int pause, Func<byte[], HidCharge> read)
        {
            if (t.Link(t.Port(fits)) is not IHidLink link) return null;
            for (int i = 0; i < tries && !t.Over; i++)
            {
                byte[] held = null;
                for (int k = 0; k < 8; k++)
                {
                    if (link.GetInput(7) is not byte[] old) { t.Trouble = "no report 07"; return null; }
                    if (old.Length < 2 || old[1] == 0) { held = null; break; }
                    held = old;
                }
                if (!link.Write((byte[])request.Clone())) { t.Trouble = "request not taken"; return null; }
                t.Trouble = "no answer";
                for (int k = 0; k < times && !t.Over; k++)
                {
                    t.Pause(pause);
                    if (link.GetInput(7) is not byte[] a) continue;
                    if (a.Length < 2 || a[1] == 0) { held = null; continue; }
                    if (held != null && a.SequenceEqual(held)) continue;
                    if (read(a) is HidCharge c) return c;
                    t.Odd = a;
                }
            }
            return null;
        }

        static HidCharge Maxwell(HidTalk t) =>
            // without its headset the receiver has another name
            t.Product != 0x4B1A && t.Ports.Any(p => p.Title?.TrimEnd().EndsWith("dongle", StringComparison.OrdinalIgnoreCase) == true) ? t.Gone() : Airoha(t, t.Product == 0x4B1A);

        static HidCharge Airoha(HidTalk t, bool cable)
        {
            // messages 05, kind, length, number; the answer to 0CD6 is kind 5D: status, side, percent. They come in pieces
            var said = new List<byte>();
            HidCharge Level()
            {
                for (int i = 0; i + 4 <= said.Count;)
                {
                    if (said[i] != 5 || said[i + 1] is < 0x5A or > 0x5D) { i++; continue; }
                    int length = said[i + 2] | said[i + 3] << 8;
                    if (i + 4 + length > said.Count) break;
                    var body = said.GetRange(i + 4, length);
                    if (length >= 3 && body[0] == 0xD6 && body[1] == 0x0C)
                    {
                        if (said[i + 1] == 0x5B && body[2] != 0) return HidCharge.Gone;
                        if (said[i + 1] == 0x5D && length >= 5 && body[2] == 0 && body[4] <= 100) return body[4] == 0 && !cable ? HidCharge.Gone : HidCharge.Of(body[4], cable);
                    }
                    i += 4 + length;
                }
                return null;
            }
            var charge = Fetched(t, At(0xFF13, 1), Padded(62, 6, 7, 0x80, 5, 0x5A, 3, 0, 0xD6, 0x0C, 0), 2, 20, 50, a =>
            {
                if (a[0] != 7 || a.Length < 3 + a[1]) return null;   // what follows is left from older answers
                said.AddRange(a[3..(3 + a[1])]);
                return Level();
            });
            return charge == null || charge.Off ? t.Gone() : charge;
        }

        static HidCharge Aw920(HidTalk t)
        {
            var c = Fetched(t, At(0xFF13, 1, 5), Padded(62, 6, 0xC0, 0x0A), 3, 12, 15, a =>
                a.Length < 14 || !Begins(a, 7, 0xC0, 0x0A, 9) || Xor(a, 3, 13) != a[13] || a[6] == 0 ? null : a[5] == 0 ? HidCharge.Gone : HidCharge.Of(a[8] == 1 ? a[11] : a[6], a[7] == 1));
            return c == null || c.Off ? t.Gone() : c;
        }

        // ---- Jabra, EPOS, JBL ----

        static HidCharge JabraAsk(HidTalk t, int usage, byte whom)
        {
            byte[] Get(byte command, byte sub, int ms)
            {
                // the number of the question comes back: the answer to somebody else's is not taken
                byte number = (byte)((t.Memory.TryGetValue("number", out var n) ? (byte)n : 0x40) + 1);
                t.Memory["number"] = number;
                var a = t.Say(At(0xFF00, (ushort)usage), Padded(64, 5, whom, 0, number, 0x46, command, sub), d => d.Length >= 9 && d[0] == 5 && d[1] == 0 && d[3] == number && d[4] >> 6 == 3
                    && (d[5] == 0xFE || d[2] == whom && d[5] == command && d[6] == sub), ms);
                if (a == null) return null;
                int end = Math.Min(a.Length, 1 + (a[4] & 0x3F));
                if (a[5] == 0xFE) t.Away = true;   // refused: nobody is behind the receiver
                return a[5] == 0xFE || end <= 7 ? null : a[7..end];
            }
            if (Get(0x12, 0x02, 1000) is not byte[] r || r.Length < 2) return null;
            var c = HidCharge.Of(r[1], (r[0] & 1) != 0);
            if (c == null || whom != 4) return c;
            if (!t.Memory.TryGetValue("name", out var name) && Get(0x02, 0x00, 400) is byte[] s && s[0] > 0 && s.Length > s[0])
            {
                string own = new string(Encoding.UTF8.GetString(s, 1, s[0]).Where(ch => !char.IsControl(ch)).ToArray()).Trim();
                if (own != "") name = own.StartsWith("Jabra", StringComparison.OrdinalIgnoreCase) ? own : "Jabra " + own;
            }
            return c with { Name = name as string };
        }

        static HidCharge Epos(HidTalk t)
        {
            static byte Sum(IEnumerable<byte> a) => a.Aggregate((byte)0xFF, (crc, b) => { crc ^= b; for (int i = 0; i < 8; i++) crc = (byte)((crc & 0x80) != 0 ? crc << 1 ^ 7 : crc << 1); return crc; });
            int Get(byte whom, byte group, byte command)
            {
                var what = new byte[] { group, 0, command, 0 };
                var ask = Padded(107, new byte[] { 1, 0xEB, 0xFE, 1, 0, 4, 0, whom, 0, 4, 0, Sum(what), 0 }.Concat(what).ToArray());
                var a = t.Say(At(0xFFFF, 1), ask, d => d.Length >= 19 && Begins(d, 1, 0xEB, 0xFE) && Low(d, 5) == 4 && Low(d, 9) is >= 4 and int n && d.Length >= 13 + n && d[11] == Sum(d.Skip(13).Take(n))
                    && Low(d, 13) == group && Low(d, 15) == command && (Low(d, 7) == whom - 1 || whom == 5 && Low(d, 7) == 1), 1000);
                return a != null && Low(a, 7) == whom - 1 && Low(a, 9) == 6 ? Low(a, 17) : -1;   // the question itself comes back when the headset is away
            }
            bool cable = t.Product == 0x0101;
            if (!cable && Get(1, 1, 9) != 1) return t.Gone();
            int level = Get((byte)(cable ? 1 : 5), 0x12, 3);
            return level < 0 ? t.Gone() : HidCharge.Of(level, false);
        }

        static HidCharge JblInfo(HidTalk t) =>
            Beside(t, p => p.Page == 0xFF12 && p.In >= 16, new byte[] { 0x88, 0, 0xDD, 1, 0, 1, 0, 2, 0, 0x0D, 0 }, d => d.Length >= 16 && Begins(d, 0x86, 0, 0xDD, 1, 0, 1) && ((d[10] & 0x80) != 0 || d[11] == 0x0D && d[12] == 0 && Low(d, 13) != 0), 800) is byte[] a
            && (a[10] & 0x80) == 0 ? PowerByte(a[15]) : t.Gone();

        /// <summary>The older ones are only read: 68 says whether the headset is there, 49 its level, which stays when it goes.</summary>
        static HidCharge JblKept(HidTalk t)
        {
            var port = t.Product switch { 0x206B => t.Port(p => p.Interface == 3 && p.Page == 1 && p.Usage == 0 && p.Feature >= 2), 0x2115 or 0x205C => t.Port(p => p.Interface == 5 && p.Feature >= 2), _ => t.Port(p => p.Feature >= 2) };
            if (t.Link(port, true) is not IHidLink link) return null;
            int Get(byte what) => link.GetFeature(what) is byte[] a && a.Length > 1 && a[0] == what ? a[1] : -1;
            return Get(0x68) == 1 && Get(0x49) is > 0 and <= 100 and int level ? HidCharge.Of(level, false) : t.Gone();
        }

        // ---- ASUS, Fractal ----

        static HidCharge RogHeadset(HidTalk t)
        {
            byte[] Get(byte what) => t.Say(p => p.Page == 0xFF00 && p.Out >= 64, Padded(64, 0xCC, 0x12, what), d => d.Length >= 9 && d[0] == 0xCC && (d[1] == 0x12 && d[2] == what || d[1] == 0xFF && d[2] == 0xAA), 1200) is byte[] a
                && a[1] == 0x12 && !(a[5] == 0xFF && a[6] == 0xAA) ? a : null;
            // of two earbuds the lower one; 0 is one in its case
            static int Bud(byte left, byte right) => new[] { left, right }.Where(b => b is > 0 and <= 100).Select(b => (int)b).DefaultIfEmpty(0).Min();
            if (t.Product == 0x1CAC) return Get(0x12) is byte[] open ? Awake(Bud(open[5], open[6]), false) ?? t.Gone() : t.Gone();
            if (Get(0x07) is not byte[] r) return t.Gone();
            bool buds = t.Product == 0x1AD3;
            int level = buds ? Bud(r[6], r[7]) : r[6];
            if (level == 0 && buds || level > 100) return t.Gone();
            return HidCharge.Of(level, Get(0x08) is byte[] c && (buds ? (c[5] & 3) != 0 : c[5] == 1));
        }

        static HidCharge Fractal(HidTalk t)
        {
            byte[] Get(byte whom) => t.Say(At(0xFF00, 1), Padded(64, 2, whom, 0x21), d => d.Length >= 24 && Begins(d, 2, whom, 0x21), 1000);
            if (t.Product == 0x0001 && Get(0x11)?[4] != 1) return t.Gone();
            return Get(0xF1) is byte[] a ? HidCharge.Of(a[15], a[23] == 1) : null;
        }

        // ---- Sony, MCHOSE and others ----

        static HidCharge Inzone(HidTalk t)
        {
            bool buds = t.Product == 0x0EC2;
            int least = buds ? 18 : 14;
            var ask = Padded(64, 2, 0x0C, 1, 0, 0xFC, 8, 0x96, 0xC3, 0x41, 4, 1, 2, 0);
            ask[13] = (byte)ask.Skip(6).Take(7).Sum(b => b);
            if (t.Say(p => p.Page == 0xFF04 && p.Out >= 64, ask, d => d.Length > least && d[0] == 2 && d[1] >= least && d[2] == 4 && d[3] == 0xFF && d[6] == 0x96 && d[7] == 0xC3 && d[8] >> 4 == 1 && d[9] == 4 && d[10] is 0x10 or 0xA0 && d[11] == 2 && d[12] == 0, 1000) is not byte[] a) return t.Gone();
            if (!buds) return a[14] > 100 ? t.Gone() : HidCharge.Of(a[14], a[13] != 0);
            var worn = new[] { a[14], a[16] }.Where(b => b <= 100).ToList();   // FF: in the case
            return worn.Count == 0 ? t.Gone() : HidCharge.Of(worn.Min(), false);
        }

        /// <summary>55 65 01 is known to several receivers with a chip of C-Media: level, then 2 battery, 3 charging, 4 full, 1A nobody there.</summary>
        static HidCharge CMedia(HidTalk t, Func<IHidPort, bool> where, bool zeroCharges)
        {
            if (t.Say(where, new byte[] { 0x55, 0x65, 1 }, d => d.Length > 3 && Begins(d, 0x55, 0x65) && (d[3] is 2 or 3 or 4 or 0x1A || zeroCharges && d[3] == 0), 1000) is not byte[] a) return null;
            return a[3] == 0x1A || a[2] == 0 && a[3] == 0 ? t.Gone() : HidCharge.Of(a[2], a[3] is 0 or 3);
        }

        static HidCharge V9Pro2(HidTalk t)
        {
            static bool Tells(byte[] d) => d.Length >= 11 && Begins(d, 0x55, 0xAA, 1) && d[5] == 0 && (d[6], d[7]) is (1, 0x0B) or (4, 0x22) && d[4] >= 3 && 7 + d[4] < d.Length && d[7 + d[4]] == (d[3] == 1 ? Xor(d, 3, 7 + d[4]) : 0);
            return t.Say(At(0xFF07, 0x0222), Padded(64, 0x55, 0xAA, 1, 0, 1, 0, 1, 0x0B), Tells, 1000) is not byte[] a ? null : a[8] == 0 ? t.Gone() : HidCharge.Of(a[9] & 0x7F, a[9] > 0x7F);
        }

        // ---- SteelSeries ----

        static HidCharge ArctisPro(HidTalk t)
        {
            // no answer says what it is about, and the ones to SteelSeries GG come here too: only the same twice in a row counts
            int Twice(byte what, Func<byte[], bool> fits)
            {
                int last = -1;
                for (int i = 0; i < 4; i++)
                {
                    t.Pause(40);
                    if (t.Say(p => p.Page >= 0xFF00, new byte[] { 0, what, 0xAA }, d => d.Length > 1 && fits(d), 500) is not byte[] a) continue;
                    if (Low(a, 0) == last) return a[0];
                    last = Low(a, 0);
                }
                return -1;
            }
            // the first 0 of a report is not a number here, but Say takes one away: an empty battery reads as nothing
            if (Twice(0x41, d => d[0] is 2 or 4) != 4) return t.Gone();
            return Twice(0x40, d => d[0] is > 0 and <= 4) is > 0 and int bars ? HidCharge.Of(bars * 25, false) : null;
        }

        static HidCharge NovaOmni(HidTalk t)
        {
            if (t.Say(p => p.Interface == 3 && p.Page >= 0xFF00, Padded(64, 1, 0xB0), d => d.Length > 15 && Begins(d, 1, 0xB0), 500) is not byte[] a) return null;
            return a[14] == 1 || a[15] is not (2 or 8) ? t.Gone() : Awake(a[6], a[15] == 2) ?? t.Gone();
        }
    }
}
