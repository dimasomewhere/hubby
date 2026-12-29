using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    /// The charge of a Logitech G435 on its receiver, asked at most every 15 minutes. The requests are those of BatteryHub, see docs/hid-charge.md.
    /// <para>The older receiver (046D:0ACB) tells it only in its mode for new firmware, where it has no sound for a moment. So it is asked only in silence,
    /// first whether the headset is on at all, and it is always led back: that counts only when the receiver says so. Only six frames are ever sent,
    /// <see cref="Enter"/> to <see cref="Leave"/>, nothing else. While it is asked, a mark on the disk says so: if the program dies in the middle, the next
    /// start sends the way out, once.</para>
    /// <para>The newer one (046D:0ADF) tells it in a usual session, with its sound. The mode for new firmware is never used there.</para>
    /// </summary>
    internal sealed class G435Receiver
    {
        internal const ushort Logitech = 0x046D, Receiver = 0x0ACB, NewReceiver = 0x0ADF, Page = 0xFFC0, NewPage = 0xFF00;
        const int Frame = 64, NewFrame = 65;
        /// <summary>06 04 03, the length of the command, the command to the radio part of the receiver: "PA", its group, its number, a length, the rest.</summary>
        internal static readonly byte[] Enter = { 0x06, 0x01, 0x03 }, Linked = { 0x06, 0x04, 0x03, 0x06, 0x00, 0x50, 0x41, 0x0E, 0x01, 0x01, 0xE3 },
            Remote = { 0x06, 0x04, 0x03, 0x07, 0x00, 0x50, 0x41, 0x0E, 0x02, 0x02, 0xE1, 0x01 }, Charge = { 0x06, 0x04, 0x03, 0x07, 0x00, 0x50, 0x41, 0x06, 0x03, 0x01, 0x00, 0x31 },
            Local = { 0x06, 0x04, 0x03, 0x07, 0x00, 0x50, 0x41, 0x0E, 0x04, 0x02, 0xE1, 0x00 }, Leave = { 0x06, 0x08, 0x03 };
        /// <summary>The newer receiver: the session opens, its beginning, the mode is asked, set and asked again, the charge, the mode back, the session closes.</summary>
        internal static readonly byte[] Open = Framed(0x84, 0x01), Start = Framed(0x85, 0x01),
            Begins = Framed(0x80, 0x50, 0x41, 0x06, 0x01, 0x0D, 0x00, 0x25, 0x34, 0x12, 0x5A, 0x5A, 0x01, 0x00, 0x00, 0x00, 0xF0, 0x00, 0x00, 0x00),
            Mode = Framed(0x80, 0x50, 0x41, 0x0E, 0x02, 0x01, 0xE0), NewRemote = Framed(0x80, 0x50, 0x41, 0x0E, 0x03, 0x02, 0xE1, 0x01), ModeAgain = Framed(0x80, 0x50, 0x41, 0x0E, 0x04, 0x01, 0xE0),
            NewCharge = Framed(0x80, 0x50, 0x41, 0x06, 0x05, 0x01, 0x00, 0x31), NewLocal = Framed(0x80, 0x50, 0x41, 0x0E, 0x06, 0x02, 0xE1, 0x00), Close = Framed(0x85, 0x02);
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
        bool _known, _marked;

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
                var now = Now();
                var ours = all.Where(p => p.Product is Receiver or NewReceiver).ToList();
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
                    var port = ours.FirstOrDefault(p => p.Product == Receiver && p.Page == Page && p.Feature >= Frame && p.Out >= Charge.Length);
                    var newer = ours.FirstOrDefault(p => p.Product == NewReceiver && p.Page == NewPage && p.Usage == 1 && p.In == NewFrame && p.Out == NewFrame);
                    if (port != null && _marked) _task = Task.Run(() => Recover(port));
                    else if (port != null && !known && _missed < 2 && !(now < _next)) _task = Task.Run(() => Watch(port));
                    else if (port == null && newer != null && !known && _missed < 2 && !(now < _next)) _task = Task.Run(() => AskNewer(newer));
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
                using var link = port.Open();
                if (link?.MayWrite != true) return;   // the next time
                _marked = false;
                Later();
                bool back = Back(port, link);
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
            try
            {
                using var link = port.Open();
                if (link?.MayWrite != true) { Later(); return; }   // another program holds it
                Mark(true);
                bool quiet = false;
                try { quiet = _quiet(); } catch (Exception ex) { Tell("G435: " + ex.GetType().Name); }
                if (!quiet || _halt.IsSet) { Mark(false); return; }   // the last look, nothing was sent yet
                Later();
                bool back = false;
                var said = new Said();
                try { Talk(link, said); }
                catch (Exception ex) { said.Result = ex.GetType().Name; }
                finally
                {
                    if (said.Remote && !Order(link, Local)) Order(link, Local);
                    back = Back(port, link);
                    if (back) Mark(false);   // else the next start tries once more
                }
                Heard(said, back);
            }
            catch (Exception ex) { Later(); lock (_gate) _missed++; Tell("G435: " + ex.GetType().Name); }
            finally { Ended(); }
            if (_last != null) Changed();
        }

        /// <summary>What a reading has brought.</summary>
        sealed class Said
        {
            public int? Volts;
            /// <summary>The headset is off or out of reach: that is no failure.</summary>
            public bool Off;
            /// <summary>The mode in which the headset answers and not the receiver may be on.</summary>
            public bool Remote;
            public string Result;
        }

        void Heard(Said said, bool back)
        {
            lock (_gate)
            {
                if (said.Volts != null || said.Off || !_halt.IsSet || !back) _missed = !back ? 2 : said.Volts == null && !said.Off ? _missed + 1 : 0;   // stopped by the program itself: that is no failure
                if (said.Volts is int mv) { _last = (Percent(mv), Now()); said.Result = $"{mv} mV, about {Percent(mv)} %"; }
            }
            Tell("G435: " + said.Result + (back ? "" : ", the receiver did not take the way out") + (_missed >= 2 ? ", not asked again until it is connected anew" : ""));
        }

        void Talk(IHidLink link, Said said)
        {
            said.Result = "request not taken";
            if (!Order(link, Enter)) return;
            // The charge must never be the first question of a session: that has hung receivers until they were pulled out.
            if (!Order(link, Linked)) return;
            said.Result = "no answer";
            if (Answer(link, IsOn) is not bool on) return;
            if (!on) { said.Off = true; said.Result = "the headset is off"; return; }
            for (int i = 0; i < 4 && link.GetFeature(0x06) is byte[] old && old[1] != 0xFF; i++) { }   // old answers
            said.Result = "request not taken";
            said.Remote = true;
            if (_halt.IsSet || !Order(link, Remote)) return;   // without this mode the receiver itself answers, with a false level
            if (!Order(link, Charge)) return;
            said.Result = "no answer";
            said.Volts = Answer(link, a => Volts(a));
        }

        /// <summary>The receiver puts its answers into the feature report, FF: nothing there yet.</summary>
        T? Answer<T>(IHidLink link, Func<byte[], T?> read) where T : struct
        {
            for (int i = 0; i < 40 && !_halt.IsSet; i++)
            {
                if (link.GetFeature(0x06) is byte[] a && a[1] != 0xFF && read(a) is T value) return value;
                Pause(25);
            }
            return null;
        }

        /// <summary>The way out, up to three times, each time but the first through a new door. True: the receiver has confirmed it.</summary>
        bool Back(IHidPort port, IHidLink link)
        {
            if (Order(link, Leave)) return true;
            for (int i = 0; i < 2; i++)
            {
                Pause(150);
                try { using var anew = port.Open(); if (anew != null && Order(anew, Leave)) return true; }
                catch (Exception) { }
            }
            return false;
        }

        /// <summary>One frame to the older receiver. True: it has confirmed it.</summary>
        static bool Order(IHidLink link, byte[] frame)
        {
            try
            {
                Empty(link);
                if (!link.Write(frame)) return false;
                var time = Stopwatch.StartNew();
                while (link.Read(TimeSpan.FromMilliseconds(900) - time.Elapsed) is byte[] a)   // the volume keys of the headset come here too
                    if (a.Length >= 2 && a[0] == 0x06 && a[1] is 0x5A or 0xFE) return true;
            }
            catch (Exception) { }
            return false;
        }

        /// <summary>What came before the question is no answer to it.</summary>
        static void Empty(IHidLink link) { for (int i = 0; i < 16 && link.Read(TimeSpan.FromMilliseconds(1)) != null; i++) { } }

        // ---- the newer receiver ----

        void AskNewer(IHidPort port)
        {
            if (!Begin()) return;
            try
            {
                _marked = false;   // the older receiver is not there any more
                Later();
                using var link = port.Open();
                if (link?.MayWrite != true) return;
                var said = new Said();
                // it misses a question now and then
                for (int i = 0; i < 2 && !_halt.IsSet && said.Volts == null && said.Result == null; i++) Session(link, said);
                if (said.Volts == null && said.Result == null) { said.Off = true; said.Result = _halt.IsSet ? "stopped" : "no answer, the headset is off"; }
                Heard(said, true);
            }
            catch (Exception ex) { lock (_gate) _missed++; Tell("G435: " + ex.GetType().Name); }
            finally { Ended(); }
            if (_last != null) Changed();
        }

        /// <summary>No charge and no result: nobody has answered.</summary>
        void Session(IHidLink link, Said said)
        {
            byte[] charge = null;
            bool Ask(byte[] frame, int ms) => !_halt.IsSet && Exchange(link, frame, ms, ref charge);
            bool remote = false;
            try
            {
                bool taken = Ask(Open, 50) && Ask(Start, 50) && Ask(Begins, 450) && Ask(Mode, 120) && (remote = true) && Ask(NewRemote, 120) && Ask(ModeAgain, 120) && Ask(NewCharge, 600);
                if (charge != null) said.Volts = NewVolts(charge);
                else if (!taken && !_halt.IsSet) said.Result = "request not taken";
            }
            catch (Exception ex) { said.Result = ex.GetType().Name; }
            finally
            {
                foreach (var last in remote ? new[] { NewLocal, Close } : new[] { Close })
                    try { if (!Exchange(link, last, 50, ref charge)) Exchange(link, last, 50, ref charge); } catch (Exception) { }
            }
        }

        /// <summary>One frame, and what comes within its time. False: it was not taken.</summary>
        static bool Exchange(IHidLink link, byte[] frame, int ms, ref byte[] charge)
        {
            Empty(link);
            if (!link.Write(frame)) return false;
            var time = Stopwatch.StartNew();
            while (link.Read(TimeSpan.FromMilliseconds(ms) - time.Elapsed) is byte[] a)
                if (frame == NewCharge && NewVolts(a) != null) { charge = a; break; }
            return true;
        }

        /// <summary>Report 0, the kind, the length of the body, a checksum over the whole (CRC-16/XMODEM), the body.</summary>
        internal static byte[] Framed(byte kind, params byte[] body)
        {
            var a = new byte[NewFrame];
            (a[1], a[2]) = (kind, (byte)body.Length);
            body.CopyTo(a, 5);
            int sum = Sum(a.AsSpan(1));
            (a[3], a[4]) = ((byte)sum, (byte)(sum >> 8));
            return a;
        }

        internal static int Sum(ReadOnlySpan<byte> bytes)
        {
            int sum = 0;
            foreach (byte b in bytes)
            {
                sum ^= b << 8;
                for (int i = 0; i < 8; i++) sum = ((sum & 0x8000) != 0 ? sum << 1 ^ 0x1021 : sum << 1) & 0xFFFF;
            }
            return sum;
        }

        // ---- the answers ----

        /// <summary>Is the headset there? The last byte is the length of what counts, the rest is old.</summary>
        internal static bool? IsOn(byte[] a)
        {
            if (a == null || a.Length < Frame) return null;
            int end = Math.Min(1 + a[Frame - 1], Frame - 1);
            for (int i = 1; i + 3 < end; i++)
                if (a[i] == 0x02 && a[i + 1] == 0x00 && a[i + 2] == 0xE3) return a[i + 3] switch { 0 => false, 1 => true, _ => null };
            return null;
        }

        /// <summary>The voltage in an answer, in millivolts. Null if there is none that a battery can have.</summary>
        internal static int? Volts(byte[] a) => Volts(a, 0x80);
        /// <summary>The newer receiver does not mark its answers with 80.</summary>
        internal static int? NewVolts(byte[] a) => Volts(a, 0);

        static int? Volts(byte[] a, int mark)
        {
            for (int i = 0; a != null && i + 6 < a.Length; i++)
                if (a[i] == 0x07 && a[i + 1] == 0x00 && a[i + 2] == 0x06 && (a[i + 3] & mark) == mark && a[i + 4] == 0x00 && (a[i + 5] | a[i + 6] << 8) is int mv and >= 3000 and <= 4300) return mv;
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
