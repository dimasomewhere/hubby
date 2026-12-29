using System;

namespace EdgeMixer
{
    /// <summary>CSS-style cubic-bezier easing.</summary>
    public sealed class Curve
    {
        public static readonly Curve EaseOut = new Curve(0.23, 1, 0.32, 1);
        public static readonly Curve EaseInOut = new Curve(0.77, 0, 0.175, 1);
        public static readonly Curve CubicOut = new Curve(0.215, 0.61, 0.355, 1);
        /// <summary>Even pace with soft ends, for cross-fades.</summary>
        public static readonly Curve Gentle = new Curve(0.4, 0.1, 0.6, 0.9);
        public static readonly Curve Ease = new Curve(0.25, 0.1, 0.25, 1);

        /// <summary>The settings pages slide on it: fast at first, a long soft end.</summary>
        public static readonly Curve Page = new Curve(0.32, 0.72, 0, 1);

        readonly double _x1, _y1, _x2, _y2;
        Curve(double x1, double y1, double x2, double y2) { _x1 = x1; _y1 = y1; _x2 = x2; _y2 = y2; }

        public double At(double x)
        {
            if (x <= 0) return 0;
            if (x >= 1) return 1;
            static double B(double t, double a, double c) { double u = 1 - t; return 3 * u * u * t * a + 3 * u * t * t * c + t * t * t; }
            double lo = 0, hi = 1;
            for (int i = 0; i < 24; i++)
            {
                double m = (lo + hi) / 2;
                if (B(m, _x1, _x2) < x) lo = m; else hi = m;
            }
            return B((lo + hi) / 2, _y1, _y2);
        }
    }

    /// <summary>A timed value for small transitions, stepped by the frame loop. A new target starts from wherever
    /// the value is now.</summary>
    public sealed class Tween
    {
        public double Value { get; private set; }
        public double Target { get; private set; }
        double _from, _elapsed, _duration, _delay;
        Curve _curve = Curve.EaseOut;
        bool _running;

        public Tween(double v) { Value = Target = v; }

        /// <summary>With Windows animations off the value jumps, unless it is a plain fade (<paramref name="always"/>).</summary>
        public void Go(double to, double ms, double delay = 0, Curve curve = null, bool always = false)
        {
            if ((Spring.Reduced && !always) || ms <= 0) { Snap(to); return; }
            _from = Value; Target = to; _elapsed = 0;
            _duration = ms / 1000; _delay = delay / 1000;
            _curve = curve ?? Curve.EaseOut;
            _running = true;
        }

        public void Snap(double v) { Value = Target = v; _running = false; }

        /// <returns>true while the value is still changing.</returns>
        public bool Step(double dt)
        {
            if (!_running) return false;
            _elapsed += dt;
            double x = (_elapsed - _delay) / _duration;
            Value = _from + (Target - _from) * _curve.At(x);
            if (x >= 1) { Value = Target; _running = false; }
            return true;
        }
    }
}
