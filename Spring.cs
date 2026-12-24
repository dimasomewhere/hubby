using System;

namespace EdgeMixer
{
    /// <summary>Damped spring used for every "liquid" motion in the UI.</summary>
    public sealed class Spring
    {
        public double Value;
        public double Velocity;
        public double Target;
        public double K;
        public double D;
        public double Eps;

        public Spring(double value, double k = 300, double d = 26, double eps = 0.02)
        {
            Value = Target = value;
            K = k; D = d; Eps = eps;
        }

        /// <summary>Windows "Animation effects" is off: motion jumps straight to its end state.</summary>
        public static bool Reduced;

        public bool AtRest => Math.Abs(Value - Target) < Eps && Math.Abs(Velocity) < Eps;

        /// <returns>true while the spring is still moving.</returns>
        public bool Step(double dt)
        {
            if (Reduced && (Value != Target || Velocity != 0)) { Value = Target; Velocity = 0; return true; }
            if (AtRest)
            {
                if (Value != Target) { Value = Target; Velocity = 0; return true; }
                return false;
            }
            int n = Math.Max(1, (int)Math.Ceiling(dt / (1.0 / 240.0)));
            double h = dt / n;
            for (int i = 0; i < n; i++)
            {
                double a = -K * (Value - Target) - D * Velocity;
                Velocity += a * h;
                Value += Velocity * h;
            }
            return true;
        }

        public void Snap(double v)
        {
            Value = Target = v;
            Velocity = 0;
        }
    }
}
