using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>The player of a hidden app has a button of its own. Its card and a right click on the button offer to bring the app back.
        /// Everything is looked for the way it is seen, by its words and names.</summary>
        void HiddenPlayerChecks(Action<string, bool> check, AudioApp app, Action<int> run, Action settle, Action<Point> click, Action<Point> rightClick, List<PlayerCommand> said)
        {
            bool Near(double a, double b, double by) => Math.Abs(a - b) <= by;
            static IEnumerable<T> Parts<T>(DependencyObject d) where T : DependencyObject =>
                Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(k => VisualTreeHelper.GetChild(d, k)).SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(Parts<T>(c)));
            Point Mid(FrameworkElement el) => el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), _root);
            void Go(int frames = 200) { run(frames); UpdateLayout(); }
            FrameworkElement Dots() => Parts<ABorder>(_root).FirstOrDefault(b => b.IsVisible && b.IsHitTestVisible && AutomationProperties.GetName(b) == Loc.S("Действия", "Actions"));
            List<TextBlock> Rows() => Parts<TextBlock>(_root).Where(t => t.IsVisible && t.Text == Loc.S("Вернуть в панель", "Show in panel again")).ToList();
            void ClickOn(FrameworkElement el) { if (el != null) click(Mid(el)); Go(); }
            void Hide() { _settings.Hidden.Clear(); _settings.Hidden.Add(new HiddenApp { Key = app.PinKey, Name = app.Name, Path = app.Path }); settle(); }
            bool Stays() => _settings.IsHidden(app.PinKey) && _merged == null && !_items.Any(i => !i.Removing && i.App == app) && _playerCard.Button.IsVisible;
            // from the rounded side of the card, from its end, and the dots from the rounded side
            Rect In(FrameworkElement el) => el.TransformToAncestor(_root).TransformBounds(new Rect(el.RenderSize));
            double Side(FrameworkElement el) => In(el).Left - (Edge - _colW.Value - _cardW.Value);
            double Under(FrameworkElement el) => _cardBottom.Value - In(el).Bottom;

            said.Clear();
            Hide();
            rightClick(Mid(_playerCard.Button)); Go();
            var one = Rows();
            check($"hidden player: a right click on its button opens a menu of one row ({one.Count})", one.Count == 1 && _extra == Extra.Player && _cardBottom.Value - _cardTop.Value > _playerCard.FullH + 20 && Stays());
            var back = _playerCard.Backdrop;
            check($"hidden player: the gradient goes on under it as bright as before ({back.Opacity:0.00}, {back.Height - (_cardBottom.Value - _cardTop.Value):0.0})", one.Count == 1 && back.IsVisible && Near(back.Opacity, 1, 0.01) && Near(back.Height, _cardBottom.Value - _cardTop.Value, 1));
            rightClick(Mid(_playerCard.Button)); Go();
            check("hidden player: a second right click folds it", one.Count == 1 && Rows().Count == 0 && _extra == Extra.Player && Near(_cardBottom.Value - _cardTop.Value, _playerCard.FullH, 0.6) && Stays());
            var dots = Dots();
            ClickOn(dots);
            check("hidden player: so do the dots in its card", dots != null && Rows().Count == 1 && Stays() && said.Count == 0);
            ClickOn(Dots());
            check("hidden player: the dots fold it too", dots != null && Rows().Count == 0 && Stays());
            SetHovered(null); Go(); SetExtra(Extra.Player); Go();
            check("hidden player: its card opens without the menu", Dots() != null && Rows().Count == 0);

            // the keyboard
            _keys = true; FocusOn(_playerCard.Button); Go();
            OnKey(Key.F10, true); Go(); bool byKey = Rows().Count == 1;
            var stops = Stops().Select(e => AutomationProperties.GetName(e)).ToList();
            bool named = stops.Contains(Loc.S("Действия", "Actions")) && stops.Contains(Loc.S("Вернуть в панель", "Show in panel again"));
            OnKey(Key.Escape); Go();
            check("hidden player: the menu key opens it, Tab gets to it, Esc folds only the menu", byKey && named && Rows().Count == 0 && _expanded && _extra == Extra.Player);
            _keys = false; _focus = null;

            // the row stands where the last one of the usual menu does, at both edges and in every direction of writing
            string wasLang = Loc.Lang; bool wasLeft = _settings.LeftEdge;
            foreach (bool left in new[] { false, true })
                foreach (string lang in new[] { "ru", "ar", "ja" })
                {
                    _settings.LeftEdge = left; Placement(); SetLanguage(lang);
                    _settings.Hidden.Clear(); settle();
                    SetHovered(_items.FirstOrDefault(i => !i.Removing && i.App == app)); _menuOpen = true; Go();
                    double side = Side(_hcHideText), end = Side(_hcHideText) + _hcHideText.ActualWidth, under = Under(_hcHideText), dotsAt = Side(_hcMore), dotsTop = In(_hcMore).Top - _cardTop.Value, cardW = _cardW.Value;
                    Hide();
                    SetExtra(Extra.Player); Go(); ClickOn(Dots());
                    var row = Rows().FirstOrDefault(); var more = Dots();
                    bool there = row != null && more != null;
                    // the words begin at the same place: at the left, in Arabic at the right; at the left edge of the screen both are counted from the other side
                    double begins = !there ? 0 : (lang == "ar") != left ? Side(row) + row.ActualWidth - end : Side(row) - side;
                    check($"hidden player, {lang}, {(left ? "left" : "right")} edge: the row and the dots stand as in the usual menu" + (there ? $" ({begins:0.0} {Under(row) - under:0.0} {Side(more) - dotsAt:0.0} {In(more).Top - _cardTop.Value - dotsTop:0.0})" : ""),
                          there && Near(begins, 0, 0.6) && Near(Under(row), under, 0.6) && Near(Side(more), dotsAt, 0.6) && Near(In(more).Top - _cardTop.Value, dotsTop, 1.1)
                          && Near(_cardW.Value, cardW, 0.6) && Side(row) >= 13.5 && Side(row) + row.ActualWidth <= _cardW.Value - 13.5 && _cardTop.Value >= 9.9 && _cardBottom.Value <= WinH - 9.9);
                }
            _settings.LeftEdge = wasLeft; Placement(); SetLanguage(wasLang);

            // at the end of a low screen it still fits
            double? wasH = _testH;
            foreach (double height in new[] { 560.0, 720 })
            {
                _testH = height; Placement(); Hide(); SetExtra(Extra.Player); Go(); ClickOn(Dots());
                double below = _colCY.Value + _colH.Value / 2 - _cardBottom.Value;
                check($"hidden player, height {height}: the card with the menu fits and ends cleanly ({below:0.0})", Rows().Count == 1 && _cardTop.Value >= 9.9 && _cardBottom.Value <= WinH - 9.9 && (Math.Abs(below) < 0.2 || Math.Abs(below) > LiquidShape.Merge - 0.2));
            }
            _testH = wasH; Placement();

            // bringing it back
            Hide(); rightClick(Mid(_playerCard.Button)); Go(); said.Clear();
            var bring = Rows().FirstOrDefault(); var place = bring == null ? default : Mid(bring);
            _hiddenAt = null;
            if (bring != null) { click(place); }
            bool guarded = !_routeOpen;
            Go();
            check("hidden player: a click on the row brings the app back, the player and its ring are one button again", bring != null && !_settings.IsHidden(app.PinKey) && _merged == app && _items.Any(i => !i.Removing && i.App == app) && !_playerCard.Button.IsVisible && said.Count == 0 && !app.Mute);
            check("hidden player: the usual menu is open in its place, with the track", bring != null && guarded && _menuOpen && _hovered?.App == app && _hcHide.IsVisible && _hcRoute.IsVisible && Rows().Count == 0 && _playerCard.IsVisible && _playerCard.Track != null);
            settle();
            check("hidden player: and stays so once the card is closed", bring != null && _merged == app && !_playerCard.Button.IsVisible);

            // an app that is not known has nothing to bring back
            var track = _mainTrack;
            ShowPlayer(track, null); settle();
            rightClick(Mid(_playerCard.Button)); Go(); bool nothing = Rows().Count == 0;
            SetExtra(Extra.Player); Go();
            check("a player without a known app stays without a menu", _merged == null && nothing && Dots() == null && Rows().Count == 0 && _playerCard.IsVisible);
            ShowPlayer(track, app); Hide();
        }

        /// <summary>Two apps play. The first has the player, in its own ring or, hidden or unknown, in a button of its own: the second keeps its mark,
        /// its moving bars and its player either way.</summary>
        void SecondPlayerChecks(Action<string, bool> check, AudioApp main, AudioApp second, Action<int> run, Action settle, Action<Point> click, List<PlayerCommand> said)
        {
            void Go(int frames = 200) { run(frames); UpdateLayout(); }
            Point On(FrameworkElement el, Point p) => el.TranslatePoint(p, _root);
            Point Mid(FrameworkElement el) => On(el, new Point(el.ActualWidth / 2, el.ActualHeight / 2));
            RingItem Ring(AudioApp a) => _items.FirstOrDefault(i => !i.Removing && i.App == a);
            Point RingMid(RingItem it) => new Point(Edge - Dim.ColW / 2, _colCY.Value - _colH.Value / 2 + it.Offset.Value);
            string Drawn(DancingBars b) => VisualTreeHelper.GetDrawing(b) is DrawingGroup g ? string.Join(" ", g.Children.Select(d => d.Bounds.ToString(System.Globalization.CultureInfo.InvariantCulture))) : "";
            // the bars are seen and look different from moment to moment
            bool Dances(DancingBars b)
            {
                if (b == null || !b.IsVisible || b.Opacity < 0.99) return false;
                var seen = new HashSet<string>();
                for (int i = 0; i < 6; i++) { Go(5); seen.Add(Drawn(b)); }
                return seen.Count >= 5 && !seen.Contains("");
            }
            DancingBars Large() => (DancingBars)_playerCard.Button.Children.Cast<UIElement>().First(c => c is DancingBars);
            bool Small(AudioApp a) => Ring(a) is RingItem r && r.PlayBadge.IsVisible && Dances(r.Bars);

            var song = new Track { Source = "s", Title = "Song", Artist = "A", Playing = true };
            var film = new Track { Source = "f", Title = "Film", Artist = "B", Playing = true };
            var othersWas = _others;
            _others = new Dictionary<AudioApp, Track> { [second] = film };
            _settings.Hidden.Clear(); ShowPlayer(song, main); settle();
            check("two players, one button: the bars in the small circles of both rings move", _merged == main && Small(main) && Small(second));

            foreach (string how in new[] { "hidden", "unknown" })
            {
                bool hidden = how == "hidden";
                _others = new Dictionary<AudioApp, Track> { [second] = film };
                _settings.Hidden.Clear();
                if (hidden) _settings.Hidden.Add(new HiddenApp { Key = main.PinKey, Name = main.Name });
                ShowPlayer(song, hidden ? main : null); settle();
                string first = $"two players, the first app {how}: ";
                // under the pointer the button shows what a click does, once the pointer is off it the bars are back
                _playerCard.Pointed = true; Go();
                bool sign = Large().Opacity < 0.01 && _playerCard.Marks.Pause > 0.99;
                _playerCard.Pointed = false; Go();
                check(first + "its bars move on the button of the player, under the pointer it is \"pause\"", sign && _merged == null && _playerCard.Button.IsVisible && Dances(Large()));
                check(first + "the bars of the second move in the small circle of its ring", Small(second));
                said.Clear();
                var ring = Ring(second);
                if (ring == null) { check(first + "the second has a ring", false); continue; }
                PollAt(RingMid(ring)); Go();
                check(first + "the card of the second has its track, its volume once and the usual dots", _hovered == ring && _playerCard.IsVisible && _playerCard.Track?.Title == "Film" && _playerCard.App == second
                      && !_playerCard.Slider.IsVisible && _hcSlider.IsVisible && _hcMore.IsVisible && !_own.IsVisible && Math.Abs(_cardBottom.Value - _cardTop.Value - PlayerCard.CardH) < 1.1);
                click(RingMid(ring));
                check(first + "a click on its ring pauses it and does not mute", said.SequenceEqual(new[] { PlayerCommand.Toggle }) && !second.Mute);
                _menuOpen = true; Go();
                check(first + "its menu is the usual one", _hcHide.IsVisible && _playerCard.IsVisible && _playerCard.Track?.Title == "Film");
                // on to the player and back, without closing the card
                PollAt(Mid(_playerCard.Button)); Go(3);
                bool atOnce = _playerCard.Track?.Title == "Song";
                Go();
                check(first + "from there to the player: the first track with its own volume", atOnce && _extra == Extra.Player && _playerCard.Track?.Title == "Song" && _playerCard.App == (hidden ? main : null) && _playerCard.Slider.IsVisible == hidden
                      && _own.IsVisible == hidden && Math.Abs(_cardBottom.Value - _cardTop.Value - _playerCard.FullH) < 0.6);
                PollAt(RingMid(ring)); Go();
                check(first + "and back", _playerCard.Track?.Title == "Film" && _playerCard.IsVisible && !_playerCard.Slider.IsVisible && _hcSlider.IsVisible && !_own.IsVisible);
                // paused and silent it keeps its ring
                bool inactive = _settings.HideInactive;
                _others = new Dictionary<AudioApp, Track> { [second] = film.Toggled() }; _settings.HideInactive = true; settle();
                check(first + "paused the second keeps its ring with \"play\" on it", Ring(second) is { PlayBadge.IsVisible: true } r2 && r2.Bars.Opacity < 0.01);
                _settings.HideInactive = inactive;
                Collapse(); Go(300);
                bool wave = WantedAct() == HandleAct.Wave;
                Expand(); Go(300);
                check(first + "the wave runs along the folded handle", wave);
            }
            // paused all along beside the first app, which plays or is paused as well: a player that starts by a click on its ring
            _settings.Hidden.Clear();
            foreach (bool plays in new[] { true, false })
            {
                string how = plays ? "the first plays, the second is paused: " : "both are paused: ";
                _others = new Dictionary<AudioApp, Track> { [second] = film.Toggled() };
                ShowPlayer(plays ? song : song.Toggled(), main); settle();
                var ring = Ring(second);
                check(how + "the first keeps the place of the player, both rings have their mark", _merged == main && (plays ? Small(main) : Ring(main) is { PlayBadge.IsVisible: true } m && m.Bars.Opacity < 0.01) && ring is { PlayBadge.IsVisible: true } && ring.Bars.Opacity < 0.01);
                if (ring == null) continue;
                said.Clear();
                PollAt(RingMid(ring)); Go();
                bool card = _playerCard.IsVisible && _playerCard.App == second && _playerCard.Track is { Title: "Film", Playing: false } && _hcSlider.IsVisible && _hcMore.IsVisible;
                click(RingMid(ring));
                check(how + "its card is a player, a click on the ring starts it and does not mute", card && said.SequenceEqual(new[] { PlayerCommand.Toggle }) && !second.Mute);
            }
            _others = new Dictionary<AudioApp, Track> { [second] = film.Toggled() };
            _settings.Hidden.Add(new HiddenApp { Key = second.PinKey, Name = second.Name }); settle();
            check("a paused second that is hidden stays hidden", _merged == main && Ring(second) == null);
            _settings.Hidden.Clear();
            Collapse(); Go(300); ShowPlayer(song.Toggled(), main); Go(300);
            check("both are paused: the wave runs along the folded handle all the same", WantedAct() == HandleAct.Wave);
            Expand(); Go(300);
            SecondsChecks(check);

            // the player is switched off in the settings: no marks at all
            _others = new Dictionary<AudioApp, Track> { [second] = film };
            bool shown = _settings.ShowPlayer; _settings.ShowPlayer = false; settle();
            check("two players, the player switched off: no ring has a mark", _items.All(i => !i.PlayBadge.IsVisible) && !PlaysIn(second));
            _settings.ShowPlayer = shown;
            _others = othersWas; _others.Clear(); _settings.Hidden.Clear();
            ShowPlayer(song, main); settle();
        }

        /// <summary>Which sessions get a player beside the first, in the order in which Windows reports them. Each new pair of sets is a fresh start of Hubby.</summary>
        static void SecondsChecks(Action<string, bool> check)
        {
            const Status on = Status.Playing, off = Status.Paused;
            HashSet<string> players = null, steered = null; string shown = null;
            void Start() => (players, steered, shown) = (new HashSet<string>(), new HashSet<string>(), null);
            // one look, as PlayerService takes it: who can be steered, who is the first, who comes beside it
            string Look(params (string Source, Status? Status, bool Steers)[] all)
            {
                PlayerService.Learn(steered, all.Select(x => (x.Source, x.Steers)).ToList());
                var may = all.Where(x => steered.Contains(x.Source)).ToList();
                int at = PlayerService.Choose(may.Select(x => (x.Source, x.Status == on)).ToList(), shown, _ => true);
                shown = at < 0 ? null : may[at].Source;
                return shown + "|" + string.Join(",", PlayerService.Seconds(players, steered, shown, all.Select(x => (x.Source, x.Status)).ToList()).Select(i => all[i].Source + (all[i].Status == on ? "+" : "-")));
            }
            const string S = "Spotify.exe", C = "Chrome";
            Start();
            check("sessions: Spotify plays, Chrome is paused since before the start: it is the second player", Look((C, off, true), (S, on, true)) == S + "|Chrome-");
            bool plays = Look((C, on, true), (S, on, true)) == S + "|Chrome+", again = Look((C, off, true), (S, on, true)) == S + "|Chrome-";
            check("sessions: it plays and is paused again: it stays the second", plays && again);
            Start();
            check("sessions: Hubby starts anew: it still is", Look((C, off, true), (S, on, true)) == S + "|Chrome-");
            check("sessions: both are paused: Spotify is the first, Chrome the second", Look((C, off, true), (S, off, true)) == S + "|Chrome-");
            check("sessions: Chrome plays, Spotify is paused: Spotify stays the first", Look((C, on, true), (S, off, true)) == S + "|Chrome+");
            check("sessions: its session is gone: no second player", Look((S, on, true)) == S + "|" && !players.Contains(C));
            check("sessions: nor for one that is closed, stopped or only open", new Status?[] { Status.Closed, Status.Stopped, Status.Opened, Status.Changing, null }.All(s => { Start(); return Look((C, s, true), (S, on, true)) == S + "|"; }));
            Start();
            bool before = Look((C, off, true), (S, on, true)) == S + "|Chrome-", between = Look((C, Status.Changing, false), (S, on, true)) == S + "|Chrome-", closed = Look((C, Status.Closed, true), (S, on, true)) == S + "|";
            check("sessions: between two tracks it stays, closed it goes", before && between && closed);
            Start();
            check("sessions: a paused app that takes no command stays an ordinary ring", Look((C, off, false), (S, on, true)) == S + "|");
            Start();
            check("sessions: a paused app does not take the first place from one that plays", Look((C, off, true), ("mpv.exe", on, true)) == "mpv.exe|Chrome-" && Look((C, off, true), ("mpv.exe", off, true)) == "mpv.exe|Chrome-" && Look((C, on, true), ("mpv.exe", off, true)) == "Chrome|mpv.exe-");
            Start();
            check("sessions: two of one app are one player, the one that plays", Look((C, off, true), (C, on, true), (S, on, true)) == S + "|Chrome+");
        }
    }
}
