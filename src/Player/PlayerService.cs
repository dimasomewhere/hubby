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

        /// <summary>The same track after a click on "play" or "pause".</summary>
        public Track Toggled() { var t = (Track)MemberwiseClone(); t.Playing = !Playing; return t; }

        public bool Same(Track o) => o != null && Source == o.Source && Title == o.Title && Artist == o.Artist && Playing == o.Playing
                                     && CanToggle == o.CanToggle && CanNext == o.CanNext && CanPrevious == o.CanPrevious && ReferenceEquals(Cover, o.Cover);
    }

    /// <summary>
    /// Reads and steers what plays, through the Windows media sessions (the ones behind the media keys and the
    /// flyout in the notification centre). Windows' own "current" session is not enough: it may stay with a video
    /// paused in the browser while another app plays. So the session is chosen in this order: the browser from the settings, also
    /// while it is paused (all tabs and site apps of a browser share one session, so only a browser of its own keeps a site apart); Spotify, also while
    /// it is paused and something else plays; one that is playing and really sounds; any that is playing; the one already shown (so a paused track stays); the current one.
    /// The other apps that play are in <see cref="Others"/>. A command goes to the session of its track.
    /// </summary>
    public sealed class PlayerService
    {
        readonly Dispatcher _ui;
        GlobalSystemMediaTransportControlsSessionManager _manager;
        Dictionary<string, GlobalSystemMediaTransportControlsSession> _sessions = new Dictionary<string, GlobalSystemMediaTransportControlsSession>();
        /// <summary>Apps that have played since the start: they stay while they are paused. One that was paused all along is left out.</summary>
        readonly HashSet<string> _played = new HashSet<string>();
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
        }

        void Forget(GlobalSystemMediaTransportControlsSession s)
        {
            _watched.Remove(s);
            try { s.PlaybackInfoChanged -= OnPlayback; s.MediaPropertiesChanged -= OnProperties; }
            catch (Exception ex) { Log.Error("Player.Forget", ex); }   // its app is gone
        }

        void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => Post();
        void OnProperties(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { _coverStale = true; Post(); }

        static bool IsPlaying(GlobalSystemMediaTransportControlsSession s) =>
            s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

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
                    if (t != null) sessions[t.Source] = s;
                    _sessions = sessions;
                    bool same = (t == null ? Track == null : t.Same(Track)) && others.Count == Others.Count && others.Zip(Others, (a, b) => a.Same(b)).All(x => x);
                    if (!same) { Track = t; Others = others; Changed?.Invoke(); }
                }
                while (_again);
            }
            finally { _busy = false; }
        }

        async Task<List<Track>> ReadOthers(string main, Dictionary<string, GlobalSystemMediaTransportControlsSession> sessions, bool stale)
        {
            var found = new List<Track>();
            try
            {
                var all = _manager.GetSessions().Select(s => (s, id: s.SourceAppUserModelId, on: IsPlaying(s))).ToList();
                _played.RemoveWhere(id => all.All(x => x.id != id));
                foreach (var x in all.Where(x => x.on)) _played.Add(x.id);
                foreach (var id in _covers.Keys.Where(id => all.All(x => x.id != id)).ToList()) _covers.Remove(id);
                foreach (var x in all.OrderByDescending(x => x.on))
                {
                    if (x.id == main || !_played.Contains(x.id) || sessions.ContainsKey(x.id)) continue;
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
                int at = Choose(all.Select(s => (s.SourceAppUserModelId, IsPlaying(s))).ToList(), Track?.Source, Sounding, Chosen);
                return at >= 0 ? all[at] : _manager.GetCurrentSession();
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
                }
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

        /// <summary>The button changes at once; what the app reports is ignored for the next 0.6 s.</summary>
        public async void Send(PlayerCommand c, string source)
        {
            var t = Track?.Source == source ? Track : Others.FirstOrDefault(o => o.Source == source);
            if (t == null || !_sessions.TryGetValue(source, out var s)) return;
            _trustFrom = DateTime.Now.AddSeconds(0.6);
            if (c == PlayerCommand.Toggle)
            {
                if (t == Track) Track = t.Toggled();
                else Others = Others.Select(o => o == t ? t.Toggled() : o).ToList();
                Changed?.Invoke();
            }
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
