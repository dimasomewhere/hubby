using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>The life of the folded handle: every few seconds a wave of light along its edge, whether anything plays or not. Its dot makes room
    /// for the wave and comes back after it. Between two waves nothing runs but one timer.</summary>
    public sealed partial class OverlayWindow
    {
        /// <summary>From one start to the next, and how long the light runs, in seconds.</summary>
        internal const double WavePeriod = 7, WaveRun = 2;
        /// <summary>The dot begins to go so long before the light, and is whole again so long after it.</summary>
        internal const double DotLead = 0.3, DotTail = 0.3;
        /// <summary>The whole of it, from the first change of the dot to the last.</summary>
        internal const double WaveAct = DotLead + WaveRun + DotTail;
        /// <summary>The first one comes soon after the panel has folded.</summary>
        const double WaveSoon = 0.35;
        /// <summary>The handle grows: the light is gone, and the dot back, in this time. Or it is switched off: a little slower.</summary>
        const double HaltMs = 150, WaveFadeMs = 280;
        /// <summary>A screen of 144 Hz needs no more pictures than this for something so small.</summary>
        const double HandleFps = 75;

        enum HandleAct { None, Wave }

        HandleLight _light;
        HandleAct _act, _planned;
        double _actTime, _actWait;       // seconds since it began; seconds until the planned one begins
        bool _actStops;
        double _dotAtStop;               // how much of the dot there was when it was stopped
        bool _handleRuns, _displayOff, _locked;
        internal bool HandleByHand;      // the self-test moves the time itself
        readonly Tween _actGain = new Tween(1);
        DispatcherTimer _handleTimer;
        // while a wave runs undisturbed it is seen in a small window of its own, see HandleFilm
        HandleFilm _film;
        DispatcherTimer _filmTimer;
        readonly System.Diagnostics.Stopwatch _filmClock = new System.Diagnostics.Stopwatch();
        bool _filming;
        string _filmLook;                // all the colours its pictures depend on
        double _filmSpent;               // seconds, for the measuring
        int _filmStays;                  // ticks it still covers the handle after the end, until that has been drawn
        TimeSpan? _handleFrame;
        double _handleOwed;

        void BuildHandle()
        {
            _root.Children.Add(_light = new HandleLight());
            HandleByHand = _test;
            _handleTimer = new DispatcherTimer();
            _handleTimer.Tick += (_, __) => { double waited = _handleTimer.Interval.TotalSeconds; _handleTimer.Stop(); StepHandle(waited + 0.001); };
            _filmTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000 / HandleFilm.Fps) };
            _filmTimer.Tick += (_, __) => FilmTick();
            Theme.Changed += _light.InvalidateVisual;
            Closed += (_, __) => { _handleTimer.Stop(); _filmTimer.Stop(); RunHandle(false); _film?.Dispose(); };
            if (_test) return;
            Microsoft.Win32.SessionSwitchEventHandler session = (_, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) _locked = true;
                else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) _locked = false;
                SettleHandle();
            }));
            Microsoft.Win32.SystemEvents.SessionSwitch += session;
            IntPtr asked = IntPtr.Zero;
            SourceInitialized += (_, __) => { var display = DisplayState; asked = RegisterPowerSettingNotification(new WindowInteropHelper(this).Handle, ref display, 0); };
            Closed += (_, __) => { Microsoft.Win32.SystemEvents.SessionSwitch -= session; if (asked != IntPtr.Zero) UnregisterPowerSettingNotification(asked); };
        }

        /// <summary>Windows tells when the display goes off and on (GUID_CONSOLE_DISPLAY_STATE).</summary>
        static readonly Guid DisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
        [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, int flags);
        [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr handle);

        void ReadDisplay(IntPtr told)
        {
            if (told == IntPtr.Zero || Marshal.PtrToStructure<Guid>(told) != DisplayState) return;
            _displayOff = Marshal.ReadInt32(told, 20) == 0;   // the setting, the length, the value
            SettleHandle();
        }

        /// <summary>The handle is folded, at rest and can be seen.</summary>
        bool HandleLives => !_expanded && !_dropOut && !_dropBody && !_displayOff && !_locked && IsVisible && _colW.Value < HandleW + 0.6 && _colH.Value < HandleH + 2;

        /// <summary>With music and in silence alike. Windows animations off: only the dot.</summary>
        HandleAct WantedAct() => HandleLives && _settings.WaveWithMusic && !Spring.Reduced ? HandleAct.Wave : HandleAct.None;

        /// <summary>Something changed: what runs goes on, fades or stops, and the next one is planned. Costs nothing when all is as it was.</summary>
        void SettleHandle()
        {
            if (_light == null) return;
            var want = WantedAct();
            if (_act != HandleAct.None)
            {
                if (_act == want || _actStops) return;
                bool filmed = _filming;
                StopFilm();
                (_actStops, _dotAtStop) = (true, DotAt(_actTime));
                if (filmed) ShowAct();
                // through glass both windows would be seen, one over the other: the small one goes as soon as the other has drawn
                if (filmed && Theme.Glass && _dotAtStop < 0.9) _filmStays = 1;
                _actGain.Go(0, HandleLives ? WaveFadeMs : HaltMs, curve: Curve.EaseInOut, always: true);
                RunHandle(true);
                return;
            }
            if (want == _planned) return;
            Plan(want, WaveSoon);
        }

        void Plan(HandleAct next, double wait)
        {
            (_planned, _actWait) = (next, wait);
            _handleTimer.Stop();
            if (next == HandleAct.None) return;
            if (HandleByHand) return;
            _handleTimer.Interval = TimeSpan.FromSeconds(wait);
            _handleTimer.Start();
        }

        void Begin()
        {
            (_act, _actTime, _actStops) = (_planned, 0, false);
            _planned = HandleAct.None;
            _actGain.Snap(1);
            _light.Shades = WaveShades();
            if (!StartFilm()) RunHandle(true);
        }

        /// <summary>The time of the handle goes on: the wait for the next one, or the one that runs.</summary>
        void StepHandle(double dt)
        {
            if (_act == HandleAct.None)
            {
                SettleHandle();
                if (_act != HandleAct.None || _planned == HandleAct.None || (_actWait -= dt) > 0) return;
                Begin();
                return;
            }
            _actTime += dt;
            bool fades = _actGain.Step(dt);
            if (_actStops ? !fades : _actTime >= WaveAct) { End(); return; }
            ShowAct();
        }

        /// <summary>How far the light is so many seconds after the act began, 0…1; -1: only the dot changes.</summary>
        internal static double WaveAt(double t) => t < DotLead || t >= DotLead + WaveRun ? -1 : (t - DotLead) / WaveRun;

        /// <summary>How much of the dot there is so many seconds after the act began: gone soon after the light has come, on its way back shortly before it goes.</summary>
        internal static double DotAt(double t) => t < WaveAct / 2 ? 1 - Ui.Smooth(t / DotFade) : Ui.Smooth((t - WaveAct + DotFade) / DotFade);
        const double DotFade = 0.5;

        /// <summary>Stopped, the dot comes back from what there was of it while the light fades.</summary>
        void ShowAct() => _light.Show(WaveAt(_actTime), _actStops ? 1 - (1 - _dotAtStop) * _actGain.Value : DotAt(_actTime), _actGain.Value);

        // ---- the small window

        bool StartFilm()
        {
            if (HandleByHand) return false;
            _film ??= new HandleFilm(new WindowInteropHelper(this).Handle);
            _filmClock.Restart();
            _filmLook = $"{Theme.Current} {Theme.Bg.Color} {Theme.HandleDot} " + string.Join(" ", _light.Shades);
            if (!ShowFilm()) return false;
            (_filming, _filmStays) = (true, 0);
            // the small window lies over the dot of the panel; only through glass it would be seen
            if (HidesDot) _light.Visibility = Visibility.Hidden;
            int nr = ++_filmNr;
            if (!_film.Play(WaveAct, _filmPlace.Value.At, Opacity, () => Dispatcher.BeginInvoke(new Action(() => { if (nr == _filmNr && _filming) FilmTick(); })))) _filmTimer.Start();
            return true;
        }

        bool HidesDot => _filming && Theme.Glass;
        int _filmNr;
        /// <summary>The light on the screen, in pixels, from the last look; at the left edge the panel is mirrored.</summary>
        (Rect At, bool Mirrored)? _filmPlace;

        bool ShowFilm()
        {
            if (_filmPlace == null)
            {
                Point a = _light.PointToScreen(new Point(0, 0)), b = _light.PointToScreen(new Point(HandleLight.W, HandleLight.H));
                _filmPlace = (new Rect(a, b), b.X < a.X);
            }
            var shades = _light.Shades;
            return _film.Show(_filmLook, _actTime, WaveAct,
                _filmPlace.Value.At, _filmPlace.Value.Mirrored, Opacity, (light, t) =>
                {
                    light.Shades = shades;
                    light.Show(WaveAt(t), DotAt(t), 1);
                    light.Covers = !Theme.Glass;
                });
        }

        void FilmTick()
        {
            if (!_filming)
            {
                if (--_filmStays > 0) return;
                _filmTimer.Stop();
                _film.Hide();
                return;
            }
            _actTime = _filmClock.Elapsed.TotalSeconds;
            double began = _actTime;
            if (_actTime >= WaveAct) { End(); return; }
            bool shown = ShowFilm();
            _filmSpent += _filmClock.Elapsed.TotalSeconds - began;
            if (shown) return;
            StopFilm();
            RunHandle(true);
        }

        /// <summary>The panel's window goes on with what the small one has shown.</summary>
        void StopFilm()
        {
            if (!_filming) return;
            _filming = false;
            _film.Halt();
            _filmNr++;
            _actTime = Math.Min(_filmClock.Elapsed.TotalSeconds, WaveAct);
            _filmStays = 3;
            _filmTimer.Start();
            _light.Visibility = Visibility.Visible;
        }

        void End()
        {
            StopFilm();
            bool whole = !_actStops;
            (_act, _actStops) = (HandleAct.None, false);
            _light.Show(-1, 1, 1);
            RunHandle(false);
            Plan(WantedAct(), whole ? WavePeriod - WaveAct : WaveSoon);
        }

        void RunHandle(bool on)
        {
            if (on == _handleRuns) return;
            _handleRuns = on;
            if (HandleByHand) return;
            (_handleFrame, _handleOwed) = (null, 0);
            if (on) CompositionTarget.Rendering += OnHandleFrame; else CompositionTarget.Rendering -= OnHandleFrame;
        }

        void OnHandleFrame(object sender, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (_handleFrame == t) return;
            _handleOwed += _handleFrame is TimeSpan before ? Math.Clamp((t - before).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
            _handleFrame = t;
            if (_handleOwed < 1 / HandleFps) return;
            double dt = _handleOwed;
            _handleOwed = 0;
            StepHandle(dt);
        }

        void PlaceHandle(double colW, double folded)
        {
            System.Windows.Controls.Canvas.SetLeft(_light, Edge - colW / 2 + HandleW / 2 - HandleLight.W);
            System.Windows.Controls.Canvas.SetTop(_light, _colCY.Value - HandleLight.H / 2);
            _filmPlace = null;   // it may have moved
            _light.Opacity = folded;
            _light.Visibility = folded > 0.005 && !HidesDot ? Visibility.Visible : Visibility.Hidden;
            _shape.Folded = folded;
        }

        // ------------------------------------------------------------------ the colour of the wave

        const double ColorSize = 24, ColorCheck = 14;   // as wide as the switches are high
        Action _syncColors;
        internal readonly List<(string Id, AGrid Spot, System.Windows.Shapes.Ellipse Circle, VectorIcon Check)> WaveSpots = new();
        AGrid _colorRow;

        /// <summary>"Тема": the themes, and under them what the folded handle does.</summary>
        FrameworkElement BuildThemePage((string ru, string en, Func<bool> on, Action pick)[] themes)
        {
            var handle = new System.Windows.Controls.StackPanel();
            AddToggle(handle, "Волна у края экрана", "Wave at the screen edge", () => _settings.WaveWithMusic, on => { _settings.WaveWithMusic = on; _syncColors(); });
            handle.Children.Add(Separator());
            handle.Children.Add(BuildColors());
            var schemes = ChoiceCell(themes.Select(i => ((Func<string>)(() => Loc.S(i.ru, i.en)), i.on, i.pick)).ToArray());
            return new System.Windows.Controls.Border
            {
                Background = Theme.Page, VerticalAlignment = VerticalAlignment.Stretch,
                Child = Ui.Scroll(new System.Windows.Controls.StackPanel { Background = Brushes.Transparent, Children =
                {
                    schemes,
                    Loc.Bind(BlockTitle("", schemes), "Ручка", "Handle"),
                    Cell(handle),
                    SectionFooter("Свет пробегает по свёрнутой полоске раз в 7 секунд, даже когда ничего не играет", "Light runs along the folded strip every 7 seconds, even when nothing is playing"),
                } }),
            };
        }

        /// <summary>The colours of the wave: circles in one row, a check in the chosen one. Each answers over a square as high as the row.</summary>
        AGrid BuildColors()
        {
            _colorRow = new AGrid { Height = CellRowH };
            // the circles at the ends begin and end where the titles and the switches do
            double wide = SectionW, side = (WaveColors.Length * (CellPadX + ColorSize / 2) - wide / 2) / (WaveColors.Length - 1);
            _colorRow.Margin = new Thickness(side, 0, side, 0);
            for (int i = 0; i < WaveColors.Length; i++)
            {
                var (id, ru, en, color) = WaveColors[i];
                _colorRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition());
                var size = new ScaleTransform(1, 1);
                var circle = new System.Windows.Shapes.Ellipse { Width = ColorSize, Height = ColorSize };
                var check = new VectorIcon(IconKind.Check, ColorCheck, Theme.Ink);
                foreach (FrameworkElement el in new FrameworkElement[] { circle, check }) (el.HorizontalAlignment, el.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
                var both = new System.Windows.Controls.Grid { Children = { circle, check }, RenderTransform = size, RenderTransformOrigin = new Point(0.5, 0.5) };
                var spot = new AGrid { Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand, Children = { both } };
                System.Windows.Controls.Grid.SetColumn(spot, i);
                Ui.Click(spot, () =>
                {
                    _settings.WaveColor = id;
                    Persist();
                    _syncColors();
                }, Ui.Lights(spot, l => size.ScaleX = size.ScaleY = l == Lighting.Rest ? 1 : l == Lighting.Hover ? 1.1 : 1.02, () => _settings.WaveWithMusic));
                var a = Access.Of(spot);
                a.Round = ColorSize + 2;
                a.Enabled = () => _settings.WaveWithMusic;
                a.Name = () => Loc.S("Цвет волны: ", "Wave color: ") + Loc.S(ru, en) + (_settings.WaveColor == id ? Loc.S(", выбрано", ", selected") : "");
                WaveSpots.Add((id, spot, circle, check));
                _colorRow.Children.Add(spot);
            }
            _syncColors = () =>
            {
                foreach (var (id, spot, circle, check) in WaveSpots)
                {
                    var own = WaveColors.First(c => c.Id == id).Color;
                    if (id == PlayerColor)
                    {
                        var shades = _playerCard.Backdrop.Recipe.Shades.Select(HandleLight.OnDark).ToArray();
                        var many = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                        for (int k = 0; k < shades.Length; k++) many.GradientStops.Add(new GradientStop(shades[k], 0.15 + 0.7 * k / (shades.Length - 1)));
                        many.Freeze();
                        circle.Fill = many;
                        own = shades[1];
                        circle.Stroke = Theme.HighContrast ? Theme.Text : null;
                    }
                    else
                    {
                        circle.Fill = new SolidColorBrush(own);
                        // a light circle on a light frame has a darker edge of its own colour
                        var edge = Theme.HighContrast ? Theme.Text.Color : Theme.Contrast(own, Theme.Cell.Color) < 3 && Theme.Current == 2 ? Theme.Visible(own) : own;
                        circle.Stroke = edge == own ? null : new SolidColorBrush(edge);
                    }
                    circle.StrokeThickness = 1;
                    check.Brush = new SolidColorBrush(Theme.Contrast(own, Colors.Black) >= Theme.Contrast(own, Colors.White) ? Colors.Black : Colors.White);
                    check.Visibility = _settings.WaveColor == id ? Visibility.Visible : Visibility.Hidden;
                }
                _colorRow.Opacity = _settings.WaveWithMusic ? 1 : 0.35;
                _colorRow.IsHitTestVisible = _settings.WaveWithMusic;
                if (_act == HandleAct.Wave) _light.Shades = WaveShades();
            };
            _syncColors();
            _resync.Add(_syncColors);
            Theme.Changed += _syncColors;
            return _colorRow;
        }


        internal const string PlayerColor = "player";
        /// <summary>The colours of the wave in the order of the circles in the settings; the last one, the gradient of the player, has none of its own.</summary>
        internal static readonly (string Id, string Ru, string En, Color Color)[] WaveColors =
        {
            ("white", "Белый", "White", Color.FromRgb(0xFF, 0xFF, 0xFF)), ("lime", "Лайм", "Lime", Color.FromRgb(0xD2, 0xFF, 0x30)),
            ("green", "Зелёный", "Green", Color.FromRgb(0x30, 0xD1, 0x58)), ("sky", "Голубой", "Light blue", Color.FromRgb(0x64, 0xD2, 0xFF)),
            ("blue", "Синий", "Blue", Color.FromRgb(0x42, 0x59, 0xFF)), ("violet", "Фиолетовый", "Violet", Color.FromRgb(0xBF, 0x5A, 0xF2)),
            ("pink", "Розовый", "Pink", Color.FromRgb(0xFF, 0x6F, 0xB5)), ("orange", "Оранжевый", "Orange", Color.FromRgb(0xFF, 0x9F, 0x0A)),
            (PlayerColor, "Градиент плеера", "Player gradient", default),
        };

        /// <summary>One colour, or those of the gradient behind the player: that of the cover, white without one.</summary>
        internal Color[] WaveShades()
        {
            if (_settings.WaveColor == PlayerColor && !Theme.HighContrast)
            {
                WearCover();
                return _mainTrack?.Cover == null ? new[] { HandleLight.Seen(Colors.White) } : _playerCard.Backdrop.Recipe.Shades.Select(HandleLight.Seen).ToArray();
            }
            var own = WaveColors.FirstOrDefault(c => c.Id == _settings.WaveColor && c.Id != PlayerColor);
            return new[] { HandleLight.Seen(own.Id == null ? Colors.White : own.Color) };
        }
    }

    /// <summary>What is drawn on the folded handle: its dot and the wave of light along its edge. Its middle is the middle of the handle,
    /// its right side the edge of the screen.</summary>
    sealed class HandleLight : FrameworkElement
    {
        public const double W = 14, H = 84;
        const double HandleW = 6, HandleH = 52;

        // the dot
        public const double DotR = 2;

        // the wave
        const double WaveHalf = 17;         // from its middle to where it is gone
        const double WaveWay = 42;          // its middle goes from this far above the handle's to this far below
        /// <summary>The light lies inside the handle: a bright line at its very edge and two wider, weaker ones that make it soft.</summary>
        static readonly (double Wide, double Share)[] Lines = { (4, 0.14), (2.4, 0.34), (1.3, 1) };
        const double EndsFrom = 17, EndsTo = 31;   // towards the ends of the handle the light fades to nothing
        const double SoftIn = 0.18;         // share of the run in which it comes, and goes
        const int Stops = 25;

        static readonly Geometry Outline = BuildOutline();   // before anything is drawn

        double _wave = -1, _dot = 1, _gain = 1;
        Color[] _shades = { Colors.White };
        public Color[] Shades { get => _shades; set { _shades = value; InvalidateVisual(); } }

        public HandleLight()
        {
            (Width, Height) = (W, H);
            IsHitTestVisible = false;
            UseLayoutRounding = false;
        }

        // for the self-test
        internal int Drawn { get; private set; }
        internal bool Waves => _wave >= 0;
        internal double Gain => _gain;
        internal double Dot => _dot;

        /// <param name="wave">0…1, how far the wave is; -1: none</param>
        /// <param name="dot">how much of the dot is seen, 0…1</param>
        /// <param name="gain">of the wave; 1: whole, 0: gone</param>
        public void Show(double wave, double dot, double gain)
        {
            if ((_wave, _dot, _gain) == (wave, dot, gain)) return;
            (_wave, _dot, _gain) = (wave, dot, gain);
            InvalidateVisual();
        }

        /// <summary>A colour on the handle: dark enough on a white one, light enough on the others.</summary>
        internal static Color Seen(Color c)
        {
            if (Theme.HighContrast) return c == Colors.White ? Theme.Text.Color : Theme.Visible(c);
            if (Theme.Current == 2) return c == Colors.White ? Theme.HandleDot : Theme.Visible(c);
            return Lighter(c, Theme.Glass ? Theme.HandleGlass : Color.FromRgb(0x1A, 0x1A, 0x1A));
        }

        /// <summary>A colour of the gradient as the circle in the settings shows it.</summary>
        internal static Color OnDark(Color c) => Lighter(c, Color.FromRgb(0x1A, 0x1A, 0x1A));

        static Color Lighter(Color c, Color ground)
        {
            var d = c;
            for (double k = 0; k < 1 && Theme.Contrast(d, ground) < 3; k += 0.02) d = Ui.Mix(c, Colors.White, k);
            return d;
        }

        // ---- the wave

        /// <summary>How bright the edge is at this height, counted from the middle of the handle.</summary>
        internal double Light(double y)
        {
            if (_wave < 0) return 0;
            double ends = 1 - Ui.Smooth((Math.Abs(y) - EndsFrom) / (EndsTo - EndsFrom));
            double u = Along(y);
            if (Math.Abs(u) >= 1) return 0;
            double bump = Math.Cos(u * Math.PI / 2);
            return bump * bump * ends * Ui.Smooth(_wave / SoftIn) * Ui.Smooth((1 - _wave) / SoftIn) * _gain;
        }

        /// <summary>Where this height is within the wave, -1…1 from its tail to its head.</summary>
        double Along(double y) => (y - (-WaveWay + 2 * WaveWay * (0.6 * _wave + 0.4 * Ui.Smooth(_wave)))) / WaveHalf;

        Color Shade(double y)
        {
            if (_shades.Length == 1) return _shades[0];
            double at = Math.Clamp((Along(y) + 1) / 2, 0, 1) * (_shades.Length - 1);
            int i = Math.Min((int)at, _shades.Length - 2);
            return Ui.Mix(_shades[i], _shades[i + 1], at - i);
        }

        Brush Lit(double share)
        {
            var stops = new GradientStopCollection(Stops);
            for (int i = 0; i < Stops; i++)
            {
                double at = i / (Stops - 1.0), y = (at * 2 - 1) * EndsTo;
                var c = Shade(y);
                c.A = (byte)Math.Round(255 * Math.Clamp(Light(y) * share, 0, 1));
                stops.Add(new GradientStop(c, at));
            }
            var brush = new LinearGradientBrush(stops, new Point(0, H / 2 - EndsTo), new Point(0, H / 2 + EndsTo)) { MappingMode = BrushMappingMode.Absolute };
            brush.Freeze();
            return brush;
        }

        // ---- drawing

        /// <summary>In the small window: the dot of the panel is painted over. Glass is see-through, there the panel hides its own.</summary>
        internal bool Covers;

        protected override void OnRender(DrawingContext dc)
        {
            Drawn++;
            Paint(dc);
        }

        internal void Paint(DrawingContext dc)
        {
            if (Covers) dc.DrawRectangle(Theme.Bg, null, new Rect(W - HandleW + 0.5, H / 2 - DotR - 0.5, HandleW, 2 * DotR + 1));
            if (_wave >= 0)
            {
                dc.PushClip(Outline);
                foreach (var (wide, share) in Lines) dc.DrawGeometry(null, new Pen(Lit(share), 2 * wide), Outline);
                dc.Pop();
            }
            var ink = Theme.HandleDot;
            ink.A = (byte)Math.Round(255 * Math.Clamp(_dot, 0, 1));
            if (ink.A > 0) dc.DrawEllipse(new SolidColorBrush(ink), null, new Point(W - HandleW / 2, H / 2), DotR, DotR);
        }

        /// <summary>The folded handle as one outline.</summary>
        static Geometry BuildOutline()
        {
            // it goes on past the edge of the screen: no light along that side
            Geometry all = new RectangleGeometry(new Rect(W, H / 2 - HandleH / 2 - 4, 20, HandleH + 8));
            foreach (var piece in LiquidShape.Handle(W, H / 2, HandleW, HandleH)) all = Geometry.Combine(all, piece, GeometryCombineMode.Union, null, 0.01, ToleranceType.Absolute);
            all.Freeze();
            return all;
        }
    }
}
