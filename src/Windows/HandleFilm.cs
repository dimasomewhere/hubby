using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeMixer
{
    /// <summary>A window as small as the handle, over it, for the wave. The panel's own window is as high as the screen, and Windows
    /// copies the whole of it for every picture: that took 3 % of a processor core, for a dot of 4 px. The pictures are drawn once and kept, so a
    /// wave costs no more than showing them. Clicks go through to the handle.</summary>
    sealed class HandleFilm : IDisposable
    {
        /// <summary>Pictures a second.</summary>
        public const int Fps = 64;

        readonly IntPtr _owner;
        IntPtr _window, _dc, _bitmap, _before, _bits;
        int _w, _h;
        bool _shown;
        (Rect Place, int Picture) _last;
        string _look, _lookOf;
        Rect _lookAt;
        internal readonly HandleLight _light = new HandleLight();
        // the pictures of the last wave
        (string Look, byte[][] Pictures) _kept;

        public HandleFilm(IntPtr owner) { _owner = owner; }

        /// <summary>For the self-test and the measuring: pictures drawn, and shown.</summary>
        internal int Drawn { get; private set; }
        internal int Seen { get; private set; }

        /// <param name="look">all else the pictures depend on: another look, and they are drawn anew</param>
        /// <param name="at">seconds since it began</param>
        /// <param name="place">of the light on the screen, in pixels</param>
        /// <param name="set">gives the light the state of this moment</param>
        public bool Show(string look, double at, double length, Rect place, bool mirrored, double opacity, Action<HandleLight, double> set)
        {
            double x = Math.Floor(place.X + 0.001), y = Math.Floor(place.Y + 0.001);
            int w = (int)Math.Ceiling(place.Width) + 1, h = (int)Math.Ceiling(place.Height) + 1;
            if (_lookOf != look || _lookAt != place) (_lookOf, _lookAt, _look) = (look, place, $"{look} {place.X - x:0.00} {place.Y - y:0.00} {w} {h} {mirrored}");
            look = _look;
            if (_kept.Look != look) _kept = (look, new byte[(int)Math.Ceiling(length * Fps) + 1][]);
            var film = _kept;
            int k = Math.Clamp((int)(at * Fps), 0, film.Pictures.Length - 1);
            if (_shown && _last == (place, k)) return true;
            _last = (place, k);
            if (film.Pictures[k] == null)
            {
                set(_light, (double)k / Fps);
                var drawn = Draw(place.X - x, place.Y - y, w, h, place.Width / HandleLight.W, mirrored);
                var before = k > 0 ? film.Pictures[k - 1] : null;
                film.Pictures[k] = before != null && drawn.AsSpan().SequenceEqual(before) ? before : drawn;   // the same picture need not be shown again
            }
            if (!Ready(w, h)) return false;
            return Put(film.Pictures[k], (int)x, (int)y, opacity);
        }

        bool Put(byte[] picture, int x, int y, double opacity)
        {
            int w = _w, h = _h;
            Marshal.Copy(picture, 0, _bits, w * h * 4);
            var to = new Spot { X = x, Y = y }; var size = new Spot { X = w, Y = h }; var from = new Spot();
            var blend = new Blend { Alpha = (byte)Math.Round(255 * Math.Clamp(opacity, 0, 1)), Format = 1 };
            if (!UpdateLayeredWindow(_window, IntPtr.Zero, ref to, ref size, _dc, ref from, 0, ref blend, 2)) return false;
            if (!_shown) { ShowWindow(_window, 8); _shown = true; }   // without taking the focus
            Seen++;
            return true;
        }

        // ---- once all its pictures are there a film runs on a thread of its own: a timer of the window cost more than the pictures

        readonly object _gate = new object();
        int _run;
        /// <summary>Goes on with the film just shown, from its beginning.</summary>
        /// <returns>false: not all of its pictures are drawn yet</returns>
        public bool Play(double length, Rect place, double opacity, Action done)
        {
            var pictures = _kept.Pictures;
            if (Array.IndexOf(pictures, null, 0, (int)(length * Fps)) >= 0) return false;
            int run = ++_run, x = (int)Math.Floor(place.X + 0.001), y = (int)Math.Floor(place.Y + 0.001);
            var thread = new System.Threading.Thread(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                byte[] seen = null;
                for (double t = 0; t < length; t = clock.Elapsed.TotalSeconds)
                {
                    lock (_gate)
                    {
                        if (run != _run || _bitmap == IntPtr.Zero) return;
                        var now = pictures[Math.Min((int)(t * Fps), pictures.Length - 1)] ?? seen;
                        if (now != null && !ReferenceEquals(now, seen)) Put(seen = now, x, y, opacity);
                    }
                    System.Threading.Thread.Sleep(1000 / Fps);
                }
                done();
            }) { IsBackground = true, Name = "Handle" };
            thread.Start();
            return true;
        }

        /// <summary>After this no more pictures come.</summary>
        internal bool Shown => _shown;

        public void Halt() { lock (_gate) _run++; }

        public void Hide()
        {
            if (!_shown) return;
            _shown = false;
            ShowWindow(_window, 0);
        }

        internal byte[] Draw(double dx, double dy, int w, int h, double scale, bool mirrored)
        {
            Drawn++;
            var one = new DrawingVisual();
            using (var dc = one.RenderOpen())
            {
                dc.PushTransform(mirrored ? new MatrixTransform(-scale, 0, 0, scale, dx + HandleLight.W * scale, dy) : new MatrixTransform(scale, 0, 0, scale, dx, dy));
                _light.Paint(dc);
                dc.Pop();
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(one);
            var px = new byte[w * h * 4];
            bmp.CopyPixels(px, w * 4, 0);
            return px;
        }

        bool Ready(int w, int h)
        {
            if (_window == IntPtr.Zero)
            {
                const int popup = unchecked((int)0x80000000), layered = 0x80000, through = 0x20, tool = 0x80, still = 0x8000000, top = 0x8;
                _window = CreateWindowEx(layered | through | tool | still | top, "Static", "", popup, 0, 0, 1, 1, _owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (_window == IntPtr.Zero) return false;
            }
            if (_bitmap != IntPtr.Zero && w == _w && h == _h) return true;
            FreeBitmap();
            _dc = CreateCompatibleDC(IntPtr.Zero);
            var head = new Head { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
            _bitmap = CreateDIBSection(_dc, ref head, 0, out _bits, IntPtr.Zero, 0);
            if (_bitmap == IntPtr.Zero) { DeleteDC(_dc); _dc = IntPtr.Zero; return false; }
            _before = SelectObject(_dc, _bitmap);
            (_w, _h) = (w, h);
            return true;
        }

        void FreeBitmap()
        {
            if (_bitmap == IntPtr.Zero) return;
            SelectObject(_dc, _before);
            DeleteObject(_bitmap);
            DeleteDC(_dc);
            _bitmap = _dc = IntPtr.Zero;
        }

        public void Dispose()
        {
            Halt();
            FreeBitmap();
            if (_window != IntPtr.Zero) DestroyWindow(_window);
            _window = IntPtr.Zero;
            _shown = false;
        }

        [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] struct Head { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, XPels, YPels, Used, Important; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string kind, string name, int style, int x, int y, int w, int h, IntPtr owner, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Spot to, ref Spot size, IntPtr dc, ref Spot from, int key, ref Blend blend, int flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr it);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr it);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Head head, int usage, out IntPtr bits, IntPtr section, int offset);
    }
}
