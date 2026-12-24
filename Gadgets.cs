using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;

namespace EdgeMixer
{
    /// <summary>A mouse, a keyboard or another thing the user plugs in or pairs. Sound devices are not among them:
    /// <see cref="SoundState"/> has those.</summary>
    /// <param name="Vendor">The USB vendor ("046D"), or null.</param>
    public sealed record Gadget(string Id, string Name, DeviceKind Kind, string Vendor)
    {
        static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);

        /// <summary>The name is the one of a radio in the socket and not of the thing itself.</summary>
        public bool IsReceiver => Has(Name, "receiver") || Has(Name, "dongle");

        /// <summary>The name is a stock one of Windows or of the chip ("HID Keyboard Device", "USB DISK 2.0").</summary>
        bool IsStock => !IsReceiver && Regex.IsMatch(Name, @"^\s*($|HID\b|USB\b|Generic\b|Mass Storage)", RegexOptions.IgnoreCase);

        public bool Vague => IsReceiver || IsStock;

        public string Title => !IsStock ? Name.Trim() : Kind switch
        {
            DeviceKind.Keyboard => Loc.S("Клавиатура", "Keyboard"),
            DeviceKind.Gamepad => Loc.S("Геймпад", "Gamepad"),
            DeviceKind.Phone => Loc.S("Телефон", "Phone"),
            DeviceKind.Drive => Loc.S("USB-накопитель", "USB drive"),
            _ => Loc.S("Мышь", "Mouse"),
        };
    }

    public sealed record GadgetNews(bool Came, Gadget Device);

    /// <summary>A part of a device as Windows lists it: "USB\VID_046D&amp;PID_C547\…".</summary>
    public readonly record struct GadgetPart(string Id, bool Mouse, bool Keys);

    /// <summary>The gadgets that are connected.</summary>
    public sealed record GadgetState(IReadOnlyList<Gadget> All)
    {
        const string MouseClass = "4d36e96f-e325-11ce-bfc1-08002be10318", KeysClass = "4d36e96b-e325-11ce-bfc1-08002be10318";
        const string True = ":=System.StructuredQueryType.Boolean#True";
        const string PartQuery = "System.Devices.Present" + True + " AND (System.Devices.DeviceInstanceId:~<\"USB\\\" OR System.Devices.DeviceInstanceId:~<\"BTH\" OR System.Devices.DeviceInstanceId:~<\"HID\\\")";

        /// <summary>What came and what went since the earlier state; nothing on the first look.</summary>
        public static IReadOnlyList<GadgetNews> Compare(GadgetState old, GadgetState now)
        {
            if (old == null || now == null) return Array.Empty<GadgetNews>();
            return now.All.Where(g => old.All.All(o => o.Id != g.Id)).Select(g => new GadgetNews(true, g))
                .Concat(old.All.Where(g => now.All.All(n => n.Id != g.Id)).Select(g => new GadgetNews(false, g))).ToList();
        }

        /// <summary>Asks Windows, about 50 ms. Null if it failed on the way: half a list would look like devices that are gone.</summary>
        public static async Task<GadgetState> Read(GadgetState before)
        {
            try
            {
                var boxes = await DeviceInformation.FindAllAsync("System.Devices.Connected" + True, new[] { "System.Devices.CategoryIds" }, DeviceInformationKind.DeviceContainer).AsTask().ConfigureAwait(false);
                var found = await DeviceInformation.FindAllAsync(PartQuery, new[] { "System.Devices.ContainerId", "System.Devices.ClassGuid" }, DeviceInformationKind.Device).AsTask().ConfigureAwait(false);
                static string Bare(DeviceInformation d, string key) => d.Properties.TryGetValue(key, out var v) ? v?.ToString().Trim('{', '}').ToLowerInvariant() : null;
                var parts = found.ToLookup(d => Bare(d, "System.Devices.ContainerId"), d => new GadgetPart(d.Id, Bare(d, "System.Devices.ClassGuid") == MouseClass, Bare(d, "System.Devices.ClassGuid") == KeysClass));
                var all = new List<Gadget>();
                foreach (var box in boxes)
                {
                    var g = before?.All.FirstOrDefault(x => x.Id == box.Id)
                            ?? Of(box.Id, box.Name, box.Properties.TryGetValue("System.Devices.CategoryIds", out var c) ? c as string[] : null, parts[box.Id.Trim('{', '}').ToLowerInvariant()].ToList());
                    if (g != null) all.Add(g);
                }
                return new GadgetState(all);
            }
            catch (Exception ex) { Log.Error("Gadgets.Read", ex); return null; }
        }

        /// <summary>The gadget in a device of Windows, or null if it is something else: a sound device, a screen, the
        /// computer itself, or a virtual keyboard of some program.</summary>
        internal static Gadget Of(string id, string name, string[] categories, IReadOnlyList<GadgetPart> parts)
        {
            bool On(string enumerator) => parts.Any(p => p.Id.StartsWith(enumerator, StringComparison.OrdinalIgnoreCase));
            if (categories == null || !On(@"USB\") && !On("BTH")) return null;
            bool Is(string category) => categories.Any(c => c.StartsWith(category, StringComparison.OrdinalIgnoreCase));
            if (Is("Audio") || Is("Display") || Is("Computer") || Is("Network") || Is("Print")) return null;
            name ??= "";
            var guess = BatteryService.Guess(name, null, 0);
            DeviceKind kind;
            if (Is("Input.Gaming")) kind = DeviceKind.Gamepad;
            else if (Is("Input.Mouse") || Is("Input.Keyboard"))
            {
                if (guess is DeviceKind.Mouse or DeviceKind.Keyboard or DeviceKind.MagicMouse or DeviceKind.Trackpad) kind = guess;
                else
                {
                    // receivers and keyboards with extra keys are both at once: their first interface is what they are
                    var main = parts.Where(p => p.Mouse || p.Keys).OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                    kind = main.Mouse || !main.Keys && Is("Input.Mouse") ? DeviceKind.Mouse : DeviceKind.Keyboard;
                }
            }
            else if (Is("Storage")) kind = DeviceKind.Drive;
            else if ((Is("Communication.Phone") || guess == DeviceKind.Phone) && On(@"USB\")) kind = DeviceKind.Phone;   // by cable: over the air phones come and go by themselves
            else return null;
            var vendor = parts.Select(p => Regex.Match(p.Id, @"^USB\\VID_([0-9A-F]{4})", RegexOptions.IgnoreCase)).FirstOrDefault(m => m.Success);
            return new Gadget(id, name, kind, vendor?.Groups[1].Value.ToUpperInvariant());
        }

        /// <summary>The entry of the gadget in the battery list, or null. A receiver does not say what it belongs to:
        /// its owner is the only device of the same maker, as long as there is one such receiver.</summary>
        public BatteryDevice Own(Gadget g, IEnumerable<BatteryDevice> batteries)
        {
            static bool In(string whole, string part) => part.Length > 2 && whole.Contains(part, StringComparison.OrdinalIgnoreCase);
            var list = batteries.ToList();
            if (!g.Vague) return list.FirstOrDefault(b => In(g.Name, b.Name.Trim()) || In(b.Name, g.Name.Trim()));
            if (g.Vendor == null || All.Any(o => o.Id != g.Id && o.Vague && o.Vendor == g.Vendor)) return null;
            var own = list.Where(b => b.Vendor == g.Vendor && (b.Kind is DeviceKind.Mouse or DeviceKind.Keyboard or DeviceKind.Gamepad)).ToList();
            var same = own.Where(b => b.Kind == g.Kind).ToList();
            return same.Count == 1 ? same[0] : same.Count == 0 && own.Count == 1 ? own[0] : null;
        }
    }

    /// <summary>Hears from Windows that a device was connected or left, over a cable or the air.</summary>
    public sealed class GadgetWatch : IDisposable
    {
        readonly DeviceWatcher _all = DeviceInformation.CreateWatcher("", new[] { "System.Devices.Connected", "System.Devices.CategoryIds" }, DeviceInformationKind.DeviceContainer);

        /// <summary>Raised on a thread of Windows, several times for one device.</summary>
        public event Action Changed;

        public GadgetWatch()
        {
            _all.Added += (_, __) => Changed?.Invoke();
            _all.Updated += (_, __) => Changed?.Invoke();
            _all.Removed += (_, __) => Changed?.Invoke();
        }

        public void Start() => _all.Start();

        public void Dispose()
        {
            if (_all.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) _all.Stop();
        }
    }
}
