using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>
    /// The connected devices with their full names: a cell per device with its ring, its name and the percent. Opens by
    /// a click on the battery button. Cells come and go while the panel is open.
    /// </summary>
    sealed class DevicesPanel : Canvas
    {
        public const double TotalW = 448;   // as wide as the settings
        const double PadL = Dim.CardEdge, W = TotalW - PadL - Dim.G, RowH = Dim.Ring + 10, Gap = Dim.FrameGap, Pitch = RowH + Gap, Radius = Dim.FrameRadius;
        const double RingX = Dim.FramePad, NameX = RingX + Dim.Ring + Dim.Gap, PadR = Dim.FramePad, PercentW = 44, NameW = W - NameX - Dim.Gap - PercentW - PadR;
        /// <summary>How much wider the padding on the side of the rounded end is.</summary>
        public const double PadMore = PadL - Dim.G;
        const double BodyY = Dim.PanelBody, Footer = Dim.PanelFooter;

        sealed class Row
        {
            public BatteryDevice Device;
            public readonly ABorder Root;
            public readonly Spring Y = new Spring(0, Motion.K, Motion.D, 0.05);
            public readonly Tween Appear = new Tween(0);
            public readonly Marquee Name;
            public bool Leaving;
            readonly DevicesStrip.Circle _ring;
            public readonly TextBlock Percent;

            public Row(BatteryDevice d, int order)
            {
                var c = new Canvas();
                // a ring is placed by its centre, measured leftwards from the origin
                _ring = new DevicesStrip.Circle(d, new Point(-RingX - Dim.Ring / 2, RowH / 2), order, framed: true);
                _ring.Root.FlowDirection = FlowDirection.LeftToRight;
                c.Children.Add(_ring.Root);
                Name = new Marquee(() => Ui.Styled(d.Title, Ui.Style.Body, Theme.Text), NameW, RowH);
                if (Loc.Rtl) Name.AlignRight();
                SetLeft(Name, NameX);
                c.Children.Add(Name);
                Percent = Ui.Styled("", Ui.Style.Body, Theme.Value);
                Percent.Width = PercentW;
                Percent.TextAlignment = TextAlignment.Right;
                SetLeft(Percent, W - PadR - PercentW);
                SetTop(Percent, (RowH - Ui.LhBody) / 2);
                c.Children.Add(Percent);
                Root = new ABorder { Width = W, Height = RowH, CornerRadius = new CornerRadius(Radius), Background = Theme.DeviceCell, Child = c };
                Root.MouseEnter += (_, __) => Name.Hot = true;
                Root.MouseLeave += (_, __) => Name.Hot = false;
                var a = Access.Add(Root);
                a.Radius = Radius;
                a.Name = () => Device.Title + ", " + Device.Percent + "%" + (Device.Charging ? Loc.S(", заряжается", ", charging") : "");
                Update(d);
            }

            public void Update(BatteryDevice d)
            {
                Device = d;
                _ring.Update(d);
                Percent.Text = d.Percent + "%";
                Percent.Foreground = d.Low ? Theme.Warning : Theme.Value;
            }

            public bool Step(double dt, bool focused)
            {
                bool moving = Y.Step(dt) | Appear.Step(dt) | _ring.Step(dt) | Name.Step(dt, focused);
                SetTop(Root, Y.Value);
                Root.Opacity = Appear.Value;
                return moving;
            }
        }

        readonly List<Row> _rows = new List<Row>();
        readonly Canvas _view = new Canvas { Width = W, ClipToBounds = true };
        readonly Canvas _list = new Canvas { Width = W };
        readonly ABorder _none;
        readonly Tween _empty = new Tween(0);
        double _scroll, _shown;

        public DevicesPanel()
        {
            Width = TotalW;
            Background = Brushes.Transparent;
            var title = new TrackedText("", Ui.PageTitleFont, FontWeights.Bold, Ui.FsPageTitle, Ui.LhPageTitle, Ui.TrackPageTitle, Theme.Text);
            void Text()
            {
                title.Text = Loc.S("Устройства", "Devices");
                SetLeft(title, Loc.Rtl ? double.NaN : PadL);   // where the settings have theirs
                SetRight(title, Dim.G);
            }
            Text();
            Loc.Changed += Text;
            SetTop(title, Dim.PanelTop);
            Children.Add(title);

            var none = Loc.Bind(Ui.Styled("", Ui.Style.Body, Theme.Text2), "Нет устройств с батареей", "No devices with a battery");
            none.VerticalAlignment = VerticalAlignment.Center;
            none.Margin = new Thickness(PadR, 0, PadR, 0);
            _none = new ABorder { Width = W, Height = RowH, CornerRadius = new CornerRadius(Radius), Background = Theme.DeviceCell, Child = none };
            Access.Add(_none).Radius = Radius;
            Access.Of(_none).Name = () => none.Text;
            _list.Children.Add(_none);

            Loc.Mirror(_view);
            SetLeft(_view, PadL);
            SetTop(_view, BodyY);
            _view.Children.Add(_list);
            Children.Add(_view);
            MouseWheel += (_, e) => { e.Handled = true; ScrollBy(-e.Delta / 120.0 * 40); };
        }

        public int Count => _rows.Count(r => !r.Leaving);

        /// <summary>What the panel needs to show every device.</summary>
        public double Needed => BodyY + Math.Max(1, Count) * Pitch - Gap + Footer;

        /// <param name="opening">The cells are simply there, only later changes are animated.</param>
        public void Show(List<BatteryDevice> list, bool opening)
        {
            if (opening)
            {
                foreach (var r in _rows) _list.Children.Remove(r.Root);
                _rows.Clear();
                _scroll = 0;
            }
            bool Same(BatteryDevice a, BatteryDevice b) => string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            foreach (var r in _rows)
                if (!r.Leaving && !list.Any(d => Same(d, r.Device)))
                {
                    r.Leaving = true;
                    r.Appear.Go(0, 180, always: true);
                }
            for (int i = 0; i < list.Count; i++)
            {
                var r = _rows.FirstOrDefault(x => !x.Leaving && Same(x.Device, list[i]));
                if (r != null) { r.Y.Target = i * Pitch; r.Update(list[i]); continue; }
                r = new Row(list[i], opening ? i : 0);
                r.Y.Snap(i * Pitch);
                if (opening) r.Appear.Snap(1);
                else r.Appear.Go(1, 260, 160, always: true);   // the others make room first
                _rows.Add(r);
                _list.Children.Add(r.Root);
            }
            double none = list.Count == 0 ? 1 : 0;
            if (opening) _empty.Snap(none);
            else if (_empty.Target != none) _empty.Go(none, 180, always: true);
        }

        void ScrollBy(double dy) => _scroll = Math.Clamp(_scroll + dy, 0, Math.Max(0, Needed - _shown));

        /// <param name="shown">Height of the panel as it is meant to be (the list scrolls if it needs more).</param>
        /// <param name="height">Height of the panel as it is drawn now.</param>
        /// <param name="focus">What the keyboard is on: a long name there runs as it does under the pointer.</param>
        public bool Step(double dt, double shown, double height, FrameworkElement focus)
        {
            _shown = shown;
            ScrollBy(0);
            bool moving = _empty.Step(dt);
            _none.Opacity = _empty.Value;
            _none.Visibility = _empty.Value > 0.005 ? Visibility.Visible : Visibility.Hidden;
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                var r = _rows[i];
                moving |= r.Step(dt, focus == r.Root);
                if (r.Leaving && r.Appear.Value < 0.01) { _list.Children.Remove(r.Root); _rows.RemoveAt(i); }
            }
            SetTop(_list, -_scroll);
            Height = Math.Max(0, height);
            _view.Height = Math.Max(0, height - BodyY - Footer);
            return moving;
        }

        // for the self-test
        public FrameworkElement RowOf(string name) => _rows.First(r => r.Device.Name == name && !r.Leaving).Root;
        public TextBlock PercentOf(string name) => _rows.First(r => r.Device.Name == name && !r.Leaving).Percent;
        public Marquee NameOf(string name) => _rows.First(r => r.Device.Name == name && !r.Leaving).Name;
    }
}
