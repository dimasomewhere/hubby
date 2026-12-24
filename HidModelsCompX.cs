using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>
    /// Mice on the two platforms that most small brands buy. The first has frames of 17 bytes that add up to 55 (hex): command 04
    /// is the charge, 03 is the connection of the mouse. The second has one feature report of 64 bytes, page 00 command 83 is the charge. See docs/hid-charge.md.
    /// </summary>
    internal sealed partial class HidBattery
    {
        /// <summary>Command 03 before the charge. None: not sent. Before: only a clear "no" ends the reading. Needed: without a
        /// clear "yes" the number is thrown away, since this receiver goes on giving an old one after the mouse is switched off.</summary>
        enum Ping { None, Before, Needed }

        static IEnumerable<HidModel> CompXModels()
        {
            HidModel Frame(ushort vendor, ushort pid, string name, bool cable, Ping ping, bool title = false, int step = 1, bool feature = false, string group = null) =>
                new HidModel(vendor, pid, name, group ?? (title ? $"{vendor:X4}:{pid:X4}" : name), DeviceKind.Mouse, cable, -1, 0xFF02, 0, null, null)
                { ByTitle = title, Talk = t => AskFrame(t, ping, step, feature) };
            HidModel Air(ushort vendor, ushort pid, string name) => Frame(vendor, pid, name, false, Ping.Before);
            HidModel Wire(ushort vendor, ushort pid, string name) => Frame(vendor, pid, name, true, Ping.None);
            // one receiver for several mice; the name is a brand, a model or nothing
            HidModel Any(ushort vendor, ushort pid, string name, bool cable = false) => Frame(vendor, pid, name, cable, cable ? Ping.None : Ping.Before, title: true);

            yield return Air(CompX, 0xF505, "VXE Dragonfly R1");
            yield return Wire(CompX, 0xF506, "VXE Dragonfly R1");
            yield return Air(CompX, 0xFB56, "VGN F2");
            yield return Wire(CompX, 0xFB57, "VGN F2");
            yield return Air(CompX, 0xFB49, "VGN F2 Ultra+");
            yield return Any(CompX, 0xF503, "VGN");
            yield return Air(Atk, 0x104D, "VXE MAD R");
            yield return Air(Atk, 0x1040, "VXE MAD R");
            yield return Wire(Atk, 0x103F, "VXE MAD R");
            foreach (ushort pid in new ushort[] { 0x101A, 0x101B, 0x10C9, 0x1278, 0x11D9 }) yield return Any(Atk, pid, "ATK");
            yield return Frame(Atk, 0x11FE, "ATK A9 Ultra Max 2.0", false, Ping.None);
            yield return Wire(Atk, 0x11B6, "ATK A9 Ultimate");
            yield return Wire(Atk, 0x1017, "ATK X1 Pro Max");
            yield return Wire(Atk, 0x1115, "ATK A9 Plus");
            yield return Wire(Atk, 0x11E4, "ATK F1 Ultimate 2.0");
            yield return Wire(Atk, 0x128E, "ATK A9 Mini+");
            yield return Air(CompX, 0xF50D, "Lamzu Atlantis / Thorn");
            yield return Air(CompX, 0xF510, "Lamzu Atlantis / Thorn");
            yield return Wire(CompX, 0xF50F, "Lamzu Atlantis / Thorn");
            yield return Air(CompX, 0xF517, "Scyrox V8S");
            yield return Wire(CompX, 0xF515, "Scyrox V8S");
            yield return Air(CompX, 0xF5F7, "Scyrox V8 / V6");
            yield return Wire(CompX, 0xF5F6, "Scyrox V8 / V6");
            yield return Any(CompX, 0xF508, "Pulsar X2 V2");
            yield return Any(CompX, 0xF509, "Pulsar X2 V2");
            yield return Any(CompX, 0xF507, "Pulsar X2 V2", true);
            yield return Any(0x3710, 0x5406, "Pulsar");
            yield return Air(CompX, 0xF57C, "Kysona M600");
            yield return Wire(CompX, 0xF57D, "Kysona M600");
            yield return Any(CompX, 0xF5D5, "");
            yield return Any(CompX, 0xF55D, "Redragon");
            yield return Any(CompX, 0xF55E, "Redragon", true);
            yield return Any(CompX, 0xF512, "Chimera V2");
            yield return Any(CompX, 0xF527, "");
            yield return Any(CompX, 0xF524, "");
            yield return Any(CompX, 0xF52D, "");
            yield return Air(CompX, 0xFB5A, "Red Square Kiro");
            yield return Any(CompX, 0xF511, "", true);
            yield return Air(CompX, 0xF5DF, "Cougar Revenger Pro");
            yield return Air(CompX, 0xF5DC, "Cougar Revenger Pro");
            yield return Wire(CompX, 0xF5DE, "Cougar Revenger Pro");
            foreach (ushort pid in new ushort[] { 0xF54B, 0xF575, 0xF548, 0xF577 }) yield return Any(CompX, pid, "GravaStar");
            yield return Any(GWolves, 0x3854, "G-Wolves");
            yield return Wire(GWolves, 0x5618, "G-Wolves HTX Ultra");
            yield return Any(Dareu, 0x1114, "Dareu");
            yield return Air(Dareu, 0x1154, "Dareu A950 Wing");
            yield return Wire(Dareu, 0x1196, "Dareu A950 Wing");
            yield return Air(0x35BB, 0xD3FB, "HECATE G5M PRO");
            yield return Any(0x046A, 0x0330, "CHERRY XTRFY") with { Common = true };
            yield return Air(0x3770, 0x0200, "Hitscan Hyperlight");
            yield return Air(0x3770, 0x0300, "Hitscan Hyperlight");
            yield return Wire(0x3770, 0x0100, "Hitscan Hyperlight");
            foreach (var (air, wire, name) in new (ushort, ushort, string)[] { (0x2B2A, 0x2B28, "Ultralight"), (0x2B34, 0x2B29, "MG"), (0x2B35, 0x2B25, "CF") })
            {
                yield return Air(Corsair, air, "Corsair Sabre v2 Pro " + name);
                yield return Wire(Corsair, wire, "Corsair Sabre v2 Pro " + name);
            }
            // Areson: the request goes as a feature report, the answer comes on the collection beside it
            HidModel Side(ushort vendor, ushort pid, string name, bool cable, int step = 1, Ping ping = Ping.None, string group = null) =>
                Frame(vendor, pid, name, cable, ping, name == "", step, true, group);
            yield return Side(Areson, 0xFA7C, "", false, group: "FA7C");
            yield return Side(Areson, 0xFA7B, "", true, group: "FA7C");
            foreach (ushort pid in new ushort[] { 0xFA4A, 0xFA07, 0xFA08 }) yield return Side(Areson, pid, "", false, 10);
            yield return Side(Dareu, 0x1074, "Dareu EM901X / A950", false, 1, Ping.Before);
            yield return Side(Dareu, 0x1090, "Dareu EM901X / A950", true);
            yield return Side(0x3367, 0x1961, "Endgame Gear XM2we / OP1we", false, 1, Ping.Needed);
            yield return Side(0x3367, 0x1960, "Endgame Gear XM2we / OP1we", true);

            foreach (var m in PageModels()) yield return m;
        }

        const ushort GWolves = 0x33E4, Dareu = 0x260D, Areson = 0x25A7, Glorious = 0x258A, Odm = 0x373E, LamzuOwn = 0x37B0, WlMouse = 0x36A7, Mchose = 0x2023;

        static byte[] FrameOf(byte command)
        {
            var f = new byte[17];
            (f[0], f[1]) = (0x08, command);
            f[16] = (byte)(0x55 - f.Sum(b => b));
            return f;
        }

        static bool IsFrame(byte[] a, byte command) => a.Length >= 17 && a[1] == command && a[2] == 0 && a[5] is > 0 and <= 10 && (byte)a.Take(17).Sum(b => b) == 0x55;

        static HidCharge AskFrame(HidTalk t, Ping ping, int step, bool feature)
        {
            IHidPort send, listen;
            if (feature)
            {
                send = t.Ports.FirstOrDefault(p => p.Page == 0xFF02 && p.Feature >= 17);
                listen = send == null ? null : t.Ports.FirstOrDefault(p => p.Page == 0xFF01 && p.Interface == send.Interface && p.In >= 17);
            }
            else   // some mice have a second collection with longer reports, which does not take the frame
                send = listen = t.Ports.Where(p => p.Page == 0xFF02 && p.In >= 17 && p.Out >= 17).OrderBy(p => p.Out + p.In).FirstOrDefault();
            if (send == null || listen == null || t.Link(listen) is not IHidLink ear) return null;   // listening before asking: the answer waits there

            byte[] Say(byte command)
            {
                bool sent = feature ? t.Link(send, true)?.SetFeature(FrameOf(command)) == true : ear.Write(FrameOf(command));
                if (!sent) { t.Trouble = "request not taken"; return null; }
                return t.Hear(ear, 300, a => IsFrame(a, command) ? a : null);
            }
            bool? There() => Say(0x03) is byte[] a ? a[6] != 0 : null;

            if (ping == Ping.Before && There() == false) { t.Away = true; return null; }
            if (Say(0x04) is not byte[] power) return null;
            bool charging = power[5] > 1 && power[7] != 0;
            if (ping == Ping.Needed && !charging && There() != true) { t.Away = true; return null; }
            if (power[6] == 0 && !charging) { t.Away = true; return null; }   // the receiver answers for a mouse that is off
            t.Odd = power;
            return HidCharge.Of(power[6] * step, charging);
        }

        // ---- the page command ----

        static IEnumerable<HidModel> PageModels()
        {
            var found = new List<HidModel>();
            void Add(ushort vendor, string name, ushort[] air, ushort[] wire, bool old = false, bool title = false)
            {
                foreach (ushort pid in air.Concat(wire).Distinct())
                {
                    bool cable = wire.Contains(pid);
                    // on their cable these three want address 0, all the rest address 2
                    byte whom = vendor == Odm && (pid is 0x006A or 0x0032 or 0x0054) ? (byte)0 : (byte)2;
                    byte[] ask = old ? new byte[] { 0, 0, 0x02, 0x8F, (byte)(cable ? 0 : 1) } : new byte[] { 0, 0, 0, whom, 2, 0, 0x83 };
                    found.Add(new HidModel(vendor, pid, name, title ? $"{vendor:X4}:{pid:X4}" : name, DeviceKind.Mouse, cable, -1, 0, 0, null, null)
                    { ByTitle = title, Common = vendor is Glorious or Odm, Talk = t => AskPage(t, ask, old, vendor == Glorious) });
                }
            }
            ushort[] A(params int[] ids) => ids.Select(i => (ushort)i).ToArray();

            foreach (var (name, air, wire) in new (string, int, int)[]
            {
                ("Model O", 0x2022, 0x2011), ("Model O-", 0x2024, 0x2013), ("Model D", 0x2023, 0x2012), ("Model D-", 0x2025, 0x2014), ("Model O PRO", 0x2027, 0x2015),
                ("Series One PRO", 0x2031, 0x2018), ("Model O 2 PRO", 0x2033, 0x2019), ("Model D 2 PRO", 0x2034, 0x201A), ("Series 2 PRO", 0x2039, 0x201D),
                ("Model O 2 PRO 8K", 0x2035, 0x201B), ("Model D 2 PRO 8K", 0x2036, 0x201C),
            }) Add(Glorious, "Glorious " + name, A(air), A(wire));

            Add(Odm, "LAMZU Maya X", A(0x1D, 0x1E), A(0x1C));
            Add(LamzuOwn, "LAMZU Maya X", A(0x3B), A(0x3A, 0x44));
            Add(Odm, "LAMZU Maya X V2", A(0x16), A());
            Add(LamzuOwn, "LAMZU Maya X V2", A(), A(0x1F));
            Add(LamzuOwn, "LAMZU Tachi", A(0x0B, 0x0C), A(0x05));
            Add(LamzuOwn, "LAMZU Tachi Lite", A(0x1E), A(0x1C));
            Add(LamzuOwn, "LAMZU Inca", A(0x0F, 0x10), A(0x09));
            Add(LamzuOwn, "LAMZU Inca V2", A(), A(0x5A));
            Add(LamzuOwn, "LAMZU Maya", A(0x13, 0x15), A(0x11, 0x3C, 0x50));
            Add(LamzuOwn, "LAMZU Maya M", A(), A(0x2C, 0x52));
            Add(LamzuOwn, "LAMZU Paro", A(0x0D, 0x0E), A(0x07));
            Add(LamzuOwn, "LAMZU Thorn", A(0x19, 0x1B), A(0x17));
            Add(LamzuOwn, "LAMZU Thorn V2", A(0x23, 0x32), A(0x21, 0x30, 0x40));
            Add(LamzuOwn, "LAMZU Atlantis OG Champion", A(0x27), A(0x25));
            Add(LamzuOwn, "LAMZU Atlantis Mini", A(0x2B, 0x2A), A(0x28));
            Add(LamzuOwn, "LAMZU Orcus", A(), A(0x42));
            Add(LamzuOwn, "LAMZU Orcus V2", A(), A(0x56));
            Add(LamzuOwn, "LAMZU Mini", A(0x54), A(0x46));
            Add(LamzuOwn, "LAMZU", A(0x01, 0x03, 0x2E, 0x36, 0x48), A(), title: true);

            Add(Odm, "Arbiter Studio Akitsu", A(0x0A), A(0x09));
            Add(Odm, "Arbiter Studio Akitsu 3950", A(0x39), A(0x38));
            Add(Odm, "Arbiter Studio Akitsu Medium 3950", A(0x67), A(0x66));
            Add(Odm, "Attack Shark R5 Ultra", A(0x47), A(0x46));
            Add(Odm, "Attack Shark R6", A(0x22), A(0x21));
            Add(Odm, "Attack Shark R8", A(0x3B), A(0x3A));
            Add(Odm, "CRDRAKO KO-ONE", A(0x6B), A(0x6A));
            Add(Odm, "LunaFury LUNA33", A(0x33), A(0x32));
            Add(Odm, "LunaFury TYPE33", A(0x84), A(0x54));

            foreach (var (name, air, wire) in new (string, int, int)[]
            {
                ("Beast X", 0xA883, 0xA884), ("Beast X Pro", 0xA870, 0xA871), ("Beast X Mini", 0xA885, 0xA886), ("Beast X Mini Pro", 0xA868, 0xA869), ("Beast X Max", 0xA880, 0xA881),
                ("Beast X V2", 0xA856, 0xA857), ("Beast G", 0xA860, 0xA861), ("Beast Miao", 0xA866, 0xA867), ("Strider", 0xA872, 0xA873), ("Ying", 0xA874, 0xA875), ("Sword X", 0xA878, 0xA879),
            }) Add(WlMouse, "WLmouse " + name, A(air), A(wire));
            Add(WlMouse, "WLmouse Huan / Huan M", A(0xA863), A(0xA864, 0xA859));
            Add(WlMouse, "WLmouse", A(0xA882), A(), title: true);
            Add(Mchose, "MCHOSE A5 Pro / Pro Max", A(0xF013, 0xF015), A(0xF019, 0xF017));

            Add(GWolves, "G-Wolves HTM Plus", A(), A(0x3808));
            Add(GWolves, "G-Wolves", A(0x3817), A(), title: true);
            Add(GWolves, "G-Wolves HSK Pro 2.0", A(0x6817), A(0x6808));
            Add(GWolves, "G-Wolves HTXU", A(0x5617), A(0x5608));
            Add(GWolves, "G-Wolves Fenrir Pro", A(0x3617), A(0x3608));
            foreach (var (name, air, wire) in new (string, int[], int)[]
            {
                ("Fenrir", new[] { 0x3517 }, 0x3508), ("Fenrir Max", new[] { 0x3717 }, 0x3708), ("VUK", new[] { 0x3917 }, 0x3908), ("HTX Mini", new[] { 0x2717 }, 0x2708),
                ("HTX", new[] { 0x5717, 0x5707 }, 0x5708), ("HTX ACE", new[] { 0x5703 }, 0x5704), ("HTS Plus", new[] { 0x5417, 0x5407 }, 0x5408), ("HTS Plus ACE", new[] { 0x5403 }, 0x5404),
                ("HTS Ultra", new[] { 0x5317 }, 0x5308), ("HSK Pro", new[] { 0x5817, 0x5807 }, 0x5808), ("HSK Pro ACE", new[] { 0x5803 }, 0x5804), ("HSK Plus", new[] { 0x5917, 0x5907 }, 0x5908),
                ("HSK Plus ACE", new[] { 0x5903 }, 0x5904), ("HSK Lite", new[] { 0x7203 }, 0x7204), ("HTR", new[] { 0x7713 }, 0x7704), ("HTR Pro", new[] { 0x7717 }, 0x7708),
                ("HT-S2", new[] { 0x7913 }, 0x7904), ("HT-S2 Pro", new[] { 0x7917 }, 0x7908),
            }) Add(GWolves, "G-Wolves " + name, A(air), A(wire), old: true);
            return found;
        }

        /// <summary>Request and answer share one report: what comes back is the request until the mouse has replied.</summary>
        static HidCharge AskPage(HidTalk t, byte[] ask, bool old, bool vendorPage)
        {
            const byte done = 0xA1, noMouse = 0xA4, asleep = 0x02;
            var port = t.Ports.FirstOrDefault(p => p.Feature == 65 && (!vendorPage || p.Page >= 0xFF00));
            if (t.Link(port, true) is not IHidLink link) return null;
            int head = old ? 2 : 5, at = old ? 5 : 7;   // where the answer names its command, where the level begins
            for (int sent = 0; sent < 2 && !t.Over; sent++)
            {
                if (!link.SetFeature((byte[])ask.Clone())) { t.Trouble = "request not taken"; return null; }
                for (int look = 0; look < 5 && !t.Over; look++)
                {
                    t.Pause(60);
                    if (link.GetFeature(0) is not byte[] a) { t.Trouble = "no answer"; return null; }
                    t.Trouble = "no answer";
                    if (a.Length < at + 2 || a[0] != 0 || a[head] != ask[head] || a[head + 1] != ask[head + 1]) continue;
                    if (a[1] is noMouse or asleep) { t.Away = true; return null; }
                    if (a[1] != done || !old && a[4] < 2) continue;
                    byte state = a[at], level = a[at + 1];
                    if (level == 0 && state != 1) { t.Away = true; continue; }   // said for a mouse that is off, and by some before it has answered
                    if (HidCharge.Of(level, state == 1) is HidCharge c) return c;
                    t.Odd = a;
                }
            }
            return null;
        }
    }
}
