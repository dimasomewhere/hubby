using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>One line of text. If it is too long for its place it waits, slowly runs to the left until it comes
    /// round again, and waits. With Windows animations off it is cut with "…" instead.</summary>
    sealed class Marquee : Canvas
    {
        const double Speed = 14, Pause = 2, HoverPause = 0.4, Space = 36, Fade = 8;

        readonly double _length;
        readonly TextBlock _a, _b;
        readonly TranslateTransform _x = new TranslateTransform();
        readonly GradientStop _left = new GradientStop(Colors.Black, 0);
        double _time, _pause = Pause;
        readonly bool _onHover;
        bool _hot, _ran;
        Tween _rewind;   // the pointer has left: the text glides back to its start

        public string Text { get; }
        public bool Runs => _length > Width && !Spring.Reduced;
        double Loop => _length + Space;
        public double Offset => _rewind?.Value ?? Math.Max(0, _time - _pause) * Speed;

        /// <summary>Runs all the time.</summary>
        public Marquee(string text, double size, FontWeight weight, Brush brush, double width)
            : this(() => Ui.T(text, size, brush, weight), width, 24, t => Ui.CapTop(t, 12), false) { }

        /// <summary>Runs only while the pointer is on it (<see cref="Hot"/>).</summary>
        public Marquee(Func<TextBlock> line, double width, double height)
            : this(line, width, height, t => (height - t.DesiredSize.Height) / 2, true) { }

        Marquee(Func<TextBlock> line, double width, double height, Func<TextBlock, double> top, bool onHover)
        {
            _onHover = onHover;
            Width = width;
            Height = height;
            ClipToBounds = true;
            IsHitTestVisible = false;
            TextBlock Line()
            {
                var t = line();
                t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                SetTop(t, top(t));
                Children.Add(t);
                return t;
            }
            _a = Line();
            Text = _a.Text;
            _length = Math.Ceiling(_a.DesiredSize.Width);
            if (!Runs) { _a.Width = width; return; }
            _a.TextTrimming = TextTrimming.None;
            _a.RenderTransform = _x;
            _b = Line();
            _b.TextTrimming = TextTrimming.None;
            _b.RenderTransform = _x;
            SetLeft(_b, Loop);
            // the ends dissolve; the left one only while text is leaving there
            OpacityMask = new LinearGradientBrush(new GradientStopCollection
            {
                _left, new GradientStop(Colors.Black, Fade / width), new GradientStop(Colors.Black, 1 - Fade / width), new GradientStop(Colors.Transparent, 1),
            }, 0) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(width, 0) };
        }

        public void Restart() { _time = 0; Paint(); }

        /// <summary>For a mirrored list: the letters still run to the left, a text that fits stands at the right.</summary>
        public void AlignRight()
        {
            FlowDirection = FlowDirection.LeftToRight;
            if (!Runs) _a.TextAlignment = TextAlignment.Right;
        }

        /// <summary>The pointer is on the text.</summary>
        public bool Hot { set => _hot = value; }

        /// <returns>true if the text has moved.</returns>
        public bool Step(double dt, bool focused = false)
        {
            if (_b == null) return false;
            double old = Offset;
            bool run = !_onHover || _hot || focused;
            if (run && !_ran && _onHover)
            {
                // from the start, or on from where it was gliding back
                _pause = HoverPause;
                _time = _rewind == null ? 0 : _pause + old / Speed;
                _rewind = null;
            }
            else if (!run && _ran && old > 0)
            {
                _rewind = new Tween(old);
                _rewind.Go(old > Loop / 2 ? Loop : 0, 300, curve: Curve.EaseInOut);   // the nearer end; both look the same
            }
            _ran = run;
            if (run)
            {
                _time += dt;
                if (Offset >= Loop) { _time = 0; _pause = Pause; }
            }
            else if (_rewind == null || !_rewind.Step(dt)) { _rewind = null; _time = 0; }
            if (Offset == old) return false;
            Paint();
            return true;
        }

        void Paint()
        {
            if (_b == null) return;
            _x.X = -Offset;
            double a = Math.Clamp(Math.Min(Offset / Fade, (Loop - Offset) / Fade), 0, 1);
            _left.Color = Color.FromArgb((byte)(255 * (1 - a)), 0, 0, 0);
        }
    }

    /// <summary>Bars that dance while something plays. Two waves of their own per bar, so the movement never
    /// visibly repeats.</summary>
    public sealed class DancingBars : FrameworkElement
    {
        double _wave, _sinceDrawn;
        readonly int _count;
        readonly double _bar, _pitch, _low, _more;
        readonly Brush _brush;

        /// <param name="low">the least height of a bar</param>
        /// <param name="more">how much higher it gets</param>
        public DancingBars(int count, double bar, double pitch, double low, double more, double size, Brush brush)
        {
            (_count, _bar, _pitch, _low, _more, _brush) = (count, bar, pitch, low, more, brush);
            Width = Height = size;
            IsHitTestVisible = false;
        }

        /// <summary>For the self-test: how far the bars have danced.</summary>
        internal double Wave => _wave;

        public void Run(double dt)
        {
            _wave += dt;
            _sinceDrawn += dt;
            if (_sinceDrawn < 1 / 31.0) return;   // 30 times a second is enough
            _sinceDrawn = 0;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double mid = Width / 2, left = mid - ((_count - 1) * _pitch + _bar) / 2;
            for (int i = 0; i < _count; i++)
            {
                double v = 0.5 + 0.3 * Math.Sin(_wave * (5.1 + 0.9 * i) + i * 2.1) + 0.2 * Math.Sin(_wave * (8.3 - 1.1 * i) + i * 1.3);
                double h = _low + _more * v;
                dc.DrawRoundedRectangle(_brush, null, new Rect(left + _pitch * i, mid - h / 2, _bar, h), _bar / 2, _bar / 2);
            }
        }
    }

    /// <summary>
    /// The player inside the card that flows out of the play button: the track, back / play / forward and the volume
    /// of the app it comes from (the same volume as on that app's ring). Also owns the round button in the column.
    /// </summary>
    sealed class PlayerCard : Canvas
    {
        // What the eye sees is spaced by CardInside: icon – button – slider line. The line (4) sits in the middle of its taller
        // row. The same margin, CardEdge, on the left, above the icon and under the line, as on the small card.
        const double Icon = 28, PlayD = 38, Side = 34, SideStep = 54, SliderH = 22;
        /// <summary>The cover of a track is larger than an icon; its card is taller by the difference.</summary>
        const double CoverSize = 36, CoverMore = CoverSize - Icon;
        /// <summary>How much wider the padding on the side of the rounded end is.</summary>
        public const double PadMore = Pad - PadR;
        const double Pad = Dim.CardEdge, PadR = Dim.G, TextW = CardW - Pad - Icon - Dim.Gap - PadR;   // beside an icon
        const double MidX = (Pad + CardW - PadR) / 2, MidY = Pad + Icon + Dim.CardInside + PlayD / 2;
        const double SliderY = MidY + PlayD / 2 + Dim.CardInside - (SliderH - 4) / 2;   // top of the slider's row
        public const double CardW = 244, CardH = SliderY + SliderH + Pad - (SliderH - 4) / 2;   // 150

        /// <summary>The two lines about a track beside the icon of its app.</summary>
        sealed class Info : Canvas
        {
            readonly List<Marquee> _lines = new List<Marquee>();
            readonly double _left;   // width of the picture
            readonly double _less;

            /// <param name="less">room kept free at the right</param>
            public Info(Track track, AudioApp app, double less)
            {
                IsHitTestVisible = false;
                _less = less;
                if (track == null)
                {
                    var none = Ui.T(Loc.S("Ничего не играет", "Nothing is playing"), Ui.FsHeading, Theme.Text2, Ui.Strong);
                    none.Width = CardW - Pad - PadR;
                    none.TextAlignment = TextAlignment.Center;
                    SetLeft(none, Pad);
                    SetTop(none, Ui.CapTop(none, Pad + Icon / 2));
                    Children.Add(none);
                    return;
                }
                bool cover = track.Cover != null;
                _left = cover ? CoverSize : Icon;
                FrameworkElement icon = cover ? CoverWith(track.Cover, app?.VisibleIcon)
                                      : app?.VisibleIcon != null ? Ui.Picture(app.VisibleIcon, Icon)
                                      : new VectorIcon(IconKind.MusicNote, 22, Theme.Ink) { Margin = new Thickness(3) };
                SetLeft(icon, Pad);
                SetTop(icon, Pad);
                Children.Add(icon);
                string source = app?.Name ?? System.IO.Path.GetFileNameWithoutExtension(track.Source);
                string first = track.Title.Length > 0 ? track.Title : source;
                string second = track.Artist.Length > 0 ? track.Artist : first == source ? "" : source;
                double mid = Pad + _left / 2;
                Line(first, Ui.FsHeading, Ui.Strong, Theme.Text, second == "" ? mid : mid - 9);   // both lines stay within the height of the icon
                if (second != "") Line(second, Ui.FsFootnote, FontWeights.Normal, Theme.ArtText2, mid + 9);
            }

            /// <summary>The cover with the icon of its app in the corner. The gap around the icon is cut out of the cover, so
            /// it is right on every theme, glass too.</summary>
            static FrameworkElement CoverWith(ImageSource cover, ImageSource app)
            {
                const double Badge = 14, Over = 3, Ring = 2, R = 8;
                var root = new Canvas { Width = CoverSize, Height = CoverSize };
                Geometry shape = new RectangleGeometry(new Rect(0, 0, CoverSize, CoverSize), R, R);
                double c = CoverSize + Over - Badge / 2;
                if (app != null) shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape, new EllipseGeometry(new Point(c, c), Badge / 2 + Ring, Badge / 2 + Ring));
                var picture = new Grid { Width = CoverSize, Height = CoverSize, Clip = shape };
                picture.Children.Add(Ui.Picture(cover, CoverSize));
                // a white cover keeps its edge on a white card, a black one on a black card
                picture.Children.Add(new Border { BorderThickness = new Thickness(1), BorderBrush = Theme.Ink, Opacity = 0.12, CornerRadius = new CornerRadius(R) });
                root.Children.Add(picture);
                if (app == null) return root;
                var badge = Ui.Picture(app, Badge);
                SetLeft(badge, c - Badge / 2);
                SetTop(badge, c - Badge / 2);
                root.Children.Add(badge);
                return root;
            }

            void Line(string s, double size, FontWeight weight, Brush brush, double midY)
            {
                var m = new Marquee(s, size, weight, brush, TextW + Icon - _left - _less);
                SetLeft(m, Pad + _left + Dim.Gap);
                SetTop(m, midY - m.Height / 2);
                Children.Add(m);
                _lines.Add(m);
            }

            public void Restart() { foreach (var m in _lines) m.Restart(); }
            public bool Step(double dt) { bool moved = false; foreach (var m in _lines) moved |= m.Step(dt); return moved; }
        }

        /// <summary>A round button: the symbol lights up and may grow under the pointer, the whole shrinks a little while pressed.</summary>
        sealed class Btn
        {
            public readonly Grid Root;
            public readonly Tween Hover = new Tween(0), Press = new Tween(0);
            readonly ScaleTransform _scale = new ScaleTransform(1, 1);
            /// <summary>How much it grows under the pointer.</summary>
            public double Grow;

            public Btn(double size, double reach, double cx, Action click, Func<bool> enabled, Action<Lighting> paint = null)
            {
                // a little more room to hit than is drawn
                Root = new AGrid { Width = size + 2 * reach, Height = size + 2 * reach, Background = Brushes.Transparent, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _scale };
                SetLeft(Root, cx - size / 2 - reach);
                SetTop(Root, MidY - size / 2 - reach);
                Root.MouseEnter += (_, __) => Hover.Go(1, 180, always: true);
                Root.MouseLeave += (_, __) => Hover.Go(0, 260, always: true);
                Access.Add(Root).Enabled = enabled;
                Access.Of(Root).Round = size;
                var lights = paint == null ? null : Ui.Lights(Root, paint, enabled);
                Ui.Click(Root, () => { if (enabled()) click(); }, down =>
                {
                    if (!down || enabled()) Press.Go(down ? 1 : 0, down ? 90 : 200);
                    lights?.Invoke(down);
                });
            }

            /// <summary>The pointer becomes a hand only where a click does something.</summary>
            public bool Active { set { Root.Cursor = value ? Cursors.Hand : null; } }

            public bool Step(double dt)
            {
                bool moving = Hover.Step(dt) | Press.Step(dt);
                _scale.ScaleX = _scale.ScaleY = (1 + (Spring.Reduced ? 0 : Grow * Hover.Value)) * (1 - 0.12 * Press.Value);
                return moving;
            }
        }

        public readonly MiniSlider Slider = new MiniSlider(Colors.White) { Width = CardW - Pad - PadR - VolumeIcon.Room, Height = SliderH + 6, Inside = true };
        public readonly VolumeIcon VolIcon;
        /// <summary>Lies under this card, or under the card of the app that plays.</summary>
        public readonly Backdrop Backdrop = new Backdrop();
        /// <summary>The button in the column: "play" while nothing sounds, dancing bars while something does, "pause"
        /// under the pointer. Its ring is the volume of the app that plays.</summary>
        public readonly Grid Button = new AGrid { Width = Dim.Ring, Height = Dim.Ring, Background = Brushes.Transparent };
        public Track Track { get; private set; }
        public AudioApp App { get; private set; }
        public event Action<PlayerCommand> Command;
        public event Action OpenSource;

        /// <summary>The app that plays has the player in its own card: this one lies over it and gives only the track and the
        /// buttons, the volume and the actions are the app's.</summary>
        public bool Merged
        {
            get => _merged;
            set
            {
                if (_merged == value) return;
                _merged = value;
                Background = value ? null : Brushes.Transparent;   // what is under it can be clicked
                if (!value) Less = 0;
                Paint();
            }
        }
        bool _merged;
        double _less;
        /// <summary>Room at the right of the track for the pin and the "⋯".</summary>
        public double Less
        {
            set
            {
                if (_less == value) return;
                _less = value;
                if (_old != null) { Children.Remove(_old); _old = null; }
                int at = Children.IndexOf(_info);
                Children.RemoveAt(at);
                Children.Insert(at, _info = new Info(Track, App, value));
                _change.Snap(1);
                _infoBtn.Root.Width = _infoHover.Width = CardW - Pad - PadR + (value == 0 ? 12 : 8 - value);
            }
        }
        /// <summary>Where the text ends.</summary>
        public double TextEnd => CardW - PadR - _less;
        /// <summary>The volume was changed by the wheel while the slider of the app's card is the one that shows it.</summary>
        public event Action VolumeChanged;
        public void Toggle() => Command?.Invoke(PlayerCommand.Toggle);
        /// <summary>What the button shows, 0..1 each.</summary>
        public (double Play, double Pause, double Bars) Marks { get; private set; }

        /// <summary>Taller by this much than without a cover.</summary>
        public double Tall => _tall.Value;
        /// <summary>The height now. It changes smoothly between a track with a cover and one without.</summary>
        public double FullH => CardH + Lower;
        /// <summary>How much the time takes between the track and the buttons: the gap to the line, the line, the gap to the
        /// digits, the digits. The gap under them was there before.</summary>
        public const double TimeH = 41;
        const double TimeGap = 16, DigitsGap = 12;
        readonly Tween _time = new Tween(0);
        /// <summary>The buttons and the volume are this much lower than without a cover and a time.</summary>
        public double Lower => _tall.Value + _time.Value;
        /// <summary>The place in the track; there is none if the app does not tell the time or does not let it be changed.</summary>
        public readonly MiniSlider Seek = new MiniSlider(Colors.White) { Width = CardW - Pad - PadR, Height = SliderH + 4, Inside = true };
        /// <summary>A place in the track was chosen.</summary>
        public event Action<Track, TimeSpan> SeekTo;
        readonly Canvas _timeRow = new Canvas { FlowDirection = FlowDirection.LeftToRight };   // time runs from left to right in every language
        readonly TranslateTransform _timeY = new TranslateTransform();
        readonly TextBlock _passed = Digits(), _whole = Digits();
        /// <summary>For the self-test: what has passed, and the whole length.</summary>
        internal (TextBlock Passed, TextBlock Whole) Times => (_passed, _whole);
        static TextBlock Digits() => Ui.T("", Ui.FsFootnote, Theme.ArtText2, FontWeights.Normal);
        readonly Tween _tall = new Tween(0);
        /// <summary>The buttons and the slider: they move down to make room for a cover.</summary>
        readonly Canvas _low = new Canvas();
        readonly TranslateTransform _lowY = new TranslateTransform();

        readonly Border _infoHover;
        public (FrameworkElement Button, Border Lit) SongArea => (_infoBtn.Root, _infoHover);   // for the self-test
        readonly Border _emptyTrack;
        readonly Btn _prev, _play, _next, _infoBtn;
        readonly SolidColorBrush _prevInk = new SolidColorBrush(), _nextInk = new SolidColorBrush();
        /// <summary>For the self-test: back, forward and the volume sign as they are painted now.</summary>
        internal Color[] SignInks => new[] { _prevInk.Color, _nextInk.Color, VolIcon.InkNow };
        readonly Border _playDisc;
        readonly SolidColorBrush _discBrush = new SolidColorBrush(), _glyphBrush = new SolidColorBrush();
        Info _info = new Info(null, null, 0), _old;
        readonly Tween _change = new Tween(1);    // 0 — the previous track, 1 — this one
        readonly Tween _playing = new Tween(0);   // 0 — "play", 1 — "pause"
        readonly Tween _pointed = new Tween(0);   // 1 — the pointer is on the button in the column
        readonly Spring _vol = new Spring(0, 420, 38, 0.0005);
        readonly Tween _mute = new Tween(0);
        readonly Glyph _cardPlay, _cardPause, _btnPlay, _btnPause;
        internal readonly DancingBars _bars = new DancingBars(4, 3, 5, 4, 13, 26, Theme.Ink);
        readonly ChargeArc _arc;
        readonly SolidColorBrush _arcBrush = new SolidColorBrush();
        (Track, AudioApp)? _pending;
        bool _visible;

        // dragging the column button up and down
        double _dragY, _dragVol;
        bool _pressed, _moved;

        /// <summary>A symbol that fades and grows in and out.</summary>
        sealed class Glyph
        {
            public readonly VectorIcon Icon;
            readonly ScaleTransform _s = new ScaleTransform(1, 1);
            public Glyph(Panel host, IconKind kind, double size, Brush brush, double dx)
            {
                Icon = new VectorIcon(kind, size, brush) { IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _s, Margin = new Thickness(2 * dx, 0, 0, 0) };
                host.Children.Add(Icon);
            }
            public double Shown { set { Icon.Opacity = value; _s.ScaleX = _s.ScaleY = Spring.Reduced ? 1 : 0.6 + 0.4 * value; } }
        }

        public PlayerCard()
        {
            Width = CardW;
            Height = CardH;
            Background = Brushes.Transparent;

            // the track: a click shows where it plays
            _infoHover = new Border { Width = CardW - Pad - PadR + 12, Height = Icon + 12, CornerRadius = new CornerRadius(12), Background = Theme.Veil, IsHitTestVisible = false, Opacity = 0 };
            SetLeft(_infoHover, Pad - 6);
            SetTop(_infoHover, Pad - 6);
            Children.Add(_infoHover);
            Children.Add(_info);
            _infoBtn = new Btn(0, 0, 0, () => OpenSource?.Invoke(), () => Track != null && App != null, l =>
            {
                _infoHover.Background = l == Lighting.Pressed ? Theme.VeilPress : Theme.Veil;
                double to = l == Lighting.Rest ? 0 : 1;   // held and dragged out it goes out too
                if (_infoBtn.Hover.Target != to) _infoBtn.Hover.Go(to, to == 1 ? 180 : 260, always: true);
            });
            _infoBtn.Root.Width = _infoHover.Width;
            _infoBtn.Root.Height = _infoHover.Height;
            SetLeft(_infoBtn.Root, Pad - 6);
            SetTop(_infoBtn.Root, Pad - 6);
            Children.Add(_infoBtn.Root);

            _prev = new Btn(Side, 3, MidX - SideStep, () => Command?.Invoke(PlayerCommand.Previous), () => Track?.CanPrevious == true);
            _next = new Btn(Side, 3, MidX + SideStep, () => Command?.Invoke(PlayerCommand.Next), () => Track?.CanNext == true);
            _play = new Btn(PlayD, 3, MidX, () => Command?.Invoke(PlayerCommand.Toggle), () => Track?.CanToggle == true);
            _prev.Root.Children.Add(new VectorIcon(IconKind.Previous, 24, _prevInk) { IsHitTestVisible = false });
            _next.Root.Children.Add(new VectorIcon(IconKind.Next, 24, _nextInk) { IsHitTestVisible = false });
            Loc.Name(_prev.Root, "Назад", "Previous");
            Loc.Name(_next.Root, "Вперёд", "Next");
            _playDisc = new Border { Width = PlayD, Height = PlayD, CornerRadius = new CornerRadius(PlayD / 2), Background = _discBrush, IsHitTestVisible = false };
            _play.Root.Children.Add(_playDisc);
            _cardPlay = new Glyph(_play.Root, IconKind.Play, 18, _glyphBrush, 0);
            _cardPause = new Glyph(_play.Root, IconKind.Pause, 18, _glyphBrush, 0);
            _low.RenderTransform = _lowY;
            Children.Add(_low);
            foreach (var b in new[] { _prev, _play, _next }) _low.Children.Add(b.Root);

            // the time of the track: the line over the whole width, under it what has passed and how long it is
            _timeRow.RenderTransform = _timeY;
            Children.Add(_timeRow);
            double lineY = Pad + Icon + TimeGap;
            SetLeft(Seek, Pad);
            SetTop(Seek, lineY + MiniSlider.Line / 2 - Seek.Height / 2);
            _timeRow.Children.Add(Seek);
            foreach (var d in new[] { _passed, _whole })
            {
                d.IsHitTestVisible = false;
                SetTop(d, lineY + MiniSlider.Line + DigitsGap - (d.FontFamily.Baseline * d.FontSize - Ui.CapHeight(d)));
                _timeRow.Children.Add(d);
            }
            SetLeft(_passed, Pad);
            _whole.Width = 80;
            _whole.TextAlignment = TextAlignment.Right;
            SetLeft(_whole, CardW - PadR - _whole.Width);
            Loc.Name(Seek, "Перемотка", "Seek");
            Access.Of(Seek).Name = () => Loc.S("Перемотка", "Seek") + ": " + _passed.Text + " / " + _whole.Text;
            Seek.ValueChanged += _ => PaintTime();
            Seek.Chosen += v =>
            {
                if (Track?.Timed != true) return;
                // the next track has begun while the slider was held: the place was meant for the one before
                if (_pending is var (next, _) && (next?.Title != Track.Title || next?.Artist != Track.Artist || next?.Source != Track.Source)) return;
                var to = v * Track.Duration;
                _pending = null;
                Track = Track.Moved(to);
                SeekTo?.Invoke(Track, to);
            };

            // nothing plays: the line without a knob
            _emptyTrack = new Border { Width = CardW - Pad - PadR, Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Rail };
            SetLeft(_emptyTrack, Pad);
            SetTop(_emptyTrack, SliderY + SliderH / 2 - 2);
            _low.Children.Add(_emptyTrack);
            VolIcon = new VolumeIcon(() =>
            {
                if (App == null) return;
                App.ToggleSound();
                if (!App.Mute) Slider.Show(Slider.Value);
            }) { OnArt = true };
            SetLeft(VolIcon, Pad);
            SetTop(VolIcon, SliderY + SliderH / 2 - VolIcon.Height / 2);
            _low.Children.Add(VolIcon);
            SetLeft(Slider, Pad + VolumeIcon.Room);
            SetTop(Slider, SliderY - 3);
            _low.Children.Add(Slider);
            Slider.ValueChanged += v =>
            {
                App?.SetVolume(v, v > 0);
                if (App?.Mute == false) _mute.Snap(0);   // the knob is where it was put
            };
            Slider.Real = () => App?.Volume ?? 0;

            // the button in the column
            var acc = Access.Add(Button);
            acc.Round = Dim.Ring;
            acc.Name = () => Loc.S("Плеер: ", "Player: ") + (Track == null ? Loc.S("ничего не играет", "nothing is playing")
                : Track.Title + " " + Track.Artist + (Track.Playing ? "" : Loc.S(", пауза", ", paused")));
            acc.Press = () => { if (Track?.CanToggle == true) Command?.Invoke(PlayerCommand.Toggle); };
            Button.Children.Add(new RingBase());
            Button.Children.Add(_arc = new ChargeArc(_arcBrush));
            _btnPlay = new Glyph(Button, IconKind.Play, 18, Theme.Ink, 0.5);
            _btnPause = new Glyph(Button, IconKind.Pause, 18, Theme.Ink, 0);
            Button.Children.Add(_bars);
            // measured outside the button, which grows under the pointer
            double DragAt(MouseEventArgs e) => Ptr.Pos(e, (FrameworkElement)Button.Parent).Y;
            Button.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _pressed = true;
                _moved = false;
                _dragY = DragAt(e);
                _dragVol = App?.Volume ?? 0;
                Ptr.Capture(Button);
            };
            Button.MouseMove += (_, e) =>
            {
                if (!_pressed || App == null) return;
                double dy = _dragY - DragAt(e);
                if (!_moved && Math.Abs(dy) < 3) return;
                _moved = true;
                App.SetVolume(_dragVol + dy / 160, dy > 0);
                if (_visible) ShowVolume();
            };
            Button.MouseLeftButtonUp += (_, e) =>
            {
                if (!_pressed) return;
                e.Handled = true;
                _pressed = false;
                Ptr.Release(Button);
                // a click counts only if it ends where it began
                if (!_moved && Track?.CanToggle == true && Ui.Inside(Button, e)) Command?.Invoke(PlayerCommand.Toggle);
            };
            Button.LostMouseCapture += (_, __) => _pressed = false;
            Button.MouseWheel += Wheel;
            MouseWheel += Wheel;
            Loc.Changed += () => { if (Track == null) Change(); Name(); };
            Name();
            Paint();
        }

        public void Wheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            if (App == null) return;
            App.ChangeVolume(Ui.WheelStep(e), e.Delta > 0);
            if (!_visible) return;
            if (_merged) VolumeChanged?.Invoke(); else ShowVolume();
        }

        /// <summary>The number on the knob; without sound it is 0, wherever the volume is.</summary>
        void ShowVolume()
        {
            if (!App.Mute) _mute.Snap(0);
            Slider.Show(App.Mute ? 0 : App.Volume);
        }

        new void Name()
        {
            string s = Track?.Playing == true ? Loc.S("Пауза", "Pause") : Loc.S("Старт", "Play");
            AutomationProperties.SetName(Button, s);
            AutomationProperties.SetName(_play.Root, s);
            AutomationProperties.SetName(_infoBtn.Root, Track == null ? "" : Loc.S("Открыть источник: ", "Open the source: ") + Track.Title + " " + Track.Artist);
        }

        /// <summary>The volume is being dragged: the player stays with its app, a new track waits for the release.</summary>
        public bool Held => Slider.Dragging || Seek.Choosing || (_pressed && App != null);

        /// <summary>Long names run only while the card is open, from the start each time it opens.</summary>
        public bool Open
        {
            set { if (value && !_visible) _info.Restart(); _visible = value; }
        }

        public bool Pointed
        {
            set { double to = value && Track?.CanToggle != false ? 1 : 0; if (_pointed.Target != to) _pointed.Go(to, to == 1 ? 200 : 280, curve: Curve.Gentle, always: true); }
        }

        /// <param name="turns">it has just gone from its own card into that of an app, or back</param>
        public void Show(Track t, AudioApp a, bool turns = false)
        {
            if (Held) { _pending = (t, a); return; }
            bool other = t?.Title != Track?.Title || t?.Artist != Track?.Artist || t?.Source != Track?.Source || !ReferenceEquals(t?.Cover, Track?.Cover) || a != App;
            if (a != App) { _vol.Snap(a?.Volume ?? 0); _mute.Snap(a?.Mute == true ? 1 : 0); }
            bool next = a != App && (_merged || turns);   // the card of another app: nothing glides over from the one before
            Track = t;
            App = a;
            if (other) Change();
            if (next)
            {
                _change.Snap(1);
                _playing.Snap(t?.Playing == true ? 1 : 0);
                _tall.Snap(t?.Cover != null ? CoverMore : 0);
            }
            // some apps name the track first and hand over its cover a moment later: the card waits before it gets lower
            double tall = t?.Cover != null ? CoverMore : 0;
            if (_tall.Target != tall) _tall.Go(tall, 280, tall == 0 && t != null ? 700 : 0, Curve.EaseInOut);
            double time = t?.Timed == true ? TimeH : 0;   // the time comes late as well
            if (next) _time.Snap(time);
            if (_time.Target != time) _time.Go(time, 280, time == 0 && t != null ? 700 : 0, Curve.EaseInOut);
            double on = t?.Playing == true ? 1 : 0;
            if (_playing.Target != on) _playing.Go(on, on == 1 ? 260 : 220, curve: Curve.Gentle, always: true);
            Name();
        }

        void Change()
        {
            if (_old != null) Children.Remove(_old);
            _old = _info;
            _info = new Info(Track, App, _less);
            Children.Insert(Children.IndexOf(_old) + 1, _info);
            _change.Snap(0);
            _change.Go(1, 380, curve: Curve.Gentle, always: true);
        }

        /// <summary><paramref name="shown"/>: the button in the column is visible, so its bars dance while something plays.</summary>
        public bool Step(double dt, bool shown)
        {
            if (!Held && _pending is var (t, a)) { _pending = null; Show(t, a); }
            if (App != null)
            {
                _vol.Target = App.Volume;
                double m = App.Mute ? 1 : 0;
                if (_mute.Target != m)
                {
                    _mute.Go(m, m == 1 ? 220 : 180);
                    if (m == 0 && _visible) Slider.Show(Slider.Value);   // the sound is back: the knob tells the volume
                    if (m == 1 && App.Volume > 0) Slider.Hush();
                }
            }
            else _vol.Target = 0;
            if (!_visible) { _tall.Snap(_tall.Target); _time.Snap(_time.Target); }
            bool moving = _tall.Step(dt) | _time.Step(dt) | _vol.Step(dt) | _mute.Step(dt) | _change.Step(dt) | _playing.Step(dt) | _pointed.Step(dt) | VolIcon.Step(dt);
            foreach (var b in new[] { _prev, _play, _next, _infoBtn }) moving |= b.Step(dt);
            if (_visible) moving |= _info.Step(dt);
            if (shown && Track?.Playing == true && _pointed.Value < 0.99 && !Spring.Reduced && !Backdrop.Still) _bars.Run(dt);
            Paint();
            return moving;
        }

        void Paint()
        {
            Height = FullH;
            _lowY.Y = Lower;
            _timeY.Y = _tall.Value;
            PaintTime();
            _infoBtn.Root.Height = _infoHover.Height = Icon + 12 + _tall.Value;
            double v = _change.Value;
            _info.Opacity = Ui.Smooth(v * 2 - 1);
            if (_old != null)
            {
                _old.Opacity = 1 - Ui.Smooth(v * 2);
                if (v >= 0.99) { Children.Remove(_old); _old = null; _info.Opacity = 1; }
            }
            _infoHover.Opacity = Track != null && App != null ? _infoBtn.Hover.Value : 0;
            // the symbol itself lights up and grows a little: over the gradient it cannot be dim at rest
            void Side(SolidColorBrush ink, Btn b, bool on) { b.Active = on; b.Grow = on ? 0.08 : 0; Set(ink, on ? Ui.Mix(Theme.ArtText2.Color, Theme.Text.Color, b.Hover.Value) : Theme.Text3.Color); }
            Side(_prevInk, _prev, Track?.CanPrevious == true);
            Side(_nextInk, _next, Track?.CanNext == true);
            bool can = Track?.CanToggle == true;   // the main button is the solid one
            _play.Active = can;
            _infoBtn.Active = Track != null && App != null;
            Button.Cursor = can ? Cursors.Hand : null;
            Set(_discBrush, can ? Ui.Mix(Theme.Ink.Color, Theme.Text2.Color, 0.25 * _play.Hover.Value) : Theme.Chip.Color);
            Set(_glyphBrush, !can ? Theme.Text3.Color : Theme.OnKnob);
            double p = _playing.Value, play = 1 - Ui.Smooth(p * 1.5), pause = Ui.Smooth(p * 1.5 - 0.5), h = _pointed.Value;
            Marks = (play, pause * Ui.Smooth(h * 1.5 - 0.5), pause * (1 - Ui.Smooth(h * 1.5)));
            _cardPlay.Shown = play;
            _cardPause.Shown = pause;
            _btnPlay.Shown = play;
            _btnPlay.Icon.Brush = Track == null ? Theme.Text3 : Theme.Ink;
            _btnPause.Shown = Marks.Pause;
            _bars.Opacity = Marks.Bars;

            bool has = App != null;
            Slider.Rail = Theme.ArtRail;
            Slider.Visibility = VolIcon.Visibility = has && !_merged ? Visibility.Visible : Visibility.Collapsed;
            _emptyTrack.Visibility = has || _merged ? Visibility.Collapsed : Visibility.Visible;
            _arc.Value = has ? _vol.Value : 0;
            if (!has) return;
            Set(_arcBrush, Ui.Mix(App.Accent, Theme.Text3.Color, _mute.Value));
            Slider.Tint(App.Mute ? Theme.MutedFill(Theme.Text3.Color) : App.Accent, App.Mute ? 1 : 0);
            double at = App.Volume * (1 - _mute.Value);
            if (!App.Mute && _mute.Value > 0 && Slider.ShowsValue) Slider.Show(at);   // the countdown begins when it is there
            else Slider.SetValue(at);
            VolIcon.Show(App.Volume, App.Mute, false, _visible);
        }

        void PaintTime()
        {
            bool on = Track?.Timed == true;
            // it comes when the room is there, and is gone before the buttons close it
            _timeRow.Opacity = Ui.Smooth(_time.Value / TimeH * 2 - 1);
            _timeRow.Visibility = _time.Value > 0 ? Visibility.Visible : Visibility.Collapsed;
            _timeRow.IsHitTestVisible = on;
            if (!on) return;
            Seek.Rail = Theme.ArtRail;
            Seek.Tint(App?.Accent ?? Theme.Ink.Color, 0);
            Seek.Length = Track.Duration;
            double at = Track.Now(DateTime.UtcNow) / Track.Duration;
            // a quarter of a pixel at a time: more often would only cost work
            if (Math.Abs(at - Seek.Value) * Seek.Width >= 0.25 || at == 0 || at == 1) Seek.SetValue(at);
            string passed = MiniSlider.Time(Seek.Choosing ? Seek.Value * Track.Duration : Track.Now(DateTime.UtcNow)), whole = MiniSlider.Time(Track.Duration);
            if (_passed.Text != passed) _passed.Text = passed;
            if (_whole.Text != whole) _whole.Text = whole;
        }

        static void Set(SolidColorBrush b, Color c) { if (b.Color != c) b.Color = c; }

        // for the self-test: centres of the parts, in this element's coordinates
        public static readonly Point AtPrevious = new Point(MidX - SideStep, MidY), AtPlay = new Point(MidX, MidY),
                                     AtNext = new Point(MidX + SideStep, MidY), AtInfo = new Point(Pad + 60, Pad + Icon / 2),
                                     AtSlider = new Point(MidX + VolumeIcon.Room / 2, SliderY + SliderH / 2);
    }
}
