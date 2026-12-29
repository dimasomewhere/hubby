using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>The devices known from BatteryHub. Answers as their owners have recorded them where there are any, see docs/hid-charge.md; the others are put together from the descriptions.</summary>
        static void HubChecks(Action<string, bool> check)
        {
            string Text(byte[] a) => BitConverter.ToString(a).Replace('-', ' ');
            string Put(string head, int length, params (int At, int Value)[] values)
            {
                var a = new byte[length];
                FakeHid.Bytes(head).CopyTo(a, 0);
                foreach (var (at, value) in values) a[at] = (byte)value;
                return Text(a);
            }
            // the last byte makes the sum of the others up to whole
            string Whole(string report, int whole) { var a = FakeHid.Bytes(report); a[^1] = 0; a[^1] = (byte)(whole - a.Sum(b => b)); return Text(a); }
            FakeHid Dev(int vendor, int pid, int page, int usage, int mi, int size, string title, int feature, params (string Ask, string Answer)[] script)
            {
                var h = new FakeHid();
                var p = new FakeHid.Port { Vendor = (ushort)vendor, Product = (ushort)pid, Page = (ushort)page, Usage = (ushort)usage, Interface = mi, In = size, Out = size, Feature = feature, Title = title };
                foreach (var (ask, answer) in script)
                {
                    string full = string.Join("|", answer.Split('|').Select(x => Put(x, Math.Max(Math.Max(size, feature), x.Split(' ').Length))));
                    if (ask == "") p.Answers = p.Answers.Append(FakeHid.Bytes(full)).ToArray();
                    else p.Script.Add((ask, full));
                }
                h.Ports.Add(p);
                return h;
            }
            FakeHid Io(int vendor, int pid, int page, int usage, int mi, int size, params (string, string)[] script) => Dev(vendor, pid, page, usage, mi, size, "", 0, script);
            FakeHid Ft(int vendor, int pid, int page, int usage, int mi, int feature, params (string, string)[] script) => Dev(vendor, pid, page, usage, mi, 0, "", feature, script);
            bool Off(FakeHid h) => h.Read() == "" && h.Told.Count == 0;

            var models = HidBattery.Models;
            check("charge, BatteryHub: no pair of numbers stands twice, every model has a way to ask", models.GroupBy(m => (m.Vendor, m.Product)).All(g => g.Count() == 1) && models.All(m => m.Talk != null || m.Many != null || m.Ask != null) && models.Count > 2000);

            // ---- mice ----
            check("charge, the common frame: a new receiver and its cable", new[] { false, true }.All(cable =>
            {
                var m = models.First(x => x.Vendor == 0x33E4 && x.Product == 0x4219 || !cable && x.Vendor == 0x373B && x.Product == 0x104C);
                var h = new FakeHid();
                h.Ports.Add(new FakeHid.Port { Vendor = m.Vendor, Product = m.Product, Interface = 1, Page = 0xFF02, Usage = 2, In = 17, Out = 17, Title = "", Script = { ("08 03", HubFrame(3, 1, 0)), ("08 04", HubFrame(4, 64, cable ? 1 : 0)) } });
                return h.Read().EndsWith(cable ? "64+" : "64");
            }));
            check("charge, ATK nano receiver as recorded; its mouse is off", HubNano(0x373B, 0x1178, "82 01 01 00 FF 03 00 00 24 01").Read() == "ATK A9 Pro 36" && HubNano(0x373B, 0x1178, "82 01 01 00 FF 03 00 00 A6 01").Read() == "ATK A9 Pro 38+" && Off(HubNano(0x373B, 0x1178, "82 00 00 00 00 00 00 00 B2 00"))
                && HubNano(0x373B, 0x100D, "82 00 00 00 00 00 00 00 B2 00").Read() == "MADLIONS MAD G 50+");
            FakeHid Lau(int vendor, int pid, string ask, string answer) => Io(vendor, pid, 0xFF0A, 1, 1, 65, (ask, answer));
            check("charge, Launcher mice: the recorded answers", Lau(0x1915, 0x0728, "00 41 00 81 01", "41 00 8C 01 00 00 63 00 00 04 06").Read() == "WAIZOWL OGM 99" && Lau(0x1915, 0x07A0, "00 01 00 81 01", "01 00 8C 01 00 01 64 00 00 03 03").Read() == "WAIZOWL OGM 100+" && Lau(0x1915, 0x0728, "00 41 00 81 01", "01 00 8C 01 00 01 64").Read() == "");
            var sum = Lau(0x1915, 0x0728, "00 41 00 81 01", "41 00 8C 01 00 00 63"); sum.Read();
            check("charge, Launcher mice: the sum as measured on a mouse", sum.Ports[0].Asked[0][64] == 0xDE);
            check("charge, Darmoshark M3 Ultra as recorded; asleep", Lau(0x1915, 0x0805, "00 01 00 81 01", Whole(Put("01 00 9A 01 01 06 15 19 07 08 00 60", 64), 0xA1)).Read() == "Darmoshark M3 Ultra 96" && Lau(0x1915, 0x0805, "00 01 00 81 01", Whole(Put("01 00 9A 01 00 06 15 19 07 08 00 60", 64), 0xA1)).Read() == "");
            FakeHid Rai(string answer) => Io(0x03F0, 0x0066, 0xFFB5, 1, 1, 8, ("B5 05", answer));
            check("charge, Raigor receivers: a level, not known yet, off", Rai("B5 05 94 04 35 09 32 38").Read() == "HP M290 50" && Rai("B5 67 01 02 03 04 00 37").Read() == "HP M290 55" && Rai("B5 05 94 04 35 09 40 38").Read() == "" && Off(Rai("B5 05 94 04 35 09 00 38")));
            FakeHid Mach(string answer) => Ft(0x248A, 0xFFE2, 0xFF01, 1, 1, 21, ("51 06", answer));
            check("charge, Machenike as recorded: in use, away, another maker's mouse", Mach("51 06 01 00 8A 24 4E FF 05 01 09 40 00").Read() == "Machenike L8 Pro 64" && Off(Mach("51 06 01 00 8A 24 4E FF 05 01 01 40 01")) && Mach("51 06 01 00 34 24 4E FF 05 01 09 40 00").Read() == "");
            check("charge, Thunderobot ML903; its request read back", Io(0x369B, 0x0024, 0xFFA0, 2, 1, 64, ("A0 02", Put("A1 02", 64, (20, 2), (21, 0x25), (22, 73)))).Read() == "Thunderobot ML903 73" && Io(0x369B, 0x0024, 0xFFA0, 2, 1, 64, ("A0 02", Put("A0 02", 64, (20, 2), (21, 0x25), (22, 73)))).Read() == "");
            FakeHid Zero(string answer) => Io(0x373B, 0x12CD, 0xFF05, 1, 1, 64, ("08 7D 72 02 00 01 07 01", answer), ("08", "08 72 00 00 00 0F 01 00"));
            check("charge, ATK Phantom Ultimate: the older request; an error", Zero("08 72 00 03 00 07 01 60").Read() == "ATK Phantom Ultimate 96" && Zero("08 72 FF 00 00 07 01 40").Read() == "");
            FakeHid Scy(string answer) => Io(0x395A, 0x000A, 0xFF00, 2, 1, 64, ("08 2E", answer));
            check("charge, SCYROX as recorded; frames that are not about the charge", Scy("08 2E 00 00 64 00 01 18").Read() == "SCYROX V12M Ultra 100" && Scy("08 0E 00 01 5A 01 01").Read() == "SCYROX V12M Ultra 90+" && Scy("08 2A 00 01 01 00 01").Read() == "" && Scy("08 2E 00 00 64 00 00 18").Read() == "");
            var card = Scy("08 2E 00 00 64 00 01 18"); card.Read();
            check("charge, SCYROX: the sum that the maker's page sends", card.Ports[0].Asked[0][63] == 0x36);
            FakeHid Aus(int pid, string answer) => Io(0x363C, pid, 0xFFA0, 2, 1, 64, ("0B 13", answer));
            check("charge, AUSDOM as recorded: in use, asleep, on the cable", Aus(0xFF9B, "0A 13 37 00 05 FE FD 00 D9 6F 9D 15 01 15 01 02 01 00 36 00 01 00").Read() == "AUSDOM G04 Pro 54" && Off(Aus(0xFF9B, "0A 13 37 00 05 FE FD 00 D9 6F 9D 15 01 15 01 02 01 00 36 00 00 00"))
                && Aus(0xFF9A, Put("0A 13 37 00", 64, (17, 1), (18, 64))).Read() == "AUSDOM G04 Pro 64+" && Aus(0xFF9A, Put("0A 13 37 01", 64, (17, 1), (18, 64))).Read() == "");
            check("charge, CROCIRIS X7; asleep", Io(0x36F9, 0xAA20, 0xFF0A, 1, 1, 65, ("00 AA 12", "55 12 02 00 01 38")).Read() == "CROCIRIS X7 56+" && Off(Io(0x36F9, 0xAA20, 0xFF0A, 1, 1, 65, ("00 AA 12", "55 12 02 00 00 00"))));
            check("charge, NZXT Lift Elite as recorded", Io(0x1E71, 0x2101, 0xFFCA, 1, 1, 64, ("4E 02 81 00 B0", "4E 02 97 00 01 40 01 CE 0E FD FF 40 01 86 00 0B 00 2A 00 64 00 17 00 08 00 40 01")).Read() == "NZXT Lift Elite 42" && Io(0x1E71, 0x2101, 0xFFCA, 1, 1, 64, ("4E 02 81 00 B0", "4E E5 97")).Read() == "");
            FakeHid Pia(string link) => Ft(0x372E, 0x1014, 0xFF00, 1, 1, 64, ("03 97 50 00 00 47", link), ("03 20 50 00 00 4F 81", "03 50 00 01 00 81 E4"));
            check("charge, IPI PIAO as recorded; asleep", Pia("03 50 00 01 00 47 09 01").Read() == "IPI PIAO 100+" && Off(Pia("03 50 00 01 00 47 09 00")));
            check("charge, RAWM: the level from its text, from its short message, neither", HidBattery.RawmTold(System.Text.Encoding.UTF8.GetBytes("{\"dn\":\"LEVIATHAN V4\",\"battery\":92,\"chr\":0}")) is { Percent: 92, Charging: false, Name: "RAWM LEVIATHAN V4" }
                && HidBattery.RawmTold(FakeHid.Bytes("FF FF FF FF 0B 05 17 5C 01")) is { Percent: 92, Charging: true } && HidBattery.RawmTold(FakeHid.Bytes("FF FF FF FF 02 A1 7B 22 72 22")) == null && HidBattery.RawmTold(Array.Empty<byte>()) == null);
            check("charge, Realtek mice as recorded", Io(0x0BDA, 0xFFE5, 0xFFC1, 1, 1, 64, ("B5 06", "B6 05 00 22 22 02 20 03 20 03 20 03 20 03 20 03 15 05 04 0A 50")).Read() == "ZONE 51 Sage Pro 80" && Dev(0x0BDA, 0xFFE0, 0xFFC1, 1, 1, 64, "Dark X mouse", 0, ("B3 06", Put("B4 06", 64, (20, 0xAF)))).Read() == "Dark X 47+");
            check("charge, LINGBAO, Xiaomi, IPI and a gaming mouse as recorded", Ft(0x088D, 0x052F, 0xFF00, 1, 1, 33, ("0F", "0F")).Read() == "" && Io(0x2717, 0x50FC, 0xFF03, 0, 1, 33, ("00 00 16", "16 02 01 4C")).Read() == "Xiaomi Mi Mouse 4 Pro 76"
                && Io(0x391D, 0x1A2E, 0xFF04, 1, 1, 21, ("08 02 00 00 00 F5", "08 02 00 00 04 01 01 1F 00 D0")).Read() == "VGN Dragonfly F1 V2 SE+ 31" && Dev(0x258A, 0x0138, 0xFF02, 2, 1, 0, "Game mouse", 520, ("09 0C 09 01 01 00 01 00", "09 0C 09 01 01 00 01 00 64")).Read() == "Game 100");
            check("charge, Xiaomi Gaming Mouse 2: still asking, charging", Ft(0x2717, 0x5111, 0xFFEF, 1, 1, 64, ("05 01 16", "05 01 16 03 02 37")).Read() == "Xiaomi Gaming Mouse 2 55+" && Ft(0x2717, 0x5111, 0xFFEF, 1, 1, 64, ("05 01 16", "05 11 16 03 02 37")).Read() == "");
            check("charge, ROCCAT Kone XP Air: its cable, its receiver", Ft(0x1E7D, 0x2CB2, 0xFF03, 0xFF00, 2, 30, ("06 00 44 07", "06 00 44 08 03 00 01 46")).Read() == "ROCCAT Kone XP Air 70"
                && Ft(0x1E7D, 0x2CB6, 0xFF03, 0xFF00, 2, 30, ("06 00 00 04", "06 00 00 08"), ("06 00 00 05", Put("06 00 00 08", 30, (13, 1))), ("06 01 44 07", "06 01 44 08 03 00 01 46")).Read() == "ROCCAT Kone XP Air 70"
                && Off(Ft(0x1E7D, 0x2CB6, 0xFF03, 0xFF00, 2, 30, ("06 00 00 04", "06 00 00 08"), ("06 00 00 05", "06 00 00 08"))));
            check("charge, mice that tell by themselves: nothing is sent", new[]
            {
                (Dev(0x04F3, 0x026F, 0x0A, 0, 1, 32, "X23 Pro Receiver", 0, ("", "04 01 02 02 3C")), "EWEADN X23 Pro 60"), (Io(0x04F3, 0x026E, 0x0A, 0, 1, 32, ("", "04 01 01 01 3C 01 00 00 01 11 00 01")), "Solakaka SM809 Pro 60+"),
                (Io(0x248A, 0x5B4A, 0xFF05, 1, 2, 9, ("", "09 48")), "LEOBOG GM5 SE 72"), (Io(0x1D57, 0xA001, 0xFF01, 1, 1, 5, ("", "11 10 48 01 63")), "EWEADN G2 99"),
            }.All(x => x.Item1.Read() == x.Item2 && x.Item1.Ports[0].Asked.Count == 0));
            FakeHid Sxs(string answer) => Ft(0xB6A4, 0x40C1, 0xFF01, 1, 1, 41, ("06 00 00 81 01 00 00 00 03", answer));
            check("charge, SXS mice as recorded; off, an older answer", Sxs("06 00 00 81 01 00 00 00 03 01 E4 03").Read() == "AULA SC580 EVO 100+" && Off(Sxs("06 00 00 81 01 00 00 00 03 01 00")) && Sxs("06 00 00 81 07 00 00 00 03 01 58").Read() == ""
                && Ft(0xB6A4, 0x4101, 0xFF01, 1, 1, 41, ("06 00 01 81 01 00 00 00 03", "06 00 01 81 01 00 00 00 03 01 CB")).Read() == "SXS-W910 75+" && Ft(0xB832, 0x0011, 0xFF01, 1, 1, 41, ("06 00 10 81 01 00 00 00 03", "06 00 10 81 01 00 00 00 03 01 1F 08")).Read() == "FURYCUBE G11 31");
            var dw = Io(0x04A5, 0x800A, 0xFF03, 0, 1, 16, ("08 B4 15", "00"));
            dw.Ports.Add(new FakeHid.Port { Vendor = 0x04A5, Product = 0x800A, Interface = 1, Page = 0xFF04, In = 16, Out = 0, Answers = new[] { FakeHid.Bytes("09 01 85 00 C8") } });
            check("charge, ZOWIE DW: from the voltage, and only the one request", dw.Read() == "ZOWIE DW 50" && dw.Ports[0].Asked.Count == 1 && Text(dw.Ports[0].Asked[0]) == Put("08 B4 15", 16));
            check("charge, HUAWEI, IQUNIX and HECATE mice", Io(0x12D1, 0x10DD, 0xFFB0, 1, 1, 64, ("05 20 00 1A 06", "05 20 00 1A 06 00 00 00 37 01")).Read() == "HUAWEI Mouse CD28 55+" && Io(0x12D1, 0x10DD, 0xFFB0, 1, 1, 64, ("05 20 00 1A 06", "05 20 00 1A 06 00 00 FE 37 01")).Read() == ""
                && Dev(0x320F, 0x5048, 0xFF1C, 0x92, 1, 64, "IQUNIX EV", 0, ("04 00 00 1A", "04 00 00 1A 00 00 00 01 4D")).Read() == "IQUNIX EV 77");

            // ---- keyboards ----
            check("charge, Evision keyboards: the counter, the request read back, no keyboard", Io(0x3738, 0x00C5, 0xFF1C, 0x92, 1, 64, ("04 01 00 1A 00", "04 01 00 1A 00 00 00 00 48 01")).Read() == "ENDORFY Thock V2 75% Wireless 72+" && Io(0x3738, 0x00C5, 0xFF1C, 0x92, 1, 64, ("04 01 00 1A 00", "04 07 00 1A 00 00 00 00 48 01")).Read() == ""
                && Io(0x3738, 0x00C5, 0xFF1C, 0x92, 1, 64, ("04 01 00 1A 00", "04 01 00 1A 00")).Read() == "" && Off(Io(0x3738, 0x00C5, 0xFF1C, 0x92, 1, 64, ("04 01 00 1A 00", "04 01 00 FF"))));
            var son = Dev(0x342D, 0xE479, 0xFF60, 0x61, 1, 33, "EPOMAKER P75", 0, ("00 20 01", "20 01 00 48"));
            check("charge, SONiX keyboards: only the first question", son.Read() == "EPOMAKER P75 72" && son.Ports[0].Asked.Count == 1 && son.Ports[0].Asked[0][32] == 0x21 && Off(Dev(0x342D, 0xE479, 0xFF60, 0x61, 1, 33, "EPOMAKER P75", 0, ("00 20 01", "20 01 00 00"))));
            check("charge, ATK and VGN keyboards", Io(0x373B, 0x114E, 0xFF60, 0x61, 1, 33, ("00 02 96 24", "02 96 24 4D 00")).Read() == "ATK A98 77" && Io(0x373B, 0x114E, 0xFF60, 0x61, 1, 33, ("00 02 96 24", "02 96 24")).Read() == ""
                && Io(0x391D, 0x2A04, 0xFF60, 0x61, 1, 64, ("06 87 00 00 01", "06 87 00 00 01 00 02 37 10")).Read() == "VGN V98Pro V4 55+"
                && Io(0x373B, 0x1200, 0xFF60, 0x61, 1, 33, ("00 AA 10", "AA 10 00 00 00 01 00 00 5A"), ("00 AA 30", "AA 30 00 00 00 02 00 00 5A 02")).Read() == "ATK YOGO 75 90+");
            var by = HidBattery.BytechAsk(6);
            check("charge, Bytech: the check byte", by[63] + by.Take(63).Sum(b => b) is var all && (all & 0xFF) == 0xFF);
            var pieces = HidBattery.BytechAsk(9).Chunk(14).Select((x, i) => HidBattery.Piece(9, i + 1, 5, x)).ToArray();
            check("charge, the packet in pieces: the frames and the confirmations as described", Text(pieces[0]).StartsWith("09 66 05 01 8E 09 87 00 00 01") && pieces[0][19] == 0x8B && Text(pieces[1]).StartsWith("09 66 05 82 0E")
                && Text(HidBattery.PieceTaken(pieces[0])).StartsWith("09 66 05 01 80 EC") && Text(HidBattery.PieceTaken(pieces[1])).StartsWith("09 66 05 82 00 ED"));
            string told = Text(HidBattery.Piece(9, 1, 1, FakeHid.Bytes("09 87 00 00 01 00 02 4A 00 00 00")));
            var whole = Io(0x373B, 0x1242, 0xFF60, 0x61, 1, 20, pieces.Select((p, i) => (Text(p), Text(HidBattery.PieceTaken(p)) + (i == 4 ? "|" + told : ""))).ToArray());
            check("charge, the packet in pieces: asked, answered and confirmed", whole.Read() == "ATK A87 Ultra 74" && whole.Ports[0].Asked.Count == 6 && Io(0x373B, 0x1242, 0xFF60, 0x61, 1, 20, (Text(pieces[0]), Text(HidBattery.PieceTaken(pieces[0])))).Read() == "");
            string Nu(int value) { var a = FakeHid.Bytes(Put("AA 05 00 00 01 20 00 00", 65, (8, value))); a[3] = (byte)a.Skip(4).Sum(b => b); return Text(a); }
            check("charge, NuPhy; a wrong sum", Io(0x19F5, 0x8F01, 1, 0, 1, 65, ("00 55 05 00 21 01 20", Nu(0xB2))).Read() == "NuPhy WH80 50+" && Io(0x19F5, 0x8F01, 1, 0, 1, 65, ("00 55 05 00 21 01 20", Put("AA 05 00 01 01 20 00 00 50", 65))).Read() == "");
            string Evo(int command, int value) { var a = FakeHid.Bytes(Put("AA 00 0F", 65, (1, command), (8, value ^ 0x0F))); a[3] = (byte)a.Skip(4).Sum(b => b); return Text(a); }
            check("charge, EVO75s: the profile in use, then its charge", Io(0x19F5, 0x8F17, 1, 0, 1, 65, ("00 55 04 00 10 10", Evo(4, 2)), ("00 55 05 00 A1 01 A0 00", Evo(5, 0xAA))).Read() == "EVO75s 42+");
            check("charge, Royal Kludge, Icefall and iKBC", Ft(0x258A, 0x0193, 0xFF00, 1, 1, 520, ("09 87 00 00 01 00 02", "09 87 00 00 01 00 02 00 64 11")).Read() == "Royal Kludge S85 100+" && Ft(0x258A, 0x0193, 0xFF00, 1, 1, 520, ("09 87 00 00 01 00 02", "09 87 00 00 01 00 02")).Read() == ""
                && Io(0x379A, 0x0921, 0xFF87, 0x20, 1, 64, ("06 1F 00 00 02 21", "06 1F 00 00 0A E3 00 55 64 01")).Read() == "Icefall PRO G375 100");

            // ---- headsets ----
            FakeHid Hec(int pid, string ask, string answer) => Io(0x35BB, pid, 0xFF02, 2, 1, 64, (ask, answer));
            check("charge, HECATE: the receiver, the cable, the request read back", Hec(0xA008, "D0 35 BB 01", "D0 35 BB 0A 00 01 49 00").Read() == "HECATE G5 73" && Hec(0xA23E, "E0 35 BB 01", "E0 35 BB 07 00 01 28 01").Read() == "HECATE G5 Max V2 40+" && Hec(0xA008, "D0 35 BB 01", "D0 35 BB 01").Read() == "");
            FakeHid Xib(int pid, params (string, string)[] script) => Io(0x36F9, pid, 0xFF90, 1, 1, 64, script);
            check("charge, XIBERIA: both questions; the constant 100 of one of them", Xib(0xF001, ("55 65 00", "55 65 00 49")).Read() == "XIBERIA T10 73" && Xib(0xF001, ("55 65 00", "55 65 00 00"), ("55 10 01", "55 10 01 00 01 00 00 C0")).Read() == "XIBERIA T10 64"
                && Xib(0xF002, ("55 65 00", "55 65 00 64"), ("55 10 01", "55 10 01 0B 01 64 4A 52")).Read() == "XIBERIA K06S 82" && Off(Xib(0xF002, ("55 10 01", "55 10 01 08 00 64 4A 00"))));
            var merc = new[] { ("AA 01", "AA 01 00 00 00 07 12"), ("AA 03 00 01 04 01 00 FE 94", "AA 03 04 5C FE 00 01"), ("AA 03 00 01 04 01 00 FE 78", "AA 03 04 48 00 00 00") };
            var strange = Ft(0x373B, 0x107C, 0xFF22, 1, 0, 64, ("AA 01", "AA 01 00 00 00 08"), merc[1], merc[2]);
            check("charge, ATK Mercury: another firmware is not asked further", Ft(0x373B, 0x107C, 0xFF22, 1, 0, 64, merc).Read() == "ATK Mercury 72" && strange.Read() == "" && strange.Ports[0].Asked.Count == 1);
            var graph = new[] { ("AA 01 00", "AA 01 00 00 03 09 FF 25 12 04 17 08"), ("AA 03 00 01 04 01 00 F9 F8", "AA 03 04 C0 F9 00 01 F9 F8"), ("AA 03 00 01 10 01 00 F9 D0", "AA 03 10 40 E1 33 00 80 EE 36 00 C8 B8 3D 00 5A 00 00 00") };
            check("charge, IO Graphite 2 Pro as recorded", Ft(0x4C4A, 0x4155, 0xFF22, 1, 0, 64, graph).Read() == "IO Graphite 2 Pro 90");
            FakeHid Go(string answer) => Ft(0x0B05, 0x18D6, 0xFF00, 1, 3, 64, ("FF 08 00 FD 04 12 F1 03 52 01", answer));
            check("charge, ROG Strix Go as recorded: in use, charging, an old answer, off", Go("FF 1B 05 FE 12 04 1F 14 01 03 05 A0 0E 40 12 01 00 17 25 05 20 B4 00").Read() == "ASUS ROG Strix Go 2.4 50" && Go("FF 1B 05 FE 12 04 1F 14 01 0A 01 1E 0F 40 12 01 01 17 25 05 20 B4 00").Read() == "ASUS ROG Strix Go 2.4 25+"
                && Off(Go("FF 01 00 FE 12 04 1F 14 01 03 05 7F 0E 40 12 01 01 17 25 05 20 B4 00")) && Off(Go("FF 1B 05 FE 00 00 00 00 00 00 05")));
            var a3 = Io(0x260D, 0x2043, 0x8C, 1, 3, 64, ("02 12 01 00", Put("02 12 01 00 5C", 64, (62, 0x4C), (63, 0x5E))));
            check("charge, DAREU A3 MAX: its owner's answer, the sum of the question, a wrong sum", a3.Read() == "DAREU A3 MAX 92" && a3.Ports[0].Asked[0][62] == 0x71 && a3.Ports[0].Asked[0][63] == 0x12 && Io(0x260D, 0x2043, 0x8C, 1, 3, 64, ("02 12 01 00", Put("02 12 01 00 5B", 64, (62, 0x4C), (63, 0x5E)))).Read() == "");
            check("charge, VGN Siren V2 and iKF", new[] { ("02 0B 01 00 07", "80"), ("02 0B 01 00 FF", "10") }.All(x => HubSiren(x.Item1).Read() == "VGN Siren V2 " + x.Item2) && HubSiren("02 0B 01 00 0A").Read() == ""
                && Io(0x38B1, 0x3411, 0xFF00, 1, 1, 64, ("02 55 80 00 06 00 FF", "03 55 80 00 08 00 FF 01 04 0C 49 00 00 AA")).Read() == "iKF-V11 Pro 73" && Io(0x38B1, 0x3411, 0xFF00, 1, 1, 64, ("02 55 80 00 06 00 FF", "03 55 80 00 08 00 FF 01 FF 0C 49 00 00 AA")).Read() == "");
            const string g735 = "F2 01 05 1E FA 82 40 CE 00 00 00 20 00 00 00 00 ";
            check("charge, Logitech G735: where the level is, then the level; the headset is off", Io(0x046D, 0x0AD8, 0xFF03, 1, 1, 271, (g735 + "00 0B 01 04", Put("F2 00", 271, (17, 0x0B), (18, 2))), (g735 + "02 0B", Put("F2 00", 271, (16, 2), (17, 0x0B), (18, 41), (19, 40), (20, 1)))).Read() == "Logitech G735 41+"
                && Off(Io(0x046D, 0x0AD8, 0xFF03, 1, 1, 271, (g735 + "00 0B 01 04", Put("F2 00", 271, (16, 0xFF), (17, 2), (18, 0x0B))))));
            string Mao(int level) { var a = FakeHid.Bytes(Put("C4 0B 00 00 04 42 00", 64, (7, level))); int s = -a.Take(9).Sum(b => b) & 0xFFFF; (a[9], a[10]) = ((byte)s, (byte)(s >> 8)); return Text(a); }
            var mic = Io(0x352F, 0x040E, 0x0C, 1, 3, 64, ("C4 09 00 00 04 42 00 ED FE", Mao(87)));
            check("charge, MAONO microphones: the sum and the level", mic.Read() == "MAONO PD200W 87" && mic.Reader.Read()[0].Kind == DeviceKind.Other && Io(0x352F, 0x040E, 0x0C, 1, 3, 64, ("C4 09", "C4 0B 00 00 04 42 00 57 00 00 00")).Read() == "");

            // ---- gamepads ----
            check("charge, BIGBIG WON: level and state, a wrong sum", Io(0x413D, 0x2104, 0xFF7A, 1, 1, 65, ("00 A5 04 04 AD", "A5 06 04 4F 00 FE")).Read() == "BIGBIG WON 79" && Io(0x413D, 0x2104, 0xFF7A, 1, 1, 65, ("00 A5 04 04 AD", "A5 06 04 4F 01 FF")).Read() == "BIGBIG WON 79+" && Io(0x413D, 0x2104, 0xFF7A, 1, 1, 65, ("00 A5 04 04 AD", "A5 06 04 4F 01 00")).Read() == "");
            check("charge, Legion Go: both halves, one of them asleep, nothing sent", Io(0x17EF, 0x61EB, 0xFFA0, 3, 2, 64, ("", "04 3C 74 01 00 64 04 63 04 01")).Read() is var halves && halves.Split(", ") is { Length: 2 } && halves.Contains("100+") && halves.Contains("99+")
                && Io(0x17EF, 0x61EB, 0xFFA0, 3, 2, 64, ("", "04 3C 74 01 00 00 00 4B 01 01")).Read().EndsWith(" 75") && Off(Io(0x17EF, 0x61EB, 0xFFA0, 3, 2, 64, ("", "04 3C 10 01 00 00 00 00 00 01"))));
            check("charge, GameSir: Cyclone 3 and G7 Pro", Io(0x3537, 0x10ED, 0xFF7A, 1, 1, 64, ("00 20 00 04 24", Put("20 00 23", 64, (21, 45)))).Read() == "GameSir Cyclone 3 45" && Io(0x3537, 0x10B9, 0xFFF0, 0x40, 1, 64, ("0F 0B", Put("12 01", 64, (35, 1), (36, 60)))).Read() == "GameSir G7 Pro 60+");
            var pro3 = Io(0x2DC8, 0x6012, 1, 5, 0, 34, ("", Put("01", 34, (14, 0xB2))));
            check("charge, 8BitDo Ultimate 2: read from the report of its sticks, nothing sent", pro3.Read() == "8BitDo Ultimate 2 Wireless 50+" && pro3.Ports[0].Asked.Count == 0);
        }

        /// <summary>A frame of the common protocol with its sum.</summary>
        static string HubFrame(int command, int level, int charging)
        {
            var a = new byte[17];
            (a[0], a[1], a[5], a[6], a[7]) = (8, (byte)command, 2, (byte)level, (byte)charging);
            a[16] = (byte)(0x55 - a.Sum(b => b));
            return BitConverter.ToString(a).Replace('-', ' ');
        }

        /// <summary>Asked by a feature report, answered beside it.</summary>
        static FakeHid HubNano(ushort vendor, ushort pid, string answer)
        {
            var h = new FakeHid();
            h.Ports.Add(new FakeHid.Port { Vendor = vendor, Product = pid, Interface = 1, Page = 0xFF10, Usage = 1, In = 65, Out = 65, Feature = 9, Title = "", Script = { ("00 82", answer) } });
            return h;
        }

        static FakeHid HubSiren(string answer)
        {
            var h = new FakeHid();
            h.Ports.Add(new FakeHid.Port { Vendor = 0x391D, Product = 0x0003, Interface = 1, Page = 0x8C, Usage = 1, In = 13, Out = 65, Title = "", Script = { ("02 0B 01", answer) } });
            return h;
        }
    }
}
