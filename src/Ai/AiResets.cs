using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace EdgeMixer
{
    /// <summary>
    /// "Лимит обновился": which limits have started anew. At the time of the reset the program is asked, and its answer decides; without one the
    /// clock does. Only a limit that had been used counts, each reset once.
    /// </summary>
    public sealed partial class AiLimitsService
    {
        /// <summary>The service tells the time of one and the same reset a little differently each time.</summary>
        static readonly TimeSpan Same = TimeSpan.FromMinutes(5);
        /// <summary>Asked this long before a reset, whether the limit was used after the panel had been closed.</summary>
        static readonly TimeSpan Ahead = TimeSpan.FromMinutes(1);
        /// <summary>Asked now and then while no reset is known to come.</summary>
        static readonly TimeSpan Unknown = TimeSpan.FromMinutes(30);

        /// <summary>The user wants to be told. Without that nothing is asked for it.</summary>
        public Func<bool> Telling = () => false;
        /// <summary>The resets already told, by the limit: kept across a restart. No account, no numbers.</summary>
        public Dictionary<string, DateTime> Told = new Dictionary<string, DateTime>();
        /// <summary>UTC: what was before does not count: Hubby was closed, or the user did not want to be told.</summary>
        public DateTime Since;

        readonly List<(AiService Service, AiLimit Limit)> _anew = new List<(AiService, AiLimit)>();

        static string Key(AiService s, AiLimit l) => s.Id + "|" + l.Minutes + (l.Model == null ? "" : "|" + l.Model);

        /// <summary>From now on.</summary>
        public void TellFromNow() { Since = Now(); _anew.Clear(); }

        /// <summary>It has been used, its time is over and nothing was told of it yet.</summary>
        bool Pending(AiService s, AiLimit l, DateTime now) => l.Told > 0 && l.Resets is DateTime at && at <= now && at >= Since && !Heard(s, l);
        bool Heard(AiService s, AiLimit l) => Told.TryGetValue(Key(s, l), out var at) && (l.Resets.Value - at).Duration() < Same;

        /// <summary>Called every few seconds, whether the panel is open or not.</summary>
        public async Task Tick()
        {
            if (!Telling()) return;
            await Task.WhenAll(Shown.Where(s => !s.Busy && DueForReset(s, Now())).Select(AskOne).ToList());
            var now = Now();
            foreach (var s in Shown.Where(s => !s.Busy))
                foreach (var l in s.Limits.Where(l => Pending(s, l, now)).ToList())
                    // asked after the reset: no answer came, or for minutes still the old numbers
                    if (s.Asked >= l.Resets && (s.At < l.Resets || now - l.Resets >= Same)) Announce(s, l);
        }

        bool DueForReset(AiService s, DateTime now)
        {
            var since = now - s.Asked;
            if (s.State == AiState.SignedOut) return false;   // it is asked again when the panel opens
            if (s.Limits.Any(l => Pending(s, l, now) && (s.Asked < l.Resets || since >= Rest))) return true;
            if (s.Limits.Any(l => l.Resets > now && l.Resets - now <= Ahead) && since > 2 * Ahead) return true;
            return !s.Limits.Any(l => l.Resets > now) && (since >= Unknown || since < TimeSpan.Zero);
        }

        /// <summary>A new answer beside the one before it.</summary>
        void Compare(AiService s, List<AiLimit> before, List<AiLimit> after)
        {
            if (!Telling()) return;
            var now = Now();
            foreach (var old in before)
            {
                if (old.Told <= 0 || old.Resets is not DateTime at || at < Since || Heard(s, old)) continue;
                var fresh = after.FirstOrDefault(l => Key(s, l) == Key(s, old));
                bool moved = fresh?.Resets is not DateTime next || next - at >= Same;
                bool anew;
                if (at > now) anew = fresh != null && moved && fresh.Told < old.Told;                      // before its time
                else if (fresh == null || fresh.Resets == null) anew = fresh == null || fresh.Told < old.Told;
                // more may be spent already than before; then only the time tells a new window from a reset that was put off
                else anew = moved && (fresh.Told < old.Told || old.Minutes > 0 && (fresh.Resets.Value - at).TotalMinutes >= old.Minutes / 2.0);
                if (anew) Announce(s, old);
            }
        }

        void Announce(AiService s, AiLimit l)
        {
            Told[Key(s, l)] = l.Resets.Value;
            _anew.Add((s, l));
        }

        /// <summary>Something is to be told, and no answer is awaited that could add to it.</summary>
        public bool HasNews => _anew.Count > 0 && !Shown.Any(s => s.Busy);

        /// <summary>What to tell, once; a service switched off in the meantime is left out.</summary>
        public List<(AiService Service, AiLimit Limit)> TakeNews()
        {
            var shown = Telling() ? Shown : new List<AiService>();
            var news = _anew.Where(n => shown.Contains(n.Service)).ToList();
            _anew.Clear();
            return news;
        }
    }
}
