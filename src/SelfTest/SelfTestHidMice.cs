using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>Mice of smaller brands and keyboards. Most answers are the ones their owners have recorded, see docs/hid-charge.md.</summary>
        static void MiceAndBoardChecks(Action<string, bool> check)
        {
            string Long(string hex, int length) => hex + string.Concat(Enumerable.Repeat(" 00", Math.Max(0, length - hex.Split(' ').Length)));
            FakeHid Dev(int vendor, int pid, int page, int usage, int mi, int size, string title, int feature, params (string Ask, string Answer)[] script)
            {
                var h = new FakeHid();
                var p = new FakeHid.Port { Vendor = (ushort)vendor, Product = (ushort)pid, Page = (ushort)page, Usage = (ushort)usage, Interface = mi, In = size, Out = size, Feature = feature, Title = title };
                foreach (var (ask, answer) in script)
                    if (ask == "") p.Answers = p.Answers.Append(FakeHid.Bytes(Long(answer, size))).ToArray();
                    else p.Script.Add((ask, Long(answer, Math.Max(size, feature))));
                h.Ports.Add(p);
                return h;
            }
            FakeHid Io(int vendor, int pid, int page, int usage, int mi, int size, params (string, string)[] script) => Dev(vendor, pid, page, usage, mi, size, "2.4G Wireless Receiver", 0, script);
            FakeHid Ft(int vendor, int pid, int page, int usage, int mi, int size, params (string, string)[] script) => Dev(vendor, pid, page, usage, mi, 0, "2.4G Wireless Receiver", size, script);
            string mouse = Loc.S("Мышь", "Mouse"), board = Loc.S("Клавиатура", "Keyboard");

            check("charge, VAXEE: as recorded, and nothing when the receiver has an old answer", Ft(0x3057, 0x1001, 0xFF05, 1, 1, 64, ("0E A5 0B", "0E A5 0B 01 01 0E"), ("0E A5 10", "0E A5 10 01 01 00")).Read() == "VAXEE 70" && Ft(0x3057, 0x1001, 0xFF05, 1, 1, 64, ("0E A5 0B", "0E"), ("0E A5 10", "0E A5 10 01 01 00")).Read() == "");
            check("charge, Ninjutso and Sprime: there, away, full", Ft(0x1915, 0xAE1C, 0xFFA0, 1, 1, 32, ("05 15", "05 15 00 00 00 00 00 00 00 50 00 00 01")).Read() == "Ninjutso Sora V2 80" && Ft(0x1915, 0xAE1C, 0xFFA0, 1, 1, 32, ("05 15", "05 15 00 00 00 00 00 00 00 50 00 00 00")).Read() == ""
                && Ft(0x1915, 0xAC11, 0xFFA0, 1, 1, 32, ("05 15", "05 15 00 00 00 00 00 00 00 60 01 01 00")).Read() == "Sprime PM1 100" && Ft(0x093A, 0xEB01, 0xFF01, 1, 1, 16, ("06 13", "06 13 00 00 00 00 01 00 01"), ("06 12", "06 12 00 00 00 00 01 00 5D"), ("06 11", "06 11 00 00 00 00 01 00 00")).Read() == "Ninjutso Ten / Ten Air 93");
            const string info = "A1 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 67 33 84 19 83 19 01 07";
            check("charge, Endgame Gear: the mouse says which it is; an old answer is no level", Ft(0x3367, 0x1970, 0xFF01, 2, 1, 64, ("A1 0E", info), ("A1 B4", "A1 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 41 B4 0F")).Read() == "Endgame Gear OP1w 4k v2 65"
                && Ft(0x3367, 0x1970, 0xFF01, 2, 1, 64, ("A1 0E", info), ("A1 B4", info)).Read() == "" && Ft(0x3367, 0x1970, 0xFF01, 2, 1, 64, ("A1 0E", "A1 08")).Read() == "");
            check("charge, Cooler Master, ZOWIE, ROCCAT", Io(0x2516, 0x01B7, 0xFF0A, 1, 3, 65, ("00 46 81", "00 47 81 50 03 00 00 F2 9B 1E 00 19 00 01 00 02 FF")).Read() == "Cooler Master MM712 25" && Io(0x2516, 0x0167, 0xFF0A, 1, 3, 65, ("00 46 81", "00 47 81 70 02 00 00 0F 98 1E 00 27 01 01")).Read() == "Cooler Master MM731 39+"
                && Io(0x04A5, 0x8006, 0xFF00, 1, 1, 65, ("00 A5 03", "00 D0 0F 55 EC")).Read() == "ZOWIE EC-CW 85" && Io(0x04A5, 0x8006, 0xFF00, 1, 1, 65, ("00 A5 03", "00 00 00 00 EC")).Read() == ""
                && Io(0x1E7D, 0x2C8E, 0xFF00, 1, 2, 65, ("00 90 0A", "00 90 0A 04 00 00 1E 00 00 A0 0A 1E")).Read() == "ROCCAT Kone Pro Air 30" && Io(0x1E7D, 0x2C8E, 0xFF00, 1, 2, 65, ("00 90 0A", "00 90 0A 04 00 00 14 01 00 44 0B 1C")).Read() == "" && Io(0x1E7D, 0x2C8E, 0xFF00, 1, 2, 65, ("00 90 0A", "00 90 0A 03 00 EC FA 0D 00")).Read() == "");
            check("charge, Finalmouse: by its voltage when it has no percent", Io(0x361D, 0x0100, 0xFF00, 1, 0, 64, ("04 02 A4", "05 03 A4 01 01"), ("04 02 A5", "05 03 25 01 00"), ("04 02 85", "05 04 05 02 B9 0F")).Read() == "Finalmouse UltralightX 62");

            // Keychron
            check("charge, Keychron: a 4K mouse says its model", Io(0x3434, 0xD038, 0xFF0A, 1, 1, 65, ("00 01 00 81 01", "00 01 00 81 01 00 00 12 05"), ("00 41 00 81 01", "00 41 00 81 01 00 01 49 02"), ("00 40 00 81 00", "00 40 00 81 00 24 06")).Read() == "Keychron M6 4K 73+");
            string status = Long("B4 06", 20) + " D7";
            check("charge, Keychron: the receiver says who is there; a keyboard is not asked", Io(0x3434, 0xD028, 0xFFC1, 1, 1, 64, ("B5 03", "B6 03 02 34 34 49 D0 01 34 34 48 D0 00"), ("B3 06", status)).Read() == "Keychron M6 8K 87+" && Alone());
            bool Alone()
            {
                var h = Io(0x3434, 0xD029, 0xFFC1, 1, 1, 64, ("B5 03", "B6 03 02 34 34 10 01 01"), ("B3 06", status));
                return h.Read() == "" && h.Ports[0].Asked.Count == 1 && h.Told.Count == 0;
            }
            check("charge, Keychron: Nape Pro behind a receiver, a 1K mouse", Io(0x3434, 0xD026, 0xFF60, 0x61, 1, 33, ("00 B2", "00 B2 03 34 34 40 04 01"), ("00 A7 31", "00 A7 31 4D 00")).Read() == "Keychron Nape Pro 77"
                && Ft(0x3434, 0xD030, 0x8C, 1, 1, 21, ("51 03", "51 03 01 34 34 33 D0 01"), ("51 06", "51 06 01 00 34 34 33 D0 00 00 09 57 00")).Read() == "Keychron M3 87");
            FakeHid L7(string answer) => Dev(0x248A, 0xFF4C, 0x8C, 1, 1, 0, "L7 Mix", 21, ("51 06", answer));
            check("charge, Machenike L7 as recorded: there, and its receiver alone", L7("51 06 01 00 8A 24 4E FF 05 01 09 40 00").Read() == "Machenike L7 64" && L7("51 06 01 00 8A 24 4E FF 05 01 01 40 01").Read() == "");
            check("charge, Darmoshark M3", Ft(0x248A, 0xFF30, 0x8C, 1, 1, 21, ("51 03", "51 03 01 8A 24 12 FF 01"), ("51 06", "51 06 01 00 8A 24 12 FF 05 01 09 40 00")).Read() == "Darmoshark M3 64");

            // other platforms
            check("charge, Pulsar X2 V3", Ft(0x3710, 0x5402, 0xFFFF, 1, 1, 65, ("00 00 08 81 01", "00 01 08 81 01 00 00 4B")).Read() == "Pulsar 75" && Ft(0x3710, 0x5402, 0xFFFF, 1, 1, 65, ("00 00 08 81 01", "00 02 08 81 01 00 00 4B")).Read() == "");
            string Turned(string hex) => "11 F9 " + string.Join(" ", FakeHid.Bytes(hex).Select(b => ((byte)~b).ToString("X2")));
            check("charge, MCHOSE: the older ones, asleep, and an A5 Ultra as recorded", Ft(0x5253, 0x1020, 0xFF01, 1, 1, 65, ("11 F9", Turned("53 52 31 00 02 05 07 00 09 64 00"))).Read() == "MCHOSE M7 Ultra 100" && Ft(0x5253, 0x1020, 0xFF01, 1, 1, 65, ("11 F9", Turned("00 00 00 00 00 00 00 00 00 00 00"))).Read() == ""
                && Ft(0x3837, 0x100C, 0xFF01, 1, 1, 65, ("11 F9", "11 F9"), ("12 F9", "12 F9 25 F4 9D B8 FF FD F5 FC F6 C3 FF C0")).Read() == "MCHOSE 60");
            string Newer(string data)
            {
                var d = FakeHid.Bytes($"4D 01 01 {data.Split(' ').Length:X2} 00 09 00 00 " + data);
                return BitConverter.ToString(d.Append((byte)d.Skip(2).Aggregate(0, (x, b) => x ^ b)).ToArray()).Replace('-', ' ');
            }
            check("charge, MCHOSE: the newer ones and a K87 V3; another keyboard on its receiver is not it", Dev(0x3837, 0x1014, 0xFF01, 1, 1, 64, "MCHOSE A7 V3 Ultra+", 0, ("4D 01 01 00 00 09 00 00 08", Newer("37 38 26 40 00 00 00 00 00 00 02 01 38 00"))).Read() == "MCHOSE A7 V3 Ultra+ 56+" && Io(0x3837, 0x1014, 0xFF01, 1, 1, 64, ("4D", "4D 01 01 01 00 09 00 00 FF 00")).Read() == ""
                && Io(0x3837, 0x1015, 0xFF80, 1, 1, 64, ("4D", Newer("37 38 23 20 00 00 00 00 00 00 02 00 38 00 00 00 00 00 00 00"))).Read() == "MCHOSE K87 V3 56" && Io(0x3837, 0x1015, 0xFF80, 1, 1, 64, ("4D", Newer("37 38 24 20 00 00 00 00 00 00 02 00 38 00 00 00 00 00 00 00"))).Read() == "");
            var two = Dev(0xA8A5, 0x2255, 0xFF01, 0x10, 1, 65, "AJAZZ AJ139 V2 MC", 0, ("00 55 30 A5 0B 2E 01 01", "00 AA 30 A5 0B 0A 01 01 01 27 00"));
            check("charge, AJAZZ AJ139 V2: the form it has answered is the only one later", two.Read() == "AJAZZ AJ139 V2 MC 39" && two.Ports[0].Asked.Count == 2 && two.After(61) == "AJAZZ AJ139 V2 MC 39" && two.Ports[0].Asked.Count == 3);
            check("charge, ATK and VXE NearLink", Io(0x373B, 0x1155, 0xFF05, 1, 1, 64, ("08 7D 72 02 00 01 07 01", "08 72 00 3A 01 07 01 3C"), ("08 85 72 02 00 01 0F 01", "08 72 00 3A 01 0F 01 01")).Read() == "ATK ZERO 60+" && Io(0x373B, 0x1216, 0xFF05, 1, 1, 64, ("08 7D", "08 72 00 05 00 07 01 5A BC 10")).Read() == "ATK / VXE NearLink 90");
            check("charge, MSI: only the question itself is sent", Clutch());
            bool Clutch()
            {
                var h = Io(0x0DB0, 0x0D3C, 0xFF00, 1, 1, 65, ("00 0F 20", "00 0F 20 00 00 23 05 7A 91 00 00 00 00 05 80 56"), ("00 0F", ""));
                h.Ports[0].Script[0] = ("00 0F 20", Long("00 0F 20 00 00 23 05 7A 91 00 00 00 00 05 80 D6", 65));
                return h.Read() == "MSI CLUTCH GM31 LIGHTWEIGHT WIRELESS 86+" && h.Ports[0].Asked.Count == 1;
            }
            const string aj = "00 10 00 01 0B 4D 31 37 39 00 00 95 01 00 51 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 D6", idle = "00 10 00 01 0B 4D 31 37 39 00 00 95 01 00 52 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 D6";
            check("charge, AJAZZ AJ179 as recorded; AULA SC580", Io(0x249A, 0x5C2F, 0xFF00, 1, 2, 33, ("00 10", aj)).Read() == "AJAZZ AJ179 81" && Io(0x249A, 0x5C2F, 0xFF00, 1, 2, 33, ("00 10", idle)).Read() == "" && Io(0x089D, 0x062F, 0xFF02, 0, 1, 33, ("00 30 00 01", "00 30 02")).Read() == "");
            check("charge, Delux M800 Pro and another mouse with its receiver", Ft(0x248A, 0x5B2F, 0xFF00, 1, 1, 33, ("0C 01 20", "0C 01 20 00 05 00 01 00 4D 38 30 32 00 00 00 00 00 00 48 00")).Read() == "Delux M800 Pro 72"
                && Dev(0x248A, 0x5B2F, 0xFF00, 1, 1, 0, "Ninjutso Sora", 33, ("0C 01 20", "0C 01 20 00 05 00 01 00 00 00 00 00 00 00 00 00 00 00 48 01")).Read() == "Ninjutso Sora 72+");
            check("charge, Niceboy, DAREU A980, Royal Kludge", Io(0x248A, 0xFA02, 1, 0, 0, 33, ("05 24 FA 48", "05 49 FA 48 EA 03 00")).Read() == "Niceboy MW400 90"
                && Dev(0x260D, 0x1131, 0x0C, 1, 1, 0, "", 65, ("0A 00 06 00 A0", "0A 02 06 00 A0 00 00 02 00 11 48 01 11 48"), ("0A 20 04 07 80", "0A 22 04 07 80 00 00 01 03 04")).Read() == "Dareu A980 Pro 75+"
                && Io(0x2E3C, 0x00A6, 0xFF00, 1, 1, 65, ("00 01 01 02 01", "00 01 01 02 11 06 10 5F 00 00 00 00")).Read() == "Royal Kludge MG6 Pro 95" && Io(0x2E3C, 0x00A6, 0xFF00, 1, 1, 65, ("00 01 01 02 01", "00 01 01 02 01 06 10 5F 00")).Read() == "");
            FakeHid Sino(string link)
            {
                var h = Dev(0x258A, 0x002F, 0xFF00, 1, 1, 0, "M690-PRO", 8, ("05 80", "05 80 " + link), ("05 90", "05 90 11 46"));
                return h;
            }
            check("charge, Redragon and others on a stock receiver: the level of a mouse that is off does not count", Sino("01").Read() == "M690-PRO 70" && Sino("00").Read() == "");
            check("charge, AJAZZ AJ200P: awake, asleep", Io(0x363C, 0xED00, 0xFFA0, 2, 1, 64, ("0B 13", Long("0A 13 20 00 01", 17) + " 00 4F 00 01"), ("0B 14", "0A 14 01 00 01")).Read() == "AJAZZ AJ200P NL AI MC 79" && Io(0x363C, 0xED00, 0xFFA0, 2, 1, 64, ("0B 13", Long("0A 13 20 00 01", 17) + " 00 4F 00 01"), ("0B 14", "0A 14 01 00 00")).Read() == "");
            check("charge, Rongyuan: a mouse and a keyboard on one receiver, and a mouse alone", Ft(0x3151, 0x5038, 0xFFFF, 2, 2, 65, ("00 F7", "00 01 4B 32 00 00 01")).Read() == mouse + " 50, " + board + " 75" && Ft(0x3151, 0x402D, 0xFFFF, 2, 2, 65, ("00 F7", "00 01 00 5A 01 00 01")).Read() == "Attack Shark R3 90"
                && Ft(0x3151, 0x402D, 0xFFFF, 2, 2, 65, ("00 F7", "00 01 00 5A 01 01 01")).Read() == "");

            // those that speak by themselves
            FakeHid quiet = Io(0x24AE, 0x1414, 0xFF00, 2, 1, 19, ("", Long("07 00 00 00 00 00 00 01 4E 00 00 00 00 14 46", 18) + " C0"));
            check("charge, Rapoo: only listened to", quiet.Read() == "Rapoo VT9 78" && quiet.Ports[0].Asked.Count == 0 && Io(0x24AE, 0x1414, 0xFF00, 2, 1, 19, ("", "07 00 00 00 00 00 00 01 4E 00 00 00 00 14 46")).Read() == "" && Io(0x24AE, 0x1205, 0xFF00, 2, 1, 7, ("", "BB B0 01 00 00 02 32")).Read() == "Rapoo VT9 Pro 50+");
            check("charge, Attack Shark, Inphic and others: percent, tens, the false full one", Io(0x1D57, 0xFA60, 0x0A, 0, 2, 5, ("", "03 55 40 01 42")).Read() == "Attack Shark 66" && Io(0x1D57, 0xFA60, 0x0A, 0, 2, 5, ("", "03 10 40 02 07")).Read() == "Attack Shark 70"
                && Io(0x1D57, 0xFA65, 0xFF00, 1, 2, 5, ("", "03 74 41 01 64"), ("", "03 74 41 01 32")).Read() == "" && Io(0x1D57, 0xFA60, 0x0A, 0, 2, 5, ("", "03 74 41 01 64"), ("", "03 74 41 01 64")).Read() == "Inphic 100" && Io(0x1D57, 0xFA60, 0x0A, 0, 2, 5, ("", "03 55 40 02 42")).Read() == "");
            var strange = Io(0x1D57, 0xFA60, 0x0A, 0, 2, 5, ("", "03 EE 40 01 42"));
            check("charge, Attack Shark: a model nobody has described is written down, not guessed", strange.Read() == "" && strange.Told.Count == 1 && strange.Told[0].Contains("03 EE 40 01 42"));
            check("charge, Incott", Dev(0x093A, 0x522C, 0xFF05, 1, 1, 8, "incott 8K wireless mouse", 0, ("", "09 D0 11")).Read().EndsWith(" 80+"));

            // keyboards
            FakeHid Ev(int vendor, int pid, string title, string ask, string answer) => Dev(vendor, pid, 0xFF1C, 0x92, 1, 64, title, 0, (ask, answer));
            check("charge, CHERRY keyboards as recorded", Ev(0x046A, 0x00EA, "", "04 72 00 1A 03 00 00 55", "04 9B 00 1A 03 00 00 00 57 01").Read() == "CHERRY MX 3.0S Wireless 87+" && Ev(0x046A, 0x01AC, "", "04 20 00 1A 06", "04 20 00 1A 06 00 00 00 37 00").Read() == "CHERRY MX 2.0S Wireless 55"
                && Ev(0x046A, 0x01AC, "", "04 20 00 1A 06", "04 20 00 1A 06").Read() == "");
            check("charge, ATK, VGN and AJAZZ keyboards; a stranger with their numbers is not asked", Ev(Atk5088, 0x5088, "ATK V75X 2.4G Dongle", "04 01 00 1A", "04 01 00 1A 00 00 00 00 3B 00").Read() == "ATK V75X 59" && Ev(Atk5088, 0x5088, "VGN S99 2.4G Dongle", "04 00 00 1A 06", "04 00 00 1A 06 00 00 00 5D 00").Read() == "VGN S99 93"
                && Ev(Atk5088, 0x5088, "VGN S99 2.4G Dongle", "04 00 00 1A 06", "04 00 00 FF 06").Read() == "" && Ev(Atk5088, 0x5088, "Somebody", "04", "04 01 00 1A 00 00 00 00 3B 00") is var st && st.Read() == "" && st.Ports[0].Asked.Count == 0);
            var sleepy = Ev(Atk5088, 0x5088, "ATK V75X 2.4G Dongle", "04 01 00 1A", "04 01 00 1A 00 00 00 00 3B 00");
            sleepy.Read();
            check("charge, keyboards: one that a question keeps awake is left alone for half an hour, its row stays", sleepy.After(30 * 60) == "ATK V75X 59" && sleepy.Ports[0].Asked.Count == 1 && sleepy.After(6 * 60) == "ATK V75X 59" && sleepy.Ports[0].Asked.Count == 2 && sleepy.After(5 * 60) == "");
            var silent = Ev(Atk5088, 0x5088, "Wireless Gaming Keyboard", "04 FF", "04");
            silent.Read(); silent.After(9 * 60);
            check("charge, keyboards: one that has never answered is asked every 10 minutes", silent.Ports[0].Asked.Count == 1 && silent.After(61) == "" && silent.Ports[0].Asked.Count == 2 && silent.Told.Count == 0);
            var aula = Dev(Atk5088, 0x22A0, 0xFF1C, 0x92, 1, 64, "AULA-8K Dongle", 0, ("", "04 AA 00 AA 00 00 00 00 FF"), ("04 00 00 1A", "04 00 00 1A 00 00 00 00 63 01"));
            var lying = Dev(Atk5088, 0x22A0, 0xFF1C, 0x92, 1, 64, "AULA-8K Dongle", 0, ("04 00 00 1A", "04 00 00 1A 00 00 00 00 63 01"));
            check("charge, AULA: asked only while it is in use", aula.Read() == "AULA X9 Ultra / V9 Max+ 99+" && lying.Read() == "" && lying.Ports[0].Asked.Count == 0);
            check("charge, keyboards: Semico, Core75, Alienware, Apex Pro", Io(0x1A2C, 0xA034, 0xFF02, 2, 0, 65, ("00 AA 55 CC 33 0E", "00 AA 55 CC 33 0E 4B 01")).Read() == "Attack Shark X98 75" && Io(0x1A2C, 0x8FFF, 0xFF02, 2, 0, 65, ("00 AA 55 CC 33 0E", "00 AA 55 CC 33 0E 4B 00")).Read() == ""
                && Dev(0x36B0, 0x3002, 0xFF60, 0x61, 1, 33, "URX Core75", 0, ("00 08 00 07", "00 08 00 07 55")).Read() == "URX Core75 85" && Dev(0x36B0, 0x3002, 0xFF60, 0x61, 1, 33, "EPOMAKER", 0, ("00 08 00 07", "00 08 00 07 55")).Read() == ""
                && Dev(0x413C, 0x211D, 0xFF00, 1, 1, 65, "", 65, ("00 0E A1", "00 0E A1 5A 04")).Read() == "Alienware Pro Wireless Gaming Keyboard 90+" && Io(0x1038, 0x1644, 0xFFC0, 1, 1, 65, ("00 D2", "00 D2 10")).Read() == "SteelSeries Apex Pro TKL Wireless Gen 3 75");
            check("charge, SONiX keyboards: both forms, and a stranger with the numbers of Apple", Io(0x0C45, 0xFEFE, 0xFF60, 0x61, 3, 33, ("00 20 01", "00 20 01 00 49")).Read() == board + " 73"
                && Dev(0x0C45, 0xFDFD, 0xFF60, 0x61, 3, 33, "AJAZZ AK820 Pro", 0, ("00 20 01", "00 20 01 00 00"), ("00 AA 10 18", "00 55 10 18 00 00 00 00 00 00 00 00 92 45 0C 44 80 49 01 00 00 66 01 04 10 02 63")).Read() == "AJAZZ AK820 Pro 99"
                && Io(0x05AC, 0x024F, 0xFF60, 0x61, 1, 33, ("00 20 01", "00 20 01 00 49")) is var via && via.Read() == "" && via.Ports[0].Asked.Count == 0);
            check("charge, AULA and MCHOSE keyboards: recorded answers, the model asked once", Models());
            bool Models()
            {
                var h = Io(0x3554, 0xFA09, 0xFF02, 2, 1, 20, ("13 4A 01", "13 4A 01 00 02 63 10 00 00 00 00 00 00 00 00 00 00 00 00 D3"), ("13 05 01", "13 05 01 00 03 00 00 00 01 15 00 00 00 00 00 00 00 00 00 00"));
                return h.Read() == "MCHOSE G75 Pro 99+" && h.After(5 * 60 + 1) == "MCHOSE G75 Pro 99+" && h.Ports[0].Asked.Count == 3
                    && Io(0x258A, 0x027B, 0xFF02, 2, 1, 20, ("13 4A 01", "13 CA 00 00 02 50 01")).Read() == "VGN V87 V2 80";
            }
        }
        const int Atk5088 = 0x320F;
    }
}
