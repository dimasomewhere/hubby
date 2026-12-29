using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;

namespace EdgeMixer
{
    /// <summary>
    /// The charge of a Logitech G435 on its receiver (046D:0ACB). The receiver tells it only in its mode for new firmware, where
    /// it has no sound for about a second. So it is asked only in silence, at most every 15 minutes, and it is always led
    /// back to its usual mode. Only five frames are ever sent, <see cref="Enter"/> to <see cref="Leave"/>, nothing else. While it is asked, a mark on the
    /// disk says so: if the program dies in the middle, the next start sends the way out, once. Sources: docs/hid-charge.md.
    /// </summary>
    internal sealed class G435Receiver
    {
        internal const ushort Logitech = 0x046D, Receiver = 0x0ACB, OtherReceiver = 0x0ADF, Page = 0xFFC0;
        const int Frame = 64;
        internal static readonly byte[] Enter = { 0x06, 0x01, 0x03 }, Remote = { 0x06, 0x04, 0x03, 0x00, 0x07, 0x50, 0x41, 0x0E, 0x00, 0x02, 0xE1, 0x01 },
            Charge = { 0x06, 0x04, 0x03, 0x00, 0x07, 0x50, 0x41, 0x06, 0x00, 0x01, 0x00, 0x31 }, Local = { 0x06, 0x04, 0x03, 0x00, 0x07, 0x50, 0x41, 0x0E, 0x00, 0x02, 0xE1, 0x00 },
            Leave = { 0x06, 0x08, 0x03 };
        internal static readonly TimeSpan Every = TimeSpan.FromMinutes(15), Hold = TimeSpan.FromMinutes(30), Silence = TimeSpan.FromSeconds(10), Away = TimeSpan.FromMinutes(1);

        readonly Func<IEnumerable<IHidPort>> _ports;
        readonly Func<bool> _quiet;
        readonly string _file;
        internal Func<DateTime> Now = () => DateTime.UtcNow;
        internal Action<string> Tell = Log.Note;
        internal Action<int> Pause = Thread.Sleep;
        /// <summary>A new level: called in the background.</summary>
        internal Action Changed = () => { };
        /// <summary>Nothing is sent before the program itself says so: a diagnostic run ends whenever it likes.</summary>
        internal bool On;

        readonly object _gate = new object();
        readonly ManualResetEventSlim _halt = new ManualResetEventSlim(), _free = new ManualResetEventSlim(true);
        Task _task;
        (int Percent, DateTime At)? _last;
        DateTime? _next, _ended, _gone;
        int _missed;
        bool _known, _marked, _toldOther;

        /// <param name="quiet">No program uses the sound or the microphone of the headset at this moment, and that is certain.</param>
        /// <param name="file">When it was last asked, and whether that came to its end.</param>
        public G435Receiver(Func<IEnumerable<IHidPort>> ports, Func<bool> quiet, string file) => (_ports, _quiet, _file) = (ports, quiet, file);

        /// <summary>The last level, at once. When it is time, the next one is asked for in the background.</summary>
        /// <param name="known">Windows or G HUB shows this headset already: the receiver is left alone.</param>
        public BatteryDevice Read(bool known)
        {
            lock (_gate)
            {
                var all = _ports().Where(p => p.Vendor == Logitech).ToList();
                if (!_toldOther && all.Any(p => p.Product == OtherReceiver)) { _toldOther = true; Tell("HID 046D:0ADF (G435): another receiver, not asked"); }
                var now = Now();
                var ours = all.Where(p => p.Product == Receiver).ToList();
                bool busy = _task?.IsCompleted == false;
                if (ours.Count == 0)
                {
                    // the reading itself can make it leave for a moment: that is no new connection
                    if (!busy && !(now - _ended < Away)) _gone ??= now;
                    return null;
                }
                if (_gone != null) { _gone = null; _missed = 0; _last = null; }
                if (On && !_halt.IsSet && !busy)
                {
                    Remember(now);
                    var port = ours.FirstOrDefault(p => p.Page == Page && p.Feature >= Frame);
                    if (port != null && _marked) _task = Task.Run(() => Recover(port));
                    else if (port != null && !known && _missed < 2 && !(now < _next)) _task = Task.Run(() => Watch(port));
                }
                if (known || _last is not (int percent, DateTime at) || now - at > Hold || now < at) return null;
                return new BatteryDevice { Name = "Logitech G435", Kind = DeviceKind.Headphones, Vendor = "046D", Percent = percent };
            }
        }

        /// <summary>Nothing begins any more; what has begun is waited for.</summary>
        public void Halt()
        {
            lock (_free) _halt.Set();
            _free.Wait(TimeSpan.FromSeconds(10));   // it takes two; a driver that hangs must not keep the program open
        }

        /// <summary>After sleep.</summary>
        public void Resume()
        {
            lock (_gate)
            {
                _halt.Reset();
                var soon = Now() + Away;
                if (!(_next > soon)) _next = soon;
            }
        }

        /// <summary>From here on <see cref="Halt"/> waits. False: it was called before.</summary>
        bool Begin()
        {
            lock (_free)
            {
                if (_halt.IsSet) return false;
                _free.Reset();
                return true;
            }
        }

        /// <summary>The self-test waits for the background.</summary>
        internal void Settle() => _task?.Wait();

        // ---- the mark ----

        /// <summary>What the last run left behind.</summary>
        void Remember(DateTime now)
        {
            if (_known) return;
            _known = true;
            try
            {
                if (!File.Exists(_file)) return;
                var said = File.ReadAllText(_file).Split(' ');
                _marked = said[0] == "open";
                if (said.Length > 1 && DateTime.TryParse(said[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) && at <= now) _next = at + Every;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _missed = 2; Tell("G435: " + ex.GetType().Name); }   // perhaps it says "open"
        }

        /// <summary>On the disk itself when this returns.</summary>
        void Mark(bool open)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file));
            using var f = new FileStream(_file, FileMode.Create, FileAccess.Write, FileShare.Read);
            f.Write(Encoding.ASCII.GetBytes((open ? "open " : "done ") + Now().ToString("O", CultureInfo.InvariantCulture)));
            f.Flush(true);
        }

        /// <summary>The last run ended in the middle: only the way out, once.</summary>
        void Recover(IHidPort port)
        {
            if (!Begin()) return;
            try
            {
                using var link = port.Open(true);
                if (link == null) return;   // the next time
                _marked = false;
                Later();
                bool back = Send(link, Leave);
                Mark(false);
                Tell("G435: the last reading was cut off, " + (back ? "the receiver is back" : "the receiver did not take the way out"));
            }
            catch (Exception ex) { _marked = false; Tell("G435: " + ex.GetType().Name); }
            finally { Ended(); }
        }

        void Later() { lock (_gate) _next = Now() + Every; }
        void Ended() { lock (_gate) _ended = Now(); _free.Set(); }

        // ---- the reading ----

        void Watch(IHidPort port)
        {
            try
            {
                for (var left = Silence; left > TimeSpan.Zero; left -= TimeSpan.FromSeconds(1))
                {
                    if (_halt.IsSet || !_quiet()) return;
                    Pause(1000);
                }
            }
            catch (Exception ex) { Later(); Tell("G435: " + ex.GetType().Name); return; }   // not known: not quiet
            Ask(port);
        }

        void Ask(IHidPort port)
        {
            if (!Begin()) return;
            string result = null;
            try
            {
                using var link = port.Open(true);
                if (link == null) { Later(); return; }
                Mark(true);
                bool quiet = false;
                try { quiet = _quiet(); } catch (Exception ex) { Tell("G435: " + ex.GetType().Name); }
                if (!quiet || _halt.IsSet) { Mark(false); return; }   // the last look, nothing was sent yet
                Later();
                bool back = false;
                int? volts = null;
                try { volts = Talk(link, ref result); }
                catch (Exception ex) { result = ex.GetType().Name; }
                finally
                {
                    if (!Send(link, Local)) Send(link, Local);
                    for (int i = 0; i < 3 && !back; i++) { if (i > 0) Pause(100); back = Send(link, Leave); }
                    if (back) Mark(false);   // else the next start tries once more
                }
                lock (_gate)
                {
                    if (volts != null || !_halt.IsSet || !back) _missed = !back ? 2 : volts == null ? _missed + 1 : 0;   // stopped by the program itself: that is no failure
                    if (volts is int mv) { _last = (Percent(mv), Now()); result = $"{mv} mV, about {Percent(mv)} %"; }
                }
                Tell("G435: " + result + (back ? "" : ", the receiver did not take the way out") + (_missed >= 2 ? ", not asked again until it is connected anew" : ""));
            }
            catch (Exception ex) { Later(); lock (_gate) _missed++; Tell("G435: " + ex.GetType().Name); }
            finally { Ended(); }
            if (_last != null) Changed();
        }

        int? Talk(IHidLink link, ref string result)
        {
            result = "request not taken";
            if (!link.SetFeature(Whole(Enter))) return null;
            Pause(250);
            link.GetFeature(0x06);   // an old answer
            if (!link.SetFeature(Whole(Remote))) return null;   // without this mode it answers a false 102
            Pause(120);
            if (!link.SetFeature(Whole(Charge))) return null;
            result = "no answer";
            for (int i = 0; i < 20 && !_halt.IsSet; i++)
            {
                Pause(50);
                if (Volts(link.GetFeature(0x06)) is int mv) return mv;
            }
            return null;
        }

        static byte[] Whole(byte[] start) { var a = new byte[Frame]; start.CopyTo(a, 0); return a; }

        static bool Send(IHidLink link, byte[] start)
        {
            try { return link.SetFeature(Whole(start)); }
            catch (Exception) { return false; }
        }

        /// <summary>The voltage in an answer, in millivolts. Null if there is none that a battery can have.</summary>
        internal static int? Volts(byte[] a)
        {
            for (int i = 0; a != null && i + 4 < a.Length; i++)
                if (a[i] == 0x06 && a[i + 1] == 0x80 && a[i + 2] == 0x00 && (a[i + 3] | a[i + 4] << 8) is int mv and >= 3000 and <= 4300) return mv;
            return null;
        }

        static readonly (int Mv, int Percent)[] Curve = { (3300, 0), (3500, 5), (3600, 10), (3650, 20), (3700, 30), (3750, 40), (3800, 50), (3900, 65), (4000, 80), (4100, 90), (4200, 100) };

        /// <summary>Roughly: straight lines between the points.</summary>
        internal static int Percent(int mv)
        {
            if (mv <= Curve[0].Mv) return 0;
            for (int i = 1; i < Curve.Length; i++)
                if (mv <= Curve[i].Mv)
                {
                    var (a, b) = (Curve[i - 1], Curve[i]);
                    return (int)Math.Round(a.Percent + (double)(mv - a.Mv) * (b.Percent - a.Percent) / (b.Mv - a.Mv));
                }
            return 100;
        }
    }

    public static partial class BatteryService
    {
        static readonly G435Receiver G435 = new G435Receiver(HidPorts, () => QuietDevice("vid_046d&pid_0acb", "G435"), Path.Combine(AppSettings.Dir, "g435.txt")) { Changed = () => Changed?.Invoke() };

        /// <summary>The program runs until its end from here on: a reading that must not be cut off may begin.</summary>
        internal static void AllowLongReads() => G435.On = true;
        /// <summary>The program closes or the computer goes to sleep: nothing begins, what has begun is waited for.</summary>
        internal static void HaltReads() => G435.Halt();
        internal static void ResumeReads() => G435.Resume();

        static IEnumerable<BatteryDevice> Together(List<BatteryDevice>[] results, G435Receiver headset)
        {
            var all = Together(results);
            try { if (headset.Read(all.Any(d => d.Name.Contains("G435", StringComparison.OrdinalIgnoreCase))) is BatteryDevice d) all.Add(d); }
            catch (Exception ex) { Log.Error("Battery.G435", ex); }
            return all;
        }

        /// <summary>
        /// No program has a stream open on the device, neither for sound nor for its microphone, and nothing sounds on it. A call in which nobody speaks has
        /// its streams open. A device that Windows does not list is not quiet: nothing is known about it.
        /// </summary>
        static bool QuietDevice(string ids, string name)
        {
            using var all = new MMDeviceEnumerator();
            bool heard = false;
            foreach (var d in all.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
                using (d)
                {
                    if (!d.FriendlyName.Contains(name, StringComparison.OrdinalIgnoreCase) && !Has(d, ids)) continue;
                    heard |= d.DataFlow == DataFlow.Render;
                    if (d.AudioMeterInformation.MasterPeakValue > 0.0001f) return false;
                    var sessions = d.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                        using (var s = sessions[i])
                            if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive) return false;
                }
            return heard;
        }

        /// <summary>One of its properties is the path of the USB device it belongs to.</summary>
        internal static bool Has(MMDevice d, string ids)
        {
            var p = d.Properties;
            for (int i = 0; i < p.Count; i++)
                try { if (p[i].Value is string s && s.Contains(ids, StringComparison.OrdinalIgnoreCase)) return true; }
                catch (Exception) { }   // a kind of value NAudio does not know
            return false;
        }
    }
}
