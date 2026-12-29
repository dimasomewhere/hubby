using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>What happens outside while the panel is open: the sound goes to another output, apps come, go and begin to play, devices and
        /// monitors are connected. The panel follows without being closed, and what is under the pointer stays there.</summary>
        void LiveChecks(Action<string, bool> check, AudioApp first, AudioApp second, Action<int> run, Action settle, Action<Point> rightClick)
        {
            string main = first.Key, other = second.Key;
            static Track Of(string source, string title, bool playing) => new Track { Source = source, Title = title, Artist = "A", Playing = playing };
            Track song = Of("s", "Song", true), film = Of("f", "Film", false);
            var all = _audio.AllApps.ToArray();
            string third = all.First(a => !a.IsSystem && a.Key != main && a.Key != other).Key;
            AudioApp App(string key) => key == "master" ? _audio.Master : _audio.AllApps.FirstOrDefault(a => a.Key == key);
            RingItem Ring(string key) => _items.FirstOrDefault(i => !i.Removing && i.App.Key == key);
            double Y(RingItem it) => _colCY.Value - _colH.Value / 2 + it.Offset.Value;
            Point At(RingItem it) => new Point(Edge - Dim.ColW / 2, Y(it));
            var t0 = DateTime.Now.AddHours(1);
            double clock = 0;
            Track plays = song; Track[] also = { film };
            _testPlays = () => (plays, also);
            _audio.TestSource = s => App(s == "s" ? main : s == "f" ? other : third);
            void Look(double later, bool moved, params AudioApp[] found) { _audio.TestLook(t0.AddSeconds(clock += later), moved, found); AudioTick(); }
            AudioApp[] Without(params string[] gone) => all.Where(a => !gone.Contains(a.Key)).ToArray();
            void Go(int frames = 200) { run(frames); UpdateLayout(); }
            void Point_(RingItem it) { PollAt(At(it)); Go(); PollAt(At(it)); }
            void Away() { SetHovered(null); PollAt(new Point(Edge - 900, 5)); _leaveAt = null; Go(); }

            // how far the ring under the pointer moves from here on, frame by frame, and whether the card ever leaves
            double worst = 0, from = 0; string watched = null; int closed = 0; Point pointer = default;
            void Watch(string key) { UpdateLayout(); (watched, from, worst, closed) = (key, Y(Ring(key)), 0, 0); PollAt(pointer = At(Ring(key))); }
            void Seen(int frames = 120)
            {
                for (int i = 0; i < frames; i++)
                {
                    run(1);
                    if (i % 4 == 0) PollAt(pointer);   // it rests
                    worst = Math.Max(worst, Ring(watched) is RingItem r ? Math.Abs(Y(r) - from) : 999);
                    if (_hovered?.App.Key != watched || _cardW.Value < 60) closed++;
                }
                UpdateLayout();
            }
            bool AtEnd() => Math.Abs(_colCY.Value + _colH.Value / 2 - (WinH - 10)) < 0.1 || Math.Abs(_colCY.Value - _colH.Value / 2 - 10) < 0.1;
            // only the end of the screen may push the ring away, and then its card stays with it
            bool Stood() => (worst < 0.1 || AtEnd()) && closed == 0;
            bool Whole() => _items.Count(i => !i.Removing) == _items.Select(i => i.App.Key).Distinct().Count() && _items.Where(i => !i.Removing).All(i => App(i.App.Key) == i.App || i.App.IsMic)
                            && _colCY.Value - _colH.Value / 2 > 9.9 && _colCY.Value + _colH.Value / 2 < WinH - 9.9 && _cardTop.Value > 9.9 && _cardBottom.Value < WinH - 9.9;
            bool Player(string key) => Ring(key) is RingItem r && _merged == r.App && r.PlayBadge.IsVisible && !_playerCard.Button.IsVisible && Math.Abs(r.Offset.Value - _playerOff.Value) < 0.1;
            bool One() => Whole() && Player(main) && Ring(other) is { PlayBadge.IsVisible: true };
            bool HasMenu(string key, string title) => _hovered == Ring(key) && _cardApp == App(key) && _hcMore.IsVisible && _playerCard.IsVisible && _playerCard.Track?.Title == title;
            void Fresh() { (plays, also) = (song, new[] { film }); _menuOpen = _deviceListOpen = false; Away(); Look(10, false, all); settle(); Look(10, false, all); settle(); }

            bool wasLeft = _settings.LeftEdge; string spoke = Loc.Lang;
            var outs = _audio.TestOutputs; var watchedMonitors = _testMonitors;
            foreach (var (left, tongue) in new[] { (false, spoke), (true, spoke), (false, "ar"), (true, "ja") })
            {
                string side = $"open panel, {(left ? "left" : "right")} edge, {tongue}: ";
                void Check(string what, bool ok) => check(side + what, ok);
                Loc.Set(tongue); _settings.LeftEdge = left; Placement(); Fresh();
                Check("both apps are players", One());

                // ---- another output ----
                Point_(Ring("master")); ToggleDeviceList(); Go();
                Watch("master"); Look(5, true, all); Seen();
                Check($"another output under the open list of outputs: Spotify stays one button, the list stays open ({worst:0.0} px)", One() && Stood() && _deviceListOpen);
                Look(5, true, all); Seen();
                Check($"and back again ({worst:0.0} px)", One() && Stood() && _deviceListOpen);
                _deviceListOpen = false; Go();
                Point_(Ring(main)); Watch(main); Look(5, true, all); Seen();
                Check($"another output under the card of the player: it keeps its dots ({worst:0.0} px)", One() && Stood() && HasMenu(main, "Song"));
                rightClick(At(Ring(main))); Go();
                bool open = _menuOpen && _hcHide.IsVisible;
                Watch(main); Look(5, true, all); Seen();
                Check($"its open menu stays ({worst:0.0} px)", open && One() && Stood() && _menuOpen && _hcHide.IsVisible && HasMenu(main, "Song"));
                Look(5, true, Without(main, other)); Seen(40); Look(1, false, Without(main, other)); Seen(40); Look(1, false, all); Seen();
                Check($"also with two seconds in which no app has sound ({worst:0.0} px)", One() && Stood() && _menuOpen && HasMenu(main, "Song"));
                // the output is chosen for the app alone: that of Windows stays, only its own sound is away for a moment
                var same = App(main); _audio.TestRuns = new HashSet<string> { main };
                Look(5, false, all); Watch(main); Look(1, false, Without(main)); Seen(40); Look(1, false, Without(main)); Seen(40); Look(1, false, all); Seen();
                Check($"another output for this app alone: it stays the same, with its menu ({worst:0.0} px)", same == App(main) && One() && Stood() && _menuOpen && HasMenu(main, "Song"));
                _menuOpen = false; Go(); Look(5, false, Without(main)); Look(4, false, Without(main)); bool left3 = App(main) == null;
                _audio.TestRuns = null; Look(5, false, all); Go();
                Check("without sound for longer it goes", left3 && One());
                Go();
                Point_(Ring(other)); Watch(other); Look(5, true, Without(other)); Seen(40); Look(1, false, all); Seen();
                Check($"the second player keeps its card ({worst:0.0} px)", One() && Stood() && HasMenu(other, "Film"));
                var held = _cardApp; Look(5, true, all); held.SetVolume(0.6, true);
                Check("a volume that is being changed goes on with the same app", held == App(other) && Math.Abs(App(other).Volume - 0.6) < 0.001);

                // ---- apps come and go ----
                Fresh(); Point_(Ring(third)); Watch(third); Look(10, false, Without(main)); Seen();
                bool alone = Ring(main) == null && _merged == null && Whole();
                Check($"an app is closed: its ring goes, the one under the pointer stays ({worst:0.0} px)", alone && Stood());
                Watch(third); Look(5, false, all); Seen();
                Check($"it is opened again: it is the player at once ({worst:0.0} px)", One() && Stood());
                Watch(third); Look(5, false, Without(other)); Seen(); bool less = Ring(other) == null; Look(5, false, all); Seen();
                Check($"the same with another one above or below ({worst:0.0} px)", less && One() && Stood());
                double column = _colH.Value; string brought = "exe:new";
                Watch(third); Look(5, false, all.Append(new AudioApp { Key = brought, PinKey = "new.exe", Name = "New", FirstSeen = DateTime.Now.AddMinutes(1), Volume = 1 }).ToArray()); Seen();
                Check($"a new app: its ring comes, the one under the pointer stays ({worst:0.0} px)", Ring(brought) != null && Whole() && Stood() && _colH.Value > column + 40);
                Watch(third); Look(5, false, all); Seen();
                Check($"and goes again ({worst:0.0} px)", Ring(brought) == null && Whole() && Stood() && Math.Abs(_colH.Value - column) < 0.1);
                Away();
                Check("once the pointer is away the column stands in its usual place", Math.Abs(_colCY.Value + _colH.Value / 2 - Math.Min(ColumnBottom(), WinH - 10)) < 0.1 && _shift == 0);

                // the pointer is on the player whose app is closed
                Look(10, false, Without(main)); Go(); double playerY = _colCY.Value - _colH.Value / 2 + _playerOff.Value;
                PollAt(new Point(Edge - Dim.ColW / 2, playerY)); Go();
                bool own = _extra == Extra.Player && _merged == null;
                Look(5, false, all); Go();
                Check($"the card of the lone player becomes that of its app, with the dots ({Y(Ring(main)) - playerY:0.0} px)", own && One() && HasMenu(main, "Song") && _extra == Extra.None && Math.Abs(Y(Ring(main)) - playerY) < 0.1);

                // ---- the player goes to another app ----
                Fresh(); (plays, also) = (null, Array.Empty<Track>()); Look(5, false, all); Go(); Look(5, false, all); settle();
                bool none = _merged == null && Ring(main) is { PlayBadge.IsVisible: false } && _playerCard.Button.IsVisible;
                Point_(Ring(main)); Watch(main); plays = song; Look(5, false, all); Seen();
                Check($"an app that begins to play under its open card becomes the player there ({worst:0.0} px)", none && Whole() && Player(main) && Stood() && HasMenu(main, "Song"));
                Watch(main); plays = null; Look(5, false, all); Seen();
                Check($"and an ordinary ring when it ends ({worst:0.0} px)", _merged == null && Stood() && _hovered == Ring(main) && _hcMore.IsVisible && _playerCard.Button.IsVisible);
                Point_(Ring(third)); Watch(third); plays = song; Look(5, false, all); Seen();
                Check($"another app begins to play: its ring is the player while a card is open ({worst:0.0} px)", Whole() && Player(main) && Stood());
                also = new[] { film }; Watch(third); Look(5, false, all); Seen();
                Check($"a second player comes ({worst:0.0} px)", One() && Stood());
                also = Array.Empty<Track>(); Look(5, false, all); Seen();
                Check($"and goes ({worst:0.0} px)", Player(main) && Ring(other) is { PlayBadge.IsVisible: false } && Stood());

                // ---- held: it waits and comes right after ----
                rightClick(At(Ring(third))); Go(); double menuTop = _cardTop.Value; bool menu = _menuOpen;
                Watch(third); (plays, also) = (Of("f", "Film", true), new[] { Of("s", "Song", false) }); Look(5, false, Without("system")); Seen();
                bool waits = menu && _menuOpen && _merged == App(main) && Math.Abs(_cardTop.Value - menuTop) < 0.1 && _owed;
                plays = Of("s", "Next", true); also = Array.Empty<Track>(); AudioTick(); Seen(10);
                Check("under an open menu the next song of the same app is shown all the same", _mainTrack?.Title == "Next" && _menuOpen);
                (plays, also) = (Of("f", "Film", true), new[] { Of("s", "Song", false) }); AudioTick(); Seen(10);
                _menuOpen = false; Seen();
                Check($"under an open menu nothing changes places; right after it everything is as it is now ({worst:0.0} px)", waits && Whole() && Player(other) && Ring(main) is { PlayBadge.IsVisible: true } && Stood() && !_owed);
                _dragItem = Ring(third); (plays, also) = (song, new[] { film }); Look(5, false, Without(main)); Look(5, false, all); Seen(40);
                bool pressed = _merged == App(other) && _owed;
                _dragItem = null; Seen();
                Check($"the same while a ring is held ({worst:0.0} px)", pressed && One() && Stood());

                // ---- hidden and brought back ----
                Point_(Ring(third)); Watch(third); _settings.Hidden.Add(new HiddenApp { Key = App(other).PinKey, Name = "x" }); Look(1, false, all); Seen();
                bool hidden = Ring(other) == null; Unhide(App(other).PinKey); Look(1, false, all); Seen();
                Check($"an app that is hidden goes, brought back it comes ({worst:0.0} px)", hidden && One() && Stood());

                // ---- lists of devices ----
                List<AudioService.OutputDevice> Outs(int n, int chosen) => Enumerable.Range(0, n).Select(k => new AudioService.OutputDevice { Id = "o" + k, Name = "Output " + k, IsDefault = k == chosen }).ToList();
                _audio.TestOutputs = Outs(40, 0); Point_(Ring("master")); ToggleDeviceList(); Go();
                _deviceScroll.ScrollToVerticalOffset(60); UpdateLayout(); double scrolled = _deviceScroll.VerticalOffset;
                _audio.TestOutputs = Outs(41, 1); RefreshDeviceList(); Go();
                Check($"a device comes: the open list has it and stays where it is scrolled to ({scrolled:0} and {_deviceScroll.VerticalOffset:0})", _deviceListOpen && _hcDevices.Children.Count == 41 && scrolled > 30 && Math.Abs(_deviceScroll.VerticalOffset - scrolled) < 1);
                _dragItem = Ring("master"); var row = _hcDevices.Children[2]; _audio.TestOutputs = Outs(38, 1); RefreshDeviceList(); Go(5); bool stays = _hcDevices.Children.Contains(row);
                _dragItem = null; Go();
                Check("while a row is pressed it waits", stays && _hcDevices.Children.Count == 38);
                _deviceListOpen = false; Go();
                Point_(Ring(third)); rightClick(At(Ring(third))); Go(); if (!_menuOpen) { _menuOpen = true; Go(); }
                _broughtAt = null; ToggleRoutes(); Go(); int routes = _hcRoutes.Children.Count;
                _audio.TestOutputs = Outs(4, 1); RefreshDeviceList(); Go();
                Check($"so has the list of outputs for one app ({routes} and {_hcRoutes.Children.Count} rows)", _routeOpen && _menuOpen && routes == 39 && _hcRoutes.Children.Count == 5);
                _audio.TestOutputs = outs; _routeOpen = _menuOpen = false; SetHovered(null); Go();

                // ---- the big windows ----
                Fresh(); OpenPanel(Big.Mixer); Go();
                Look(5, false, Without(third)); Go(); bool mixed = !_mixer.Apps.Contains(all.First(a => a.Key == third)) && _mixer.Apps.All(a => a.Key != third);
                Look(5, false, all); Go(); bool again = _mixer.Apps.Any(a => a.Key == third);
                Look(5, true, all); Go();
                Check("the mixer: an app goes and comes, another output changes nothing", mixed && again && _mixer.Apps.Count() == _audio.MixerApps().Count && _big == Big.Mixer);
                _dragItem = Ring("master") ?? _items[0]; Look(5, false, Without(third)); Go(10); bool rows = _mixer.Apps.Any(a => a.Key == third); _dragItem = null; Go();
                Check("a row of the mixer waits while something is held", rows && _mixer.Apps.All(a => a.Key != third));
                Look(5, false, all); OpenPanel(Big.None); Go();
                Check("after it the column is as it was", One());

                var charge = _testBatteries;
                OpenPanel(Big.Devices); Go();
                _testBatteries = SampleDevices().Take(2).ToList(); RefreshBatteries(); Go(); int two = _devicesPanel.Count;
                _testBatteries = SampleDevices(); RefreshBatteries(); Go();
                Check("the devices: one that comes has its row", two == 2 && _devicesPanel.Count == SampleDevices().Count);
                _testBatteries = charge; OpenPanel(Big.None); Go();

                OpenPanel(Big.Settings); Go();
                System.Drawing.Rectangle Area(int k) => new System.Drawing.Rectangle(k * 1920, 0, 1920, 1040);
                _testMonitors = new List<(string, System.Drawing.Rectangle, bool)> { (@"\\.\DISPLAY1", Area(0), true) };
                FillMonitors(); PushPage(_placePage, "Расположение", "Position", false); Go(); int single = _monitorHost.Children.Count;
                _testMonitors = new List<(string, System.Drawing.Rectangle, bool)> { (@"\\.\DISPLAY1", Area(0), true), (@"\\.\DISPLAY2", Area(1), false) };
                AudioTick(); Go(); int both = _monitorHost.Children.Count;
                _testMonitors = _testMonitors.Take(1).ToList(); AudioTick(); Go();
                Check("the settings: a monitor that is connected is on the open page", single == 0 && both == 2 && _monitorHost.Children.Count == 0 && _subPage == _placePage);
                _testMonitors = watchedMonitors; PopPage(false); FillBrowsers(); PushPage(_playerPage, "Плеер", "Player", false); Go();
                int Choices() => ((Panel)((Border)_browserHost.Children[0]).Child).Children.OfType<ABorder>().Count();
                int had = Choices(); _testBrowsers = Browsers().Append(("new.exe", "New browser")).ToList(); _browsersAt = default; AudioTick(); Go(); int more = Choices();
                _testBrowsers = null; _browsersAt = default; AudioTick(); Go();
                Check("a new browser is in the open list of the player", had == 3 && more == 4 && Choices() == 3 && _subPage == _playerPage);
                OpenPanel(Big.None); Go();
            }

            // nothing outside changes: the looks move nothing and make nothing anew
            Fresh(); Point_(Ring(third)); Watch(third);
            var made = _items.ToList(); var cards = _hcRoutes.Children.Cast<UIElement>().ToList();
            for (int i = 0; i < 20; i++) { Look(1, false, all); Seen(5); }
            check($"open panel: twenty looks without news change nothing ({worst:0.00} px)", Stood() && worst < 0.001 && made.SequenceEqual(_items) && cards.SequenceEqual(_hcRoutes.Children.Cast<UIElement>()) && !_owed);

            Loc.Set(spoke); _settings.LeftEdge = wasLeft; Placement();
            _testPlays = null; _audio.TestSource = null; Away();
            foreach (var a in all) a.CanPlay = true;
            _audio.TestApps(all);   // the ones the other checks know
            _solo.End(all); settle();
        }
    }
}
