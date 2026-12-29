using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace EdgeMixer
{
    /// <summary>Pictures and short films for publishing, on made-up apps, people, devices and music.</summary>
    public sealed partial class OverlayWindow
    {
        /// <summary>Everything that has a name in the pictures. Nothing of it comes from this computer but the icons of programs.</summary>
        void ShowSamples(string tongue)
        {
            string T(string ru, string en) => tongue == "ru" ? ru : en;
            string Sys(string exe) => Environment.ExpandEnvironmentVariables(@"%WINDIR%\System32\" + exe);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string discord = Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Discord");
            discord = System.IO.Directory.Exists(discord) ? System.IO.Directory.GetFiles(discord, "Discord.exe", System.IO.SearchOption.AllDirectories).FirstOrDefault() : null;
            SetLanguage(tongue);
            UseUpdates(TestUpdates(new FakeGitHub { Empty = true }, NewTestFolder(), typeof(Program).Assembly.GetName().Version));
            _ = _update.Check();   // "Последняя версия"
            _audio.TestOutputs = new List<AudioService.OutputDevice>
            {
                new AudioService.OutputDevice { Id = "1", Name = T("Динамики", "Speakers"), IsDefault = true },
                new AudioService.OutputDevice { Id = "2", Name = T("Наушники", "Headphones") },
                new AudioService.OutputDevice { Id = "3", Name = T("Монитор", "Monitor") },
            };
            _audio.TestRoutes = new Dictionary<string, string>();
            _audio.LoadSample(
                ("Google Chrome", programs + @"\Google\Chrome\Application\chrome.exe", 0.8, false),
                ("Spotify", Environment.ExpandEnvironmentVariables(@"%APPDATA%\Spotify\Spotify.exe"), 0.45, false),
                ("Discord", discord ?? @"C:\x\Discord.exe", 0.7, false),
                ("Firefox", programs + @"\Mozilla Firefox\firefox.exe", 0.6, false));
            typeof(AudioService).GetProperty(nameof(AudioService.DeviceName)).SetValue(_audio, T("Динамики", "Speakers"));
            _settings.Hidden.Clear();
            foreach (var (name, path) in new[]
            {
                (T("Проводник", "File Explorer"), Environment.ExpandEnvironmentVariables(@"%WINDIR%\explorer.exe")),
                (T("Блокнот", "Notepad"), Sys("notepad.exe")),
                ("Paint", Sys("mspaint.exe")),
                (T("Диспетчер задач", "Task Manager"), Sys("Taskmgr.exe")),
                ("Windows Media Player", programs + @"\Windows Media Player\wmplayer.exe"),
                (T("Ножницы", "Snipping Tool"), Sys("SnippingTool.exe")),
                (T("Командная строка", "Command Prompt"), Sys("cmd.exe")),
                (T("Таблица символов", "Character Map"), Sys("charmap.exe")),
            }) _settings.Hidden.Add(new HiddenApp { Key = System.IO.Path.GetFileName(path).ToLowerInvariant(), Name = name, Path = path });
            _testBatteries = new List<BatteryDevice>
            {
                new BatteryDevice { Name = T("Этот компьютер", "This computer"), Kind = DeviceKind.Laptop, Percent = 76, Charging = true },
                new BatteryDevice { Name = T("Наушники", "Headphones"), Kind = DeviceKind.Headphones, Percent = 90 },
                new BatteryDevice { Name = T("Мышь", "Mouse"), Kind = DeviceKind.Mouse, Percent = 55 },
                new BatteryDevice { Name = T("Клавиатура", "Keyboard"), Kind = DeviceKind.Keyboard, Percent = 18 },
                new BatteryDevice { Name = T("Геймпад", "Gamepad"), Kind = DeviceKind.Gamepad, Percent = 41 },
            };
        }

        AudioApp ShowApp(string name) => _audio.AllApps.First(a => a.Name == name);

        static List<VoicePerson> ShowPeople(string tongue) => new List<VoicePerson>
        {
            new VoicePerson("a", tongue == "ru" ? "Комета" : "Comet", 100, false),
            new VoicePerson("b", tongue == "ru" ? "Кактус" : "Cactus", 60, true),
            new VoicePerson("c", tongue == "ru" ? "Сова" : "Owl", 140, false),
        };

        static Track ShowTrack(string tongue)
        {
            var d = new DrawingVisual();
            using (var dc = d.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1B, 0x2A, 0x6B), Color.FromRgb(0xE8, 0x7A, 0x5D), 60), null, new Rect(0, 0, 256, 256));
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0xD9, 0xA0)), null, new Point(168, 104), 44, 44);
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x14, 0x1C, 0x3E)), null, Geometry.Parse("M0,190 C60,130 110,210 170,170 C210,145 235,170 256,160 L256,256 L0,256 Z"));
            }
            var cover = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
            cover.Render(d); cover.Freeze();
            return new Track
            {
                Source = "a", Title = tongue == "ru" ? "Северный ветер" : "North Wind", Artist = tongue == "ru" ? "Тихие огни" : "Quiet Lights", Cover = cover,
                CanSeek = true, Duration = TimeSpan.FromSeconds(225), Position = TimeSpan.FromSeconds(72), At = DateTime.UtcNow,
            };
        }

        /// <summary>Where the panel is, with the same margin above, below and on the inner side. It stands at the edge of the screen, so there is none on that side.</summary>
        Rect ShowBounds(double margin = 32)
        {
            int w = (int)WinW, h = (int)WinH;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
                dc.DrawRectangle(new VisualBrush(_root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, Viewbox = new Rect(0, 0, w, h), ViewboxUnits = BrushMappingMode.Absolute }, null, new Rect(0, 0, w, h));
            var map = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            map.Render(visual);
            var px = new byte[w * h * 4]; map.CopyPixels(px, w * 4, 0);
            int left = w, top = h, right = 0, bottom = 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[(y * w + x) * 4 + 3] > 60) { left = Math.Min(left, x); right = Math.Max(right, x + 1); top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1); }
            var r = new Rect(new Point(Math.Max(0, left - margin), Math.Max(0, top - margin)), new Point(right, Math.Min(h, bottom + margin)));
            return r;
        }

        /// <summary>A part of the window at twice the size on the plain background, with a pointer drawn at a place or without one.</summary>
        RenderTargetBitmap ShowPicture(Rect part, Point? pointer = null)
        {
            const double scale = 2;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var all = new Rect(0, 0, part.Width, part.Height);
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1E, 0x33, 0x36), Color.FromRgb(0x6A, 0x70, 0x74), 30), null, all);
                dc.DrawRectangle(new VisualBrush(_root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, Viewbox = part, ViewboxUnits = BrushMappingMode.Absolute }, null, all);
                if (pointer is Point p)
                {
                    dc.PushTransform(new TranslateTransform(p.X - part.X, p.Y - part.Y));
                    dc.DrawGeometry(Brushes.White, new Pen(Brushes.Black, 1.2) { LineJoin = PenLineJoin.Round }, Geometry.Parse("M0,0 L0,17 L4,13.4 L6.8,19.6 L9.6,18.4 L6.9,12.4 L12.2,12.2 Z"));
                }
            }
            var picture = new RenderTargetBitmap((int)(part.Width * scale), (int)(part.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(visual);
            return picture;
        }

        /// <summary>--snapshot …\\show-ru or show-en: the windows for publishing, cropped evenly, in the dark and the glass theme.</summary>
        async Task ShowStills(string dir)
        {
            string tongue = dir[^2..];
            Ptr.Test = _ => new Point(-1, -1);
            ShowSamples(tongue);
            Expand(); await Task.Delay(700);
            async Task Still(string name, int wait)
            {
                await Task.Delay(wait);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(ShowPicture(ShowBounds())));
                using var fs = System.IO.File.Create(System.IO.Path.Combine(dir, name + ".png")); enc.Save(fs);
            }
            var chrome = ShowApp("Google Chrome"); var song = ShowApp("Spotify");
            foreach (int look in new[] { 0, 3 })
            {
                string at = look == 0 ? "-dark" : "-glass";
                SetTheme(look); await Task.Delay(300);
                OpenPanel(Big.Settings); await Still("settings" + at, 1000);
                var rows = ShowRows(_rootPage).Where(r => r.IsVisible).ToList();
                PointAt(rows[1], true); await Still("settings-hover" + at, 400);
                rows[1].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                if (look == 0) await Still("settings-press" + at, 400);   // on glass a pressed row looks like one under the pointer
                Ptr.Held = null; rows[1].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent }); PointAt(rows[1], false);
                ResetHidden(); PushPage(_buttonsPage, "Отображение кнопок", "Buttons shown"); await Still("buttons" + at, 900); PopPage(); await Task.Delay(400);
                OpenPanel(Big.Mixer); await Still("mixer" + at, 1200);
                OpenPanel(Big.Devices); await Still("devices" + at, 1500);
                OpenPanel(Big.None); await Task.Delay(500);
                SetHovered(ItemOf(chrome)); _menuOpen = true; Wake(); await Still("app-menu" + at, 1000); _menuOpen = false; await Task.Delay(500);
                await Still("volume" + at, 500);
                _hcSlider.Show(chrome.Volume); await Still("volume-pill" + at, 350);
                _settings.DiscordVoices = true; _testPeople = ShowPeople(tongue);
                SetHovered(ItemOf(ShowApp("Discord"))); await Still("discord" + at, 1300);
                _testPeople = null; _settings.DiscordVoices = false; SetHovered(null); await Task.Delay(700);
                ShowPlayer(ShowTrack(tongue), song); await Task.Delay(500); SyncItems();
                SetHovered(ItemOf(song)); await Still("player" + at, 1400);
                _playerCard.Seek.Show(_playerCard.Seek.Value); await Still("player-seek" + at, 350);
                ShowPlayer(null, null); SetHovered(null); await Task.Delay(500); SyncItems();
            }
        }

        static IEnumerable<ABorder> ShowRows(DependencyObject d) => LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()
            .SelectMany(c => (c is ABorder b && Access.Of(b)?.Press != null ? new[] { b } : Array.Empty<ABorder>()).Concat(ShowRows(c)));

        /// <summary>--snapshot …\\film-row-ru and the like: one short film that ends as it began, film.mkv without loss at 60 frames a second.
        /// Every frame steps the springs by one sixtieth; the WPF animations and the timers run slower than life by as much as a frame takes to draw.</summary>
        async Task ShowFilm(string dir)
        {
            const double fps = 60, slow = 9;
            string tongue = dir[^2..], what = System.IO.Path.GetFileName(dir)[5..^3];
            foreach (var kind in new[] { typeof(DoubleAnimation), typeof(DoubleAnimationUsingKeyFrames), typeof(ColorAnimation), typeof(ColorAnimationUsingKeyFrames) })
                Timeline.SpeedRatioProperty.OverrideMetadata(kind, new FrameworkPropertyMetadata(1 / slow));
            foreach (var slider in new[] { _hcSlider, _playerCard.Seek })
                foreach (string timer in new[] { "_idle", "_settle" })
                    ((System.Windows.Threading.DispatcherTimer)typeof(MiniSlider).GetField(timer, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(slider)).Interval *= slow;
            Spring.Reduced = false;
            ShowSamples(tongue); SetTheme(0);

            var at = new Point(-50, -50);
            var over = new List<UIElement>();
            Ptr.Test = el => _root.TranslatePoint(at, el);
            UIElement Hit() => Ptr.Held ?? _root.InputHitTest(at) as UIElement;
            void Enter()   // who is under the pointer now, and who no longer is
            {
                var now = new List<UIElement>();
                for (DependencyObject d = Hit(); d != null; d = VisualTreeHelper.GetParent(d)) if (d is UIElement u) now.Add(u);
                foreach (var u in over.Except(now)) PointAt(u, false);
                foreach (var u in now.Except(over)) PointAt(u, true);
                over = now;
            }
            void Button(RoutedEvent ev) => Hit()?.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = ev });
            void Wheel(int delta) => Hit()?.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent });
            Point On(FrameworkElement el, double x = 0.5, double y = 0.5) => el.TranslatePoint(new Point(el.ActualWidth * x, el.ActualHeight * y), _root);

            var moves = new List<(double From, double To, Func<Point> Where)>();
            var acts = new List<(double At, Action Do)>();
            void Press(double t) { acts.Add((t, () => Button(Mouse.MouseDownEvent))); acts.Add((t + 0.14, () => Button(Mouse.MouseUpEvent))); }
            double seconds;

            Expand(); await Task.Delay(1500);
            if (what is "row" or "switch" or "hidden")
            {
                OpenPanel(Big.Settings); await Task.Delay(1500);
                if (what != "row") { ResetHidden(); PushPage(_buttonsPage, "Отображение кнопок", "Buttons shown", false); await Task.Delay(1500); }
            }
            else if (what == "volume") { SetHovered(ItemOf(ShowApp("Google Chrome"))); await Task.Delay(2500); }
            else { var song = ShowApp("Spotify"); ShowPlayer(ShowTrack(tongue), song); await Task.Delay(500); SyncItems(); SetHovered(ItemOf(song)); await Task.Delay(3500); }
            for (int i = 0; i < 400; i++) Frame(1 / fps);
            _root.UpdateLayout();
            _playerCard.Backdrop.TestOff = true;   // the gradient never repeats: it stands still, so that the film can go round
            var part = ShowBounds();
            var away = new Point(part.X - 30, part.Y + part.Height * 0.75);
            at = away;

            if (what == "row")
            {
                var rows = ShowRows(_rootPage).Where(r => r.IsVisible).ToList();
                var target = rows[1];
                moves.Add((0.3, 0.9, () => On(rows[4]))); moves.Add((1.1, 1.7, () => On(target)));
                Press(2.1);
                moves.Add((3.0, 3.6, () => On(_navBack))); Press(3.8);
                moves.Add((4.5, 5.2, () => away));
                seconds = 5.6;
            }
            else if (what == "switch")
            {
                var toggles = ShowParts<Toggle>(_buttonsPage).Where(t => t.IsVisible).ToList();
                moves.Add((0.2, 0.9, () => On(toggles[2], 0.5, 0.8))); Press(1.2); Press(2.6);
                moves.Add((3.3, 4.0, () => away));
                seconds = 4.4;
            }
            else if (what == "hidden")
            {
                moves.Add((0.2, 0.8, () => On(_hiddenCell, 0.45, 0.4)));
                foreach (double t in new[] { 1.1, 1.3, 1.5 }) acts.Add((t, () => Wheel(-120)));
                foreach (double t in new[] { 2.8, 3.0, 3.2 }) acts.Add((t, () => Wheel(120)));
                moves.Add((4.0, 4.6, () => away));
                seconds = 5.0;
            }
            else
            {
                var slider = what == "volume" ? _hcSlider : _playerCard.Seek;
                double start = what == "volume" ? 0.8 : 72.0 / 225, end = what == "volume" ? 0.3 : 0.75;
                moves.Add((0.2, 0.9, () => On(slider, start, 0.9))); acts.Add((1.1, () => Button(Mouse.MouseDownEvent)));
                moves.Add((1.3, 2.3, () => On(slider, end, 0.9))); moves.Add((2.8, 3.8, () => On(slider, start, 0.9)));
                acts.Add((4.0, () => Button(Mouse.MouseUpEvent))); moves.Add((4.1, 4.8, () => away));
                seconds = 5.4;
            }

            int w = (int)(part.Width * 2) / 2 * 2, h = (int)(part.Height * 2) / 2 * 2;
            part = new Rect(part.X, part.Y, w / 2.0, h / 2.0);
            var ff = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg",
                $"-v error -y -f rawvideo -pix_fmt bgra -s {w}x{h} -r {fps:0} -i - -c:v libx264rgb -crf 0 -preset ultrafast \"{System.IO.Path.Combine(dir, "film.mkv")}\"") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true });
            var queue = new System.Collections.Concurrent.BlockingCollection<byte[]>(40);
            var writer = Task.Run(() => { foreach (var px in queue.GetConsumingEnumerable()) ff.StandardInput.BaseStream.Write(px, 0, px.Length); ff.StandardInput.Close(); ff.WaitForExit(); });

            // the frames are stepped here, not by the loop of the panel
            CompositionTarget.Rendering -= OnFrame; _awake = true;
            int total = (int)(seconds * fps), frame = 0, late = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var done = new TaskCompletionSource();
            var from = at; int moving = -1;
            void Draw(object s, EventArgs e)
            {
                if (frame >= total || clock.Elapsed.TotalSeconds < frame * slow / fps) return;
                if (clock.Elapsed.TotalSeconds > (frame + 1) * slow / fps) late++;
                double t = frame / fps;
                int now = moves.FindLastIndex(m => m.From <= t);
                if (now != moving) { moving = now; from = at; }
                if (now >= 0)
                {
                    double x = Math.Clamp((t - moves[now].From) / (moves[now].To - moves[now].From), 0, 1), k = x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(2 - 2 * x, 3) / 2;
                    var to = moves[now].Where();
                    if (x < 1 || at != to) { at = from + (to - from) * k; Hit()?.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseMoveEvent }); }
                }
                Enter();
                foreach (var a in acts.Where(a => a.At <= t).ToList()) { acts.Remove(a); a.Do(); }
                Frame(1 / fps);
                _root.UpdateLayout();
                var px = new byte[w * h * 4];
                ShowPicture(part, at).CopyPixels(px, w * 4, 0);
                queue.Add(px);
                if (++frame == total) done.SetResult();
            }
            CompositionTarget.Rendering += Draw;
            await done.Task;
            CompositionTarget.Rendering -= Draw;
            queue.CompleteAdding(); await writer;
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "film.txt"), $"frames {frame}, late {late}, {w}x{h}, ffmpeg {ff.ExitCode}");
        }

        static IEnumerable<T> ShowParts<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is T t) yield return t;
                foreach (var x in ShowParts<T>(c)) yield return x;
            }
        }
    }
}
