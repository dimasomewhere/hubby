using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace EdgeMixer
{
    public enum PlayerCommand { Toggle, Next, Previous }

    /// <summary>What an app plays now, as it tells Windows.</summary>
    public sealed class Track
    {
        /// <summary>AppUserModelID of the app the track comes from.</summary>
        public string Source = "";
        public string Title = "", Artist = "";
        public bool Playing;
        public bool CanToggle = true, CanNext = true, CanPrevious = true;
        /// <summary>The picture of the track, square; null if the app gives none. The same picture is the same object.</summary>
        public BitmapSource Cover;

        /// <summary>The app lets others choose the place in the track.</summary>
        public bool CanSeek;
        /// <summary>How long it is, and where it was at the moment <see cref="At"/>: apps report the place only now and then, in
        /// between it runs by the clock.</summary>
        public TimeSpan Duration, Position;
        public DateTime At;
        public double Rate = 1;
        /// <summary>What the app itself said last, to tell a new report from an old one. Its time need not begin at 0.</summary>
        internal (TimeSpan Position, DateTimeOffset At) Told;
        internal TimeSpan Start;

        /// <summary>There is a time to show and a place to choose. A live broadcast has no end, or one that is days away.</summary>
        public bool Timed => CanSeek && Duration >= TimeSpan.FromSeconds(1) && Duration < TimeSpan.FromHours(100);

        public TimeSpan Now(DateTime utc)
        {
            var p = Playing && utc > At ? Position + (utc - At) * Rate : Position;
            return p < TimeSpan.Zero ? TimeSpan.Zero : p > Duration ? Duration : p;
        }

        /// <summary>The same track after a click on "play" or "pause".</summary>
        public Track Toggled() { var t = Moved(Now(DateTime.UtcNow)); t.Playing = !Playing; return t; }

        /// <summary>The same track at another place.</summary>
        public Track Moved(TimeSpan to) { var t = (Track)MemberwiseClone(); (t.Position, t.At) = (to, DateTime.UtcNow); return t; }

        /// <summary>Goes on from what was known of this track: an app that has not reported a new place is where the clock says,
        /// also after a pause or a jump, and a report that says the same within a moment does not make the time twitch.</summary>
        internal void Follow(Track was, DateTime utc)
        {
            if (was == null || Source != was.Source || Title != was.Title || Artist != was.Artist || Duration != was.Duration) return;
            bool old = Told == was.Told;
            if (!old && (Now(utc) - was.Now(utc)).Duration() > TimeSpan.FromSeconds(0.4)) return;
            (Position, At) = Playing == was.Playing && Rate == was.Rate ? (was.Position, was.At) : (was.Now(utc), utc);
        }

        public bool Same(Track o) => o != null && Source == o.Source && Title == o.Title && Artist == o.Artist && Playing == o.Playing
                                     && CanToggle == o.CanToggle && CanNext == o.CanNext && CanPrevious == o.CanPrevious && ReferenceEquals(Cover, o.Cover)
                                     && CanSeek == o.CanSeek && Duration == o.Duration && Position == o.Position && At == o.At && Rate == o.Rate;
    }

    /// <summary>
    /// Reads and steers what plays, through the Windows media sessions (the ones behind the media keys and the
    /// flyout in the notification centre). Windows' own "current" session is not enough: it may stay with a video
    /// paused in the browser while another app plays. So the session is chosen in this order: the browser from the settings, also
    /// while it is paused (all tabs and site apps of a browser share one session, so only a browser of its own keeps a site apart); Spotify, also while
    /// it is paused and something else plays; one that is playing and really sounds; any that is playing; the one already shown (so a paused track stays); the current one.
    /// The other apps that play or are paused are in <see cref="Others"/>. A command goes to the session of its track.
    /// </summary>
    public sealed class PlayerService
    {
        readonly Dispatcher _ui;
        GlobalSystemMediaTransportControlsSessionManager _manager;
        Dictionary<string, GlobalSystemMediaTransportControlsSession> _sessions = new Dictionary<string, GlobalSystemMediaTransportControlsSession>();
        /// <summary>Apps that play or are paused, also those that were paused before the start (<see cref="Seconds"/>).</summary>
        readonly HashSet<string> _players = new HashSet<string>();
        /// <summary>Apps that have let others steer them since the start. One that never did (some browsers say that something plays there, but take
        /// no command at all) is an ordinary app: a player for it would have only dead buttons.</summary>
        readonly HashSet<string> _steered = new HashSet<string>();
        bool _busy, _again;
        /// <summary>Right after a click the app may still report the old state.</summary>
        DateTime _trustFrom = DateTime.MinValue;
        readonly List<GlobalSystemMediaTransportControlsSession> _watched = new List<GlobalSystemMediaTransportControlsSession>();

        // the cover is read only when an app reports new properties or the track is another one, not at every look
        volatile bool _coverStale = true;
        sealed class CoverState { public string Of; public int Tries; public byte[] Bytes; public BitmapSource Cover; }
        readonly Dictionary<string, CoverState> _covers = new Dictionary<string, CoverState>();   // by the source of the track
        internal bool CoverStale => _coverStale;
        const int MaxCoverBytes = 8 << 20, MaxCoverSide = 8192, CoverSide = 160;   // 160: sharp at 36 px on every scale

        public Track Track { get; private set; }
        /// <summary>What the other apps play, or have paused; one track for an app.</summary>
        public IReadOnlyList<Track> Others { get; private set; } = Array.Empty<Track>();
        public event Action Changed;
        /// <summary>True if the app behind this AppUserModelID is audible right now.</summary>
        public Func<string, bool> Sounding = _ => false;

        /// <summary>True if the user has given the player to the app behind this AppUserModelID.</summary>
        public Func<string, bool> Chosen = _ => false;

        public PlayerService(Dispatcher ui) { _ui = ui; }

        public async Task Start()
        {
            try
            {
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                // the events come on background threads
                _manager.SessionsChanged += (_, __) => Post();
                _manager.CurrentSessionChanged += (_, __) => Post();
                await Refresh();
            }
            catch (Exception ex) { Log.Error("Player.Start", ex); }
        }

        void Post() => _ui.BeginInvoke(new Action(() => _ = Refresh()));

        void Watch(GlobalSystemMediaTransportControlsSession s)
        {
            if (_watched.Contains(s)) return;   // one app can have several sessions, each is watched once
            _watched.Add(s);
            s.PlaybackInfoChanged += OnPlayback;
            s.MediaPropertiesChanged += OnProperties;
            s.TimelinePropertiesChanged += OnTimeline;
        }

        void Forget(GlobalSystemMediaTransportControlsSession s)
        {
            _watched.Remove(s);
            try { s.PlaybackInfoChanged -= OnPlayback; s.MediaPropertiesChanged -= OnProperties; s.TimelinePropertiesChanged -= OnTimeline; }
            catch (Exception ex) { Log.Error("Player.Forget", ex); }   // its app is gone
        }

        void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => Post();
        void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => Post();
        void OnProperties(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { _coverStale = true; Post(); }

        static bool IsPlaying(GlobalSystemMediaTransportControlsSession s) =>
            s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        /// <summary>The sessions that get a player beside the first one: one for an app, those that play come first. A paused app counts too, also if it has
        /// not played since the start. One that is only open or stopped does not begin to count; between two tracks a player stays. It ends with its session.</summary>
        internal static List<int> Seconds(HashSet<string> players, HashSet<string> steered, string main, IReadOnlyList<(string Source, GlobalSystemMediaTransportControlsSessionPlaybackStatus? Status)> all)
        {
            static int Rank(GlobalSystemMediaTransportControlsSessionPlaybackStatus? s) =>
                s == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ? 0 : s == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused ? 1 : 2;
            var open = Enumerable.Range(0, all.Count).Where(i => all[i].Status != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed).ToList();
            players.RemoveWhere(id => open.All(i => all[i].Source != id));
            foreach (int i in open) if (Rank(all[i].Status) < 2) players.Add(all[i].Source);
            return open.Where(i => all[i].Source != main && players.Contains(all[i].Source) && steered.Contains(all[i].Source))
                .OrderBy(i => Rank(all[i].Status)).GroupBy(i => all[i].Source).Select(g => g.First()).ToList();
        }

        /// <summary>The app takes at least one of the commands the player has buttons for.</summary>
        static bool Steers(GlobalSystemMediaTransportControlsSession s) =>
            s.GetPlaybackInfo()?.Controls is { } c && Steers(c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled, c.IsNextEnabled, c.IsPreviousEnabled, c.IsPlaybackPositionEnabled);
        internal static bool Steers(bool toggle, bool next, bool previous, bool seek) => toggle || next || previous || seek;

        /// <summary>Remembers who can be steered: between two tracks an app may take nothing for a moment, its player must not blink. Forgets the apps that are gone.</summary>
        internal static void Learn(HashSet<string> steered, IReadOnlyList<(string Source, bool Steers)> all)
        {
            steered.RemoveWhere(id => all.All(x => x.Source != id));
            foreach (var x in all) if (x.Steers) steered.Add(x.Source);
        }

        /// <summary>Reads the sessions again. Runs on the UI thread; a call during a running read repeats it once.</summary>
        public async Task Refresh()
        {
            if (_manager == null) return;
            if (_busy) { _again = true; return; }
            if (DateTime.Now < _trustFrom) return;
            _busy = true;
            try
            {
                do
                {
                    _again = false;
                    var s = Pick();
                    bool stale = _coverStale;
                    _coverStale = false;   // before the properties are read: a change from here on counts again
                    var (t, picture) = s == null ? (null, null) : await Read(s);
                    if (t != null) t.Cover = await CoverOf(t, picture, stale);
                    var sessions = new Dictionary<string, GlobalSystemMediaTransportControlsSession>();
                    var others = await ReadOthers(t?.Source, sessions, stale);
                    if (DateTime.Now < _trustFrom) return;   // a click came while the app was answering
                    var utc = DateTime.UtcNow;
                    foreach (var now in others.Append(t)) now?.Follow(Known(now.Source), utc);
                    if (t != null) sessions[t.Source] = s;
                    _sessions = sessions;
                    bool same = (t == null ? Track == null : t.Same(Track)) && others.Count == Others.Count && others.Zip(Others, (a, b) => a.Same(b)).All(x => x);
                    if (same)   // only what the app said is new
                    {
                        if (t != null) Track.Told = t.Told;
                        foreach (var (now, was) in others.Zip(Others)) was.Told = now.Told;
                    }
                    if (!same) { Track = t; Others = others; Changed?.Invoke(); }
                }
                while (_again);
            }
            finally { _busy = false; }
        }

        Track Known(string source) => Track?.Source == source ? Track : Others.FirstOrDefault(o => o.Source == source);

        async Task<List<Track>> ReadOthers(string main, Dictionary<string, GlobalSystemMediaTransportControlsSession> sessions, bool stale)
        {
            var found = new List<Track>();
            try
            {
                var all = _manager.GetSessions().Select(s => (s, id: s.SourceAppUserModelId, status: s.GetPlaybackInfo()?.PlaybackStatus)).ToList();
                foreach (var id in _covers.Keys.Where(id => all.All(x => x.id != id)).ToList()) _covers.Remove(id);
                foreach (var x in Seconds(_players, _steered, main, all.Select(x => (x.id, x.status)).ToList()).Select(i => all[i]))
                {
                    sessions[x.id] = x.s;
                    // an app that does not answer must not hold up the player
                    Track t; IRandomAccessStreamReference picture = null;
                    try { (t, picture) = await Read(x.s).WaitAsync(TimeSpan.FromSeconds(1)); }
                    catch (TimeoutException) { t = Others.FirstOrDefault(o => o.Source == x.id); if (t != null) found.Add(t); continue; }
                    if (t == null) continue;
                    t.Cover = await CoverOf(t, picture, stale);
                    found.Add(t);
                }
            }
            catch (Exception ex) { Log.Error("Player.ReadOthers", ex); }   // a session can vanish between two calls
            return found.OrderBy(t => t.Source, StringComparer.Ordinal).ToList();
        }

        GlobalSystemMediaTransportControlsSession Pick()
        {
            try
            {
                var all = _manager.GetSessions().ToList();
                foreach (var gone in _watched.Where(w => !all.Contains(w)).ToList()) Forget(gone);
                foreach (var s in all) Watch(s);
                Learn(_steered, all.Select(s => (s.SourceAppUserModelId, Steers(s))).ToList());
                all.RemoveAll(s => !_steered.Contains(s.SourceAppUserModelId));
                int at = Choose(all.Select(s => (s.SourceAppUserModelId, IsPlaying(s))).ToList(), Track?.Source, Sounding, Chosen);
                if (at >= 0) return all[at];
                var current = _manager.GetCurrentSession();
                return current != null && _steered.Contains(current.SourceAppUserModelId) ? current : null;
            }
            catch (Exception ex) { Log.Error("Player.Pick", ex); return null; }   // a session can vanish between two calls
        }

        /// <summary>The desktop app ("Spotify.exe") and the one from the Microsoft Store ("SpotifyAB.SpotifyMusic_…!Spotify").</summary>
        internal static bool IsSpotify(string source) => source != null && source.StartsWith("Spotify", StringComparison.OrdinalIgnoreCase);

        /// <returns>The place of the session to show, -1 if none stands out. Of several equal ones the one already shown stays,
        /// so the player does not jump between them.</returns>
        internal static int Choose(IReadOnlyList<(string Source, bool Playing)> all, string shown, Func<string, bool> sounding, Func<string, bool> chosen = null)
        {
            var best = Enumerable.Range(0, all.Count)
                .Select(i => (i, rank: (chosen?.Invoke(all[i].Source) == true ? 16 : 0) + (IsSpotify(all[i].Source) ? 8 : 0) + (all[i].Playing ? sounding(all[i].Source) ? 4 : 2 : 0) + (all[i].Source == shown ? 1 : 0)))
                .OrderByDescending(x => x.rank).FirstOrDefault((i: -1, rank: 0));
            return best.rank > 0 ? best.i : -1;
        }

        internal async Task<BitmapSource> CoverOf(Track t, IRandomAccessStreamReference picture, bool stale)
        {
            string of = t.Source + "\n" + t.Title + "\n" + t.Artist;
            if (!_covers.TryGetValue(t.Source, out var c)) _covers[t.Source] = c = new CoverState();
            if (!stale && of == c.Of) return c.Cover;
            if (of != c.Of) c.Tries = 0;
            c.Of = of;
            byte[] bytes = null;
            if (picture != null)
            {
                // an app that does not hand over its picture must not hold up the name of the track
                try { bytes = await Load(picture).WaitAsync(TimeSpan.FromSeconds(1)); c.Tries = 0; }
                catch (Exception ex)
                {
                    if (ex is not TimeoutException) Log.Error("Player.Cover", ex);
                    if (++c.Tries < 3) _coverStale = true;   // ask again at the next look, but not for ever
                }
            }
            if (bytes != null && c.Bytes != null && bytes.AsSpan().SequenceEqual(c.Bytes)) return c.Cover;
            c.Bytes = bytes;
            return c.Cover = bytes == null ? null : await Task.Run(() => Square(bytes));
        }

        static async Task<byte[]> Load(IRandomAccessStreamReference picture)
        {
            using var from = await picture.OpenReadAsync();
            if (from.Size == 0 || from.Size > MaxCoverBytes) return null;
            using var to = new MemoryStream();
            await from.AsStreamForRead().CopyToAsync(to);
            return to.ToArray();
        }

        /// <summary>The middle square of a picture, small enough for the card; null if the bytes are no picture. They come
        /// from another program, so the size is looked at before anything is decoded.</summary>
        internal static BitmapSource Square(byte[] bytes)
        {
            try
            {
                var head = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                int w = head.PixelWidth, h = head.PixelHeight;
                if (Math.Min(w, h) < 16 || Math.Max(w, h) > MaxCoverSide) return null;
                var all = new BitmapImage();
                all.BeginInit();
                all.CacheOption = BitmapCacheOption.OnLoad;
                all.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (Math.Min(w, h) > CoverSide) { if (w < h) all.DecodePixelWidth = CoverSide; else all.DecodePixelHeight = CoverSide; }
                all.StreamSource = new MemoryStream(bytes);
                all.EndInit();
                int side = Math.Min(all.PixelWidth, all.PixelHeight);
                // a copy of its own: the parts outside the square are not kept
                var square = new WriteableBitmap(new CroppedBitmap(all, new Int32Rect((all.PixelWidth - side) / 2, (all.PixelHeight - side) / 2, side, side)));
                square.Freeze();
                return square;
            }
            catch (Exception ex) { Log.Error("Player.Square", ex); return null; }
        }

        static async Task<(Track, IRandomAccessStreamReference)> Read(GlobalSystemMediaTransportControlsSession s)
        {
            var t = new Track();
            IRandomAccessStreamReference picture = null;
            try
            {
                t.Source = s.SourceAppUserModelId;
                var info = s.GetPlaybackInfo();
                t.Playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                var c = info?.Controls;
                if (c != null)
                {
                    t.CanToggle = c.IsPlayPauseToggleEnabled || (t.Playing ? c.IsPauseEnabled : c.IsPlayEnabled);
                    t.CanNext = c.IsNextEnabled;
                    t.CanPrevious = c.IsPreviousEnabled;
                    t.CanSeek = c.IsPlaybackPositionEnabled;
                }
                if (info?.PlaybackRate is double rate and > 0) t.Rate = rate;
                Time(t, s.GetTimelineProperties());
                var p = await s.TryGetMediaPropertiesAsync();
                t.Title = (p?.Title ?? "").Trim();
                t.Artist = (p?.Artist ?? "").Trim();
                picture = p?.Thumbnail;
            }
            catch (Exception ex)
            {
                Log.Error("Player.Read", ex);
                if (t.Source == "") return (null, null);
            }
            return (t, picture);
        }

        static void Time(Track t, GlobalSystemMediaTransportControlsSessionTimelineProperties line)
        {
            if (line == null) return;
            t.Told = (line.Position, line.LastUpdatedTime);
            t.Start = line.StartTime;
            t.Duration = line.EndTime - line.StartTime;
            t.Position = line.Position - line.StartTime;
            var now = DateTime.UtcNow;
            var at = line.LastUpdatedTime.UtcDateTime;
            t.At = at.Year < 2000 || at > now ? now : at;   // some apps do not say when
        }

        /// <summary>Goes to another place in the track. The player shows it at once; what the app reports is ignored for the next 0.6 s.</summary>
        public async void Seek(string source, TimeSpan to)
        {
            var t = Known(source);
            if (t?.Timed != true || !_sessions.TryGetValue(source, out var s)) return;
            _trustFrom = DateTime.Now.AddSeconds(0.6);
            Put(t, t.Moved(to));
            bool done = false;
            try { done = await s.TryChangePlaybackPositionAsync((t.Start + to).Ticks); }
            catch (Exception ex) { Log.Error("Player.Seek", ex); }
            if (!done && Known(source) is Track now) now.Told = default;   // it stayed where it was: the next look shows what the app says
            await Task.Delay(700);
            await Refresh();
        }

        void Put(Track was, Track now)
        {
            if (was == Track) Track = now;
            else Others = Others.Select(o => o == was ? now : o).ToList();
            Changed?.Invoke();
        }

        /// <summary>The button changes at once; what the app reports is ignored for the next 0.6 s.</summary>
        public async void Send(PlayerCommand c, string source)
        {
            var t = Known(source);
            if (t == null || !_sessions.TryGetValue(source, out var s)) return;
            _trustFrom = DateTime.Now.AddSeconds(0.6);
            if (c == PlayerCommand.Toggle) Put(t, t.Toggled());
            try
            {
                switch (c)
                {
                    case PlayerCommand.Next: await s.TrySkipNextAsync(); break;
                    case PlayerCommand.Previous: await s.TrySkipPreviousAsync(); break;
                    default:
                        // a few apps offer only "play" and "pause", not the toggle
                        if (s.GetPlaybackInfo()?.Controls?.IsPlayPauseToggleEnabled != false) await s.TryTogglePlayPauseAsync();
                        else if (t.Playing) await s.TryPauseAsync();
                        else await s.TryPlayAsync();
                        break;
                }
            }
            catch (Exception ex) { Log.Error("Player.Send " + c, ex); }
            await Task.Delay(700);
            await Refresh();
        }

        /// <summary>--player: every session with its state, and which one is shown.</summary>
        public async Task<List<string>> Describe(Func<string, string> app)
        {
            var lines = new List<string>();
            if (_manager == null) { lines.Add("no session manager"); return lines; }
            string current = null;
            try { current = _manager.GetCurrentSession()?.SourceAppUserModelId; } catch (Exception ex) { lines.Add("current: " + ex.Message); }
            foreach (var s in _manager.GetSessions())
            {
                var (t, picture) = await Read(s);
                if (t == null) continue;
                var cover = Track?.Source == t.Source ? Track.Cover : null;
                lines.Add($"{(Track?.Source == t.Source ? "SHOWN" : "     ")} {(t.Source == current ? "current" : "       ")} {(t.Playing ? "playing" : "paused ")} " +
                          $"sounding={Sounding(t.Source)} app={app(t.Source)}\tid={t.Source}\ttoggle={t.CanToggle} prev={t.CanPrevious} next={t.CanNext} cover={(cover != null ? cover.PixelWidth + "x" + cover.PixelHeight : picture != null ? "given" : "none")}\t{t.Title} / {t.Artist}");
            }
            lines.Add("also with a player: " + string.Join(", ", Others.Select(o => app(o.Source) + (o.Playing ? " playing" : " paused"))));
            if (lines.Count == 0) lines.Add("no sessions");
            for (int i = 0; i < 5; i++) await Refresh();
            lines.Add($"watched after five more looks: {_watched.Count}");
            return lines;
        }
    }
}
