using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace EdgeMixer
{
    /// <summary>
    /// Devices known from BatteryHub (github.com/ferloom/Wireless-Device-Battery-Monitor, GPL-3.0-or-later): their numbers, what they are asked and how they answer.
    /// See docs/hid-charge.md, also for what was left out. Only questions about the charge and about whether the device is there: nothing that changes a mode or a setting.
    /// </summary>
    internal sealed partial class HidBattery
    {
        // A line of a table: the maker's number, the products through a receiver, after a slash those on their cable, the name.
        // With ~ the name is what the device calls itself; what follows is the brand, or nothing where it is not known.
        static IEnumerable<HidModel> Hub(DeviceKind kind, Func<HidTalk, bool, HidCharge> talk, string table, int rest = 0)
        {
            foreach (string line in table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var part = line.Split(' ', 3);
                var pids = part[1].Split('/');
                ushort vendor = Convert.ToUInt16(part[0], 16);
                bool title = part[2][0] == '~';
                string name = title ? part[2][1..] : part[2];
                int[] Numbers(int at) => at < pids.Length && pids[at] != "" ? pids[at].Split(',').Select(p => Convert.ToInt32(p, 16)).ToArray() : None;
                foreach (var m in Row(vendor, kind, name, Numbers(0), Numbers(1), null))
                    yield return m with { Talk = t => talk(t, m.Cable), Common = true, ByTitle = title, Group = title ? $"{vendor:X4}:{m.Product:X4}" : name, Rest = TimeSpan.FromMinutes(rest) };
            }
        }

        static IEnumerable<HidModel> HubModels() => HubMice().Concat(HubBoards()).Concat(HubHeadsets()).Concat(HubPads());

        static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));
        static byte SumOf(byte[] a, int from, int to) { byte s = 0; for (int i = from; i < to; i++) s += a[i]; return s; }
        static Func<IHidPort, bool> Shape(ushort page, ushort usage, int length, int mi = -1) => p => p.Page == page && p.Usage == usage && p.In == length && p.Out == length && (mi < 0 || p.Interface == mi);
        static Func<IHidPort, bool> Features(ushort page, ushort usage, int length, int mi = -1) => p => p.Page == page && p.Usage == usage && p.Feature == length && (mi < 0 || p.Interface == mi);
        /// <summary>0 with nothing that charges: the receiver answers for a device that is off.</summary>
        static HidCharge Level(HidTalk t, int level, bool charging = false) => level == 0 && !charging ? t.Gone() : HidCharge.Of(level, charging);
        static bool Titled(HidTalk t, params string[] names) => t.Ports.Any(p => p.Title != null && names.Any(n => p.Title.Contains(n, StringComparison.OrdinalIgnoreCase)));

        // ==== mice ====

        static IEnumerable<HidModel> HubMice()
        {
            IEnumerable<HidModel> Mice(Func<HidTalk, bool, HidCharge> talk, string table) => Hub(DeviceKind.Mouse, talk, table);
            return new[]
            {
                Mice((t, cable) => AskFrame(t, cable ? Ping.None : Ping.Before, 1, false), """
                3554 FB0A Dark Project Novus
                3554 F553,F54F,F53C/F54D ~
                3554 F5BC Dark Project ME5 Pro
                3554 /F526 ~Zaopin
                373B 1279 ATK A9 Air+
                3710 5501,5504 ~Pulsar
                3710 /3415 Pulsar TenZ
                3554 FB44/FB43 Attack Shark R11 Ultra
                373B 1286 ATK X1 Ultimate
                3554 F53E Dark Project Nexus
                3554 F539 ARDOR GAMING Alpha
                3554 F567 AJAZZ AJ199 4K
                3554 FB16/FB14 Lofree Hypace
                3554 FB3F IO Aurora Pro
                3554 FB50/FB51 VGN DragonFly F1 SE
                3554 FB5C Kreo Anzu
                3554 F5E4 ~Monka
                379A 3328 HATOR Quasar 3 PRO
                3554 FB2A ~Akko
                379A 0CEC HATOR Quasar 3 Ultra
                379A 3319 HATOR Quasar 3 Ultima
                373B 11F4 ATK Dragonfly A9 NB Ultra
                3554 FB23 ~DELUX
                379A 3901 HATOR Pulsar 3 Ultra
                379A 3904 HATOR Pulsar 3 PRO
                379A 0CF0 HATOR Quasar 3WL
                260D 1156 DAREU CM610 MAX
                260D 1115 DAREU A950 PRO
                260D 1261 DAREU AE6 V2
                3554 F5AC MpandaMouse 4K
                3554 F514 AJAZZ AJ179 V2
                260D /1143 Zenith Pro
                3299 00A7,00A6 ENDORFY LIV Plus Wireless
                3554 F50B,FB58/F50A ~VGN
                3554 FB3E/FB3D VGN Y2 Ultra
                3554 FB4A VGN UFO Pro
                3554 FB4B VGN UFO Ultra
                3554 FB52/FB53 VGN Y2 Master
                3554 FB54/FB55 VGN Y2 Pro Max
                391D 102D/1032 VGN Dragonfly F2 MasterGT
                391D 1039/1A33 VGN Dragonfly 3 MINI SE+
                391D 1A05 ~VGN
                391D 1A1A/101D VGN Dragonfly 3 MasterGT
                391D 1A2F/1034 VGN Dragonfly Y2 V2 MasterGT
                391D 1A30/1035 VGN Dragonfly F2 Turbo
                391D 1A31/1036 VGN Dragonfly F2 Turbo+
                391D 1A32/1038 VGN Dragonfly F1 V2 SE+
                3662 2012 PWNage Symm 3
                3738 00B0,00B1,00B2 ENDORFY LIV Wireless
                3738 00AE ENDORFY LIV Plus Wireless
                3554 F545 AJAZZ AJ139 MAX
                3554 FB07 Dark Project Nexus Ultra
                379A 3308 HATOR Quasar 3UL
                3554 F520 Teevo Terra Pro
                379A 3608 ~Stellar
                3554 FB35/FB36 AUSDOM G06
                3554 F5A9 MpandaMouse
                3554 F5A2 MpandaMouse P1
                3554 /F502 VGN / ATK Dragonfly F1
                3554 /FB59 VGN Dragonfly 3 Master
                391D /1005 VGN Dragonfly 3 Master
                35BB /D3FA,D3FC,D3FD HECATE G3M Pro
                3554 FB08 IO Aurora
                3554 /FB09 Dark Project Novus SE
                3554 F5C4 Ardor Gaming Phantom Pro
                3554 F5CC/F5CA Force One Phantom PRO
                373B 111A,1014,1015,1016,1018,1019,102E,102F,1030,1031,103C,103D,103E,1045,104A,104B,104C,105B,1065,1066,1067,1068,1069,106A ~ATK
                373B 1084,1086,1087,10AC,10C7,10C8,10CA,10CB,10CC,10E7,10E8,10E9,10FD,1106,1107,110D,110E,1116,1117,111B,1135,113E,113F,1149 ~ATK
                373B 114A,114B,114C,1157,1158,1159,115B,115C,115D,115E,11A0,11A6,11A7,11A9,11AA,11AB,11B3,11C8,11CC,11CD,11CE,11CF,11D2,11D8 ~ATK
                373B 11DD,11E3,11E5,11E7,11EC,11ED,11F0,11F2,11F3,11F5,11F6,11F7,11F9,11FD,1201,120A,120B,120D,120E,121F,1230,1245,1246,1248 ~ATK
                373B 1249,124A,124E,1256,125A,1266,1269,126C,126D,126E,126F,1270,1271,1273,1274,127A,127C,127E,127F,1285,1289,128A,128B,128C ~ATK
                373B 128D,1292,1293,1296,129B,129C,129D,12A2,12A7,12A8,12A9,12AB,12B0,12B3,12B4,12BF,12C6,12CC,12D7,12DA,12E9,12F7,12F9,12FA ~ATK
                373B 12FB,12FF,1303,1316,131A,132A,132B,133B,1340,1341,1342,1358,1359,1363 ~ATK
                35BB D019/D018 HECATE G3M Ultra
                35BB D013/D012 HECATE G5M Pro
                35BB D017/D016 HECATE G5M Ultra
                35BB D011/D010 HECATE G2M Pro
                379A 3907,3906 HATOR Pulsar 3
                379A 3930 HATOR Pulsar 4
                379A 0CEF HATOR Quasar 3
                379A 3331 HATOR Quasar 3S Pro
                379A A202 HELLYBERRY HM47
                260D 1257 DAREU AE7
                260D 1118 DAREU A950G
                260D 1112 DAREU A950 Pro
                260D 1334 DAREU A950 WING
                260D 1227,1219,1288,1108 ~
                25AA 400F ~Philips Evnia
                33E4 /4219 G-Wolves WARG 8K
                """),
                Mice((t, cable) => AskFrame(t, cable ? Ping.None : Ping.Before, 10, true), """
                25A7 FA59,FA3F ~
                25A7 FA99 CHERRY XTRFY M4 Wireless
                25A7 FA0F/FA0C AQIRYS Polaris Wireless
                """),
                Mice((t, cable) => BitMouse(t, false, cable), """
                373B /124C VXE R1 NK
                373B 1290,1291,12AF,12D1,12EA,1302,1315,1332,133E,1346,1347,1348,134B,1375 ~ATK / VXE
                373B /11DB,1264,1301 ATK A9 Pro Max 2.0 NK
                373B /1224,1263 ATK A9 Plus 2.0 NK
                373B /1223 ATK A9 2.0 NK
                373B /1305,134E ATK A9 3.0 NK
                373B /1312,12CE,137E ATK Phantom Ultimate
                373B /12DC,1368 VXE R1 SE+
                373B /1211 ATK A9 Ultimate 3.0
                373B /1213,12D2,135D VXE V3 NK
                373B /1214,1306 VXE V3 Pro NK
                373B /1215 VXE V3 Plus
                373B /1222 ATK A9 SE NK
                373B /123A ATK Ghost Ultimate
                373B /124D,1310,135B VXE R1 S NK
                373B /1251 ATK A9 Mini+
                373B /1268 ATK A9 Mini
                373B /127B VXE V3 Pro Max
                373B /1287,12F1 ATK A9 Ultimate+
                373B /1288 ATK A9 Air+
                373B /128F ATK A9 Ultra Max 2.0+
                373B /1299 ATK X1 SE Nearlink
                373B /129A VXE R1 Pro Max 2.0 NK
                373B /129E ATK Zero+
                373B /12A3,12D8,12E1,130B,1324,1325,1326,133C,133D,134C,1357,135A,135E,1369,1371,1372,1374,1385 ~ATK
                373B /12B1 VXE R2 SE NK
                373B /12D0 ATK A9 NB Ultra
                373B /12D9 ATK X1 Ultimate 2.0+
                373B /12DE ATK X1 Ultra Max 2.0+ Tri-Mode
                373B /12E3 ATK U2 Plus NK
                373B /12EC ATK X1 Air+
                373B /1300 ATK A9 Plus NK
                373B /1304,1308,1345 ATK F1 V3 Ultimate+
                373B /1307 ATK F1 V3 Ultra Max
                373B /130E ATK X1 SE NK
                373B /130F,134D ATK A9 SE 3.0 NK
                373B /1311,135C VXE R1 NK
                373B /1314 ATK A9 Ultimate
                373B /1331 ATK Zero+ Gengar Edition
                373B /1337,134F ATK A9 Plus 3.0 NK
                373B /1338,1350 ATK A9 Pro Max 3.0 NK
                373B /1343 ATK A9 Air
                373B /1344 ATK F1 V3 Ultimate
                373B /1366 VXE V3 Silent NK
                373B /1367 VXE V3 Pro Silent NK
                373B /1376 ATK X1 V3 SE NK
                """),
                Mice(HoltekNano, """
                373B /112D ATK A9 Pro
                373B /10EC ATK U2 Pro
                373B /10D8 ATK X1
                046A 0133 CHERRY MW 5500
                373B 1178 ATK A9 Pro
                373B 10F0,10F1 ~ATK
                373B 100F,1010/100D MADLIONS MAD G
                """),
                Mice((t, _) => BitMouse(t, true, false), """
                373B 12F5 ~ATK
                373B 12CD ATK Phantom Ultimate
                """),
                Mice((t, _) => AskPage(t, new byte[] { 0, 0, 0, 2, 2, 0, 0x83 }, false, true), """
                2022 2865,2869/2867 Thunderobot ML903
                3662 2004 Pwnage StormBreaker
                3662 2006 Pwnage Trinity CF
                2023 F024 MCHOSE AX5
                2023 F006 ~Darmoshark 4K dock
                2023 F038 Noir M2 Pro
                35AB 0004,0005 ~
                3842 2402 EVGA X20
                3973 0210,0211 Thunderobot X7s Pro
                3973 0214,0215 Thunderobot X7s Ultra
                3770 /0136 Hitscan Hyperlight X
                3770 /0194 Hitscan Hyperlight N
                """),
                Mice(Launcher, """
                1915 07A3 WAIZOWL OGM Cloud XS
                1915 073A Darmoshark M3 Pro Max
                1915 073E Darmoshark M3 Micro Pro
                1915 0809 Darmoshark M3 Micro V2
                1915 0810 Beast One Pro
                1915 074E HM420
                1915 0724 Lethal Gaming Gear LA-1
                1915 3301 TRIAINA 8K
                0DB0 E52E MSI VERSA WIRELESS MLG
                1915 0725,0734/072D Darmoshark M3 Pro
                1915 0746/0747 Orbital Pathfinder
                1915 0728/07A0 WAIZOWL OGM
                1915 0727 WAIZOWL OGM Wireless
                """),
                Mice((t, _) => Icarus(t), """
                7768 642C Inphic IN9 SLE
                12D1 10E5 ~
                12D1 10E3 HUAWEI Mouse HH26K
                7768 6434,642E,6425,6426,642D,6D25,6D26,6438 ~
                """),
                Mice((t, _) => Raigor(t), """
                32C2 0012,0025,FF00 ~
                1EA7 0169,0067,0002 ~
                276D 3507 HP Engineer 1
                276D 2068 Vandrox Rush
                276D 1902 Rexus QZ10
                276D 3501 ~
                09DA 0025 ~
                2B89 6209 UGREEN MU006
                2B89 0912,6206 ~
                03F0 6341 HP 330 combo
                03F0 6241 ~
                03F0 0066 HP M290
                145F 0326 Trust GXT 929 HELOX
                1956 3005 ~
                17EF 6242 Lenovo KN210
                046A C124 CHERRY MW 2300
                056E 01C8 ELECOM Precisionist
                3285 0F04 Nacon GM-190
                3938 1283 ~
                3044 EAC6 ~
                2717 5023 ~
                339B 4702 ~
                1EA7 0064,0066 ~
                32C2 0064,0066 ~
                """),
                Mice((t, _) => Telink06(t, At(0x8C, 1), 0x8A24, 0xE1FF), """
                248A FF4B RAKK Kaptan
                248A FF43 ARDOR GAMING Fury Plus
                """),
                Mice((t, _) => Telink06(t, At(0xFF01, 1), 0x8A24, 0xE1FF), """
                248A FFE2 Machenike L8 Pro
                """),
                Mice((t, _) => Titled(t, "QKM1") ? Telink06(t, At(0x8C, 1, 1), 0x8A24) : null, """
                248A FF41 QwertyKey QKM1
                """),
                Mice((t, _) => Sinowealth(t), """
                258A 002E HATOR Pulsar
                258A 009A Lenovo Legion M500
                17EF 617E Lenovo Legion M5
                17EF 618B Lenovo Legion M5 Pro
                17EF 6166 Lenovo Legion M7
                145F 0320 Trust REDEX V2
                """),
                Mice((t, _) => NearLink(t), """
                369B 0123/0043 Machenike L8 Max
                369B 0014 L8 Max 8K
                369B 0023 Thunderobot ML903
                369B 0044,0144 L8 Max
                369B 00B3 Metapanda P1
                369B 0184 IQUNIX Q101 MS
                369B 0304 ~BlackShark
                24AE 186A ~Rapoo NearLink
                12D1 10D8 HUAWEI Mouse CD26-R
                3973 0213,0212 Thunderobot X7s Pro Max
                A8A9 2222 ~
                369B 00F3,0114 Thunderobot ML9 mini
                369B 0024 Thunderobot ML903
                046A 01D3 CHERRY XTRFY M50 Wireless
                """),
                Mice((t, _) => t.Say(p => p.Page == 0xFFA0 && p.Usage == 2 && p.Out >= 33, Padded(33, 0xA0, 2, 0x25), d => (d = d.Length > 0 && d[0] == 0xA0 ? d[1..] : d).Length > 3 && Begins(d, 2, 0x25), 700) is byte[] a ? Level(t, a[a[0] == 0xA0 ? 3 : 2]) : null, """
                391D 1A18 VGN Dragonfly F1 V2 Extreme
                391D 1A29 VGN Falcon 3 Extreme+
                391D 1A2A VGN Falcon 3 Extreme
                """),
                Mice((t, _) => t.Say(p => p.Page == 0xFF10 && p.Usage == 0x10 && p.Out >= 9, Hex("20 11 00 01 01 00 01 00 08"), d => (d.Length > 17 && d[0] == 0x20 ? d[8] : d.Length > 16 ? d[7] : 0) == 8, 700) is byte[] a
                    ? Level(t, a[a[0] == 0x20 ? 17 : 16], (a[a[0] == 0x20 ? 16 : 15] & 2) == 0) : null, """
                372E 10AD VGN Dragonfly King
                9981 7002 VGN Dragonfly King
                """),
                Mice((t, _) => Mouse2255(t, 2, 1), """
                25AA 2010 ~Philips Evnia
                04E8 7021 Armaggeddon GMK-100
                A8A6 3353 Firewing K81
                A8A8 3355 ~
                1209 3A88 ~EXX 8K
                1209 5A87 ~EWEADN 8K
                25AA 2012 Philips Evnia SPK9418
                """),
                Mice((t, _) => Mouse2255(t, 0, 1), """
                391D 1A01 VGN Dragonfly 3 SE
                391D 1A03 VGN Dragonfly 3 Pro
                391D 1A09,1A0A,1A14,1A16 ~VGN
                """),
                Mice((t, _) => Mouse2255(t, 3), """
                A8A5 2266 AJAZZ AJ139P V3 MAX
                """),
                Mice((t, _) => HubEvision(t, 2), """
                320F /226D Delux M900 Pro+
                320F /225A Delux M800/M600 Ultra
                320F 228A/2271 Delux M700 Pro+
                320F /2289 Delux M800 Ultra
                320F 225B,2260,2261,227C,222F,22AF ~
                320F 2284,225F L8 Max
                320F 2298 Kondor SG7
                320F 22B5 CB Umbra
                320F 2275 AJAZZ AJ199 Pro
                17EF 6197,6198 Lenovo Legion M410
                17EF 627F Lenovo Legion M220
                320F 22B6 AULA X9 Ultra
                38EE 000D ~
                12D1 10D1 HUAWEI Mouse CD26 SE
                320F 221D Delux M618XSD
                320F 226F ~Redragon
                """),
                Mice((t, cable) => HubEvision(t, 6, hecate: true, cable: cable), """
                320F 7065,7063 ~HECATE
                320F 7067 HECATE G4K
                35BB D00B HECATE G5M Pro
                35BB D00F HECATE RX01
                320F 7062,706A,706F HECATE G3M Pro
                320F 7064 HECATE G4M Pro
                """),
                Mice((t, _) => t.Say(Shape(0xFF1C, 0x92, 64), new byte[] { 4, 0, 0, 0x1A }, d => d.Length > 9 && d[0] == 4 && d[3] == 0x1A && d[7] == 1, 1000) is byte[] a ? Level(t, a[8]) : null, """
                320F 5048 ~IQUNIX
                """),
                Mice((t, _) => t.Say(p => p.Page is >= 0xFFB0 and <= 0xFFB4 && p.Usage == 1 && p.In == 64 && p.Out == 64, new byte[] { 5, 0x20, 0, 0x1A, 6 }, d => d.Length > 9 && d[0] == 5 && d[3] == 0x1A && d[7] < 0xFE && d[9] <= 2 && (d[8] | d[9]) != 0, 600) is byte[] a
                    ? Level(t, a[8], a[9] == 1) : null, """
                12D1 10DD HUAWEI Mouse CD28
                12D1 10DB HUAWEI Mouse CD28S
                """),
                Mice((t, _) => t.Say(Shape(0xFF0A, 1, 65), new byte[] { 0, 0xAA, 0x12, 0, 0 }, d => d.Length > 5 && Begins(d, 0x55, 0x12), 600) is byte[] a ? Level(t, a[5], a[4] == 1) : null, """
                36F9 /AA10 CROCIRIS X7
                36F9 AA22/AA21 CROCIRIS X7S
                36F9 /AA23 CROCIRIS X7 Pro Max
                36F9 /AA25 CROCIRIS X7 Ultra Max
                36F9 AA20 CROCIRIS X7
                """),
                Mice((t, _) => ScyroxCard(t), """
                395A 0004/0003 SCYROX V12L
                395A /0005 SCYROX V12M
                395A 0008/0007 SCYROX V12L Ultra
                395A /0009 SCYROX V12M Ultra
                395A 000C/000B SCYROX V6S
                395A 000E/000D SCYROX V8s
                395A 0010/000F SCYROX V10
                395A 0012/0011 SCYROX LX08
                395A 000A SCYROX V12M Ultra
                """),
                Mice((t, _) => ScyroxProfile(t), """
                395A 0006 SCYROX V12M
                """),
                Mice((t, _) => t.Link(t.Port(p => At(0xFF02, 2)(p) && p.Feature > 5), true)?.GetFeature(6) is byte[] a && a.Length > 5 && a[0] == 6 && a[2] == 2 ? Level(t, a[5]) : null, """
                3554 FC0A Zebronics Wireless Mouse
                """),
                // while it charges it tells the voltage of the charger
                Mice((t, _) => DeluxM800(t) is HidCharge c ? c.Charging ? t.Gone() : c with { Name = null } : null, """
                17EF 61AF Lenovo Legion M6X
                17EF 61B7,61B8 Lenovo Legion M6X Pro
                """),
                Mice((t, _) => Semico(t, null), """
                17EF 61E7 Lenovo MK9 Pro
                0DB0 CBE2 MSI VERSA 300 Wireless
                """),
                Mice(AjazzSame, """
                363C EA01/EA00 AUSDOM M06 Pro
                363C EA03 AUSDOM M05 Pro
                363C FD02/FD01 AUSDOM G03 SE
                363C FD06/FD05 AUSDOM G03 MAX
                363C FD08/FD07 AUSDOM G02
                363C FD0A/FD09 AUSDOM G02 Max
                363C FF93/FF92 AUSDOM G04 AIR
                363C FF95/FF94 AUSDOM G03 AIR
                363C FF99/FF98 AUSDOM G03 Pro
                363C FF9B/FF9A AUSDOM G04 Pro
                363C FF9D/FF9C AUSDOM G04 Ultra
                363C FF9F/FF9E AUSDOM G03 Ultra
                373B 1148,1196/1147 ATK A9 Pro Max
                """),
                Mice((t, _) => AtkNear(t), """
                373B 108C/108B ATK X1 Nearlink
                373B 1179/1156 ATK F1 Nearlink
                373B 11B5 ATK A9 Ultimate Nearlink
                """),
                Mice((t, _) => Niceboy(t), """
                331A 502D Genesis Zircon 660
                331A 502E Genesis Zircon 660 Pro
                331A 503C Genesis Zircon 500 G2
                """),
                Mice((t, _) => t.Feat(t.Port(Features(0xFF00, 1, 64, 2)), Padded(64, 3, 0x22, 0x50, 0, 2, 0x4F, 0x81), 50, 5, a => a.Length > 6 && a[0] == 3 && a[2] == 0 && a[4] == 2) is byte[] a ? PowerByte(a[6]) : null, """
                331A 503F/5032 Genesis Zircon 880 Pro
                """),
                Mice((t, _) => SoraV3(t), """
                093A EB02/E010 Ninjutso Sora V3
                """),
                Mice((t, _) => Sora8K(t), """
                1915 AE8A,AE8C Ninjutso Sora V2 8K
                """),
                Mice((t, _) => t.Say(p => p.Page == 0xFFCA && p.Usage == 1 && p.Out == 64, Padded(64, 0x4E, 2, 0x81, 0, 0xB0), d => d.Length >= 27 && Begins(d, 0x4E, 2, 0x97), 1500) is byte[] a ? Level(t, Low(a, 17), (a[22] & 1) != 0) : null, """
                1E71 2101/2129 NZXT Lift Elite
                """),
                Mice((t, _) => Piao(t), """
                372E 1014 IPI PIAO
                """),
                Mice((t, _) => Rawm(t), """
                1915 2346,232A,232B,2335,2336,233B,233C,2347,234B RAWM
                """),
                Mice((t, cable) => t.Say(p => p.Page == (cable ? 0xFF13 : 0xFF00) && p.In == 65 && p.Out == 65, new byte[] { 0, 0x90, 0x0A }, d => d.Length > 5 && Begins(d, 0x90, 0x0A), 700) is byte[] a ? a[2] == 4 ? Level(t, a[5]) : t.Gone() : null, """
                1E7D /2C92 ROCCAT Kone Pro Air
                """),
                Mice(KoneXp, """
                1E7D 2CB6/2CB2 ROCCAT Kone XP Air
                """),
                Mice((t, _) => Listened4(t, At(0x0A, 0), 32, a => a[0] == 4 && (a[1] | a[2] | a[3]) != 0, 4, 5) is HidCharge c ? t.Product == 0x026F && Titled(t, "X23") ? c with { Name = "EWEADN X23 Pro" } : c : null, """
                04F3 026F/026E Solakaka SM809 Pro
                """),
                Mice((t, _) => Listened4(t, At(0xFF05, 1, 2), 9, a => a[0] == 9, 1, -1), """
                248A 5B4A LEOBOG GM5 SE
                """),
                Mice((t, _) => Listened4(t, At(0xFF01, 1), 5, a => a[0] == 0x11 && a[3] == 1, 4, -1), """
                1D57 A001 EWEADN G2
                """),
                Mice((t, _) => t.Say(At(0xFF0F, 1), Padded(16, 0x0E, 0x20), d => d.Length > 9 && Begins(d, 0x0E, 0x20), 700) is byte[] a ? (a[9] & 0x80) == 0 ? t.Gone() : PowerByte(a[8]) : null, """
                32C2 0027 Havit Houyi
                """),
                Mice((t, _) => t.Say(Shape(0xFFB5, 1, 8), Padded(8, 0xB5, 1), d => d.Length > 3 && Begins(d, 0xB5, 1) && d[3] != 0, 700) is byte[] a ? PowerByte(a[3]) : null, """
                32C2 0018 ~
                """),
                Mice((t, _) => t.Say(p => p.Interface == 1 && p.Page == 0xFF && p.Usage == 1 && p.In == 65 && p.Out == 65, new byte[] { 0, 0x0C }, d => d.Length > 2 && d[0] == 0x0C && d[1] != 0, 700) is byte[] a ? Level(t, a[1]) : null, """
                2F0E 0203 FNATIC BOLT
                """),
                Mice((t, _) => t.Feat(t.Port(p => p.Page == 0xFFEF && p.Feature == 64), Padded(64, 5, 1, 0x16), 50, 5, a => a.Length > 5 && a[0] == 5 && a[1] == 1 && a[2] == 0x16 && a[3] >= 2 && a[4] is >= 1 and <= 4) is byte[] a ? Level(t, a[5], a[4] == 2) : null, """
                2717 5111/5110 Xiaomi Gaming Mouse 2
                """),
                Mice((t, _) => t.Say(Shape(0xFF03, 0, 33), new byte[] { 0, 0, 0x16 }, d => (d.Length > 3 && Begins(d, 0x16, 2, 1)), 800) is byte[] a ? Level(t, a[3]) : null, """
                2717 50FC Xiaomi Mi Mouse 4 Pro
                """),
                Mice((t, _) => ZowieDw(t), """
                04A5 800A ZOWIE DW
                04A5 8008 ZOWIE U2
                """),
                Mice((t, _) => Mouse86(t), """
                36A4 4001/4000 GAMEBOOSTER GB-WM18W
                B6A4 4001/4000 ~OMW950
                B6A4 40C1 AULA SC580 EVO
                B6A4 40A1 Fantech KANATA WG9RD
                B6A4 4091 EWEADN G2 SE
                B6A4 /4100 W908
                36A4 /4080 EGA M15
                36A4 4081 GPW-II
                B832 0011/0010 FURYCUBE G11
                """),
                Mice((t, _) => t.Say(p => p.Page == 0xFF04 && p.Usage == 1 && p.In is 21 or 64 && p.Out == p.In, new byte[] { 8, 2, 0, 0, 0, 0xF5 }, d => d.Length >= 10 && Begins(d, 8, 2, 0) && (d[3] & 0x10) == 0 && d[4] == 4 && d[6] == 1 && SumOf(d, 0, 10) == 0xFF, 800) is byte[] a ? PowerByte(a[7]) : null, """
                391D 1A2E VGN Dragonfly F1 V2 SE+
                391D 1A37 VGN Dragonfly F1 V2 Pro+
                372E 10F9/10F8 IPI WU
                """),
                Mice((t, _) => t.Feat(t.Port(Features(0xFF02, 2, 520)), new byte[] { 9, 0x0C, 9, 1, 1, 0, 1, 0 }, 40, 5, a => a.Length > 8 && a[0] == 9 && a.AsSpan(2, 6).SequenceEqual(new byte[] { 9, 1, 1, 0, 1, 0 }) && a[8] != 0) is byte[] a ? Level(t, a[8]) : null, """
                258A 0138 ~
                """),
                Mice((t, _) => Realtek(t, "B3 05", "B3 06", "B5 05"), """
                0BDA FFE0 ~
                """),
                Mice((t, _) => Realtek(t, "B5 06"), """
                0BDA FFE5 ZONE 51 Sage Pro
                """),
                Mice((t, _) => t.Link(t.Port(Features(0xFF00, 1, 33)), true)?.GetFeature(0x0F) is byte[] a && a.Length >= 20 && a[0] == 0x0F && Encoding.ASCII.GetString(a, 7, 4) == "M536" && a[13] == 'L' && a[14] == 'X' && a[19] == 0 ? Level(t, a[18]) : null, """
                088D 052F LINGBAO M1 Pro
                """),
                Mice((t, _) => t.Say(Shape(0xFF0A, 1, 65), LauncherAsk(1), d => d.Length >= 64 && d[0] == 1 && d[3] == 1 && d[4] == 1 && d[6] == 0x15 && d[7] == 0x19 && SumOf(d, 0, 64) == 0xA1, 600) is byte[] a ? Level(t, a[11], a[10] == 1) : null, """
                1915 0801 ~Darmoshark
                1915 0805 Darmoshark M3 Ultra
                """),
                Mice((t, _) => Rapoo56(t, "00 80 01 00 00 00 00 00 7E"), """
                24AE 189F Rapoo VT3SE
                1956 3001 Bloody R36
                """),
                Mice((t, _) => RapooTells(t, false), """
                24AE 185A Rapoo VT9 PRO
                24AE 1200 Rapoo VT9 Air
                24AE 1601 Rapoo VT9 Pro 4K
                24AE 1235 ~Rapoo
                24AE 1211 Rapoo VT9 Pro
                24AE 1870 Rapoo MT760
                """),
                Mice((t, _) => RapooTells(t, true), """
                24AE 1214 ~Rapoo
                """),
                Mice((t, _) => MchoseTurned(t), """
                3837 100A,1012 ~MCHOSE
                41E4 1102/1101 MCHOSE A5 V2 Ultra
                """),
                Mice((t, _) => Titled(t, "a5 ultra", "g3 mouse 8k", "ax5 promax") ? MchoseTurned(t) : null, """
                0BDA 4762 ~MCHOSE
                """),
                Mice((t, _) => MchoseInfo(t, At(0xFF01, 1), null), """
                3837 101C,101D ~MCHOSE
                """),
                Mice((t, _) => Aula8K(t, title => title.StartsWith("AULA", StringComparison.OrdinalIgnoreCase)), """
                320F 22BA ~AULA
                """),
                Mice((t, _) => Vaxee(t), """
                3710 5602/9604 Pulsar eS
                """),
                Mice((t, _) => Keychron8K(t), """
                3434 D05A ~Keychron
                3434 /D062 Keychron BM25
                3434 /D09D Keychron G6 HE 8K
                362D D107,D108 JZ M5
                """),
            }.SelectMany(m => m);
        }

        static HidCharge HoltekNano(HidTalk t, bool cable) =>
            Beside(t, At(0xFF10, 1), Padded(9, 0, 0x82), d => d.Length > 9 && d[0] == 0x82, 700) is not byte[] a ? null : a[9] == 0 && !cable ? t.Gone() : PowerByte(a[8]) ?? t.Gone();

        static byte[] LauncherAsk(byte whom)
        {
            var ask = Padded(65, 0, whom, 0, 0x81, 1);
            ask[64] = (byte)(0xA1 - SumOf(ask, 1, 64));
            return ask;
        }

        static HidCharge Launcher(HidTalk t, bool cable)
        {
            byte whom = (byte)(cable ? 0x01 : 0x41);
            if (t.Say(Shape(0xFF0A, 1, 65), LauncherAsk(whom), d => d.Length > 6 && d[0] == whom && d[1] == 0 && d[2] is 0x8C or 0x8E, 600) is not byte[] a) return null;
            return Level(t, a[6], a[5] is 1 or 3 || a[5] == 2 && a[2] == 0x8C);   // 2 with the second answer: full
        }

        static HidCharge Icarus(HidTalk t) => t.Say(Shape(0xFFB2, 1, 64), new byte[] { 6, 5 }, d => d.Length > 13 && (Begins(d, 6, 5) && d[2] is 0x24 or 0x26 || Begins(d, 6, 0xFA, 3) && d[5] == 3), 700) is not byte[] a ? null
            : a[1] == 5 ? Level(t, a[13]) : Level(t, a[6], a[7] == 1);

        /// <summary>0: nobody there. 40: there, the level not known yet.</summary>
        static HidCharge Raigor(HidTalk t) => t.Say(Shape(0xFFB5, 1, 8), Padded(8, 0xB5, 5), d => d.Length > 7 && (Begins(d, 0xB5, 5, 0x94, 4) || Begins(d, 0xB5, 0x67)), 700) is not byte[] a ? null
            : a[a[1] == 5 ? 6 : 7] is var level && level == 0x40 ? null : Level(t, level);

        /// <summary>The mouse says its own number, as one of these; other makers use the chip too.</summary>
        static HidCharge Telink06(HidTalk t, Func<IHidPort, bool> where, params int[] own)
        {
            if (t.Feat(t.Port(p => where(p) && p.Feature >= 21), Padded(21, 0x51, 6), 40, 5, a => a.Length > 12 && Begins(a, 0x51, 6, 1) && own.Contains(a[4] << 8 | a[5]) && a[12] <= 1) is not byte[] a) return null;
            return (a[10] & 15) is not 0 and < 8 ? t.Gone() : Level(t, a[11], a[12] == 1);   // without the bit the receiver repeats an old level
        }

        static HidCharge NearLink(HidTalk t) => t.Say(p => p.Page == 0xFFA0 && p.Usage == 2 && p.In == 64 && p.Out >= 64, Padded(64, 0xA0, 2), d => d.Length > 22 && Begins(d, 0xA1, 2) && d[20] == 2 && d[21] == 0x25, 700) is byte[] a ? Level(t, a[22]) : null;

        /// <summary>One request of Evision with a counter that comes back. <paramref name="form"/>: 0 and 6 keyboards, 2 mice.</summary>
        static HidCharge HubEvision(HidTalk t, byte form, bool hecate = false, bool cable = false, int fixedTag = 0)
        {
            int tag = hecate ? 0x20 : fixedTag;
            if (tag == 0) t.Memory["tag"] = tag = (t.Memory.TryGetValue("tag", out var last) ? (int)last : 0) % 0xFFFF + 1;
            if (t.Say(p => Shape(0xFF1C, 0x92, 64)(p), new byte[] { 4, (byte)tag, (byte)(tag >> 8), 0x1A, form }, d => d.Length > 9 && d[0] == 4 && d[3] is 0x1A or 0xFF && (hecate || Low(d, 1) == tag) && (d[3] == 0xFF || d[5] == 0 && d[6] == 0 && (d[8] | d[9]) != 0), 1500) is not byte[] a) return null;
            if (a[3] == 0xFF) return t.Gone();
            return a[9] > 2 ? null : Level(t, a[8], hecate ? a[9] == 2 || a[9] == 1 && cable : a[9] != 0);
        }

        static HidCharge ScyroxCard(HidTalk t)
        {
            var ask = Padded(64, 8, 0x2E);
            ask[63] = SumOf(ask, 0, 63);
            return t.Say(Shape(0xFF00, 2, 64), ask, d => d.Length > 6 && d[0] == 8 && d[1] is 0x0E or 0x2E && d[6] == 1, 800) is byte[] a ? Level(t, a[4], a[5] == 1) : null;
        }

        /// <summary>It sends the frames of all its profiles; the level is in the one that is in use.</summary>
        static HidCharge ScyroxProfile(HidTalk t)
        {
            var ask = Padded(64, 8, 1);
            ask[63] = 9;
            return t.Say(Shape(0xFF00, 2, 64), ask, d => d.Length == 64 && d[0] == 8 && d[1] == 1 && d[3] != 0 && d[62] != 1 && d[4] <= 3 && d[4] == d[5] && d[7] is >= 1 and <= 5 && d[20] != 0, 900) is byte[] a ? Level(t, a[20]) : null;
        }

        /// <summary>The request of the AJAZZ mice in <see cref="AjazzOwn"/> on others with shorter reports.</summary>
        static HidCharge AjazzSame(HidTalk t, bool cable)
        {
            var port = t.Port(p => p.Page == 0xFFA0 && p.Usage == 2 && p.In >= 21 && p.Out >= 2);
            byte[] Get(byte what) => port == null ? null : t.Say(p => p == port, Padded(Math.Min(port.Out, 64), 0x0B, what), d => d.Length > 20 && d[0] is 0x0A or 0x0B && d[1] == what && d[2] >= (what == 0x13 ? 18 : 1) && d[3] == 0, 700);
            if (Get(0x13) is not byte[] a) return null;
            return !cable && a[20] != 1 ? t.Gone() : Level(t, a[18], a[17] == 1);
        }

        static HidCharge AtkNear(HidTalk t)
        {
            foreach (byte number in new byte[] { 5, 4 })
                if (t.Say(At(0xFFB2, 1), new byte[] { number, 0, 0, 0x1A }, d => d.Length > 9 && d[0] == number && d[3] == 0x1A && (d[8] | d[9]) != 0, 600) is byte[] a) return Level(t, a[8], a[9] == 1);
            return null;
        }

        static HidCharge SoraV3(HidTalk t)
        {
            int Get(byte what) => t.Feat(t.Port(Features(0xFF01, 1, 16)), Padded(16, 6, what, 0, 0, 1), 30, 3, a => a.Length > 8 && a[0] == 6 && a[1] == what) is byte[] r ? r[8] : -1;
            int level = Get(0x12);
            return level < 0 ? null : level == 0 ? t.Gone() : Get(0x11) is >= 0 and int power ? HidCharge.Of(level, power != 0) : null;
        }

        /// <summary>First which profile is in use, then its settings, where the level is too. One that does not name its profile answers the question of the older receiver.</summary>
        static HidCharge Sora8K(HidTalk t)
        {
            var port = t.Port(Features(0xFFA0, 1, 74));
            if (t.Feat(port, Padded(32, 5, 0x0D, 0, 0, 1, 0, 0, 0x16), 15, 1, a => a.Length > 9 && a[0] == 5 && a[9] != 0) is byte[] profile
                && t.Feat(port, Padded(74, 4, 0x26, 0, 0, 1, 0, profile[9]), 90, 1, a => a.Length >= 74 && a[0] == 4 && a[17] <= 1 && a.Take(71).Sum(b => b) == Low(a, 72)) is byte[] r) return Level(t, r[16], r[17] == 1);
            return Status15(t, true);
        }

        static HidCharge Piao(HidTalk t)
        {
            int Get(byte what, byte part)
            {
                var ask = Padded(64, 3, 0, 0x50, 0, 0, what, part);
                ask[1] = SumOf(ask, 2, 64);
                if (t.Feat(t.Port(Features(0xFF00, 1, 64)), ask, 120, 4, a => a.Length > 7 && Begins(a, 3, 0x50, 0) && a[3] != 0 && a[4] == 0 && (a[5] == what || part != 0 && (a[5] == part || a[5] == (part & 0x7F)))) is not byte[] r) return -1;
                return r[5] == what ? r[7] : r[6];
            }
            int link = Get(0x47, 0);
            return link < 0 ? null : link == 0 ? t.Gone() : Get(0x4F, 0x81) is >= 0 and int power ? PowerByte((byte)power) : t.Gone();
        }

        /// <summary>It answers with its settings as text in several reports, or with a short message about the charge.</summary>
        static HidCharge Rawm(HidTalk t)
        {
            var port = t.Port(p => p.Page == 0xFF00 && p.In >= 65 && p.Out >= 65);
            if (t.Link(port) is not IHidLink link) return null;
            var now = BitConverter.GetBytes((uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (!link.Write(Padded(65, 0, 0xC0, 0x8D, 1, 0x0D, 3, 0, 0, now[0], now[1], now[2], now[3])) || !link.Write(Padded(65, 0, 0x87, 6, 7, 0x42))) { t.Trouble = "request not taken"; return null; }
            var said = new List<byte>();
            return t.Hear(link, 1500, a =>
            {
                var d = HidTalk.Bare(a);
                if (d.Length < 2 || d[0] != 0xC0 || (d[1] & 0x80) == 0) return null;
                said.AddRange(d.Skip(2).Take(d[1] & 0x7F));
                return RawmTold(said.ToArray());
            });
        }

        internal static HidCharge RawmTold(byte[] said)
        {
            string text = Encoding.UTF8.GetString(said);
            string Value(string key) => System.Text.RegularExpressions.Regex.Match(text, $"\"{key}\":\"?([^\",}}]*)[\",}}]") is { Success: true } m ? m.Groups[1].Value : null;
            if (int.TryParse(Value("battery"), out int level))
                return HidCharge.Of(level, Value("chr") is string c && c != "0") is HidCharge told ? told with { Name = Value("dn") is not { Length: > 0 } name ? null : name.Contains("RAWM") || name.Contains("SADES") ? name : "RAWM " + name } : null;
            for (int i = said.Length - 9; i >= 0; i--)
                if (said.AsSpan(i, 7).SequenceEqual(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x0B, 5, 0x17 })) return HidCharge.Of(said[i + 7], said[i + 8] == 1);
            return null;
        }

        /// <summary>The receiver has to say that the mouse is there before it is asked.</summary>
        static HidCharge KoneXp(HidTalk t, bool cable)
        {
            byte[] Get(byte whom, byte command, byte part, Func<byte[], bool> fits) => t.Feat(t.Port(Features(0xFF03, 0xFF00, 30, 2)), Padded(30, 6, whom, command, part), 90, 1, a => a.Length >= 14 && a[0] == 6 && fits(a));
            if (!cable)
                foreach (byte part in new byte[] { 4, 5 })
                {
                    byte[] a = null;
                    for (int i = 0; i < 6 && a == null && !t.Over; i++) a = Get(0, 0, part, r => r[3] != 0);
                    if (a == null) return null;
                    if (a[3] != 8 || part == 5 && a[13] != 1) return t.Gone();
                }
            return Get((byte)(cable ? 0 : 1), 0x44, 7, r => r[2] == 0x44 && r[3] == 8 && r[6] <= 1) is byte[] l ? Level(t, l[7], l[6] == 0) : null;
        }

        /// <summary>A device that tells its charge every few seconds while it is awake: nothing is sent.</summary>
        static HidCharge Listened4(HidTalk t, Func<IHidPort, bool> where, int length, Func<byte[], bool> fits, int at, int power)
        {
            var port = t.Port(p => where(p) && p.In == length);
            return port == null ? null : t.Listen(port, 4800, a => a.Length > Math.Max(at, power) && fits(a) && a[at] is > 0 and <= 100) is byte[] r ? HidCharge.Of(r[at], power > 0 && r[power] == 1) : t.Gone();
        }

        /// <summary>Only the voltage comes over the air.</summary>
        static HidCharge ZowieDw(HidTalk t)
        {
            if (t.Link(t.Port(p => p.Page == 0xFF04 && p.In == 16)) is not IHidLink ear || t.Link(t.Port(p => p.Page == 0xFF03 && p.Out == 16)) is not IHidLink mouth) return null;
            // its neighbours restart the receiver and forget the mouse
            if (!mouth.Write(Padded(16, 8, 0xB4, 0x15))) { t.Trouble = "request not taken"; return null; }
            if (t.Hear(ear, 1500, a => a.Length > 4 && a[0] == 9 && a[1] != 0xE6 && a[4] == 0xC8 ? a : null) is not byte[] r) return null;
            int mv = (r[1] << 8 | r[2]) * 10;
            return mv == 0 ? t.Gone() : mv is < 2500 or > 4500 ? null : Volts(mv, false, (4200, 100), (4000, 75), (3890, 50), (3760, 25), (3680, 10), (3500, 0));
        }

        /// <summary>A small keypad and the mice of its maker. The number of the request comes back in the answer.</summary>
        static HidCharge Mouse86(HidTalk t)
        {
            byte whom = (byte)(t.Product == 0x4101 ? 1 : t.Ports[0].Vendor == 0xB832 ? 0x10 : 0), number = (byte)((t.Memory.TryGetValue("number", out var n) ? (byte)n : 0) + 1);
            bool cable = t.Product is 0x4000 or 0x4100 or 0x4080 or 0x0010;
            t.Memory["number"] = number;
            var ask = Padded(41, 6, 0, whom, 0x81, number, 0, 0, 0, 3);
            if (t.Feat(t.Port(Features(0xFF01, 1, 41)), ask, 50, whom == 0x10 ? 8 : 4, a => a.Length > 11 && a.AsSpan(0, 9).SequenceEqual(ask.AsSpan(0, 9)) && (a[9] == 1 || cable && a[10] != 0)) is not byte[] r) return null;
            return PowerByte(r[10]) is HidCharge c ? c with { Name = Titled(t, "X2PRO") ? "Attack Shark X2 Pro" : null } : t.Gone();
        }

        static HidCharge Realtek(HidTalk t, params string[] asks)
        {
            foreach (string ask in asks)
                if (t.Say(Shape(0xFFC1, 1, 64), Hex(ask), d => d.Length > 20 && d[0] is 0xB4 or 0xB6 && d[1] is 5 or 6, asks.Length == 1 ? 1500 : 500) is byte[] a) return PowerByte(a[20]) ?? t.Gone();
            return null;
        }

        static HidCharge Rapoo56(HidTalk t, string ask)
        {
            if (t.Link(t.Port(p => p.Page == 0xFF01 && p.Usage == 1 && p.In >= 4)) is not IHidLink ear || t.Link(t.Port(Features(0xFF02, 1, 9)), true) is not IHidLink mouth) return null;
            if (!mouth.SetFeature(Hex(ask))) { t.Trouble = "request not taken"; return null; }
            return t.Hear(ear, 2000, a => a.Length > 2 && a[0] == 6 && a[1] == 0x56 ? a : null) is byte[] r ? r[2] == 0xFF ? t.Gone() : Level(t, r[2]) : null;
        }

        // ==== keyboards ====

        static IEnumerable<HidModel> HubBoards()
        {
            // most questions keep a keyboard awake or were never measured: the long rest
            IEnumerable<HidModel> Boards(Func<HidTalk, bool, HidCharge> talk, string table) => Hub(DeviceKind.Keyboard, talk, table, 35);
            return new[]
            {
                Boards((t, _) => HubEvision(t, 0), """
                3738 00BD ENDORFY Celeris 1800
                3738 00C1 ENDORFY Thock V2 TKL Wireless
                3738 00C3 ENDORFY Thock V2 Compact Wireless
                3738 00C7 ENDORFY Thock V2 Wireless
                320F 511C,22AA,5152,50C1,50A0,50E5,5125 ~
                320F 50BD FL ESPORTS CMK NX108
                3783 9001 ~
                3233 0018,001A Ducky One X
                3233 001C Ducky One X Mini
                379A 0903 HATOR Icefall Mecha TKL
                17EF 614B Lenovo Legion K7
                17EF 61A2 Lenovo XiaoXin K5 Pro
                2717 50A9 Xiaomi MK71 Pro
                24AE 407B Rapoo V500Pro
                3738 00C5 ENDORFY Thock V2 75% Wireless
                3738 00BB ENDORFY Celeris
                388D 0025 Lofree HYZEN67
                """),
                Boards((t, _) => HubEvision(t, 6), """
                373B 1029/1028 VGN S87
                320F 22FB,22FC,22FD,22FE ~
                373B /1013 ATK Z87
                373B 1186 ATK V87 PRO
                373B 305F ATK V100
                """),
                Boards((t, _) => HubEvision(t, 6, fixedTag: 0x20), """
                046A 01E8 CHERRY PIXIU 98
                """),
                Boards((t, _) => Semico(t, null), """
                1A2C A047,8FF0 ~
                """),
                Boards((t, _) => Raigor(t), """
                276D 1101 HyeKu Keyboard
                145F 0343 Trust VAIYA Keyboard
                056E 10AD ELECOM Silent Keyboard
                """),
                Boards((t, _) => Sonix2001(t), """
                0DB0 0CA0 MSI FORGE TKL W
                0DB0 8A8F MSI FORGE GK600 TKL
                342D E479 EPOMAKER P75
                342D E489 EPOMAKER Galaxy100
                342D E471 EPOMAKER TIDE 75
                342D E485 Royal Kludge R75
                342D E4BC Redragon K742B
                342D E4C2,E4C5,E4D2 MonsGeek M1 V5 VIA
                342D E4D3 MonsGeek M2 V5 VIA
                342D E4E3 Akko Gem 01 VIA
                342D E407 Lucky65 V2
                342D E538 Lucky65 V3
                342D E51A NUT65
                342D E537 WEIKAV MAX102
                342D E49F Spade65
                342D E487,E453,E50A ~
                342D EA80 IO Custom 68
                342D E494 ILOVBEE B98
                342D E40B Terra Nova
                342D E406 ~
                342D E421 CHUNRI87
                342D E543 S21
                388D 0003 Lofree Flow2
                19F5 3245 NuPhy Air75 V2
                19F5 32F5 NuPhy Halo75 V2
                19F5 3265 NuPhy Air96 V2
                362D D028 SKN Qinglong
                362D D101 ~
                362D 1310 QingNiao 75
                362D 1313 QingLong 4.0
                362D 1316 Qingniao 75 HE
                362D 1329 QingLong JT Ultra 8K
                362D 132B QingLong 4.0 Ultra 8K
                362D 150C JamesDonkey A3 HE
                36B0 30BD,30C3 Essential75
                36B0 3122 CIDOO QK104 PRO
                36B0 3035 CIDOO QK61
                36B0 30CC CIDOO QK75
                36B0 3005 Linky87
                36B0 2003 ~
                36B0 300E EVO80
                36B0 30A9 EVO75
                36B0 30DB Impact 80
                55D4 0664 W-SOFLE
                FFFE 003D CM81 Zeno
                FFFE 0047 Vortex NS75
                373B 1053 MAD60
                373B 1193 REKT Hiro 60
                6D66 8888 Zoom75
                1EA7 CED3 Zoom75
                6D66 8572 Meletrix Zoom64
                222C 111C Jiffy 75 LP
                28E9 3199 MMD KM40
                28E9 CB0C Bread65 V2
                28E9 CB66 HY64 V2
                3869 63E1,7C18 IQUNIX EV63
                379A 0303 HATOR Rockfall 3 Wireless
                514B 4D02 QK80 MK2
                A1C3 B0BB Dark Project Onionite 87
                """),
                Boards((t, _) => t.Port(p => p.Page == 0xFF60 && p.Usage == 0x61 && p.Interface == 3 && p.In == p.Out && p.Out is 33 or 65) is IHidPort port
                    && t.Say(p => p == port, port.Out == 65 ? Padded(65, 0, 0xAA, 0x10, 0x38, 0, 0, 0, 1) : new byte[] { 0, 0xAA, 0x10, 0x18 }, d => d.Length > 26 && Begins(d, 0x55, 0x10) && d[25] != 0, 800) is byte[] a ? Level(t, a[25], a[26] == 2) : null, """
                0C45 FEF9,FEFA,FEFD,8012 ~
                """),
                Boards((t, _) => t.Say(p => At(0xFF60, 0x61)(p) && p.In >= 6, new byte[] { 0, 2, 0x96, 0x24 }, d => d.Length > 4 && Begins(d, 2, 0x96, 0x24), 700) is byte[] a ? Level(t, a[3], a[4] == 1) : null, """
                373B 111F/111E ATK A87 Pro
                373B 114E/114D ATK A98
                373B 1152/1151 ATK A98 Pro
                373B /1231 ATK A87 Ultra
                """),
                Boards((t, _) => BytechBoard(t), """
                391D 2A04/200B,200C VGN V98Pro V4
                391D 2A03,2A0A,2A06,2A08 ~VGN
                391D /201C VGN V98Pro V4 TIMI
                391D /2015 VGN V87Pro V2
                391D /2018 VGN V108Pro
                """),
                Boards((t, _) => PiecesBoard(t), """
                373B 1242 ATK A87 Ultra
                373B 1244 ATK A98 Ultra
                373B 124B ATK V75X Ultra
                373B 1255 ATK RS8 Neo
                372E 106C ~AULA
                """),
                Boards((t, _) => Yogo(t), """
                373B 1200/119C ATK YOGO 75
                373B 11FF/119B ATK YOGO 75 Pro
                """),
                Boards((t, _) => t.Ports.FirstOrDefault(p => p.Page == 0xFF02 && p.Usage == 2 && p.In == 20 && p.Out == 20) is IHidPort by ? ByBoard(t, by) : null, """
                258A 0150 ~
                41E4 2004 ~MCHOSE
                """),
                Boards((t, _) => t.Say(Shape(0xFF60, 0x61, 33), Hex("00 05 01 01 0A 07 8B"), d => d.Length > 8 && Begins(d, 5, 0xA1, 1, 0x0A, 7, 0x8B), 700) is byte[] a ? Level(t, a[8]) : null, """
                342D E411/E410 Dark Project ALU87A Onionite
                """),
                Boards((t, _) => t.Link(t.Port(p => At(0xFF02, 2, 1)(p) && p.Feature == 8 && p.In == 0 && p.Out == 0), true)?.GetFeature(6) is byte[] a && a.Length == 8 && a[7] is > 0 and <= 127 ? HidCharge.Of(Math.Min((int)a[7], 100), false) : null, """
                1A81 1202 iKBC
                """),
                Boards((t, _) => t.Say(Shape(0xFF60, 0x61, 33, 2), new byte[] { 0, 0x2E }, d => d.Length > 6 && d[0] == 0x2E && d[1] == 0 && d[3] == 6 && d[4] == 2 && d[5] == 2, 600) is byte[] a ? Level(t, a[2], (a[6] & 1) != 0) : null, """
                342D E554 WEIKAV NUT108
                """),
                Boards((t, _) => NuPhy(t), """
                19F5 8F01/A011 NuPhy WH80
                19F5 2620 NuPhy Kick75 IO
                19F5 /1036 NuPhy Node100
                """),
                Boards((t, _) => Evo75s(t), """
                19F5 8F17 EVO75s
                """),
                Boards((t, _) => Bytech916(t), """
                258A /0193 Royal Kludge S85
                258A /0218 Royal Kludge F99
                258A 010C ~
                """),
                Boards((t, _) => t.Feat(t.Port(p => p.Interface == 0 && p.Page == 1 && p.Usage == 6 && p.Feature == 65), Padded(65, 0, 0x83, 0, 0, 0, 0, 0, 0, 0x7C), 20, 4, a => a.Length == 65 && a[4] == 1 && a[5] == 0 && a[6] == 1 && a[2] != 0) is byte[] a ? Level(t, a[2], a[3] != 0) : null, """
                25A7 2420 ~
                """),
                Boards((t, _) => t.Say(Shape(0xFF87, 0x20, 64), new byte[] { 6, 0x1F, 0, 0, 2, 0x21 }, d => d.Length > 9 && Begins(d, 6, 0x1F) && d[7] == 0x55, 800) is byte[] a ? Level(t, a[8], a[9] != 0 && a[8] < 100) : null, """
                379A 0921 Icefall PRO G375
                """),
                Boards((t, _) => t.Say(Shape(0xFF00, 1, 64, 1), new byte[] { 0x0A, 5 }, d => d.Length > 15 && Begins(d, 0x0A, 5) && d[14] != 0, 700) is byte[] a ? Level(t, a[14]) : null, """
                056D C077 ~
                """),
                Boards((t, _) => t.Say(Shape(0xFF00, 1, 65), new byte[] { 0, 0x12, 1 }, d => d.Length > 8 && (Begins(d, 0x12, 1) || Begins(d, 0xFF, 0xAA)), 1000) is byte[] a ? a[0] == 0xFF ? t.Gone() : Level(t, a[5], a[8] == 1) : null, """
                0B05 1A07 ROG Strix Scope RX TKL Wireless Deluxe
                """),
                Boards((t, _) => t.Listen(t.Port(p => At(0xFF00, 2)(p) && p.In >= 9), 4800, a => a.Length > 8 && a[0] == 0xBD && a[7] is 1 or 2 && a[8] is > 0 and <= 100) is byte[] a ? HidCharge.Of(a[8], a[7] == 2) : t.Gone(), """
                24AE 1907 Rapoo V700DIY-75
                """),
                Boards((t, _) => Mouse86(t), """
                B6A4 4101 SXS-W910
                """),
                Boards((t, _) => RetroBoard(t), """
                2DC8 /2028 8BitDo Retro 87
                """),
            }.SelectMany(m => m);
        }

        /// <summary>The first question of <see cref="SonixBoard"/> alone: the second would begin a session with some of these.</summary>
        static HidCharge Sonix2001(HidTalk t)
        {
            var ask = Padded(33, 0, 0x20, 1);
            ask[32] = 0x21;
            for (int i = 0; i < 2; i++)   // the first can be lost while the link wakes up
                if (t.Say(Via, ask, d => d.Length > 3 && Begins(d, 0x20, 1, 0), 800) is byte[] a) return Level(t, a[3]);
            return null;
        }

        /// <summary>The number of the report is not known in advance: the most usual first. The one that was answered is kept.</summary>
        static HidCharge BytechBoard(HidTalk t)
        {
            foreach (byte number in t.Memory.TryGetValue("number", out var knows) ? new[] { (byte)knows } : new byte[] { 6, 9, 5, 4 })
            {
                if (t.Say(p => At(0xFF60, 0x61)(p) && p.In >= 64, BytechAsk(number), d => d.Length > 9 && d[0] == number && d[1] == 0x87 && d[7] != 0, 500) is not byte[] a) continue;
                t.Memory["number"] = number;
                return Level(t, a[7], a[8] >> 4 != 0);
            }
            return null;
        }

        internal static byte[] BytechAsk(byte number)
        {
            var ask = Padded(64, number, 0x87, 0, 0, 1);
            ask[63] = (byte)(0xFF - SumOf(ask, 0, 63));
            return ask;
        }

        // the same packet in pieces of 14 bytes; every piece is confirmed by the other side

        internal static byte[] Piece(byte number, int index, int total, byte[] data)
        {
            var piece = new byte[20];
            (piece[0], piece[1], piece[2], piece[3], piece[4]) = (number, 0x66, (byte)(total | (index & 4) << 5), (byte)(index | (index & 2) << 6), (byte)(data.Length | (index & 1) << 7));
            data.CopyTo(piece, 5);
            piece[5 + data.Length] = SumOf(piece, 1, 5 + data.Length);
            return piece;
        }

        internal static byte[] PieceTaken(byte[] piece)
        {
            var taken = Padded(20, piece[0], 0x66, piece[2], piece[3], (byte)(piece[4] & 0x80));
            taken[5] = SumOf(taken, 1, 5);
            return taken;
        }

        static bool IsPiece(byte[] a, byte number) => a.Length >= 6 && a[0] == number && a[1] == 0x66 && (a[4] & 0x7F) is var length && 5 + length < a.Length && a[5 + length] == SumOf(a, 1, 5 + length);

        static HidCharge PiecesBoard(HidTalk t)
        {
            if (t.Link(t.Port(p => At(0xFF60, 0x61)(p) && p.In == 20 && p.Out == 20)) is not IHidLink link) return null;
            foreach (byte number in t.Memory.TryGetValue("number", out var knows) ? new[] { (byte)knows } : new byte[] { 9, 6, 5, 4 })
            {
                var parts = BytechAsk(number).Chunk(14).ToArray();
                bool all = true;
                for (int i = 1; i <= parts.Length && all; i++)
                {
                    var piece = Piece(number, i, parts.Length, parts[i - 1]);
                    var taken = PieceTaken(piece);
                    all = false;
                    for (int k = 0; k < 2 && !all && !t.Over; k++)
                    {
                        if (!link.Write((byte[])piece.Clone())) { t.Trouble = "request not taken"; break; }
                        all = t.Hear(link, 150, a => a.Length >= 6 && a.AsSpan(0, 6).SequenceEqual(taken.AsSpan(0, 6)) ? a : null) != null;
                    }
                }
                if (!all) continue;
                t.Memory["number"] = number;
                var said = new List<byte>();
                int next = 1;
                if (t.Hear(link, 1000, a =>
                {
                    if (!IsPiece(a, number) || (a[4] & 0x7F) == 0) return null;
                    link.Write(PieceTaken(a));
                    if ((a[3] & 0x7F) != next) return null;   // a repeated one is confirmed again, not added
                    said.AddRange(a.Skip(5).Take(a[4] & 0x7F));
                    return next++ == (a[2] & 0x7F) ? said.ToArray() : null;
                }) is not byte[] r) return null;
                if (r.Length > 0 && r[0] != number) r = r.Prepend(number).ToArray();   // some leave the number out
                return r.Length > 8 && r[1] == 0x87 ? Level(t, r[7], r[8] >> 4 != 0) : null;
            }
            return null;
        }

        static HidCharge Yogo(HidTalk t)
        {
            // which keyboard, then its charge
            bool Told(byte[] d, byte what) => d.Length > 9 && d[0] == 0xAA && d[2] != 0xFF && d[5] == what && d[6] == 0;
            if (t.Say(Shape(0xFF60, 0x61, 33), Hex("00 AA 10 00 00 00 01"), d => d.Length > 9 && d[0] == 0xAA, 500) == null) return null;
            t.Pause(50);
            return t.Say(Shape(0xFF60, 0x61, 33), Hex("00 AA 30 00 00 00 02"), d => Told(d, 2), 700) is byte[] a ? Level(t, a[8], a[9] == 2) : null;
        }

        static HidCharge NuPhy(HidTalk t) => t.Say(Shape(1, 0, 65), Hex("00 55 05 00 21 01 20 00 00"), d => d.Length >= 64 && Begins(d, 0xAA, 5, 0) && d[4] == 1 && d[5] == 0x20 && d[6] == 0 && d[7] == 0 && SumOf(d, 4, 64) == d[3], 500) is byte[] a ? PowerByte(a[8]) : null;

        static HidCharge Evo75s(HidTalk t)
        {
            int Get(byte command, byte[] ask) => t.Say(Shape(1, 0, 65), ask, d => d.Length >= 64 && d[0] == 0xAA && d[1] == command && SumOf(d, 4, 64) == d[3], 400) is byte[] a ? a[8] ^ a[2] : -1;
            int profile = Get(4, new byte[] { 0, 0x55, 4, 0, 0x10, 0x10 });
            if (profile is < 0 or > 7) return null;
            int at = profile * 64 + 0x20;
            int power = Get(5, new byte[] { 0, 0x55, 5, 0, (byte)(1 + (at & 0xFF) + (at >> 8)), 1, (byte)at, (byte)(at >> 8) });
            return power < 0 ? null : PowerByte((byte)power);
        }

        static HidCharge Bytech916(HidTalk t)
        {
            byte number = (byte)(t.Product == 0x010C ? 6 : 9);
            return t.Feat(t.Port(p => p.Page >= 0xFF00 && p.Feature == 520), new byte[] { number, 0x87, 0, 0, 1, 0, 2 }, 40, 3, a => a.Length > 9 && a.AsSpan(1, 7).SequenceEqual(new byte[] { 0x87, 0, 0, 1, 0, 2, 0 }) && a[8] != 0) is byte[] a ? Level(t, a[8], a[9] >> 4 != 0) : null;
        }

        static HidCharge RetroBoard(HidTalk t) =>
            t.Say(p => p.Page == 0xFFA0 && p.Usage == 1 && p.In >= 64 && p.Out >= 64, new byte[] { 0x81, 4, 0x0A }, d => d.Length > 10 && (Begins(d, 2, 4, 0xC0) || Begins(d, 2, 4, 3, 0x0A)), 300) is byte[] a && a[2] == 3 ? Level(t, a[10], a[10] < 100) : t.Gone();

        // ==== headsets and microphones ====

        static IEnumerable<HidModel> HubHeadsets()
        {
            IEnumerable<HidModel> Ears(Func<HidTalk, bool, HidCharge> talk, string table) => Hub(DeviceKind.Headphones, talk, table);
            Func<IHidPort, bool> chip = p => p.Page is 0xFF90 or 0xFF02 or 0xFF00 && p.Usage is 1 or 2 && p.In >= 64 && p.Out >= 3;
            return new[]
            {
                Ears((t, cable) => t.Say(Shape(0xFF02, 2, 64), new byte[] { (byte)(cable ? 0xE0 : 0xD0), 0x35, 0xBB, 1 }, d => d.Length > 7 && d[0] == (cable ? 0xE0 : 0xD0) && d[1] == 0x35 && d[2] == 0xBB && d[3] is 0x0A or 3 or 4 or 7 && d[4] == 0 && d[5] <= 1, 800) is byte[] a
                    ? Level(t, a[6], a[7] == 1) : null, """
                35BB A23F/A23E HECATE G5 Max V2
                35BB /A229 HECATE G5 Max
                35BB A22D/A22C HECATE G4 Max
                35BB A22B/A225,A22A HECATE G3 Max
                35BB A220/A21F HECATE G3
                35BB A239,A24A/A238,A249 HECATE G2 Max
                35BB A233/A232 HECATE V5 Max
                35BB A235/A234 HECATE V3 Max
                35BB A008 HECATE G5
                35BB A213 HECATE AIR 3
                35BB A217 HECATE GX03 Ultra
                35BB A221 HECATE GX05 Master
                35BB A250 HECATE SX50
                35BB A22F HECATE GX07 Ultra
                35BB A228/A211 HECATE G5 Max
                35BB A226 HECATE G3 Max
                """),
                Ears((t, _) => CMedia(t, chip, false), """
                0D8C 0343 MCHOSE V9 Pro
                0D8C 05C7 MCHOSE G9 Pro
                0D8C 0331 XIBERIA S21GS Pro
                0D8C 0347 XIBERIA K03S Wireless 7.1
                0D8C 0379 Graphite 2 Pro
                2B0D 0168 Lomz Clear W
                3299 2725 Crave Pro Wireless
                1B1C 2A13 Corsair HS35 v3 Wireless
                10D6 0019 VXE V1
                38A6 0020 AULA A8
                0D8C 033B Lunacy Louder
                0D8C 0334 iKF-V11 Max
                0D8C 035A picun G2 Pro
                0D8C 035B TAIDU THS326
                10D6 0016 VXE V1
                3837 6009,600D MCHOSE V9 Turbo
                3837 600A MCHOSE V9 Turbo+
                36F9 C001 XIBERIA K03S
                10D6 4801 XIBERIA K03S
                """),
                Ears((t, _) => t.Say(chip, new byte[] { 0, 0x55, 0x65, 1 }, d => d.Length > 3 && Begins(d, 0x55, 0x65) && d[3] is 2 or 3 or 4 or 0x1A, 1000) is byte[] a ? a[3] == 0x1A ? t.Gone() : Level(t, a[2], a[3] == 3) : null, """
                3654 4255 DaiLing G3
                """),
                Ears((t, _) => Titled(t, "AULA-A7Pro") && t.Say(p => p.In >= 64 && p.Out >= 3, new byte[] { 0x55, 0x65, 1 }, d => d.Length > 3 && Begins(d, 0x55, 0x65) && d[3] is 0 or 2 && (d[2], d[3]) != (1, 0), 1000) is byte[] a ? Level(t, a[2], a[3] == 0) : null, """
                38A6 0001 AULA A7Pro
                """),
                Ears((t, _) => HavitOrHs5(t, chip), """
                10D6 B011 Havit H2039BG
                """),
                Ears((t, _) => Xiberia(t), """
                36F9 F009 CROCIRIS T7 GT
                36F9 F027 XIBERIA K03S V2 Pro
                36F9 C004 XIBERIA DM01 Max
                36F9 C006 XIBERIA WG600S
                36F9 C007 XIBERIA WG800
                36F9 C009,C010 XIBERIA K03S
                36F9 D009 XIBERIA WG550
                36F9 F001 XIBERIA T10
                36F9 F002 XIBERIA K06S
                36F9 F008 XIBERIA T7
                36F9 F016 XIBERIA K03S
                """),
                Ears((t, _) => Mercury(t), """
                373B 107C ATK Mercury
                """),
                Ears((t, _) => Graphite(t), """
                4C4A 4155 IO Graphite 2 Pro
                """),
                Ears((t, cable) => Airoha(t, cable), """
                3329 /4B1E Audeze Maxwell
                3329 /4B2A,4B2E Audeze Maxwell 2
                3738 0072 ENDORFY Viro
                0ECB 214B JBL Smart Tx
                10F5 2280 Turtle Beach Stealth 500
                10F5 225E Turtle Beach Atlas Air
                """),
                Ears((t, _) => t.Link(t.Port(p => p.Interface == 5 && p.Page == 0xFF00 && p.Usage == 1 && p.Feature >= 2), true) is IHidLink link
                    ? link.GetFeature(0x68) is byte[] on && on.Length > 1 && on[1] == 1 && link.GetFeature(0x49) is byte[] a && a.Length > 1 ? Level(t, a[1]) : t.Gone() : null, """
                0ECB 203E JBL Quantum 800
                """),
                Ears((t, _) => CloudII(t), """
                03F0 0C8C HyperX Cloud Flight (PlayStation)
                """),
                Ears((t, _) => CloudIII(t), """
                03F0 0FCC HyperX Cloud III Wireless
                """),
                Ears((t, _) => StingerCore(t), """
                0951 170B HyperX Cloud Stinger Core Wireless
                0951 173F HyperX Cloud Core Wireless
                03F0 0B93 HyperX Cloud Stinger Core Wireless
                """),
                Ears((t, _) => RazerReportFF(t), """
                1532 051C Razer Nari
                1532 051E Razer Nari Essential
                1532 051A Razer Nari Ultimate
                1532 0536 Razer Barracuda X (2021)
                """),
                Ears((t, _) => RogHeadset(t), """
                0B05 /1B82 ASUS ROG Pelta
                0B05 1E6B ASUS ROG Delta II
                """),
                Ears((t, _) => t.Say(Shape(0xFF00, 1, 65), new byte[] { 0, 0x12, 7 }, d => d.Length > 6 && (Begins(d, 0x12, 7) || Begins(d, 0xFF, 0xAA)), 1000) is byte[] a && a[0] == 0x12 ? Level(t, a[5]) : t.Gone(), """
                0B05 1A31 ASUS ROG Delta S Wireless
                """),
                Ears((t, _) => StrixGo(t), """
                0B05 18D6,194F ASUS ROG Strix Go 2.4
                """),
                Ears((t, _) => SynMax(t), """
                1E7D 3A3F ROCCAT Syn Max Air
                """),
                Ears((t, _) => t.Say(p => p.Page == 0x8C && p.Usage == 1 && p.In == 13 && p.Out == 65, new byte[] { 2, 0x0B, 1 }, d => d.Length > 4 && Begins(d, 2, 0x0B, 1) && d[4] is <= 9 or 0xFF, 1000) is byte[] a ? HidCharge.Of(a[4] == 0xFF ? 10 : (a[4] + 1) * 10, false) : null, """
                391D 0003,0010 VGN Siren V2
                """),
                Ears((t, _) => t.Say(Shape(0xFF00, 1, 64), Hex("02 55 80 00 06 00 FF 01 02 FA 0C AA"), d => d.Length > 11 && Begins(d, 3, 0x55) && (d[2] & 0x80) != 0 && d[6] == 0xFF && d[8] >= 2 && 9 + d[8] < d.Length && d[9 + d[8]] == 0xAA && d[9] == 0x0C, 1000) is byte[] a ? Level(t, a[10]) : null, """
                38B1 3411 iKF-V11 Pro
                38B1 3412 iKF-King G
                38B1 3419 iKF-V11 Pro 2.0
                38B1 341A iKF-V11 Turbo
                """),
                Ears((t, _) => DareuA3(t), """
                260D 2043 DAREU A3 MAX
                """),
                Ears((t, _) => PulseExplore(t), """
                054C 0ECC PULSE Explore
                """),
                Ears((t, _) => Centurion(t, new byte[] { 0x50, 0x23 }, true), """
                046D /0B19 Logitech G522 LIGHTSPEED
                """).Concat(Ears((t, _) => G735(t), """
                046D 0AD8 Logitech G735
                """)).Select(m => m with { GHub = true }),
                Hub(DeviceKind.Other, (t, _) => Maono(t), """
                352F 040E MAONO PD200W
                352F 041A MAONO DGM20W
                """),
            }.SelectMany(m => m);
        }

        /// <summary>Two headsets with one receiver: that of Dark Project tells the level alone.</summary>
        static HidCharge HavitOrHs5(HidTalk t, Func<IHidPort, bool> where)
        {
            if (!t.Ports.Any(p => p.Title?.Trim() is "HS5" or "DP-HS-1015")) return CMedia(t, where, false);
            return t.Say(where, new byte[] { 0x55, 0x65, 1 }, d => d.Length > 3 && Begins(d, 0x55, 0x65, 1) && d[3] != 0, 1000) is byte[] a ? Level(t, a[3]) is HidCharge c ? c with { Name = "Dark Project HS5 V2" } : null : null;
        }

        static HidCharge Xiberia(HidTalk t)
        {
            Func<IHidPort, bool> where = p => p.Page is 0xFF90 or 0xFF82 or 0xFF00 && p.Usage == 1 && p.In == 64 && p.Out == 64;
            // this one answers the first question with 100 whatever it has
            if (t.Product != 0xF002 && t.Say(where, new byte[] { 0x55, 0x65, 0 }, d => d.Length > 3 && Begins(d, 0x55, 0x65, 0) && d[3] != 0, 800) is byte[] a) return Level(t, a[3]);
            if (t.Say(where, new byte[] { 0x55, 0x10, 1 }, d => d.Length > 7 && Begins(d, 0x55, 0x10, 1) && d[4] == 1, 800) is byte[] b) return Level(t, b[7] & 0x7F);
            return t.Product == 0xF002 ? t.Gone() : CMedia(t, where, false);
        }

        /// <summary>Fixed questions about places in its memory. Each answer has to be the known one, otherwise it is another version and the next is not asked.</summary>
        static byte[] Place(HidTalk t, string ask, string begins) => Hex(begins) is var known
            ? t.Feat(t.Port(Features(0xFF22, 1, 64, 0)), Padded(64, Hex(ask)), 300, 1, a => a.Length >= known.Length + 4 && a.AsSpan(0, known.Length).SequenceEqual(known)) : null;

        static HidCharge Mercury(HidTalk t)
        {
            if (Place(t, "AA 01", "AA 01 00 00 00 07") == null || Place(t, "AA 03 00 01 04 01 00 FE 94", "AA 03 04 5C FE 00 01") == null) return null;
            return Place(t, "AA 03 00 01 04 01 00 FE 78", "AA 03 04") is byte[] a && a[4] == 0 && a[5] == 0 && a[6] == 0 ? Level(t, a[3]) : null;
        }

        static HidCharge Graphite(HidTalk t)
        {
            if (Place(t, "AA 01 00", "AA 01 00 00 03 09 FF 25 12 04 17 08") == null || Place(t, "AA 03 00 01 04 01 00 F9 F8", "AA 03 04 C0 F9 00 01 F9 F8") == null) return null;
            if (Place(t, "AA 03 00 01 10 01 00 F9 D0", "AA 03 10") is not byte[] a || a.Length < 19) return null;
            return BitConverter.ToInt32(a, 3) == 3400000 && BitConverter.ToInt32(a, 7) == 3600000 && BitConverter.ToInt32(a, 11) is >= 2600000 and <= 4550000 && BitConverter.ToInt32(a, 15) is >= 0 and <= 100 and int level ? Level(t, level) : null;
        }

        /// <summary>Steps of a quarter from the voltage; on the charger the voltage is higher.</summary>
        static HidCharge StrixGo(HidTalk t)
        {
            bool old = false;
            for (int i = 0; i < 4 && !t.Over; i++)
            {
                if (t.Feat(t.Port(p => p.Interface == 3 && p.Page == 0xFF00 && p.Usage == 1 && p.Feature >= 23), Padded(64, 0xFF, 8, 0, 0xFD, 4, 0x12, 0xF1, 3, 0x52, 1), 30, 1, r => r.Length >= 23 && r[0] == 0xFF && r[3] == 0xFE) is not byte[] a) continue;
                if (a[1] < 0x12) { old = true; continue; }   // what the receiver still had from before
                bool charging = a[10] is >= 1 and <= 4;
                int mv = Low(a, 11);
                if (a[8] != 1 || mv == 0) return t.Gone();
                int step = (charging ? new[] { 3970, 4060, 4110 } : new[] { 3670, 3760, 3930 }).Count(top => mv > top);
                return HidCharge.Of(25 * (step + 1), charging);
            }
            return old ? t.Gone() : null;
        }

        static HidCharge SynMax(HidTalk t)
        {
            if (t.Say(p => p.Page == 0xFF00 && p.Out >= 64, new byte[] { 0, 0x8A, 7, 6, 1 }, d => d.Length > 10 && Begins(d, 0x8A, 0x83, 6), 1500) is not byte[] a) return t.Gone();
            // on the charger the voltage says little
            return a[10] == 1 ? t.Gone() : Volts(Low(a, 6), false, (4080, 100), (4040, 97), (4000, 92), (3960, 86), (3920, 78), (3900, 74), (3880, 70), (3840, 66), (3820, 63), (3800, 60), (3780, 53), (3760, 45), (3740, 34), (3720, 26), (3700, 20), (3680, 15), (3660, 11), (3640, 7), (3600, 3), (3500, 0));
        }

        static HidCharge DareuA3(HidTalk t)
        {
            static ushort Check(byte[] a)
            {
                ushort crc = 0xFFFF;
                foreach (byte b in a.Take(62)) { crc ^= b; for (int i = 0; i < 8; i++) crc = (ushort)(crc >> 1 ^ ((crc & 1) != 0 ? 0x8005 : 0)); }
                return crc;
            }
            var ask = Padded(64, 2, 0x12, 1, 0);
            ushort sum = Check(ask);
            (ask[62], ask[63]) = ((byte)(sum >> 8), (byte)sum);
            return t.Say(Shape(0x8C, 1, 64, 3), ask, d => d.Length == 64 && d[0] == 2 && d[1] == 0x12 && d[2] == 1 && d[3] == 0 && d[4] != 0 && Check(d) == (d[62] << 8 | d[63]), 1000) is byte[] a ? Level(t, a[4]) : null;
        }

        static HidCharge PulseExplore(HidTalk t)
        {
            if (t.Link(t.Port(p => p.Page == 0xFF01 && p.Usage == 0x20 && p.Feature >= 64), true) is not IHidLink link || link.GetFeature(0x82) is not byte[] on || on.Length < 2) return null;
            if (on[1] == 0) return t.Gone();
            if (link.GetFeature(0xA0) is not byte[] name || !Encoding.ASCII.GetString(name).Contains("PULSE Explore") || link.GetFeature(0xB0) is not byte[] a || a.Length < 56 || a[0] != 0xB0) return null;
            var buds = new[] { a[55] & 15, a[55] >> 4 }.Where(b => b > 0).ToList();   // fifteenths
            return buds.Count == 0 ? t.Gone() : HidCharge.Of((buds.Min() * 100 + 7) / 15, false);
        }

        static HidCharge G735(HidTalk t)
        {
            byte[] Get(byte feature, byte function, params byte[] with)
            {
                byte call = (byte)(function << 4 | 0x0B);
                return t.Say(Shape(0xFF03, 1, 271), Hex("F2 01 05 1E FA 82 40 CE 00 00 00 20 00 00 00 00").Concat(new[] { feature, call }).Concat(with).ToArray(), d => d.Length > 20 && Begins(d, 0xF2, 0) && d[16] == feature && d[17] == call, 1000) is byte[] a ? a[18..] : null;
            }
            if (Get(0, 0, 1, 4) is not byte[] at || at[0] == 0) return t.Gone();
            return Get(at[0], 0) is byte[] r ? Level(t, r[0], r[2] is 1 or 2) : t.Gone();
        }

        /// <summary>One place of its memory, asked for by its number; the answer has pairs of number and value.</summary>
        static HidCharge Maono(HidTalk t)
        {
            static int Check(byte[] a, int to) => -a.Take(to).Sum(b => b) & 0xFFFF;
            var ask = Padded(64, 0xC4, 9, 0, 0, 4, 0x42, 0);
            int sum = Check(ask, 7);
            (ask[7], ask[8]) = ((byte)sum, (byte)(sum >> 8));
            if (t.Say(Shape(0x0C, 1, 64, 3), ask, d => d.Length > 11 && d[0] == 0xC4 && d[1] >= 11 && d[1] <= d.Length && d[2] == 0 && d[3] == 0 && d[4] == 4 && Low(d, d[1] - 2) == Check(d, d[1] - 2), 700) is not byte[] a) return null;
            for (int i = 5; i + 4 <= a[1] - 2; i += 4) if (Low(a, i) == 0x42) return Level(t, Low(a, i + 2));
            return null;
        }

        // ==== gamepads ====

        static IEnumerable<HidModel> HubPads()
        {
            IEnumerable<HidModel> Pads(Func<HidTalk, bool, HidCharge> talk, string table) => Hub(DeviceKind.Gamepad, talk, table);
            return new[]
            {
                Pads((t, _) => BigBig(t), """
                413D 2104 BIGBIG WON
                413D 2204 ZD Ultimate Legend
                E2B7 122C MOJHON
                """),
                Pads((t, _) => Darkrim(t), """
                3654 6901 DARKRIM SHADOW
                """),
                // the first of these also answers when it is in the other mode
                Pads((t, _) => EightListened(t) ?? (t.Product == 0x310A && t.Port(p => p.Page is 0xFF7A or 0xFFA0) != null ? Ultimate2(t) : t.Gone()), """
                2DC8 6009 8BitDo Pro 3
                2DC8 6012 8BitDo Ultimate 2 Wireless
                2DC8 202F,202E 8BitDo Ultimate 3-mode
                2DC8 301B,301A,310A 8BitDo Ultimate 2C Wireless
                """),
                Pads((t, _) => Ultimate2(t), """
                2DC8 3106 8BitDo Ultimate Wireless
                """),
                Pads((t, _) => t.Say(p => p.Page == 0xFFA0 && p.Usage == 1 && p.In >= 22 && p.Out >= 3, new byte[] { 0x81, 0x85, 0xC0 }, d => d.Length > 21 && d[0] == 2 && d[1] is 4 or 5 && d[4] == 0xC0 && d[6] == 0x2E, 400) is byte[] a ? Level(t, a[21]) : t.Gone(), """
                2DC8 2069 8BitDo Ultimate 3C+
                """),
                Pads((t, _) => Flydigi(t, 0, 5, 132, 146, 147, 148, 151), """
                37D7 2414,2601 Flydigi Direwolf 4
                """),
                Pads((t, _) => t.Say(p => p.Page == 0xFF7A && p.Usage == 1 && p.Out >= 3 && p.In >= 20, new byte[] { 0, 1, 1 }, d => d.Length > 18 && d[0] == 1, 1000) is not byte[] a || a.Skip(2).Take(5).All(b => b == 0) ? t.Gone()
                    : t.Product is 0x1141 or 0x105A or 0x10BE ? PowerByte(a[18]) ?? t.Gone() : GameSir(t, a[18]), """
                3537 10BD GameSir Nova Vision
                3537 1040,1141,105A,10BE ~GameSir
                """),
                Pads((t, _) => t.Say(p => p.Page == 0xFFF0 && p.Usage == 0x40 && p.In == 64 && p.Out >= 2, new byte[] { 0x0F, 0x0B }, d => d.Length > 36 && d[0] == 0x12 && d.Skip(1).Any(b => b != 0), 1000) is byte[] a ? Level(t, a[36], (a[35] & 1) != 0) : t.Gone(), """
                3537 10B9,10C8,10CA,10CC,10CE,10FE,100A/10B7,10C7,10C9,10CB,10CD,10FD GameSir G7 Pro
                """),
                Pads((t, _) => t.Say(p => p.Page == 0xFF7A && p.Out >= 6 && p.In >= 36, new byte[] { 0, 0x20, 0, 4, 0x24 }, d => d.Length >= 35 && Begins(d, 0x20, 0, 0x23), 800) is byte[] a ? Level(t, a[21], a[22] == 1) : t.Gone(), """
                3537 10ED,10EF GameSir Cyclone 3
                3537 10E8,10E9 GameSir N3S
                """),
                Pads((t, _) => t.Say(Shape(0xFF, 3, 64), new byte[] { 2, 0x15 }, d => d.Length > 4 && Begins(d, 2, 0x15) && d.Skip(2).Any(b => b != 0), 500) is byte[] a ? Level(t, a[2], (a[4] & 15) == 1) : t.Gone(), """
                20BC 5130 BEITONG KP70
                20BC 5127 BEITONG KP40
                20BC 5160 BEITONG KP70B
                20BC 5191 BEITONG KP20
                20BC 5159 BEITONG KP20D
                20BC 5173,5174 BEITONG KP70C
                """),
                Hub(DeviceKind.Gamepad, null, """
                17EF 61EB,61EC,61ED,61EE Legion Go
                """).Select(m => m with { Talk = null, Many = LegionGo }),
            }.SelectMany(m => m);
        }

        static HidCharge BigBig(HidTalk t)
        {
            static bool Told(byte[] d) => d.Length > 5 && d[0] == 0xA5 && d[1] is >= 5 and var n && n <= d.Length && d[2] == 4 && SumOf(d, 0, n - 1) == d[n - 1];
            return t.Say(p => p.Page is 0xFF7A or 0xFFAB && p.Out >= 5 && p.In >= 6, new byte[] { 0, 0xA5, 4, 4, 0xAD }, Told, 800) is byte[] a ? Level(t, a[3], a[1] > 5 && a[4] == 1) : t.Gone();
        }

        static HidCharge Darkrim(HidTalk t)
        {
            static ushort Check(IEnumerable<byte> a)
            {
                ushort crc = 0xFFFF;
                foreach (byte b in a) { crc ^= (ushort)(b << 8); for (int i = 0; i < 8; i++) crc = (ushort)((crc & 0x8000) != 0 ? crc << 1 ^ 0x1021 : crc << 1); }
                return crc;
            }
            var ask = Hex("FE 01 10 00 01 00 01 02 00 01 00");
            ushort sum = Check(ask);
            if (t.Say(Shape(0xFF02, 2, 65, 3), new byte[] { 0 }.Concat(ask).Append((byte)(sum >> 8)).Append((byte)sum).ToArray(),
                d => d.Length > 13 && Begins(d, 0xFE) && d[2] == 0x10 && d[4] == 2 && 9 + Low(d, 7) + 1 < d.Length && Low(d, 7) is var n && Check(d.Take(9 + n)) == (d[9 + n] << 8 | d[10 + n]), 800) is not byte[] a) return t.Gone();
            for (int i = 9, end = 9 + Low(a, 7); i + 2 < end; i += 2 + a[i + 1]) if (a[i] == 1 && a[i + 1] >= 1) return PowerByte(a[i + 2]) ?? t.Gone();
            return null;
        }

        /// <summary>In the mode of its own driver the level is in every report of its sticks. It is not switched there.</summary>
        static HidCharge EightListened(HidTalk t)
        {
            int least = t.Product == 0x6012 ? 34 : 15;
            var port = t.Port(p => p.Page == 1 && p.Usage is 4 or 5 && p.In >= least);
            return port == null ? null : t.Listen(port, 500, a => a.Length >= least && a[0] is 1 or 4 && (a[14] & 0x7F) is > 0 and <= 100) is byte[] r ? PowerByte(r[14]) : null;
        }

        /// <summary>The two halves tell their charge by themselves, many times a second.</summary>
        static IEnumerable<HidCharge> LegionGo(HidTalk t)
        {
            var port = t.Port(p => p.Page == 0xFFA0 && p.Usage == 3 && p.In >= 9);
            if (port == null || t.Listen(port, 700, a => a.Length > 8 && a[0] == 4 && a[2] == 0x74) is not byte[] r) { t.Away = true; yield break; }
            if (r[5] > 0 && r[6] is 1 or 3 or 4 && HidCharge.Of(r[5], r[6] != 1) is HidCharge left) yield return left with { Name = Loc.S("Legion Go (левый)", "Legion Go (left)") };
            if (r[7] > 0 && r[8] is 1 or 3 or 4 && HidCharge.Of(r[7], r[8] != 1) is HidCharge right) yield return right with { Name = Loc.S("Legion Go (правый)", "Legion Go (right)") };
            t.Away = true;
        }
    }
}
