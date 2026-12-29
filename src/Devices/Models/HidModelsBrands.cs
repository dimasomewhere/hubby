using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>HyperX, Logitech, Corsair, ASUS and the headsets of Razer (its mice and keyboards are in BatteryService). See docs/hid-charge.md for where the requests are known from.</summary>
    internal sealed partial class HidBattery
    {
        const ushort Hp = 0x03F0, Kingston = 0x0951, Logitech = 0x046D, Astro = 0x9886, Corsair = 0x1B1C, Asus = 0x0B05, Razer = 0x1532;

        /// <summary>A model with its numbers: through the receiver, on the cable.</summary>
        static IEnumerable<HidModel> Row(ushort vendor, DeviceKind kind, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) =>
            air.Select(p => (Pid: p, Cable: false)).Concat(wire.Select(p => (Pid: p, Cable: true)))
               .Select(p => new HidModel(vendor, (ushort)p.Pid, name, name, kind, p.Cable, -1, 0, 0, null, null) { Talk = talk });

        static int[] Ids(params int[] ids) => ids;
        static int[] None => Array.Empty<int>();

        static IEnumerable<HidModel> BrandModels() => HyperXModels().Concat(LogitechModels()).Concat(CorsairModels()).Concat(AsusModels()).Concat(RazerHeadsets());

        /// <summary>From millivolts, in a straight line between the points of a table that begins at the top.</summary>
        static HidCharge Volts(int mv, bool charging, params (int Mv, int Percent)[] table)
        {
            if (mv >= table[0].Mv) return HidCharge.Of(100, charging);
            for (int i = 1; i < table.Length; i++)
                if (mv >= table[i].Mv)
                {
                    var (hi, lo) = (table[i - 1], table[i]);
                    return HidCharge.Of(lo.Percent + (mv - lo.Mv) * (hi.Percent - lo.Percent) / (hi.Mv - lo.Mv), charging);
                }
            return null;
        }

        static bool Any(IHidPort p) => true;
        static Func<IHidPort, bool> At(ushort page, ushort usage, int mi = -1) => p => p.Page == page && p.Usage == usage && (mi < 0 || p.Interface == mi);
        static bool Whole64(IHidPort p) => p.Page >= 0xFF00 && p.In == 64 && p.Out == 64;

        // ---- HyperX ----

        static IEnumerable<HidModel> HyperXModels()
        {
            IEnumerable<HidModel> Ears(ushort vendor, string name, int[] pids, Func<HidTalk, HidCharge> talk) => Row(vendor, DeviceKind.Headphones, "HyperX " + name, pids, None, talk);
            IEnumerable<HidModel> Mice(ushort vendor, string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Row(vendor, DeviceKind.Mouse, "HyperX " + name, air, wire, talk);
            return new[]
            {
                Ears(Hp, "Cloud Alpha Wireless", Ids(0x098D, 0x1743, 0x1765), CloudAlpha),
                Ears(Hp, "Cloud II Wireless", Ids(0x0696, 0x018B), CloudII),
                Ears(Hp, "Cloud Stinger 2 Wireless", Ids(0x0D93), CloudII),
                Ears(Kingston, "Cloud II Wireless", Ids(0x1718), CloudFlightS),
                Ears(Kingston, "Cloud Flight S", Ids(0x16EA, 0x16EB), CloudFlightS),
                Ears(Hp, "Cloud II Core Wireless", Ids(0x069F, 0x0995), CloudIII),
                Ears(Hp, "Cloud III Wireless", Ids(0x05B7, 0x0C9D), CloudIII),
                Ears(Hp, "Cloud III S Wireless", Ids(0x06BE, 0x02CC), CloudIIIS),
                Ears(Hp, "Cloud Alpha 2 Wireless", Ids(0x08BE), t => Universal(t, At(0xFF13, 0xFF00), true)),
                Ears(Kingston, "Cloud Flight", Ids(0x16C4, 0x1723, 0x1749), CloudFlight),
                Ears(Hp, "Cloud Flight", Ids(0x0E90), CloudFlight),
                Ears(Hp, "Cloud Stinger Core Wireless", Ids(0x0A93), StingerCore),
                Ears(Kingston, "Cloud Stinger Core Wireless", Ids(0x1713), StingerCore),
                Ears(Hp, "Cloud Stinger Core Wireless DTS", Ids(0x0A8E), StingerCore),
                Mice(Hp, "Pulsefire Haste 2 Wireless", Ids(0x0F98), Ids(0x0D97), Haste2),
                Mice(Hp, "Pulsefire Haste 2 Core Wireless", Ids(0x0AB5), None, Haste2),
                Mice(Hp, "Pulsefire Haste 2 Mini", Ids(0x0DA0), None, Haste2),
                Mice(Hp, "Pulsefire Haste Wireless", Ids(0x028E), Ids(0x048E), Haste),
                Mice(Kingston, "Pulsefire Dart", Ids(0x16E1), None, Haste),
            }.SelectMany(m => m);
        }

        static HidCharge CloudAlpha(HidTalk t)
        {
            byte[] Get(byte what) => t.Say(Any, new byte[] { 0x21, 0xBB, what }, d => d.Length > 3 && d[0] == 0x21 && d[1] == 0xBB && d[2] == what);
            if (Get(0x03) is not byte[] link) return null;
            if (link[3] == 1) return t.Gone();
            bool charging = Get(0x0C) is byte[] c && c[3] == 1;
            return Get(0x0B) is byte[] level ? HidCharge.Of(level[3], charging) : null;
        }

        static HidCharge CloudII(HidTalk t)
        {
            byte[] Get(byte what) => t.Say(At(0xFF90, 0x0303), new byte[] { 0x06, 0xFF, 0xBB, what }, d => d.Length >= 8 && d[0] == 0x06 && d[1] == 0xFF && d[2] == 0xBB && d[3] == what);
            return Get(0x02) is byte[] level ? HidCharge.Of(level[7], Get(0x03) is byte[] c && c[4] == 1) : null;
        }

        static HidCharge CloudFlightS(HidTalk t)
        {
            byte[] Get(byte what)
            {
                foreach (var p in t.Ports.Where(p => p.Out >= 16)) t.Link(p)?.GetInput(0x06);   // wakes the receiver; what it says does not matter
                return t.Say(Any, new byte[] { 0x06, 0, 0x02, 0, 0x9A, 0, 0, 0x68, 0x4A, 0x8E, 0x0A, 0, 0, 0, 0xBB, what }, d => d.Length >= 8 && d[0] == 0x0B && d[2] == 0xBB && d[3] == what);
            }
            return Get(0x02) is byte[] level ? HidCharge.Of(level[7], Get(0x03) is byte[] c && c[4] == 1) : null;
        }

        static HidCharge CloudIII(HidTalk t)
        {
            // it also says these things by itself, under another number
            byte[] Get(byte what, byte itself) => t.Say(Any, new byte[] { 0x66, what }, d => d.Length > 4 && d[0] == 0x66 && (d[1] == what || d[1] == itself), 500, true);
            if (Get(0x82, 0x0B) is not byte[] link) return null;
            if (link[2] != 1) return t.Gone();
            bool charging = Get(0x8A, 0x0C) is byte[] c && c[2] == 1;
            return Get(0x89, 0x0D) is byte[] level && (level[2] | level[3]) != 0 ? HidCharge.Of(Math.Min((int)level[4], 100), charging) : null;
        }

        static HidCharge CloudIIIS(HidTalk t)
        {
            // the 01 in the fourth byte is what makes it a question
            int Get(byte what) => t.Say(p => p.In == 64 && p.Out == 64, new byte[] { 0x0C, 0x02, 0x03, 0x01, 0, what }, d => d.Length > 6 && d[0] == 0x0C && d[5] == what, 1000) is byte[] a ? a[6] : -1;
            int link = Get(0x02);
            if (link != 2) return link < 0 ? null : t.Gone();
            return HidCharge.Of(Get(0x06), Get(0x48) == 1);
        }

        /// <summary>The newer protocol of NGENUITY: the answer has the number of the request plus one.</summary>
        static HidCharge Universal(HidTalk t, Func<IHidPort, bool> where, bool link)
        {
            byte[] Get(byte what, byte part) => t.Say(where, new byte[] { what, part }, d => d.Length > 3 && d[0] == what + 1 && d[1] == part, 1000);
            if (link)
            {
                if (Get(0x52, 0x01) is not byte[] there) return null;
                if (there[2] == 0) return t.Gone();
            }
            return Get(0x50, 0x02) is byte[] a ? HidCharge.Of(a[2], a[3] == 1) : null;
        }

        static HidCharge Haste2(HidTalk t)
        {
            var now = Universal(t, Whole64, t.Product != 0x0D97);
            // just switched on it says about 40 whatever it has: a level counts when the one of a minute ago was near it
            bool sure = now != null && t.Memory.TryGetValue("level", out var before) && Math.Abs((int)before - now.Percent) <= 5;
            if (now != null) t.Memory["level"] = now.Percent; else t.Memory.Remove("level");
            return sure ? now : t.Gone();
        }

        static HidCharge Haste(HidTalk t)
        {
            byte[] Get(byte what) => t.Say(At(0xFF00, 1, 2), new byte[] { 0, what }, d => d.Length > 5 && d[0] == what && d[1] == 0 && d[2] == 0, 1000);
            if (t.Product != 0x048E)
            {
                if (Get(0x46) is not byte[] link) return null;
                if (link[3] != 1 || link[4] != 1) return t.Gone();
            }
            return Get(0x51) is byte[] a && a[4] > 0 ? HidCharge.Of(a[4], a[5] == 1) : null;
        }

        static HidCharge CloudFlight(HidTalk t)
        {
            if (t.Say(Any, new byte[] { 0x21, 0xFF, 0x05 }, d => d.Length > 4 && d[0] is not (0x64 or 0x65)) is not byte[] a) return null;
            int mv = a[3] << 8 | a[4];
            if (mv < 3000 || mv > 4107) return t.Gone();   // on the charger the voltage says nothing
            double v = mv;
            return HidCharge.Of(mv <= 3648 ? 0.00125 * v : mv > 3975 ? 100 : Math.Clamp(2.547505e-8 * v * v * v * v - 3.900299e-4 * v * v * v + 2.238321 * v * v - 5706.256 * v + 5452299.0, 0, 100), false);
        }

        static HidCharge StingerCore(HidTalk t)
        {
            var port = t.Ports.FirstOrDefault(p => p.Interface == 3 && p.Page == 0xFF00 && p.Usage == 1 && p.Feature >= 32);
            if (t.Link(port, true) is not IHidLink link) return null;
            byte[] Get(byte[] ask, Func<byte[], bool> fits)
            {
                if (!link.SetFeature(ask)) { t.Trouble = "request not taken"; return null; }
                t.Trouble = "no answer";
                for (int i = 0; i < 10; i++)
                {
                    t.Pause(20);
                    if (link.GetFeature(0xFF) is not byte[] a) return null;
                    if (a.Length > 12 && a[0] == 0xFF && !(a[1] == 1 && a[2] == 0) && fits(a)) return a;   // FF 01 00: nothing new, with the old bytes behind it
                }
                return null;
            }
            if (Get(new byte[] { 0xFF, 7, 0, 0xFD, 4, 0, 0, 2, 0x82, 3, 5, 0x29, 0x0F, 0, 0, 3, 0x68, 0x10, 0, 0 }, a => true) is not byte[] there) return null;
            if (there[11] != 1) return t.Gone();
            if (Get(new byte[] { 0xFF, 7, 0, 0xFD, 4, 0x0C, 0xF1, 2, 1, 4, 0xF0, 0x0C }, a => a[1] == 0x12 && a[2] == 5) is not byte[] b) return null;
            if (b[9] == 6) return HidCharge.Of(100, false);
            if (b[9] != 3) return t.Gone();   // charging: the voltage says nothing
            return Volts(b[11] | b[12] << 8, false, (4121, 100), (4042, 90), (3954, 80), (3905, 70), (3838, 60), (3785, 50), (3763, 40), (3738, 30), (3700, 20), (3651, 10), (3517, 0));
        }

        // ---- Logitech, while G HUB does not run ----

        static IEnumerable<HidModel> LogitechModels()
        {
            IEnumerable<HidModel> Ears(string name, int[] pids, Func<HidTalk, HidCharge> talk, int[] wire = null) => Row(Logitech, DeviceKind.Headphones, name, pids, wire ?? None, talk);
            // The G435 (0ACB) must not be listed here: its receiver tells the charge only in the mode for new firmware, without sound. See HidG435.cs.
            var ears = new[]
            {
                Ears("Logitech G533", Ids(0x0A66), t => FixedPlace(t, At(0xFF43, 0x0202, 3), 0x07, 0x01, (4200, 100), (3850, 50), (3790, 30), (3750, 20), (3680, 5), (3330, 0))),
                Ears("Logitech G535", Ids(0x0AC4), t => FixedPlace(t, At(0x0C, 1, 3), 0x05, 0x0D, (4175, 100), (3817, 50), (3766, 30), (3730, 20), (3664, 5), (3310, 0))),
                Ears("Logitech G633 / G635 / G733 / G933 / G935", Ids(0x0A5C, 0x0A89, 0x0A5B, 0x0A87, 0x0AB5, 0x0AFE, 0x0B1F), t => FixedPlace(t, At(0xFF43, 0x0202), 0x08, 0x0A, (4100, 100), (3950, 80), (3850, 60), (3750, 40), (3650, 20), (3500, 10), (3300, 5), (3150, 0))),
                Ears("Logitech G PRO / PRO X Wireless", Ids(0x0AA7, 0x0AAA, 0x0ABA, 0x0AFB, 0x0AFC), t => FixedPlace(t, At(0xFF43, 0x0202), 0x06, 0x0D, (4150, 100), (3830, 50), (3780, 30), (3740, 20), (3670, 5), (3320, 0))),
                Ears("ASTRO A50 (Gen 5) / A50 X", Ids(0x0B1C, 0x0B0B), t => t.Say(At(0xFF32, 0x74), new byte[] { 2, 0x0C, 3, 0, 6, 0x0C }, d => d.Length > 8 && d[0] == 2 && d[1] == 0x0C && d[4] == 6) is byte[] a ? HidCharge.Of(a[6], a[8] != 0) : null),
                Ears("Logitech G PRO X 2 LIGHTSPEED", Ids(0x0AF7), t => Centurion(t, new byte[] { 0x51 }, false)),
                Ears("Logitech G522 LIGHTSPEED", Ids(0x0B18), t => Centurion(t, new byte[] { 0x50, 0x23 }, false)),
                Ears("Logitech G325 LIGHTSPEED", Ids(0x0B21), t => Centurion(t, new byte[] { 0x50, 0x23 }, false)),
                Ears("Logitech G PRO X 3 LIGHTSPEED", Ids(0x0B45), t => Centurion(t, new byte[] { 0x50, 0x23 }, false)),
                Ears("ASTRO A20 X", Ids(0x0B35), t => Centurion(t, new byte[] { 0x50, 0x23 }, t.Product == 0x0B2E), Ids(0x0B2E)),
            }.SelectMany(m => m);
            HidModel Plus(int pid, bool cable) => new HidModel(Logitech, (ushort)pid, "Logitech", $"{Logitech:X4}:{pid:X4}", DeviceKind.Mouse, cable, -1, 0, 0, null, null) { Many = t => HidPlusPlus(t, !cable) };
            // Unifying, Bolt, Nano and Lightspeed receivers
            var receivers = Ids(0xC517, 0xC518, 0xC51A, 0xC51B, 0xC521, 0xC525, 0xC526, 0xC52B, 0xC52E, 0xC52F, 0xC531, 0xC532, 0xC534, 0xC535, 0xC537, 0xC539, 0xC53A, 0xC53D, 0xC53F, 0xC541, 0xC545, 0xC547, 0xC548, 0xC54D).Select(p => Plus(p, false));
            // G900, G703, G403, G903, G PRO, G502, G703 and G903 HERO, PRO X SUPERLIGHT, G502 X PLUS, G915, G915 TKL on their cable
            var cables = Ids(0xC081, 0xC082, 0xC086, 0xC087, 0xC088, 0xC08D, 0xC090, 0xC091, 0xC094, 0xC095, 0xC33E, 0xC343).Select(p => Plus(p, true));
            return ears.Concat(receivers).Concat(cables).Select(m => m with { GHub = true })
                .Concat(Row(Astro, DeviceKind.Headphones, "ASTRO A50 Gen 4", Ids(0x002C), None, AstroStation));
        }

        /// <summary>Headsets whose feature for the voltage is always at the same place.</summary>
        static HidCharge FixedPlace(HidTalk t, Func<IHidPort, bool> where, byte feature, byte function, params (int, int)[] table)
        {
            if (t.Say(where, new byte[] { 0x11, 0xFF, feature, function }, d => d.Length > 6 && d[0] == 0x11 && d[1] == 0xFF && (d[2] == feature && d[3] == function || d[2] == 0xFF)) is not byte[] a) return null;
            return a[2] == 0xFF ? t.Gone() : Volts(a[4] << 8 | a[5], a[6] == 3, table);
        }

        /// <summary>Who is at one place of a receiver, the feature for its charge and where that is, and when it was asked.</summary>
        sealed record PlusSlot(string Name, DeviceKind Kind, int Feature, byte Place, DateTime At);
        /// <summary>After this time it is asked anew: another device may have been paired in its place.</summary>
        static readonly TimeSpan PlusAgain = TimeSpan.FromMinutes(10);

        /// <summary>The features of HID++ 2.0: where the one for the charge is, is asked now and then and remembered.</summary>
        static IEnumerable<HidCharge> HidPlusPlus(HidTalk t, bool receiver)
        {
            const byte me = 0x0C;   // comes back in the answers: other programs have other numbers
            var brief = t.Ports.FirstOrDefault(p => p.Page >= 0xFF00 && p.Out == 7);
            var ample = t.Ports.FirstOrDefault(p => p.Page >= 0xFF00 && p.Out == 20 && (brief == null || p.Interface == brief.Interface));
            if (t.Link(ample) is not IHidLink big) yield break;
            var little = t.Link(brief);
            byte mark = 0x5A;

            byte[] Exchange(byte[] ask, Func<byte[], bool> fits)
            {
                var to = ask[0] == 0x10 && little != null ? little : big;
                if (to == big && ask.Length < 20) { Array.Resize(ref ask, 20); ask[0] = 0x11; }
                if (!to.Write(ask)) { t.Trouble = "request not taken"; return null; }
                t.Trouble = "no answer";
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 700 && !t.Over)
                {
                    int heard = 0;
                    foreach (var link in new[] { big, little })   // the answer may come on either
                        if (link?.Read(TimeSpan.FromMilliseconds(15)) is byte[] a) { heard++; if (a.Length > 6 && fits(a)) return a; }
                    if (heard == 0 && t.Quick) return null;
                }
                return null;
            }
            byte[] Call(byte dev, byte feature, byte function, params byte[] with)
            {
                var ask = new byte[20];
                (ask[0], ask[1], ask[2], ask[3]) = (0x11, dev, feature, (byte)(function << 4 | me));
                with.CopyTo(ask, 4);
                var a = Exchange(ask, x => x[1] == dev && (x[2] == feature && x[3] == ask[3] || x[2] is 0xFF or 0x8F && x[3] == feature && x[4] == ask[3]));
                return a != null && a[2] == feature && a.Length >= 20 ? a[4..20] : null;
            }

            // who is there, and where its charge is. Sure: it has answered, also if it has no name or no charge
            (PlusSlot, bool Sure) Meet(byte dev)
            {
                if (Call(dev, 0, 0, 0x00, 0x05) is not byte[] at) return (null, false);
                if (at[0] == 0) return (null, true);
                if (Call(dev, at[0], 0) is not byte[] length) return (null, false);
                var said = new List<byte>();
                bool whole = true;   // half a name is no sign of another device
                while (said.Count < Math.Min((int)length[0], 48))
                {
                    if (Call(dev, at[0], 1, (byte)said.Count) is not byte[] part) { whole = false; break; }
                    said.AddRange(part.Take(length[0] - said.Count));
                }
                string name = System.Text.Encoding.UTF8.GetString(said.ToArray()).Trim('\0', ' ');
                if (name.Length == 0) return (null, false);
                if (!name.StartsWith("Logitech", StringComparison.OrdinalIgnoreCase)) name = "Logitech " + name;
                var kind = Call(dev, at[0], 2) is byte[] k ? k[0] switch { 0 or 2 => DeviceKind.Keyboard, 3 or 4 or 5 => DeviceKind.Mouse, 8 => DeviceKind.Headphones, _ => DeviceKind.Other } : DeviceKind.Other;
                foreach (int id in new[] { 0x1004, 0x1000, 0x1001, 0x1F20 })
                {
                    if (Call(dev, 0, 0, (byte)(id >> 8), (byte)id) is not byte[] p) return (null, false);
                    if (p[0] != 0) return (new PlusSlot(name, kind, id, p[0], t.Now), whole);
                }
                return (new PlusSlot(name, kind, 0, 0, t.Now), whole);
            }

            foreach (byte dev in receiver ? new byte[] { 1, 2, 3, 4, 5, 6 } : new byte[] { 0xFF })
            {
                if (t.Over) yield break;
                mark++;
                byte f = 0x10 | me;
                var ping = Exchange(new byte[] { 0x10, dev, 0, f, 0, 0, mark }, x => x[1] == dev && (x[2] == 0 && x[3] == f && x[6] == mark || x[2] == 0x8F && x[3] == 0 && x[4] == f));
                string at = "slot" + dev;
                var known = t.Memory.TryGetValue(at, out var kept) ? (PlusSlot)kept : null;
                if (ping == null || ping[2] != 0)   // asleep, nobody there, or of the time before features
                {
                    if (ping != null) t.Away = true;
                    if (known != null) t.Memory[at] = known with { At = DateTime.MinValue };   // another one may come back
                    continue;
                }

                if (known == null || !(t.Now - known.At < PlusAgain))
                {
                    var (met, sure) = Meet(dev);
                    if (known != null && sure && met?.Name != known.Name) yield return HidCharge.Gone with { Name = known.Name };   // it was paired with another one
                    if (met != null && (sure || known == null)) t.Memory[at] = known = met;
                    else if (sure) { t.Memory.Remove(at); continue; }
                    else if (known == null) continue;   // otherwise what is known stays until it is heard
                }
                var (called, what, battery, where, _) = known;
                if (battery == 0) { t.Away = true; continue; }   // it has a cable and nothing to charge
                if (Call(dev, where, battery == 0x1004 ? (byte)1 : (byte)0) is not byte[] r) { t.Memory[at] = known with { At = DateTime.MinValue }; continue; }   // another device may be there now
                if (PlusLevel(battery, r) is HidCharge c) yield return c with { Name = called, Kind = what };
            }
        }

        internal static HidCharge PlusLevel(int feature, byte[] r)
        {
            int mv = r[0] << 8 | r[1];
            HidCharge Curve(bool charging) => Volts(mv, charging, (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60), (3811, 50), (3778, 40), (3751, 30), (3717, 20), (3671, 10), (3646, 5), (3579, 2), (3500, 0));
            switch (feature)
            {
                case 0x1004:   // percent, or one of four steps
                    int level = r[2] == 3 ? 100 : r[0] != 0 ? r[0] : r[1] switch { 8 => 90, 4 => 50, 2 => 20, 1 => 5, _ => -1 };
                    return HidCharge.Of(level, r[2] is 1 or 2 or 4);
                case 0x1000: return HidCharge.Of(r[0] != 0 ? r[0] : r[2] == 3 ? 100 : -1, r[2] is 1 or 2 or 4);
                case 0x1001: return (r[2] & 0x81) == 0x81 ? HidCharge.Of(100, false) : Curve((r[2] & 0x80) != 0);
                case 0x1F20: return (r[2] & 1) != 0 ? Curve((r[2] & 2) != 0) : null;
                default: return null;
            }
        }

        /// <summary>The headsets after HID++: the receiver has a bridge to them. Where the features are differs by model, so it is asked.</summary>
        static HidCharge Centurion(HidTalk t, byte[] head, bool direct)
        {
            const byte me = 0x06, send = 0x10;
            byte[] Exchange(byte[] message, Func<byte[], bool> fits)
            {
                var frame = head.Concat(new byte[] { (byte)(message.Length + 1), 0 }).Concat(message).ToArray();
                byte[] Inside(byte[] d) => d.Length > head.Length + 2 && d.AsSpan(0, head.Length).SequenceEqual(head) && d[head.Length] >= 2 && d[head.Length + 1] == 0 && d.Length >= head.Length + 1 + d[head.Length]
                    ? d[(head.Length + 2)..(head.Length + 1 + d[head.Length])] : Array.Empty<byte>();
                return t.Say(At(0xFFA0, 1), frame, d => fits(Inside(d))) is byte[] a ? Inside(a) : null;
            }
            byte[] Near(byte feature, params byte[] with) =>
                Exchange(new byte[] { feature, me }.Concat(with).ToArray(), d => d.Length > 2 && (d[0] == feature && d[1] == me || d[0] == 0xFF && d[1] == feature && d[2] == me)) is byte[] a && a[0] != 0xFF ? a[2..] : null;
            byte bridge = 0;
            byte[] Far(byte feature, params byte[] with)
            {
                var a = Exchange(new byte[] { bridge, send | me, 0, (byte)(with.Length + 3), 0, feature, me }.Concat(with).ToArray(), d =>
                    d.Length > 2 && d[0] == 0xFF && d[1] == bridge && d[2] == (send | me) || d.Length > 3 && d[0] == bridge && d[1] == 0 && d[2] == 0 && d[3] == 0   // it is not there, or has just left
                    || d.Length > 7 && d[0] == bridge && d[1] == send && d[4] == 0 && (d[5] == feature && d[6] == me || d[5] == 0xFF && d[6] == feature && d[7] == me));
                if (a == null) return null;
                if (a[0] == 0xFF || a[1] == 0) { t.Away = true; return null; }
                return a[5] == 0xFF ? null : a[7..];
            }
            Func<byte, byte[], byte[]> ask = Near;
            if (!direct)
            {
                if (Near(0, 0x00, 0x03) is not byte[] b || b.Length < 3 || b[0] == 0) return null;
                bridge = b[0];
                ask = Far;
            }
            if (ask(0, new byte[] { 0x01, 0x04 }) is not byte[] at || at.Length < 3 || at[0] == 0) return null;
            return ask(at[0], Array.Empty<byte>()) is byte[] r && r.Length > 2 ? HidCharge.Of(r[0], r[2] is 1 or 2) : null;
        }

        static HidCharge AstroStation(HidTalk t)
        {
            int Get(byte what) => t.Say(At(0xFF32, 0x74), new byte[] { 2, what }, d => d.Length > 3 && d[0] == 2, 1000) is byte[] a && a[1] == 2 ? a[3] : -1;
            int state = Get(0x54);
            if (state < 0) return null;
            if ((state & 3) == 0) return t.Gone();   // neither on the dock nor on the air: the station repeats an old level
            return Get(0x7C) is >= 0 and int b ? HidCharge.Of(b & 0x7F, (b & 0x80) != 0) : null;
        }

        // ---- Corsair ----

        static (string Name, DeviceKind Kind, int[] Pids, bool Cable)[] _corsairKnown;   // filled when asked for: the list of all models is made before the fields of this file
        static (string Name, DeviceKind Kind, int[] Pids, bool Cable)[] CorsairKnown => _corsairKnown ??= new[]
        {
            ("Dark Core RGB Pro SE", DeviceKind.Mouse, Ids(0x1B7E), true), ("Dark Core RGB Pro", DeviceKind.Mouse, Ids(0x1B80), true), ("Ironclaw RGB Wireless", DeviceKind.Mouse, Ids(0x1B4C), true),
            ("Ironclaw Wireless SE", DeviceKind.Mouse, Ids(0x2B32), true), ("Harpoon RGB Wireless", DeviceKind.Mouse, Ids(0x1B5E), true), ("Harpoon V2 Wireless", DeviceKind.Mouse, Ids(0x2B2E), true),
            ("Sabre RGB Pro Wireless", DeviceKind.Mouse, Ids(0x1B98), true), ("M65 RGB Ultra Wireless", DeviceKind.Mouse, Ids(0x1BB5, 0x1BD6), true), ("M75 Wireless", DeviceKind.Mouse, Ids(0x1BF1, 0x2B08), true),
            ("M75 Air", DeviceKind.Mouse, Ids(0x1BF2), true), ("Scimitar RGB Elite Wireless", DeviceKind.Mouse, Ids(0x1BDB), true), ("Scimitar Elite Wireless SE", DeviceKind.Mouse, Ids(0x2B22), true),
            ("Nightsabre Wireless", DeviceKind.Mouse, Ids(0x1BB8), true), ("Darkstar Wireless", DeviceKind.Mouse, Ids(0x1BB2), true), ("M55 Wireless", DeviceKind.Mouse, Ids(0x1BFB), false),
            ("K57 RGB Wireless", DeviceKind.Keyboard, Ids(0x1B6E), true), ("K100 Air Wireless", DeviceKind.Keyboard, Ids(0x1BAB), true), ("K70 Pro Mini Wireless", DeviceKind.Keyboard, Ids(0x1BB6, 0x1BD3), true),
            ("K70 Core TKL Wireless", DeviceKind.Keyboard, Ids(0x2B02), true), ("K65 Plus Wireless", DeviceKind.Keyboard, Ids(0x2B10, 0x2B11, 0x2B23), true), ("MAKR 75", DeviceKind.Keyboard, Ids(0x2B04), true),
        };

        static IEnumerable<HidModel> CorsairModels()
        {
            // SLIPSTREAM receivers, some sold with one device
            foreach (var (pid, own) in new (int, string)[] { (0x1BA6, null), (0x1BDC, null), (0x2B00, null), (0x1B7F, "Dark Core RGB Pro SE"), (0x1B81, "Dark Core RGB Pro"), (0x1B65, "Harpoon RGB Wireless"),
                (0x1B66, "Ironclaw RGB Wireless"), (0x1B62, "K57 RGB Wireless"), (0x1B94, "Katar Pro Wireless"), (0x2B07, "K65 Plus Wireless") })
                yield return new HidModel(Corsair, (ushort)pid, "Corsair", $"{Corsair:X4}:{pid:X4}", own?[0] == 'K' && own[1] != 'a' ? DeviceKind.Keyboard : DeviceKind.Mouse, false, -1, 0, 0, null, null) { Many = t => Slipstream(t, own) };
            foreach (var k in CorsairKnown.Where(k => k.Cable))
                foreach (var m in Row(Corsair, k.Kind, "Corsair " + k.Name, None, k.Pids, t => BragiCharge(t, 8, true))) yield return m;

            foreach (var m in Row(Corsair, DeviceKind.Headphones, "Corsair Void / HS70", Ids(0x1B1C, 0x1B27, 0x0A14, 0x0A16, 0x0A17, 0x0A1D, 0x0A1A, 0x1B2A, 0x1B23, 0x1B29, 0x0A55, 0x0A51, 0x0A52, 0x0A38, 0x0A4F, 0x0A2B, 0x0A75, 0x0A56), None, t =>
                t.Say(At(0xFFC5, 1, 3), new byte[] { 0xC9, 0x64 }, d => d.Length > 4 && d[0] == 0x64) is not byte[] a ? null : a[4] == 0 ? t.Gone() : HidCharge.Of(a[2] & 0x7F, a[4] is 4 or 5))) yield return m;
            foreach (var m in Row(Corsair, DeviceKind.Headphones, "Corsair Void / Virtuoso / HS80 MAX Wireless", Ids(0x2A08, 0x2A02, 0x0A97, 0x2A0F, 0x2A03, 0x2A0C, 0x2A12, 0x2A05), None, CorsairHeadsetV2)) yield return m;
            foreach (var m in Row(Corsair, DeviceKind.Headphones, "Corsair Virtuoso / XT / SE", Ids(0x0A64, 0x0A3E, 0x0A40, 0x0A42, 0x0A44), Ids(0x0A62, 0x0A3D, 0x0A3F, 0x0A41, 0x0A43), CorsairHeadset)) yield return m;
            foreach (var m in Row(Corsair, DeviceKind.Headphones, "Corsair HS80 RGB Wireless", Ids(0x0A6B, 0x0A73), Ids(0x0A69), CorsairHeadset)) yield return m;
        }

        /// <summary>One property of the receiver (8), or of the device in a slot (8 + slot). -1: nobody answered, -2: refused.</summary>
        static long Bragi(HidTalk t, byte whom, byte property)
        {
            var a = t.Say(p => p.Page == 0xFF42 && p.Usage == 1 && p.Interface == 1 && p.In >= 65 && p.Out >= 65, new byte[] { 0, whom, 2, property },
                d => d.Length > 6 && d[1] == 2 && (d[0] == (whom & 7) || d[0] == whom));
            return a == null ? -1 : a[2] != 0 ? -2 : BitConverter.ToUInt32(a, 3);
        }

        /// <summary>The answer does not say what it is about, and iCUE asks on the same line: a value counts when it came twice.</summary>
        static long BragiSure(HidTalk t, byte whom, byte property, Func<long, bool> sane, int near = 0)
        {
            long before = -1;
            for (int i = 0; i < 3; i++)
            {
                long now = Bragi(t, whom, property);
                if (now < 0) return -1;
                if (!sane(now)) { before = -1; continue; }
                if (before >= 0 && Math.Abs(before - now) <= near) return now;
                before = now;
            }
            return -1;
        }

        static HidCharge BragiCharge(HidTalk t, byte whom, bool cable)
        {
            long tenths = BragiSure(t, whom, 0x0F, v => v is > 0 and <= 1000, 10);
            if (tenths < 0) return null;
            long power = BragiSure(t, whom, 0x10, v => v is >= 1 and <= 3);   // 1 charging, 3 charged
            if (cable && tenths == 1000 && power != 3) return null;   // some say 100 on the cable whatever they have
            return HidCharge.Of(Math.Max(1, tenths / 10), power == 1);
        }

        static IEnumerable<HidCharge> Slipstream(HidTalk t, string own)
        {
            long linked = Bragi(t, 8, 0x36);
            if (linked == -1) yield break;
            bool heard = false;
            for (byte slot = 1; slot < 8 && !t.Over; slot++)
            {
                if (linked >= 0 ? (linked >> slot & 1) == 0 : slot > 3) continue;
                if (BragiCharge(t, (byte)(8 + slot), false) is not HidCharge c) continue;
                long pid = BragiSure(t, (byte)(8 + slot), 0x12, v => v is > 0 and < 0xFFFF);
                var who = CorsairKnown.FirstOrDefault(k => k.Pids.Contains((int)pid));
                heard = true;
                string name = who.Name ?? own;
                yield return name == null ? c with { Name = $"Corsair {pid:X4}", Kind = DeviceKind.Other } : who.Name == null ? c with { Name = "Corsair " + name } : c with { Name = "Corsair " + name, Kind = who.Kind };
            }
            if (!heard) t.Away = true;
        }

        static HidCharge CorsairHeadset(HidTalk t)
        {
            bool wired = t.Ports[0].Product is 0x0A62 or 0x0A3D or 0x0A3F or 0x0A41 or 0x0A43 or 0x0A69;
            long Get(byte whom, byte property) => t.Say(At(0xFF42, 1, 3), new byte[] { 2, whom, 2, property }, d => d.Length > 7 && d[0] == 1 && d[1] == (whom == 9 ? 1 : 0) && d[2] == 2) is byte[] a && a[3] == 0 ? BitConverter.ToUInt32(a, 4) : -1;
            foreach (byte whom in wired ? new byte[] { 8, 9 } : new byte[] { 9 })
                if (Get(whom, 0x0F) is >= 0 and <= 1000 and long level) return HidCharge.Of(level / 10, Get(whom, 0x10) == 1);
            return t.Gone();
        }

        static HidCharge CorsairHeadsetV2(HidTalk t)
        {
            int mi = t.Product is 0x2A0C or 0x2A12 or 0x2A05 ? 3 : 4;
            bool Here(IHidPort p) => p.Interface == mi && p.Page >= 0xFF00 && p.Out >= 64;
            bool numbered = t.Ports.FirstOrDefault(Here)?.Out == 64;
            for (int i = 0; i < 3; i++)
            {
                var ask = numbered ? new byte[] { 2, 9, 2, 0x0F } : new byte[] { 0, 2, 9, 2, 0x0F };
                if (t.Say(Here, ask, d => d.Length > 7 && d[0] == 1 && d[1] == 1 && d[2] == 2) is not byte[] a) return i == 0 ? null : t.Gone();
                if ((a[4] | a[5] << 8) is > 0 and <= 1000 and int level) return HidCharge.Of(level / 10, false);
            }
            return t.Gone();
        }

        // ---- ASUS ----

        static IEnumerable<HidModel> AsusModels()
        {
            IEnumerable<HidModel> Mouse(string name, int[] air, int[] wire, int mi = 0, int at = 4, bool quarters = false) => Row(Asus, DeviceKind.Mouse, name, air, wire, t => AsusMouse(t, p => p.Page >= 0xFF00 && p.Interface == mi && p.In >= 64 && p.Out >= 64, 0, at, quarters));
            IEnumerable<HidModel> Board(string name, int[] air, int[] wire, int at = 5) => Row(Asus, DeviceKind.Keyboard, name, air, wire, t => AsusBoard(t, p => p.Page == 0xFF00 && p.Interface == 1 && p.In >= 64 && p.Out >= 64, 0, at));
            return new[]
            {
                Mouse("ROG Chakram X", Ids(0x1A1A), Ids(0x1A18)), Mouse("ROG Gladius III Wireless", Ids(0x197F), Ids(0x197D)), Mouse("ROG Gladius III Wireless AimPoint", Ids(0x1A72), Ids(0x1A70)),
                Mouse("ROG Gladius III Wireless AimPoint EVA-02", Ids(0x1B0C), Ids(0x1B0A)), Mouse("ROG Harpe Ace Aim Lab Edition", Ids(0x1A94), Ids(0x1A92)), Mouse("ROG Harpe Ace Extreme", None, Ids(0x1B67)),
                Mouse("ROG Harpe Ace Mini", None, Ids(0x1B63)), Mouse("ROG Harpe II Ace", None, Ids(0x1C69)), Mouse("ROG Keris Wireless AimPoint", Ids(0x1A68), Ids(0x1A66)), Mouse("ROG Keris II Ace", None, Ids(0x1B16)),
                Mouse("ROG Keris II Origin", None, Ids(0x1C0C)), Mouse("ROG Keris II Origin KJP", None, Ids(0x1D4C)), Mouse("ROG Spatha X", Ids(0x1979), Ids(0x1977)), Mouse("TUF Gaming M4 Wireless", Ids(0x19F4), None),
                Mouse("ASUS TX Gaming Mouse", Ids(0x1A8D), None), Mouse("ASUS TX Gaming Mini", Ids(0x1AF5), Ids(0x1AF3)), Mouse("TUF Gaming Mini Miku Edition", Ids(0x1C57), Ids(0x1C56)), Mouse("ASUS TX Gaming Mini Miku Edition", Ids(0x1C5A), None),
                Mouse("ASUS MD200", Ids(0x1A24), None, 2), Mouse("ASUS ProArt Mouse MD301", Ids(0x1CD3), Ids(0x1CD5), 3),
                Mouse("ROG Chakram", Ids(0x18E5), Ids(0x18E3), quarters: true), Mouse("ROG Keris Wireless", Ids(0x1960), Ids(0x195E), quarters: true), Mouse("ROG Keris Wireless EVA Edition", Ids(0x1A59), Ids(0x1A57), quarters: true),
                Mouse("ROG Pugio II", Ids(0x1908), Ids(0x1906), quarters: true), Mouse("ROG Strix Impact II Wireless", Ids(0x1949), Ids(0x1947), quarters: true), Mouse("ROG Gladius II Wireless", Ids(0x18A0), None, 2, quarters: true),
                Mouse("ROG Strix Carry", Ids(0x18B4), None, 1, 6, true),
                Board("ROG Azoth", Ids(0x1A85), Ids(0x1A83)), Board("ROG Azoth Extreme", None, Ids(0x1B3F)), Board("ROG Azoth Extreme SE", None, Ids(0x1CEF)), Board("ROG Azoth X", Ids(0x1C25), Ids(0x1C24)),
                Board("ROG Falchion", Ids(0x193E), Ids(0x193C), 10), Board("ROG Falchion RX Low Profile", None, Ids(0x1B04), 10), Board("ROG Strix Scope II 96 Wireless", None, Ids(0x1AAE)), Board("ROG Strix Scope II 96 RX Wireless", None, Ids(0x1B78)),
            }.SelectMany(m => m).Concat(new[]
            {
                new HidModel(Asus, 0x1ACE, "ROG Omni", "0B05:1ACE", DeviceKind.Mouse, false, -1, 0, 0, null, null) { Many = OmniReceiver },
                new HidModel(Asus, 0x1AD0, "ROG SpeedNova", "0B05:1AD0", DeviceKind.Mouse, false, -1, 0, 0, null, null)
                {
                    Many = t => AsusMouse(t, OmniPage(0xFF01), 3, 4, false) is HidCharge c
                        ? new[] { c with { Name = t.Ports.Any(p => p.Title?.Contains("EXTREME", StringComparison.OrdinalIgnoreCase) == true) ? "ROG Harpe II Extreme Edition 20" : "ROG Harpe II Ace" } } : Array.Empty<HidCharge>(),
                },
            });
        }

        static Func<IHidPort, bool> OmniPage(ushort page) => p => p.Page == page && p.Interface == 2 && p.In >= 64 && p.Out >= 64;

        /// <summary>The answer from its echo on; null also when the receiver says that its device is asleep.</summary>
        static byte[] AsusAsk(HidTalk t, Func<IHidPort, bool> where, byte number, byte what)
        {
            byte[] Body(byte[] d) => number == 0 ? d : d.Length > 0 && d[0] == number ? d[1..] : Array.Empty<byte>();
            bool No(byte[] b) => b.Length > 2 && (b[0] == 0xFF && b[1] == 0xAA || b[0] == 0 && b[1] == 0 && b[2] == 0);
            var link = t.Link(t.Ports.FirstOrDefault(where));
            if (link == null) return null;
            if (!link.Write(new byte[] { number, 0x12, what })) { t.Trouble = "request not taken"; return null; }
            var a = t.Hear(link, 500, r => Body(number == 0 ? HidTalk.Bare(r) : r) is var b && (No(b) || b.Length >= 12 && b[0] == 0x12 && b[1] == what) ? b : null);
            if (a == null || !No(a)) return a;
            t.Away = true;
            return null;
        }

        static HidCharge AsusMouse(HidTalk t, Func<IHidPort, bool> where, byte number, int at, bool quarters)
        {
            if (AsusAsk(t, where, number, 0x07) is not byte[] a) return null;
            bool charging = a[9] != 0 && at != 6;   // that one has cells and no charger
            if (a[at] == 0) return t.Gone();   // asleep
            return quarters ? a[at] <= 4 ? HidCharge.Of(a[at] * 25, charging) : null : HidCharge.Of(a[at], charging);
        }

        static HidCharge AsusBoard(HidTalk t, Func<IHidPort, bool> where, byte number, int at) =>
            AsusAsk(t, where, number, 0x01) is not byte[] a ? null : a[at] == 0 ? t.Gone() : HidCharge.Of(a[at], a[8] == 1);

        /// <summary>A mouse and a keyboard on one receiver, which has a list of what is paired with it.</summary>
        static IEnumerable<HidCharge> OmniReceiver(HidTalk t)
        {
            var pairs = t.Link(t.Ports.FirstOrDefault(OmniPage(0xFF02)));
            byte[] list = pairs?.Write(new byte[] { 1, 0xA0, 0 }) == true ? t.Hear(pairs, 500, d => d.Length > 4 && d[0] == 1 && (d[1] == 0xA0 && d[2] == 0 || d[1] == 0xFF && d[2] == 0xAA) ? d : null) : null;
            var slots = new List<(int Pid, byte Channel)>();
            bool told = list != null && list[1] == 0xA0;
            for (int i = 5; told && i + 3 < list.Length && (list[i] | list[i + 1]) != 0; i += 4) slots.Add((list[i] | list[i + 1] << 8, list[i + 2]));

            var board = slots.Select(s => s.Pid switch
            {
                0x1A85 => ("ROG Azoth", 5), 0x1B42 => ("ROG Azoth Extreme", 5), 0x1CF1 => ("ROG Azoth Extreme SE", 5), 0x1AB0 => ("ROG Strix Scope II 96 Wireless", 5), 0x1B7A => ("ROG Strix Scope II 96 RX Wireless", 5),
                0x1B06 => ("ROG Falchion RX Low Profile", 10), 0x1CEA => ("ROG Strix Morph 96 Wireless", 5), _ => (null, 0),
            }).FirstOrDefault(b => b.Item1 != null);
            if (board.Item1 != null && AsusBoard(t, OmniPage(0xFF00), 2, board.Item2) is HidCharge k) yield return k with { Name = board.Item1, Kind = DeviceKind.Keyboard };

            if (told && slots.All(s => s.Channel != 3)) yield break;   // no mouse
            string mouse = slots.Select(s => s.Pid switch
            {
                0x1B65 => "ROG Harpe Ace Mini", 0x1C0E => "ROG Keris II Origin", 0x1D4E => "ROG Keris II Origin KJP", 0x1A94 => "ROG Harpe Ace Aim Lab Edition", 0x1AD7 => "ROG Strix Impact III Wireless", 0x1A72 => "ROG Gladius III Wireless AimPoint",
                0x1A68 or 0x1A6A => "ROG Keris Wireless AimPoint", 0x1B1A or 0x1B18 => "ROG Keris II Ace", 0x1B68 or 0x1B69 => "ROG Harpe Ace Extreme", _ => null,
            }).FirstOrDefault(n => n != null);
            if (AsusMouse(t, OmniPage(0xFF01), 3, 4, false) is HidCharge m) yield return m with { Name = mouse ?? Loc.S("Мышь ROG", "ROG mouse") };
        }

        // ---- headsets of Razer ----
        // Missing on purpose: BlackShark V2 Pro (2023), Barracuda Pro and X have to be switched to another mode for the question, BlackShark V3 and V3 Pro lose their connection from it.

        static IEnumerable<HidModel> RazerHeadsets()
        {
            IEnumerable<HidModel> Ears(string name, int[] air, int[] wire, Func<HidTalk, HidCharge> talk) => Row(Razer, DeviceKind.Headphones, "Razer " + name, air, wire, talk);
            return new[]
            {
                Ears("BlackShark V2 HyperSpeed", Ids(0x0565), Ids(0x056E), t => RazerFrame(t, t.Product == 0x056E)),
                Ears("Kraken V4 Pro", Ids(0x0568), Ids(0x0567), t => RazerFrame(t, t.Product == 0x0567)),
                Ears("Kraken V4", Ids(0x056C), None, t => RazerFrame(t, false)),
                Ears("Kraken Kitty V3 Pro", Ids(0x0588), Ids(0x0587), t => RazerFrame(t, t.Product == 0x0587)),
                Ears("BlackShark V3 X HyperSpeed", Ids(0x057D), Ids(0x057C), RazerReport7),
                Ears("BlackShark V2 Pro (2020)", Ids(0x0528), None, RazerReportFF),
            }.SelectMany(m => m);
        }

        static byte Xor(byte[] a, int from, int to) { byte x = 0; for (int i = from; i < to; i++) x ^= a[i]; return x; }

        static HidCharge RazerFrame(HidTalk t, bool cable)
        {
            int Get(byte what)
            {
                var ask = new byte[64];
                byte whom = cable ? (byte)0 : (byte)0x80;
                (ask[0], ask[2], ask[6], ask[9], ask[10]) = (2, 0x60, 4, whom, what);
                ask[62] = Xor(ask, 0, 62);
                for (int i = 0; i < 2; i++)
                {
                    // 02 in place of the 01: it speaks by itself
                    var a = t.Say(p => p.Page is 0xFF14 or 0xFF00 && p.Usage == 1 && p.In == 64 && p.Out == 64, ask, d =>
                        d.Length >= 64 && d[0] == 2 && d[2] == 0x60 && d[10] == what && d[11] == 1 && (d[9] == whom || cable && d[9] == 0x80) && Xor(d, 1, 62) is byte sum && (d[62] == sum || d[62] == (sum ^ 2)), 800);
                    if (a == null) return -1;
                    if (a[1] == 2) return a[12] >= 1 && a[6] == 4 + a[12] ? a[13] : -1;
                    if (a[1] is not (1 or 3)) return -1;
                    t.Pause(50);   // busy
                }
                return -1;
            }
            int level = Get(0x21);
            if (level == 255) return t.Gone();
            if (level is < 0 or > 100) return null;
            return HidCharge.Of(level, Get(0x2A) is > 0 and < 255);
        }

        static HidCharge RazerReport7(HidTalk t)
        {
            if (t.Link(t.Ports.FirstOrDefault(p => p.Page >= 0xFF00 && p.Feature == 64), true) is not IHidLink link) return null;
            int Get(byte what)
            {
                var ask = new byte[64];
                (ask[0], ask[2], ask[6], ask[7], ask[8]) = (7, (byte)(0x40 + (what & 7)), 2, 7, what);
                ask[62] = Xor(ask, 3, 61);
                if (!link.SetFeature((byte[])ask.Clone())) { t.Trouble = "request not taken"; return -1; }
                t.Trouble = "no answer";
                for (int i = 0; i < 8; i++)
                {
                    t.Pause(40);
                    if (link.GetFeature(7) is not byte[] a) return -1;
                    if (a.Length > 62 && a[1] == 2 && a[2] == ask[2] && a[6] == 2 && a[7] == 7 && a[8] == what) return a[10];
                }
                return -1;
            }
            int level = Get(0x80);
            return level is 255 or 0 ? t.Gone() : level < 0 ? null : HidCharge.Of(level, Get(0x84) == 1);
        }

        static HidCharge RazerReportFF(HidTalk t)
        {
            if (t.Link(t.Ports.FirstOrDefault(p => p.Page == 0xFF00 && p.Usage == 1 && p.Feature == 64), true) is not IHidLink link) return null;
            if (!link.SetFeature(new byte[] { 0xFF, 0x0A, 0, 0xFD, 4, 0x12, 0xF1, 2, 5 })) { t.Trouble = "request not taken"; return null; }
            for (int i = 0; i < 5; i++)
            {
                t.Pause(100);
                if (link.GetFeature(0xFF) is not byte[] a || a.Length < 15 || !a.AsSpan(0, 9).SequenceEqual(new byte[] { 0xFF, 0x0F, 5, 0xFE, 0x12, 4, 0x1F, 8, 5 })) continue;
                // no voltage: no headset. With the charger in it says 80 whatever it has
                return (a[12] | a[13]) == 0 || a[11] == 9 ? t.Gone() : HidCharge.Of(a[14], false);
            }
            return t.Gone();   // the receiver keeps an old answer under another beginning
        }
    }
}
