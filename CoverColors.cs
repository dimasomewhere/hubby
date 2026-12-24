using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeMixer
{
    /// <summary>Four colours of a cover for the gradient: base, light, accent, dark. Only the lightness is brought into the
    /// range the gradient needs, hues are the cover's own: a grey cover gives a grey gradient.</summary>
    static class CoverColors
    {
        const int Side = 32, Groups = 6;

        public static (double L, double A, double B)[] Of(BitmapSource cover, Func<Color, (double L, double A, double B)> lab)
        {
            var small = new FormatConvertedBitmap(new TransformedBitmap(cover, new ScaleTransform((double)Side / cover.PixelWidth, (double)Side / cover.PixelHeight)), PixelFormats.Bgra32, null, 0);
            int w = small.PixelWidth, h = small.PixelHeight;
            var px = new byte[w * h * 4];
            small.CopyPixels(px, w * 4, 0);
            var all = Enumerable.Range(0, w * h).Select(i => lab(Color.FromRgb(px[i * 4 + 2], px[i * 4 + 1], px[i * 4]))).ToArray();
            static double Far((double L, double A, double B) p, (double L, double A, double B) q) =>
                (p.L - q.L) * (p.L - q.L) * 0.5 + (p.A - q.A) * (p.A - q.A) * 3 + (p.B - q.B) * (p.B - q.B) * 3;
            // k-means from the points farthest apart: the same cover always gives the same colours
            var mid = new List<(double L, double A, double B)> { all[0] };
            while (mid.Count < Groups) mid.Add(all.OrderByDescending(p => mid.Min(m => Far(p, m))).First());
            var share = new double[Groups];
            for (int turn = 0; turn < 12; turn++)
            {
                var sum = new (double L, double A, double B)[Groups];
                Array.Clear(share);
                foreach (var p in all)
                {
                    int near = 0;
                    for (int i = 1; i < Groups; i++) if (Far(p, mid[i]) < Far(p, mid[near])) near = i;
                    sum[near] = (sum[near].L + p.L, sum[near].A + p.A, sum[near].B + p.B);
                    share[near]++;
                }
                for (int i = 0; i < Groups; i++) if (share[i] > 0) mid[i] = (sum[i].L / share[i], sum[i].A / share[i], sum[i].B / share[i]);
                for (int i = 0; i < Groups; i++) share[i] /= all.Length;
            }
            static double Chroma((double L, double A, double B) c) => Math.Sqrt(c.A * c.A + c.B * c.B);
            var found = Enumerable.Range(0, Groups).Where(i => share[i] > (Chroma(mid[i]) > 0.1 ? 0.004 : 0.012)).Select(i => (c: mid[i], n: share[i])).ToList();
            // yellow held dark enough for white text turns to mud: it gives way to the other colours of the cover
            static double Clean((double L, double A, double B) c) { double hue = Math.Atan2(c.B, c.A) * 180 / Math.PI; return Chroma(c) > 0.05 && hue > 60 && hue < 125 ? 0.3 : 1; }
            var main = found.OrderByDescending(x => Math.Sqrt(x.n) * (0.02 + Chroma(x.c)) * Clean(x.c)).First().c;
            double Differs((double L, double A, double B) c) => Math.Sqrt((c.A - main.A) * (c.A - main.A) + (c.B - main.B) * (c.B - main.B));
            var accent = found.OrderByDescending(x => Math.Pow(x.n, 0.4) * (Differs(x.c) + 0.3 * Chroma(x.c)) * Clean(x.c)).First();
            var light = found.OrderByDescending(x => Math.Pow(x.n, 0.2) * (x.c.L + Differs(x.c) + 0.5 * Math.Sqrt(Far(x.c, accent.c)))).First();
            static (double, double, double) Fit((double L, double A, double B) c, double low, double high, double most)
            {
                double k = Chroma(c) > most ? most / Chroma(c) : 1;
                return (Math.Clamp(c.L, low, high), c.A * k, c.B * k);
            }
            // on a cover with a colour of its own a little skin or dust, made lighter, would turn the whole gradient beige, and black,
            // made lighter, grey: shades of the main colour come in their place
            double full = Chroma(main);
            static double Hue((double L, double A, double B) c) => Math.Atan2(c.B, c.A);
            bool Alike((double L, double A, double B) c) => Math.Cos(Hue(c) - Hue(main)) > Math.Cos(40 * Math.PI / 180);
            bool Pale(((double L, double A, double B) c, double n) x) => full > 0.07 && Chroma(x.c) < full && (x.n < 0.2 || x.c.L < 0.4 && Chroma(x.c) < 0.05) && (Chroma(x.c) < 0.05 || Alike(x.c));
            (double, double, double) Shade(double l, double chroma, double turn) => (l, chroma * Math.Cos(Hue(main) + turn), chroma * Math.Sin(Hue(main) + turn));
            bool paleLight = Pale(light), paleAccent = Pale(accent);
            var dark = (0.17, main.A * 0.25, main.B * 0.25);
            var first = Fit(main, main.L < 0.25 ? 0.27 : 0.40, 0.55, 0.17);
            if (paleLight || paleAccent) first = Shade(first.Item1, Math.Min(0.17, full * 1.35), 0);
            return new[]
            {
                first,
                paleLight ? Shade(0.61, Math.Min(0.17, full * 1.6), 0) : Fit(light.c, main.L < 0.25 ? 0.45 : 0.74, 0.84, 0.12),
                paleAccent ? Shade(0.48, Math.Min(0.18, full * 1.65), -0.17) : Fit(accent.c, 0.46, 0.60, 0.19),
                dark,
            };
        }
    }
}
