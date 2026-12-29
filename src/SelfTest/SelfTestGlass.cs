using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeMixer
{
    // the glass theme: its checks, pictures of the real screen and the load
    public sealed partial class OverlayWindow
    {
        /// <summary>What the glass is laid over: a white window full of text, a dark one, a colourful one.</summary>
        static FrameworkElement GlassPage(string kind)
        {
            var text = new TextBlock
            {
                Text = string.Join(" ", Enumerable.Repeat("The quick brown fox jumps over the lazy dog. Съешь ещё этих мягких французских булок, да выпей чаю.", 90)),
                Foreground = kind == "white" ? Brushes.Black : Brushes.White, FontSize = 15, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(8),
            };
            var page = new Grid { Background = kind == "white" ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x18)) };
            if (kind == "colour")
            {
                var shades = new[] { Colors.Red, Colors.Orange, Colors.Yellow, Colors.LimeGreen, Colors.DodgerBlue, Colors.Purple, Colors.White, Colors.Black };
                for (int i = 0; i < 24; i++)
                {
                    if (i < 8) page.RowDefinitions.Add(new RowDefinition());
                    if (i < 3) page.ColumnDefinitions.Add(new ColumnDefinition());
                    var spot = new Border { Background = new SolidColorBrush(shades[(i / 3 + i % 3 * 3) % 8]) };
                    Grid.SetRow(spot, i / 3); Grid.SetColumn(spot, i % 3); page.Children.Add(spot);
                }
                Grid.SetRowSpan(text, 8); Grid.SetColumnSpan(text, 3);
            }
            page.Children.Add(text);
            return page;
        }

        void GlassChecks(Action<string, bool> check, Action<int> run)
        {
            int wasTheme = _settings.Theme; bool wasLeft = _settings.LeftEdge; var wasH = _testH;
            check("glass: the blur wants Windows 11, transparency effects, no battery saver and no remote desktop",
                GlassPane.Fits(22000, true, false, false) && !GlassPane.Fits(19045, true, false, false) && !GlassPane.Fits(26100, false, false, false) && !GlassPane.Fits(26100, true, true, false) && !GlassPane.Fits(26100, true, false, true));

            // what is to be read, over windows of any colour
            SetTheme(3);
            static Color On(Color under, Color c) => Ui.Mix(under, Color.FromRgb(c.R, c.G, c.B), c.A / 255.0);
            double least = 99; string where = "", colours = "";
            for (int r = 0; r <= 255; r += 51) for (int g = 0; g <= 255; g += 51) for (int b = 0; b <= 255; b += 51)
            {
                var ground = GlassOver(Color.FromRgb((byte)r, (byte)g, (byte)b), true);
                foreach (var plate in new[] { Colors.Transparent, Theme.Cell.Color, Theme.CellHover.Color, Theme.DeviceCell.Color, Theme.Chip.Color, Theme.ChipHover.Color, Theme.Veil.Color, Theme.SidePress.Color })
                    foreach (var ink in new[] { Theme.Text.Color, Theme.Text2.Color })
                    {
                        var under = On(ground, plate); double c = Theme.Contrast(On(under, ink), under);
                        if (c < least) (least, where) = (c, $"window {r:X2}{g:X2}{b:X2}, plate {plate}, text {ink}");
                    }
            }
            foreach (var c in new[] { Colors.Black, Colors.White, Colors.Red, Colors.Lime, Colors.Blue }) colours += $" {GlassOver(c, true)}";
            check($"glass: main and secondary text have 4.5 on every plate over any window, the least {least:0.00} ({where}); over black, white, red, green, blue:{colours}", least >= 4.5);
            check("glass: neutral over a black and a white window, a little of any colour comes through", GlassOver(Colors.Black, true) == Color.FromRgb(0x12, 0x12, 0x12) && GlassOver(Colors.White, true) == Color.FromRgb(0x40, 0x40, 0x40)
                && GlassOver(Colors.Red, true) is var red && red.R > 0x40 && red.G < 0x12);

            // the window of the blur, far aside
            _testAside = 20000; _testBlur = true; _testH = 800;
            foreach (bool left in new[] { false, true })
            {
                string side = left ? "left" : "right";
                _settings.LeftEdge = left; Placement(); Collapse(); ApplyGlass(); run(300);
                check($"glass, {side}: folded, the blur is hidden and the handle is painted", _glass != null && !_glass.Shown && !IsWindowVisible(_glass.Handle) && _shape.Opacity == 1 && Theme.Body.Color.A == (byte)Math.Round(255 * Theme.HandleGlassTint));
                Expand();
                int apart = 0, looks = 0; var kinds = new HashSet<double>();
                void Compare()
                {
                    var group = new GeometryGroup { FillRule = FillRule.Nonzero }; foreach (var g in _shape.Pieces()) group.Children.Add(g);
                    foreach (double scale in new[] { 1, 1.25, 1.5 })
                    {
                        double wide = WinW * scale; var to = ToGlass(wide, scale, left);
                        IntPtr path = GlassPane.Outline(_glass.Factory, _shape.Pieces(), to);
                        for (double x = 1.3; x < Edge - 1; x += 9.7) for (double y = 1; y < 800; y += 11.3)
                        {
                            var p = new Point(x, y); bool inside = group.FillContains(p, 0.01, ToleranceType.Absolute);   // the usual tolerance of WPF is a quarter of a unit
                            if (new[] { (-0.2, 0.0), (0.2, 0.0), (0.0, -0.2), (0.0, 0.2) }.Any(d => group.FillContains(new Point(x + d.Item1, y + d.Item2), 0.01, ToleranceType.Absolute) != inside)) continue;   // on the very edge
                            looks++; if (GlassPane.Inside(path, to(p)) != inside) apart++;
                        }
                        System.Runtime.InteropServices.Marshal.Release(path);
                    }
                    kinds.Add(Math.Round(_shape.CardW));
                }
                run(4); Compare(); run(200); Compare();
                SetHovered(_items[3]); run(6); Compare(); run(200); Compare();
                OpenPanel(Big.Mixer); run(8); Compare(); run(200); Compare();
                OpenSettings(true); run(200); Compare();
                check($"glass, {side}: the blur has the outline of the panel at 100, 125 and 150 %, moving and at rest ({looks} points, {apart} apart, {kinds.Count} widths)", apart == 0 && looks > 40000 && kinds.Count >= 5);
                IntPtr own = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                GetWindowRect(own, out RECT a); GetWindowRect(_glass.Handle, out RECT b);
                check($"glass, {side}: the blur lies right under the panel, as large as it", _glass.Shown && IsWindowVisible(_glass.Handle) && GetWindow(own, 2) == _glass.Handle && (b.Left + 20000, b.Top, b.Right + 20000, b.Bottom) == (a.Left, a.Top, a.Right, a.Bottom));
                KeepTopmost();
                check($"glass, {side}: it stays there when the panel is put on top again", GetWindow(own, 2) == _glass.Handle);
                int style = GetWindowLong(_glass.Handle, GWL_EXSTYLE);
                check($"glass, {side}: clicks go through it, it never gets the focus and is not in Alt+Tab ({style:X})", (style & GlassPane.Styles) == GlassPane.Styles && (style & 0x40000) == 0 && GetForegroundWindow() != _glass.Handle);
                check($"glass, {side}: the panel's own body is there for the clicks alone ({Theme.Body.Color})", _shape.Opacity == 1 && Theme.Body.Color.A == 1);
            }
            IntPtr gone = _glass.Handle;
            foreach (int theme in new[] { 0, 2 })
            {
                SetTheme(3); run(5); gone = _glass.Handle; SetTheme(theme); run(5);
                check($"glass: theme {theme} has no second window, its body is whole", _glass == null && !IsWindow(gone) && _shape.Opacity == 1 && Theme.Body.Color.A == 255);
            }
            void Plain(string why) => check($"glass: {why}, the plain tint of 0.77 stays", _glass == null && Math.Abs(_shape.Opacity - GlassTint) < 0.001 && Theme.Body.Color == Colors.Black);
            _testBlur = false; SetTheme(3); run(200); Plain("Windows does not blur");
            _testBlur = true; ApplyGlass(); run(5); bool back = _glass != null;
            _testBlur = false; ApplyGlass(); run(5); check("glass: transparency effects turned on and off while it runs", back); Plain("turned off while it runs");
            _testBlur = true; ApplyGlass(); run(5); Try(() => throw new InvalidOperationException("a check")); ApplyGlass(); run(5); Plain("the blur has failed");
            _glassFailed = false; _testBlur = null; _testAside = 0;
            OpenPanel(Big.None); Collapse(); _settings.LeftEdge = wasLeft; _testH = wasH; SetTheme(wasTheme); Placement(); run(300);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint which);

        /// <summary>--glass …\test: these checks alone.</summary>
        void GlassTest(string dir)
        {
            var log = new List<string>();
            _awake = true; Spring.Reduced = false; Opacity = 0.01; Ptr.Test = el => _root.TranslatePoint(new Point(-100, -100), el);
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            try { GlassChecks(Check, n => { for (int i = 0; i < n; i++) Frame(1 / 60.0); }); } catch (Exception ex) { Check("exception: " + ex, false); }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "report.txt"), log);
        }

        /// <summary>--glass …\load-blur and …\load-plain: what the theme costs with the blur and without it: this program and the window manager of Windows, processor and graphics.</summary>
        async Task GlassLoad(string dir, bool blur)
        {
            var back = Stage("colour", 0.25, false, blur);
            SetTheme(3);
            int me = Environment.ProcessId, dwm = System.Diagnostics.Process.GetProcessesByName("dwm").FirstOrDefault()?.Id ?? 0;
            var log = new List<string>();
            async Task Measure(string what, Action every = null)
            {
                await Task.Delay(1500);
                var gpu = new System.Diagnostics.PerformanceCounterCategory("GPU Engine").GetInstanceNames().Where(n => n.Contains("engtype_3D") && (n.Contains($"pid_{me}_") || n.Contains($"pid_{dwm}_")))
                    .Select(n => (Own: n.Contains($"pid_{me}_"), C: new System.Diagnostics.PerformanceCounter("GPU Engine", "Utilization Percentage", n))).ToList();
                using var cpu = new System.Diagnostics.PerformanceCounter("Process", "% Processor Time", "dwm");
                gpu.ForEach(g => g.C.NextValue()); cpu.NextValue();
                using var self = System.Diagnostics.Process.GetCurrentProcess(); var from = self.TotalProcessorTime; var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 12; i++) { every?.Invoke(); await Task.Delay(500); }
                self.Refresh(); double own = (self.TotalProcessorTime - from).TotalSeconds / clock.Elapsed.TotalSeconds * 100;
                double Gpu(bool mine) => gpu.Where(g => g.Own == mine).Sum(g => { try { return g.C.NextValue(); } catch (InvalidOperationException) { return 0; } });
                log.Add($"{(blur ? "blur " : "plain")} {what}: Hubby {own:0.0} % of a core, dwm {cpu.NextValue():0.0} % of a core, 3D: Hubby {Gpu(true):0.0} %, dwm {Gpu(false):0.0} %, memory {self.PrivateMemorySize64 >> 20} MB");
            }
            await Measure("folded");
            Expand(); OpenPanel(Big.Mixer);
            await Measure("open, still");
            bool on = false;
            await Measure("moving", () => { on = !on; OpenPanel(on ? Big.Settings : Big.None); });
            back.Close();
            System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "report.txt"), log);
        }

        /// <summary>--glass: the real window over a backdrop of its own, captured from the screen, because the blur is made by
        /// Windows and is missing in the snapshots. Both stand away from the edge of the screen; only they are captured.
        /// The folders white, dark and colour take one backdrop each: white and dark can run at the same time, side by side; colour stands where white does.</summary>
        internal async void RunGlassShots(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            _audio.TestOutputs = SampleOutputs();
            _audio.LoadSample(SampleApps);
            string name = System.IO.Path.GetFileName(dir);
            try
            {
                if (name == "test") GlassTest(dir);
                else if (name.StartsWith("load-")) await GlassLoad(dir, name == "load-blur");
                else await GlassShots(dir, name);
            }
            catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "error.txt"), ex.ToString()); }
            Application.Current.Shutdown();
        }

        /// <summary>Puts the panel over a page of its own.</summary>
        /// <param name="at">how far from the left of the screen, a share of its width</param>
        Window Stage(string kind, double at, bool left, bool blur)
        {
            _testBlur = blur && GlassPane.Can;
            var main = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
            int wide = (int)Math.Ceiling(WinW * _zoom * VisualTreeHelper.GetDpi(this).DpiScaleX);
            _testMonitors = new() { ("test", new System.Drawing.Rectangle(main.X + (int)(main.Width * at), main.Y, wide, main.Height), true) };
            _settings.LeftEdge = left; Placement();
            var back = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
                Left = Left, Top = Top, Width = Width, Height = Height, Content = GlassPage(kind),
            };
            back.Show();
            KeepTopmost();
            return back;
        }

        async Task GlassShots(string dir, string only)
        {
            int nr = 0;
            foreach (var (kind, tongue, left) in new[] { ("white", "ru", false), ("dark", "ja", false), ("colour", "ar", true) })
            {
                double at = nr++ % 2 / 2.0;
                if (only is "white" or "dark" or "colour" && only != kind) continue;
                SetLanguage(tongue);
                var back = Stage(kind, at, left, true);
                async Task Grab(string name, int wait)
                {
                    await Task.Delay(wait);
                    GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle, out RECT r);
                    using var bmp = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top);
                    using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, bmp.Size);
                    bmp.Save(System.IO.Path.Combine(dir, $"{kind}-{name}.png"));
                }
                SetTheme(3);
                await Grab("1-handle", 700);
                Expand();
                await Grab("2-opening", 90);
                await Task.Delay(900);
                SetHovered(_items[3]);   // the first app: after master, system sounds and the microphone
                await Grab("3-card-growing", 90);
                await Grab("4-card", 900);
                _menuOpen = true;
                await Grab("5-menu", 900);
                IntPtr own = new System.Windows.Interop.WindowInteropHelper(this).Handle, page = new System.Windows.Interop.WindowInteropHelper(back).Handle;
                IntPtr At(double x, double y) { var p = ToGlass(ActualWidth * VisualTreeHelper.GetDpi(this).DpiScaleX, _zoom * VisualTreeHelper.GetDpi(this).DpiScaleX, left)(new Point(x, y)); GetWindowRect(own, out RECT r); return WindowFromPoint(new POINT { X = r.Left + (int)p.X, Y = r.Top + (int)p.Y }); }
                double cardLeft = Edge - _colW.Value - _cardW.Value;
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, kind + "-clicks.txt"), $"on the empty body: {(At(cardLeft + 10, (_cardTop.Value + _cardBottom.Value) / 2) == own ? "ok, the panel" : "FAIL")}; beside the card: {(At(cardLeft - 10, (_cardTop.Value + _cardBottom.Value) / 2) == page ? "ok, the window behind" : "FAIL")}");
                _menuOpen = false;
                OpenPanel(Big.Mixer);
                await Grab("6-mixer-growing", 100);
                await Grab("7-mixer", 1000);
                await BringAi(AiPair());
                OpenSettings(true);
                await Grab("8-settings", 1000);
                foreach (var (section, nm) in new[] { (_updatePage, "updates"), (_aiPage, "limits"), (_buttonsPage, "panel"), (_aboutPage, "about") }) { OpenSection(section, false); await Grab("8-" + nm, 400); }
                OpenPanel(Big.None);
                var client = new VpnClient { Id = "incy", Name = "INCY", Adapters = Array.Empty<string>() };
                _vpn.Tell(new List<VpnClient> { client }, client, DateTime.Now); _vpn.TellServers(SampleServers(40), "0", false);
                await Task.Delay(500); SetExtra(Extra.Vpn); OpenServers(true);
                await Grab("vpn", 1000);
                OpenServers(false); SetExtra(Extra.Ai);
                await Grab("limits", 1000);
                ShowPlayer(new Track { Source = "a", Title = "Song", Artist = "Artist", Playing = true }, _audio.AllApps.First(a => a.PinKey == "chrome.exe")); SyncItems();
                await Task.Delay(500); SetHovered(_items.First(i => PlaysIn(i.App)));
                await Grab("player", 1000);
                SetHovered(null);
                Collapse();
                await Grab("9-closing", 90);
                await Task.Delay(700);
                back.Close();
            }
        }
    }
}
