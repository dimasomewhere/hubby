using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Net.WebSockets;
using Microsoft.Win32.SafeHandles;

namespace EdgeMixer
{
    public enum DeviceKind { Laptop, Mouse, Keyboard, Headphones, Gamepad, Phone, Other,
                             AirPodLeft, AirPodRight, AirPodsCase, MagicMouse, Trackpad, Drive }

    public sealed class BatteryDevice
    {
        /// <summary>As the device calls itself: tells the devices apart. <see cref="Title"/> is what is shown.</summary>
        public string Name;
        public DeviceKind Kind;
        public int Percent;      // 0..100
        public bool Charging;
        /// <summary>The USB vendor ("046D") where the source knows it.</summary>
        public string Vendor;
        /// <summary>Shown instead of the bare percent when set (AirPods: left, right and case).</summary>
        public string Detail;
        /// <summary>Running out: painted red in the devices menu.</summary>
        public bool Low => Percent <= 20 && !Charging;
        /// <summary>Nearly empty: marked with a dot on the devices button.</summary>
        public bool Critical => Percent <= 10 && !Charging;
        public string Title => Plain(Name);

        /// <summary>How it is connected says nothing here: what has a battery has no wire. "G733 LIGHTSPEED" stays, that is
        /// the name of a model.</summary>
        static readonly Regex Radio = new Regex(
            @"\b(wireless|wired|cordless|bluetooth(\s*(le|\d(\.\d)?))?|2[.,]4\s*g(hz)?|(бес)?проводн(ой|ая|ое|ые)|(kabel|draht)los(e[rsn]?)?|sans[\s-]fil|inal[aá]mbric[oa]s?|senza[\s-]fili|sem[\s-]fios?|لاسلكية?)\b|ワイヤレス|無線|无线|蓝牙",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The name without "Wireless", "Беспроводная" and the like, in the languages of the program.</summary>
        public static string Plain(string name)
        {
            if (name == null || !Radio.IsMatch(name)) return name;
            string s = Radio.Replace(name, " ");
            s = Regex.Replace(s, @"\(\s*\)|\[\s*\]", " ");
            s = Regex.Replace(s, @"\s+", " ").Replace("( ", "(").Replace(" )", ")").Trim(' ', '-', ',', '/');
            if (!s.Any(char.IsLetterOrDigit)) return name;
            return char.ToUpper(s[0], Loc.Culture) + s.Substring(1);
        }
    }

    /// <summary>
    /// Battery levels from every source we can read:
    /// <list type="bullet">
    /// <item>this computer's own battery (GetSystemPowerStatus);</item>
    /// <item>devices that report a level to Windows — Bluetooth and Bluetooth LE mice, keyboards, headphones
    /// (the levels Settings → Bluetooth &amp; devices shows);</item>
    /// <item>Logitech devices on Lightspeed / Unifying / Bolt receivers, through the local API of Logitech G HUB
    /// (ws://127.0.0.1:9010) while G HUB is running;</item>
    /// <item>AirPods and Beats: Windows does not know their charge, but they announce it themselves in Apple's
    /// Bluetooth LE "proximity pairing" advertisement (left, right, case in 10 % steps). The advertisement is
    /// matched to the user's own paired headphones by model, and the strongest signal wins, so a neighbour's
    /// AirPods of another model are never picked up;</item>
    /// <item>Razer wireless devices, asked directly over HID with Razer's own report protocol (the one OpenRazer
    /// documents) — works with or without Synapse;</item>
    /// <item>mice, keyboards, headsets and gamepads of many brands from a list of models, asked over HID, see <see cref="HidBattery"/>;</item>
    /// <item>the Logitech G435 on its receiver, in silence only, see <see cref="G435Receiver"/>;</item>
    /// <item>gamepads on the Xbox Wireless Adapter, through XInput.</item>
    /// </list>
    /// A device without a known way to read its level is not listed. The log names it when its maker is one of those in the lists.
    /// </summary>
    public static partial class BatteryService
    {
        /// <summary>Time each source took in the last scan (for the --batteries diagnostics).</summary>
        public static string LastTimings = "";

        public static List<BatteryDevice> Scan()
        {
            // the sources are independent and some wait on other software (G HUB) or hardware (HID): ask them all at once
            var sources = new (string name, Func<IEnumerable<BatteryDevice>> read)[]
            {
                ("Own", () => { var o = OwnBattery(); return o != null ? new[] { o } : Array.Empty<BatteryDevice>(); }),
                ("Devices", ConnectedDevices),
                ("GHub", LogitechGHub),
                ("Razer", RazerHid),
                ("Hid", Mice.Read),
                ("Xbox", XboxPads),
                ("Apple", AppleHeadphones),
            };
            var results = new List<BatteryDevice>[sources.Length];
            var times = new long[sources.Length];
            System.Threading.Tasks.Parallel.For(0, sources.Length, i =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try { results[i] = sources[i].read().ToList(); }
                catch (Exception ex) { Log.Error("Battery." + sources[i].name, ex); results[i] = new List<BatteryDevice>(); }
                times[i] = sw.ElapsedMilliseconds;
            });
            LastTimings = string.Join(", ", sources.Select((s, i) => s.name + " " + times[i] + " ms"));
            return Together(results, G435).ToList();
        }

        /// <summary>The same device may come from two sources: keeps the first entry per name (in source order).</summary>
        internal static List<BatteryDevice> Together(IEnumerable<List<BatteryDevice>> results) =>
            results.SelectMany(r => r).GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();

        // ---- this computer ----

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        static BatteryDevice OwnBattery()
        {
            if (!GetSystemPowerStatus(out var s)) return null;
            if (s.BatteryFlag == 128 || s.BatteryFlag == 255 || s.BatteryLifePercent > 100) return null;   // no system battery
            return new BatteryDevice
            {
                Name = Loc.S("Этот компьютер", "This computer"),
                Kind = DeviceKind.Laptop,
                Percent = s.BatteryLifePercent,
                Charging = (s.BatteryFlag & 8) != 0,
            };
        }

        // ---- connected devices (SetupAPI device properties) ----

        [StructLayout(LayoutKind.Sequential)]
        struct DEVPROPKEY { public Guid fmtid; public uint pid; }

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string enumerator, IntPtr hwnd, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key,
                                                     out uint type, byte[] buffer, uint size, out uint required, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        const uint DIGCF_PRESENT = 0x2, DIGCF_ALLCLASSES = 0x4;

        // battery level a device reports to Windows (the value Settings shows next to Bluetooth devices)
        static DEVPROPKEY BatteryKey = new DEVPROPKEY { fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), pid = 2 };
        static DEVPROPKEY FriendlyNameKey = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
        static DEVPROPKEY DeviceDescKey = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 2 };
        static DEVPROPKEY ClassNameKey = new DEVPROPKEY { fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 9 };
        // classic Bluetooth "class of device"; its major / minor class tells a mouse from headphones
        static DEVPROPKEY ClassOfDeviceKey = new DEVPROPKEY { fmtid = new Guid("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A"), pid = 10 };

        static IEnumerable<BatteryDevice> ConnectedDevices()
        {
            var found = new Dictionary<string, BatteryDevice>(StringComparer.OrdinalIgnoreCase);
            IntPtr set = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return found.Values;
            try
            {
                var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref data); i++)
                {
                    var bat = Prop(set, ref data, BatteryKey);
                    if (bat == null || bat.Length < 1 || bat[0] > 100) continue;
                    string name = Text(set, ref data, FriendlyNameKey) ?? Text(set, ref data, DeviceDescKey);
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    name = name.Trim();
                    // one device often has several nodes (the device, its hands-free and audio children) with the
                    // same level: keep one entry per name
                    if (found.ContainsKey(name)) continue;
                    var cod = Prop(set, ref data, ClassOfDeviceKey);
                    uint codValue = cod != null && cod.Length >= 4 ? BitConverter.ToUInt32(cod, 0) : 0;
                    found[name] = new BatteryDevice
                    {
                        Name = name,
                        Percent = bat[0],
                        Kind = Guess(name, Text(set, ref data, ClassNameKey), codValue),
                    };
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return found.Values.OrderBy(d => d.Kind).ThenBy(d => d.Name).ToList();
        }

        static byte[] Prop(IntPtr set, ref SP_DEVINFO_DATA data, DEVPROPKEY key)
        {
            SetupDiGetDevicePropertyW(set, ref data, ref key, out _, null, 0, out uint need, 0);
            if (need == 0 || need > 4096) return null;
            var buf = new byte[need];
            return SetupDiGetDevicePropertyW(set, ref data, ref key, out _, buf, need, out _, 0) ? buf : null;
        }

        static string Text(IntPtr set, ref SP_DEVINFO_DATA data, DEVPROPKEY key)
        {
            var b = Prop(set, ref data, key);
            if (b == null || b.Length < 2) return null;
            return Encoding.Unicode.GetString(b).TrimEnd('\0');
        }

        internal static DeviceKind Guess(string name, string cls, uint cod)
        {
            uint major = (cod >> 8) & 0x1F, minor = (cod >> 2) & 0x3F;
            if (major == 0x05)   // peripheral
            {
                if ((minor & 0x30) == 0x20) return DeviceKind.Mouse;
                if ((minor & 0x30) == 0x10) return DeviceKind.Keyboard;
                if ((minor & 0x0F) is 0x01 or 0x02) return DeviceKind.Gamepad;
            }
            if (major == 0x04) return DeviceKind.Headphones;   // audio / video
            if (major == 0x02) return DeviceKind.Phone;
            if (major == 0x01) return DeviceKind.Laptop;
            string n = (name + " " + cls).ToLowerInvariant();
            if (n.Contains("magic mouse")) return DeviceKind.MagicMouse;
            if (n.Contains("trackpad")) return DeviceKind.Trackpad;
            if (n.Contains("viper") || n.Contains("deathadder") || n.Contains("basilisk") || n.Contains("naga") || n.Contains("orochi")
                || n.Contains("mamba") || n.Contains("lancehead") || n.Contains("cobra") || n.Contains("pro click") || n.Contains("superlight")
                || n.Contains("g pro") || n.Contains("g502") || n.Contains("g305") || n.Contains("g703") || n.Contains("g903")) return DeviceKind.Mouse;
            if (n.Contains("blackwidow") || n.Contains("huntsman") || n.Contains("ornata") || n.Contains("deathstalker")) return DeviceKind.Keyboard;
            if (n.Contains("blackshark") || n.Contains("kraken") || n.Contains("barracuda") || n.Contains("nari") || n.Contains("hammerhead")) return DeviceKind.Headphones;
            if (n.Contains("mouse") || n.Contains("мышь") || n.Contains("trackpad") || n.Contains("mx master") || n.Contains("mx anywhere")) return DeviceKind.Mouse;
            if (n.Contains("keyboard") || n.Contains("клавиатур") || n.Contains("keys")) return DeviceKind.Keyboard;
            if (n.Contains("controller") || n.Contains("gamepad") || n.Contains("joy-con") || n.Contains("dualsense") || n.Contains("xbox")) return DeviceKind.Gamepad;
            if (n.Contains("bud") || n.Contains("airpods") || n.Contains("headphone") || n.Contains("headset") || n.Contains("наушник")
                || n.Contains("wh-") || n.Contains("wf-") || n.Contains("speaker") || n.Contains("audio") || cls == "AudioEndpoint") return DeviceKind.Headphones;
            if (n.Contains("phone") || n.Contains("iphone") || n.Contains("galaxy") || n.Contains("pixel")) return DeviceKind.Phone;
            return DeviceKind.Other;
        }

        // ---- Logitech G HUB (local websocket API of lghub_agent) ----

        static bool GHubProcess()
        {
            var all = System.Diagnostics.Process.GetProcessesByName("lghub_agent");
            foreach (var p in all) p.Dispose();
            return all.Length > 0;
        }

        static List<BatteryDevice> LogitechGHub()
        {
            var res = new List<BatteryDevice>();
            if (!GHubProcess()) return res;
            using var ws = new ClientWebSocket();
            ws.Options.AddSubProtocol("json");
            ws.Options.SetRequestHeader("Origin", "file://");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            // 127.0.0.1, not "localhost": G HUB listens on IPv4 only and the IPv6 attempt first costs ~2 s
            ws.ConnectAsync(new Uri("ws://127.0.0.1:9010"), cts.Token).Wait(cts.Token);
            using var list = GHubGet(ws, "/devices/list", cts.Token);
            if (list == null || !list.RootElement.TryGetProperty("payload", out var payload)
                || !payload.TryGetProperty("deviceInfos", out var infos)) return res;
            res = GHubDevices(infos, path => GHubGet(ws, path, cts.Token));
            try { ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(500); } catch { }
            return res;
        }

        /// <summary>The devices with a battery among those G HUB lists; <paramref name="get"/> asks G HUB for a path.</summary>
        internal static List<BatteryDevice> GHubDevices(JsonElement infos, Func<string, JsonDocument> get)
        {
            var res = new List<BatteryDevice>();
            foreach (var dev in infos.EnumerateArray())
            try
            {
                if (Str(dev, "state") != "ACTIVE") continue;
                if (!dev.TryGetProperty("capabilities", out var caps) || !caps.TryGetProperty("hasBatteryStatus", out var hb) || hb.ValueKind != JsonValueKind.True) continue;
                string id = Str(dev, "id");
                if (id == null) continue;
                using var bat = get("/battery/" + id + "/state");
                if (bat == null || !bat.RootElement.TryGetProperty("payload", out var bp) || !bp.TryGetProperty("percentage", out var pct)) continue;
                if (pct.ValueKind != JsonValueKind.Number) continue;
                res.Add(new BatteryDevice
                {
                    Name = Str(dev, "extendedDisplayName") ?? Str(dev, "displayName") ?? "Logitech",
                    Vendor = "046D",
                    Percent = (int)Math.Round(Math.Clamp(pct.GetDouble(), 0, 100)),
                    Charging = bp.TryGetProperty("charging", out var ch) && ch.ValueKind == JsonValueKind.True,
                    Kind = Str(dev, "deviceType") switch
                    {
                        "MOUSE" => DeviceKind.Mouse,
                        "KEYBOARD" => DeviceKind.Keyboard,
                        "HEADSET" or "SPEAKER" => DeviceKind.Headphones,
                        "GAMEPAD" or "JOYSTICK" or "WHEEL" => DeviceKind.Gamepad,
                        _ => DeviceKind.Other,
                    },
                });
            }
            catch (Exception ex) { Log.Error("Battery.GHub device", ex); }   // the others are still shown
            return res;
        }

        const int MaxGHubMessage = 4 * 1024 * 1024;

        internal static string GHubRequest(string path) => "{\"msgId\":\"\",\"verb\":\"GET\",\"path\":" + JsonSerializer.Serialize(path) + "}";

        /// <summary>Sends a GET and waits for the answer to that path (G HUB also pushes unrelated messages).</summary>
        static JsonDocument GHubGet(ClientWebSocket ws, string path, CancellationToken ct)
        {
            var req = Encoding.UTF8.GetBytes(GHubRequest(path));
            ws.SendAsync(new ArraySegment<byte>(req), WebSocketMessageType.Text, true, ct).Wait(ct);
            var buf = new byte[64 * 1024];
            for (int n = 0; n < 12; n++)
            {
                using var ms = new System.IO.MemoryStream();
                WebSocketReceiveResult r;
                do
                {
                    r = ws.ReceiveAsync(new ArraySegment<byte>(buf), ct).Result;
                    ms.Write(buf, 0, r.Count);
                    if (ms.Length > MaxGHubMessage) { ws.Abort(); throw new System.IO.InvalidDataException("G HUB message is too long"); }
                } while (!r.EndOfMessage);
                var doc = JsonDocument.Parse(ms.ToArray());
                if (Str(doc.RootElement, "path") == path && Str(doc.RootElement, "verb") == "GET")
                {
                    if (doc.RootElement.TryGetProperty("result", out var result) && Str(result, "code") == "SUCCESS") return doc;
                    doc.Dispose();
                    return null;
                }
                doc.Dispose();
            }
            return null;
        }

        static string Str(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        // ---- Razer (HID feature reports, the protocol OpenRazer documents) ----

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public uint cbSize; public Guid InterfaceClassGuid; public uint Flags; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES { public uint Size; public ushort VendorID, ProductID, VersionNumber; }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
                          NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
                          NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, ref HIDP_CAPS caps);
        [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetProductString(SafeFileHandle h, StringBuilder buf, int len);

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint index, ref SP_DEVICE_INTERFACE_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, uint size, out uint need, IntPtr devInfo);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);

        const uint DIGCF_DEVICEINTERFACE = 0x10;
        const int RazerReportLen = 91;   // report id 0 + 90-byte Razer report

        /// <summary>Paths of present HID interfaces whose path matches <paramref name="vid"/> ("vid_1532").</summary>
        static List<string> HidPaths(string vid)
        {
            var res = new List<string>();
            HidD_GetHidGuid(out var g);
            IntPtr set = SetupDiGetClassDevsW(ref g, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return res;
            try
            {
                var d = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d); i++)
                {
                    SetupDiGetDeviceInterfaceDetailW(set, ref d, IntPtr.Zero, 0, out uint need, IntPtr.Zero);
                    if (need == 0) continue;
                    IntPtr detail = Marshal.AllocHGlobal((int)need);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);   // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
                        if (!SetupDiGetDeviceInterfaceDetailW(set, ref d, detail, need, out _, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(detail + 4);
                        if (path != null && path.IndexOf(vid, StringComparison.OrdinalIgnoreCase) >= 0) res.Add(path);
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return res;
        }

        static List<BatteryDevice> RazerHid()
        {
            var res = new List<BatteryDevice>();
            var seen = new HashSet<ushort>();
            foreach (var path in HidPaths("vid_1532"))
            {
                // access 0: enough for feature reports, and allowed on mice and keyboards the system holds open
                using var h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h.IsInvalid) continue;
                var attr = new HIDD_ATTRIBUTES { Size = (uint)Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                if (!HidD_GetAttributes(h, ref attr) || seen.Contains(attr.ProductID)) continue;
                if (!HidD_GetPreparsedData(h, out var pp)) continue;
                var caps = new HIDP_CAPS();
                try { HidP_GetCaps(pp, ref caps); } finally { HidD_FreePreparsedData(pp); }
                if (caps.FeatureReportByteLength != RazerReportLen) continue;   // not the control interface
                int? level = RazerQuery(h, 0x07, 0x80);   // battery level, 0..255
                if (level == null) continue;
                int? charging = RazerQuery(h, 0x07, 0x84);
                seen.Add(attr.ProductID);
                var sb = new StringBuilder(128);
                string name = HidD_GetProductString(h, sb, sb.Capacity * 2) ? sb.ToString().Trim() : "Razer";
                name = name.Replace(" Dongle", "").Replace(" Receiver", "").Trim();
                if (!name.StartsWith("Razer", StringComparison.OrdinalIgnoreCase)) name = "Razer " + name;
                res.Add(new BatteryDevice
                {
                    Name = name,
                    Vendor = "1532",
                    Percent = (int)Math.Round(level.Value * 100 / 255.0),
                    Charging = charging == 1,
                    Kind = Guess(name, null, 0),
                });
            }
            return res;
        }

        /// <summary>One Razer "get" command: 90-byte report (status, transaction id, packets, protocol, size,
        /// class, id, 80 argument bytes, XOR checksum of bytes 2..87, reserved). The transaction id differs per
        /// model, so the usual ones are tried in turn. Returns argument byte 1 of a successful answer.</summary>
        static int? RazerQuery(SafeFileHandle h, byte cls, byte id)
        {
            foreach (byte tid in new byte[] { 0x1F, 0x3F, 0xFF, 0x9F })
            {
                var r = new byte[RazerReportLen];
                // r[0] is the HID report id (0); the Razer report starts at r[1]
                r[2] = tid; r[6] = 0x02; r[7] = cls; r[8] = id;
                byte crc = 0;
                for (int i = 3; i < 89; i++) crc ^= r[i];
                r[89] = crc;
                if (!HidD_SetFeature(h, r, r.Length)) continue;
                for (int tries = 0; tries < 4; tries++)
                {
                    Thread.Sleep(25);
                    var a = new byte[RazerReportLen];
                    if (!HidD_GetFeature(h, a, a.Length)) break;
                    byte status = a[1];
                    if (status == 0x01) continue;          // busy: ask again
                    if (status == 0x02 && a[7] == cls && a[8] == id) return a[10];   // success
                    break;                                  // failed / not supported / timeout: next id
                }
            }
            return null;
        }
            // ---- AirPods / Beats (Apple BLE proximity-pairing advertisement) ----

        internal sealed class AppleReading
        {
            public int Left = -1, Right = -1, Case = -1;   // percent, -1 unknown
            public bool ChargingLeft, ChargingRight, ChargingCase;
            public short Rssi;
            public DateTime At;

            /// <summary>Whether the card has something new to show.</summary>
            public bool Differs(AppleReading old) => old == null || old.Left != Left || old.Right != Right || old.Case != Case
                || old.ChargingLeft != ChargingLeft || old.ChargingRight != ChargingRight || old.ChargingCase != ChargingCase;
        }

        static Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher _watcher;
        static readonly Dictionary<int, AppleReading> _apple = new Dictionary<int, AppleReading>();   // by model id
        static readonly object _appleLock = new object();

        /// <summary>Raised (on a background thread) when an AirPods level changes.</summary>
        public static event Action Changed;

        /// <summary>Starts listening for AirPods advertisements (once; restarts if Bluetooth stopped it).</summary>
        public static void StartListening()
        {
            try
            {
                if (_watcher != null && _watcher.Status == Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcherStatus.Started) return;
                if (_watcher == null)
                {
                    _watcher = new Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher
                    {
                        ScanningMode = Windows.Devices.Bluetooth.Advertisement.BluetoothLEScanningMode.Passive,
                    };
                    var md = new Windows.Devices.Bluetooth.Advertisement.BluetoothLEManufacturerData { CompanyId = 0x004C };
                    _watcher.AdvertisementFilter.Advertisement.ManufacturerData.Add(md);
                    _watcher.Received += OnAdvertisement;
                }
                _watcher.Start();
            }
            catch (Exception ex) { Log.Error("Battery.Watcher", ex); }
        }

        static void OnAdvertisement(Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementWatcher w,
                                    Windows.Devices.Bluetooth.Advertisement.BluetoothLEAdvertisementReceivedEventArgs e)
        {
            foreach (var m in e.Advertisement.ManufacturerData)
            {
                if (m.CompanyId != 0x004C) continue;
                var data = new byte[m.Data.Length];
                using (var r = Windows.Storage.Streams.DataReader.FromBuffer(m.Data)) r.ReadBytes(data);
                // 0x07 = proximity pairing, 25 bytes follow
                if (data.Length < 9 || data[0] != 0x07 || data[1] != 0x19) continue;
                int model = data[3] | (data[4] << 8);          // the same id as "PID&xxxx" of the paired device
                bool flip = ((data[5] >> 4) & 0x02) == 0;       // which bud is the primary one
                int hi = data[6] >> 4, lo = data[6] & 0x0F;
                int flags = data[7] >> 4, cs = data[7] & 0x0F;
                static int Pct(int v) => v <= 10 ? v * 10 : -1;   // 0..10 → 0..100 %, 15 = not available
                var reading = new AppleReading
                {
                    Left = Pct(flip ? hi : lo), Right = Pct(flip ? lo : hi), Case = Pct(cs),
                    ChargingLeft = (flags & (flip ? 0x02 : 0x01)) != 0,
                    ChargingRight = (flags & (flip ? 0x01 : 0x02)) != 0,
                    ChargingCase = (flags & 0x04) != 0,
                    Rssi = e.RawSignalStrengthInDBm, At = DateTime.Now,
                };
                bool changed;
                lock (_appleLock)
                {
                    _apple.TryGetValue(model, out var old);
                    // keep the strongest (nearest) source; a weaker one only after the stronger went quiet
                    if (old != null && reading.Rssi < old.Rssi - 6 && DateTime.Now - old.At < TimeSpan.FromSeconds(15)) continue;
                    changed = reading.Differs(old);
                    _apple[model] = reading;
                }
                if (changed) Changed?.Invoke();
            }
        }

        /// <summary>The user's paired Apple headphones (name and model id), from the A2DP node of each.</summary>
        static List<(string name, int model)> PairedApple()
        {
            var res = new List<(string, int)>();
            IntPtr set = SetupDiGetClassDevsW(IntPtr.Zero, "BTHENUM", IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return res;
            try
            {
                var data = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
                var sb = new StringBuilder(512);
                for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref data); i++)
                {
                    if (!SetupDiGetDeviceInstanceIdW(set, ref data, sb, sb.Capacity, out _)) continue;
                    string id = sb.ToString().ToUpperInvariant();
                    // audio sink profile of a device with Apple's Bluetooth vendor id
                    if (!id.Contains("{0000110B-") || !id.Contains("VID&0001004C_PID&")) continue;
                    int p = id.IndexOf("PID&") + 4;
                    if (!int.TryParse(id.Substring(p, 4), System.Globalization.NumberStyles.HexNumber, null, out int model)) continue;
                    string name = Text(set, ref data, FriendlyNameKey) ?? Text(set, ref data, DeviceDescKey) ?? "AirPods";
                    res.Add((name.Trim(), model));
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return res;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SP_DEVINFO_DATA data, StringBuilder id, int size, out int need);

        static List<BatteryDevice> AppleHeadphones()
        {
            var res = new List<BatteryDevice>();
            var paired = PairedApple();
            if (paired.Count == 0) return res;
            StartListening();
            foreach (var (name, model) in paired)
            {
                AppleReading r;
                lock (_appleLock) _apple.TryGetValue(model, out r);
                // no fresh advertisement: the headphones are away or in a closed case
                if (r == null || DateTime.Now - r.At > TimeSpan.FromMinutes(2)) continue;
                // "AirPods Pro (Anna)" → "AirPods Pro": the owner's name is the same on all three rows
                string product = System.Text.RegularExpressions.Regex.Replace(name, @"\s*\([^)]*\)\s*$", "");
                // over-ear models (AirPods Max, Beats Solo / Studio) have a single battery, reported as the "left" one
                bool overEar = r.Right < 0 && r.Case < 0;
                if (overEar)
                {
                    if (r.Left >= 0) res.Add(new BatteryDevice { Name = name, Kind = DeviceKind.Headphones, Percent = r.Left, Charging = r.ChargingLeft });
                    continue;
                }
                if (r.Left >= 0) res.Add(new BatteryDevice { Name = product + Loc.S(" (левый)", " (left)"), Kind = DeviceKind.AirPodLeft, Percent = r.Left, Charging = r.ChargingLeft });
                if (r.Right >= 0) res.Add(new BatteryDevice { Name = product + Loc.S(" (правый)", " (right)"), Kind = DeviceKind.AirPodRight, Percent = r.Right, Charging = r.ChargingRight });
                if (r.Case >= 0) res.Add(new BatteryDevice { Name = product + Loc.S(" (футляр)", " (case)"), Kind = DeviceKind.AirPodsCase, Percent = r.Case, Charging = r.ChargingCase });
            }            return res;
        }
    }
}