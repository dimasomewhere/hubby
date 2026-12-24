using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>Headsets and gamepads. Answers as their owners have recorded them where there are any, see docs/hid-charge.md; the others are put together from the descriptions.</summary>
        static void HeadsetAndPadChecks(Action<string, bool> check)
        {
            string Long(string hex, int length) => hex + string.Concat(Enumerable.Repeat(" 00", Math.Max(0, length - hex.Split(' ').Length)));
            FakeHid Dev(int vendor, int pid, int page, int usage, int mi, int size, string title, int feature, params (string Ask, string Answer)[] script)
            {
                var h = new FakeHid();
                var p = new FakeHid.Port { Vendor = (ushort)vendor, Product = (ushort)pid, Page = (ushort)page, Usage = (ushort)usage, Interface = mi, In = size, Out = size, Feature = feature, Title = title };
                foreach (var (ask, answer) in script)
                    if (ask == "") p.Answers = p.Answers.Append(FakeHid.Bytes(Long(answer, size))).ToArray();
                    else p.Script.Add((ask, Long(answer, size)));
                h.Ports.Add(p);
                return h;
            }
            FakeHid Io(int vendor, int pid, int page, int usage, int mi, int size, params (string, string)[] script) => Dev(vendor, pid, page, usage, mi, size, "Headset", 0, script);
            string At(string head, int at, params int[] values)
            {
                var a = FakeHid.Bytes(Long(head, at + values.Length));
                for (int i = 0; i < values.Length; i++) a[at + i] = (byte)values[i];
                return BitConverter.ToString(a).Replace('-', ' ');
            }

            // Airoha
            const string race = "06 07 80 05 5A 03 00 D6 0C 00";
            FakeHid Max(int pid, string title, string answer) => Dev(0x3329, pid, 0xFF13, 1, 1, 62, title, 0, (race, answer));
            const string fifty = "07 10 80 05 5B 03 00 D6 0C 00 05 5D 05 00 D6 0C 00 00 33";
            check("charge, Audeze Maxwell: recorded answer; charging on its cable", Max(0x4B19, "Audeze Maxwell HID", fifty).Read() == "Audeze Maxwell 51" && Max(0x4B1A, "Audeze Maxwell", fifty).Read() == "Audeze Maxwell 51+");
            var alone = Max(0x4B19, "Audeze Maxwell Dongle", fifty);
            check("charge, Audeze Maxwell: a receiver alone is not asked, an old answer behind an empty one does not count", alone.Read() == "" && alone.Ports[0].Asked.Count == 0 && alone.Told.Count == 0
                && Max(0x4B29, "", "07 07 80 05 5B 03 00 D6 0C 00 05 5D 05 00 D6 0C 00 00 33").Read() == "" && Max(0x4B29, "", "07 07 80 05 5B 03 00 D6 0C 02").Read() == "");
            var both = Max(0x4B19, "Audeze Maxwell HID", fifty);
            both.Ports.AddRange(Max(0x4B1A, "Audeze Maxwell", fifty).Ports);
            check("charge, Audeze Maxwell: on its cable and its receiver at once it is one row", both.Read() == "Audeze Maxwell 51+");
            check("charge, Alienware AW920H as recorded; a wrong sum", Io(0x413C, 0xA515, 0xFF13, 1, 5, 62, ("06 C0 0A", "07 C0 0A 09 00 01 5F 00 00 1C 10 5F 02 06")).Read() == "Alienware AW920H 95" && Io(0x413C, 0xA515, 0xFF13, 1, 5, 62, ("06 C0 0A", "07 C0 0A 09 00 01 5F 00 00 1C 10 5F 02 07")).Read() == "");

            // Jabra, EPOS, JBL
            FakeHid Link(string battery) => Io(0x0B0E, 0x24C8, 0xFF00, 1, 3, 64, ("05 04 00 41 46 12 02", battery), ("05 04 00 42 46 02 00", "05 00 04 42 D7 02 00 10 4A 61 62 72 61 20 45 76 6F 6C 76 65 32 20 38 35"));
            check("charge, Jabra: the headset behind the receiver says its name; off", Link("05 00 04 41 CA 12 02 00 3C 0E 10").Read() == "Jabra Evolve2 85 60" && Link("05 00 04 41 C6 FE F3").Read() == "" && Link("05 00 04 07 CA 12 02 00 3C 0E 10").Read() == ""
                && Io(0x0B0E, 0x2517, 0xFF00, 1, 3, 64, ("05 08 00 41 46 12 02", "05 00 08 41 C8 12 02 41 5F")).Read() == "Jabra Evolve2 65 Flex 95+");
            FakeHid Ep(string there) => Io(0x1395, 0x0303, 0xFFFF, 1, 1, 107, ("01 EB FE 01 00 04 00 01 00 04 00 7A 00 01 00 09 00", there), ("01 EB FE 01 00 04 00 05 00 04 00 A5 00 12 00 03 00", "01 EB FE 01 00 04 00 04 00 06 00 5F 00 12 00 03 00 28 00"));
            check("charge, EPOS H3PRO: the recorded sums, and a receiver alone", Ep("01 EB FE 01 00 04 00 00 00 06 00 35 00 01 00 09 00 01 00").Read() == "EPOS H3PRO Hybrid 40" && Ep("01 EB FE 01 00 04 00 00 00 06 00 20 00 01 00 09 00 00 00").Read() == "");
            FakeHid Jbl(string answer) => Dev(0x0ECB, 0x2125, 0xFF12, 1, 5, 64, "", 64, ("88 00 DD 01 00 01 00 02 00 0D 00", answer));
            check("charge, JBL Quantum: level, charging, error", Jbl("86 00 DD 01 00 01 00 05 00 00 00 0D 00 01 00 55").Read() == "JBL Quantum 650 Wireless 85" && Jbl("86 00 DD 01 00 01 00 05 00 00 00 0D 00 01 00 A8").Read() == "JBL Quantum 650 Wireless 40+" && Jbl("86 00 DD 01 00 01 00 05 00 00 80 00 00 00 00 00").Read() == "");

            // ASUS, Fractal, MOONDROP
            check("charge, ASUS ROG headsets and earbuds", Io(0x0B05, 0x1AFA, 0xFF00, 1, 3, 64, ("CC 12 07", "CC 12 07 00 00 05 4D 14 01"), ("CC 12 08", "CC 12 08 00 00 01")).Read() == "ASUS ROG Delta II 77+" && Io(0x0B05, 0x1AFA, 0xFF00, 1, 3, 64, ("CC 12 07", "CC FF AA")).Read() == ""
                && Io(0x0B05, 0x1CAC, 0xFF00, 1, 3, 64, ("CC 12 12", "CC 12 12 00 00 63 00 56")).Read() == "ASUS ROG Cetra Open Wireless 99" && Io(0x0B05, 0x1AD3, 0xFF00, 1, 3, 64, ("CC 12 07", "CC 12 07 00 00 05 4D 40 01"), ("CC 12 08", "CC 12 08 00 00 02")).Read() == "ASUS ROG Cetra True Wireless SpeedNova 64+");
            check("charge, Fractal Scape and MOONDROP", Io(0x36BC, 0x0001, 0xFF00, 1, 3, 64, ("02 11 21", "02 11 21 00 01"), ("02 F1 21", At("02 F1 21", 15, 72))).Read() == "Fractal Design Scape 72" && Io(0x36BC, 0x0001, 0xFF00, 1, 3, 64, ("02 11 21", "02 11 21 00 00"), ("02 F1 21", At("02 F1 21", 15, 72))).Read() == ""
                && Io(0x35D8, 0x0133, 0x0C, 1, 4, 64, ("4B 80 27 00", "4B 80 27 06 00 00 00 00 01 50")).Read() == "MOONDROP GM01 Pro 80");

            // Sony, C-Media, SteelSeries
            const string zone = "02 0C 01 00 FC 08 96 C3 41 04 01 02 00 A1";
            check("charge, Sony INZONE: the headset, the lower of two earbuds, off", Io(0x054C, 0x0EBF, 0xFF04, 1, 5, 64, (zone, "02 0E 04 FF 00 00 96 C3 14 04 10 02 00 00 46")).Read() == "Sony INZONE H5 70" && Io(0x054C, 0x0EBF, 0xFF04, 1, 5, 64, (zone, "02 0E 04 FF 00 00 96 C3 14 04 10 02 00 00 FF")).Read() == ""
                && Io(0x054C, 0x0EC2, 0xFF04, 1, 5, 64, (zone, "02 12 04 FF 00 00 96 C3 14 04 10 02 00 01 50 01 41 01 64")).Read() == "Sony INZONE Buds 65");
            FakeHid Media(int vendor, int pid, string answer, string title = "") => Dev(vendor, pid, 0xFF90, 1, 3, 64, title, 0, ("55 65 01", answer));
            check("charge, FIFINE, ATK N9 V2, MCHOSE X9 and V9 Pro: recorded answers, away, an S9 is not asked", Media(0x3142, 0x00C3, "55 65 50 02 02 00 00 FF").Read() == "FIFINE HT6 80" && Media(0x3142, 0x00C3, "55 65 32 1A").Read() == "" && Media(0x373B, 0x1262, "55 65 64 02 02 00 00 04").Read() == "ATK N9 V2 Ultimate 100"
                && Media(0x3837, 0x6045, "55 65 32 03").Read() == "MCHOSE X9 50+" && Media(0x291D, 0x385D, "55 65 32 00", "MCHOSE V9 PRO").Read() == "MCHOSE V9 Pro 50+" && Media(0x291D, 0x385D, "55 65 32 02", "MCHOSE S9 PRO") is var s9 && s9.Read() == "" && s9.Ports[0].Asked.Count == 0);
            FakeHid V9(string answer) => Io(0x3837, 0x6011, 0xFF07, 0x0222, 3, 64, ("55 AA 01 00 01 00 01 0B", answer));
            check("charge, MCHOSE V9 Pro 2 as recorded: with a sum and without", V9("55 AA 01 00 03 00 01 0B 01 C3 00").Read() == "MCHOSE V9 Pro 2 67+" && V9("55 AA 01 01 03 00 04 22 01 40 65").Read() == "MCHOSE V9 Pro 2 64" && V9("55 AA 01 01 03 00 04 22 01 40 66").Read() == "" && V9("55 AA 01 00 03 00 01 0B 00 00 00").Read() == "");
            check("charge, VGN OMNISOUND and Lenovo", Io(0x372E, 0x10BB, 0x0C, 1, 3, 64, ("55 65 01", "55 65 50")).Read() == "VGN OMNISOUND 80" && Dev(0x17EF, 0xA07D, 0xFF07, 0x0222, 3, 61, "", 61, ("24 01", "27 01 00 00 00 00 00 46")).Read() == "Lenovo Wireless VoIP Headset 70");
            check("charge, Arctis Pro Wireless and Nova Pro Omni", Io(0x1038, 0x1290, 0xFF00, 1, 0, 65, ("00 41 AA", "00 04 02"), ("00 40 AA", "00 03 00")).Read() == "SteelSeries Arctis Pro Wireless 75" && Io(0x1038, 0x1290, 0xFF00, 1, 0, 65, ("00 41 AA", "00 02 02"), ("00 40 AA", "00 03 00")).Read() == ""
                && Io(0x1038, 0x2290, 0xFF00, 1, 3, 64, ("01 B0", "01 B0 00 00 04 01 30 3C 08 01 00 0A 05 00 08 08 03")).Read() == "SteelSeries Arctis Nova Pro Omni 48" && Io(0x1038, 0x2290, 0xFF00, 1, 3, 64, ("01 B0", "01 B0 00 00 04 01 30 3C 08 01 00 0A 05 00 08 01 03")).Read() == "");

            // gamepads that are listened to
            FakeHid Pad(int vendor, int pid, int size, string report) => Io(vendor, pid, 1, 5, 3, size, ("", report));
            var sense = Pad(0x054C, 0x0CE6, 64, At("01", 53, 0x17));
            check("charge, DualSense: on USB and on Bluetooth, nothing is sent", sense.Read() == "DualSense 75+" && sense.Ports[0].Asked.Count == 0 && Pad(0x054C, 0x0CE6, 78, At("31", 54, 0x2A)).Read() == "DualSense 100" && Pad(0x054C, 0x0CE6, 78, At("01", 53, 0x17)) is var brief && brief.Read() == "" && brief.Told.Count == 0);
            check("charge, DualShock 4: full on the cable, on battery, the adapter alone", Pad(0x054C, 0x09CC, 64, At("01", 30, 0x1B)).Read() == "DualShock 4 100" && Pad(0x054C, 0x05C4, 547, At("11", 32, 0x06)).Read() == "DualShock 4 65" && Pad(0x054C, 0x0BA0, 64, At("01", 30, 0x05, 0x04)).Read() == "");
            sense.Ports.AddRange(Pad(0x054C, 0x0CE6, 64, At("01", 53, 0x03)).Ports);
            check("charge, DualSense: two of them are two rows", sense.After(61) == "DualSense 75+, DualSense #2 35");
            check("charge, Switch: five steps", Pad(0x057E, 0x2009, 49, "30 5A 80").Read() == "Nintendo Switch Pro Controller 100" && Pad(0x057E, 0x2006, 49, "21 5A 51").Read() == "Joy-Con (L) 50+" && Pad(0x057E, 0x2009, 49, "3F 00 00 08").Read() == "" && Pad(0x057E, 0x2009, 49, "30 5A A0").Read() == "");
            check("charge, over the older Bluetooth only the gamepads that need it are taken", HidBattery.OnBluetooth(0x054C, 0x0CE6) && HidBattery.OnBluetooth(0x057E, 0x2009) && !HidBattery.OnBluetooth(0x054C, 0x0EBF) && !HidBattery.OnBluetooth(0x046D, 0xB023));
            var steam = Io(0x28DE, 0x1304, 0xFF00, 1, 3, 64, ("", "42"), ("", "45"), ("", "43 02 30"));
            steam.Ports.AddRange(Io(0x28DE, 0x1304, 0xFF00, 1, 2, 64, ("", "79 01")).Ports);
            check("charge, Steam Controller: heard behind its receiver, a free place is not shown", steam.Read() == "Steam Controller 48+" && steam.Ports.All(p => p.Asked.Count == 0) && Io(0x28DE, 0x1142, 0xFF00, 1, 1, 64, ("", At("01 00 04 0B", 12, 0x10, 0x0A, 0x50))).Read() == "Steam Controller (2015) 80");

            // gamepads that are asked
            FakeHid U2(string link, int level) => Io(0x2DC8, 0x310B, 0xFF7A, 1, 2, 64, ("81 04 20 01 00 00 00 00", At("02 04 04 00 20 01 01 00", 18, FakeHid.Bytes(link)[0])), ("81 04 21 01 00 00 06 00", At("02 04 04 00 21 01 06 00", 18, level)));
            check("charge, 8BitDo Ultimate 2", U2("01", 0x80 | 41).Read() == "8BitDo Ultimate 2 Wireless 41+" && U2("01", 0x80 | 100).Read() == "8BitDo Ultimate 2 Wireless 100" && U2("00", 41).Read() == "" && U2("01", 0).Read() == "");
            const string apex = "04 5A A5 01 01 00 80 02 00 00 00 00 05 45 01 00 70 45 21 31 45 25 00 00 01 28 00 00 11 31 1F 00";
            check("charge, Flydigi: the recorded Apex 5, steps, charging without a level", Io(0x37D7, 0x2501, 0xFFA0, 1, 2, 32, ("03 5A A5 01 02 00", apex)).Read() == "Flydigi Apex 5 100" && Io(0x37D7, 0x2502, 0xFFA0, 1, 2, 33, ("00 5A A5 01 02 00", "00 5A A5 01 01 00 96 01 00 00 00 00 07")).Read() == "Flydigi Apex 6 70"
                && Io(0x37D7, 0x2401, 0xFFA0, 1, 2, 33, ("00 5A A5 01 02 00", "00 5A A5 01 01 00 82 01 00 00 00 00 15")).Read() == "");
            check("charge, GameSir: Nova 2 and the shared receiver of Super Nova and Tarantula", Io(0x3537, 0x1098, 0xFF7A, 1, 2, 65, ("00 01 01", At("00 01 F4 96 50 03 25", 19, 0x49))).Read() == "GameSir Nova 2 73" && Io(0x3537, 0x1098, 0xFF7A, 1, 2, 65, ("00 01 01", At("00 01 F4 96 50 03 25", 19, 0xFF))).Read() == ""
                && Nova("GameSir-Tarantula Pro") == "GameSir-Tarantula Pro 96" && Nova("Gamepad") == "GameSir Super Nova 96");
            string Nova(string title)
            {
                var h = Dev(0x3537, 0x103E, 0xFFA0, 1, 2, 64, title, 0, ("07 03 0A 01", "06 0E 0A 01 05 01 02 A1 B2 C3 D4 E5 F6 60 03"));
                h.Ports[0].Out = 32;
                return h.Read();
            }
            check("charge, BEITONG as recorded and SHIELD", Io(0x20BC, 0x515C, 0xFF, 3, 1, 64, ("02 15", "02 15 58 00 50 01 00 F0 0F 01")).Read() == "BEITONG KP40D 88" && Io(0x0955, 0x7214, 0xFF00, 1, 0, 33, ("04 07 00", At("03 07 00 D0 0F", 14, 77)), ("04 3A 00", "03 3A 00 01 02 02")).Read() == "NVIDIA SHIELD Controller 77+");
            string xbox = Loc.S("Геймпад Xbox", "Xbox controller");
            string Xbox(bool blue, params (byte, byte)?[] slots) => string.Join(", ", BatteryService.XboxPads(i => i < slots.Length ? slots[i] : null, () => blue).Select(d => d.Name + " " + d.Percent));
            check("charge, Xbox adapter: four levels, a cable has none, over Bluetooth Windows tells it better", Xbox(false, (3, 3), (1, 3), (2, 1)) == $"{xbox} 100, {xbox} #2 15" && Xbox(true, (3, 3)) == "" && Xbox(false) == "");
        }
    }
}
