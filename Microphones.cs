using System;
using System.Collections.Generic;
using System.Linq;
using NAudio.CoreAudioApi;

namespace EdgeMixer
{
    /// <summary>A recording device: the part of it that is changed here.</summary>
    public interface IMicrophone : IDisposable
    {
        string Id { get; }
        /// <summary>Slow, only for the log.</summary>
        string Name { get; }
        bool Mute { get; set; }
        float Volume { get; set; }
        float Peak { get; }
        /// <summary>A program records from it now. Only asks Windows: nothing is recorded, so its microphone sign stays off.</summary>
        bool Used { get; }
    }

    sealed class WindowsMicrophone : IMicrophone
    {
        readonly MMDevice _device;
        readonly bool _own;
        /// <param name="own">Nobody else uses the device object: it goes together with this one.</param>
        public WindowsMicrophone(MMDevice device, bool own) => (_device, _own) = (device, own);
        public string Id => _device.ID;
        public string Name => _device.FriendlyName;
        public bool Mute { get => _device.AudioEndpointVolume.Mute; set => _device.AudioEndpointVolume.Mute = value; }
        public float Volume { get => _device.AudioEndpointVolume.MasterVolumeLevelScalar; set => _device.AudioEndpointVolume.MasterVolumeLevelScalar = value; }
        public float Peak => _device.AudioMeterInformation.MasterPeakValue;
        public bool Used
        {
            get
            {
                var manager = _device.AudioSessionManager;
                manager.RefreshSessions();
                var sessions = manager.Sessions;
                bool used = false;
                for (int i = 0; i < sessions.Count; i++)
                    using (var s = sessions[i])
                        used |= s.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive && !s.IsSystemSoundsSession && s.GetProcessID != Environment.ProcessId;
                return used;
            }
        }
        public void Dispose() { if (_own) _device.Dispose(); }
    }

    /// <summary>
    /// "Микрофон" of the panel. Off means every connected recording device is muted, because nobody knows which one a call
    /// listens to: Discord has a choice of its own, SteelSeries Sonar and Voicemeeter add microphones. What was muted here is
    /// written down in the settings (Windows keeps the mute too), so only that and the default microphones are switched on
    /// again, also after a restart. One the user had muted before stays muted. The volume belongs to the default microphone, the
    /// one Windows gives to calls and those a program records from; the slider shows the one in use, if it is the only one.
    /// It is chosen when the panel opens and kept until it closes, so the slider does not jump. A device that fails does not hold up the others; what it refused is logged once a run.
    /// Everything runs on the UI thread.
    /// </summary>
    public sealed class Microphones
    {
        readonly AppSettings _settings;
        readonly Func<IEnumerable<IMicrophone>> _all;
        readonly Func<IEnumerable<IMicrophone>> _defaults;
        /// <summary>Muted already when it was met during this mute: not by this program.</summary>
        readonly HashSet<string> _met = new HashSet<string>();
        readonly HashSet<string> _refused = new HashSet<string>();
        readonly HashSet<string> _told = new HashSet<string>();
        readonly Dictionary<string, (float Volume, DateTime At)> _asked = new Dictionary<string, (float, DateTime)>();
        static readonly TimeSpan Turn = TimeSpan.FromSeconds(4);
        const float Near = 0.05f;   // some drivers have coarse steps
        const string Left = "-";    // before an ID in the list: the user switched it on during the mute, it is left alone

        /// <summary>The settings have changed.</summary>
        public Action Save = () => { };
        internal Action<string> Tell = Log.Note;
        internal Func<DateTime> Now = () => DateTime.Now;

        /// <param name="all">Every connected recording device, as new objects.</param>
        /// <param name="defaults">The default microphone, then the one for calls; the same one may come twice, none may be missing.</param>
        public Microphones(AppSettings settings, Func<IEnumerable<IMicrophone>> all, Func<IEnumerable<IMicrophone>> defaults) =>
            (_settings, _all, _defaults) = (settings, all, defaults);

        List<string> Owed => _settings.MicMuted;
        static List<IMicrophone> Once(IEnumerable<IMicrophone> list) => list.GroupBy(m => m.Id).Select(g => g.First()).ToList();
        List<IMicrophone> Defaults() => Once(_defaults());
        /// <summary>The ones that matter to the user now: the default ones, those in use and the one shown.</summary>
        List<IMicrophone> Heard() => Once(_defaults().Concat(_used).Concat(_shown != null ? new[] { _shown } : Array.Empty<IMicrophone>()));

        readonly List<IMicrophone> _used = new List<IMicrophone>();
        IMicrophone _shown;
        bool _open;
        DateTime _scannedAt = DateTime.MinValue;

        /// <summary>The panel opens: which microphone is in use is looked up now and every few seconds until <see cref="Close"/>.</summary>
        public void Open()
        {
            _open = true;
            Scan();
            if (_shown == null && _used.Count == 1) { _shown = _used[0]; _used.Clear(); }
        }

        public void Close()
        {
            _open = false;
            Drop(_shown);
            _shown = null;
            DropUsed();
        }

        /// <summary>The ID of the microphone the ring stands for, null without one.</summary>
        public string Shown => _shown?.Id ?? _defaults().FirstOrDefault()?.Id;

        /// <summary>The user has chosen the default microphone here: the ring shows it, also while a program records from another one.</summary>
        public void ShowDefault()
        {
            Drop(_shown);
            _shown = null;
            Scan();
        }

        /// <summary>A microphone about to become the default one: during the mute it is muted, even if the user had switched it on in Windows.</summary>
        public void Silence(string id)
        {
            if (!_settings.MicOff) return;
            Owed.Remove(Left + id);
            _refused.Remove(id);
            Each(m => { if (m.Id == id && Muted(m) == false) { _met.Remove(id); Owed.Remove(id); Silence(m); } });
            Save();
        }

        /// <summary>Finds the microphones that programs record from.</summary>
        public void Scan()
        {
            _scannedAt = Now();
            DropUsed();
            try
            {
                foreach (var m in _all())
                {
                    bool used = false;
                    try { used = m.Used && m.Id != _shown?.Id; }
                    catch (Exception ex) { Once(m, "used", $"its programs cannot be read: {ex.GetType().Name}: {ex.Message}"); }
                    if (used) _used.Add(m); else Drop(m);
                }
            }
            catch (Exception ex) { Log.Error("Microphones.Scan", ex); }
        }

        void DropUsed() { foreach (var m in _used) Drop(m); _used.Clear(); }
        static void Drop(IMicrophone m) { try { m?.Dispose(); } catch (Exception ex) { Log.Error("Microphones.Dispose", ex); } }

        /// <summary>Reads the microphone that is shown; the default one if it has been pulled out.</summary>
        float? Read(Func<IMicrophone, float> what)
        {
            if (_shown != null)
                try { return what(_shown); }
                catch (Exception ex) { Once(_shown, "shown", $"cannot be read any more: {ex.GetType().Name}: {ex.Message}"); Drop(_shown); _shown = null; }
            var main = _defaults().FirstOrDefault();
            return main != null ? what(main) : null;
        }

        /// <summary>There is something to watch: a mute, or a microphone that was away when it ended.</summary>
        public bool Busy => _settings.MicOff || Owed.Count > 0;

        /// <summary>What Windows says about these microphones: all of them are muted. So a mute lifted elsewhere is seen at once.</summary>
        public bool Mute
        {
            get { var d = Heard(); return d.Count > 0 && d.All(m => Muted(m) == true); }
            set
            {
                if (!value) { End(); return; }
                Look();
                // on already, and one of them does not obey: the second press gives the others back
                if (_settings.MicOff) { if (!Mute) End(); return; }
                Forget();
                _settings.MicOff = true;
                Each(Silence);
                if (Owed.Count == 0 && !Mute) _settings.MicOff = false;   // nothing obeyed
                Save();
            }
        }

        /// <summary>0…1 of the microphone that is shown, null without one.</summary>
        public float? Volume => Read(m => m.Volume);
        public float Peak => Read(m => m.Peak) ?? 0;

        public void SetVolume(float v)
        {
            if (Now() - _scannedAt > Turn) Scan();
            foreach (var m in Heard())
            {
                float? was = null;
                try
                {
                    was = m.Volume;
                    m.Volume = v;
                    float now = m.Volume;
                    if (Math.Abs(now - v) > Near) Once(m, "volume", $"did not take the volume: was {was:0.00}, asked {v:0.00}, is {now:0.00}");
                    else _asked[m.Id] = (v, Now());
                }
                catch (Exception ex) { Once(m, "volume", $"volume, was {(was is float w ? w.ToString("0.00") : "?")}, asked {v:0.00}: {ex.GetType().Name}: {ex.Message}"); }
            }
        }

        /// <summary>Called again and again: mutes a microphone that came meanwhile, notices a mute that was lifted in Windows,
        /// gives the sound back to one that was away.</summary>
        /// <param name="all">False: only the known microphones are asked, not the whole list.</param>
        public void Look(bool all = true)
        {
            if (all && _open) Scan();
            CheckVolumes();
            if (_settings.MicOff && Heard().Any(m => Known(m.Id) && Muted(m) == false))
            {
                foreach (var m in Heard().Where(m => Known(m.Id) && Muted(m) == false)) Once(m, "lifted", "was switched on outside Hubby during the mute");
                End();
                return;
            }
            if (!all || !Busy) return;
            int before = Hash();
            Each(m => { if (_settings.MicOff) Silence(m); else if (Owed.Contains(m.Id)) GiveBack(m); });
            if (Hash() != before) Save();
        }

        int Hash() => string.Join("|", Owed).GetHashCode();
        bool Known(string id) => !_refused.Contains(id) && (_met.Contains(id) || Owed.Contains(id) || Owed.Contains(Left + id));

        void End()
        {
            _settings.MicOff = false;
            Forget();
            var defaults = Defaults().Select(m => m.Id).ToHashSet();
            Each(m => { if (Owed.Contains(m.Id) || defaults.Contains(m.Id)) GiveBack(m); });
            Save();
        }

        void Forget()
        {
            _met.Clear();
            _refused.Clear();
            Owed.RemoveAll(o => o.StartsWith(Left));
        }

        void Silence(IMicrophone m)
        {
            string id = m.Id;
            if (_refused.Contains(id) || Owed.Contains(Left + id) || Muted(m) is not bool muted) return;
            if (Owed.Contains(id) || _met.Contains(id))
            {
                if (muted) return;
                Owed.Remove(id);
                Owed.Add(Left + id);
            }
            else if (muted) _met.Add(id);
            else if (Set(m, true) is bool done) { if (done) Owed.Add(id); else _refused.Add(id); }
        }

        void GiveBack(IMicrophone m) { if (Muted(m) == false || Set(m, false) != null) Owed.Remove(m.Id); }

        /// <returns>Whether the device did it; null after an error, then it is worth another try.</returns>
        bool? Set(IMicrophone m, bool mute)
        {
            try
            {
                m.Mute = mute;
                if (m.Mute == mute) return true;
                Once(m, "mute", $"did not take the mute: was {!mute}, asked {mute}, is {!mute}");
                return false;
            }
            catch (Exception ex) { Once(m, "mute", $"mute, asked {mute}: {ex.GetType().Name}: {ex.Message}"); return null; }
        }

        bool? Muted(IMicrophone m)
        {
            try { return m.Mute; }
            catch (Exception ex) { Once(m, "read", $"mute cannot be read: {ex.GetType().Name}: {ex.Message}"); return null; }
        }

        /// <summary>Another program may set the volume back a moment later.</summary>
        void CheckVolumes()
        {
            if (_asked.Count == 0) return;
            foreach (var m in Heard())
            {
                if (!_asked.TryGetValue(m.Id, out var a) || Now() - a.At < TimeSpan.FromSeconds(1.5)) continue;
                _asked.Remove(m.Id);
                try { float now = m.Volume; if (Math.Abs(now - a.Volume) > Near) Once(m, "changed", $"volume was changed outside Hubby: set {a.Volume:0.00}, is {now:0.00}"); }
                catch (Exception ex) { Once(m, "volume", $"volume cannot be read: {ex.GetType().Name}: {ex.Message}"); }
            }
        }

        void Each(Action<IMicrophone> act)
        {
            List<IMicrophone> all;
            try { all = _all().ToList(); }
            catch (Exception ex) { Log.Error("Microphones.All", ex); all = new List<IMicrophone>(); }
            var seen = new HashSet<string>();
            foreach (var m in all.Concat(Defaults()))   // the default ones also if the list has failed
                try { if (seen.Add(m.Id)) act(m); }
                catch (Exception ex) { Log.Error("Microphones", ex); }
            foreach (var m in all) Drop(m);
        }

        void Once(IMicrophone m, string what, string text)
        {
            if (!_told.Add(what + "|" + m.Id)) return;
            string name;
            try { name = m.Name; } catch (Exception) { name = "?"; }
            Tell($"Microphone \"{name}\": {text}");
        }
    }
}
