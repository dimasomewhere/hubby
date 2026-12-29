using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>HyperX, Logitech, Corsair, ASUS, Razer. Recorded answers where their owners have published some, the rest made by the description.</summary>
        static void BrandChecks(Action<string, bool> check)
        {
            const ushort hp = 0x03F0, kingston = 0x0951, logi = 0x046D, corsair = 0x1B1C, asus = 0x0B05, razer = 0x1532;
            string Long(string hex, int length = 64) => hex + string.Concat(Enumerable.Repeat(" 00", Math.Max(0, length - hex.Split(' ').Length)));
            FakeHid One(ushort vendor, ushort pid, ushort page, ushort usage, int mi, int size, params (string Ask, string Answer)[] script)
            {
                var h = new FakeHid();
                var p = new FakeHid.Port { Vendor = vendor, Product = pid, Page = page, Usage = usage, Interface = mi, In = size, Out = size, Title = "Receiver" };
                foreach (var (ask, answer) in script) p.Script.Add((ask, Long(answer, size)));
                h.Ports.Add(p);
                return h;
            }
            FakeHid Report(ushort vendor, ushort pid, ushort page, int mi, int size, params (string Ask, string Answer)[] script)
            {
                var h = One(vendor, pid, page, 1, mi, size, script);
                (h.Ports[0].In, h.Ports[0].Out, h.Ports[0].Feature) = (0, 0, size);
                return h;
            }

            // HyperX
            check("charge, HyperX: Cloud III S as its owner recorded it", One(hp, 0x06BE, 0x01C0, 1, 3, 64, ("0C 02 03 01 00 02", "0C 02 03 01 00 02 02"), ("0C 02 03 01 00 06", "0C 02 03 01 00 06 27 0E B8"), ("0C 02 03 01 00 48", "0C 02 03 01 00 48 00")).Read() == "HyperX Cloud III S Wireless 39");
            check("charge, HyperX: Cloud Alpha, on and off", One(hp, 0x098D, 0xFF00, 1, 0, 64, ("21 BB 03", "21 BB 03 02"), ("21 BB 0C", "21 BB 0C 01"), ("21 BB 0B", "21 BB 0B 50")).Read() == "HyperX Cloud Alpha Wireless 80+"
                && One(hp, 0x098D, 0xFF00, 1, 0, 64, ("21 BB 03", "21 BB 03 01"), ("21 BB 0B", "21 BB 0B 50")).Read() == "");
            check("charge, HyperX: Cloud II, Flight S and III", One(hp, 0x0696, 0xFF90, 0x0303, 0, 52, ("06 FF BB 02", "06 FF BB 02 00 00 00 4B"), ("06 FF BB 03", "06 FF BB 03 01")).Read() == "HyperX Cloud II Wireless 75+"
                && One(kingston, 0x16EA, 0xFF00, 1, 0, 62, ("06 00 02 00 9A 00 00 68 4A 8E 0A 00 00 00 BB 02", "0B 00 BB 02 00 00 00 3C"), ("06 00 02 00 9A 00 00 68 4A 8E 0A 00 00 00 BB 03", "0B 00 BB 03 00")).Read() == "HyperX Cloud Flight S 60"
                && One(hp, 0x05B7, 0xFF00, 1, 0, 62, ("66 82", "66 82 01"), ("66 8A", "66 8A 00"), ("66 89", "66 89 0F 10 42")).Read() == "HyperX Cloud III Wireless 66" && One(hp, 0x05B7, 0xFF00, 1, 0, 62, ("66 82", "66 82 00")).Read() == "");
            check("charge, HyperX: Cloud Flight by its voltage, none on the charger", One(kingston, 0x16C4, 0xFF00, 1, 0, 20, ("21 FF 05", "21 FF 05 0F A0")).Read() == "HyperX Cloud Flight 100" && One(kingston, 0x16C4, 0xFF00, 1, 0, 20, ("21 FF 05", "21 FF 05 10 20")).Read() == "");
            check("charge, HyperX: Cloud Alpha 2", One(hp, 0x08BE, 0xFF13, 0xFF00, 0, 64, ("52 01", "53 01 01"), ("50 02", "51 02 55 01")).Read() == "HyperX Cloud Alpha 2 Wireless 85+" && One(hp, 0x08BE, 0xFF13, 0xFF00, 0, 64, ("52 01", "53 01 00"), ("50 02", "51 02 55 01")).Read() == "");
            var haste = One(hp, 0x0F98, 0xFF00, 1, 1, 64, ("52 01", "53 01 01"), ("50 02", "51 02 28 00"));
            string first = haste.Read(), jump;
            haste.Ports[0].Script[1] = ("50 02", Long("51 02 46 00")); jump = haste.After(61);
            check("charge, HyperX: Haste 2 is believed when it says nearly the same a minute later", first == "" && jump == "" && haste.After(61) == "HyperX Pulsefire Haste 2 Wireless 70" && haste.Told.Count == 0);
            check("charge, HyperX: Haste and Dart, awake and asleep", One(hp, 0x028E, 0xFF00, 1, 2, 65, ("00 46", "00 46 00 00 01 01"), ("00 51", "00 51 00 00 04 4D 00")).Read() == "HyperX Pulsefire Haste Wireless 77" && One(kingston, 0x16E1, 0xFF00, 1, 2, 65, ("00 46", "00 46 00 00 01 00"), ("00 51", "00 51 00 00 04 4D 00")).Read() == "");
            check("charge, HyperX: Stinger Core by its voltage; an old answer is none", Report(hp, 0x0A93, 0xFF00, 3, 64, ("FF 07 00 FD 04 00", "FF 0F 05 FE 04 00 00 02 82 03 05 01 0F"), ("FF 07 00 FD 04 0C", "FF 12 05 FE 04 0C F1 02 01 03 0F C9 0E")).Read() == "HyperX Cloud Stinger Core Wireless 50"
                && Report(hp, 0x0A93, 0xFF00, 3, 64, ("FF 07 00 FD 04 00", "FF 01 00 FE 04 00 00 02 82 03 05 01 0F")).Read() == "");

            // Logitech
            var g = One(logi, 0x0AB5, 0xFF43, 0x0202, 3, 20, ("11 FF 08 0A", "11 FF 08 0A 0F 0A 01"));
            check("charge, Logitech: a headset by its voltage", g.Read() == "Logitech G633 / G635 / G733 / G933 / G935 60");
            g = One(logi, 0x0AB5, 0xFF43, 0x0202, 3, 20, ("11 FF 08 0A", "11 FF 08 0A 0F 0A 01")); g.Reader.GHubRuns = () => true;
            check("charge, Logitech: nothing is sent while G HUB runs", g.Read() == "" && g.Ports[0].Asked.Count == 0);
            check("charge, Logitech: the G435 is not asked like the others", HidBattery.Models.All(m => m.Vendor != logi || m.Product != 0x0ACB));
            FakeHid Plus(params (string, string)[] script)
            {
                var h = new FakeHid();
                var big = new FakeHid.Port { Vendor = logi, Product = 0xC539, Page = 0xFF00, Usage = 2, Interface = 2, In = 20, Out = 20 };
                var little = new FakeHid.Port { Vendor = logi, Product = 0xC539, Page = 0xFF00, Usage = 1, Interface = 2, In = 7, Out = 7, Beside = big };
                foreach (var (ask, answer) in script) (ask.StartsWith("10") ? little : big).Script.Add((ask, Long(answer, 20)));
                h.Ports.Add(little); h.Ports.Add(big);
                return h;
            }
            var mouse = Plus(("10 01 00 1C 00 00 5B", "11 01 00 1C 04 02 5B"), ("11 01 00 0C 00 05", "11 01 00 0C 03"), ("11 01 03 0C", "11 01 03 0C 04"), ("11 01 03 1C 00", "11 01 03 1C 47 35 30 32"), ("11 01 03 2C", "11 01 03 2C 03"),
                ("11 01 00 0C 10 04", "11 01 00 0C 06"), ("11 01 06 1C", "11 01 06 1C 48 04 00"), ("10 02 00 1C 00 00 5C", "10 02 8F 00 1C 08 00"));
            check("charge, Logitech: a mouse behind its receiver says its name and its charge", mouse.Read() == "Logitech G502 72" && mouse.Reader.Read()[0].Kind == DeviceKind.Mouse);
            int asked = mouse.Ports[1].Asked.Count;
            check("charge, Logitech: where its charge is, is asked once", mouse.After(61) == "Logitech G502 72" && mouse.Ports[1].Asked.Count == asked + 1);
            // another device in the same place of the receiver
            void Now(string ask, string answer) { var s = mouse.Ports[1].Script; s.RemoveAll(l => l.Ask == ask); if (answer != null) s.Insert(0, (ask, Long(answer, 20))); }
            int Told() => mouse.Ports[1].Asked.Count;
            Now("11 01 03 1C 00", "11 01 03 1C 47 33 30 35"); asked = Told();
            string soon = mouse.After(61), later = mouse.After(480);
            check("charge, Logitech: another mouse in the same place gets its own name within ten minutes, and the old one goes", soon == "Logitech G502 72" && later == "Logitech G305 72" && Told() > asked + 5);
            Now("11 01 06 1C", null); Now("11 01 00 0C 10 04", "11 01 00 0C 07"); Now("11 01 07 1C", "11 01 07 1C 32 04 00");
            mouse.After(61);
            check("charge, Logitech: if its charge is not where it was, it is looked for anew", mouse.After(61) == "Logitech G305 50");
            Now("11 01 00 0C 10 04", "11 01 00 0C 00"); foreach (string f in new[] { "10 00", "10 01", "1F 20" }) Now("11 01 00 0C " + f, "11 01 00 0C 00");
            mouse.After(660); mouse.After(301);
            string none = mouse.Read(); Now("11 01 00 0C 10 04", "11 01 00 0C 07");
            check("charge, Logitech: one without a charge does not close the place for the next one", none == "" && mouse.After(660) == "Logitech G305 50");
            Now("11 01 00 0C 00 05", null);
            check("charge, Logitech: a question that is not answered does not lose what is known", mouse.After(660) == "Logitech G305 50" && mouse.After(61) == "Logitech G305 50");

            check("charge, Logitech: steps, full, voltage", HidBattery.PlusLevel(0x1004, new byte[] { 0, 4, 1 })?.ToString() == new HidCharge(50, true).ToString() && HidBattery.PlusLevel(0x1000, new byte[] { 0, 0, 3 })?.Percent == 100
                && HidBattery.PlusLevel(0x1001, new byte[] { 0x0E, 0xE3, 0 })?.Percent == 50 && HidBattery.PlusLevel(0x1F20, new byte[] { 0x0E, 0xE3, 0 }) == null && HidBattery.PlusLevel(0x1000, new byte[] { 0, 0, 0 }) == null);
            check("charge, Logitech: a headset over the bridge of its receiver, and without it", One(logi, 0x0AF7, 0xFFA0, 1, 3, 64, ("51 05 00 00 06 00 03", "51 06 00 00 06 05 00 01"), ("51 0A 00 05 16 00 05 00 00 06 01 04", "51 0B 00 05 10 00 06 00 00 06 04 00 01"), ("51 08 00 05 16 00 03 00 04 06", "51 0B 00 05 10 00 06 00 04 06 55 55 01")).Read() == "Logitech G PRO X 2 LIGHTSPEED 85+"
                && One(logi, 0x0AF7, 0xFFA0, 1, 3, 64, ("51 05 00 00 06 00 03", "51 06 00 00 06 05 00 01"), ("51 0A 00 05 16", "51 05 00 FF 05 16 05")).Read() == "");
            check("charge, ASTRO A50: only while its headset is there", One(0x9886, 0x002C, 0xFF32, 0x74, 5, 64, ("02 54", "02 02 01 02"), ("02 7C", "02 02 01 D0")).Read() == "ASTRO A50 Gen 4 80+" && One(0x9886, 0x002C, 0xFF32, 0x74, 5, 64, ("02 54", "02 02 01 00"), ("02 7C", "02 02 01 D0")).Read() == "");

            // Corsair
            var dark = One(corsair, 0x1BDC, 0xFF42, 1, 1, 65, ("00 08 02 36", "00 00 02 00 02 00"), ("00 09 02 0F", "00 01 02 00 AC 03"), ("00 09 02 10", "00 01 02 00 02"), ("00 09 02 12", "00 01 02 00 7E 1B"));
            check("charge, Corsair: a mouse behind a shared receiver, as recorded", dark.Read() == "Corsair Dark Core RGB Pro SE 94" && dark.Ports[0].Asked.All(a => a[2] == 2));
            check("charge, Corsair: a keyboard keeps its kind", One(corsair, 0x1B62, 0xFF42, 1, 1, 65, ("00 08 02 36", "00 00 02 00 02 00"), ("00 09 02 0F", "00 01 02 00 E8 03"), ("00 09 02 10", "00 01 02 00 03"), ("00 09 02 12", "00 01 02 00 6E 1B")).Reader.Read() is [{ Name: "Corsair K57 RGB Wireless", Percent: 100, Charging: false, Kind: DeviceKind.Keyboard }]);
            check("charge, Corsair: a receiver with nobody there", One(corsair, 0x1BDC, 0xFF42, 1, 1, 65, ("00 08 02 36", "00 00 02 00 00 00")).Read() == "");
            check("charge, Corsair: 100 on the cable counts only when it says it is charged", One(corsair, 0x1B4C, 0xFF42, 1, 1, 65, ("00 08 02 0F", "00 00 02 00 E8 03"), ("00 08 02 10", "00 00 02 00 01")).Read() == "" && One(corsair, 0x1B4C, 0xFF42, 1, 1, 65, ("00 08 02 0F", "00 00 02 00 1C 02"), ("00 08 02 10", "00 00 02 00 01")).Read() == "Corsair Ironclaw RGB Wireless 54+");
            check("charge, Corsair: headsets", One(corsair, 0x0A14, 0xFFC5, 1, 3, 64, ("C9 64", "64 00 C6 00 01")).Read() == "Corsair Void / HS70 70" && One(corsair, 0x0A64, 0xFF42, 1, 3, 64, ("02 09 02 0F", "01 01 02 00 69 03"), ("02 09 02 10", "01 01 02 00 01")).Read() == "Corsair Virtuoso / XT / SE 87+"
                && One(corsair, 0x2A08, 0xFF42, 1, 4, 65, ("00 02 09 02 0F", "00 01 01 02 00 69 03")).Read() == "Corsair Void / Virtuoso / HS80 MAX Wireless 87");

            // ASUS
            check("charge, ASUS: a mouse, a keyboard, quarters", One(asus, 0x1A72, 0xFF01, 1, 0, 65, ("00 12 07", "00 12 07 00 00 4B 02 14 00 00 01")).Read() == "ROG Gladius III Wireless AimPoint 75+" && One(asus, 0x1A85, 0xFF00, 1, 1, 65, ("00 12 01", "00 12 01 00 00 00 53")).Read() == "ROG Azoth 83"
                && One(asus, 0x18E5, 0xFF01, 1, 0, 65, ("00 12 07", "00 12 07 00 00 03 02 01")).Read() == "ROG Chakram 75" && One(asus, 0x18B4, 0xFF01, 1, 1, 65, ("00 12 07", "00 12 07 00 00 02 01 03 00 00 01")).Read() == "ROG Strix Carry 75");
            check("charge, ASUS: asleep is not empty", One(asus, 0x1A72, 0xFF01, 1, 0, 65, ("00 12 07", "00 FF AA")).Read() == "" && One(asus, 0x1A72, 0xFF01, 1, 0, 65, ("00 12 07", "00 12 07 00 00 00 02 14")).Read() == "");
            var omni = One(asus, 0x1ACE, 0xFF02, 1, 2, 64, ("01 A0 00", "01 A0 00 02 00 06 1B 02 04 65 1B 03 05"));
            omni.Ports.Add(One(asus, 0x1ACE, 0xFF00, 1, 2, 64, ("02 12 01", "02 12 01 00 00 00 0A 02 00 00 00 5F")).Ports[0]);
            omni.Ports.Add(One(asus, 0x1ACE, 0xFF01, 1, 2, 64, ("03 12 07", "03 12 07 00 00 35")).Ports[0]);
            check("charge, ASUS: a keyboard and a mouse on one receiver", omni.Read() == "ROG Falchion RX Low Profile 95, ROG Harpe Ace Mini 53");
            omni.Ports.Add(One(asus, 0x1B63, 0xFF01, 1, 0, 65, ("00 12 07", "00 12 07 00 00 36 02 14 00 00 01")).Ports[0]);
            check("charge, ASUS: the same mouse on its cable is one line", omni.After(61).Split(", ").Length == 2 && omni.Read().Contains("ROG Harpe Ace Mini 54+"));

            // Razer
            string R(string head, string sum) => Long(head, 62) + " " + sum + " 00";
            check("charge, Razer: a Kraken V4 as recorded, and a wrong sum", One(razer, 0x056C, 0xFF14, 1, 0, 64, ("02 00 60 00 00 00 04 00 00 80 21", R("02 02 60 00 00 00 05 00 80 80 21 01 01 2C", "6A")), ("02 00 60 00 00 00 04 00 00 80 2A", R("02 02 60 00 00 00 05 00 80 80 2A 01 01 01", "4C"))).Read() == "Razer Kraken V4 44+"
                && One(razer, 0x056C, 0xFF14, 1, 0, 64, ("02 00 60 00 00 00 04 00 00 80 21", R("02 02 60 00 00 00 05 00 80 80 21 01 01 2C", "6B"))).Read() == "");
            check("charge, Razer: BlackShark V3 X and V2 Pro 2020; an old answer is none", Report(razer, 0x057D, 0xFF82, 0, 64, ("07 00 40 00 00 00 02 07 80", "07 02 40 00 00 00 02 07 80 00 49"), ("07 00 44 00 00 00 02 07 84", "07 02 44 00 00 00 02 07 84 00 01")).Read() == "Razer BlackShark V3 X HyperSpeed 73+"
                && Report(razer, 0x0528, 0xFF00, 0, 64, ("FF 0A 00 FD 04 12 F1 02 05", "FF 0F 05 FE 12 04 1F 08 05 03 05 01 0E C0 32")).Read() == "Razer BlackShark V2 Pro (2020) 50" && Report(razer, 0x0528, 0xFF00, 0, 64, ("FF 0A", "FF 01 00 FE 12 04 1F 08 05 03 05 01 0E C0 32")).Read() == "");
            check("charge, Razer: those that need another mode or lose their connection are not asked", new ushort[] { 0x0555, 0x053A, 0x057A, 0x0577 }.All(p => HidBattery.Models.All(m => m.Vendor != razer || m.Product != p)));
        }
    }
}
