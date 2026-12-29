using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NAudio.CoreAudioApi;

namespace EdgeMixer
{
    /// <summary>
    /// One process of an app that plays sound (usually one window). Several processes of the same program are one
    /// <see cref="AudioApp"/> with several streams, so they share one ring but can be set separately.
    /// </summary>
    public sealed class AudioStream
    {
        public int Pid;
        public string Title;
        public DateTime LastSound = DateTime.MinValue;
        internal readonly List<AudioSessionControl> Sessions = new List<AudioSessionControl>();

        float _lastVolume;

        /// <summary>0…1. The last known value while it cannot be read, so a failure does not look like silence.</summary>
        public float Volume
        {
            get
            {
                try { return _lastVolume = Sessions.Count > 0 ? Sessions.Max(s => s.SimpleAudioVolume.Volume) : 0; }
                catch (Exception ex) { Log.Error("Audio.Stream.Volume.get " + Pid, ex); return _lastVolume; }
            }
            set
            {
                float v = Math.Clamp(value, 0f, 1f);
                try { foreach (var s in Sessions) s.SimpleAudioVolume.Volume = v; }
                catch (Exception ex) { Log.Error("Audio.Stream.Volume.set " + Pid, ex); }
            }
        }

        public bool Mute
        {
            get
            {
                try { return Sessions.Count > 0 && Sessions.All(s => s.SimpleAudioVolume.Mute); }
                catch (Exception ex) { Log.Error("Audio.Stream.Mute.get " + Pid, ex); return false; }
            }
            set
            {
                try { foreach (var s in Sessions) s.SimpleAudioVolume.Mute = value; }
                catch (Exception ex) { Log.Error("Audio.Stream.Mute.set " + Pid, ex); }
            }
        }

        public float Peak
        {
            get
            {
                try
                {
                    float p = 0;
                    foreach (var s in Sessions) p = Math.Max(p, s.AudioMeterInformation.MasterPeakValue);
                    return p;
                }
                catch (Exception ex) { Log.Error("Audio.Stream.Peak " + Pid, ex); return 0; }
            }
        }
    }

    /// <summary>One program (or the master channel) shown as a ring.</summary>
    public sealed class AudioApp
    {
        public string Key;
        public string PinKey;
        public int Pid;
        public string Name;
        public bool IsMaster;
        public bool IsSystem;
        /// <summary>The default microphone: its level, mute and input meter.</summary>
        public bool IsMic;
        public ImageSource Icon;
        /// <summary>The program file; null for the master channel, system sounds and processes that cannot be read.</summary>
        public string Path;
        /// <summary>Ring colour taken from the icon; null if the icon is black, white or grey, then the ring is grey too.</summary>
        public Color? Own;
        public Color Accent => Theme.Visible(Own ?? Theme.Neutral);
        /// <summary>The icon without the empty margin some icons have, for places where its visible edge is lined up.</summary>
        public ImageSource VisibleIcon => _visibleIcon ??= IconColors.Trim(Icon as BitmapSource);
        ImageSource _visibleIcon;
        /// <summary>Snapshots and the self-test only: changes nothing outside this object.</summary>
        internal bool Sample;
        /// <summary>Master and system sounds are drawn in the text colour (white on dark) instead of an accent.</summary>
        public bool Mono => IsMaster || IsSystem || IsMic;
        internal static readonly string[] DiscordKeys = { "discord.exe", "discordptb.exe", "discordcanary.exe" };
        public bool IsDiscord => DiscordKeys.Contains(PinKey);
        public DateTime FirstSeen;
        public DateTime LastSound = DateTime.MinValue;
        internal readonly List<AudioSessionControl> Sessions = new List<AudioSessionControl>();
        /// <summary>The output device of each of the <see cref="Sessions"/>, in the same order.</summary>
        internal readonly List<string> SessionOutputs = new List<string>();
        internal readonly Dictionary<int, AudioStream> StreamsByPid = new Dictionary<int, AudioStream>();
        internal AudioService Owner;
        /// <summary>The app has an open window and has loaded the Windows audio libraries, so it can play sound
        /// even if it has not done so yet (no audio session). Updated by <see cref="AudioService.Refresh"/>.</summary>
        public bool CanPlay;
        // volume / mute chosen before the app opened its first audio session; applied as soon as it does
        internal float? PendingVolume;
        internal bool? PendingMute;

        internal bool TestUnreadable;   // the self-test: Windows does not answer when asked for the volume
        float _lastVolume;
        bool _lastMute, _had;   // _had: it has had a sound session
        /// <summary>The sound moves to another output: for a moment there may be no session, the volume and the mute stay as they were.</summary>
        bool Between => _had && MuteSince is DateTime at && DateTime.Now - at < AudioService.Move;
        /// <summary>Since when it has no sound session; null while it has one.</summary>
        internal DateTime? MuteSince;

        /// <summary>One step louder or quieter. Does nothing while the volume cannot be read: a step from a guess
        /// would jump.</summary>
        public void ChangeVolume(double by, bool unmute)
        {
            if (ReadVolume() is float now) SetVolume(now + by, unmute);
        }

        public void SetVolume(double v, bool unmute)
        {
            Volume = (float)v;
            if (unmute && Mute) Mute = false;
        }

        /// <summary>Processes of this app that have sound within the last <see cref="AudioService.Linger"/>.</summary>
        public List<AudioStream> ActiveStreams()
        {
            var now = DateTime.Now;
            return StreamsByPid.Values.Where(s => s.Sessions.Count > 0 && now - s.LastSound < AudioService.Linger)
                                      .OrderBy(s => s.Pid).ToList();
        }

        /// <summary>The volume now, or null when there is no device or Windows does not answer.</summary>
        float? ReadVolume()
        {
            try
            {
                float? v;
                if (Sample) v = TestUnreadable ? null : PendingVolume ?? 1f;
                else if (IsMaster) v = Owner.Device?.AudioEndpointVolume.MasterVolumeLevelScalar;
                else if (IsMic) v = Owner.Microphones.Volume;
                // no session yet: Windows starts a new app at full volume
                else if (Sessions.Count > 0) (v, _had) = (Sessions.Max(s => s.SimpleAudioVolume.Volume), true);
                else v = PendingVolume ?? (Between ? _lastVolume : 1f);
                if (v is float read) _lastVolume = read;
                return v;
            }
            catch (Exception ex) { Log.Error("Audio.Volume.get " + Key, ex); return null; }
        }

        /// <summary>0…1. The last known value while it cannot be read, so a failure does not look like silence.</summary>
        public float Volume
        {
            get => ReadVolume() ?? _lastVolume;
            set
            {
                float v = Math.Clamp(value, 0f, 1f);
                try
                {
                    if (Sample) { PendingVolume = v; return; }
                    if (IsMaster) { if (Owner.Device != null) Owner.Device.AudioEndpointVolume.MasterVolumeLevelScalar = v; return; }
                    if (IsMic) { Owner.Microphones.SetVolume(v); return; }
                    if (Sessions.Count == 0) { PendingVolume = v; return; }
                    foreach (var s in Sessions) s.SimpleAudioVolume.Volume = v;
                }
                catch (Exception ex) { Log.Error("Audio.Volume.set " + Key, ex); }
            }
        }

        public bool Mute
        {
            get
            {
                try
                {
                    if (TestMutes?.Count > 0) return TestMutes.Values.All(m => m);
                    if (Sample) return PendingMute ?? false;
                    if (IsMaster) return Owner.Device?.AudioEndpointVolume.Mute ?? false;
                    if (IsMic) return Owner.Microphones.Mute;
                    if (Sessions.Count == 0) return PendingMute ?? (Between && _lastMute);
                    return _lastMute = Sessions.All(s => s.SimpleAudioVolume.Mute);
                }
                catch (Exception ex) { Log.Error("Audio.Mute.get " + Key, ex); return false; }
            }
            set
            {
                try
                {
                    if (TestMutes?.Count > 0) { foreach (var o in TestMutes.Keys.ToList()) TestMutes[o] = value; return; }
                    if (Sample) { PendingMute = value; return; }
                    if (IsMaster) { if (Owner.Device != null) Owner.Device.AudioEndpointVolume.Mute = value; return; }
                    if (IsMic) { Owner.Microphones.Mute = value; return; }
                    if (Sessions.Count == 0) { PendingMute = value; return; }
                    foreach (var s in Sessions) s.SimpleAudioVolume.Mute = value;
                }
                catch (Exception ex) { Log.Error("Audio.Mute.set " + Key, ex); }
            }
        }

        /// <summary>At least one of its sessions is muted.</summary>
        internal bool AnyMute
        {
            get
            {
                try { return Sample || Sessions.Count == 0 ? Mute : Sessions.Any(s => s.SimpleAudioVolume.Mute); }
                catch (Exception ex) { Log.Error("Audio.AnyMute " + Key, ex); return true; }
            }
        }

        // ---- the mute on one output device: Windows keeps it for each program and device separately ----

        /// <summary>The self-test: the outputs a sample app has sound on, and its mute on each. Null: one output, the plain mute.</summary>
        internal Dictionary<string, bool> TestMutes;
        internal const string SampleOutput = "sample";

        /// <summary>The output devices the app has a session on; none while it has not opened its sound.</summary>
        internal List<string> Outputs() =>
            TestMutes != null ? TestMutes.Keys.ToList() : Sample ? new List<string> { SampleOutput } : SessionOutputs.Distinct().ToList();

        IEnumerable<bool> MutesOn(string output) => Sessions.Where((_, i) => SessionOutputs[i] == output).Select(s => s.SimpleAudioVolume.Mute);

        /// <summary>All its sound on this output is muted.</summary>
        internal bool MutedOn(string output)
        {
            try { return TestMutes != null ? TestMutes[output] : Sample ? Mute : MutesOn(output).All(m => m); }
            catch (Exception ex) { Log.Error("Audio.MutedOn " + Key, ex); return true; }   // left alone while Windows does not answer
        }

        /// <summary>At least one of its sessions on this output is muted.</summary>
        internal bool AnyMutedOn(string output)
        {
            try { return TestMutes != null ? TestMutes[output] : Sample ? Mute : MutesOn(output).Any(m => m); }
            catch (Exception ex) { Log.Error("Audio.AnyMutedOn " + Key, ex); return true; }
        }

        /// <returns>False if Windows refused.</returns>
        internal bool MuteOn(string output, bool mute)
        {
            try
            {
                if (TestMutes != null) TestMutes[output] = mute;
                else if (Sample) Mute = mute;
                else for (int i = 0; i < Sessions.Count; i++) if (SessionOutputs[i] == output) Sessions[i].SimpleAudioVolume.Mute = mute;
                return true;
            }
            catch (Exception ex) { Log.Error("Audio.MuteOn " + Key, ex); return false; }
        }

        /// <summary>The volume before the last change made in EdgeMixer: a double click on the slider goes back to it.</summary>
        public double? Before;

        /// <summary>A click on the speaker of a card: sound off, or on again. If the slider was pulled down to 0, its last volume comes back.</summary>
        public void ToggleSound()
        {
            bool none = Math.Round(Volume * 100) == 0;
            if (!Mute && !none) { Mute = true; return; }
            Mute = false;
            if (none && Before is double was) SetVolume(was, true);
        }
        DateTime _wheelAt;

        /// <summary>A turn of the wheel over the ring begins or goes on: a series of steps is one change.</summary>
        public void WheelBegins()
        {
            if (DateTime.Now - _wheelAt > MiniSlider.WheelSeries) Before = Volume;
            _wheelAt = DateTime.Now;
        }

        public float Peak
        {
            get
            {
                try
                {
                    if (Sample) return 0;
                    if (IsMaster) return Owner.Device?.AudioMeterInformation.MasterPeakValue ?? 0;
                    if (IsMic) return Owner.Microphones.Peak;
                    float p = 0;
                    foreach (var s in Sessions) p = Math.Max(p, s.AudioMeterInformation.MasterPeakValue);
                    return p;
                }
                catch (Exception ex) { Log.Error("Audio.Peak " + Key, ex); return 0; }
            }
        }
    }

    /// <summary>Wraps Windows Core Audio: default output device and its per-app sessions.</summary>
    public sealed class AudioService : IDisposable
    {
        readonly MMDeviceEnumerator _enumerator = new MMDeviceEnumerator();
        readonly Dictionary<string, AudioApp> _apps = new Dictionary<string, AudioApp>();
        string _deviceId;
        public MMDevice Device { get; private set; }
        public AudioApp Master { get; }
        /// <summary>The default microphone as a ring of its own; <see cref="HasMic"/> says whether there is one.</summary>
        public AudioApp Mic { get; }
        public MMDevice MicDevice { get; private set; }
        /// <summary>The microphone Windows gives to calls, often the same one.</summary>
        MMDevice _callMic;
        public bool HasMic => MicDevice != null || _sample;
        /// <summary>Output devices other than the default one: apps sent to them keep their rings and volumes.</summary>
        readonly List<MMDevice> _others = new List<MMDevice>();
        DateTime _othersAt = DateTime.MinValue;
        public string DeviceName { get; private set; } = "";

        /// <summary>How long an app stays in the panel after it went silent.</summary>
        public static readonly TimeSpan Linger = TimeSpan.FromSeconds(6);

        public AudioService()
        {
            Use(new AppSettings(), () => { });
            Master = new AudioApp
            {
                Key = "master", PinKey = "master", IsMaster = true, Name = Loc.S("Общая громкость", "Main volume"),
                Owner = this, FirstSeen = DateTime.MinValue
            };
            Mic = new AudioApp
            {
                Key = "mic", PinKey = "mic", IsMic = true, Name = Loc.S("Микрофон", "Microphone"), Owner = this, FirstSeen = DateTime.MinValue
            };
        }

        /// <summary>The default microphones, looked up again when Windows changes them.</summary>
        void RefreshMic()
        {
            MicDevice = Follow(MicDevice, Role.Console);
            _callMic = Follow(_callMic, Role.Communications);
        }

        /// <summary>The default microphone for the role: the same object while it stays the same, null if there is none.</summary>
        MMDevice Follow(MMDevice old, Role role)
        {
            try
            {
                var dev = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, role);
                if (old != null && dev.ID == old.ID) { dev.Dispose(); return old; }
                old?.Dispose();
                return dev;
            }
            catch
            {
                old?.Dispose();   // no microphone connected
                return null;
            }
        }

        /// <summary>The mute and the volume behind <see cref="Mic"/>.</summary>
        public Microphones Microphones { get; internal set; }
        DateTime _micsAt = DateTime.MinValue;

        /// <summary>Something was plugged in or pulled out: a new microphone must not wait for the next turn while the mute is on.</summary>
        public void MicsChanged() => _micsAt = DateTime.MinValue;

        /// <summary>Keeps what is muted in these settings.</summary>
        public void Use(AppSettings settings, Action save) => Microphones = new Microphones(settings, AllMics, DefaultMics) { Save = save };

        IEnumerable<IMicrophone> AllMics() => _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active).Select(d => new WindowsMicrophone(d, true));
        IEnumerable<IMicrophone> DefaultMics() => new[] { MicDevice, _callMic }.Where(d => d != null).Select(d => new WindowsMicrophone(d, false));

        public IEnumerable<AudioApp> AllApps => _apps.Values.OrderBy(a => a.FirstSeen);
        /// <summary>Discord comes first, the others in the order in which they appeared.</summary>
        public static IOrderedEnumerable<AudioApp> InOrder(IEnumerable<AudioApp> apps) => apps.OrderByDescending(a => a.IsDiscord).ThenBy(a => a.FirstSeen);
        bool _sample;
        public bool HasOutput => Device != null || _sample;

        /// <summary>Everything the mixer shows: the system, system sounds and every app that can play sound, also the
        /// ones hidden from the panel. "Скрывать неактивные" does not apply here.</summary>
        public List<AudioApp> MixerApps()
        {
            var list = new List<AudioApp>();
            if (HasOutput) list.Add(Master);
            list.AddRange(AllApps.Where(a => a.IsSystem));
            if (HasMic) list.Add(Mic);
            list.AddRange(InOrder(AllApps.Where(a => !a.IsSystem)));
            return list;
        }

        // ---- the app behind the player ----

        readonly Dictionary<string, string> _keyByAumid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        DateTime _aumidScanAt = DateTime.MinValue;

        public bool IsSounding(AudioApp a) => a != null && DateTime.Now - a.LastSound < TimeSpan.FromSeconds(1);

        /// <summary>The app that owns an AppUserModelID, as the ring of the same app. Tried in turn: the identity of
        /// its processes (Store apps), the ID set on its windows (browsers), the name of the program file (plain
        /// programs report "Name.exe" or "Name"). Null if none fits.</summary>
        public AudioApp AppBySource(string aumid)
        {
            if (string.IsNullOrEmpty(aumid)) return null;
            if (TestSource != null) return TestSource(aumid);
            if (_keyByAumid.TryGetValue(aumid, out var key) && _apps.TryGetValue(key, out var known)) return known;
            if (DateTime.Now - _aumidScanAt > TimeSpan.FromSeconds(2))
            {
                _aumidScanAt = DateTime.Now;
                foreach (var a in _apps.Values)
                    foreach (int pid in a.StreamsByPid.Keys.Append(a.Pid))
                        if (AppIdentity.OfProcess(pid) is string id) _keyByAumid[id] = a.Key;
                foreach (var (window, pid) in AppIdentity.Windows())
                    if (CachedPath(pid) is string path && AppIdentity.OfWindow(window) is string id) _keyByAumid.TryAdd(id, "exe:" + path.ToLowerInvariant());
                if (_keyByAumid.TryGetValue(aumid, out key) && _apps.TryGetValue(key, out known)) return known;
            }
            string exe = aumid.Split('\\')[^1];
            return _apps.Values.FirstOrDefault(a => a.Path != null && (string.Equals(a.PinKey, exe, StringComparison.OrdinalIgnoreCase)
                                                    || string.Equals(System.IO.Path.GetFileNameWithoutExtension(a.PinKey), exe, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>The app behind a track. If its ID says nothing, the only app that sounds while the track plays must be it.</summary>
        public AudioApp AppPlaying(Track t)
        {
            if (t == null) return null;
            var app = AppBySource(t.Source);
            if (app != null || !t.Playing) return app;
            var loud = _apps.Values.Where(a => !a.IsSystem && IsSounding(a)).Take(2).ToList();
            return loud.Count == 1 ? loud[0] : null;
        }

        /// <summary>Snapshots and the self-test: fixed apps instead of the real ones. Nothing outside is touched.</summary>
        public void LoadSample(params (string name, string path, double volume, bool mute)[] apps)
        {
            _sample = true;
            Microphones = new Microphones(new AppSettings(), () => Array.Empty<IMicrophone>(), () => Array.Empty<IMicrophone>());
            ClearSessions();
            _apps.Clear();
            Master.Sample = true;
            Master.Volume = 0.6f;
            Master.Mute = false;
            Mic.Sample = true;
            Mic.Volume = 0.8f;
            Mic.Mute = false;
            DeviceName = "Speakers (Logitech PRO X 2 LIGHTSPEED Gaming Headset)";
            var t0 = DateTime.Now;
            void Add(string key, AudioApp a) { a.Sample = true; a.CanPlay = true; a.FirstSeen = t0 = t0.AddMilliseconds(1); _apps[key] = a; }
            Add("system", CreateApp("system", 0, true, null));
            _apps["system"].Volume = 1;
            foreach (var (name, path, volume, mute) in apps)
            {
                string exe = System.IO.Path.GetFileName(path).ToLowerInvariant();
                var icon = LoadIcon(path);
                var a = new AudioApp { Key = "exe:" + exe, PinKey = exe, Name = name, Path = path, Owner = this, Icon = icon, Own = IconColors.Accent(icon as BitmapSource, exe) };
                Add(a.Key, a);
                a.Volume = (float)volume;
                a.Mute = mute;
            }
        }

        public void Refresh()
        {
            if (_sample) return;
            var now = DateTime.Now;
            RefreshMic();
            bool every = now - _micsAt > TimeSpan.FromSeconds(3);
            if (every) _micsAt = now;
            try { Microphones.Look(every); }
            catch (Exception ex) { Log.Error("Microphones.Look", ex); }
            try
            {
                var dev = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                if (dev.ID != _deviceId)
                {
                    LeaveOutput(now);
                    Device?.Dispose();
                    Device = dev;
                    _deviceId = dev.ID;
                    _othersAt = _scanAt = DateTime.MinValue;   // the sessions are looked for now, not at the next turn
                    DeviceName = NameOf(dev);
                    Master.Name = DeviceName;
                }
                else dev.Dispose();
            }
            catch (Exception ex)
            {
                // no default output right now (unplugged, audio service restarting): drop the old endpoint properly
                Log.Error("Audio.Refresh device", ex);
                if (Device != null) LeaveOutput(now);
                Device?.Dispose();
                Device = null; _deviceId = null;
                if (!Moving(now)) _apps.Clear();
                DeviceName = "";
                Master.Name = Loc.S("Нет устройства вывода", "No output device");
                return;
            }

            ClearSessions();
            if (now - _othersAt > TimeSpan.FromSeconds(3))
            {
                _othersAt = now;
                foreach (var d in _others) d.Dispose();
                _others.Clear();
                try
                {
                    foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                        if (d.ID != _deviceId) _others.Add(d); else d.Dispose();
                    if (_others.Any(d => !_names.ContainsKey(d.ID))) ReadNames();
                }
                catch (Exception ex) { Log.Error("Audio.Refresh other devices", ex); }
            }
            foreach (var device in _others.Prepend(Device).ToList())
            try
            {
                bool main = device == Device;
                string output = device.ID;
                var mgr = device.AudioSessionManager;
                mgr.RefreshSessions();
                var col = mgr.Sessions;
                int count = col.Count;
                for (int i = 0; i < count; i++)
                {
                    AudioSessionControl s;
                    try { s = col[i]; } catch (Exception ex) { Log.Error("Audio.Refresh session " + i, ex); continue; }
                    try
                    {
                        if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) { s.Dispose(); continue; }
                        bool system = s.IsSystemSoundsSession;
                        if (system && !main) { s.Dispose(); continue; }   // system sounds play on the default device
                        int pid = (int)s.GetProcessID;
                        if (!system && pid == 0) { s.Dispose(); continue; }
                        // every process of one program goes under one ring: grouped by the executable
                        string path = system ? null : CachedPath(pid);
                        string key = system ? "system" : path != null ? "exe:" + path.ToLowerInvariant() : "pid:" + pid;
                        if (!_apps.TryGetValue(key, out var app))
                        {
                            app = CreateApp(key, pid, system, s);
                            _apps[key] = app;
                        }
                        app.Sessions.Add(s);
                        app.SessionOutputs.Add(output);
                        if (!app.StreamsByPid.TryGetValue(pid, out var stream))
                        {
                            stream = new AudioStream { Pid = pid };
                            app.StreamsByPid[pid] = stream;
                        }
                        stream.Sessions.Add(s);
                        if (s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive)
                        {
                            if (s.AudioMeterInformation.MasterPeakValue > 0.0005f) app.LastSound = stream.LastSound = now;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Audio.Refresh read session", ex);
                        try { s.Dispose(); } catch { /* the session is already broken; nothing more to release */ }
                    }
                }
            }
            catch (Exception ex) { Log.Error("Audio.Refresh sessions", ex); _othersAt = DateTime.MinValue; }

            ScanAudioCapable(now);
            DropGone(now);
            foreach (var a in _apps.Values)
            {
                ApplyPending(a);
                foreach (var gone in a.StreamsByPid.Where(kv => kv.Value.Sessions.Count == 0).Select(kv => kv.Key).ToList())
                    a.StreamsByPid.Remove(gone);
                NameStreams(a);
            }
        }

        /// <summary>Window title of each process; processes without a window get the session name or "Окно N".</summary>
        static void NameStreams(AudioApp a)
        {
            if (a.StreamsByPid.Count < 2) return;
            int n = 0;
            foreach (var st in a.StreamsByPid.Values.OrderBy(x => x.Pid))
            {
                n++;
                string title = null;
                try
                {
                    using var p = Process.GetProcessById(st.Pid);
                    title = p.MainWindowTitle;
                }
                catch (Exception ex) { Log.Error("Audio.NameStreams " + st.Pid, ex); }
                if (string.IsNullOrWhiteSpace(title))
                {
                    try
                    {
                        string dn = st.Sessions.Count > 0 ? st.Sessions[0].DisplayName : null;
                        if (!string.IsNullOrWhiteSpace(dn) && !dn.StartsWith("@")) title = dn;
                    }
                    catch (Exception ex) { Log.Error("Audio.NameStreams session " + st.Pid, ex); }
                }
                st.Title = string.IsNullOrWhiteSpace(title) ? Loc.S("Окно ", "Window ") + n : title.Trim();
            }
        }

        // ---- apps that can play sound but have not opened an audio session yet ----

        static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        readonly Dictionary<int, (bool Can, DateTime At)> _capableByPid = new Dictionary<int, (bool, DateTime)>();
        Task<Dictionary<int, bool>> _moduleScan;   // reading the modules of one process takes 6–40 ms: never on the UI thread
        DateTime _scanAt = DateTime.MinValue;

        /// <summary>
        /// Every 2 s: each process with a visible top-level window that has loaded MMDevAPI.dll or AudioSes.dll (the
        /// Windows audio stack) counts as able to play sound and gets a ring even before its first sound, e.g. an
        /// idle Telegram. Programs from the Windows folder (Explorer, hosts, services) and EdgeMixer itself are skipped.
        /// Apps already known from their sessions are marked too, so <see cref="AudioApp.CanPlay"/> also means
        /// "has a window" for them. The modules are read in the background, so a new app appears at the next refresh.
        /// </summary>
        void ScanAudioCapable(DateTime now)
        {
            if (_moduleScan?.IsCompleted == true)
            {
                foreach (var (pid, can) in _moduleScan.Result) _capableByPid[pid] = (can, now);
                _moduleScan = null;
                _scanAt = DateTime.MinValue;
            }
            if (now - _scanAt < TimeSpan.FromSeconds(2)) return;
            _scanAt = now;
            var windowed = WindowedPids();
            int self = Environment.ProcessId;
            var capableKeys = new HashSet<string>();
            var ask = new List<int>();
            foreach (int pid in windowed)
            {
                if (pid == self) continue;
                string path = CachedPath(pid);
                if (path == null || path.StartsWith(WindowsDir, StringComparison.OrdinalIgnoreCase)) continue;
                string key = "exe:" + path.ToLowerInvariant();
                bool known = _apps.ContainsKey(key);
                if (!known)
                {
                    bool asked = _capableByPid.TryGetValue(pid, out var c);
                    if (!asked || (!c.Can && now - c.At >= TimeSpan.FromSeconds(10))) ask.Add(pid);   // a "no" is checked again
                    if (!c.Can) continue;
                }
                capableKeys.Add(key);
                if (!known)
                {
                    var app = CreateApp(key, pid, false, null);
                    _apps[key] = app;
                }
            }
            foreach (var a in _apps.Values) a.CanPlay = capableKeys.Contains(a.Key);
            foreach (var gone in _capableByPid.Keys.Where(p => !windowed.Contains(p)).ToList()) _capableByPid.Remove(gone);
            if (ask.Count > 0 && _moduleScan == null) _moduleScan = Task.Run(() => ask.ToDictionary(pid => pid, LoadsAudio));
        }

        /// <summary>True once the process has the Windows audio stack loaded.</summary>
        static bool LoadsAudio(int pid)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                foreach (ProcessModule m in p.Modules)
                {
                    string n = m.ModuleName;
                    if (n.Equals("MMDevAPI.dll", StringComparison.OrdinalIgnoreCase) || n.Equals("AudioSes.dll", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception) { /* elevated or exiting process: its modules cannot be read, treat it as silent */ }
            return false;
        }

        static void ApplyPending(AudioApp a)
        {
            if (a.Sessions.Count == 0 || (a.PendingVolume == null && a.PendingMute == null)) return;
            var v = a.PendingVolume; var m = a.PendingMute;
            a.PendingVolume = null; a.PendingMute = null;
            if (v != null) a.Volume = v.Value;
            if (m != null) a.Mute = m.Value;
        }

        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        /// <summary>Processes that own a visible, titled, unowned top-level window (what the taskbar shows).</summary>
        static HashSet<int> WindowedPids()
        {
            var set = new HashSet<int>();
            EnumWindows((h, _) =>
            {
                if (IsWindowVisible(h) && GetWindow(h, 4 /* GW_OWNER */) == IntPtr.Zero && GetWindowTextLength(h) > 0)
                {
                    GetWindowThreadProcessId(h, out uint pid);
                    set.Add((int)pid);
                }
                return true;
            }, IntPtr.Zero);
            return set;
        }

        readonly Dictionary<int, (long Started, string Path)> _pathByPid = new Dictionary<int, (long, string)>();

        /// <summary>The program file as it was when first asked (an update may rename it later). Windows gives the number of
        /// an ended process to a new one, so the start time is compared too. Null if the process cannot be read.</summary>
        string CachedPath(int pid)
        {
            bool known = _pathByPid.TryGetValue(pid, out var c);
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            // ended: its sessions may stay for a moment and still belong to it
            if (h == IntPtr.Zero) return known && Marshal.GetLastWin32Error() == 87 /* ERROR_INVALID_PARAMETER */ ? c.Path : null;
            try
            {
                if (!GetProcessTimes(h, out long started, out _, out _, out _)) return null;
                if (known && c.Started == started) return c.Path;
                string path = PathOf(h);
                if (path == null) return null;   // asked again next time
                if (_pathByPid.Count > 512) _pathByPid.Clear();
                _pathByPid[pid] = (started, path);
                return path;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>The self-test: what is found for a process whose number belonged to another program before.</summary>
        internal string TestReusedPid(int pid, string oldPath)
        {
            _pathByPid[pid] = (1, oldPath);
            return CachedPath(pid);
        }

        /// <summary>Marks apps that are audible right now (called often, cheap).</summary>
        public void SampleSound()
        {
            var now = DateTime.Now;
            foreach (var a in _apps.Values)
            {
                if (a.Peak <= 0.0005f) continue;
                a.LastSound = now;
                if (a.StreamsByPid.Count > 1)
                    foreach (var st in a.StreamsByPid.Values)
                        if (st.Peak > 0.0005f) st.LastSound = now;
            }
        }

        /// <summary>
        /// Apps for the panel. Always: pinned apps and apps that are playing sound now (or stopped less than
        /// <see cref="Linger"/> ago). With "Скрывать неактивные" off, also every open app that can play sound
        /// (<see cref="AudioApp.CanPlay"/>) even if it is silent; with it on, silent apps are hidden.
        /// <paramref name="all"/> (snapshot mode) lists every known app.
        /// </summary>
        public List<AudioApp> VisibleApps(AppSettings settings, bool all = false)
        {
            return InOrder(_apps.Values.Where(a => all || Shows(a, settings))).ToList();
        }

        /// <summary>The same rule for one ring. System sounds and the microphone are there unless they are hidden, also
        /// while they are silent.</summary>
        public bool Shows(AudioApp a, AppSettings settings) =>
            !settings.IsHidden(a.PinKey)   // hidden by the user ("Скрыть из панели"): never shown
            && (a.IsSystem || a.IsMic
                || (!settings.HideInactive && a.CanPlay)
                || DateTime.Now - a.LastSound < Linger
                || settings.Pinned.Contains(a.PinKey));

        AudioApp CreateApp(string key, int pid, bool system, AudioSessionControl s)
        {
            var app = new AudioApp { Key = key, Pid = pid, IsSystem = system, Owner = this, FirstSeen = DateTime.Now };
            if (system)
            {
                app.Name = Loc.S("Системные звуки", "System sounds");
                app.PinKey = "system";
                return app;
            }

            string path = CachedPath(pid);
            string name = null;
            if (path != null)
            {
                try
                {
                    var info = FileVersionInfo.GetVersionInfo(path);
                    name = string.IsNullOrWhiteSpace(info.FileDescription) ? info.ProductName : info.FileDescription;
                }
                catch { }
            }
            try
            {
                string dn = s?.DisplayName;   // no session yet for an app that has not played
                if (!string.IsNullOrWhiteSpace(dn) && !dn.StartsWith("@")) name = dn;
            }
            catch { }
            if (string.IsNullOrWhiteSpace(name))
            {
                try
                {
                    if (path != null) name = Path.GetFileNameWithoutExtension(path);
                    else { using var p = Process.GetProcessById(pid); name = p.ProcessName; }
                }
                catch { name = Loc.S("Приложение ", "App ") + pid; }
                if (name.Length > 0) name = char.ToUpper(name[0]) + name.Substring(1);
            }
            app.Name = name.Trim();
            app.PinKey = path != null ? Path.GetFileName(path).ToLowerInvariant() : app.Name.ToLowerInvariant();

            app.Path = path;
            if (path != null) app.Icon = LoadIcon(path);
            app.Own = IconColors.Accent(app.Icon as BitmapSource, app.PinKey);
            return app;
        }

        public static ImageSource LoadIcon(string path)
        {
            try
            {
                using var icon = System.Drawing.Icon.ExtractIcon(path, 0, 64) ?? System.Drawing.Icon.ExtractAssociatedIcon(path);
                if (icon == null) return null;
                var src = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch { return null; }
        }

        static string SafeName(MMDevice d)
        {
            try { return d.FriendlyName; }
            catch { return d.DataFlow == DataFlow.Capture ? Loc.S("Микрофон", "Microphone") : Loc.S("Динамики", "Speakers"); }
        }

        /// <summary>Device id → its name. Windows takes about 45 ms to tell one name, so they are read ahead in the
        /// background, and again each time the list is shown, in case a device was renamed.</summary>
        readonly ConcurrentDictionary<string, string> _names = new ConcurrentDictionary<string, string>();
        Task _naming = Task.CompletedTask;

        string NameOf(MMDevice d) => _names.GetOrAdd(d.ID, _ => SafeName(d));

        void ReadNames()
        {
            if (!_naming.IsCompleted) return;
            _naming = Task.Run(() =>
            {
                try
                {
                    using var all = new MMDeviceEnumerator();
                    foreach (var d in all.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active)) { _names[d.ID] = SafeName(d); d.Dispose(); }
                }
                catch (Exception ex) { Log.Error("Audio.ReadNames", ex); }
            });
        }

        // ---- output devices and microphones ----

        public sealed class OutputDevice
        {
            public string Id;
            public string Name;
            public bool IsDefault;
        }

        public List<OutputDevice> TestOutputs, TestInputs;   // snapshots and the self-test: fixed devices instead of this PC's
        internal bool TestSwitchFails;                  // Windows refuses to change a device
        internal Func<string, bool> TestSwitch;         // stands for Windows changing the default device, in the background
        internal bool TestListFails;                    // Windows does not list the devices
        public Dictionary<string, string> TestRoutes;   // the same for the device chosen per app

        /// <summary>The output chosen for this app in Windows, or null when it follows the default.</summary>
        public string RouteOf(AudioApp a)
        {
            if (TestRoutes != null) return TestRoutes.TryGetValue(a.Key, out var t) ? t : null;
            foreach (int pid in a.StreamsByPid.Keys.Append(a.Pid))
                if (AudioRouting.Get(pid) is string id) return id;
            return null;
        }

        /// <summary>Sends every process of the app to the device; null back to the Windows default.</summary>
        public bool Route(AudioApp a, string deviceId)
        {
            if (TestSwitchFails) return false;
            if (TestRoutes != null) { if (deviceId == null) TestRoutes.Remove(a.Key); else TestRoutes[a.Key] = deviceId; return true; }
            var pids = a.StreamsByPid.Keys.Append(a.Pid).Where(p => p > 0).Distinct().ToList();
            if (a.Path != null)
                foreach (var p in Process.GetProcessesByName(System.IO.Path.GetFileNameWithoutExtension(a.Path)))
                {
                    if (!pids.Contains(p.Id)) pids.Add(p.Id);
                    p.Dispose();
                }
            bool ok = AudioRouting.Set(pids, deviceId);
            _othersAt = DateTime.MinValue;   // its sessions move to the other device: look there now
            return ok;
        }

        public bool CanRoute => TestRoutes != null || AudioRouting.Available;

        /// <summary>The output device after the default one, null if there is no other. False if Windows did not list the devices.</summary>
        public bool NextOutput(out OutputDevice next)
        {
            next = null;
            if (!ListOutputs(out var list)) return false;
            if (list.Count > 1) next = list[(list.FindIndex(d => d.IsDefault) + 1) % list.Count];
            return true;
        }

        /// <summary>The outputs that could be listed.</summary>
        public List<OutputDevice> OutputDevices()
        {
            ListOutputs(out var list);
            return list;
        }

        /// <summary>The microphones; the marked one is the one the ring shows, see <see cref="Microphones"/>.</summary>
        public List<OutputDevice> InputDevices()
        {
            List(DataFlow.Capture, out var list);
            return list;
        }

        /// <summary>The name of the microphone the ring shows, null if there is none.</summary>
        public string MicName
        {
            get
            {
                if (_sample) return TestInputs?.FirstOrDefault(d => d.IsDefault)?.Name;
                string id = Microphones.Shown;
                if (id == null) return null;
                if (_names.TryGetValue(id, out var name)) return name;
                ReadNames();
                return id == MicDevice?.ID ? NameOf(MicDevice) : null;
            }
        }

        /// <summary>False if Windows failed on the way: the list is not whole then.</summary>
        bool ListOutputs(out List<OutputDevice> list) => List(DataFlow.Render, out list);

        bool List(DataFlow flow, out List<OutputDevice> list)
        {
            bool mics = flow == DataFlow.Capture;
            var test = mics ? TestInputs : TestOutputs;
            list = test ?? new List<OutputDevice>();
            if (TestListFails) return false;
            if (test != null || mics && _sample) return true;
            string chosen = _switchingTo[(int)flow] ?? (mics ? Microphones.Shown : _deviceId);
            try
            {
                foreach (var d in _enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
                {
                    list.Add(new OutputDevice { Id = d.ID, Name = NameOf(d), IsDefault = d.ID == chosen });
                    d.Dispose();
                }
                ReadNames();
            }
            catch (Exception ex) { Log.Error("Audio.Devices " + flow, ex); return false; }
            return true;
        }

        // by DataFlow: the outputs and the microphones each have a queue of their own
        readonly string[] _switchingTo = new string[2];   // the device being made the default just now
        readonly Task<bool>[] _switch = { Task.FromResult(true), Task.FromResult(true) };

        /// <summary>Makes the device the Windows default output (all roles), like the sound flyout does. Windows takes
        /// 150 ms or more, so it is asked in the background; switches asked for quickly run one after another.</summary>
        public Task<bool> SetDefaultOutput(string id) => SetDefault(id, DataFlow.Render, TestOutputs, () => { });

        /// <summary>The same for the microphone: calls get it too. It is the one the ring shows from now on.</summary>
        public Task<bool> SetDefaultInput(string id)
        {
            Microphones.Silence(id);   // before Windows switches: during the mute no sound may slip through
            return SetDefault(id, DataFlow.Capture, TestInputs, () => { RefreshMic(); Microphones.ShowDefault(); });
        }

        async Task<bool> SetDefault(string id, DataFlow flow, List<OutputDevice> test, Action done)
        {
            if (TestSwitchFails) return false;
            if (TestSwitch == null && (test != null || _sample)) { foreach (var d in test ?? new List<OutputDevice>()) d.IsDefault = d.Id == id; return true; }
            int f = (int)flow;
            _switchingTo[f] = id;
            var mine = _switch[f] = _switch[f].ContinueWith(_ => TestSwitch?.Invoke(id) ?? Switch(id, flow), TaskScheduler.Default);
            bool ok = await mine;
            if (_switch[f] == mine) _switchingTo[f] = null;
            if (ok) done();
            Refresh();   // show whatever Windows actually has as the default now, success or not
            return ok;
        }

        static bool Switch(string id, DataFlow flow)
        {
            IPolicyConfig policy = null;
            try
            {
                policy = (IPolicyConfig)new CPolicyConfigClient();
                using var all = new MMDeviceEnumerator();
                SwitchRoles(id, role => DefaultOf(all, flow, role), policy.SetDefaultEndpoint);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Audio.SetDefault " + flow, ex);
                return false;
            }
            finally
            {
                if (policy != null) Marshal.ReleaseComObject(policy);
            }
        }

        /// <summary>The default output for a role now, or null when there is none.</summary>
        static string DefaultOf(MMDeviceEnumerator all, DataFlow flow, int role)
        {
            try { using var d = all.GetDefaultAudioEndpoint(flow, (Role)role); return d.ID; }
            catch (Exception ex) { Log.Error("Audio.DefaultOf " + role, ex); return null; }
        }

        /// <summary>Gives every role to the device. If Windows refuses one, those already given go back and it throws.</summary>
        internal static void SwitchRoles(string id, Func<int, string> current, Func<string, int, int> set)
        {
            var before = new string[3];
            for (int role = 0; role < 3; role++) before[role] = current(role);
            for (int role = 0; role < 3; role++)
            {
                int hr = set(id, role);
                if (hr >= 0) continue;
                for (int back = 0; back < role; back++) if (before[back] != null) set(before[back], back);
                Marshal.ThrowExceptionForHR(hr);
            }
        }

        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
        class CPolicyConfigClient { }

        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr format);
            [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, IntPtr format);
            [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
            [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int isDefault, IntPtr defPeriod, IntPtr minPeriod);
            [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr period);
            [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
            [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
            [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
        }

        DateTime _movedAt = DateTime.MinValue;
        internal static readonly TimeSpan Move = TimeSpan.FromSeconds(3);
        bool Moving(DateTime now) => now - _movedAt < Move;

        /// <summary>The default output is another one or gone. The apps stay the same objects: their rings, the open card and the player hang on them.</summary>
        void LeaveOutput(DateTime now)
        {
            ClearSessions();
            _movedAt = now;
            foreach (var a in _apps.Values) a.MuteSince ??= now;
        }

        /// <summary>Apps without sound and without a window go: at once when they were closed, else after a moment, because the sound may be on its way
        /// to another output, that of Windows or the one chosen for the app.</summary>
        void DropGone(DateTime now)
        {
            foreach (var (key, a) in _apps.ToList())
            {
                if (a.Sessions.Count > 0) { a.MuteSince = null; continue; }
                a.MuteSince ??= now;
                if (!a.CanPlay && !Moving(now) && (now - a.MuteSince >= Move || !Runs(a))) _apps.Remove(key);
            }
        }

        internal HashSet<string> TestRuns;   // the self-test: sample apps without sound whose program has not ended

        bool Runs(AudioApp a)
        {
            if (a.Sample) return TestRuns?.Contains(a.Key) == true;
            foreach (int pid in a.StreamsByPid.Keys.Append(a.Pid))
            {
                IntPtr h = pid > 0 ? OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid) : IntPtr.Zero;
                if (h == IntPtr.Zero) continue;
                CloseHandle(h);
                return true;
            }
            return false;
        }

        internal Func<string, AudioApp> TestSource;   // the self-test: whose track it is

        internal void TestApps(params AudioApp[] apps) { _apps.Clear(); foreach (var a in apps) _apps[a.Key] = a; }

        /// <summary>The self-test: one look at the sound with these apps found by Windows, after a change of the output or without one.</summary>
        internal void TestLook(DateTime now, bool moved, params AudioApp[] found)
        {
            if (moved) LeaveOutput(now);
            foreach (var f in found)
                if (!_apps.ContainsKey(f.Key))
                    _apps[f.Key] = new AudioApp { Key = f.Key, PinKey = f.PinKey, Name = f.Name, Path = f.Path, Icon = f.Icon, Own = f.Own, IsSystem = f.IsSystem, Owner = this, Sample = true, FirstSeen = f.FirstSeen, Volume = f.Volume, Mute = f.Mute };
            foreach (var a in _apps.Values) if (a.CanPlay = found.Any(f => f.Key == a.Key)) a.MuteSince = null;
            DropGone(now);
        }

        void ClearSessions()
        {
            foreach (var a in _apps.Values)
            {
                foreach (var s in a.Sessions) { try { s.Dispose(); } catch { } }
                a.Sessions.Clear();
                a.SessionOutputs.Clear();
                foreach (var st in a.StreamsByPid.Values) st.Sessions.Clear();
            }
        }

        public void Dispose()
        {
            ClearSessions();
            Device?.Dispose();
            Microphones.Close();
            MicDevice?.Dispose();
            _callMic?.Dispose();
            foreach (var d in _others) d.Dispose();
            _enumerator.Dispose();
        }

        // ---- process path without needing elevated rights ----
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        public static string ProcessPath(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return null;
            try { return PathOf(h); }
            finally { CloseHandle(h); }
        }

        static string PathOf(IntPtr process)
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return QueryFullProcessImageName(process, 0, sb, ref size) ? sb.ToString() : null;
        }
    }

    /// <summary>AppUserModelIDs: the names Windows itself uses to tell apps apart.</summary>
    static class AppIdentity
    {
        /// <summary>Identity of a packaged (Store) process: "family!app". Null for plain programs.</summary>
        public static string OfProcess(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h == IntPtr.Zero) return null;
            try
            {
                int len = 260;
                var sb = new StringBuilder(len);
                return GetApplicationUserModelId(h, ref len, sb) == 0 ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>The ID a program has set on its window, or null.</summary>
        public static string OfWindow(IntPtr window)
        {
            IPropertyStore store = null;
            var v = new PROPVARIANT();
            try
            {
                var iid = typeof(IPropertyStore).GUID;
                if (SHGetPropertyStoreForWindow(window, ref iid, out store) != 0) return null;
                var key = new PROPERTYKEY { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };   // System.AppUserModel.ID
                return store.GetValue(ref key, out v) == 0 && v.vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(v.p) : null;
            }
            finally
            {
                PropVariantClear(ref v);
                if (store != null) Marshal.ReleaseComObject(store);
            }
        }

        /// <summary>Visible titled top-level windows with their processes.</summary>
        public static List<(IntPtr window, int pid)> Windows()
        {
            var list = new List<(IntPtr, int)>();
            EnumWindows((h, _) =>
            {
                if (IsWindowVisible(h) && GetWindowTextLength(h) > 0) { GetWindowThreadProcessId(h, out uint pid); list.Add((h, (int)pid)); }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct PROPVARIANT { public ushort vt, r1, r2, r3; public IntPtr p, p2; }

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);
            [PreserveSig] int Commit();
        }

        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, out IPropertyStore store);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
    }

    /// <summary>Picks a vivid ring color from the app icon, like the colored rings in the reference.</summary>
    public static class IconColors
    {
        /// <summary>Brand colours that the icon average gets wrong (multi-colour logos): exe name → colour.</summary>
        static readonly Dictionary<string, Color> Brand = new Dictionary<string, Color>
        {
            ["chrome.exe"] = Color.FromRgb(0x1A, 0x73, 0xE8),   // the blue centre circle of the Chrome logo
            ["spotify.exe"] = Color.FromRgb(0x1D, 0xB9, 0x54),
        };

        /// <summary>Null: the icon is black, white or grey (or missing), so the ring is grey too.</summary>
        public static Color? Accent(BitmapSource src, string exe)
        {
            if (exe != null && Brand.TryGetValue(exe, out var brand)) return brand;
            if (src == null) return null;
            try
            {
                const int w = 32, h = 32;   // one size for every icon, so the threshold below means the same for all
                var small = new TransformedBitmap(src, new ScaleTransform((double)w / src.PixelWidth, (double)h / src.PixelHeight));
                var b = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
                var px = new byte[w * h * 4];
                b.CopyPixels(px, w * 4, 0);
                var weight = new double[24];
                var hueSum = new double[24];
                double total = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    double a = px[i + 3] / 255.0;
                    if (a < 0.5) continue;
                    ToHsv(px[i + 2], px[i + 1], px[i], out double hue, out double s, out double v);
                    if (s < 0.25 || v < 0.25) continue;
                    double wgt = a * s * s * v;
                    int bucket = (int)(hue / 15) % 24;
                    weight[bucket] += wgt;
                    hueSum[bucket] += hue * wgt;
                    total += wgt;
                }
                if (total <= w * h * 0.01) return null;
                int best = 0;
                double bestScore = -1;
                for (int i = 0; i < 24; i++)
                {
                    double sc = weight[i] + 0.5 * (weight[(i + 23) % 24] + weight[(i + 1) % 24]);
                    if (sc > bestScore) { bestScore = sc; best = i; }
                }
                double hh = weight[best] > 0 ? hueSum[best] / weight[best] : best * 15 + 7.5;
                // yellows/greens look better slightly less saturated
                double sat = (hh > 45 && hh < 170) ? 0.62 : 0.66;
                return FromHsv(hh, sat, 1.0);
            }
            catch (Exception ex) { Log.Error("IconColors.Accent " + exe, ex); return null; }
        }

        /// <summary>Cuts the transparent margin around an icon (kept square and centred). Small margins stay.</summary>
        public static ImageSource Trim(BitmapSource src)
        {
            if (src == null) return null;
            try
            {
                var b = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                int w = b.PixelWidth, h = b.PixelHeight, m = Math.Min(w, h);
                var px = new byte[w * h * 4];
                b.CopyPixels(px, w * 4, 0);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if (px[(y * w + x) * 4 + 3] > 40) m = Math.Min(m, Math.Min(Math.Min(x, y), Math.Min(w - 1 - x, h - 1 - y)));
                if (m < 2 || m * 2 >= Math.Min(w, h)) return src;
                var cut = new CroppedBitmap(src, new Int32Rect(m, m, w - 2 * m, h - 2 * m));
                cut.Freeze();
                return cut;
            }
            catch (Exception ex) { Log.Error("IconColors.Trim", ex); return src; }
        }

        static void ToHsv(byte r8, byte g8, byte b8, out double h, out double s, out double v)
        {
            double r = r8 / 255.0, g = g8 / 255.0, b = b8 / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double d = max - min;
            v = max;
            s = max == 0 ? 0 : d / max;
            if (d == 0) h = 0;
            else if (max == r) h = 60 * (((g - b) / d) % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
            if (h < 0) h += 360;
        }

        public static Color FromHsv(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c;
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; }
            else if (h < 300) { r = x; b = c; }
            else { r = c; b = x; }
            return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
        }
    }
}
