using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>
    /// The glass theme: a second window under the panel (<see cref="GlassPane"/>) shows what is behind it, blurred, with the
    /// tint and the light edge, all three cut out by one outline, so they never come apart while the shape moves. The
    /// panel's own window then paints only its content. Where Windows does not blur (transparency effects off, battery saver,
    /// remote desktop, Windows 10), the panel paints its body itself: a plain dark tint.
    /// </summary>
    public sealed partial class OverlayWindow
    {
        /// <summary>Without the blur: with much less tint, text behind mixes with the panel's own; with 0.85 it looks like the dark theme.</summary>
        const double GlassTint = 0.77;
        /// <summary>Enough for Windows to give the clicks on the body to the panel, too little to be seen.</summary>
        const double Touch = 1 / 255.0;

        GlassPane _glass;
        bool _glassFailed, _glassStale;
        double _glassFolded = 1;
        (RECT At, double Scale, bool Left) _glassAt;
        /// <summary>The checks: may the glass blur, and how far aside its window is, so that nothing is seen of it.</summary>
        bool? _testBlur;
        int _testAside;

        bool Blurs => Theme.Glass && _glass != null;

        /// <summary>The colour of the empty glass over a window of this colour.</summary>
        internal static Color GlassOver(Color window, bool blurs) => blurs ? GlassPane.Over(window) : Ui.Mix(window, Colors.Black, GlassTint);

        void WatchGlass()
        {
            if (!_test)
            {
                void Again(object a = null, object b = null) => Dispatcher.BeginInvoke(new Action(() => { if (!_closed) ApplyGlass(); }));
                Windows.Foundation.TypedEventHandler<Windows.UI.ViewManagement.UISettings, object> effects = Again;
                EventHandler<object> saver = Again;
                Microsoft.Win32.SessionSwitchEventHandler session = Again;   // remote desktop comes and goes
                GlassPane.Effects.AdvancedEffectsEnabledChanged += effects;
                Windows.System.Power.PowerManager.EnergySaverStatusChanged += saver;
                Microsoft.Win32.SystemEvents.SessionSwitch += session;
                Closed += (_, __) =>
                {
                    GlassPane.Effects.AdvancedEffectsEnabledChanged -= effects;
                    Windows.System.Power.PowerManager.EnergySaverStatusChanged -= saver;
                    Microsoft.Win32.SystemEvents.SessionSwitch -= session;
                };
            }
            IsVisibleChanged += (_, __) => PlaceGlass();
            Closed += (_, __) => { _closed = true; DropGlass(); };
        }

        /// <summary>Makes the window of the blur when the theme is glass and Windows can blur, and takes it away otherwise.</summary>
        void SettleGlass()
        {
            bool want = Theme.Glass && !_glassFailed && !_closed && (_test ? _testBlur == true : GlassPane.Can);
            if (want == (_glass != null)) return;
            if (!want) { DropGlass(); return; }
            Try(() => _glass = new GlassPane());
            _glassStale = true;
        }

        void DropGlass()
        {
            _glass?.Dispose();
            _glass = null;
            _glassAt = default;
        }

        /// <summary>The blur is an extra: without it the theme goes on with its plain tint.</summary>
        void Try(Action act)
        {
            try { act(); }
            catch (Exception ex)
            {
                Log.Error("glass", ex);
                _glassFailed = true;
                DropGlass();
                _body = default;
                Wake();
            }
        }

        /// <summary>The body of the panel. A strip of glass as thin as the folded handle cannot be seen, so it is painted.</summary>
        void PaintGlass(double folded)
        {
            _glassFolded = folded;
            PlaceGlass();
            _shape.Opacity = Theme.Glass && !Blurs ? GlassTint + (Theme.HandleGlassTint - GlassTint) * folded : 1;
            if (!Theme.Glass) return;
            var body = Blurs ? Theme.HandleGlass : Ui.Mix(Colors.Black, Theme.HandleGlass, folded);
            if (Blurs) body.A = (byte)Math.Round(255 * Math.Max(Touch, Theme.HandleGlassTint * folded));
            Theme.Body.Color = body;
        }

        void PlaceGlass()
        {
            if (_glass == null) return;
            IntPtr own = new WindowInteropHelper(this).Handle;
            if (_glassFolded > 0.995 || !IsVisible || own == IntPtr.Zero || !GetWindowRect(own, out RECT at)) { _glass.Hide(); return; }
            Try(() =>
            {
                double scale = _zoom * VisualTreeHelper.GetDpi(this).DpiScaleX;
                var now = (at, scale, _settings.LeftEdge);
                if (_glassStale || !now.Equals(_glassAt))
                {
                    (_glassStale, _glassAt) = (false, now);
                    _glass.Cut(_shape.Pieces(), ToGlass(at.Right - at.Left, scale, _settings.LeftEdge), scale);
                }
                _glass.Share = Math.Min(1, 2 * (1 - _glassFolded));
                _glass.Place(at.Left - _testAside, at.Top, at.Right - at.Left, at.Bottom - at.Top, own);
            });
        }

        /// <summary>From the units of the layout to the pixels of the window; at the left edge the panel is mirrored.</summary>
        static Func<Point, Point> ToGlass(double wide, double scale, bool left) =>
            p => new Point(left ? wide - p.X * scale : p.X * scale, p.Y * scale);
    }
}
