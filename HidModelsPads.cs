using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace EdgeMixer
{
    /// <summary>Gamepads. Those of Sony, Nintendo and Valve are only listened to: they tell their charge along with their buttons. See docs/hid-charge.md.</summary>
    internal sealed partial class HidBattery
    {
        const ushort Nintendo = 0x057E, Valve = 0x28DE, Nvidia = 0x0955;

        static (ushort Vendor, string Name, int Pid)[] Listened => new[]
        {
            (Sony, "DualSense", 0x0CE6), (Sony, "DualSense Edge", 0x0DF2), (Sony, "DualShock 4", 0x05C4), (Sony, "DualShock 4", 0x09CC), (Sony, "DualShock 4", 0x0BA0),
            (Nintendo, "Joy-Con (L)", 0x2006), (Nintendo, "Joy-Con (R)", 0x2007), (Nintendo, "Nintendo Switch Pro Controller", 0x2009),
        };

        /// <summary>Taken from the older Bluetooth too: Windows does not know their charge there.</summary>
        internal static bool OnBluetooth(ushort vendor, ushort product) => vendor is Sony or Nintendo && Listened.Any(l => l.Vendor == vendor && l.Pid == product);

        static IEnumerable<HidModel> PadModels()
        {
            IEnumerable<HidModel> Pad(ushort vendor, string name, int[] ids, Func<HidTalk, HidCharge> talk) => Row(vendor, DeviceKind.Gamepad, name, ids, None, talk);
            IEnumerable<HidModel> Several(ushort vendor, string name, int[] ids, Func<HidTalk, IEnumerable<HidCharge>> many) => Row(vendor, DeviceKind.Gamepad, name, ids, None, null).Select(m => m with { Many = many });
            return Listened.SelectMany(l => Several(l.Vendor, l.Name, Ids(l.Pid), t => Pads(t, l.Name, l.Vendor == Nintendo ? SwitchPad : l.Name.StartsWith("DualSense") ? DualSense : DualShock)))
                .Concat(new[]
                {
                    Pad(0x2DC8, "8BitDo Ultimate 2 Wireless", Ids(0x310B, 0x6013), Ultimate2),
                    Pad(0x37D7, "Flydigi Vader 5 Pro", Ids(0x2401), t => Flydigi(t, 0, 5, 130)),
                    Pad(0x37D7, "Flydigi Apex 5", Ids(0x2501), t => Flydigi(t, 3, 5, 128, 129, 133, 134, 135)),
                    Pad(0x37D7, "Flydigi Apex 6", Ids(0x2502), t => Flydigi(t, 0, 10, 149, 150, 152)),
                    Pad(0x3537, "GameSir Nova 2", Ids(0x1098, 0x100F), t => t.Say(p => p.Page == 0xFF7A && p.Out >= 3 && p.In >= 20, new byte[] { 0, 1, 1 }, d => d.Length > 18 && d[0] == 1, 1000) is byte[] a ? GameSir(t, a[18]) : t.Gone()),
                    Pad(0x3537, "GameSir Super Nova", Ids(0x103E), SuperNova),
                    Pad(0x20BC, "BEITONG KP40D", Ids(0x515C), t => t.Say(At(0xFF, 3, 1), new byte[] { 2, 0x15 }, d => d.Length > 4 && Begins(d, 2, 0x15), 800) is byte[] a && a[4] is 0x50 or 0x51 ? Awake(a[2], a[4] == 0x51) : t.Gone()),
                    Pad(Nvidia, "NVIDIA SHIELD Controller", Ids(0x7214), Shield),
                    Several(Valve, "Steam Controller", Ids(0x1304, 0x1305), t => Steam(t, "Steam Controller")),
                    Several(Valve, "Steam Controller (2015)", Ids(0x1142), t => Steam(t, "Steam Controller (2015)")),
                }.SelectMany(m => m));
        }

        // ---- listened to ----

        /// <summary>Every one of the same kind has a collection of its own.</summary>
        static IEnumerable<HidCharge> Pads(HidTalk t, string name, Func<byte[], HidCharge> read)
        {
            int n = 0;
            t.Away = true;   // on Bluetooth the charge comes only while a game or Steam has asked for the full reports
            foreach (var port in t.Ports.Where(p => p.Page == 1 && p.Usage is 4 or 5 && p.In > 0))
            {
                n++;
                if (t.Link(port) is IHidLink link && t.Hear(link, 250, read) is HidCharge c && !c.Off) yield return c with { Name = n == 1 ? name : $"{name} #{n}" };
            }
        }

        /// <summary>The report on USB is 01 with 64 bytes; on Bluetooth 01 is a short one without the charge, and the full one has another number.</summary>
        static HidCharge DualSense(byte[] a)
        {
            int at = a.Length == 64 && a[0] == 1 ? 53 : a.Length > 54 && a[0] == 0x31 ? 54 : 0;
            if (at == 0) return null;
            return (a[at] >> 4) switch { 0 => HidCharge.Of(Math.Min(100, (a[at] & 15) * 10 + 5), false), 1 => HidCharge.Of(Math.Min(100, (a[at] & 15) * 10 + 5), true), 2 => HidCharge.Of(100, false), _ => HidCharge.Gone };
        }

        static HidCharge DualShock(byte[] a)
        {
            int at = a.Length == 64 && a[0] == 1 ? 30 : a.Length > 33 && a[0] == 0x11 ? 32 : 0;
            if (at == 0) return null;
            if (a[0] == 1 && (a[at + 1] & 4) != 0) return HidCharge.Gone;   // the adapter without a gamepad
            int level = a[at] & 15;
            bool cable = (a[at] & 16) != 0;
            return cable && level > 11 ? HidCharge.Gone : HidCharge.Of(level >= 10 ? 100 : level * 10 + 5, cable && level < 11);
        }

        /// <summary>Five steps.</summary>
        static HidCharge SwitchPad(byte[] a) => a.Length > 2 && a[0] is 0x21 or 0x30 or 0x31 && a[2] >> 5 <= 4 ? HidCharge.Of((a[2] >> 5) * 25, (a[2] & 16) != 0 && a[2] >> 5 < 4) : null;

        static IEnumerable<HidCharge> Steam(HidTalk t, string name)
        {
            t.Away = true;
            bool old = t.Product == 0x1142;
            // null: something else; a level, "there" or gone
            HidCharge Read(byte[] a)
            {
                if (old) return a.Length < 15 || a[0] != 1 || a[1] != 0 ? null : a[2] == 4 && a[3] == 11 && Low(a, 12) != 0 ? HidCharge.Of(a[14], false) : a[2] == 3 && a[4] == 1 ? HidCharge.Gone : null;
                return a.Length < 2 ? null : a[0] == 0x43 && a.Length >= 15 && a[1] is 1 or 2 or 4 ? HidCharge.Of(a[2], a[1] == 2) : a[0] is 0x79 or 0x46 && a[1] == 1 ? HidCharge.Gone : null;
            }
            if (!t.Memory.TryGetValue("slots", out var kept)) t.Memory["slots"] = kept = new List<int>();
            var slots = (List<int>)kept;
            foreach (var port in t.Ports.Where(p => p.Page == 0xFF00 && p.In >= 15 && (old ? p.Interface is >= 1 and <= 4 : p.Usage == 1 && p.Interface is >= 2 and <= 5)).OrderBy(p => p.Interface))
            {
                if (t.Link(port) is not IHidLink link) continue;
                // one that is on sends its buttons all the time, and its charge every 2.5 seconds
                HidCharge first = null;
                if (t.Hear(link, 400, a => { first = Read(a); return a; }) == null || first?.Off == true) continue;
                var c = first ?? t.Hear(link, 2900, Read);
                if (c == null || c.Off) continue;
                if (!slots.Contains(port.Interface)) slots.Add(port.Interface);
                int n = slots.IndexOf(port.Interface) + 1;
                yield return c with { Name = n == 1 ? name : $"{name} #{n}" };
            }
        }

        // ---- asked ----

        static HidCharge Ultimate2(HidTalk t)
        {
            byte[] Get(byte command, byte length) => t.Say(p => p.Page is 0xFF7A or 0xFFA0 && p.Usage == 1 && p.In >= 64 && p.Out >= 64, new byte[] { 0x81, 4, command, 1, 0, 0, length, 0 },
                d => d.Length > 23 && Begins(d, 2, 4, 4, 0, command, 1), 400);
            if (Get(0x20, 0) is byte[] link && link[18] == 0) return t.Gone();
            if (Get(0x21, 6) is not byte[] a || a[6] != 6 || a[7] != 0) return t.Gone();   // on its cable it does not tell the level
            return Awake(a[18] & 0x7F, false) is HidCharge c ? c with { Charging = a[18] > 0x7F && c.Percent < 100 } : t.Gone();
        }

        /// <summary>The level in steps. While it charges there is none.</summary>
        static HidCharge Flydigi(HidTalk t, byte number, int steps, params byte[] models)
        {
            static byte[] Body(byte[] d) => d.Length > 0 && d[0] == 4 ? d[1..] : d;
            if (t.Say(At(0xFFA0, 1), new byte[] { number, 0x5A, 0xA5, 1, 2, 0 }, d => Body(d) is var b && b.Length >= 12 && Begins(b, 0x5A, 0xA5, 1), 600) is not byte[] a) return t.Gone();
            var r = Body(a);
            if (!models.Contains(r[5]) || r[6] > 2) { (t.Odd, t.Trouble) = (a, "unknown model"); return null; }
            return (r[11] >> 4) switch { 0 when (r[11] & 15) <= steps => HidCharge.Of((r[11] & 15) * 100.0 / steps, false), 2 => HidCharge.Of(100, false), _ => t.Gone() };
        }

        /// <summary>FF: on the charger, without a level.</summary>
        static HidCharge GameSir(HidTalk t, byte level) => level is > 0 and <= 100 ? HidCharge.Of(level, false) : t.Gone();

        static HidCharge SuperNova(HidTalk t)
        {
            var port = t.Port(p => p.Page == 0xFFA0 && p.Out == 32 && p.In == 64 && p.Feature == 0);
            if (port == null || t.Say(p => p == port, new byte[] { 7, 3, 0x0A, 1 }, d => d.Length >= 15 && d[0] == 6 && d[1] >= 14 && d[2] == 0x0A && d[3] == 1, 900) is not byte[] a) return t.Gone();
            string title = port.Title?.Trim() ?? "";   // the Tarantula Pro has the same receiver
            string name = !title.Contains("nova", StringComparison.OrdinalIgnoreCase) && !title.Contains("tarantula", StringComparison.OrdinalIgnoreCase) ? null : title.Contains("gamesir", StringComparison.OrdinalIgnoreCase) ? title : "GameSir " + title;
            return GameSir(t, a[13]) is HidCharge c ? c with { Name = name } : null;
        }

        static HidCharge Shield(HidTalk t)
        {
            byte[] Get(byte what) => t.Say(p => p.In >= 33 && p.Out >= 33, new byte[] { 4, what, 0 }, d => d.Length > 14 && Begins(d, 3, what, 0), 1000);
            if (Get(0x07) is not byte[] a || Low(a, 3) == 0) return t.Gone();
            return HidCharge.Of(a[14], Get(0x3A) is byte[] c && c[3] == 1 && c[5] == 2);
        }
    }

    public static partial class BatteryService
    {
        [DllImport("xinput1_4.dll")] static extern uint XInputGetBatteryInformation(uint user, byte type, out XPower power);
        [StructLayout(LayoutKind.Sequential)] struct XPower { public byte Type, Level; }

        static bool _noXInput;
        static DateTime _xAt;
        static List<BatteryDevice> _xLast = new List<BatteryDevice>();

        /// <summary>Gamepads on the Xbox Wireless Adapter: Windows gives one of four levels, which are shown as 5, 15, 50 and 100 percent.</summary>
        static List<BatteryDevice> XboxPads()
        {
            if (_noXInput) return _xLast;
            if (DateTime.UtcNow - _xAt < TimeSpan.FromMinutes(1)) return _xLast;
            _xAt = DateTime.UtcNow;
            try
            {
                return _xLast = XboxPads(i => XInputGetBatteryInformation((uint)i, 0, out var p) == 0 ? (p.Type, p.Level) : null,
                    () => HidPaths("045e").Any(p => p.Contains("{00001812-", StringComparison.OrdinalIgnoreCase) || p.Contains("{00001124-", StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { _noXInput = true; return _xLast = new List<BatteryDevice>(); }
        }

        /// <param name="blue">One of Microsoft's is connected by Bluetooth: Windows tells its exact charge, and which of these it is cannot be told, so none is shown twice.</param>
        internal static List<BatteryDevice> XboxPads(Func<int, (byte Type, byte Level)?> ask, Func<bool> blue)
        {
            var res = new List<BatteryDevice>();
            string name = Loc.S("Геймпад Xbox", "Xbox controller");
            for (int i = 0; i < 4; i++)
                if (ask(i) is (2 or 3, <= 3) p)   // 0 nobody, 1 a cable or a receiver of another brand, which has no level here
                    res.Add(new BatteryDevice { Name = res.Count == 0 ? name : $"{name} #{res.Count + 1}", Kind = DeviceKind.Gamepad, Vendor = "045E", Percent = p.Level switch { 0 => 5, 1 => 15, 2 => 50, _ => 100 } });
            return res.Count > 0 && blue() ? new List<BatteryDevice>() : res;
        }
    }
}
