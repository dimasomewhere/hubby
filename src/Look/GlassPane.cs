using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Windows;
using System.Windows.Media;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace EdgeMixer
{
    /// <summary>
    /// The blur of the glass theme: a window of its own right under the panel. Windows blurs what is behind it (the host
    /// backdrop brush), and the picture is cut out by an outline inside the composition, pixel by pixel. An accent
    /// policy or a window region cannot do that: the blur ignores the first cut-out, the second has ragged edges.
    /// Nothing is captured from the screen. The window never takes clicks or the focus.
    /// </summary>
    sealed unsafe class GlassPane : IDisposable
    {
        /// <summary>The empty glass over a black and over a white window. A lighter one over white would swallow the switches that are off (#5A5A5A).</summary>
        internal const byte OverBlack = 0x12, OverWhite = 0x40;
        /// <summary>Colours behind the glass come out stronger than greys, as they do on a Mac.</summary>
        internal const double Saturation = 2;
        static readonly double[] Weights = { 0.2126, 0.7152, 0.0722 };

        /// <summary>What becomes of the blurred picture: a colour matrix of five rows (red, green, blue, alpha, the sum) by four columns. Saturation and
        /// tint in one step: after a saturation of its own, bright colours would be cut off at white and come out as dull as before.</summary>
        internal static float[] Matrix()
        {
            var m = new float[20];
            double all = (OverWhite - OverBlack) / 255.0;
            for (int from = 0; from < 3; from++)
                for (int to = 0; to < 3; to++) m[from * 4 + to] = (float)(all * ((1 - Saturation) * Weights[from] + (from == to ? Saturation : 0)));
            m[15] = 1;
            for (int to = 0; to < 3; to++) m[16 + to] = OverBlack / 255f;
            return m;
        }

        /// <summary>The colour of the empty glass over a wide area of this colour.</summary>
        internal static Color Over(Color c)
        {
            var m = Matrix();
            byte To(int i) => (byte)Math.Round(Math.Clamp(c.R * m[i] + c.G * m[4 + i] + c.B * m[8 + i] + 255 * m[16 + i], 0, 255));
            return Color.FromRgb(To(0), To(1), To(2));
        }

        /// <summary>The thin light line along the edge.</summary>
        internal const double RimShare = 0.2;

        static IntPtr _queue;   // the compositor needs a queue on this thread; WPF's own message loop serves it
        static readonly WndProc Proc = DefWindowProc;
        static ushort _class;

        readonly Compositor _compositor;
        readonly DesktopWindowTarget _target;
        readonly Windows.UI.Composition.ContainerVisual _glass;
        readonly SpriteVisual _behind;
        readonly ShapeVisual _edge;
        readonly CompositionSpriteShape _rim;
        readonly CompositionPathGeometry _outline;
        readonly IntPtr _d2d;
        (int X, int Y, int W, int H) _at;
        bool _shown;

        internal IntPtr Factory => _d2d;
        public IntPtr Handle { get; private set; }
        public bool Shown => _shown;

        /// <summary>Windows 11, its transparency effects on (the battery saver turns them off), no remote desktop.</summary>
        internal static bool Can => Fits(Environment.OSVersion.Version.Build, Effects.AdvancedEffectsEnabled,
            Windows.System.Power.PowerManager.EnergySaverStatus == Windows.System.Power.EnergySaverStatus.On, GetSystemMetrics(0x1000) != 0);
        internal static bool Fits(int build, bool effects, bool saver, bool remote) => build >= 22000 && effects && !saver && !remote;
        internal static readonly Windows.UI.ViewManagement.UISettings Effects = new Windows.UI.ViewManagement.UISettings();

        public GlassPane()
        {
            if (_queue == IntPtr.Zero)
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QueueOptions { Size = sizeof(QueueOptions), Thread = 2, Apartment = 0 }, out _queue));
            if (_class == 0)
            {
                var c = new WndClass { Size = Marshal.SizeOf<WndClass>(), Proc = Marshal.GetFunctionPointerForDelegate(Proc), Instance = GetModuleHandle(null), Name = ClassName };
                _class = RegisterClassEx(ref c);
                if (_class == 0) throw new System.ComponentModel.Win32Exception();
            }
            try
            {
                Handle = CreateWindowEx(Styles, ClassName, "", 0x80000000, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
                if (Handle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                int on = 1;
                Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(Handle, 17, ref on, 4));   // DWMWA_USE_HOSTBACKDROPBRUSH
                Marshal.ThrowExceptionForHR(D2D1CreateFactory(1, new Guid("06152247-6f50-465a-9245-118bfd3b6007"), IntPtr.Zero, out _d2d));
                _compositor = new Compositor();
                _target = Target(_compositor, Handle);
                _behind = _compositor.CreateSpriteVisual();
                _behind.Brush = Through(_compositor, _compositor.CreateHostBackdropBrush(), Matrix());
                _outline = _compositor.CreatePathGeometry();
                // the line lies on the outline, and the clip leaves its inner half
                _rim = _compositor.CreateSpriteShape(_outline);
                _rim.StrokeBrush = _compositor.CreateColorBrush(Windows.UI.Color.FromArgb((byte)Math.Round(255 * RimShare), 255, 255, 255));
                _edge = _compositor.CreateShapeVisual();
                _edge.Shapes.Add(_rim);
                _glass = _compositor.CreateContainerVisual();
                _glass.Children.InsertAtTop(_behind);
                _glass.Children.InsertAtTop(_edge);
                _glass.Clip = _compositor.CreateGeometricClip(_outline);
                _target.Root = _glass;
            }
            catch { Dispose(); throw; }
        }

        /// <summary>Lies at this place, in pixels, right under the other window.</summary>
        public void Place(int x, int y, int w, int h, IntPtr under)
        {
            bool still = _shown && _at == (x, y, w, h);
            if (still && GetWindow(under, 2) == Handle) return;
            if (_at.W != w || _at.H != h) _glass.Size = _behind.Size = _edge.Size = new System.Numerics.Vector2(w, h);
            _at = (x, y, w, h);
            _shown = true;
            SetWindowPos(Handle, under, x, y, w, h, 0x0010 | 0x0040 | 0x0200);   // no activation, show, leave the owner alone
        }

        public void Hide()
        {
            if (!_shown) return;
            _shown = false;
            ShowWindow(Handle, 0);
        }

        /// <summary>0: nothing is seen, 1: the whole glass.</summary>
        public double Share { set { if (_share != value) _glass.Opacity = (float)(_share = value); } }   // a change is a new picture for Windows
        double _share = 1;

        /// <summary>The outline of the panel; its points become pixels of this window.</summary>
        /// <param name="scale">pixels in one unit of the outline</param>
        public void Cut(IEnumerable<Geometry> pieces, Func<Point, Point> toPixels, double scale)
        {
            _rim.StrokeThickness = (float)(2 * scale);
            IntPtr path = Outline(_d2d, pieces, toPixels);
            try { _outline.Path = PathOf(path); }
            finally { Marshal.Release(path); }
        }

        /// <summary>The same figures for Direct2D, filled as one.</summary>
        internal static IntPtr Outline(IntPtr factory, IEnumerable<Geometry> pieces, Func<Point, Point> toPixels)
        {
            var all = new GeometryGroup { FillRule = FillRule.Nonzero };   // one line around all the pieces, none between them
            foreach (var g in pieces) all.Children.Add(g);
            IntPtr path, sink;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(factory, 10))(factory, &path));
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Slot(path, 17))(path, &sink));
            ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Slot(sink, 3))(sink, 1);   // nonzero, as LiquidShape fills them
            var points = new List<System.Numerics.Vector2>();
                foreach (var f in all.GetOutlinedPathGeometry(0.02, ToleranceType.Absolute).GetFlattenedPathGeometry(0.02, ToleranceType.Absolute).Figures)
                {
                    static System.Numerics.Vector2 V(Point p) => new System.Numerics.Vector2((float)p.X, (float)p.Y);
                    points.Clear();
                    foreach (var s in f.Segments)
                        if (s is PolyLineSegment many) foreach (var p in many.Points) points.Add(V(toPixels(p)));
                        else if (s is LineSegment one) points.Add(V(toPixels(one.Point)));
                    ((delegate* unmanaged[Stdcall]<IntPtr, System.Numerics.Vector2, int, void>)Slot(sink, 5))(sink, V(toPixels(f.StartPoint)), 0);
                    fixed (System.Numerics.Vector2* p = CollectionsMarshal.AsSpan(points))
                        ((delegate* unmanaged[Stdcall]<IntPtr, System.Numerics.Vector2*, uint, void>)Slot(sink, 6))(sink, p, (uint)points.Count);
                    ((delegate* unmanaged[Stdcall]<IntPtr, int, void>)Slot(sink, 8))(sink, 1);
                }
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, int>)Slot(sink, 9))(sink);
            Marshal.Release(sink);
            if (hr < 0) { Marshal.Release(path); Marshal.ThrowExceptionForHR(hr); }
            return path;
        }

        /// <summary>For the checks: a point is inside an outline.</summary>
        internal static bool Inside(IntPtr path, Point p)
        {
            int yes;
            Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, System.Numerics.Vector2, void*, float, int*, int>)Slot(path, 7))(path, new System.Numerics.Vector2((float)p.X, (float)p.Y), null, 0.02f, &yes));
            return yes != 0;
        }

        public void Dispose()
        {
            _shown = false;
            _target?.Dispose();
            _compositor?.Dispose();
            if (_d2d != IntPtr.Zero && Handle != IntPtr.Zero) Marshal.Release(_d2d);
            if (Handle != IntPtr.Zero) DestroyWindow(Handle);
            Handle = IntPtr.Zero;
        }

        // ---- the parts of the composition that have no projection for .NET

        static void* Slot(IntPtr com, int i) => (*(void***)com)[i];

        static IntPtr As(object winrt, string iid)
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((WinRT.IWinRTObject)winrt).NativeObject.ThisPtr, new Guid(iid), out var p));
            return p;
        }

        static readonly StrategyBasedComWrappers Wrappers = new StrategyBasedComWrappers();
        static IntPtr Native(object made, string iid)
        {
            IntPtr unknown = Wrappers.GetOrCreateComInterfaceForObject(made, CreateComInterfaceFlags.None);
            try { Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, new Guid(iid), out var p)); return p; }
            finally { Marshal.Release(unknown); }
        }

        static DesktopWindowTarget Target(Compositor compositor, IntPtr window)
        {
            IntPtr interop = As(compositor, "29e691fa-4567-4dca-b319-d0f207eb6807"), made;
            try { Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)Slot(interop, 3))(interop, window, 0, &made)); }
            finally { Marshal.Release(interop); }
            try { return DesktopWindowTarget.FromAbi(made); }
            finally { Marshal.Release(made); }
        }

        static IntPtr _paths;
        static CompositionPath PathOf(IntPtr geometry)
        {
            if (_paths == IntPtr.Zero)
            {
                const string name = "Windows.UI.Composition.CompositionPath";
                Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var s));
                try { Marshal.ThrowExceptionForHR(RoGetActivationFactory(s, new Guid("9c1e8c6a-0f33-4751-9437-eb3fb9d3ab07"), out _paths)); }
                finally { WindowsDeleteString(s); }
            }
            IntPtr source = Native(new GeometrySource(geometry), "caff7902-670c-4181-a624-da977203b845"), made;
            try { Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(_paths, 6))(_paths, source, &made)); }
            finally { Marshal.Release(source); }
            try { return CompositionPath.FromAbi(made); }
            finally { Marshal.Release(made); }
        }

        static CompositionBrush Through(Compositor compositor, CompositionBrush behind, float[] matrix)
        {
            IntPtr effect = Native(new MatrixEffect(new CompositionEffectSourceParameter("behind"), matrix), "cb51c0ce-8fe6-4636-b202-861faa07d8f3");
            IntPtr maker = As(compositor, "b403ca50-7f8c-4e83-985f-cc45060036d8"), made;
            try { Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Slot(maker, 11))(maker, effect, &made)); }
            finally { Marshal.Release(maker); Marshal.Release(effect); }
            CompositionEffectFactory factory;
            try { factory = CompositionEffectFactory.FromAbi(made); }
            finally { Marshal.Release(made); }
            var brush = factory.CreateBrush();
            brush.SetSourceParameter("behind", behind);
            return brush;
        }

        internal const string ClassName = "HubbyGlass";
        /// <summary>No surface of its own, clicks go through, never active, not in Alt+Tab, above other windows. (WS_EX_LAYERED lets the clicks through to other programs too.)</summary>
        internal const int Styles = 0x00200000 | 0x00080000 | 0x00000020 | 0x08000000 | 0x00000080 | 0x00000008;

        delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WndClass { public int Size, Style; public IntPtr Proc; public int Extra, WindowExtra; public IntPtr Instance, Icon, Cursor, Ground; public string Menu, Name; public IntPtr Small; }
        [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int Size, Thread, Apartment; }

        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options, out IntPtr controller);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr made);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr s);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name, in Guid iid, out IntPtr factory);
        [DllImport("d2d1.dll")] static extern int D2D1CreateFactory(int type, in Guid iid, IntPtr options, out IntPtr factory);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WndClass c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(int ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint which);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
    }

    /// <summary>Hands a Direct2D outline to the composition.</summary>
    [GeneratedComClass]
    sealed partial class GeometrySource : IGeometrySource, IGeometrySourceInterop
    {
        readonly IntPtr _geometry;
        public GeometrySource(IntPtr geometry) { _geometry = geometry; Marshal.AddRef(geometry); }
        ~GeometrySource() => Marshal.Release(_geometry);
        public int GetIids(out uint count, out IntPtr ids) { count = 0; ids = IntPtr.Zero; return 0; }
        public int GetRuntimeClassName(out IntPtr name) { name = IntPtr.Zero; return 0; }
        public int GetTrustLevel(out int level) { level = 0; return 0; }
        public int GetGeometry(out IntPtr geometry) { Marshal.AddRef(geometry = _geometry); return 0; }
        public int TryGetGeometryUsingFactory(IntPtr factory, out IntPtr geometry) { geometry = IntPtr.Zero; return unchecked((int)0x80004001); }
    }

    /// <summary>The colour matrix effect of Direct2D for the composition.</summary>
    [GeneratedComClass]
    sealed partial class MatrixEffect : IEffect, IEffectSource, IEffectInterop
    {
        readonly CompositionEffectSourceParameter _source;
        readonly object[] _values;
        /// <summary>Its values in the order of Direct2D: the matrix, premultiplied alpha, results kept within 0…1.</summary>
        public MatrixEffect(CompositionEffectSourceParameter source, float[] matrix) { _source = source; _values = new object[] { matrix, 1u, true }; }
        public int GetIids(out uint count, out IntPtr ids) { count = 0; ids = IntPtr.Zero; return 0; }
        public int GetRuntimeClassName(out IntPtr name) { name = IntPtr.Zero; return 0; }
        public int GetTrustLevel(out int level) { level = 0; return 0; }
        public int GetName(out IntPtr name) { name = IntPtr.Zero; return 0; }
        public int SetName(IntPtr name) => 0;
        public int GetEffectId(out Guid id) { id = new Guid("921f03d6-641c-47df-852d-b4bb6153ae11"); return 0; }
        public int GetNamedPropertyMapping(IntPtr name, out uint index, out int mapping) { index = 0; mapping = 0; return unchecked((int)0x80070057); }
        public int GetPropertyCount(out uint count) { count = (uint)_values.Length; return 0; }
        public int GetProperty(uint index, out IntPtr value)
        {
            IntPtr boxed = WinRT.MarshalInspectable<object>.FromManaged(_values[index]);
            try { return Marshal.QueryInterface(boxed, new Guid("4bd682dd-7554-40e9-9a9b-82654ede7e62"), out value); }
            finally { Marshal.Release(boxed); }
        }
        public int GetSource(uint index, out IntPtr source) =>
            Marshal.QueryInterface(((WinRT.IWinRTObject)_source).NativeObject.ThisPtr, new Guid("2d8f9ddc-4339-4eb9-9216-f9deb75658a2"), out source);
        public int GetSourceCount(out uint count) { count = 1; return 0; }
    }

    // WinRT interfaces written out with the three methods every one of them begins with
    [GeneratedComInterface, Guid("caff7902-670c-4181-a624-da977203b845")]
    partial interface IGeometrySource
    {
        [PreserveSig] int GetIids(out uint count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
    }

    [GeneratedComInterface, Guid("0657af73-53fd-47cf-84ff-c8492d2a80a3")]
    partial interface IGeometrySourceInterop
    {
        [PreserveSig] int GetGeometry(out IntPtr geometry);
        [PreserveSig] int TryGetGeometryUsingFactory(IntPtr factory, out IntPtr geometry);
    }

    [GeneratedComInterface, Guid("cb51c0ce-8fe6-4636-b202-861faa07d8f3")]
    partial interface IEffect
    {
        [PreserveSig] int GetIids(out uint count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
        [PreserveSig] int GetName(out IntPtr name);
        [PreserveSig] int SetName(IntPtr name);
    }

    [GeneratedComInterface, Guid("2d8f9ddc-4339-4eb9-9216-f9deb75658a2")]
    partial interface IEffectSource
    {
        [PreserveSig] int GetIids(out uint count, out IntPtr ids);
        [PreserveSig] int GetRuntimeClassName(out IntPtr name);
        [PreserveSig] int GetTrustLevel(out int level);
    }

    [GeneratedComInterface, Guid("2fc57384-a068-44d7-a331-30982fcf7177")]
    partial interface IEffectInterop
    {
        [PreserveSig] int GetEffectId(out Guid id);
        [PreserveSig] int GetNamedPropertyMapping(IntPtr name, out uint index, out int mapping);
        [PreserveSig] int GetPropertyCount(out uint count);
        [PreserveSig] int GetProperty(uint index, out IntPtr value);
        [PreserveSig] int GetSource(uint index, out IntPtr source);
        [PreserveSig] int GetSourceCount(out uint count);
    }
}
