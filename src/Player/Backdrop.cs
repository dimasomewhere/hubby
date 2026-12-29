using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeMixer
{
    /// <summary>An animated gradient from the generator (gradient-generator\widget.html): the same maths as its shader,
    /// written for the processor. Four colours: a base and three soft spots that drift over it, light, accent and dark.
    /// All motion is made of whole waves of the loop, so the end meets the beginning.</summary>
    sealed class GradientRecipe
    {
        /// <summary>What the generator's button "Отдать рецепт Claude" gives, one string per gradient. The first is the main one.</summary>
        static readonly string[] Texts =
        {
            """{"c":["#3056a1","#f6b6f5","#b82a36","#19051c"],"b":[[0.95,0.08,0.49,0.46],[0.15,0.5,0.49,0.49],[0.52,0.95,0.51,0.29]],"s":[1.59,4.51,3.92],"f":[[[1,5.39,2.7,0.74],[0.3,0.28,0.07,0.1],[6.2,3.36,3.44,0.51]],[[5,0.91,3,0.32],[0.13,0.04,0.04,0.01],[3.23,1.34,1.15,4.7]],[[5,3.94,6,0.48],[0.05,0.03,0.05,0.02],[3.29,4.41,5.81,1.52]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""",
            """{"c":["#0137a2","#f6b6f5","#51d0f0","#19051c"],"b":[[0.95,0.08,0.49,0.46],[0.15,0.5,0.49,0.49],[0.52,0.95,0.51,0.29]],"s":[1.59,4.51,3.92],"f":[[[1,5.39,2.7,0.74],[0.3,0.28,0.07,0.1],[6.2,3.36,3.44,0.51]],[[5,0.91,3,0.32],[0.13,0.04,0.04,0.01],[3.23,1.34,1.15,4.7]],[[5,3.94,6,0.48],[0.05,0.03,0.05,0.02],[3.29,4.41,5.81,1.52]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""",
            """{"c":["#8c0dce","#ec5f0a","#f3b33e","#19051c"],"b":[[0.95,0.08,0.49,0.46],[0.15,0.5,0.49,0.49],[0.52,0.95,0.51,0.29]],"s":[1.59,4.51,3.92],"f":[[[1,5.39,2.7,0.74],[0.3,0.28,0.07,0.1],[6.2,3.36,3.44,0.51]],[[5,0.91,3,0.32],[0.13,0.04,0.04,0.01],[3.23,1.34,1.15,4.7]],[[5,3.94,6,0.48],[0.05,0.03,0.05,0.02],[3.29,4.41,5.81,1.52]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""",
        };

        /// <summary>The ways to move: shapes and motion of a gradient, everything but its colours. Only "c" is not used, the
        /// user wants the colours as they are set. The dark spot is a star in every one of them and stands far enough from the column for
        /// its rays to be seen all through the loop: the user wants the star always there.</summary>
        internal static readonly string[] Moves =
        {
            """{"c":["#3056a1","#f6b6f5","#b82a36","#19051c"],"b":[[0.95,0.08,0.49,0.46],[0.15,0.5,0.49,0.49],[0.36,0.7,0.51,0.29]],"s":[1.59,4.51,3.92],"f":[[[1,5.39,2.7,0.74],[0.3,0.28,0.07,0.1],[6.2,3.36,3.44,0.51]],[[5,0.91,3,0.32],[0.13,0.04,0.04,0.01],[3.23,1.34,1.15,4.7]],[[5,3.94,6,0.48],[0.05,0.03,0.05,0.02],[3.29,4.41,5.81,1.52]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""",
            """{"format":"Широкий","c":["#c05a30","#f7a468","#8a62a0","#a8481f"],"b":[[0.12,0.1,0.5,0.42],[0.78,0.66,0.42,0.36],[0.38,0.36,0.45,0.29]],"s":[1.16,6.09,3.5],"f":[[[1,3.42,1.47,0.65],[0.36,0.17,0.15,0.11],[0.78,4.74,4.81,4.84]],[[1,1.99,1.66,0.77],[0.14,0.28,0.03,0.04],[0.37,5.65,0.71,2.98]],[[5,5.31,5,0.5],[0.05,0.03,0.05,0.02],[3.29,4.41,5.81,1.52]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""",
            """{"format":"Широкий","c":["#2a767f","#b0eadf","#266e74","#0a2024"],"b":[[0.04,0.02,0.52,0.4],[0.95,0.4,0.3,0.4],[0.36,0.58,0.36,0.34]],"s":[4.27,1.51,4.66],"f":[[[1,5.74,1.51,0.81],[0.19,0.22,0.02,0.07],[4.65,5.82,0.14,0.22]],[[5,4.11,5,0.49],[0.13,0.05,0.07,0.03],[5.17,0.83,4.34,3.35]],[[5,2.78,7,0.32],[0.09,0.07,0.03,0],[4.63,5.25,4.85,5.49]]],"loop":12,"size":100,"soft":31,"drift":69,"grain":8,"form":100}""",
        };

        /// <summary>Every way to move in each of the three sets of colours; the first three move in the first way.</summary>
        public static readonly IReadOnlyList<GradientRecipe> All = Enumerable.Range(0, Moves.Length * Texts.Length)
            .Select(i => new GradientRecipe(Dress(Moves[i / Texts.Length], Colors(Texts[i % Texts.Length])), i / Texts.Length)).ToArray();

        const string InText = "\"c\":\\[[^\\]]*\\]";
        static string Colors(string text) => System.Text.RegularExpressions.Regex.Match(text, InText).Value;
        static string Dress(string text, string colors) => System.Text.RegularExpressions.Regex.Replace(text, InText, colors);

        /// <summary>A gradient as it is, only its four colours, "c", are those of a cover.</summary>
        public static GradientRecipe FromCover(BitmapSource cover, int move = 0) => new GradientRecipe(TextFor(cover, move), move);
        internal static string TextFor(BitmapSource cover, int move = 0) => Dress(Moves[move],
            "\"c\":[" + string.Join(",", CoverColors.Of(cover, Lab).Select(q => "\"#" + Rgb(q).ToString().Substring(3).ToLowerInvariant() + "\"")) + "]");

        /// <summary>Which of the ways to move it has.</summary>
        public readonly int Move;
        readonly string _dress;
        /// <summary>The same colours, moving in another way.</summary>
        public GradientRecipe Moving(int move) => new GradientRecipe(Dress(Moves[move], _dress), move);
        /// <summary>Its colours without the dark one, for light on something dark: the base, the light and the accent.</summary>
        public Color[] Shades => new[] { Rgb(_colors[2]), Rgb(_colors[1]), Rgb(_colors[0]) };
        public bool SameColors(GradientRecipe other) => _dress == other._dress;

        /// <summary>One of the soft spots.</summary>
        readonly record struct Spot(double X, double Y, double Rx, double Ry, double Phase, int Dir, double[] F, double[] A, double[] G);

        readonly (double L, double A, double B)[] _colors;
        readonly Spot _light, _accent, _dark;
        readonly double _size, _soft, _drift, _form;
        /// <summary>Seconds until the motion repeats.</summary>
        public readonly double Loop;
        /// <summary>0…1</summary>
        public readonly double Grain;

        public GradientRecipe(string json, int move = 0)
        {
            (Move, _dress) = (move, Colors(json));
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            double N(string name) => r.GetProperty(name).GetDouble();
            static double[] Row(JsonElement e) => e.EnumerateArray().Select(v => v.GetDouble()).ToArray();
            _colors = r.GetProperty("c").EnumerateArray().Select(c => Lab((Color)ColorConverter.ConvertFromString(c.GetString()))).ToArray();
            var phases = Row(r.GetProperty("s"));
            Spot At(int i, int dir)
            {
                var b = Row(r.GetProperty("b")[i]);
                var f = r.GetProperty("f")[i];
                return new Spot(b[0], b[1], b[2], b[3], phases[i], dir, Row(f[0]), Row(f[1]), Row(f[2]));
            }
            (_light, _accent, _dark) = (At(0, 1), At(1, -1), At(2, 1));
            Loop = N("loop");
            _size = N("size") / 100;
            _soft = 3.4 - N("soft") / 100 * 2.4;
            _drift = N("drift") / 100;
            Grain = N("grain") / 100;
            _form = N("form") / 100;
        }

        /// <summary>The colour (OKLab) at a point, 0…1 both ways, of a picture w × h at the moment t, 0…2π.</summary>
        public (double L, double A, double B) At(double x, double y, double w, double h, double t)
        {
            double px = x + 0.09 * _drift * Math.Sin(y * 4 + t + _light.Phase), py = y + 0.09 * _drift * Math.Cos(x * 4 - t + _accent.Phase);
            var q = _colors[0];
            q = Mix(q, _colors[2], Cover(_accent, px, py, w, h, t) * 0.9);
            q = Mix(q, _colors[1], Cover(_light, px, py, w, h, t));
            return Mix(q, _colors[3], Cover(_dark, px, py, w, h, t) * 0.96);
        }

        public static (double L, double A, double B) Mix((double L, double A, double B) a, (double L, double A, double B) b, double k) =>
            (a.L + (b.L - a.L) * k, a.A + (b.A - a.A) * k, a.B + (b.B - a.B) * k);

        /// <summary>What is seen on the way from one gradient to another, as a list of gradients with their shares. Those that
        /// move alike become one with colours in between, so the list is never longer than there are ways to move.</summary>
        public static List<(GradientRecipe Recipe, double Share)> Between(List<(GradientRecipe Recipe, double Share)> before, GradientRecipe after, double k)
        {
            var seen = new List<(GradientRecipe, double)>();
            foreach (var alike in before.Select(p => (p.Recipe, Share: p.Share * (1 - k))).Append((Recipe: after, Share: k)).Where(p => p.Share > 0).GroupBy(p => p.Recipe.Move))
            {
                double all = 0;
                var one = new GradientRecipe(Moves[alike.Key], alike.Key);
                foreach (var (recipe, share) in alike)
                {
                    all += share;
                    for (int i = 0; i < one._colors.Length; i++) one._colors[i] = Mix(one._colors[i], recipe._colors[i], share / all);
                }
                seen.Add((one, all));
            }
            return seen;
        }

        double Fall(double d) => Math.Exp(-Math.Pow(d + 1e-4, _soft));

        double Cover(in Spot s, double x, double y, double w, double h, double t)
        {
            double p = s.Phase;
            double ox = (Math.Sin(t * s.Dir + p) + 0.45 * Math.Sin(2 * t + p * 1.7)) * _drift * 0.2;
            double oy = (Math.Cos(t * s.Dir + p * 1.3) + 0.45 * Math.Cos(2 * t - p)) * _drift * 0.2;
            double breath = _size * (1 + 0.35 * _drift * Math.Sin(t + p * 2));
            double zx = s.Rx * breath * w, zy = s.Ry * breath * h;
            int type = (int)Math.Round(s.F[0]);
            if (type > 0) { double round = Math.Sqrt(zx * zy); zx += (round - zx) * _form; zy += (round - zy) * _form; }
            double dx = (x - s.X - ox) * w / zx, dy = (y - s.Y - oy) * h / zy;
            double plain = Fall(Math.Sqrt(dx * dx + dy * dy));
            return type == 0 ? plain : plain + (Math.Clamp(Shape(type, s, dx, dy, t), 0, 1) - plain) * _form;
        }

        /// <summary>For the self-test: the middle of the star, the dark spot, at the moment t, in shares of the picture.</summary>
        internal (double X, double Y) Star(double t)
        {
            double p = _dark.Phase, x = 0, y = 0;
            double mx = _dark.X + (Math.Sin(t + p) + 0.45 * Math.Sin(2 * t + p * 1.7)) * _drift * 0.2, my = _dark.Y + (Math.Cos(t + p * 1.3) + 0.45 * Math.Cos(2 * t - p)) * _drift * 0.2;
            for (int i = 0; i < 20; i++) (x, y) = (mx - 0.09 * _drift * Math.Sin(y * 4 + t + _light.Phase), my - 0.09 * _drift * Math.Cos(x * 4 - t + _accent.Phase));
            return (x, y);
        }

        static double Far(double x, double y) => Math.Sqrt(x * x + y * y);

        /// <summary>The spots that are not round: 1 blob, 2 ring, 3 crescent, 4 ribbon, 5 star, 6 drops.</summary>
        double Shape(int type, in Spot s, double x, double y, double t)
        {
            double turn = s.F[1] + _drift * Math.Sin(t + s.Phase), v = 2 * _drift;
            double dx = Math.Cos(turn) * x + Math.Sin(turn) * y, dy = Math.Cos(turn) * y - Math.Sin(turn) * x;
            double len = Far(dx, dy), q = Math.Atan2(dy, dx + 1e-5), n = Ui.Smooth(len / 1.2);
            var (f, a, g) = (s.F, s.A, s.G);
            double r = len / Math.Max(0.3, 1 + n * (a[0] * Math.Cos(2 * q + g[0] + v * Math.Sin(t + g[1])) + a[1] * Math.Cos(3 * q + g[1] + v * Math.Cos(t + g[2]))
                                                  + a[2] * Math.Cos(5 * q + g[2] + v * Math.Sin(t + g[3])) + a[3] * Math.Cos(7 * q + g[3] + v * Math.Cos(t + g[0]))));
            switch (type)
            {
                case 1: return Fall(r);
                case 2: return Fall(Math.Abs(r - 1) / 0.42);
                case 3: return 1.35 * Fall(r * 0.85) * (1 - Fall(Far(dx - f[3], dy) / 0.8));
                case 4: return Fall(Far(dx * 0.5, (dy - 0.6 * Math.Sin(dx * f[2] + g[0] + v * Math.Sin(t))) * 1.9));
                case 5: return Fall(r / (1 + n * f[3] * Math.Cos(f[2] * q)));
            }
            double free = 1;
            for (int i = 0; i < 4; i++)
            {
                double at = 0.55 + 0.35 * Math.Sin(g[i] * 3 + i), way = g[i] + i * 1.57;
                free *= 1 - Fall(Far(dx - at * Math.Cos(way), dy - at * Math.Sin(way)) / (0.42 + 0.16 * Math.Sin(t + g[i] * 2)));
            }
            return 1 - free;
        }

        static (double, double, double) Lab(Color c)
        {
            static double Lin(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            double r = Lin(c.R), g = Lin(c.G), b = Lin(c.B);
            double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b),
                   s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
            return (0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s, 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s, 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s);
        }

        static readonly byte[] Gamma = Enumerable.Range(0, 4097).Select(i => i / 4096.0)
            .Select(v => (byte)Math.Round(255 * (v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055))).ToArray();

        public static Color Rgb((double L, double A, double B) q)
        {
            double l = q.L + 0.3963377774 * q.A + 0.2158037573 * q.B, m = q.L - 0.1055613458 * q.A - 0.0638541728 * q.B, n = q.L - 0.0894841775 * q.A - 1.291485548 * q.B;
            l *= l * l; m *= m * m; n *= n * n;
            static byte G(double v) => Gamma[(int)(Math.Clamp(v, 0, 1) * 4096)];
            return Color.FromRgb(G(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * n), G(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * n), G(-0.0041960863 * l - 0.7034186147 * m + 1.707614701 * n));
        }
    }

    /// <summary>The living gradient behind the player. It is soft, so it is worked out on a coarse grid and stretched. Towards
    /// the column it dissolves into the card. On a card with more rows under the player the same picture simply goes on downwards: what was
    /// seen before the card grew does not change.</summary>
    sealed class Backdrop : FrameworkElement
    {
        /// <summary>How much of the card's own colour lies over the gradient. The user's choice for the dark card is 30 %; dark
        /// text on the light card needs much more.</summary>
        public static double Veil => Theme.Current == 2 ? 0.72 : 0.3;
        /// <summary>Drawn beyond its edges, for the moments when the springs of the card overshoot; the card's shape cuts it.</summary>
        const double Bleed = 6;
        const double Cell = 5, Fps = 30;

        readonly Tween _shown = new Tween(0);
        WriteableBitmap _bitmap;
        byte[] _pixels;
        double _time, _sinceDrawn;
        int _drawnTheme = -1;
        bool _wasVisible;
        double _w, _h, _all;   // the size of the player and the height with the rows under it: a property of the element costs too much to read for every point

        public GradientRecipe Recipe { get; internal set; } = GradientRecipe.All[0];
        /// <summary>While one gradient flows into another: what was seen before, and how far it has gone.</summary>
        List<(GradientRecipe Recipe, double Share)> _before;
        readonly Tween _flow = new Tween(1);
        public bool Flows => _before != null;
        /// <summary>A gradient stays this long, in seconds, then another one, picked at random, takes its place: it moves in another way and,
        /// without the colours of a cover, has other colours too.</summary>
        public const double Stay = 30;
        const int FlowMs = 4000;
        /// <summary>The time goes on while the card is closed, when no frames are drawn.</summary>
        internal Func<double> Clock = () => Environment.TickCount64 / 1000.0;
        double? _since;
        /// <summary>For the self-test: the wait for the next gradient begins anew, by the clock of now.</summary>
        internal void WaitAnew() => _since = null;
        /// <summary>"Анимации" is off: it stands as it is now, opens the same each time, and a new cover changes its colours at once. A change of colours that has begun comes to its end.</summary>
        public bool Still { get; set; }
        /// <summary>For measuring the load without it.</summary>
        internal bool TestOff;
        internal int Drawn { get; private set; }
        /// <summary>0…1: nothing plays, or a high contrast theme, and it is away.</summary>
        public double Shown => _shown.Value;
        /// <summary>Seconds it has been moving.</summary>
        public double Time { get => _time; internal set => _time = value; }

        public Backdrop()
        {
            IsHitTestVisible = false;
            UseLayoutRounding = false;   // the card moves by parts of a pixel: rounded, the gradient left a dark hairline at its edge
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.Linear);
        }

        /// <param name="over">how much taller than the player the card is</param>
        public void Size(double width, double height, double over)
        {
            double all = height + Math.Max(0, over);
            if (_w == width && _h == height && _all == all) return;
            Width = _w = width;
            _h = height;
            Height = _all = all;
            InvalidateVisual();
        }

        /// <param name="visible">it is on the screen: only then it moves</param>
        /// <returns>true while it comes or goes.</returns>
        public bool Step(double dt, bool visible, bool wanted)
        {
            double to = wanted && !Theme.HighContrast ? 1 : 0;
            if (TestOff) visible = false;
            Alternate(visible && _wasVisible);
            if (visible && !_wasVisible && !(Still && _laid)) NewShore();
            _wasVisible = visible;
            if (!visible) _shown.Snap(to);
            else if (_shown.Target != to) _shown.Go(to, 380, curve: Curve.Gentle, always: true);
            bool moving = _shown.Step(dt);
            if (!visible || _shown.Value <= 0 || !(Width > 0)) return moving;
            bool still = Still || Spring.Reduced;
            if (!still) _time += dt;
            if (_before != null && !_flow.Step(dt)) { _before = null; _drawnTheme = -1; }   // the last picture has the new colours alone
            _sinceDrawn += dt;
            bool changed = _bitmap == null || _bitmap.PixelHeight != Rows || _drawnTheme != Theme.Current;
            if (changed || (!still || _before != null) && _sinceDrawn >= 1 / (Fps + 1)) Draw();
            return moving;
        }

        BitmapSource _worn;
        const int WearMs = 1200;
        /// <summary>The colours of this cover, until another one comes; null: the three sets of colours take turns again. The motion goes on.</summary>
        public void Wear(BitmapSource cover)
        {
            if (ReferenceEquals(cover, _worn)) return;
            _worn = cover;
            _since = null;
            var to = cover == null ? Any(GradientRecipe.All.Where(r => r.Move == Recipe.Move)) : GradientRecipe.FromCover(cover, Recipe.Move);
            bool seen = _wasVisible && _shown.Value > 0 && !Spring.Reduced && !Still;
            // a track skipped while the colours still flow: on from what is seen now
            _before = seen ? Seen() : null;
            Recipe = to;
            _flow.Snap(seen ? 0 : 1);
            if (seen) _flow.Go(1, WearMs, curve: Curve.EaseInOut);
            _drawnTheme = -1;
            InvalidateVisual();
        }

        static T Any<T>(IEnumerable<T> of) { var all = of.ToList(); return all[Chance.Next(all.Count)]; }

        List<(GradientRecipe, double)> Seen() => GradientRecipe.Between(_before ?? new List<(GradientRecipe, double)>(), Recipe, _before == null ? 1 : _flow.Value);

        /// <param name="seen">it flows over; otherwise, on a closed card, it is simply another one</param>
        void Alternate(bool seen)
        {
            if (Still) { _since = null; return; }   // once it moves again, the wait begins anew
            double now = Clock();
            _since ??= now;
            if (now - _since < Stay || seen && Spring.Reduced) return;
            _since = now;
            _before = seen ? Seen() : null;
            Recipe = _worn == null ? Any(GradientRecipe.All.Where(r => r.Move != Recipe.Move && !r.SameColors(Recipe)))
                : Recipe.Moving(Any(Enumerable.Range(0, GradientRecipe.Moves.Length).Where(m => m != Recipe.Move)));
            _flow.Snap(seen ? 0 : 1);
            if (seen) _flow.Go(1, FlowMs, curve: Curve.EaseInOut);
            _drawnTheme = -1;
            InvalidateVisual();
        }

        /// <summary>What is seen at a point of the card, 0…1 both ways, further down more than 1: the gradient under the veil, and how solid it is.</summary>
        public (Color Color, double Alpha) At(double x, double y)
        {
            double t = _time / Recipe.Loop * 2 * Math.PI;
            return At(x, y, t, Shore(y, t));
        }

        (Color Color, double Alpha) At(double x, double y, double t, (double End, double Wide) shore)
        {
            var (end, wide) = shore;
            double a = (1 - Ui.Smooth((x - end + wide) / wide));
            if (a <= 0) return (Theme.Bg.Color, 0);
            var lab = Recipe.At(x, y, _w, _h, t);
            if (_before != null)
            {
                (double L, double A, double B) was = default; double all = 0;
                foreach (var (recipe, share) in _before) was = GradientRecipe.Mix(was, recipe.At(x, y, _w, _h, _time / recipe.Loop * 2 * Math.PI), share / (all += share));
                lab = GradientRecipe.Mix(was, lab, _flow.Value);
            }
            var c = Ui.Mix(GradientRecipe.Rgb(lab), Theme.Bg.Color, Veil);
            if (Theme.Current == 2) return (c, a);
            // white text needs 4.5 : 1: only where the light spot is brighter than that, it is held back
            double light = Luminance(c) * a, k = light > Brightest ? Math.Pow(Brightest / light, 1 / 2.2) : 1;
            return (Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k)), a);
        }

        readonly double[] _shore = new double[4];
        static readonly Random Chance = new Random();
        bool _laid;
        void NewShore() { _laid = true; for (int i = 0; i < _shore.Length; i++) _shore[i] = Chance.NextDouble() * 2 * Math.PI; }

        /// <summary>Where the gradient ends at this height and over what width it dissolves, both in shares of the card. Not a
        /// straight line: waves of different lengths that wander with the loop, laid anew each time the card opens.</summary>
        internal (double End, double Wide) Shore(double y, double t) =>
            (0.77 + 0.08 * Math.Sin(4.1 * y + t + _shore[0]) + 0.05 * Math.Sin(8.3 * y - t + _shore[1]) + 0.02 * Math.Sin(14 * y + 2 * t + _shore[2]),
             0.4 + 0.1 * Math.Sin(5.2 * y - t + _shore[3]));

        const double Brightest = 0.15;
        static readonly double[] Linear = Enumerable.Range(0, 256).Select(i => i / 255.0).Select(v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4)).ToArray();
        static double Luminance(Color c) => 0.2126 * Linear[c.R] + 0.7152 * Linear[c.G] + 0.0722 * Linear[c.B];

        /// <summary>The rows of the picture behind the player itself, how high one is, and all of them. The first ones stay as they are when more follow.</summary>
        int OwnRows => (int)Math.Ceiling(_h / Cell);
        double RowH => (_h + 2 * Bleed) / OwnRows;
        int Rows => (int)Math.Ceiling((_all + 2 * Bleed) / RowH - 0.001);

        void Draw()
        {
            Drawn++;
            (_sinceDrawn, _drawnTheme) = (0, Theme.Current);
            int w = (int)Math.Ceiling(Width / Cell), h = Rows, own = OwnRows;
            if (_bitmap == null || _bitmap.PixelWidth != w || _bitmap.PixelHeight != h)
            {
                _bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
                _pixels = new byte[w * h * 4];
                InvalidateVisual();
            }
            double t = _time / Recipe.Loop * 2 * Math.PI;
            for (int j = 0, i = 0; j < h; j++)
            {
                double y = (j + 0.5) / own;
                var shore = Shore(y, t);
                for (int k = 0; k < w; k++, i += 4)
                {
                    var (c, a) = At((k + 0.5) / w, y, t, shore);
                    _pixels[i] = (byte)(c.B * a); _pixels[i + 1] = (byte)(c.G * a); _pixels[i + 2] = (byte)(c.R * a); _pixels[i + 3] = (byte)(255 * a);
                }
            }
            _bitmap.WritePixels(new Int32Rect(0, 0, w, h), _pixels, w * 4, 0);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_bitmap == null) return;
            // at the outer side it goes on past the edge, towards the column it has dissolved by then
            dc.DrawImage(_bitmap, new Rect(-Bleed, -Bleed, Width + Bleed, _bitmap.PixelHeight * RowH));
            dc.DrawRectangle(Noise(Recipe.Grain), null, new Rect(0, 0, Width, Height));
        }

        static readonly Dictionary<double, Brush> Noises = new Dictionary<double, Brush>();

        /// <summary>The grain of the recipe: single dots a hair lighter or darker. It also hides the steps between close colours.</summary>
        static Brush Noise(double grain)
        {
            if (Noises.TryGetValue(grain, out var known)) return known;
            const int N = 128;
            var random = new Random(7);
            var dots = new byte[N * N * 4];
            double most = (1 / 255.0 + grain * 0.1) / 2 * 255;
            for (int i = 0; i < dots.Length; i += 4)
            {
                double v = (random.NextDouble() * 2 - 1) * most;
                byte a = (byte)Math.Round(Math.Abs(v));
                dots[i + 3] = a;
                if (v > 0) dots[i] = dots[i + 1] = dots[i + 2] = a;
            }
            var brush = new ImageBrush(BitmapSource.Create(N, N, 96, 96, PixelFormats.Pbgra32, null, dots, N * 4))
            {
                TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, N, N),
            };
            brush.Freeze();
            return Noises[grain] = brush;
        }
    }
}
