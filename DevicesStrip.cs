using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EdgeMixer
{
    /// <summary>The coloured charge or volume arc of a ring, with a settable level (0..1).</summary>
    sealed class ChargeArc : FrameworkElement
    {
        readonly Pen _pen;
        double _value = -1;

        public ChargeArc(Brush brush)
        {
            Width = Height = Dim.Ring;
            IsHitTestVisible = false;
            _pen = new Pen(brush, Dim.RingStroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        }

        public double Value
        {
            set { if (Math.Abs(value - _value) < 0.0005) return; _value = value; InvalidateVisual(); }
        }

        protected override void OnRender(DrawingContext dc) => dc.DrawGeometry(null, _pen, RingItem.Arc(_value));
    }

    /// <summary>
    /// The connected devices as rings inside the card that flows out of the battery button: the arc is the charge,
    /// a bolt on top of the ring means "charging", and the ring under the pointer shows the percent instead of the
    /// icon. The first device sits next to the column and new ones join on the left, so the rings already there stay put.
    /// The element has no size of its own: its origin is the top right corner of the card.
    /// </summary>
    sealed class DevicesStrip : Canvas
    {
        const double Pitch = Dim.Ring + Dim.Gap;
        const int PerRow = 6;

        /// <summary>One device: its icon in a ring with the charge. Also used by <see cref="DevicesPanel"/>.</summary>
        public sealed class Circle
        {
            public BatteryDevice Device;
            public bool Leaving;
            public readonly Spring X, Y;
            public readonly Tween Appear = new Tween(0);
            public readonly Grid Root;
            readonly Tween _percent = new Tween(0);   // 0 — the icon, 1 — the number in its place
            readonly Tween _arc, _low, _bolt;
            bool _hot;

            readonly ScaleTransform _scale = new ScaleTransform(1, 1), _iconScale = new ScaleTransform(1, 1),
                                    _numScale = new ScaleTransform(1, 1), _boltScale = new ScaleTransform(1, 1);
            readonly Grid _ring = new Grid();   // disc, track and arc: the bolt is cut out of these
            readonly ChargeArc _arcView;
            readonly SolidColorBrush _arcBrush = new SolidColorBrush();
            readonly VectorIcon _icon;
            readonly TextBlock _num;
            readonly Path _boltView;
            double _boltShown = -1;

            // bolt: 8 × 12, its centre on the middle of the ring's line at the top
            static readonly Geometry BoltGeo = Geometry.Parse("M4.9,0 L0.4,6.9 H3.6 L2.9,12 L7.6,4.9 H4.4 Z");
            const double BoltW = 8, BoltH = 12, BoltGap = 3.5;

            static bool IsLow(BatteryDevice d) => d.Low;

            public Circle(BatteryDevice d, Point at, int order, bool framed = false)
            {
                Device = d;
                X = new Spring(at.X, Motion.K, Motion.D, 0.05);
                Y = new Spring(at.Y, Motion.K, Motion.D, 0.05);
                _arc = new Tween(d.Percent / 100.0);
                _low = new Tween(IsLow(d) ? 1 : 0);
                _bolt = new Tween(d.Charging ? 1 : 0);
                Appear.Go(1, Spring.Reduced ? 150 : 260, Spring.Reduced ? 0 : 40 * order, always: true);

                var ground = new RingBase(disc: !framed);
                if (framed) ground.Track.Stroke = Theme.DeviceTrack;
                _ring.Children.Add(ground);
                _arcView = new ChargeArc(_arcBrush);
                _ring.Children.Add(_arcView);
                _icon = new VectorIcon(IconFor(d.Kind), 22, Theme.Ink)
                {
                    IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _iconScale,
                };
                // one size for every value, small enough that "100%" keeps clear of the ring
                _num = Ui.CapCentred(Ui.Tabular(Ui.T("", 10, Theme.Text, Ui.Strong)), Dim.Ring);
                _num.HorizontalAlignment = HorizontalAlignment.Center;
                _num.IsHitTestVisible = false;
                _num.RenderTransformOrigin = new Point(0.5, 0.5);
                _num.RenderTransform = _numScale;
                _boltView = new Path
                {
                    Data = BoltGeo, Fill = Theme.Ink, Width = BoltW, Height = BoltH, IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, Dim.RingStroke / 2 - BoltH / 2, 0, 0),
                    RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _boltScale,
                };
                Root = new Grid
                {
                    Width = Dim.Ring, Height = Dim.Ring, Opacity = 0,
                    RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _scale,
                };
                Root.FlowDirection = FlowDirection.LeftToRight;   // the strip is mirrored at the left edge, its rings are not
                Root.Children.Add(_ring);
                Root.Children.Add(_icon);
                Root.Children.Add(_num);
                Root.Children.Add(_boltView);
                Describe();
                Paint();
            }

            void Describe()
            {
                _num.Text = Device.Percent + "%";
                _icon.Kind = IconFor(Device.Kind);
                AutomationProperties.SetName(Root, Device.Title + ", " + Device.Percent + "%" + (Device.Charging ? Loc.S(", заряжается", ", charging") : ""));
            }

            public void SetHot(bool on)
            {
                if (on == _hot) return;
                _hot = on;
                _percent.Go(on ? 1 : 0, on ? 380 : 310, curve: Curve.Gentle, always: true);
            }

            public void Update(BatteryDevice d)
            {
                var old = Device;
                Device = d;
                if (d.Percent != old.Percent) _arc.Go(d.Percent / 100.0, 600, curve: Curve.CubicOut);
                if (IsLow(d) != IsLow(old)) _low.Go(IsLow(d) ? 1 : 0, 300, curve: Curve.Ease, always: true);
                if (d.Charging != old.Charging) _bolt.Go(d.Charging ? 1 : 0, d.Charging ? 240 : 160, curve: Curve.CubicOut);
                Describe();
            }

            public bool Step(double dt)
            {
                bool moving = X.Step(dt);
                moving |= Y.Step(dt);
                foreach (var t in new[] { Appear, _arc, _low, _bolt, _percent }) moving |= t.Step(dt);
                Paint();
                return moving;
            }

            void Paint()
            {
                SetLeft(Root, -X.Value - Dim.Ring / 2);
                SetTop(Root, Y.Value - Dim.Ring / 2);
                double a = Appear.Value;
                Root.Opacity = a;
                // like the app rings, a device grows into its place
                _scale.ScaleX = _scale.ScaleY = Spring.Reduced ? 1 : 0.55 + 0.45 * a;
                _arcView.Value = _arc.Value;
                var c = Ui.Mix(Theme.Visible(Theme.Charge.Color), Theme.BatteryLow.Color, _low.Value);
                if (_arcBrush.Color != c) _arcBrush.Color = c;
                // the icon shrinks away while the number grows in; they overlap a little, so the ring is never empty
                double v = _percent.Value;
                Swap(_icon, _iconScale, 1 - Ui.Smooth(v * 1.5));
                Swap(_num, _numScale, Ui.Smooth(v * 1.5 - 0.5));

                double b = _bolt.Value;
                if (b == _boltShown) return;
                _boltShown = b;
                double s = Spring.Reduced ? 1 : 0.5 + 0.5 * b;
                _boltView.Opacity = b;
                _boltScale.ScaleX = _boltScale.ScaleY = s;
                if (b < 0.01) { _ring.Clip = null; return; }
                // a rim around the bolt is cut out of the ring, so it reads on any background
                var m = new TransformGroup();
                m.Children.Add(new ScaleTransform(s, s, BoltW / 2, BoltH / 2));
                m.Children.Add(new TranslateTransform(Dim.Ring / 2 - BoltW / 2, Dim.RingStroke / 2 - BoltH / 2));
                var g = BoltGeo.Clone();
                g.Transform = m;
                var rim = g.GetWidenedPathGeometry(new Pen(Brushes.Black, BoltGap * b) { LineJoin = PenLineJoin.Round });
                var hole = Geometry.Combine(g, rim, GeometryCombineMode.Union, null);
                _ring.Clip = Geometry.Combine(new RectangleGeometry(new Rect(-4, -10, Dim.Ring + 8, Dim.Ring + 14)), hole, GeometryCombineMode.Exclude, null);
            }

            static void Swap(UIElement e, ScaleTransform scale, double a)
            {
                e.Opacity = a;
                scale.ScaleX = scale.ScaleY = Spring.Reduced ? 1 : 0.6 + 0.4 * a;
            }
        }

        readonly List<Circle> _circles = new List<Circle>();
        readonly Tween _empty = new Tween(1);
        readonly Grid _none = new Grid { Width = Dim.Ring, Height = Dim.Ring };   // stands in for "no devices"

        public DevicesStrip()
        {
            _none.FlowDirection = FlowDirection.LeftToRight;
            _none.Children.Add(new RingBase());
            _none.Children.Add(new VectorIcon(IconKind.BatteryEmpty, 20, Theme.Text3));
            Loc.Name(_none, "Нет устройств с батареей", "No devices with a battery");
            SetLeft(_none, -Dim.G - Dim.Ring);
            SetTop(_none, Dim.G);
            Children.Add(_none);
        }

        public int Count => _circles.Count(c => !c.Leaving);

        /// <summary>Size of the card for the devices shown now; an empty ring stands in for none.</summary>
        public Size CardSize
        {
            get
            {
                int n = Math.Max(1, Count), cols = Math.Min(n, PerRow), rows = (n + PerRow - 1) / PerRow;
                return new Size(2 * Dim.G + cols * Pitch - Dim.Gap, 2 * Dim.G + rows * Pitch - Dim.Gap);
            }
        }

        /// <summary>Centre of a ring, measured leftwards and down from the card's top right corner.</summary>
        static Point Place(int i) => new Point(Dim.G + Dim.Ring / 2 + i % PerRow * Pitch, Dim.G + Dim.Ring / 2 + i / PerRow * Pitch);

        public void Show(List<BatteryDevice> list)
        {
            bool Same(BatteryDevice a, BatteryDevice b) => string.Equals(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            foreach (var c in _circles)
                if (!c.Leaving && !list.Any(d => Same(d, c.Device)))
                {
                    c.Leaving = true;
                    c.Appear.Go(0, 180, curve: Curve.CubicOut, always: true);
                }
            int fresh = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var p = Place(i);
                var c = _circles.FirstOrDefault(x => !x.Leaving && Same(x.Device, list[i]));
                if (c != null) { c.X.Target = p.X; c.Y.Target = p.Y; c.Update(list[i]); continue; }
                c = new Circle(list[i], p, fresh++);
                _circles.Add(c);
                Children.Add(c.Root);
            }
            _empty.Go(list.Count == 0 ? 1 : 0, 180, always: true);
        }

        /// <summary>The device whose ring is at <paramref name="p"/> (in this element's coordinates), or null.</summary>
        public string DeviceAt(Point p)
        {
            foreach (var c in _circles)
                if (!c.Leaving && (p - new Point(-c.X.Value, c.Y.Value)).Length <= Dim.Ring / 2) return c.Device.Name;
            return null;
        }

        /// <summary>The ring under the pointer shows its charge as a number.</summary>
        public void SetHot(string name) { foreach (var c in _circles) c.SetHot(name != null && c.Device.Name == name); }

        public bool Step(double dt)
        {
            bool moving = _empty.Step(dt);
            _none.Opacity = _empty.Value;
            for (int i = _circles.Count - 1; i >= 0; i--)
            {
                var c = _circles[i];
                moving |= c.Step(dt);
                if (c.Leaving && c.Appear.Value < 0.01) { Children.Remove(c.Root); _circles.RemoveAt(i); }
            }
            return moving;
        }

        internal static IconKind IconFor(DeviceKind k) => k switch
        {
            DeviceKind.Laptop => IconKind.Laptop,
            DeviceKind.Mouse => IconKind.Mouse,
            DeviceKind.Keyboard => IconKind.Keyboard,
            DeviceKind.Headphones => IconKind.Headphones,
            DeviceKind.Gamepad => IconKind.Gamepad,
            DeviceKind.Phone => IconKind.Phone,
            DeviceKind.AirPodLeft => IconKind.AirPodLeft,
            DeviceKind.AirPodRight => IconKind.AirPodRight,
            DeviceKind.AirPodsCase => IconKind.AirPodsCase,
            DeviceKind.MagicMouse => IconKind.MagicMouse,
            DeviceKind.Trackpad => IconKind.Trackpad,
            DeviceKind.Drive => IconKind.Drive,
            _ => IconKind.Battery,
        };
    }
}
