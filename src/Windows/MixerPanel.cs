using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>
    /// The volume mixer: the system and every app that can play sound in one list, each with its own slider. Hidden
    /// apps are listed too, as long as they run. Rows come and go while the panel is open.
    /// </summary>
    sealed class MixerPanel : Canvas
    {
        const double PadX = Dim.CardEdge, Icon = Dim.RingIcon, Sign = 20, TextX = PadX + Icon + Dim.Gap;   // PadX: like the text in the card of a ring
        // A row: the icon, as large as in its ring, with the name beside it, and under both the slider, from the edge of the icon
        // on. The pill with the number is 9 higher than the line at both sides: it must not touch the letters over it, and it
        // reaches 1 below its row.
        const double Block = Icon + 12 + MiniSlider.Line, RowH = Block + Dim.CardInside;
        const double BodyY = Dim.PanelBody - 8, Footer = Dim.PanelFooter - 8;   // the rows have 8 of their own above and below
        /// <summary>How much wider the padding on the side of the rounded end is.</summary>
        public const double PadMore = PadX - Dim.G;
        public const double TotalW = 292;   // any narrower and the news over it has to cut long names of devices
        public const double SliderW = TotalW - PadX - Dim.G;   // 254

        sealed class Row
        {
            public readonly AudioApp App;
            public readonly Canvas Root = new Canvas { Width = TotalW, Height = RowH, Background = Brushes.Transparent };
            public readonly MiniSlider Slider = new MiniSlider(Colors.White) { Width = SliderW, Height = 26, Inside = true, WheelAsScroll = true };
            public readonly Border IconArea;
            public readonly Spring Y = new Spring(0, Motion.K, Motion.D, 0.05), Vol;
            public readonly Tween Appear = new Tween(0);
            public bool Leaving;
            readonly Tween _mute, _hover = new Tween(0), _press = new Tween(0);
            readonly ScaleTransform _size = new ScaleTransform(1, 1);   // the answer to the pointer: there is no frame around the icon
            readonly TextBlock _name;
            readonly SolidColorBrush _nameInk = new SolidColorBrush(Theme.Text.Color);
            string _lang;   // the language the spoken names are in
            readonly FrameworkElement _icon;
            public (FrameworkElement icon, TextBlock name) Parts => (_icon, _name);   // for the self-test
            readonly SlashHost _slash;   // only the speaker and the bell are crossed out, the apps are just dimmed

            public Row(AudioApp app)
            {
                App = app;
                Vol = new Spring(app.Volume, 420, 38, 0.0005);
                _mute = new Tween(app.Mute ? 1 : 0);

                if (app.VisibleIcon != null) _icon = Ui.Picture(app.VisibleIcon, Icon);
                else if (app.Mono) _icon = _slash = new SlashHost(new VectorIcon(app.IsMaster ? IconKind.SpeakerWaves : app.IsMic ? IconKind.Mic : IconKind.Bell, Sign, Theme.Ink), Icon, Sign);
                else _icon = new VectorIcon(IconKind.AppTile, Icon, Theme.Ink);
                _icon.IsHitTestVisible = false;
                (Slider.ReadBefore, Slider.WriteBefore) = (() => App.Before, v => App.Before = v);
                _icon.FlowDirection = Slider.FlowDirection = FlowDirection.LeftToRight;   // icons and volume are not mirrored
                double line = RowH / 2 - Block / 2 + Icon / 2;   // the middle of the icon and the name
                SetLeft(_icon, PadX + Icon / 2 - _icon.Width / 2);
                SetTop(_icon, line - _icon.Height / 2);
                _icon.RenderTransformOrigin = new Point(0.5, 0.5);
                _icon.RenderTransform = _size;
                Root.Children.Add(_icon);

                IconArea = new ABorder { Width = Icon + 12, Height = 2 * line, Background = Brushes.Transparent, Cursor = Cursors.Hand };
                SetLeft(IconArea, PadX - 6);
                IconArea.MouseEnter += (_, __) => _hover.Go(1, 150, curve: Curve.Ease, always: true);
                IconArea.MouseLeave += (_, __) => _hover.Go(0, 150, curve: Curve.Ease, always: true);
                Ui.Click(IconArea, () => App.Mute = !App.Mute, on => _press.Go(on ? 1 : 0, 90, always: true));
                Access.Of(IconArea).On = () => App.Mute;
                Access.Of(IconArea).Round = 40;
                Root.Children.Add(IconArea);

                _name = Ui.T("", Ui.FsHeading, _nameInk, Ui.Medium);
                _name.Width = TotalW - TextX - Dim.G;
                _name.FlowDirection = FlowDirection.LeftToRight;   // app names are mostly Latin
                _name.IsHitTestVisible = false;
                SetLeft(_name, TextX);
                SetTop(_name, Ui.CapTop(_name, line));
                Root.Children.Add(_name);

                SetLeft(Slider, PadX);
                SetTop(Slider, RowH / 2 + Block / 2 - MiniSlider.Line / 2 - Slider.Height / 2);
                Slider.ValueChanged += v => { App.SetVolume(v, v > 0); if (!App.Mute) _mute.Snap(0); };   // the fill ends where it was put
                Slider.Real = () => App.Volume;
                Access.Of(Slider).Value = () => App.Volume;   // the slider is still on its way when a key repeats
                Root.Children.Add(Slider);
            }

            /// <summary>The sound is on or off already when the panel opens, or comes back with a turn of the wheel: nothing moves.</summary>
            public void Still() => _mute.Snap(App.Mute ? 1 : 0);

            /// <summary>The wheel over the row: the pill shows the number at once.</summary>
            public void Turned() { if (!App.Mute) _mute.Snap(0); Slider.Show(App.Mute ? 0 : App.Volume); }

            public void Describe()
            {
                string name = App.IsMaster ? Loc.S("Общая громкость", "Main volume") : App.IsSystem ? Loc.S("Системные звуки", "System sounds") : App.IsMic ? Loc.S("Микрофон", "Microphone") : App.Name;
                // the microphone says so when it is off; its spoken name stays, the switch tells the state
                string shown = App.IsMic && App.Mute ? Loc.S("Микрофон выключен", "Microphone off") : name;
                _name.TextAlignment = Loc.Rtl ? TextAlignment.Right : TextAlignment.Left;
                if (_name.Text == shown && _lang == Loc.Lang) return;
                if (_name.Text != "" && _lang == Loc.Lang) Ui.FadeIn(_name);
                _lang = Loc.Lang;
                _name.Text = shown;
                AutomationProperties.SetName(Slider, name);
                AutomationProperties.SetName(IconArea, name + Loc.S(", выключить звук", ", mute"));
            }

            public bool Step(double dt)
            {
                Vol.Target = App.Volume;
                double m = App.Mute ? 1 : 0;
                if (_mute.Target != m)
                {
                    // as on the cards: without sound the fill goes to the beginning, the volume itself is kept
                    if (m == 1 && App.Volume > 0) Slider.Hush();
                    _mute.Go(m, m == 1 ? 220 : 180, always: true);
                    Describe();
                }
                bool back = m == 0 && _mute.Value > 0;
                bool moving = Y.Step(dt) | Vol.Step(dt) | Appear.Step(dt) | _mute.Step(dt) | _hover.Step(dt) | _press.Step(dt);
                _size.ScaleX = _size.ScaleY = (1 + 0.1 * _hover.Value) * (1 - 0.12 * _press.Value);
                double v = _mute.Value;
                SetTop(Root, Y.Value);
                Root.Opacity = Appear.Value;
                if (_slash != null) _slash.Set(v); else _icon.Opacity = 1 - 0.65 * v;
                Slider.Tint(Ui.Mix(App.Mono ? Theme.Ink.Color : App.Accent, Theme.MutedFill(Theme.Dot.Color), v), v);
                Slider.Muted = v;
                _nameInk.Color = Ui.Mix(Theme.Text.Color, Theme.MutedName, v);
                double at = Math.Clamp(Vol.Value, 0, 1) * (1 - v);
                if (back) Slider.Show(at); else Slider.SetValue(at);   // on its way back it tells the volume, and for a moment after
                return moving;
            }
        }

        readonly List<Row> _rows = new List<Row>();
        readonly Dictionary<AudioApp, Row> _made = new Dictionary<AudioApp, Row>();   // rows are kept and reused the next time the panel opens
        readonly Spring _listH = new Spring(0, Motion.K, Motion.D, 0.05);
        readonly Canvas _view = new Canvas { Width = TotalW, ClipToBounds = true };
        readonly Canvas _list = new Canvas { Width = TotalW };
        double _scroll, _shown;

        public MixerPanel()
        {
            Width = TotalW;
            Background = Brushes.Transparent;
            var title = Title = new TrackedText("", Ui.PageTitleFont, FontWeights.Bold, Ui.FsPageTitle, Ui.LhPageTitle, Ui.TrackPageTitle, Theme.Text);
            void Text() { title.Text = Loc.S("Микшер", "Mixer"); SetLeft(title, Loc.Rtl ? double.NaN : PadX); SetRight(title, PadX); foreach (var r in _made.Values) r.Describe(); }
            Text();
            Loc.Changed += Text;
            SetTop(title, Dim.PanelTop);
            Children.Add(title);
            Loc.Mirror(_view);
            SetTop(_view, BodyY);
            _view.Children.Add(_list);
            Children.Add(_view);
            // a list too long for the screen: the wheel moves the list; otherwise it changes the volume of the row
            MouseWheel += (_, e) =>
            {
                e.Handled = true;
                if (Needed > _shown + 0.5) { ScrollBy(-e.Delta / 120.0 * 40); return; }
                var r = _rows.FirstOrDefault(x => !x.Leaving && Ui.Inside(x.Root, e));
                if (r == null) return;
                r.App.ChangeVolume(Ui.WheelStep(e), e.Delta > 0);
                r.Turned();
            };
        }

        int LiveCount => _rows.Count(r => !r.Leaving);
        public IEnumerable<AudioApp> Apps => _rows.Where(r => !r.Leaving).OrderBy(r => r.Y.Target).Select(r => r.App);

        /// <summary>What the panel needs to show every row.</summary>
        public double Needed => BodyY + Math.Max(1, LiveCount) * RowH + Footer;

        /// <summary><paramref name="opening"/>: the rows are simply there, only later changes are animated.</summary>
        /// <param name="first">the row at the top of the list when it opens</param>
        public void Show(List<AudioApp> apps, bool opening, AudioApp first = null)
        {
            if (opening)
            {
                foreach (var r in _rows) Detach(r);
                _rows.Clear();
                _scroll = Math.Max(0, apps.IndexOf(first)) * RowH;   // Step keeps it within the list
                foreach (var gone in _made.Keys.Where(a => !apps.Contains(a)).ToList()) _made.Remove(gone);
            }
            foreach (var r in _rows)
                if (!r.Leaving && !r.Slider.Dragging && !apps.Contains(r.App))
                {
                    r.Leaving = true;
                    r.Appear.Go(0, 180, always: true);
                }
            for (int i = 0; i < apps.Count; i++)
            {
                var r = _rows.FirstOrDefault(x => x.App == apps[i]);
                if (r != null && !r.Leaving) { r.Y.Target = i * RowH; SetZIndex(r.Root, i); continue; }
                if (r != null) { Detach(r); _rows.Remove(r); }
                if (!_made.TryGetValue(apps[i], out r)) _made[apps[i]] = r = new Row(apps[i]);
                SetZIndex(r.Root, i);   // a slider reaches a little below its row: there the next row gets the pointer
                r.Leaving = false;
                r.Describe();
                r.Y.Snap(i * RowH);
                r.Vol.Snap(r.App.Volume);
                r.Still();
                if (opening) r.Appear.Snap(1);
                else { r.Appear.Snap(0); r.Appear.Go(1, 260, 160, always: true); }   // the others make room first
                _rows.Add(r);
                _list.Children.Add(r.Root);
            }
            _listH.Target = apps.Count * RowH;
            if (opening) _listH.Snap(_listH.Target);
        }

        void Detach(Row r) => _list.Children.Remove(r.Root);

        void ScrollBy(double dy) => _scroll = Math.Clamp(_scroll + dy, 0, Math.Max(0, Needed - _shown));

        /// <param name="shown">Height of the panel as it is meant to be (the list scrolls if it needs more).</param>
        /// <param name="height">Height of the panel as it is drawn now.</param>
        public bool Step(double dt, double shown, double height)
        {
            _shown = shown;
            ScrollBy(0);
            bool moving = _listH.Step(dt);
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                var r = _rows[i];
                moving |= r.Step(dt);
                if (r.Leaving && r.Appear.Value < 0.01) { Detach(r); _rows.RemoveAt(i); }
            }
            _list.Height = Math.Max(0, _listH.Value);
            SetTop(_list, -_scroll);
            Height = Math.Max(0, height);
            _view.Height = Math.Max(0, height - BodyY - Footer + 1);   // the pill of the last row
            return moving;
        }

        // for the self-test
        public readonly TrackedText Title;
        public (FrameworkElement icon, TextBlock name) PartsOf(AudioApp a) => _rows.First(r => r.App == a && !r.Leaving).Parts;
        public MiniSlider SliderOf(AudioApp a) => _rows.First(r => r.App == a && !r.Leaving).Slider;
        public UIElement IconOf(AudioApp a) => _rows.First(r => r.App == a && !r.Leaving).IconArea;
    }
}
