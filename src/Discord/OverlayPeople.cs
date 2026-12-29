using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>The people in the user's voice channel, on the card of Discord under its own volume.</summary>
    public sealed partial class OverlayWindow
    {
        const double NameGap = 4;   // over a slider with a name: the pill with the number is taller than the line and must not touch the letters
        const double PersonH = StreamLabelH + NameGap + SliderH, PersonPitch = PersonH + StreamGap;
        const double PeopleHead = Gap + SubH + Gap;
        const int PeopleLeast = 2;       // so many stay in view, however little room there is
        const double PeopleFade = 26, BarW = 4, ThumbLeast = 28;
        /// <summary>Discord lets a person be twice as loud as they are.</summary>
        const double LoudestPerson = 200;

        sealed class PersonRow
        {
            public string Id;
            public StackPanel Root;
            public TextBlock Name;
            public SolidColorBrush Ink;
            public MiniSlider Slider;
            public VolumeIcon Sign;      // a click turns the sound of this person off for the user alone
            public Tween Silent;         // 0…1, null until the row is shown for the first time
            public double Loud = 100;    // the last volume that could be heard
            public string Spoken;
        }

        DiscordVoice _discord;
        List<VoicePerson> _testPeople;   // snapshots and the self-test
        StackPanel _hcPeople, _peopleList;
        Canvas _peopleView;
        TextBlock _peopleHead;
        Border _peopleBar, _peopleThumb;
        double _peopleScroll;
        double _peopleRoom = double.MaxValue;   // how high the list may be
        double? _barHeld;                // where the pointer holds the thumb of the scroll bar, from its top
        string _peopleOf;                // the app whose card the list was last on
        readonly List<PersonRow> _personRows = new List<PersonRow>();

        IReadOnlyList<VoicePerson> People() =>
            _deviceListOpen || !_settings.DiscordVoices || _cardApp?.IsDiscord != true ? Array.Empty<VoicePerson>()
            : _testPeople ?? _discord?.People ?? Array.Empty<VoicePerson>();

        static double AllPeopleH(int n) => n * PersonPitch - StreamGap;
        double PeopleListH(int n) => Math.Min(AllPeopleH(n), _peopleRoom);
        /// <summary>How far the list can be scrolled; 0 when everyone is in view.</summary>
        double PeopleHidden() => _personRows.Count == 0 ? 0 : Math.Max(0, AllPeopleH(_personRows.Count) - PeopleListH(_personRows.Count));
        double PeopleHeight() => People().Count is int n and > 0 ? PeopleHead + PeopleListH(n) : 0;

        /// <summary>The card of Discord reaches down to the end of the column, below the gear, and no further: a longer list
        /// scrolls. The actions unroll below it, as on every card.</summary>
        /// <param name="top">Where the card would begin.</param>
        /// <param name="end">The end of the column.</param>
        /// <returns>Where it begins: higher up if there is no room for the least number of people.</returns>
        double FitPeople(double top, double end)
        {
            int n = People().Count;
            if (n == 0) return top;
            double rest = CardBaseHeight() - PeopleListH(n), least = AllPeopleH(Math.Min(n, PeopleLeast));
            top = Math.Max(10, Math.Min(top, end - rest - least));
            _peopleRoom = Math.Max(least, end - rest - top);
            return top;
        }

        void BuildPeople()
        {
            _hcPeople = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
            var head = _peopleHead = Loc.Bind(Ui.Styled("", Ui.Style.Footnote, Theme.Text2), "В голосовом канале", "In the voice channel");
            head.Height = SubH;
            head.Margin = new Thickness(0, Gap, 0, Gap);
            _hcPeople.Children.Add(head);
            _peopleList = new StackPanel();
            // the sliders' knobs and pills reach past the rows on both sides
            _peopleView = new Canvas { Children = { _peopleList }, Background = Brushes.Transparent };
            // the scroll bar has the margin right of the sliders for itself
            _peopleThumb = new Border { Width = BarW, CornerRadius = new CornerRadius(BarW / 2), Background = Theme.Text3, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
            _peopleBar = new Border { Child = _peopleThumb, Width = CardPadR, Margin = new Thickness(0, 0, -CardPadR, 0), HorizontalAlignment = HorizontalAlignment.Right, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            _peopleBar.MouseEnter += (_, __) => LightThumb();
            _peopleBar.MouseLeave += (_, __) => LightThumb();
            _peopleBar.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                double y = Ptr.Pos(e, _peopleBar).Y - _peopleThumb.Margin.Top;
                _barHeld = y >= 0 && y <= _peopleThumb.Height ? y : _peopleThumb.Height / 2;   // beside it: the thumb comes to the pointer
                Ptr.Capture(_peopleBar);
                PullThumb(e);
            };
            _peopleBar.MouseMove += (_, e) => PullThumb(e);
            _peopleBar.MouseLeftButtonUp += (_, e) => { e.Handled = true; LetGoOfThumb(); };
            _peopleBar.LostMouseCapture += (_, __) => LetGoOfThumb();
            _hcPeople.Children.Add(new Grid { Children = { _peopleView, _peopleBar } });
            _hc.Children.Add(_hcPeople);
        }

        void LightThumb() => _peopleThumb.Background = _barHeld != null || _peopleBar.IsMouseOver ? Theme.Text2 : Theme.Text3;

        void PullThumb(MouseEventArgs e)
        {
            if (_barHeld is not double held) return;
            double way = _peopleBar.Height - _peopleThumb.Height;
            if (way > 0) ScrollPeople((Ptr.Pos(e, _peopleBar).Y - held) / way * PeopleHidden() - _peopleScroll);
            LightThumb();
            Wake();
        }

        void LetGoOfThumb()
        {
            if (_barHeld == null) return;
            _barHeld = null;
            Ptr.Release(_peopleBar);
            LightThumb();
        }

        void PlaceThumb(double height)
        {
            double hidden = PeopleHidden();
            _peopleBar.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (hidden == 0) return;
            _peopleBar.Height = height;
            _peopleThumb.Height = Math.Max(ThumbLeast, height * height / (height + hidden));
            _peopleThumb.Margin = new Thickness(0, _peopleScroll / hidden * (height - _peopleThumb.Height), 0, 0);
        }

        void ScrollPeople(double dy) => _peopleScroll = Math.Clamp(_peopleScroll + dy, 0, PeopleHidden());

        /// <summary>The wheel over the list moves it if it is too long, otherwise it changes the volume of that person.</summary>
        bool WheelPeople(MouseWheelEventArgs e)
        {
            if (!_hcPeople.IsVisible || !Ui.Inside(_peopleView, e) && !Ui.Inside(_peopleBar, e)) return false;
            if (PeopleHidden() > 0) ScrollPeople(-e.Delta / 120.0 * PersonPitch);
            else if (_personRows.FirstOrDefault(r => Ui.Inside(r.Root, e)) is PersonRow row) row.Slider.Nudge(Ui.WheelStep(e));
            Wake();
            return true;
        }

        void SyncPeople(AudioApp app)
        {
            var people = People();
            _hcPeople.Visibility = people.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_peopleOf != app.Key) { _peopleOf = app.Key; _peopleScroll = 0; }
            if (people.Count == 0) return;
            double height = PeopleListH(people.Count), width = HoverCardWidth() - CardPadL - CardPadR;
            _hcPeople.Margin = new Thickness(CardPadL, CardBaseHeight() - PeopleHeight() - CardPadV, CardPadR, 0);
            _peopleView.Height = height;
            _peopleList.Width = width;
            // a row that is being dragged must not leave the window: that would let go of the slider
            if (!_personRows.Select(r => r.Id).SequenceEqual(people.Select(p => p.Id)) && !_personRows.Any(r => r.Slider.Dragging))
            {
                var had = _personRows.ToDictionary(r => r.Id);
                _personRows.Clear();
                _personRows.AddRange(people.Select(p => had.TryGetValue(p.Id, out var r) ? r : MakePerson(p.Id)));
                _peopleList.Children.Clear();
                foreach (var r in _personRows) _peopleList.Children.Add(r.Root);
            }
            double hidden = PeopleHidden();
            _peopleView.Clip = new RectangleGeometry(new Rect(-CardPadL, 0, width + CardPadL + CardPadR, height + (hidden > 0 ? 0 : StreamGap)));
            foreach (var r in _personRows)
            {
                if (people.FirstOrDefault(p => p.Id == r.Id) is not VoicePerson p) continue;
                if (r.Name.Text != p.Name) { r.Name.Text = p.Name; AutomationProperties.SetName(r.Slider, p.Name); }
                string spoken = p.Name + Loc.S(", выключить звук", ", mute");
                if (r.Spoken != spoken) AutomationProperties.SetName(r.Sign, r.Spoken = spoken);
                r.Slider.Rail = OnArt ? Theme.ArtRail : Theme.Rail;
                r.Sign.OnArt = OnArt;
                ShowPerson(r, p, app);
            }
            int at = _keys ? _personRows.FindIndex(r => r.Slider == _focus || r.Sign == _focus) : -1;
            if (at >= 0)   // the keyboard went to a row that is cut off
            {
                double top = at * PersonPitch;
                ScrollPeople(Math.Min(0, top - _peopleScroll) + Math.Max(0, top + PersonH - height - _peopleScroll));
            }
            else ScrollPeople(0);
            Canvas.SetTop(_peopleList, -_peopleScroll);
            PlaceThumb(height);
            FadePeople(height, _peopleScroll, hidden - _peopleScroll);   // it fades out where it goes on
        }

        /// <summary>As on the other sliders: without sound the line is empty and the name grey, the volume itself is kept.</summary>
        static void ShowPerson(PersonRow r, VoicePerson p, AudioApp app)
        {
            double to = p.Mute ? 1 : 0, volume = p.Volume / LoudestPerson;
            bool known = r.Silent != null;
            r.Silent ??= new Tween(to);
            if (Math.Round(p.Volume) > 0) r.Loud = p.Volume;
            if (r.Silent.Target != to)
            {
                if (p.Mute && p.Volume > 0) r.Slider.Hush();
                r.Silent.Go(to, p.Mute ? 220 : 180, always: true);
            }
            double v = r.Silent.Value;
            r.Slider.Tint(Ui.Mix(app.Mono ? Theme.Ink.Color : app.Accent, Theme.MutedFill(Theme.Text3.Color), v), v);
            r.Slider.Muted = v;
            r.Ink.Color = Ui.Mix(Theme.Text.Color, Theme.MutedName, v);
            if (!p.Mute && v > 0) r.Slider.Show(volume * (1 - v));   // on its way back it tells the volume, and for a moment after
            else r.Slider.SetValue(volume * (1 - v));
            r.Sign.Show(p.Volume / 100, p.Mute, false, known);
            r.Sign.Opacity = 1 - 0.35 * v;
        }

        bool StepPeople(double dt)
        {
            bool moving = false;
            foreach (var r in _personRows) moving |= r.Sign.Step(dt) | r.Silent?.Step(dt) == true;
            return moving;
        }

        void TurnPerson(PersonRow r)
        {
            if (People().FirstOrDefault(p => p.Id == r.Id) is not VoicePerson p) return;
            if (Math.Round(p.Volume) == 0) SetPerson(p.Id, r.Loud, false);   // crossed out because it was turned down to 0
            else SetPerson(p.Id, null, !p.Mute);
            Wake();
        }

        /// <param name="volume">null: as it is</param>
        void SetPerson(string id, double? volume, bool mute)
        {
            if (_testPeople != null) _testPeople = _testPeople.Select(p => p.Id == id ? p with { Volume = volume ?? p.Volume, Mute = mute } : p).ToList();
            else if (volume is double v) _discord?.SetVolume(id, v);
            else _discord?.SetMute(id, mute);
        }

        double _fadeH, _fadeTop, _fadeEnd;

        void FadePeople(double height, double above, double below)
        {
            above = Math.Clamp(above / PeopleFade, 0, 1);
            below = Math.Clamp(below / PeopleFade, 0, 1);
            if (_fadeH == height && _fadeTop == above && _fadeEnd == below) return;
            (_fadeH, _fadeTop, _fadeEnd) = (height, above, below);
            static Color Seen(double a) => Color.FromScRgb((float)a, 0, 0, 0);
            _peopleView.OpacityMask = above + below == 0 ? null : new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Seen(1 - above), 0), new GradientStop(Seen(1), PeopleFade / height),
                new GradientStop(Seen(1), 1 - PeopleFade / height), new GradientStop(Seen(1 - below), 1),
            }, new Point(0, 0), new Point(0, height)) { MappingMode = BrushMappingMode.Absolute };
        }

        PersonRow MakePerson(string id)
        {
            var ink = new SolidColorBrush(Theme.Text.Color);
            var name = Ui.Styled("", Ui.Style.Body, ink);
            name.Height = StreamLabelH;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var slider = new MiniSlider(Colors.White) { Height = SliderH + 12, Margin = new Thickness(VolumeIcon.Room, 0, 0, 0), WheelAsScroll = true, Inside = true, Max = LoudestPerson / 100 };
            var row = new PersonRow { Id = id, Name = name, Ink = ink, Slider = slider };
            slider.ValueChanged += v =>
            {
                SetPerson(id, v * LoudestPerson, false);
                row.Silent?.Snap(0);   // the fill ends where it was put
            };
            slider.Real = () => (People().FirstOrDefault(p => p.Id == id)?.Volume ?? 0) / LoudestPerson;
            row.Sign = new VolumeIcon(() => TurnPerson(row)) { Height = slider.Height, VerticalAlignment = VerticalAlignment.Center };
            Access.Of(row.Sign).PadY = -2;   // the frame of the focus is no higher than on the other signs
            var line = new Grid { Height = slider.Height, Margin = new Thickness(0, NameGap - 6, 0, -6), Children = { slider, row.Sign } };
            row.Root = new StackPanel { Margin = new Thickness(0, 0, 0, StreamGap), Background = Brushes.Transparent, Children = { name, line } };
            return row;
        }

        /// <summary>The switch in the settings, and the start of EdgeMixer with it on. The switch is the user's alone: Discord
        /// may be closed, it is waited for.</summary>
        void UseDiscord(bool on)
        {
            if (!on) { _discord?.Stop(); return; }
            if (_discord == null)
            {
                if (_test) return;
                _discord = new DiscordVoice();
                Closed += (_, __) => _discord.Dispose();
            }
            _discord.Changed -= PeopleChanged;
            _discord.Changed += PeopleChanged;
            _discord.Start();
        }

        void PeopleChanged() => Dispatcher.BeginInvoke(new Action(Wake));
    }
}
