using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using System.Windows.Shapes;

namespace EdgeMixer
{
    static class Ui
    {
        /// <summary>A scroll area without a visible bar that moves by the size of the wheel event (the stock one moves
        /// by the same three lines for every small touchpad event).</summary>
        public static ScrollViewer Scroll(UIElement content)
        {
            var s = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, Content = content };
            s.PreviewMouseWheel += (_, e) => { e.Handled = true; s.ScrollToVerticalOffset(s.VerticalOffset - e.Delta / 120.0 * 48); };
            return s;
        }

        static int _wheel;
        static long _wheelAt;

        /// <summary>Shift is held. The panel is not the active window, so WPF does not know the keys: Windows is asked.</summary>
        internal static Func<bool> Shift = () => GetAsyncKeyState(0x10) < 0;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        /// <summary>How much a wheel event changes the volume: 1 % for a notch (120), 5 % with Shift. Touchpads and smooth wheels send
        /// many small parts of a notch; they are summed up and given out in whole percents.</summary>
        public static double WheelStep(System.Windows.Input.MouseWheelEventArgs e)
        {
            long now = Environment.TickCount64;
            if (now - _wheelAt > 400 || Math.Sign(e.Delta) != Math.Sign(_wheel)) _wheel = 0;   // a new movement
            _wheelAt = now;
            _wheel += e.Delta;
            int one = Shift() ? 24 : 120;   // how much of a turn makes one percent
            int percents = _wheel / one;
            _wheel -= percents * one;
            return percents * 0.01;
        }

        /// <summary>Geist for every text in the app: it comes with it (see fonts/make.py). Letters it has not (Arabic, Chinese,
        /// Japanese) are taken from the fonts of Windows.</summary>
        public static readonly FontFamily Text = new FontFamily(new Uri("pack://application:,,,/Hubby;component/"), "./fonts/#Geist, Segoe UI");
        /// <summary>Names and headings: anything lighter looks like ordinary text on an ordinary screen.</summary>
        public static readonly FontWeight Strong = FontWeights.Bold;
        /// <summary>Between the text and the names: the names in the mixer and the number in the pill of a slider.</summary>
        public static readonly FontWeight Medium = FontWeights.Medium;
        public static readonly FontFamily Display = Text;
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        // type scale: five text styles for the whole app (Geist, sizes and line heights in px)
        //   Heading  — "Настройки", the hover-card title:            15 Bold,     line 28
        //   Section  — a name in a frame or a drop, "Hubby 0.1.9":  15 Bold,     line 20
        //   Block    — the title over a frame, "Внешний вид":       15 Medium,   line 20 (see OverlayWindow.BlockTitle)
        //   Body     — rows, values, device and window names:        15 Regular,  line 20
        //   Footnote — explanations ("В панели видны…"), grey:      13 Regular,  line 18
        public const double FsHeading = 15, LhHeading = 28;
        public const double FsSection = 15, LhSection = 20;
        public const double FsBody = 15, LhBody = 20;
        public const double FsFootnote = 13, LhFootnote = 18;
        public const double FsRing = 12.5;    // ring label (currently hidden)
        //   Page title — "Настройки": Geist Bold 24, line 28, letter spacing −0.3 (see TrackedText)
        public const double FsPageTitle = 24, LhPageTitle = 28, TrackPageTitle = -0.3;
        public static readonly FontFamily PageTitleFont = Text;

        /// <summary>Letters keep the distances of the font; only their heights are set on whole pixels (see fonts/make.py).
        /// Set on whole pixels sideways too, they stand at uneven distances.</summary>
        public static void Sharpen(DependencyObject root)
        {
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            TextOptions.SetTextHintingMode(root, TextHintingMode.Fixed);
        }

        public enum Style { Heading, Section, Block, Body, Footnote }

        /// <summary>A text block in one of the app text styles; the line height is fixed (block line height).</summary>
        public static TextBlock Styled(string text, Style style, Brush fg)
        {
            var (size, lh, weight) = style switch
            {
                Style.Heading => (FsHeading, LhHeading, Strong),
                Style.Section => (FsSection, LhSection, Strong),
                Style.Block => (FsSection, LhSection, Medium),
                Style.Footnote => (FsFootnote, LhFootnote, FontWeights.Normal),
                _ => (FsBody, LhBody, FontWeights.Normal),
            };
            var t = T(text, size, fg, weight);
            t.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            t.LineHeight = lh;
            return t;
        }

        /// <summary>
        /// Text inside a shape is centred by its line box, which sits low because of the descender space.
        /// Lift it so the letters themselves sit in the optical middle of the shape.
        /// </summary>
        public static T CenterIn<T>(T tb) where T : TextBlock
        {
            tb.VerticalAlignment = VerticalAlignment.Center;
            tb.Margin = new Thickness(tb.Margin.Left, tb.Margin.Top, tb.Margin.Right, tb.Margin.Bottom + Math.Round(tb.FontSize * 0.14));
            return tb;
        }

        static readonly KeySpline HoverEase = new KeySpline(0.25, 0.1, 0.25, 1);   // CSS "ease", for colour changes

        /// <summary>
        /// Hover highlight for text: the brush brightens/dims over 150 ms ("ease"), retargeting from its current
        /// colour if the pointer comes and goes quickly. Without animation it switches at once (theme changes).
        /// </summary>
        public static void FadeInk(SolidColorBrush b, Color to, bool animate, int ms = 150)
        {
            if (!animate)
            {
                b.BeginAnimation(SolidColorBrush.ColorProperty, null);
                b.Color = to;
                return;
            }
            var a = new ColorAnimationUsingKeyFrames();
            a.KeyFrames.Add(new SplineColorKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), HoverEase));
            b.BeginAnimation(SolidColorBrush.ColorProperty, a, HandoffBehavior.SnapshotAndReplace);
        }

        /// <summary>A text that has just been changed comes up from nothing.</summary>
        public static void FadeIn(UIElement e) =>
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { FillBehavior = FillBehavior.Stop });

        public static SolidColorBrush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static TextBlock T(string text, double size, Brush fg, FontWeight? weight = null, FontFamily family = null)
        {
            return new TextBlock
            {
                Text = text, FontSize = size, Foreground = fg, FontFamily = family ?? Text,
                FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
            };
        }

        /// <summary>Round button (Dim.Button) with a vector icon.</summary>
        /// <summary>A click counts only if the button is released where it was pressed; moving away cancels it.
        /// <paramref name="press"/> reports the pressed state for feedback.</summary>
        public static void Click(FrameworkElement el, Action click, Action<bool> press = null)
        {
            Access.Add(el).Press = click;
            bool down = false;
            el.MouseLeftButtonDown += (_, e) => { e.Handled = true; down = true; press?.Invoke(true); Ptr.Capture(el); };
            el.MouseLeftButtonUp += (_, e) =>
            {
                if (!down) return;
                e.Handled = true;
                down = false;
                press?.Invoke(false);
                bool inside = Inside(el, e);
                Ptr.Release(el);
                if (inside) click();
            };
            el.LostMouseCapture += (_, __) => { if (!down) return; down = false; press?.Invoke(false); };
        }

        /// <summary>Follows the pointer over an element that lights up: <paramref name="paint"/> gets every new state.
        /// Returns what <see cref="Click"/> has to call as its press. A disabled element stays at rest.</summary>
        public static Action<bool> Lights(FrameworkElement el, Action<Lighting> paint, Func<bool> enabled = null)
        {
            bool over = false, down = false, inside = false;
            bool On() => enabled == null || enabled();
            el.MouseEnter += (_, __) => { over = true; if (On()) paint(Lighting.Hover); };
            el.MouseLeave += (_, __) => { over = false; paint(Lighting.Rest); };
            // while it holds the pointer there is no MouseLeave
            el.MouseMove += (_, e) =>
            {
                if (!down || Inside(el, e) == inside) return;
                inside = !inside;
                paint(inside ? Lighting.Pressed : Lighting.Rest);
            };
            return press =>
            {
                if (press && !On()) return;
                if (!press && !down) return;
                down = press;
                if (press) inside = true;
                // a release comes while the element still holds the pointer, a lost capture after it
                paint(press ? Lighting.Pressed : over && inside && On() && Ptr.Holds(el) ? Lighting.Hover : Lighting.Rest);
            };
        }

        public static bool Inside(UIElement el, MouseEventArgs e) => new Rect(el.RenderSize).Contains(Ptr.Pos(e, el));

        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            if (t == 0) return a;
            if (t == 1) return b;
            byte L(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
            return Color.FromArgb(L(a.A, b.A), L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
        }

        public static double CapHeight(TextBlock t) =>
            new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch).CapsHeight * t.FontSize;

        /// <summary>Top of a one-line text block whose capitals are centred on <paramref name="midY"/>.</summary>
        public static double CapTop(TextBlock t, double midY) => midY + CapHeight(t) / 2 - t.FontFamily.Baseline * t.FontSize;

        /// <summary>Places the text in a box of the given height with its capitals in the middle.</summary>
        public static TextBlock CapCentred(TextBlock t, double height)
        {
            t.VerticalAlignment = VerticalAlignment.Top;
            t.Margin = new Thickness(0, CapTop(t, height / 2), 0, 0);
            return t;
        }

        /// <summary>A picture beside a name or on a button that has one.</summary>
        public static Image Picture(ImageSource src, double size)
        {
            var img = new Picture { Source = src, Width = size, Height = size, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }

        /// <summary>The size the element wants for what it holds now. After a new text only the text itself is marked for
        /// measuring until the next layout, so Measure on a container would answer with the size from before.</summary>
        public static Size Wanted(UIElement el)
        {
            static void Forget(DependencyObject o)
            {
                (o as UIElement)?.InvalidateMeasure();
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Forget(VisualTreeHelper.GetChild(o, i));
            }
            Forget(el);
            el.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return el.DesiredSize;
        }

        public static double Smooth(double x)
        {
            x = Math.Clamp(x, 0, 1);
            return x * x * (3 - 2 * x);
        }
    }

    /// <summary>A button with a word on it, a capsule of 32 without an outline. There are two kinds: the main one is light, the second one dark
    /// (<see cref="Theme.BtnBg"/>, <see cref="Theme.SideBg"/>).</summary>
    sealed class TextButton : ABorder
    {
        readonly TextBlock _word = Ui.CenterIn(Ui.T("", Ui.FsBody, Theme.BtnFg, Ui.Medium));
        Lighting _light;
        bool _main, _usable = true;

        const double SignGap = 6;
        readonly VectorIcon _sign;

        /// <param name="sign">A small sign before the word.</param>
        public TextButton(bool main, Action click, IconKind? sign = null, double size = 0)
        {
            Height = Dim.TextButton;
            CornerRadius = new CornerRadius(Dim.TextButton / 2);
            Padding = new Thickness(Dim.TextButtonPad, 0, Dim.TextButtonPad, 0);
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Left;
            if (sign is not IconKind kind) Child = _word;
            else
            {
                _sign = new VectorIcon(kind, size, Theme.Text) { Margin = new Thickness(0, 0, SignGap, 0), VerticalAlignment = VerticalAlignment.Center };
                Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _sign, _word } };
            }
            _main = main;
            Ui.Click(this, () => { if (_usable) click(); }, Ui.Lights(this, l => { _light = l; Paint(); }, () => _usable));
            var a = Access.Of(this);
            a.Radius = Dim.TextButton / 2;
            a.Enabled = () => _usable;
            a.Name = () => Word;
            Paint();
        }

        public string Word { get => _word.Text; set => _word.Text = value; }
        /// <summary>How wide it is without the room at its sides.</summary>
        public double Bare => Ui.Wanted(_word).Width + (_sign == null ? 0 : _sign.Width + SignGap);
        public Brush Ink => _word.Foreground;
        public bool Main { get => _main; set { if (_main == value) return; _main = value; Paint(); } }
        public bool Usable
        {
            get => _usable;
            set
            {
                if (_usable == value) return;
                _usable = value;
                _light = value && IsMouseOver ? Lighting.Hover : Lighting.Rest;
                Paint();
            }
        }

        void Paint()
        {
            Cursor = _usable ? Cursors.Hand : Cursors.Arrow;
            Background = _light switch
            {
                Lighting.Hover => _main ? Theme.BtnHover : Theme.SideHover,
                Lighting.Pressed => _main ? Theme.BtnPress : Theme.SidePress,
                _ => _main ? Theme.BtnBg : Theme.SideBg,
            };
            _word.Foreground = !_usable ? Theme.Text3 : _main ? Theme.BtnFg : Theme.Text;
            if (_sign != null) _sign.Brush = _word.Foreground;
        }
    }

    /// <summary>Not there for a screen reader: it would only say "image".</summary>
    sealed class Picture : Image
    {
        protected override AutomationPeer OnCreateAutomationPeer() => null;
    }

    /// <summary>Where the pointer is and who holds it. The self-test stands in for the mouse here.</summary>
    enum Lighting { Rest, Hover, Pressed }

    static class Ptr
    {
        public static Func<UIElement, Point> Test;   // the pointer in the coordinates of an element
        public static UIElement Held;                // the element that holds the pointer during a test
        public static Point Pos(MouseEventArgs e, UIElement el) => Test != null ? Test(el) : e.GetPosition(el);
        public static void Capture(UIElement el) { if (Test != null) Held = el; else el.CaptureMouse(); }
        public static void Release(UIElement el) { if (Test != null) Held = null; else el.ReleaseMouseCapture(); }
        public static bool Holds(UIElement el) => Test != null ? Held == el : el.IsMouseCaptured;
        public static bool Busy => Test != null ? Held != null : Mouse.Captured != null;
    }

    /// <summary>
    /// An icon that shows that its sound is off: it fades. The bell and the microphone have no colour to lose, so they are
    /// crossed out as well: a line is drawn across them from the top left, with a gap cut out of the icon along both sides.
    /// The line has the colour of the ring of a muted app. The icon of an app only fades, as in the mixer.
    /// The speaker is not crossed out: its waves turn into a small cross (see <see cref="VectorIcon"/>).
    /// </summary>
    sealed class SlashHost : Grid
    {
        readonly Grid _inner = new Grid();
        readonly Line _line = new Line { StrokeThickness = 2.2, Stroke = Theme.Text3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
        readonly VectorIcon _sign;   // a drawn sign, null for the picture of an app
        readonly double _box, _size;
        double _v = -1;

        public SlashHost(FrameworkElement icon, double box, double size)
        {
            Width = Height = _box = box;
            _size = size;
            _sign = icon as VectorIcon;
            _inner.Children.Add(icon);
            Children.Add(_inner);
            Children.Add(_line);
            Set(0);
        }

        /// <summary>What is drawn now, for the self-test.</summary>
        internal (bool Line, bool Cut, double Opacity) Drawn => (_line.Visibility == Visibility.Visible, _inner.Clip != null, _inner.Opacity);

        /// <param name="v">How far the sound is off: 0 — on, 1 — faded, and crossed out if it is the bell or the microphone.</param>
        public void Set(double v)
        {
            if (v == _v) return;
            _v = v;
            _inner.Opacity = 1 - 0.65 * v;
            if (_sign != null) _sign.Muted = v;
            bool line = v > 0.01 && _sign?.Kind is IconKind.Bell or IconKind.Mic;
            _line.Visibility = line ? Visibility.Visible : Visibility.Collapsed;
            if (!line) { _inner.Clip = null; return; }
            // from corner to corner of the icon, a bit shorter, because the bell and the microphone are narrow
            double inset = _size * 0.13;
            double a = (_box - _size) / 2 + inset, b = a + (_size - 2 * inset) * v;
            _line.X1 = _line.Y1 = a;
            _line.X2 = _line.Y2 = b;
            var gap = new LineGeometry(new Point(a, a), new Point(b, b)).GetWidenedPathGeometry(
                new Pen(Brushes.Black, 5.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            _inner.Clip = Geometry.Combine(new RectangleGeometry(new Rect(-4, -4, _box + 8, _box + 8)), gap, GeometryCombineMode.Exclude, null);
        }
    }

    /// <summary>
    /// The "liquid" body: a column glued to the screen edge plus a card that flows out of it.
    /// Joints get concave fillets, which is what makes the shape read as one drop of ink.
    /// </summary>
    public sealed class LiquidShape : FrameworkElement
    {
        public double Edge;
        public double ColW, ColTop, ColBottom;
        public double CardW, CardTop, CardBottom;
        public double CardRadius = Dim.CardRadius;
        /// <summary>How far the card is out in the end: the corners of the column give way in step with it.</summary>
        public double CardFull = 90;
        /// <summary>How much of its corner the column keeps at its top and bottom, 1 to 0, moved by springs of their own. The
        /// gap to the card alone must not decide: it only matters at the end of the way, so the corner used to snap.</summary>
        public double TopShare = 1, BottomShare = 1;
        /// <summary>A second part that flows out of an open panel along the screen edge: above it, or below it if negative.</summary>
        public double TabW, TabH;
        /// <summary>The card with news, a second one out of the column. It stands at its button, only its width moves.</summary>
        public double NewsW, NewsTop, NewsBottom, NewsFull = 90;
        /// <summary>The part of the top corner in the last picture, for the self-test.</summary>
        internal double TopDrawn { get; private set; } = 1;

        public LiquidShape() : this(false) { }

        /// <param name="still">only asked for its outlines, never shown</param>
        LiquidShape(bool still)
        {
            if (still) return;
            // The shape is drawn in several overlapping pieces, so its edge is made by an effect on the whole
            // element (one outline for the union) rather than by stroking each piece.
            UpdateEdge();
            Theme.Changed += UpdateEdge;
        }

        double _folded;
        DropShadowEffect _rim;
        const double RimShare = 0.22;
        /// <summary>1: the folded handle, 0: the panel. The handle has no light rim, it comes with the panel.</summary>
        public double Folded
        {
            set
            {
                if (_folded == value) return;
                _folded = value;
                Rim();
            }
        }
        void Rim()
        {
            if (_rim == null) return;
            _rim.Opacity = RimShare * (1 - _folded);
            var now = _folded > 0.995 ? null : _rim;
            if (Effect != now) Effect = now;
        }

        void UpdateEdge()
        {
            _rim = null;
            Effect = Theme.Glass ? null
                // high contrast: a full line around the panel
                : Theme.HighContrast ? new DropShadowEffect { Color = Theme.Text.Color, ShadowDepth = 0, BlurRadius = 3, Opacity = 1 }
                : Theme.Current == 2
                // light: soft elevation, so the panel separates from white windows behind it
                ? new DropShadowEffect { Color = Colors.Black, Direction = 270, ShadowDepth = 2, BlurRadius = 12, Opacity = 0.14 }
                // dark: depth shadows vanish, so a faint light rim marks the edge instead
                : _rim = new DropShadowEffect { Color = Colors.White, ShadowDepth = 0, BlurRadius = 1.5, Opacity = RimShare };
            Rim();
        }

        // One fill for all the pieces, which overlap: drawn one after another, the soft pixels of an edge that lies between two
        // pixels of the screen (at 125 %) came out darker where there were more pieces, a step of one pixel beside the column.
        // The outlines all run the same way round, or an overlap would be a hole.
        protected override void OnRender(DrawingContext dc)
        {
            var all = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var g in Pieces()) all.Children.Add(g);
            all.Freeze();
            dc.DrawGeometry(Theme.Body, null, all);
        }

        /// <summary>The body as overlapping outlines.</summary>
        public IEnumerable<Geometry> Pieces()
        {
            if (ColW < 0.5) yield break;
            double W = Edge;
            double colLeft = W - ColW;
            double colH = ColBottom - ColTop;
            double R = Math.Min(Dim.ColRadius, Math.Min(ColW / 2, colH / 2));
            bool card = CardW > 0.5 && CardBottom - CardTop > 1;

            double cardTop = CardTop, cardBottom = CardBottom;
            double rTop = R, rBot = R;
            double fTop = 0, fBot = 0;
            // The card sprouts as a round drop: its corner radius is limited only by its height, never by how far
            // it has come out, so a thin sprout is a half-pill instead of a tall tab with pinched corners. The
            // joint fillets appear only once the card edge has a straight run next to the column to attach to.
            double rcMax = Math.Min(CardRadius, (CardBottom - CardTop) / 2);
            double fj = Math.Clamp(CardW - rcMax, 0, Dim.JointFillet);
            if (card && cardBottom > ColTop && cardTop < ColBottom)
            {
                // A tiny gap between card and column edges would leave a step; let it melt shut smoothly. The melt
                // only takes hold as the card comes out: a sprout stays a drop around its ring even when the column
                // is barely taller than the card (one app), instead of snapping to the column's full height.
                double melt = Ui.Smooth(CardW / 90);
                double gt = cardTop - ColTop;
                if (gt > 0 && gt < Merge) cardTop -= gt * (1 - Ui.Smooth(gt / Merge)) * melt;
                double gb = ColBottom - cardBottom;
                if (gb > 0 && gb < Merge) cardBottom += gb * (1 - Ui.Smooth(gb / Merge)) * melt;

                // Column corner and joint fillet share the gap, so together they form one clean S-curve.
                // The springs lead; the room that is there now is the limit, or the two curves would cut into each other.
                double topGap = cardTop - ColTop, botGap = ColBottom - cardBottom, half = Ui.Smooth(CardW / CardFull);
                // The column corner gives way to the card only as the card comes out: a small bud near the corner
                // leaves it round, so the corner neither goes square mid-way nor snaps back round at the end.
                double kTop = Math.Clamp(Math.Min(TopShare, 1 + (Room(topGap, R, fj) - 1) * half), 0, 1);
                double kBot = Math.Clamp(Math.Min(BottomShare, 1 + (Room(botGap, R, fj) - 1) * half), 0, 1);
                TopDrawn = kTop;
                rTop = R * kTop;
                rBot = R * kBot;
                fTop = Math.Clamp(topGap - rTop, 0, fj * kTop);
                fBot = Math.Clamp(botGap - rBot, 0, fj * kBot);
            }
            bool news = NewsW > 0.5 && NewsBottom - NewsTop > 1;
            double rNews = Math.Min(Dim.CardRadius, (NewsBottom - NewsTop) / 2), nTop = 0, nBot = 0;
            if (news)
            {
                double f = Math.Clamp(NewsW - rNews, 0, Dim.JointFillet), half = Ui.Smooth(NewsW / NewsFull);
                double topGap = NewsTop - ColTop, botGap = ColBottom - NewsBottom;
                double kTop = Math.Clamp(1 + (Room(topGap, R, f) - 1) * half, 0, 1), kBot = Math.Clamp(1 + (Room(botGap, R, f) - 1) * half, 0, 1);
                rTop = Math.Min(rTop, R * kTop);
                rBot = Math.Min(rBot, R * kBot);
                nTop = Math.Clamp(topGap - rTop, 0, f * kTop);
                nBot = Math.Clamp(botGap - rBot, 0, f * kBot);
            }

            yield return RoundedLeft(colLeft, ColTop, W + 2, ColBottom, rTop, rBot);

            double topY = card ? Math.Min(ColTop, cardTop) : ColTop;
            double botY = card ? Math.Max(ColBottom, cardBottom) : ColBottom;
            if (card && Math.Abs(TabH) > 0.5)
            {
                double r = Math.Min(Dim.CardRadius, Math.Abs(TabH) / 2), left = W - TabW, f = Math.Min(Dim.JointFillet, Math.Abs(TabH) - r);
                if (TabH > 0)
                {
                    yield return RoundedLeft(left, topY - TabH, W + 2, topY + 1, r, 0);
                    if (f > 0.3) yield return FilletUp(left, topY, f);
                    topY -= TabH;
                }
                else
                {
                    yield return RoundedLeft(left, botY - 1, W + 2, botY - TabH, 0, r);
                    if (f > 0.3) yield return FilletDown(left, botY, f);
                    botY -= TabH;
                }
            }
            double fe = Math.Min(Dim.EdgeFillet, ColW * 0.9);
            if (fe > 0.5)
            {
                yield return FilletUp(W, topY, fe);
                yield return FilletDown(W, botY, fe);
            }

            if (news)
            {
                yield return RoundedLeft(colLeft - NewsW, NewsTop, W + 2, NewsBottom, rNews, rNews);
                if (nTop > 0.3) yield return FilletUp(colLeft, NewsTop, nTop);
                if (nBot > 0.3) yield return FilletDown(colLeft, NewsBottom, nBot);
            }
            if (!card) yield break;
            double cardLeft = colLeft - CardW;
            double cardH = cardBottom - cardTop;
            double rc = Math.Min(rcMax, cardH / 2);
            yield return RoundedLeft(cardLeft, cardTop, W + 2, cardBottom, rc, rc);

            if (fTop > 0.3) yield return FilletUp(colLeft, cardTop, fTop);
            if (fBot > 0.3) yield return FilletDown(colLeft, cardBottom, fBot);
        }

        /// <summary>The outlines of the folded handle; its right side is at x, its middle at y.</summary>
        internal static IEnumerable<Geometry> Handle(double x, double y, double w, double h) =>
            new LiquidShape(still: true) { Edge = x, ColW = w, ColTop = y - h / 2, ColBottom = y + h / 2 }.Pieces();

        /// <summary>The part of a corner and a fillet that fits into the gap between them: 1 if both fit whole.</summary>
        static double Room(double gap, double r, double f) => gap <= 0 ? 0 : r + f < 0.001 ? 1 : Math.Min(1, gap / (r + f));

        /// <summary>The share of its corner the column keeps once a card has come out with this gap to the column's end.</summary>
        public static double ShareAt(double gap) => Room(gap < Merge ? gap * Ui.Smooth(gap / Merge) : gap, Dim.ColRadius < Dim.ColW / 2 ? Dim.ColRadius : Dim.ColW / 2, Dim.JointFillet);
        /// <summary>A gap between the ends of the card and of the column that is smaller than this has no room for a clean curve.</summary>
        public const double Merge = 24;

        static Geometry RoundedLeft(double l, double t, double r, double b, double rt, double rb)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(r, t), true, true);
                c.LineTo(new Point(l + rt, t), false, false);
                if (rt > 0.01) c.ArcTo(new Point(l, t + rt), new Size(rt, rt), 0, false, SweepDirection.Counterclockwise, false, false);
                c.LineTo(new Point(l, b - rb), false, false);
                if (rb > 0.01) c.ArcTo(new Point(l + rb, b), new Size(rb, rb), 0, false, SweepDirection.Counterclockwise, false, false);
                c.LineTo(new Point(r, b), false, false);
            }
            g.Freeze();
            return g;
        }

        static Geometry FilletUp(double x, double y, double f)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x + 1, y - f), true, true);
                c.LineTo(new Point(x, y - f), false, false);
                c.ArcTo(new Point(x - f, y), new Size(f, f), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(x - f, y + 1), false, false);
                c.LineTo(new Point(x + 1, y + 1), false, false);
            }
            g.Freeze();
            return g;
        }

        static Geometry FilletDown(double x, double y, double f)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x + 1, y + f), true, true);
                c.LineTo(new Point(x + 1, y - 1), false, false);
                c.LineTo(new Point(x - f, y - 1), false, false);
                c.LineTo(new Point(x - f, y), false, false);
                c.ArcTo(new Point(x, y + f), new Size(f, f), 0, false, SweepDirection.Clockwise, false, false);
            }
            g.Freeze();
            return g;
        }
    }

    /// <summary>The round base shared by every circular control: disc + track ring, Dim.Ring in size.</summary>
    public sealed class RingBase : Grid
    {
        public readonly Ellipse Track;
        /// <param name="disc">off where the ring lies in a frame of its own</param>
        public RingBase(bool disc = true)
        {
            Width = Height = Dim.Ring;
            if (disc) Children.Add(new Ellipse { Fill = Theme.Disc });
            Track = new Ellipse { Stroke = Theme.Track, StrokeThickness = Dim.RingStroke };
            Children.Add(Track);
        }
    }

    /// <summary>A volume ring: disc, track, coloured arc and icon.</summary>
    public sealed class RingItem
    {
        const double D = Dim.Ring;
        const double Stroke = Dim.RingStroke;
        /// <summary>How much a button grows under the pointer.</summary>
        public const double Grow = 0.06;

        public readonly AudioApp App;
        public readonly Grid Root;
        public readonly Spring Offset = new Spring(0, Motion.K, Motion.D, 0.05);
        public readonly Spring Appear = new Spring(0, Motion.K, Motion.D, 0.002);
        public readonly Spring Vol = new Spring(0, 420, 38, 0.0005);
        public readonly Spring Hover = new Spring(0, Motion.K, Motion.D, 0.002);
        public bool Removing;
        public double PeakShown;

        readonly Path _arc;
        readonly Path _glow;   // soft copy of the arc itself, so the glow never sits outside the ring
        readonly SlashHost _icon;
        readonly Tween _mute;   // 1 — the sound is off
        /// <summary>"Соло" is on for this app: 1 with its badge. The badge is as high as the "+7" of the mixer, at the same place:
        /// it sits on the ring like the red dot of the devices, so the button does not get larger by it.</summary>
        public readonly Spring Solo = new Spring(0, Motion.K, Motion.D, 0.002);
        /// <summary>1 with the badge of the app that plays: this ring stands in for the player. With "Соло" it is at the left.</summary>
        public readonly Spring Plays = new Spring(0, Motion.K, Motion.D, 0.002);
        const double BadgeSize = 16, BadgeGap = 2.5;
        static readonly Point AtRight = new Point(D - BadgeSize / 2, D - BadgeSize / 2), AtLeft = new Point(BadgeSize / 2, D - BadgeSize / 2);
        readonly Grid _body = new Grid();   // everything the gap around the badges is cut out of
        (double Solo, double Plays, bool Left) _badges;
        bool _playsLeft;
        internal readonly Border SoloBadge, PlayBadge;
        /// <summary>What the badge shows: bars while it plays, what a click does while it is paused or pointed at.</summary>
        public readonly DancingBars Bars = new DancingBars(3, 2, 3, 2.5, 5.5, BadgeSize, Theme.OnInk);
        readonly VectorIcon _playMark, _pauseMark;
        /// <summary>A click or Enter.</summary>
        public Action Press;
        /// <summary>What a screen reader says after the name.</summary>
        public Func<string> More = () => "";
        readonly ScaleTransform _scale = new ScaleTransform(1, 1);
        readonly SolidColorBrush _arcBrush;
        readonly SolidColorBrush _glowBrush;   // follows the theme for mono rings (Update refreshes it)
        double _lastArc = -1;

        public RingItem(AudioApp app)
        {
            App = app;
            Root = new AGrid { Width = Dim.ColW, Height = Dim.ItemH, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            if (app.IsMaster) Loc.Name(Root, "Общая громкость", "Main volume");
            else if (app.IsMic) Loc.Name(Root, "Микрофон", "Microphone");
            else if (app.IsSystem) Loc.Name(Root, "Системные звуки", "System sounds");
            else AutomationProperties.SetName(Root, app.Name);
            var acc = Access.Add(Root);
            acc.Round = D;
            acc.Name = () => AutomationProperties.GetName(Root) + More() + (Solo.Target > 0 ? Loc.S(", Соло", ", Solo") : "") + (app.Mute ? Loc.S(", звук выключен", ", muted") : "");
            Press = () => app.Mute = !app.Mute;
            acc.Press = () => Press();
            acc.Value = () => app.Volume;
            Root.RenderTransform = _scale;
            Root.RenderTransformOrigin = new Point(0.5, D / 2 / Dim.ItemH);

            var ring = new Grid { Width = D, Height = D, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
            _arcBrush = new SolidColorBrush(app.Accent);
            _glowBrush = new SolidColorBrush(app.Mono ? Theme.Ink.Color : app.Accent);
            _glow = new Path
            {
                Stroke = _glowBrush, StrokeThickness = Stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Opacity = 0, Effect = new BlurEffect { Radius = 5 }, IsHitTestVisible = false,
            };
            _body.Children.Add(_glow);
            _body.Children.Add(new RingBase());
            _arc = new Path { Stroke = _arcBrush, StrokeThickness = Stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            _body.Children.Add(_arc);
            ring.Children.Add(_body);

            FrameworkElement icon = app.Icon != null ? Ui.Picture(app.Icon, Dim.RingIcon)
                : new VectorIcon(app.IsMaster ? IconKind.SpeakerWaves : app.IsSystem ? IconKind.Bell : app.IsMic ? IconKind.Mic : IconKind.AppTile, 20, Theme.Ink);
            _icon = new SlashHost(icon, D, 20);
            _mute = new Tween(app.Mute ? 1 : 0);
            _body.Children.Add(_icon);
            Border Badge(UIElement child) => new Border
            {
                Width = BadgeSize, Height = BadgeSize, CornerRadius = new CornerRadius(BadgeSize / 2), Background = Theme.Ink, IsHitTestVisible = false,
                Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(0, 0), Child = child,
            };
            VectorIcon Mark(IconKind kind, double size) => new VectorIcon(kind, size, Theme.OnInk) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            SoloBadge = Badge(Mark(IconKind.Headphones, 10.5));
            (_playMark, _pauseMark) = (Mark(IconKind.Play, 8), Mark(IconKind.Pause, 8));
            PlayBadge = Badge(new Grid { Children = { Bars, _playMark, _pauseMark } });
            ring.Children.Add(SoloBadge);
            ring.Children.Add(PlayBadge);
            Root.Children.Add(ring);
        }

        Color Ink => App.Mono ? Theme.Ink.Color : App.Accent;
        public double MuteShown => _mute.Value;
        /// <summary>How the icon is drawn now, for the self-test.</summary>
        internal (bool Line, bool Cut, double Opacity) IconDrawn => _icon.Drawn;

        readonly Tween _playing = new Tween(0), _pointed = new Tween(0);

        /// <summary>"Play" while it is paused, dancing bars while it plays, "pause" under the pointer.</summary>
        public bool StepMarks(double dt, bool playing, bool pointed)
        {
            double on = playing ? 1 : 0, at = pointed ? 1 : 0;
            if (PlayBadge.Visibility != Visibility.Visible) { _playing.Snap(on); _pointed.Snap(at); }
            if (_playing.Target != on) _playing.Go(on, playing ? 260 : 220, curve: Curve.Gentle, always: true);
            if (_pointed.Target != at) _pointed.Go(at, pointed ? 200 : 280, curve: Curve.Gentle, always: true);
            bool moving = _playing.Step(dt) | _pointed.Step(dt);
            double p = _playing.Value, h = _pointed.Value, pause = Ui.Smooth(p * 1.5 - 0.5);
            _playMark.Opacity = 1 - Ui.Smooth(p * 1.5);
            _pauseMark.Opacity = pause * Ui.Smooth(h * 1.5 - 0.5);
            Bars.Opacity = pause * (1 - Ui.Smooth(h * 1.5));
            return moving;
        }

        public bool StepBadges(double dt, bool solo, bool plays)
        {
            Solo.Target = solo ? 1 : 0;
            // it changes sides only while it is not seen
            if (Plays.Value < 0.02) _playsLeft = solo;
            Plays.Target = plays && _playsLeft == solo ? 1 : 0;
            bool moving = Solo.Step(dt) | Plays.Step(dt);
            return moving || plays && Plays.Target == 0;
        }

        /// <summary>The badges grow out of the ring, and the gaps around them with them.</summary>
        void ShowBadges()
        {
            var now = (Solo: Math.Max(0, Solo.Value), Plays: Math.Max(0, Plays.Value), Left: _playsLeft);
            if (now == _badges) return;
            _badges = now;
            Geometry cut = null;
            void Show(Border badge, Point at, double t)
            {
                badge.Visibility = t > 0.005 ? Visibility.Visible : Visibility.Collapsed;
                badge.Margin = new Thickness(at.X - BadgeSize / 2, at.Y - BadgeSize / 2, 0, 0);
                var scale = (ScaleTransform)badge.RenderTransform;
                scale.ScaleX = scale.ScaleY = t;
                if (t <= 0.005) return;
                double r = (BadgeSize / 2 + BadgeGap) * t;
                // the glow is softer than the ring and reaches past it
                cut = new CombinedGeometry(GeometryCombineMode.Exclude, cut ?? new RectangleGeometry(new Rect(-12, -12, D + 24, D + 24)), new EllipseGeometry(at, r, r));
            }
            Show(SoloBadge, AtRight, now.Solo);
            Show(PlayBadge, now.Left ? AtLeft : AtRight, now.Plays);
            _body.Clip = cut;
        }

        public void Update(double dt)
        {
            float peak = App.Peak;
            bool mute = App.Mute;
            PeakShown = Math.Max(peak, PeakShown - dt * 1.6);

            double v = Vol.Value;
            if (Math.Abs(v - _lastArc) > 0.0005)
            {
                _arc.Data = _glow.Data = Arc(v);
                _lastArc = v;
            }
            double m = mute ? 1 : 0;
            if (_mute.Target != m) _mute.Go(m, mute ? 220 : 180);
            _mute.Step(dt);
            _icon.Set(_mute.Value);
            ShowBadges();
            var want = Ui.Mix(Ink, Theme.Text3.Color, _mute.Value);
            if (_arcBrush.Color != want) _arcBrush.Color = want;
            var glow = Ink;
            if (_glowBrush.Color != glow) _glowBrush.Color = glow;
            _glow.Opacity = mute ? 0 : Math.Min(1, PeakShown * 1.4) * 0.6;

            double s = (0.55 + 0.45 * Appear.Value) * (1 + Grow * Hover.Value);
            _scale.ScaleX = _scale.ScaleY = s;
            Root.RenderTransformOrigin = new Point(0.5, D / 2 / Root.Height);   // with its name the button is taller
        }

        public static Geometry Arc(double v)
        {
            v = Math.Clamp(v, 0, 1);
            double r = (D - Stroke) / 2, c = D / 2;
            if (v < 0.004) return Geometry.Empty;
            if (v > 0.999) return new EllipseGeometry(new Point(c, c), r, r);
            double a = v * Math.PI * 2;
            var start = new Point(c, c - r);
            var end = new Point(c + r * Math.Sin(a), c - r * Math.Cos(a));
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(r, r), 0, v > 0.5, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }
    }

    /// <summary>One shared spring tuning so every motion in the app feels the same.</summary>
    public static class Motion
    {
        public const double K = 300;
        public const double D = 27;
        /// <summary>Ambient fades (the "playing" glow): critically damped, ~0.8 s, never bounces.</summary>
        public const double AmbientK = 60, AmbientD = 15.5;
        /// <summary>Lagging follow (the glow trailing the volume slider): critically damped, ~1.5 s.</summary>
        public const double FollowK = 9, FollowD = 6;
    }

    /// <summary>
    /// Thin horizontal slider with an accent fill. At rest it is a plain 4 px line without a knob; while the value is being
    /// changed (drag, wheel, or <see cref="Show"/>) a pill that shows the volume (0–100) or the time grows out of the line, like the
    /// YouTube seek bar does when you skip with the keys. 600 ms after the last change it folds back into the line: the text
    /// fades first, then the width closes faster than the height, so the pill passes through a round drop, and what is
    /// left of it fades away.
    /// Windows animations off: the pill appears and disappears without the morph.
    /// </summary>
    public sealed class MiniSlider : AGrid
    {
        /// <summary>The thickness of the line, into which the pill folds, and the pill with the number: the same everywhere.</summary>
        public const double Line = 4, PillH = 22, HostW = 80;
        /// <summary>The pill has a few fixed widths: for 1, 2 and 3 digits of a volume, and for a time as m:ss, mm:ss, h:mm:ss and
        /// hh:mm:ss. It does not change with every digit.</summary>
        public static double PillFor(string text) => text.Contains(':')
            ? text.Length switch { <= 4 => 44, 5 => 52, <= 7 => 66, _ => 74 }
            : text.Length switch { <= 1 => 24, 2 => 32, _ => 38 };
        double _pillW = 38;
        static readonly KeySpline EaseOut = new KeySpline(0.23, 1, 0.32, 1);
        static readonly KeySpline EaseInOut = new KeySpline(0.77, 0, 0.175, 1);

        readonly Border _fill, _rail;
        /// <summary>The line under the knob, where it has not been filled.</summary>
        public Brush Rail { get => _rail.Background; set => _rail.Background = value; }
        readonly Canvas _layer = new Canvas { IsHitTestVisible = false };
        readonly Grid _knobHost = new Grid { Width = HostW };
        readonly Border _knob;
        readonly TextBlock _pct;
        readonly SolidColorBrush _fillBrush;
        readonly SolidColorBrush _knobBrush = new SolidColorBrush();
        readonly SolidColorBrush _pctBrush = new SolidColorBrush();
        readonly DispatcherTimer _idle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        double _value;
        bool _open;
        public bool Dragging { get; private set; }
        public double Value => _value;
        public event Action<double> ValueChanged;
        /// <summary>The pill stays within the slider at both ends, where the line ends.</summary>
        public bool Inside;
        /// <summary>The wheel belongs to the list around the slider.</summary>
        public bool WheelAsScroll;
        public bool ShowsValue => _open;

        /// <summary>Steps of the wheel closer together than this are one change.</summary>
        public static readonly TimeSpan WheelSeries = TimeSpan.FromSeconds(1);
        /// <summary>Where the value before the last change is kept, when several sliders or a ring share it.</summary>
        public Func<double?> ReadBefore;
        public Action<double?> WriteBefore;
        double? _before;
        double? Before
        {
            get => ReadBefore != null ? ReadBefore() : _before;
            set { if (WriteBefore != null) WriteBefore(value); else _before = value; }
        }
        DateTime _pressAt, _wheelAt;
        Point _pressPos;
        double _pressFrom;
        double? _pressBefore;

        double _max = 1;
        /// <summary>What the right end stands for: with 2 it is 200 %. Such a slider has a mark at 100 %, where a drag stops for a moment.</summary>
        public double Max
        {
            set
            {
                _max = value;
                Access.Of(this).Max = value;
                Children.Insert(0, new Border { Width = 2, Height = 10, CornerRadius = new CornerRadius(1), Background = Theme.Rail, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            }
        }

        /// <summary>A step of the wheel over the row of the slider. A muted one stays muted when it is turned down.</summary>
        public void Nudge(double by)
        {
            if (_value == 0 && by <= 0) return;
            Set(From + by / _max, true);
            Show(_value);
        }

        /// <summary>One step of the wheel and of the arrow keys on a slider for the time.</summary>
        public static readonly TimeSpan TimeStep = TimeSpan.FromSeconds(5);
        TimeSpan _length;
        /// <summary>The slider is the time of a track this long, not a volume. The place is given to <see cref="Chosen"/>.</summary>
        public TimeSpan Length
        {
            get => _length;
            set
            {
                if (_length == value) return;
                _length = value;
                Access.Of(this).Step = value > TimeSpan.Zero ? TimeStep / value : 0;
                Layout();
            }
        }
        bool Timed => _length > TimeSpan.Zero;
        /// <summary>The place in the track where the slider was let go, or where the wheel or the keys have come to rest.</summary>
        public event Action<double> Chosen;
        readonly DispatcherTimer _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        /// <summary>A place is being chosen and has not been given out yet: the track that plays must not move the slider.</summary>
        public bool Choosing => Timed && Dragging || _settle.IsEnabled;
        void Settle() { _settle.Stop(); _settle.Start(); }

        /// <summary>m:ss, mm:ss, h:mm:ss or hh:mm:ss.</summary>
        public static string Time(TimeSpan t)
        {
            long s = Math.Max(0, (long)Math.Floor(t.TotalSeconds + 0.001));
            return s < 3600 ? $"{s / 60}:{s % 60:00}" : $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
        }

        /// <summary>The volume itself, where the slider may show 0 because it is muted: the wheel and the keys go on from it.</summary>
        public Func<double> Real;
        double From => Real?.Invoke() ?? _value;

        double _muted;
        /// <summary>0…1 turns the knob grey.</summary>
        public double Muted { set { if (_muted == value) return; _muted = value; Paint(false); } }

        public MiniSlider(Color accent)
        {
            Height = 34;   // 4 px track, but a tall hit target that also holds the pill
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            Children.Add(_rail = new Border { Height = Line, CornerRadius = new CornerRadius(Line / 2), Background = Theme.Rail, VerticalAlignment = VerticalAlignment.Center });
            _fillBrush = new SolidColorBrush(accent);
            _fill = new Border { Height = Line, CornerRadius = new CornerRadius(Line / 2), Background = _fillBrush, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            Children.Add(_fill);

            _pct = new TextBlock
            {
                FontFamily = Ui.Text, FontSize = Ui.FsFootnote, FontWeight = Ui.Medium, Foreground = _pctBrush,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0,
            };
            // the digits, not their line box, stay in the middle of the pill while it grows and folds
            double low = _pct.FontFamily.Baseline * _pct.FontSize - Ui.CapHeight(_pct) / 2 - _pct.FontFamily.LineSpacing * _pct.FontSize / 2;
            _pct.Margin = new Thickness(0, Math.Max(0, -2 * low), 0, Math.Max(0, 2 * low));
            _knob = new Border
            {
                Width = Line, Height = Line, CornerRadius = new CornerRadius(PillH / 2), Background = _knobBrush, Opacity = 0,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = _pct,
            };
            _knobHost.Children.Add(_knob);
            _knob.SizeChanged += (_, __) => { if (Inside) Layout(); };
            _layer.Children.Add(_knobHost);
            Children.Add(_layer);
            _knobBrush.Color = Theme.Knob.Color;
            Theme.Changed += () => { Paint(false); Fill(false); };
            MouseEnter += (_, __) => { _over = true; Fill(true); };
            MouseLeave += (_, __) => { _over = false; Fill(true); };
            Fill(false);

            SizeChanged += (_, __) => Layout();
            Loc.Name(this, "Громкость", "Volume");
            var acc = Access.Add(this);
            acc.Value = () => From;
            acc.PadX = 8;
            acc.PadY = (PillH + 4 - 34) / 2;
            acc.SetValue = v => { if (Timed) Settle(); Set(v, true); Show(v); };
            _settle.Tick += (_, __) => { _settle.Stop(); if (!Dragging) Chosen?.Invoke(_value); };
            _idle.Tick += (_, __) => { _idle.Stop(); if (!Dragging) Morph(false); };

            MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                var p = Ptr.Pos(e, this);
                // the second press of a double click: back to the value before the last change, and with another one forth
                if (!Timed && DateTime.Now - _pressAt < TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime) && (p - _pressPos).Length < 4)
                {
                    _pressAt = default;
                    Set(_pressBefore ?? _pressFrom, true);
                    Before = _pressFrom;
                    Show(_value);
                    return;
                }
                (_pressAt, _pressPos, _pressFrom, _pressBefore) = (DateTime.Now, p, From, Before);
                Dragging = true;
                Ptr.Capture(this);
                FromMouse(p);
                Morph(true);
            };
            MouseMove += (_, e) => { if (Dragging) FromMouse(Ptr.Pos(e, this)); };
            MouseLeftButtonUp += (_, e) => { e.Handled = true; EndDrag(); };
            LostMouseCapture += (_, __) => EndDrag();
            MouseWheel += (_, e) =>
            {
                if (WheelAsScroll) return;
                e.Handled = true;
                if (_value == 0 && e.Delta < 0) return;   // it cannot go lower, and a muted one stays muted
                if (Timed)
                {
                    double steps = Math.Round(Ui.WheelStep(e) * 100);
                    if (steps == 0) return;
                    Settle();   // first: from here on the track that plays does not move the slider
                    Set(_value + steps * (TimeStep / _length), true);
                    Show(_value);
                    return;
                }
                double from = From;
                if (DateTime.Now - _wheelAt > WheelSeries) Before = from;
                _wheelAt = DateTime.Now;
                Set(from + Ui.WheelStep(e), true);
                Show(_value);
            };
        }

        void EndDrag()
        {
            if (!Dragging) return;
            Dragging = false;
            if (Math.Abs(_value - _pressFrom) > 0.004) Before = _pressFrom;
            Ptr.Release(this);
            _idle.Stop();
            _idle.Start();
            if (!Timed) return;
            _settle.Stop();
            Chosen?.Invoke(_value);
        }

        Color _accent = Colors.White;
        double _silent;
        bool _over;
        /// <summary>The colour of the app shows under the pointer and while the volume changes; at rest the line is white,
        /// or dark on the light theme. Without sound it is grey in both.</summary>
        /// <param name="accent">the grey one when there is no sound</param>
        /// <param name="silent">0…1</param>
        public void Tint(Color accent, double silent)
        {
            if (_accent == accent && _silent == silent) return;
            (_accent, _silent) = (accent, silent);
            Fill(false);
        }
        bool Lit => _over || Dragging || _open;
        internal Color FillColor => Lit ? _accent : Ui.Mix(Theme.Ink.Color, _accent, _silent);
        Color _filled;
        void Fill(bool animate)
        {
            if (animate && _filled == FillColor) return;
            Ui.FadeInk(_fillBrush, _filled = FillColor, animate);
        }

        /// <summary>Opens the pill on <paramref name="v"/> and restarts the 600 ms countdown back to the line
        /// (used when the volume changes from elsewhere, e.g. the wheel over the card).</summary>
        public void Show(double v)
        {
            if (!Dragging) { _value = Math.Clamp(v, 0, 1); Layout(); }
            Morph(true);
            _idle.Stop();
            _idle.Start();
        }

        public void SetValue(double v)
        {
            if (Dragging || _settle.IsEnabled) return;
            _value = Math.Clamp(v, 0, 1);
            Layout();
        }

        void FromMouse(Point p)
        {
            double v = p.X / Math.Max(1, ActualWidth);
            Set(_max > 1 && Math.Abs(v * _max - 1) < 0.04 ? 1 / _max : v, true);
        }

        void Set(double v, bool notify)
        {
            _value = Math.Clamp(v, 0, 1);
            Layout();
            if (notify) ValueChanged?.Invoke(_value);
        }

        void Layout()
        {
            double end = Inside ? _knob.Width : Line;
            double cx = end / 2 + _value * Math.Max(0, ActualWidth - end);
            _fill.Width = _value * ActualWidth;   // its end is always under the pill
            Canvas.SetLeft(_knobHost, cx - HostW / 2);
            _knobHost.Height = ActualHeight;
            if (_hushed) return;
            _pct.Text = Timed ? Time(_value * _length) : Math.Round(_value * 100 * _max).ToString();
            double w = PillFor(_pct.Text);
            if (_pillW == w) return;
            _pillW = w;
            if (_open) Anim(_knob, WidthProperty, w, Spring.Reduced ? 0 : 160, EaseOut, 0);
        }

        /// <summary>The pill keeps the theme knob colour (never the fill's accent), with text that stays readable on it.</summary>
        void Paint(bool animate)
        {
            Ui.FadeInk(_knobBrush, Ui.Mix(Theme.Knob.Color, Color.FromRgb(0x8E, 0x8E, 0x93), _muted), animate);
            _pctBrush.Color = Theme.OnKnob;
        }

        bool _hushed;
        /// <summary>The sound is switched off: the pill folds into the line at once, on its way to 0, and its number goes
        /// without counting down.</summary>
        public void Hush()
        {
            if (Dragging) return;
            _idle.Stop();
            Morph(false, hush: true);
        }

        void Morph(bool open, bool hush = false)
        {
            if (_open == open) return;
            _open = open;
            _hushed = hush;
            if (open) Layout();   // the number has stood still since the sound went
            Paint(true);
            Fill(true);
            bool still = Spring.Reduced;
            if (hush)
            {
                Anim(_pct, OpacityProperty, 0, still ? 0 : 70, EaseOut, 0);
                Anim(_knob, WidthProperty, Line, still ? 0 : 180, EaseOut, 0);
                Anim(_knob, HeightProperty, Line, still ? 0 : 180, EaseOut, 0);
                Anim(_knob, OpacityProperty, 0, still ? 0 : 60, EaseOut, still ? 0 : 120);
            }
            else if (open)
            {
                Anim(_knob, OpacityProperty, 1, still ? 0 : 60, EaseOut, 0);
                Anim(_knob, WidthProperty, _pillW, still ? 0 : 160, EaseOut, 0);
                Anim(_knob, HeightProperty, PillH, still ? 0 : 160, EaseOut, 0);
                Anim(_pct, OpacityProperty, 1, still ? 0 : 120, EaseOut, still ? 0 : 60);
            }
            else
            {
                Anim(_pct, OpacityProperty, 0, still ? 0 : 80, EaseOut, 0);
                Anim(_knob, WidthProperty, Line, still ? 0 : 180, EaseInOut, still ? 0 : 40);
                Anim(_knob, HeightProperty, Line, still ? 0 : 260, EaseInOut, still ? 0 : 40);
                Anim(_knob, OpacityProperty, 0, still ? 0 : 80, EaseOut, still ? 0 : 220);
            }
        }

        static void Anim(UIElement target, DependencyProperty p, double to, int ms, KeySpline ease, int delay)
        {
            if (ms == 0)
            {
                target.BeginAnimation(p, null);
                target.SetValue(p, to);
                return;
            }
            var a = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(delay) };
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), ease));
            target.BeginAnimation(p, a, HandoffBehavior.SnapshotAndReplace);
        }
    }
    /// <summary>
    /// iOS-style switch. The knob slides 260 ms on the strong ease-out, the track cross-fades grey → green in
    /// 150 ms, and while pressed the knob stretches towards the middle in 200 ms (like on iPhone). With Windows animations
    /// off the knob jumps; colours still fade.
    /// </summary>
    public sealed class Toggle : Grid
    {
        const double Pad = 2;
        const int MoveMs = 260;
        readonly double W, KnobW, Stretch;
        static readonly KeySpline EaseOut = new KeySpline(0.23, 1, 0.32, 1);
        readonly Border _knob;
        readonly TranslateTransform _x = new TranslateTransform();
        readonly SolidColorBrush _track = new SolidColorBrush(), _knobBrush = new SolidColorBrush();
        bool _on, _pressed;

        public bool IsOn => _on;

        /// <summary>The part that slides, for the self-test.</summary>
        internal Border Knob => _knob;

        /// <summary>A flat capsule in a capsule, 2 around it: 52×24 with a knob of 32×20 in the settings,
        /// 40×18 with one of 22×14 in the cards, where the rows are low.</summary>
        public Toggle(bool on, bool small = false)
        {
            double H = small ? 18 : 24, knobH = H - 2 * Pad;
            W = small ? 40 : 52;
            KnobW = small ? 22 : 32;
            Stretch = Math.Round(H * 0.23);
            Width = W; Height = H;
            Cursor = Cursors.Hand;   // only the switch shows the hand, not the row it is in
            _on = on;
            Children.Add(new Border { CornerRadius = new CornerRadius(H / 2), Background = _track });
            _knob = new Border
            {
                Width = KnobW, Height = knobH, CornerRadius = new CornerRadius(knobH / 2), Background = _knobBrush,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Pad, 0, 0, 0), RenderTransform = _x,
            };
            Children.Add(_knob);
            Paint(false);
            Theme.Changed += () => Paint(false);
        }

        static Color OnColor => Theme.ToggleOn.Color;
        static Color OffColor => Theme.ToggleOff.Color;

        /// <summary>Press feedback: the knob stretches by a quarter of its height towards the middle.</summary>
        public void Press(bool down)
        {
            if (_pressed == down) return;
            _pressed = down;
            Paint(true, trackToo: false);
        }

        public void Set(bool on, bool animate)
        {
            _on = on;
            _pressed = false;
            Paint(animate);
        }

        void Paint(bool animate, bool trackToo = true)
        {
            double kw = KnobW + (_pressed && !Spring.Reduced ? Stretch : 0);
            double x = _on ? W - 2 * Pad - kw : 0;
            bool move = animate && !Spring.Reduced;
            Anim(_knob, WidthProperty, kw, move ? 200 : 0);
            Anim(_x, TranslateTransform.XProperty, x, move ? trackToo ? MoveMs : 200 : 0);   // a press: as fast as the width, or the far end nears the edge
            if (!trackToo) return;
            // both change for as long as the knob is on its way
            Ui.FadeInk(_track, _on ? OnColor : OffColor, animate, MoveMs);
            Ui.FadeInk(_knobBrush, _on ? Theme.ToggleKnobOn : Theme.ToggleKnob, animate, MoveMs);
        }

        static void Anim(IAnimatable target, DependencyProperty p, double to, int ms)
        {
            if (ms == 0)
            {
                target.BeginAnimation(p, null);
                ((DependencyObject)target).SetValue(p, to);
                return;
            }
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), EaseOut));
            target.BeginAnimation(p, a, HandoffBehavior.SnapshotAndReplace);
        }
    }
    /// <summary>
    /// One line of text with letter spacing (WPF's TextBlock has none). Draws a GlyphRun from the font's own
    /// advance widths plus <see cref="Tracking"/> after every glyph but the last, centred in a <see cref="LineHeight"/>
    /// line box. Falls back to plain text if the font cannot be opened as a glyph typeface.
    /// </summary>
    public sealed class TrackedText : FrameworkElement
    {
        string _text;
        readonly Typeface _face;
        readonly double _size, _tracking, _lineHeight;
        readonly Brush _brush;
        GlyphTypeface _gt;
        ushort[] _glyphs;
        double[] _advances;

        public TrackedText(string text, FontFamily family, FontWeight weight, double size, double lineHeight, double tracking, Brush brush)
        {
            _size = size; _lineHeight = lineHeight; _tracking = tracking; _brush = brush;
            _face = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
            Text = text;
        }

        public string Text
        {
            get => _text;
            set
            {
                _text = value ?? "";
                _glyphs = null; _advances = null;
                if (_face.TryGetGlyphTypeface(out _gt))
                {
                    _glyphs = new ushort[_text.Length];
                    _advances = new double[_text.Length];
                    for (int i = 0; i < _text.Length; i++)
                    {
                        if (!_gt.CharacterToGlyphMap.TryGetValue(_text[i], out var g)) { _gt = null; break; }
                        _glyphs[i] = g;
                        _advances[i] = _gt.AdvanceWidths[g] * _size + (i < _text.Length - 1 ? _tracking : 0);
                    }
                }
                AutomationProperties.SetName(this, _text);
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            double w = 0;
            if (_gt != null) foreach (var a in _advances) w += a;
            else w = Plain().WidthIncludingTrailingWhitespace;
            return new Size(Math.Ceiling(w), _lineHeight);
        }

        FormattedText Plain() => new FormattedText(_text, Loc.Culture, FlowDirection.LeftToRight,
            _face, _size, _brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        protected override void OnRender(DrawingContext dc)
        {
            if (_text.Length == 0) return;
            if (FlowDirection == FlowDirection.RightToLeft) dc.PushTransform(new ScaleTransform(-1, 1, ActualWidth / 2, 0));   // undo the mirroring of the page
            if (_gt == null)
            {
                var ft = Plain();
                dc.DrawText(ft, new Point(0, (_lineHeight - ft.Height) / 2));
                return;
            }
            // centre the cap height + descender box of the font in the line box
            double ascent = _face.FontFamily.Baseline * _size, descent = _face.FontFamily.LineSpacing * _size - ascent;
            double baseline = Math.Round((_lineHeight - (ascent + descent)) / 2 + ascent);
            var run = new GlyphRun(_gt, 0, false, _size, (float)VisualTreeHelper.GetDpi(this).PixelsPerDip, _glyphs,
                                   new Point(0, baseline), _advances, null, _text.ToCharArray(), null, null, null, null);
            dc.DrawGlyphRun(_brush, run);
        }
    }

    public enum IconKind { Speaker, SpeakerWaves, Bell, AppTile, Close, Pin, Check, ChevronDown, RowChevron, Gear, Dots,
                           Battery, Laptop, Mouse, Keyboard, Headphones, Gamepad, Phone,
                           AirPodLeft, AirPodRight, AirPodsCase, MagicMouse, Trackpad,
                           Play, Pause, Next, Previous, Sliders, AppDashed, MusicNote, BatteryEmpty, Mic, Drive, Shield, ShieldOn, Download, Windows, Gauge,
                           Squares, HalfCircle, SideStrip, Globe, Info, Issue, Bubble, Tag, Heart, ArrowOut, GitHub }

    /// <summary>
    /// The sign left of a volume slider: a speaker with one wave up to 30 %, two up to 60 %, three above, and a cross when
    /// it is muted or at 0. The microphone has a microphone, crossed out when muted. A click mutes and unmutes.
    /// </summary>
    public sealed class VolumeIcon : AGrid
    {
        const string Speaker = "M1.4,5.6 H3.6 L7,2.7 C7.5,2.3 8.2,2.6 8.2,3.3 V12.7 C8.2,13.4 7.5,13.7 7,13.3 L3.6,10.4 H1.4 C0.6,10.4 0,9.8 0,9 V7 C0,6.2 0.6,5.6 1.4,5.6 Z";
        // arcs around one point, 2.7 apart
        static readonly string[] Arcs =
        {
            "M10.8,5.6 A3.6,3.6 0 0 1 10.8,10.4", "M12.8,3.8 A6.3,6.3 0 0 1 12.8,12.2", "M14.8,2 A9,9 0 0 1 14.8,14",
        };
        const string Cross = "M11.4,5.6 L16.2,10.4 M16.2,5.6 L11.4,10.4";
        const double High = 28;
        /// <summary>How wide the sign is, and how far from its left end the slider begins.</summary>
        public const double Wide = 18, Room = Wide + Dim.Gap;

        readonly Path[] _waves;
        readonly Path _cross;
        readonly Tween[] _shown = { new Tween(0), new Tween(0), new Tween(0) };
        readonly Tween _crossed = new Tween(0);
        readonly SolidColorBrush _ink = new SolidColorBrush();
        readonly Canvas _speaker = new Canvas { Width = Wide, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        readonly SlashHost _mic;
        bool _set;

        public double SignW => Wide;
        public int Waves { get; private set; }
        public double Crossed => _crossed.Value;
        public bool IsMic => _mic.Visibility == Visibility.Visible;

        public VolumeIcon(Action click)
        {
            Width = Room - 2;   // the rest is the slider's, its knob reaches out a little
            Height = High;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            FlowDirection = FlowDirection.LeftToRight;
            HorizontalAlignment = HorizontalAlignment.Left;
            Path Stroke(string d) => new Path { Data = Geometry.Parse(d), Stroke = _ink, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            _speaker.Children.Add(new Path { Data = Geometry.Parse(Speaker), Fill = _ink });
            _waves = Array.ConvertAll(Arcs, Stroke);
            foreach (var w in _waves) _speaker.Children.Add(w);
            _speaker.Children.Add(_cross = Stroke(Cross));
            Children.Add(_speaker);
            _mic = new SlashHost(new VectorIcon(IconKind.Mic, 16, _ink), 16, 16) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            Children.Add(_mic);
            Ui.Click(this, click);
            Loc.Name(this, "Без звука", "Mute");
            Access.Of(this).On = () => _crossed.Target > 0;
            MouseEnter += (_, __) => Light(true);
            MouseLeave += (_, __) => Light(true);
            Theme.Changed += () => Light(false);
            Light(false);
            Paint();
        }

        bool _onArt;
        /// <summary>It lies over the gradient of the player and needs a stronger colour there.</summary>
        public bool OnArt { get => _onArt; set { if (_onArt == value) return; _onArt = value; Light(false); } }
        internal Color InkNow => _ink.Color;

        void Light(bool animate) => Ui.FadeInk(_ink, _onArt ? (IsMouseOver ? Theme.Text : Theme.ArtText2).Color : (IsMouseOver ? Theme.Ink : Theme.Text2).Color, animate);

        /// <summary>How many waves a volume has.</summary>
        static int WavesAt(double volume) => (int)Math.Round(volume * 100) switch { 0 => 0, <= 30 => 1, <= 60 => 2, _ => 3 };

        /// <param name="animate">false for the card of another app: its state is there at once</param>
        public void Show(double volume, bool mute, bool mic, bool animate)
        {
            animate &= _set;
            _set = true;
            Waves = mute ? 0 : WavesAt(volume);
            void To(Tween t, bool on)
            {
                double to = on ? 1 : 0;
                if (!animate) t.Snap(to);
                else if (t.Target != to) t.Go(to, on ? 180 : 120, always: true);
            }
            for (int i = 0; i < _shown.Length; i++) To(_shown[i], Waves > i);
            To(_crossed, Waves == 0);
            _speaker.Visibility = mic ? Visibility.Collapsed : Visibility.Visible;
            _mic.Visibility = mic ? Visibility.Visible : Visibility.Collapsed;
            if (!animate) Paint();
        }

        public bool Step(double dt)
        {
            bool moving = _crossed.Step(dt);
            foreach (var t in _shown) moving |= t.Step(dt);
            if (moving) Paint();
            return moving;
        }

        void Paint()
        {
            for (int i = 0; i < _waves.Length; i++) _waves[i].Opacity = _shown[i].Value;
            double c = _crossed.Value;
            _cross.Opacity = c;
            _cross.RenderTransform = new ScaleTransform(0.6 + 0.4 * c, 0.6 + 0.4 * c, 13.8, 8);
            _mic.Set(c);
        }
    }

    /// <summary>
    /// Solid vector icons drawn on a 16×16 grid: filled bodies (no hollow outlines) and thick strokes,
    /// so they stay legible at small sizes and match the weight of the text.
    /// </summary>
    public sealed class VectorIcon : Viewbox
    {
        const string Body = "M2,5.6 H4.6 L8.4,2.3 C8.9,1.9 9.6,2.2 9.6,2.9 V13.1 C9.6,13.8 8.9,14.1 8.4,13.7 L4.6,10.4 H2 C1.4,10.4 1,10 1,9.4 V6.6 C1,6 1.4,5.6 2,5.6 Z";
        const string Waves = "M11.6,5.4 C12.5,6.1 13,7 13,8 C13,9 12.5,9.9 11.6,10.6 M13.5,3.3 C14.9,4.5 15.6,6.2 15.6,8 C15.6,9.8 14.9,11.5 13.5,12.7";
        const string DriveBody = "M5.9,1 H10.1 C10.5,1 10.8,1.3 10.8,1.7 V5.1 H5.2 V1.7 C5.2,1.3 5.5,1 5.9,1 Z M6.6,2.5 V3.8 H7.5 V2.5 Z M8.5,2.5 V3.8 H9.4 V2.5 Z " +
                                 "M5.6,6.2 H10.4 C11.3,6.2 11.8,6.7 11.8,7.6 V12.6 C11.8,14.1 10.9,15 9.4,15 H6.6 C5.1,15 4.2,14.1 4.2,12.6 V7.6 C4.2,6.7 4.7,6.2 5.6,6.2 Z";
        const string PlayBody = "M4.6,2.9 C4.6,2.1 5.5,1.6 6.2,2.1 L13.1,7.1 C13.7,7.5 13.7,8.5 13.1,8.9 L6.2,13.9 C5.5,14.4 4.6,13.9 4.6,13.1 Z";
        const string PauseBody = "M4.6,2 H6 C6.6,2 7,2.4 7,3 V13 C7,13.6 6.6,14 6,14 H4.6 C4,14 3.6,13.6 3.6,13 V3 C3.6,2.4 4,2 4.6,2 Z " +
                                 "M10,2 H11.4 C12,2 12.4,2.4 12.4,3 V13 C12.4,13.6 12,14 11.4,14 H10 C9.4,14 9,13.6 9,13 V3 C9,2.4 9.4,2 10,2 Z";
        const string NextBody = "M1,4.2 C1,3.5 1.7,3.1 2.3,3.5 L7.6,7.3 C8.1,7.6 8.1,8.4 7.6,8.7 L2.3,12.5 C1.7,12.9 1,12.5 1,11.8 Z " +
                                "M8.2,4.2 C8.2,3.5 8.9,3.1 9.5,3.5 L14.8,7.3 C15.3,7.6 15.3,8.4 14.8,8.7 L9.5,12.5 C8.9,12.9 8.2,12.5 8.2,11.8 Z";
        const string PreviousBody = "M15,4.2 C15,3.5 14.3,3.1 13.7,3.5 L8.4,7.3 C7.9,7.6 7.9,8.4 8.4,8.7 L13.7,12.5 C14.3,12.9 15,12.5 15,11.8 Z " +
                                    "M7.8,4.2 C7.8,3.5 7.1,3.1 6.5,3.5 L1.2,7.3 C0.7,7.6 0.7,8.4 1.2,8.7 L6.5,12.5 C7.1,12.9 7.8,12.5 7.8,11.8 Z";
        const string SliderLines = "M1.4,3.6 H9 M12.6,3.6 H14.6 M1.4,8 H3.4 M7,8 H14.6 M1.4,12.4 H9 M12.6,12.4 H14.6 " +
                                   "M12.6,3.6 A1.8,1.8 0 1 0 9,3.6 A1.8,1.8 0 1 0 12.6,3.6 Z M7,8 A1.8,1.8 0 1 0 3.4,8 A1.8,1.8 0 1 0 7,8 Z M12.6,12.4 A1.8,1.8 0 1 0 9,12.4 A1.8,1.8 0 1 0 12.6,12.4 Z";
        const string NoteLines = "M6.2,3.4 L13,2 V11.2 M6.2,3.4 V12.6";
        const string NoteHeads = "M6.2,12.6 A1.9,1.6 0 1 0 2.4,12.6 A1.9,1.6 0 1 0 6.2,12.6 Z M13,11.2 A1.9,1.6 0 1 0 9.2,11.2 A1.9,1.6 0 1 0 13,11.2 Z";
        const string WaveCross = "M11.5,5.9 L15.7,10.1 M15.7,5.9 L11.5,10.1";   // in place of the waves
        const string MicBody = "M8,1.3 C9.33,1.3 10.4,2.37 10.4,3.7 V7.2 C10.4,8.53 9.33,9.6 8,9.6 C6.67,9.6 5.6,8.53 5.6,7.2 V3.7 C5.6,2.37 6.67,1.3 8,1.3 Z";
        const string MicStand = "M3.7,7.3 C3.7,9.8 5.6,11.6 8,11.6 C10.4,11.6 12.3,9.8 12.3,7.3 M8,11.6 V14.2 M5.8,14.4 H10.2";
        const string BellBody = "M8,1.2 C5.4,1.2 3.7,3.2 3.7,5.8 V8.9 L2.3,11 C1.9,11.6 2.3,12.3 3,12.3 H13 C13.7,12.3 14.1,11.6 13.7,11 L12.3,8.9 V5.8 C12.3,3.2 10.6,1.2 8,1.2 Z M6.2,13.3 H9.8 C9.6,14.3 8.9,14.9 8,14.9 C7.1,14.9 6.4,14.3 6.2,13.3 Z";
        const string Tile = "M4.5,2 H11.5 C12.9,2 14,3.1 14,4.5 V11.5 C14,12.9 12.9,14 11.5,14 H4.5 C3.1,14 2,12.9 2,11.5 V4.5 C2,3.1 3.1,2 4.5,2 Z";
        const string WindowsPanes = "M0,0 H7.4 V7.4 H0 Z M8.6,0 H16 V7.4 H8.6 Z M0,8.6 H7.4 V16 H0 Z M8.6,8.6 H16 V16 H8.6 Z";   // the key with the Windows logo
        const string X = "M4,4 L12,12 M12,4 L4,12";
        const string PinHead = "M5,1.4 H11 C11.7,1.4 12,2.2 11.5,2.7 L10.4,3.9 V6.9 L12.6,9.1 C13.1,9.6 12.7,10.4 12,10.4 H4 C3.3,10.4 2.9,9.6 3.4,9.1 L5.6,6.9 V3.9 L4.5,2.7 C4,2.2 4.3,1.4 5,1.4 Z";
        const string PinNeedle = "M8,10.4 V14.6";
        const string CheckMark = "M4.3,8.4 L6.9,11 L11.7,5.4";
        const string Chevron = "M4.5,6.2 L8,9.8 L11.5,6.2";
        // the one at the end of a row: a right angle, 10 by 6 as it is seen when the icon is 16 high
        const string RowChevronLine = "M3.9,5.95 L8,10.05 L12.1,5.95";
        const string DotsBody = "M4.1,8 A1.5,1.5 0 1 0 1.1,8 A1.5,1.5 0 1 0 4.1,8 Z M9.5,8 A1.5,1.5 0 1 0 6.5,8 A1.5,1.5 0 1 0 9.5,8 Z M14.9,8 A1.5,1.5 0 1 0 11.9,8 A1.5,1.5 0 1 0 14.9,8 Z";
        // devices (battery panel), drawn in the same solid style: filled bodies, details cut out (even-odd)
        const string BatteryOutline = "M2.6,4.6 H11.4 C12.2,4.6 12.8,5.2 12.8,6 V10 C12.8,10.8 12.2,11.4 11.4,11.4 H2.6 C1.8,11.4 1.2,10.8 1.2,10 V6 C1.2,5.2 1.8,4.6 2.6,4.6 Z";
        const string BatteryLevel = "M3.4,6.6 H8.6 V9.4 H3.4 Z";
        const string BatteryCap = "M14.2,6.8 V9.2";
        const string LaptopScreen = "M3.4,2.8 H12.6 C13.3,2.8 13.8,3.3 13.8,4 V10.4 H2.2 V4 C2.2,3.3 2.7,2.8 3.4,2.8 Z M3.8,4.4 V9 H12.2 V4.4 Z";
        const string LaptopBase = "M0.6,11.4 H15.4 C15.4,12.4 14.7,13.2 13.7,13.2 H2.3 C1.3,13.2 0.6,12.4 0.6,11.4 Z";
        const string MouseBody = "M8,1.2 C10.9,1.2 12.6,3.4 12.6,6.2 V9.8 C12.6,12.7 10.7,14.8 8,14.8 C5.3,14.8 3.4,12.7 3.4,9.8 V6.2 C3.4,3.4 5.1,1.2 8,1.2 Z";
        const string KeyboardBody = "M2,3.8 H14 C14.9,3.8 15.5,4.4 15.5,5.3 V10.7 C15.5,11.6 14.9,12.2 14,12.2 H2 C1.1,12.2 0.5,11.6 0.5,10.7 V5.3 C0.5,4.4 1.1,3.8 2,3.8 Z " +
                                    "M2.4,5.6 H3.9 V7.1 H2.4 Z M4.9,5.6 H6.4 V7.1 H4.9 Z M7.4,5.6 H8.9 V7.1 H7.4 Z M9.9,5.6 H11.4 V7.1 H9.9 Z M12.4,5.6 H13.6 V7.1 H12.4 Z " +
                                    "M3.6,8 H5.1 V9.5 H3.6 Z M6.1,8 H7.6 V9.5 H6.1 Z M8.6,8 H10.1 V9.5 H8.6 Z M11.1,8 H12.6 V9.5 H11.1 Z M4.6,10.2 H11.4 V10.9 H4.6 Z";
        const string HeadBand = "M2.8,10 V8.2 C2.8,4.9 5.1,2.4 8,2.4 C10.9,2.4 13.2,4.9 13.2,8.2 V10";
        const string HeadCups = "M2.6,8.8 H4.4 C5,8.8 5.4,9.2 5.4,9.8 V13.2 C5.4,13.8 5,14.2 4.4,14.2 H2.6 C1.8,14.2 1.2,13.6 1.2,12.8 V10.2 C1.2,9.4 1.8,8.8 2.6,8.8 Z " +
                                "M11.6,8.8 H13.4 C14.2,8.8 14.8,9.4 14.8,10.2 V12.8 C14.8,13.6 14.2,14.2 13.4,14.2 H11.6 C11,14.2 10.6,13.8 10.6,13.2 V9.8 C10.6,9.2 11,8.8 11.6,8.8 Z";
        const string GamepadBody = "M4.6,3.8 H11.4 C13.3,3.8 14.6,5.1 15,7 L15.6,10.6 C15.9,12.3 14.4,13.4 13.1,12.5 L11.2,11 H4.8 L2.9,12.5 C1.6,13.4 0.1,12.3 0.4,10.6 L1,7 C1.4,5.1 2.7,3.8 4.6,3.8 Z " +
                                   "M4.3,6.2 H5.3 V7.2 H6.3 V8.2 H5.3 V9.2 H4.3 V8.2 H3.3 V7.2 H4.3 Z M10.6,6.4 A0.8,0.8 0 1 0 10.6,8 A0.8,0.8 0 1 0 10.6,6.4 Z M12.4,7.8 A0.8,0.8 0 1 0 12.4,9.4 A0.8,0.8 0 1 0 12.4,7.8 Z";
        // Apple devices, drawn in the spirit of the macOS symbols (own drawings, not Apple's artwork):
        // an AirPod is a round head with the stem hanging from its outer side
        const string AirPodHead = "M6.4,1.4 A3.9,3.9 0 1 0 6.4,9.2 A3.9,3.9 0 1 0 6.4,1.4 Z";
        const string AirPodStem = "M8.3,5.2 H10.5 C11.1,5.2 11.5,5.6 11.5,6.2 V13.6 C11.5,14.3 11,14.8 10.3,14.8 H9.5 C8.8,14.8 8.3,14.3 8.3,13.6 Z";
        const string CaseBody = "M3.4,3.4 H12.6 C14.2,3.4 15.2,4.5 15.2,6 V10.4 C15.2,12 14,13.2 12.4,13.2 H3.6 C2,13.2 0.8,12 0.8,10.4 V6 C0.8,4.5 1.8,3.4 3.4,3.4 Z";
        const string MagicMouseBody = "M8,1.4 C11,1.4 12.2,4.2 12.2,8 C12.2,11.8 11,14.6 8,14.6 C5,14.6 3.8,11.8 3.8,8 C3.8,4.2 5,1.4 8,1.4 Z";
        const string TrackpadBody = "M3,2.2 H13 C14.2,2.2 15,3 15,4.2 V11.8 C15,13 14.2,13.8 13,13.8 H3 C1.8,13.8 1,13 1,11.8 V4.2 C1,3 1.8,2.2 3,2.2 Z M2.6,3.8 V12.2 H13.4 V3.8 Z";
        const string PhoneBody = "M5.4,1 H10.6 C11.6,1 12.3,1.7 12.3,2.7 V13.3 C12.3,14.3 11.6,15 10.6,15 H5.4 C4.4,15 3.7,14.3 3.7,13.3 V2.7 C3.7,1.7 4.4,1 5.4,1 Z M6.8,12.6 H9.2 V13.4 H6.8 Z";

        // the sections of the settings and "О программе"
        const string FourSquares = "M3.2,1.8 H6 A1.4,1.4 0 0 1 7.4,3.2 V6 A1.4,1.4 0 0 1 6,7.4 H3.2 A1.4,1.4 0 0 1 1.8,6 V3.2 A1.4,1.4 0 0 1 3.2,1.8 Z M10,1.8 H12.8 A1.4,1.4 0 0 1 14.2,3.2 V6 A1.4,1.4 0 0 1 12.8,7.4 H10 A1.4,1.4 0 0 1 8.6,6 V3.2 A1.4,1.4 0 0 1 10,1.8 Z M3.2,8.6 H6 A1.4,1.4 0 0 1 7.4,10 V12.8 A1.4,1.4 0 0 1 6,14.2 H3.2 A1.4,1.4 0 0 1 1.8,12.8 V10 A1.4,1.4 0 0 1 3.2,8.6 Z M10,8.6 H12.8 A1.4,1.4 0 0 1 14.2,10 V12.8 A1.4,1.4 0 0 1 12.8,14.2 H10 A1.4,1.4 0 0 1 8.6,12.8 V10 A1.4,1.4 0 0 1 10,8.6 Z";
        const string Circle = "M14.2,8 A6.2,6.2 0 1 1 1.8,8 A6.2,6.2 0 1 1 14.2,8 Z";
        const string Screen = "M3.8,2.8 H12.2 C13.4,2.8 14.2,3.6 14.2,4.8 V11.2 C14.2,12.4 13.4,13.2 12.2,13.2 H3.8 C2.6,13.2 1.8,12.4 1.8,11.2 V4.8 C1.8,3.6 2.6,2.8 3.8,2.8 Z";
        const string ScreenStrip = "M10.4,5.2 H11.3 C11.7,5.2 12,5.5 12,5.9 V10.1 C12,10.5 11.7,10.8 11.3,10.8 H10.4 C10,10.8 9.7,10.5 9.7,10.1 V5.9 C9.7,5.5 10,5.2 10.4,5.2 Z";
        const string GlobeLines = "M1.8,8 H14.2 M8,1.8 C9.9,3.5 10.8,5.6 10.8,8 C10.8,10.4 9.9,12.5 8,14.2 C6.1,12.5 5.2,10.4 5.2,8 C5.2,5.6 6.1,3.5 8,1.8 Z";
        const string BubbleLine = "M4,2.4 H12 C13.3,2.4 14.2,3.3 14.2,4.6 V9 C14.2,10.3 13.3,11.2 12,11.2 H8 L4.8,13.9 V11.2 H4 C2.7,11.2 1.8,10.3 1.8,9 V4.6 C1.8,3.3 2.7,2.4 4,2.4 Z";
        const string TagLine = "M2,3.2 C2,2.5 2.5,2 3.2,2 H7.6 L13.8,8.2 C14.2,8.6 14.2,9.3 13.8,9.7 L9.7,13.8 C9.3,14.2 8.6,14.2 8.2,13.8 L2,7.6 Z";
        const string HeartBody = "M8,14 C7.7,14 7.4,13.9 7.2,13.7 C3.6,10.8 1.3,8.7 1.3,6 C1.3,3.8 2.9,2.2 4.9,2.2 C6.2,2.2 7.3,2.8 8,3.9 C8.7,2.8 9.8,2.2 11.1,2.2 C13.1,2.2 14.7,3.8 14.7,6 C14.7,8.7 12.4,10.8 8.8,13.7 C8.6,13.9 8.3,14 8,14 Z";
        const string ArrowOutLine = "M4,12 L12.1,3.9 M5.9,3.9 H12.1 V10.1";   // ends where a chevron that points down does
        const string GitHubMark = "M 8 0 c 4.42 0 8 3.58 8 8 a 8.013 8.013 0 0 1 -5.45 7.59 c -0.4 0.08 -0.55 -0.17 -0.55 -0.38 0 -0.27 0.01 -1.13 0.01 -2.2 0 -0.75 -0.25 -1.23 -0.54 -1.48 1.78 -0.2 3.65 -0.88 3.65 -3.95 0 -0.88 -0.31 -1.59 -0.82 -2.15 0.08 -0.2 0.36 -1.02 -0.08 -2.12 0 0 -0.67 -0.22 -2.2 0.82 -0.64 -0.18 -1.32 -0.27 -2 -0.27 -0.68 0 -1.36 0.09 -2 0.27 -1.53 -1.03 -2.2 -0.82 -2.2 -0.82 -0.44 1.1 -0.16 1.92 -0.08 2.12 -0.51 0.56 -0.82 1.28 -0.82 2.15 0 3.06 1.86 3.75 3.64 3.95 -0.23 0.2 -0.44 0.55 -0.51 1.07 -0.46 0.21 -1.61 0.55 -2.33 -0.66 -0.15 -0.24 -0.6 -0.83 -1.23 -0.82 -0.67 0.01 -0.27 0.38 0.01 0.53 0.34 0.19 0.73 0.9 0.82 1.13 0.16 0.45 0.68 1.31 2.69 0.94 0 0.67 0.01 1.3 0.01 1.49 0 0.21 -0.15 0.45 -0.55 0.38 A 7.995 7.995 0 0 1 0 8 c 0 -4.42 3.58 -8 8 -8 Z";

        /// <summary>Every stroke renders at 2 px, matching the semibold text next to the icons; only the signs at the end of a row are thinner.</summary>
        const double StrokePx = 2, RowChevronPx = 1.8;

        static readonly Geometry GearGeometry = BuildGear();

        static Geometry BuildGear()
        {
            const int teeth = 8;
            const double rOut = 7.3, rIn = 5.5, hole = 2.3, cx = 8, cy = 8;
            var g = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (var ctx = g.Open())
            {
                Point P(double r, double a) => new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
                double step = 2 * Math.PI / teeth;
                for (int i = 0; i < teeth; i++)
                {
                    double a = i * step - Math.PI / 2;
                    // root → flank → flat tip → flank → root
                    var pts = new[]
                    {
                        P(rIn, a - step * 0.30), P(rOut, a - step * 0.17), P(rOut, a + step * 0.17), P(rIn, a + step * 0.30),
                    };
                    if (i == 0) ctx.BeginFigure(pts[0], true, true); else ctx.LineTo(pts[0], true, true);
                    ctx.LineTo(pts[1], true, true);
                    ctx.ArcTo(pts[2], new Size(rOut, rOut), 0, false, SweepDirection.Clockwise, true, true);
                    ctx.LineTo(pts[3], true, true);
                    ctx.ArcTo(P(rIn, a + step * 0.70), new Size(rIn, rIn), 0, false, SweepDirection.Clockwise, true, true);
                }
                ctx.BeginFigure(new Point(cx + hole, cy), true, true);
                ctx.ArcTo(new Point(cx - hole, cy), new Size(hole, hole), 0, false, SweepDirection.Clockwise, true, true);
                ctx.ArcTo(new Point(cx + hole, cy), new Size(hole, hole), 0, false, SweepDirection.Clockwise, true, true);
            }
            g.Freeze();
            return g;
        }

        readonly Canvas _c = new Canvas { Width = 16, Height = 16 };
        Brush _brush;
        IconKind _kind;
        bool _built, _hot;

        double _muted;
        /// <summary>Speaker with waves only: 0…1 takes the waves away and brings the speaker to the middle.</summary>
        public double Muted { set { if (_muted == value) return; _muted = value; if (_kind == IconKind.SpeakerWaves) Build(); } }

        /// <summary>Hover: the icon brightens to the strong text colour, whatever its state colour is.</summary>
        public bool Hot { set { if (_hot == value) return; _hot = value; Build(); } }
        Brush Fg => _hot ? Theme.Ink : _brush;

        /// <summary>What the eye sees of it, from the edges of the icon.</summary>
        public Rect Ink
        {
            get
            {
                var all = Rect.Empty;
                foreach (Path p in _c.Children) all.Union(p.Data.GetRenderBounds(p.Stroke == null ? null : new Pen(p.Stroke, p.StrokeThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }));
                all.Scale(Width / 16, Width / 16);
                return all;
            }
        }

        public VectorIcon(IconKind kind, double size, Brush brush)
        {
            Width = Height = size;
            Stretch = Stretch.Uniform;
            FlowDirection = FlowDirection.LeftToRight;   // an icon is not mirrored with the page around it
            Child = _c;
            _brush = brush;
            _kind = kind;
            Build();
        }

        public IconKind Kind
        {
            get => _kind;
            set { if (_built && value == _kind) return; _kind = value; Build(); }
        }

        public Brush Brush
        {
            get => _brush;
            set { if (ReferenceEquals(_brush, value)) return; _brush = value; Build(); }
        }

        void Build()
        {
            _built = true;
            _c.Children.Clear();
            switch (_kind)
            {
                case IconKind.Speaker:
                    var body = Fill(Body);
                    // optically centred: the wide cone carries more weight than the narrow box
                    body.RenderTransform = new TranslateTransform(2.2, 0);
                    _c.Children.Add(body);
                    break;
                case IconKind.SpeakerWaves:
                    // muted: the speaker stays where it is, the waves leave and a cross grows in their place
                    _c.Children.Add(Fill(Body));
                    if (_muted < 0.5)
                    {
                        var waves = Line(Waves, 1.7);
                        waves.Opacity = 1 - 2 * _muted;
                        _c.Children.Add(waves);
                    }
                    else
                    {
                        double grown = 2 * _muted - 1;
                        var cross = Line(WaveCross, 1.7);
                        cross.Opacity = grown;
                        cross.RenderTransform = new ScaleTransform(0.6 + 0.4 * grown, 0.6 + 0.4 * grown, 13.6, 8);
                        _c.Children.Add(cross);
                    }
                    break;
                case IconKind.Bell:
                    _c.Children.Add(Fill(BellBody));
                    break;
                case IconKind.Mic:
                    _c.Children.Add(Fill(MicBody));
                    _c.Children.Add(Line(MicStand, 1.6));
                    break;
                case IconKind.AppTile:
                    _c.Children.Add(Fill(Tile));
                    break;
                case IconKind.Pin:
                    _c.Children.Add(Fill(PinHead));
                    _c.Children.Add(Line(PinNeedle, 1.9));
                    break;
                case IconKind.Shield: case IconKind.ShieldOn:
                    _c.Children.Add(Line("M8,1.6 L13.4,3.6 V7.8 C13.4,11 11.2,13.3 8,14.5 C4.8,13.3 2.6,11 2.6,7.8 V3.6 Z", 1.5));
                    if (_kind == IconKind.ShieldOn) _c.Children.Add(Line("M5.7,8 L7.4,9.7 L10.5,6.4", 1.5));
                    break;
                case IconKind.Gauge:
                    _c.Children.Add(Line("M3.3,12.7 A6.6,6.6 0 1 1 12.7,12.7", 1.5));
                    _c.Children.Add(Line("M8,8.6 L10.7,5.6", 1.5));
                    _c.Children.Add(Fill("M9.3,8.6 A1.3,1.3 0 1 1 6.7,8.6 A1.3,1.3 0 1 1 9.3,8.6 Z"));
                    break;
                case IconKind.Download:
                    _c.Children.Add(Line("M8,2 V9.6 M4.6,6.5 L8,9.9 L11.4,6.5 M2,11.4 V12.2 C2,13.3 2.7,14 3.8,14 H12.2 C13.3,14 14,13.3 14,12.2 V11.4", 0));
                    break;
                case IconKind.Check:
                    _c.Children.Add(Line(CheckMark, 0));
                    break;
                case IconKind.ChevronDown:
                    _c.Children.Add(Line(Chevron, 0));
                    break;
                case IconKind.RowChevron:
                    var thin = Line(RowChevronLine, 0);
                    thin.StrokeThickness = RowChevronPx * 16 / Math.Max(1, Width);
                    _c.Children.Add(thin);
                    break;
                case IconKind.ArrowOut:
                    var way = Line(ArrowOutLine, 0);
                    way.StrokeThickness = RowChevronPx * 16 / Math.Max(1, Width);
                    _c.Children.Add(way);
                    break;
                case IconKind.Squares: _c.Children.Add(Fill(FourSquares)); break;
                case IconKind.HalfCircle:
                    _c.Children.Add(Thin(Circle, 1.6));
                    _c.Children.Add(Fill("M8,1.8 A6.2,6.2 0 0 1 8,14.2 Z"));
                    break;
                case IconKind.SideStrip:
                    _c.Children.Add(Thin(Screen, 1.6));
                    _c.Children.Add(Fill(ScreenStrip));
                    break;
                case IconKind.Globe:
                    _c.Children.Add(Thin(Circle, 1.5));
                    _c.Children.Add(Thin(GlobeLines, 1.3));
                    break;
                case IconKind.Info:
                    _c.Children.Add(Thin(Circle, 1.6));
                    _c.Children.Add(Thin("M8,7.6 V11", 1.7));
                    _c.Children.Add(Fill("M9,5.1 A1,1 0 1 1 7,5.1 A1,1 0 1 1 9,5.1 Z"));
                    break;
                case IconKind.Issue:
                    _c.Children.Add(Thin(Circle, 1.7));
                    _c.Children.Add(Fill("M9.7,8 A1.7,1.7 0 1 1 6.3,8 A1.7,1.7 0 1 1 9.7,8 Z"));
                    break;
                case IconKind.Bubble: _c.Children.Add(Thin(BubbleLine, 1.7)); break;
                case IconKind.Tag:
                    _c.Children.Add(Thin(TagLine, 1.7));
                    _c.Children.Add(Fill("M6.4,5.3 A1.1,1.1 0 1 1 4.2,5.3 A1.1,1.1 0 1 1 6.4,5.3 Z"));
                    break;
                case IconKind.Heart: _c.Children.Add(Fill(HeartBody)); break;
                case IconKind.GitHub: _c.Children.Add(Fill(GitHubMark)); break;
                case IconKind.Gear:
                    _c.Children.Add(new Path { Data = GearGeometry, Fill = Fg });
                    break;
                case IconKind.Close:
                    _c.Children.Add(Line(X, 2.4));
                    break;
                case IconKind.Battery:
                    _c.Children.Add(Line(BatteryOutline, 0));
                    _c.Children.Add(Fill(BatteryLevel));
                    _c.Children.Add(Line(BatteryCap, 0));
                    break;
                case IconKind.BatteryEmpty:
                    _c.Children.Add(Line(BatteryOutline, 0));
                    _c.Children.Add(Line(BatteryCap, 0));
                    break;
                case IconKind.Play: _c.Children.Add(Fill(PlayBody)); break;
                case IconKind.Windows: _c.Children.Add(Fill(WindowsPanes)); break;
                case IconKind.Pause: _c.Children.Add(Fill(PauseBody)); break;
                case IconKind.Next: _c.Children.Add(Fill(NextBody)); break;
                case IconKind.Previous: _c.Children.Add(Fill(PreviousBody)); break;
                case IconKind.Sliders: _c.Children.Add(Thin(SliderLines, 1.4)); break;
                case IconKind.AppDashed:
                    var dashed = Thin(Tile, 1.3);
                    dashed.StrokeDashArray = new DoubleCollection { 1.85, 1.69 };
                    dashed.StrokeStartLineCap = dashed.StrokeEndLineCap = PenLineCap.Flat;
                    _c.Children.Add(dashed);
                    break;
                case IconKind.MusicNote:
                    _c.Children.Add(Thin(NoteLines, 1.4));
                    _c.Children.Add(Fill(NoteHeads));
                    break;
                case IconKind.Laptop:
                    _c.Children.Add(EvenOdd(LaptopScreen));
                    _c.Children.Add(Fill(LaptopBase));
                    break;
                case IconKind.Mouse:
                    // the body with the scroll wheel cut out
                    var mouse = new CombinedGeometry(GeometryCombineMode.Exclude, Geometry.Parse(MouseBody),
                        new LineGeometry(new Point(8, 4), new Point(8, 6.6)).GetWidenedPathGeometry(new Pen(Brushes.Black, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }));
                    _c.Children.Add(new Path { Data = mouse, Fill = Fg });
                    break;
                case IconKind.Keyboard:
                    _c.Children.Add(EvenOdd(KeyboardBody));
                    break;
                case IconKind.Headphones:
                    _c.Children.Add(Line(HeadBand, 0));
                    _c.Children.Add(Fill(HeadCups));
                    break;
                case IconKind.Gamepad:
                    _c.Children.Add(EvenOdd(GamepadBody));
                    break;
                case IconKind.AirPodLeft:
                case IconKind.AirPodRight:
                {
                    // a true union: overlapping sub-paths of opposite winding would leave a hole where they meet
                    var pod = new CombinedGeometry(GeometryCombineMode.Union, Geometry.Parse(AirPodHead), Geometry.Parse(AirPodStem));
                    // the right bud has its stem on the right; the left one is its mirror image
                    if (_kind == IconKind.AirPodLeft) pod.Transform = new MatrixTransform(-1, 0, 0, 1, 16, 0);
                    _c.Children.Add(new Path { Data = pod, Fill = Fg });
                    break;
                }
                case IconKind.AirPodsCase:
                {
                    // the case with its lid seam cut across and the small status light under it
                    var seam = new LineGeometry(new Point(0, 6.4), new Point(16, 6.4)).GetWidenedPathGeometry(new Pen(Brushes.Black, 1));
                    var light = new EllipseGeometry(new Point(8, 8.6), 0.8, 0.8);
                    var lidCut = new CombinedGeometry(GeometryCombineMode.Union, seam, light);
                    _c.Children.Add(new Path { Data = new CombinedGeometry(GeometryCombineMode.Exclude, Geometry.Parse(CaseBody), lidCut), Fill = Fg });
                    break;
                }
                case IconKind.MagicMouse:
                    _c.Children.Add(Fill(MagicMouseBody));
                    break;
                case IconKind.Trackpad:
                    _c.Children.Add(EvenOdd(TrackpadBody));
                    break;
                case IconKind.Drive:
                    _c.Children.Add(EvenOdd(DriveBody));
                    break;
                case IconKind.Phone:
                    _c.Children.Add(EvenOdd(PhoneBody));
                    break;
                case IconKind.Dots:
                    _c.Children.Add(Fill(DotsBody));
                    break;
            }
        }

        Path Fill(string d) => new Path { Data = Geometry.Parse(d), Fill = Fg };

        /// <summary>A line with its width given in units of the 16×16 grid.</summary>
        Path Thin(string d, double w) => new Path
        {
            Data = Geometry.Parse(d), Stroke = Fg, StrokeThickness = w,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };

        Path EvenOdd(string d)
        {
            var g = PathGeometry.CreateFromGeometry(Geometry.Parse(d));
            g.FillRule = FillRule.EvenOdd;
            return new Path { Data = g, Fill = Fg };
        }

        // stroke width is given in rendered pixels, so every icon size gets the same 2 px line
        Path Line(string d, double _) => new Path
        {
            Data = Geometry.Parse(d), Stroke = Fg, StrokeThickness = StrokePx * 16 / Math.Max(1, Width),
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
    }

}
