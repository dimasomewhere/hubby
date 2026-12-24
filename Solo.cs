using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeMixer
{
    /// <summary>
    /// "Соло": only one app is heard and those with "Слышно при Соло", the others are muted until it ends. What was muted
    /// here is written down with the output device: Windows keeps the mute of an app for every device separately, also
    /// while the app is closed or the device is away, so it is taken back when both are there again, also after a restart
    /// of EdgeMixer. What the user mutes or unmutes in between stays as the user left it.
    /// </summary>
    public sealed class Solo
    {
        readonly List<string> _muted;   // see Debt; the list in the settings
        readonly HashSet<(AudioApp App, string Output)> _met = new HashSet<(AudioApp, string)>();
        readonly HashSet<AudioApp> _waiting = new HashSet<AudioApp>();   // muted here before they opened their sound
        string _key;
        bool _wasMuted;
        DateTime? _goneAt;
        /// <summary>An app out of the list for less than this is not closed: the list has gaps while the sound moves to another device.</summary>
        static readonly TimeSpan Closed = TimeSpan.FromSeconds(3);

        readonly Func<AudioApp, bool> _heard;

        /// <param name="muted">What is owed its sound, kept in the settings.</param>
        /// <param name="heard">"Слышно при Соло": says which apps are not muted.</param>
        public Solo(List<string> muted, Func<AudioApp, bool> heard = null) => (_muted, _heard) = (muted, heard ?? (_ => false));

        public bool On => _key != null;
        public bool Is(AudioApp app) => app != null && app.Key == _key;

        /// <summary>Starts with this app, moves over to it, or ends.</summary>
        public void Toggle(AudioApp app, IEnumerable<AudioApp> all)
        {
            var apps = all.ToList();
            bool end = Is(app);
            if (On) End(apps);
            if (end) return;
            _key = app.Key;
            _wasMuted = app.Mute;
            if (_wasMuted) app.Mute = false;
            Step(apps);
        }

        public void End(IEnumerable<AudioApp> all)
        {
            var apps = all.ToList();
            if (_wasMuted && apps.FirstOrDefault(Is) is AudioApp app) app.Mute = true;
            _key = null;
            _wasMuted = false;
            _goneAt = null;
            _met.Clear();
            Step(apps);
        }

        /// <summary>Mutes apps that came meanwhile, or gives the sound back to the ones that are owed it.</summary>
        /// <returns>The list of what is owed changed, or it ended.</returns>
        public bool Step(IEnumerable<AudioApp> all, DateTime? at = null)
        {
            var apps = all.ToList();
            if (!On || apps.Any(Is)) _goneAt = null;
            else
            {
                var now = at ?? DateTime.Now;
                _goneAt ??= now;
                if (now - _goneAt < Closed) return false;
                End(apps);
                return true;
            }
            bool changed = false;
            foreach (var a in apps)
            {
                if (On && !Is(a) && !_heard(a)) changed |= Silence(a);
                else { changed |= GiveBack(a); _met.RemoveWhere(m => m.App == a); }
            }
            return changed;
        }

        static string Debt(AudioApp a, string output) => a.PinKey + "|" + output;

        bool Silence(AudioApp a)
        {
            var outputs = a.Outputs();
            if (outputs.Count == 0)
            {
                // it has not played yet: the mute waits for its sound, there is nothing in Windows to take back
                if (_met.Any(m => m.App == a) || !_met.Add((a, null)) || a.Mute) return false;
                a.Mute = true;
                _waiting.Add(a);
                return false;
            }
            bool changed = false, waited = _waiting.Remove(a);
            foreach (var o in outputs)
            {
                string debt = Debt(a, o);
                if (_met.Add((a, o)))
                {
                    if (a.MutedOn(o) != waited) continue;   // silent before, silent after; or unmuted by the user while it waited
                    if (!waited && !a.MuteOn(o, true)) continue;
                    if (!_muted.Contains(debt)) { _muted.Add(debt); changed = true; }
                }
                else if (_muted.Contains(debt))
                {
                    if (!a.AnyMutedOn(o)) changed |= _muted.Remove(debt);   // unmuted by the user
                    else if (!a.MutedOn(o)) a.MuteOn(o, true);              // a new window of a muted app
                }
            }
            return changed;
        }

        /// <summary>The sound back where it was muted here. What is owed on an output that is not there now stays written down.</summary>
        bool GiveBack(AudioApp a)
        {
            var outputs = a.Outputs();
            bool changed = false, waited = _waiting.Remove(a);
            if (waited && outputs.Count == 0 && a.Mute) a.PendingMute = null;
            bool old = outputs.Count > 0 && _muted.Contains(a.PinKey);   // written by a version that did not know the output
            foreach (var o in outputs)
            {
                string debt = Debt(a, o);
                if ((waited || old || _muted.Contains(debt)) && a.MuteOn(o, false)) changed |= _muted.Remove(debt);
            }
            if (old) changed |= _muted.Remove(a.PinKey);
            return changed;
        }
    }
}
