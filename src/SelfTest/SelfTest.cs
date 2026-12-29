using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeMixer
{
    /// <summary>Snapshots and the gesture test. Both run on sample apps: no real volume and no saved setting is touched.</summary>
    public sealed partial class OverlayWindow
    {
        double? _testH;

        static readonly (string name, string path, double volume, bool mute)[] SampleApps =
        {
            ("Google Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", 0.8, false),
            ("Spotify", Environment.ExpandEnvironmentVariables(@"%APPDATA%\Spotify\Spotify.exe"), 0.45, false),
            ("Командная строка", Environment.ExpandEnvironmentVariables(@"%WINDIR%\System32\cmd.exe"), 0.65, false),
        };

        static List<BatteryDevice> SampleDevices() => new List<BatteryDevice>
        {
            new BatteryDevice { Name = "Этот компьютер", Kind = DeviceKind.Laptop, Percent = 76, Charging = true },
            new BatteryDevice { Name = "AirPods Pro (левый)", Kind = DeviceKind.AirPodLeft, Percent = 100 },
            new BatteryDevice { Name = "AirPods Pro (правый)", Kind = DeviceKind.AirPodRight, Percent = 90 },
            new BatteryDevice { Name = "AirPods Pro (футляр)", Kind = DeviceKind.AirPodsCase, Percent = 15 },
            new BatteryDevice { Name = "MX Master 3S", Kind = DeviceKind.Mouse, Percent = 55 },
            new BatteryDevice { Name = "MX Keys", Kind = DeviceKind.Keyboard, Percent = 18, Charging = true },
            new BatteryDevice { Name = "Xbox Wireless Controller", Kind = DeviceKind.Gamepad, Percent = 41 },
            new BatteryDevice { Name = "Magic Trackpad", Kind = DeviceKind.Trackpad, Percent = 80 },
            new BatteryDevice { Name = "Pixel 9", Kind = DeviceKind.Phone, Percent = 33 },
        };

        static readonly SoundDevice LongDevice = new SoundDevice("long", "Динамики (Очень длинное название звуковой карты для проверки)", SoundKind.Speakers);

        AudioApp Sample(int i) => _audio.AllApps.Where(a => !a.IsSystem).ElementAt(i);
        RingItem ItemOf(AudioApp a) => _items.FirstOrDefault(i => i.App == a && !i.Removing);

        // ------------------------------------------------------------------ snapshots

        /// <summary>"Соло" on apps of its own: outputs that come and go, sound that is closed meanwhile, "Слышно при Соло".</summary>
        static void SoloSoundChecks(Action<string, bool> check)
        {
            AudioApp App(string exe, params string[] outputs) =>
                new AudioApp { Key = "exe:" + exe, PinKey = exe, Name = exe, Sample = true, TestMutes = outputs.ToDictionary(o => o, _ => false) };
            var owed = new List<string>();
            var heard = new HashSet<string>();
            Solo New() { owed.Clear(); heard.Clear(); return new Solo(owed, a => heard.Contains(a.PinKey)); }

            // the output changes while it is on, and it ends on the other one
            var s = New();
            var game = App("game.exe", "phones"); var web = App("web.exe", "phones");
            s.Toggle(game, new[] { game, web });
            bool silent = web.TestMutes["phones"];
            var game2 = App("game.exe", "speakers"); var web2 = App("web.exe", "speakers");   // the list is built anew
            s.Step(new[] { game2, web2 });
            s.End(new[] { game2, web2 });
            check("solo: after a change of the output it ends there", silent && !web2.TestMutes["speakers"]);
            check("solo: the output that is gone is remembered", owed.SequenceEqual(new[] { "web.exe|phones" }));
            var web3 = App("web.exe", "speakers", "phones"); web3.TestMutes["phones"] = web3.TestMutes["speakers"] = true;   // Windows kept the mute there, the user muted it here
            s.Step(new[] { web3 });
            check("solo: the sound is back when that output is back, the mute of the user on another one stays", !web3.TestMutes["phones"] && web3.TestMutes["speakers"] && owed.Count == 0);

            // the app closes its sound before the end and is started again later
            s = New(); game = App("game.exe", "phones"); web = App("web.exe", "phones");
            s.Toggle(game, new[] { game, web });
            web.TestMutes.Clear();
            s.Step(new[] { game, web }); s.End(new[] { game, web });
            bool kept = owed.Contains("web.exe|phones");
            web2 = App("web.exe", "phones"); web2.TestMutes["phones"] = true;
            new Solo(owed).Step(new[] { web2 });
            check("solo: an app without sound at the end gets it back later", kept && !web2.TestMutes["phones"] && owed.Count == 0);

            // an app that opens its sound only while it is on
            s = New(); game = App("game.exe", "phones"); web = App("web.exe");
            s.Toggle(game, new[] { game, web });
            bool waits = web.Mute && owed.Count == 0;
            web.TestMutes["phones"] = true; web.PendingMute = null;   // the waiting mute was handed to Windows
            s.Step(new[] { game, web });
            bool noted = owed.SequenceEqual(new[] { "web.exe|phones" });
            s.End(new[] { game, web });
            check("solo: an app that starts to play meanwhile is muted and gets its sound back", waits && noted && !web.TestMutes["phones"] && owed.Count == 0);
            s = New(); web = App("web.exe");
            s.Toggle(game, new[] { game, web }); s.End(new[] { game, web });
            check("solo: nothing is left of it on an app that never played", !web.Mute && web.PendingMute == null && owed.Count == 0);

            // "Слышно при Соло"
            s = New(); game = App("game.exe", "phones"); web = App("web.exe", "phones"); var talk = App("discord.exe", "phones");
            heard.Add("discord.exe");
            var all = new[] { game, web, talk };
            s.Toggle(game, all);
            check("heard in solo: Discord is, the browser is not", !talk.Mute && web.Mute);
            heard.Add("web.exe"); s.Step(all); bool backAtOnce = !web.Mute && owed.Count == 0;
            heard.Remove("web.exe"); s.Step(all);
            check("heard in solo: the switch works at once, both ways", backAtOnce && web.Mute);
            s.End(all);
            talk.Mute = true; s.Toggle(game, all); s.Step(all); bool own = talk.Mute; s.End(all);
            check("heard in solo: what the user muted stays muted", own && talk.Mute && !web.Mute);

            // files of older versions have no output
            s = New(); owed.Add("web.exe"); web = App("web.exe"); s.Step(new[] { web }); bool stays = owed.Count == 1;
            web = App("web.exe", "phones"); web.Mute = true; s.Step(new[] { web });
            check("solo: an entry of an older version still counts", stays && !web.Mute && owed.Count == 0);

            check("heard in solo: Discord from the start, also in files of older versions, and the choice is kept",
                AppSettings.Parse("{}", out _).SoloHeard.Contains("discord.exe") && AppSettings.Parse("{\"SoloHeard\":[]}", out _).SoloHeard.Count == 0
                && AppSettings.Parse("{\"SoloHeard\":null}", out _).SoloHeard.Count == 3);
        }

        /// <summary>Renders the main states to PNG files.</summary>
        internal async void RunSnapshots(string dir)
        {
            try { await Snapshots(dir); }
            catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "error.txt"), ex.ToString()); }
            Application.Current.Shutdown();
        }

        /// <summary>Plays the promo script with the real animations, slowed down, and records the panel with
        /// alpha at 60 fps to a lossless file (--promo-video). Needs ffmpeg on the path.</summary>
        internal async void RunPromoVideo(string file)
        {
            const double fps = 60, scale = 2, end = 22.6, slow = 5;   // one capture takes about 70 ms
            try
            {
                // everything that keeps time runs slower: the springs, the WPF animations and the timers
                _slow = slow;
                foreach (var kind in new[] { typeof(System.Windows.Media.Animation.DoubleAnimation), typeof(System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames), typeof(System.Windows.Media.Animation.ColorAnimationUsingKeyFrames) })
                    System.Windows.Media.Animation.Timeline.SpeedRatioProperty.OverrideMetadata(kind, new FrameworkPropertyMetadata(1 / slow));
                _osdTimer.Interval *= slow;
                var idle = (System.Windows.Threading.DispatcherTimer)_hcSlider.GetType().GetField("_idle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(_hcSlider);
                idle.Interval *= slow;

                _testH = 900;
                Placement();
                SetLanguage("ru");
                SetTheme(0);
                _audio.TestOutputs = new List<AudioService.OutputDevice>
                {
                    new AudioService.OutputDevice { Id = "1", Name = "Динамики", IsDefault = true },
                    new AudioService.OutputDevice { Id = "2", Name = "Наушники" },
                    new AudioService.OutputDevice { Id = "3", Name = "Монитор" },
                };
                _audio.TestRoutes = new Dictionary<string, string>();
                _audio.LoadSample(SampleApps);
                await Task.Delay(3000);

                int w = (int)(WinW * scale), h = (int)(WinH * scale);
                var rtb = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                var queue = new System.Collections.Concurrent.BlockingCollection<(byte[] Pixels, int Count)>(40);
                var ff = new System.Diagnostics.Process
                {
                    StartInfo = new System.Diagnostics.ProcessStartInfo("ffmpeg",
                        $"-v error -y -f rawvideo -pix_fmt bgra -s {w}x{h} -r {fps:0} -i - -vf unpremultiply=inplace=1 -c:v qtrle -pix_fmt argb \"{file}\"")
                    { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true },
                };
                ff.Start();
                var writer = Task.Run(() =>
                {
                    var pipe = ff.StandardInput.BaseStream;
                    foreach (var (px, n) in queue.GetConsumingEnumerable())
                        for (int i = 0; i < n; i++) pipe.Write(px, 0, px.Length);
                    pipe.Close();
                    ff.WaitForExit();
                });

                var clock = System.Diagnostics.Stopwatch.StartNew();
                int written = 0, late = 0;
                bool drag = false;
                // a late capture repeats a frame, so the film keeps its time
                void Capture(object s, EventArgs e)
                {
                    if (drag)
                    {
                        double p = Math.Clamp((clock.Elapsed.TotalSeconds / slow - 3.55) / 0.85, 0, 1);
                        double v = 0.8 - 0.5 * (p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(2 - 2 * p, 3) / 2);
                        Sample(0).Volume = (float)v;
                        _hcSlider.Show(v);
                    }
                    int due = (int)(clock.Elapsed.TotalSeconds / slow * fps);
                    if (due < written) return;
                    var host = new DrawingVisual();
                    using (var dc = host.RenderOpen())
                    {
                        var all = new Rect(0, 0, WinW, WinH);
                        dc.DrawRectangle(new VisualBrush(_root)
                        {
                            Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
                            Viewbox = all, ViewboxUnits = BrushMappingMode.Absolute,
                        }, null, all);
                    }
                    rtb.Clear();
                    rtb.Render(host);
                    var px = new byte[w * h * 4];
                    rtb.CopyPixels(px, w * 4, 0);
                    int n = due - written + 1;
                    if (n > 1) late += n - 1;
                    written += n;
                    queue.Add((px, n));
                }
                CompositionTarget.Rendering += Capture;

                async Task At(double t) { while (clock.Elapsed.TotalSeconds < t * slow) await Task.Delay(4); }
                AudioApp chrome = Sample(0), music = Sample(1);
                chrome.Volume = 0.8f;

                await At(1.0); Expand();
                CompositionTarget.Rendering -= Capture; CompositionTarget.Rendering += Capture;   // after the frame step, which Expand subscribed
                await At(2.95); SetHovered(ItemOf(chrome));
                // the knob is dragged from 80 to 30: the same ease as the pointer in edge.html (power2.inOut)
                await At(3.45); drag = true;
                await At(4.5); drag = false;
                await At(5.24); chrome.Mute = true; Wake();
                await At(6.3); SetHovered(null);
                await At(7.5); SetHovered(ItemOf(music));      // the output is shown at half the pace of the rest
                await At(8.7); _menuOpen = true; PaintMore(true); Wake();
                await At(10.1); ToggleRoutes();          // the row "Вывод"
                await At(11.1); PointAt(_outputNames[2].Item1, true);
                await At(11.5); _audio.TestRoutes[music.Key] = "2"; _routeKey = null; ToggleRoutes();
                await At(14.4); SetHovered(null);
                await At(15.35); RunHotkey("mic");
                await At(17.4); _testBatteries = SampleDevices().Take(6).ToList(); RefreshBatteries(); Wake();
                await At(18.2); OpenPanel(Big.Devices);
                await At(21.3); OpenPanel(Big.None);
                await At(21.7); Collapse();
                await At(end);
                CompositionTarget.Rendering -= Capture;
                queue.CompleteAdding();
                await writer;
                System.IO.File.WriteAllText(file + ".txt", $"frames {written}, repeated {late}, ffmpeg exit {ff.ExitCode}");
            }
            catch (Exception ex) { System.IO.File.WriteAllText(file + ".txt", ex.ToString()); }
            Application.Current.Shutdown();
        }

        static readonly BatteryDevice LongNamed = new BatteryDevice { Name = "Беспроводная игровая гарнитура с очень длинным названием", Kind = DeviceKind.Headphones, Percent = 64 };

        static List<AudioService.OutputDevice> SampleOutputs() => new List<AudioService.OutputDevice>
        {
            new AudioService.OutputDevice { Id = "1", Name = "Speakers (Logitech PRO X 2 LIGHTSPEED Gaming Headset)", IsDefault = true },
            new AudioService.OutputDevice { Id = "2", Name = "MON24F1 (NVIDIA High Definition Audio)" },
            new AudioService.OutputDevice { Id = "3", Name = "Динамики" },
        };

        /// <summary>Microphones that do not exist.</summary>
        static List<AudioService.OutputDevice> SampleInputs() => new List<AudioService.OutputDevice>
        {
            new AudioService.OutputDevice { Id = "m1", Name = "Микрофон (USB Studio Mic)", IsDefault = true },
            new AudioService.OutputDevice { Id = "m2", Name = "Микрофон гарнитуры (Wireless Gaming Headset)" },
            new AudioService.OutputDevice { Id = "m3", Name = "Веб-камера" },
        };

        /// <summary>--snapshot …\\values: the values and the chevrons of the rows in every theme, the high contrast of Windows too (made up, Windows is not touched).</summary>
        async Task ValueShots(Func<string, int, Task> shot)
        {
            var (contrast, scheme) = (Theme.WindowsContrast, Theme.Scheme);
            Theme.Scheme = () => (Colors.Black, Colors.White, Color.FromRgb(0xD6, 0xB4, 0xFD), Color.FromRgb(0x2B, 0x2B, 0x2B), Color.FromRgb(0xA6, 0xA6, 0xA6));
            _testBatteries = SampleDevices().Take(5).ToList();
            var clients = new[] { "INCY", "Happ" }.Select(n => new VpnClient { Id = n.ToLowerInvariant(), Name = n, Adapters = Array.Empty<string>() }).ToList();
            var plain = _audio.AllApps.First(a => a.PinKey == "chrome.exe");
            Expand(); await Task.Delay(700);
            foreach (var (tongue, look, left) in new[] { ("ru", 0, false), ("ar", 0, true), ("ja", 0, false), ("ru", 2, false), ("ru", 3, true), ("ru", Theme.Contrasty, false) })
            {
                string at = $"{look}-{tongue}";
                Theme.WindowsContrast = () => look == Theme.Contrasty;
                _settings.LeftEdge = left; Placement(); if (look == Theme.Contrasty) FollowWindows(); else SetTheme(look);
                SetLanguage(tongue); await Task.Delay(300);
                OpenPanel(Big.Settings); await shot("settings-" + at, 800);
                OpenSection(_buttonsPage); await shot("buttons-" + at, 700); OpenSection(_playerPage, false);
                OpenPanel(Big.Devices); await shot("devices-" + at, 1200); OpenPanel(Big.None); await Task.Delay(400);
                SetHovered(ItemOf(plain)); _menuOpen = true; Wake(); await shot("menu-" + at, 800);
                ToggleRoutes(); await shot("routes-" + at, 600); ToggleRoutes(); _menuOpen = false; SetHovered(null); await Task.Delay(300);
                _vpn.Tell(clients, clients[0], DateTime.Now); _vpn.TellServers(SampleServers(40), "0", false); SyncItems(); SetExtra(Extra.Vpn); await shot("vpn-" + at, 900);
                SetHovered(null); _vpn.TellServers(new List<VpnServer>(), null, false); _vpn.Tell(new List<VpnClient>(), null, DateTime.Now); await Task.Delay(300);
            }
            (Theme.WindowsContrast, Theme.Scheme) = (contrast, scheme); _testBatteries = null;
        }

        /// <summary>--snapshot …\\press: rows and buttons under the pointer and pressed. Nothing is clicked, the real mouse is not touched.</summary>
        async Task PressShots(Func<string, int, Task> shot)
        {
            Ptr.Test = _ => new Point(-1, -1);
            async Task Both(UIElement el, string name)
            {
                PointAt(el, true); await shot(name + "-lit", 350);
                el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                await shot(name + "-pressed", 350);
                Ptr.Held = null;
                el.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent });
                PointAt(el, false);
            }
            Expand(); await Task.Delay(700);
            foreach (var (look, left) in new[] { (0, false), (0, true), (2, false), (3, false) })
            {
                string at = $"{look}-{(left ? "left" : "right")}";
                SetTheme(look); _settings.LeftEdge = left; Placement();
                OpenPanel(Big.Settings); await Task.Delay(1000);
                await Both(_sections[2].Row, "settings-" + at);
                OpenSection(_themePage, false); await Task.Delay(300); await Both(ChoiceRows(_themePage)[2], "theme-" + at);
                OpenSection(_keysPage, false); await Task.Delay(300); await Both(LogicalRows(_keysPage).ElementAt(1), "keys-" + at);
                OpenPanel(Big.None); await Task.Delay(600);
                SetHovered(_items[0]); await Task.Delay(600); ToggleDeviceList(); await Task.Delay(600); await Both(_outputNames[1].row, "outputs-" + at); ToggleDeviceList();
                var plain = _audio.AllApps.First(a => a.PinKey == "chrome.exe");
                SetHovered(ItemOf(plain)); _menuOpen = true; Wake(); await Task.Delay(800); await Both(_hcRouteBtn, "menu-" + at);
                ToggleRoutes(); await Task.Delay(600); await Both(_outputNames[1].row, "routes-" + at); ToggleRoutes(); _menuOpen = false; SetHovered(null); await Task.Delay(400);
                _testHints = true; _settings.HintsShown = false; StartHints(); await shot("hint-" + at, 1000); await Both(_hintButton, "hint-" + at);
                _hint = -1; _settings.HintsShown = true; _testHints = false; await Task.Delay(500);
            }
            static IEnumerable<ABorder> LogicalRows(DependencyObject d) => LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => (c is ABorder b && Access.Of(b)?.Press != null ? new[] { b } : Array.Empty<ABorder>()).Concat(LogicalRows(c)));
        }

        /// <summary>--snapshot …\\time1 to time3, can run at the same time: the time in the player and the people in Discord with their sound off.</summary>
        async Task TimeShots(Func<string, int, Task> shot, int part)
        {
            Expand(); await Task.Delay(700);
            var song = _audio.AllApps.First(a => a.Name == "Spotify");
            var cover = new WriteableBitmap(new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32));
            cover.WritePixels(new Int32Rect(0, 0, 64, 64), Enumerable.Repeat(0xFF2E6FD8, 64 * 64).ToArray(), 64 * 4, 0); cover.Freeze();
            Track Played(double at, double length, bool seek = true, BitmapSource picture = null) => new Track
            {
                Source = "a", Title = "Never Gonna Give You Up", Artist = "Rick Astley", Cover = picture, CanSeek = seek,
                Duration = TimeSpan.FromSeconds(length), Position = TimeSpan.FromSeconds(at), At = DateTime.UtcNow,
            };
            var looks = new[] { ("ru", 3, false), ("ar", 3, false), ("ja", 3, false), ("ru", 3, true), ("ar", 3, true), ("ru", 0, false), ("ru", 2, false), ("ja", 2, true), ("ar", 0, true) };
            foreach (var (tongue, look, left) in looks.Where((_, i) => i % 3 == part))
            {
                string at = $"{tongue}-{look}-{(left ? "left" : "right")}";
                _settings.LeftEdge = left; Placement(); SetTheme(look); SetLanguage(tongue); await Task.Delay(300);
                ShowPlayer(Played(83, 245, seek: false), song); await Task.Delay(500); SyncItems();
                SetHovered(ItemOf(song)); await shot("player-without-" + at, 900);
                ShowPlayer(Played(83, 245), song); await shot("player-time-" + at, 1100);
                _playerCard.Seek.Show(0.005); await shot("player-pill-" + at, 350);
                ShowPlayer(Played(5025, 7265, picture: cover), song); await Task.Delay(1100);
                _playerCard.Seek.Show(_playerCard.Seek.Value); await shot("player-hours-" + at, 350);
                ShowPlayer(Played(36000, 43200, picture: cover), song); await Task.Delay(900);
                _playerCard.Seek.Show(1); await shot("player-long-" + at, 350);
                ShowPlayer(Played(83, 245), null); SetHovered(null); await Task.Delay(500); SyncItems();
                SetExtra(Extra.Player); await shot("player-alone-" + at, 1100); SetExtra(Extra.None);
                ShowPlayer(null, null); await Task.Delay(500); SyncItems();
                _settings.DiscordVoices = true;
                _testPeople = new List<VoicePerson> { new("a", "Аня", 100, false), new("b", "Борис", 35, true), new("c", "Очень длинное имя человека", 200, false), new("d", "ليلى", 8, false) };
                SetHovered(_items.First(i => i.App.Name == "Discord")); await shot("discord-" + at, 1100);
                foreach (var r in _personRows.Where(r => r.Id != "b")) r.Slider.Show(r.Slider.Value);
                await shot("discord-pill-" + at, 350);
                _testPeople = null; _settings.DiscordVoices = false; SetHovered(null); await Task.Delay(400);
            }
        }

        /// <summary>--snapshot …\\mics: the lists of outputs and microphones, closed and open.</summary>
        async Task MicShots(Func<string, int, Task> shot)
        {
            _audio.TestInputs = SampleInputs();
            _audio.Mic.SetVolume(0.7, true);
            Expand(); await Task.Delay(700);
            foreach (var (tongue, look, left) in new[] { ("ru", 3, false), ("ru", 3, true), ("ar", 3, false), ("ar", 0, true), ("ja", 3, false), ("ja", 0, true), ("de", 2, false) })
            {
                string at = $"{tongue}-{(left ? "left" : "right")}";
                _settings.LeftEdge = left; Placement(); SetTheme(look); SetLanguage(tongue); await Task.Delay(300);
                foreach (var (app, nm) in new[] { (_audio.Master, "out"), (_audio.Mic, "mic") })
                {
                    SetHovered(ItemOf(app)); await shot($"{nm}-closed-{at}", 900);
                    ToggleDeviceList(); await shot($"{nm}-open-{at}", 900);
                    PointAt(_outputNames[1].row, true); await shot($"{nm}-lit-{at}", 300); PointAt(_outputNames[1].row, false);
                    ToggleDeviceList(); await Task.Delay(400);
                }
                _audio.Mic.Mute = true; Wake(); await shot("mic-off-" + at, 700); _audio.Mic.Mute = false;
                _menuOpen = true; Wake(); await shot("mic-menu-" + at, 900); _menuOpen = false;
                var all = _audio.TestInputs;
                _audio.TestInputs = all.Take(1).ToList(); ToggleDeviceList(); await shot("mic-one-" + at, 900); ToggleDeviceList();
                _audio.TestInputs = new List<AudioService.OutputDevice>(); ToggleDeviceList(); await shot("mic-none-" + at, 900); ToggleDeviceList();
                _audio.TestInputs = all; SetHovered(null); await Task.Delay(400);
            }
        }

        /// <summary>--snapshot …\\switches1 … switches3: everything with a switch in the dark, the light and the glass theme, in three languages at both edges.</summary>
        async Task SwitchShots(Func<string, int, Task> shot, int part)
        {
            Ptr.Test = _ => new Point(-1, -1);
            SetTheme(new[] { 0, 2, 3 }[part]);
            string look = new[] { "dark", "light", "glass" }[part];
            Expand(); await Task.Delay(700);
            var plain = _audio.AllApps.First(a => a.PinKey == "chrome.exe");
            var clients = new[] { "INCY", "Happ" }.Select(n => new VpnClient { Id = n.ToLowerInvariant(), Name = n, Adapters = Array.Empty<string>() }).ToList();
            _vpn.Tell(clients, clients[0], DateTime.Now); _vpn.TellServers(SampleServers(6), "0", false);
            foreach (var (tongue, left) in from t in new[] { "ru", "ar", "ja" } from e in new[] { false, true } select (t, e))
            {
                string at = $"{look}-{tongue}-{(left ? "left" : "right")}";
                _settings.LeftEdge = left; Placement(); SetLanguage(tongue); await Task.Delay(300);
                OpenPanel(Big.Settings); await shot("settings-" + at, 900);
                foreach (var (page, nm) in new[] { (_buttonsPage, "buttons"), (_playerPage, "player"), (_placePage, "place"), (_alertsPage, "alerts"), (_discordPage, "discord") })
                {
                    OpenSection(page, false); await shot($"{nm}-{at}", 500);
                    if (page != _buttonsPage) continue;
                    foreach (string many in ManyHidden.Concat(ManyHidden.Select(m => m + " 2"))) _settings.Hidden.Add(new HiddenApp { Key = many, Name = many });
                    foreach (var r in _resync) r();
                    await shot($"buttons-hidden-{at}", 300); OpenHidden(true, false); await shot($"hidden-{at}", 500);
                    _settings.Hidden.Clear(); ResetHidden(); await shot($"hidden-none-{at}", 300); OpenHidden(false, false); foreach (var r in _resync) r();
                }
                OpenPanel(Big.None); await Task.Delay(500);
                _settings.Pinned.Add(plain.PinKey); SetHovered(ItemOf(plain)); _menuOpen = true; Wake(); await shot("menu-" + at, 900);
                _menuOpen = false; _settings.Pinned.Remove(plain.PinKey); SetHovered(null); await Task.Delay(400);
                SetExtra(Extra.Vpn); OpenServers(true); await shot("vpn-" + at, 900); OpenServers(false); SetHovered(null); await Task.Delay(400);
            }
        }

        /// <summary>The pointer comes over an element or leaves it.</summary>
        static void PointAt(UIElement el, bool over) =>
            el.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = over ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent });

        /// <summary>Rows and separators of the language or the theme page, from top to bottom.</summary>
        /// <summary>--snapshot …\\layout: the mixer, the menu of a card and the page of the player alone, in the languages and at the edges where a layout breaks first.</summary>
        async Task Layouts(Func<string, int, Task> shot)
        {
            Expand(); await Task.Delay(700);
            var song = _audio.AllApps.First(a => a.Name == "Spotify"); var plain = _audio.AllApps.First(a => a.PinKey == "chrome.exe");
            ShowPlayer(new Track { Source = "a", Title = "Never Gonna Give You Up", Artist = "Rick Astley", Playing = true }, song); await Task.Delay(500); SyncItems();
            foreach (var (tongue, look, left) in new[] { ("ru", 3, false), ("ru", 2, true), ("ar", 3, false), ("ar", 0, true), ("ja", 0, false), ("de", 3, false) })
            {
                string at = $"{tongue}-{(left ? "left" : "right")}";
                _settings.LeftEdge = left; Placement(); SetTheme(look); SetLanguage(tongue); await Task.Delay(300);
                OpenPanel(Big.Mixer); await shot("mixer-" + at, 900); plain.Mute = song.Mute = _audio.Mic.Mute = true; Wake(); await shot("mixer-off-" + at, 900); plain.Mute = song.Mute = _audio.Mic.Mute = false; OpenPanel(Big.None); await Task.Delay(400);
                foreach (var (app, nm) in new[] { (song, "song"), (plain, "app"), (_audio.Mic, "mic") })
                {
                    SetHovered(ItemOf(app)); _menuOpen = true; Wake(); await shot($"menu-{nm}-{at}", 900);
                    if (nm != "song") { _menuOpen = false; continue; }
                    PointAt(_hcRouteBtn, true); await shot("menu-lit-" + at, 200); PointAt(_hcRouteBtn, false);
                    ToggleRoutes(); await shot("menu-routes-" + at, 600); ToggleRoutes(); _menuOpen = false;
                }
                SetHovered(null); await Task.Delay(400);
                OpenPanel(Big.Settings); await shot("set-" + at, 800);
                OpenSection(_playerPage); await shot("set-player-" + at, 700);
                var clients = new[] { "INCY", "Happ" }.Select(n => new VpnClient { Id = n.ToLowerInvariant(), Name = n, Adapters = Array.Empty<string>() }).ToList();
                _vpn.Tell(clients, null, DateTime.Now);
                foreach (string many in ManyHidden) _settings.Hidden.Add(new HiddenApp { Key = many, Name = many });
                OpenSection(_buttonsPage); await shot("set-buttons-" + at, 700); OpenHidden(true); await shot("set-hidden-" + at, 700); _settings.Hidden.Clear(); ResetHidden(); OpenPanel(Big.None); await Task.Delay(400);
                SetExtra(Extra.Vpn); await shot("vpn-off-" + at, 900);
                _vpn.Tell(clients, clients[0], DateTime.Now); await shot("vpn-on-" + at, 900);
                _vpn.TellServers(SampleServers(40), "0", false); SetHovered(null); await Task.Delay(400); SetExtra(Extra.Vpn); await shot("vpn-closed-" + at, 900);
                OpenServers(true); PointAt(_serverRows[1].row, true); await shot("vpn-servers-" + at, 900); PointAt(_serverRows[1].row, false);
                _settings.VpnFavorites = false; _favorites.Set(false, false); ShowVpn(false); _vpn.Test(ServersListed); await shot("vpn-all-" + at, 900); _settings.VpnFavorites = true; _favorites.Set(true, false);
                _vpn.TellServers(SampleServers(3).Where(s => !s.Favorite).ToList(), "2", false); await shot("vpn-none-" + at, 900); _vpn.TellServers(new List<VpnServer>(), null, false);
                SetHovered(null); _settings.ShowPlayer = false; await Task.Delay(500); SyncItems(); SetExtra(Extra.Vpn); PointAt(_vpnRows[1].row, true); await shot("vpn-noplayer-" + at, 900); PointAt(_vpnRows[1].row, false);
                SetHovered(null); _settings.ShowPlayer = true; _vpn.Tell(new List<VpnClient>(), null, DateTime.Now); await Task.Delay(500); SyncItems(); await Task.Delay(400);
            }
        }

        /// <summary>Servers that do not exist: the first, the second and every seventh are favourites, the port is the delay the checks see (0: no answer).</summary>
        static List<VpnServer> SampleServers(int count) => Enumerable.Range(0, count).Select(i => new VpnServer
        {
            Id = i.ToString(), Name = new[] { "Турция", "Нидерланды", "Germany, Frankfurt am Main 2", "Финляндия", "Польша", "Япония", "Швеция", "США" }[i % 8] + (i < 8 ? "" : " " + i / 8),
            Address = "", Port = i == 7 ? 0 : 40 + i * 31, Favorite = i == 1 || i % 7 == 0,
        }).ToList();

        static readonly string[] ManyHidden = { "Google Chrome", "Spotify", "Telegram", "Steam", "Discord", "VLC media player", "Zoom", "Firefox", "OBS Studio" };

        static UIElementCollection ChoiceRows(FrameworkElement page) =>
            ((StackPanel)((Border)((StackPanel)((ScrollViewer)((Border)page).Child).Content).Children[0]).Child).Children;

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);

        /// <summary>The slider by itself: a line at rest, how far it is filled, the pill and its number, and how the pill goes.</summary>
        async Task PlainLine(Action<string, bool> Check)
        {
            static bool Near(double a, double b, double by) => Math.Abs(a - b) <= by;
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var line = new MiniSlider(Colors.White) { Width = 200, Height = 26, Inside = true };
            object Of(string field) => typeof(MiniSlider).GetField(field, hidden).GetValue(line);
            void Fold(bool open) => typeof(MiniSlider).GetMethod("Morph", hidden).Invoke(line, new object[] { open, false });
            void Lay() { line.Measure(new Size(200, 26)); line.Arrange(new Rect(0, 0, 200, 26)); line.UpdateLayout(); }
            var pill = (Border)Of("_knob"); var number = (TextBlock)Of("_pct"); var filled = (Border)Of("_fill"); var idle = (System.Windows.Threading.DispatcherTimer)Of("_idle");
            Lay();
            Check("the slider at rest: no pill in sight, as low as the line", pill.Opacity == 0 && pill.Width == 4 && pill.Height == 4 && filled.Height == 4);
            var widths = new List<double>();
            foreach (double v in new[] { 0, 0.5, 1 }) { line.SetValue(v); Lay(); widths.Add(filled.ActualWidth); }
            Check($"the slider: filled to 0, 50 and 100 % of its length ({string.Join(" ", widths)})", Near(widths[0], 0, 0.01) && Near(widths[1], 100, 0.01) && Near(widths[2], 200, 0.01));
            bool calm = Spring.Reduced; Spring.Reduced = true;
            line.Show(1); idle.Stop(); Lay();
            double above = number.TranslatePoint(new Point(), pill).Y + number.BaselineOffset - Ui.CapHeight(number), under = pill.ActualHeight - above - Ui.CapHeight(number), side = (pill.ActualWidth - number.ActualWidth) / 2;
            Check($"the pill: 38 by 22, Medium 13, the digits in its middle ({above:0.0} {under:0.0}, sides {side:0.0})", pill.Opacity == 1 && pill.ActualWidth == 38 && pill.ActualHeight == 22 && number.Text == "100"
                && number.FontSize == 13 && number.FontWeight == FontWeights.Medium && Near(above, 6.4, 0.5) && Near(under, 6.4, 0.5) && side > 7);
            bool covered = true;
            foreach (double v in new[] { 0, 0.02, 0.5, 0.98, 1 })
            {
                line.Show(v); idle.Stop(); Lay();
                double from = pill.TranslatePoint(new Point(), line).X;
                covered &= filled.ActualWidth >= from - 0.01 && filled.ActualWidth <= from + pill.ActualWidth + 0.01 && from > -0.01 && from + pill.ActualWidth < 200.01;
            }
            Check("the pill lies over the end of the filled part and within the line", covered);
            Fold(false); Lay();
            Check("without animations the pill is gone at once", pill.Opacity == 0 && pill.Width == 4 && pill.Height == 4);
            // a few fixed widths: every number of the same length has the same pill, and there is room at its sides
            string odd = "";
            void Wide(string of, double want, params double[] at)
            {
                foreach (double v in at)
                {
                    line.Show(v); idle.Stop(); Lay();
                    if (pill.ActualWidth != want || (pill.ActualWidth - number.ActualWidth) / 2 < 6) odd += $" {of} {number.Text}: {pill.ActualWidth:0.0}, sides {(pill.ActualWidth - number.ActualWidth) / 2:0.0};";
                }
            }
            Wide("volume", 24, 0, 0.01, 0.04, 0.09); Wide("volume", 32, 0.1, 0.11, 0.44, 0.99); Wide("volume", 38, 1);
            line.Max = 2;
            Wide("person", 24, 0.02); Wide("person", 32, 0.3); Wide("person", 38, 0.5, 0.94, 1);
            line.Max = 1;
            Check("the pill has three widths for a volume: 24, 32, 38" + odd, odd == "");
            odd = "";
            line.Length = TimeSpan.FromHours(20);
            double At(int h, int m, int s) => new TimeSpan(h, m, s) / line.Length;
            Wide("time", 44, 0, At(0, 1, 11), At(0, 4, 44), At(0, 9, 59)); Wide("time", 52, At(0, 10, 0), At(0, 44, 44), At(0, 59, 59));
            Wide("time", 66, At(1, 0, 0), At(4, 44, 44), At(9, 59, 59)); Wide("time", 74, At(10, 0, 0), At(14, 44, 44), 1);
            Check("and four for a time: 44, 52, 66, 74" + odd, odd == "" && number.Text == "20:00:00");
            Check("the time is written as m:ss, mm:ss, h:mm:ss, hh:mm:ss", string.Join(" ", new[] { 0, 5, 83, 600, 3599, 3600, 7265, 36000 }.Select(s => MiniSlider.Time(TimeSpan.FromSeconds(s)))) == "0:00 0:05 1:23 10:00 59:59 1:00:00 2:01:05 10:00:00");
            line.Length = TimeSpan.Zero; line.Show(0.5); idle.Stop(); Lay();
            Spring.Reduced = false;
            line.Show(0.05); idle.Stop();
            bool jumps = pill.Width < 26, between = false;
            for (int i = 0; i < 60 && pill.Width > 24; i++) { between |= pill.Width is > 25 and < 31; await Task.Delay(10); }
            Check($"from one width to the next it glides ({jumps} {between} {pill.Width:0.0})", !jumps && between && pill.Width == 24);
            Spring.Reduced = true; Fold(false); Lay();
            Spring.Reduced = false;
            line.Show(0.5); idle.Stop();
            for (int i = 0; i < 100 && (pill.Opacity < 1 || pill.Width < 32); i++) await Task.Delay(20);
            bool grown = pill.Opacity == 1 && pill.Width == 32, early = false;
            Fold(false);
            for (int i = 0; i < 200 && (pill.Opacity > 0 || pill.Height > 4); i++) { early |= pill.Width > 20 && pill.Opacity < 0.95; await Task.Delay(10); }
            Check($"the pill folds first and fades at the end, nothing stays on the line ({grown} {early} {pill.Opacity:0.00} {pill.Height:0.0})", grown && !early && pill.Opacity == 0 && pill.Width == 4 && pill.Height == 4);
            Spring.Reduced = calm;
        }

        /// <summary>Sliders in view whose pill with the number would come closer than 4 to the letters of a text over or under
        /// it, and how many sliders were looked at.</summary>
        (string tight, int seen) TightSliders()
        {
            var texts = new List<TextBlock>(); var lines = new List<MiniSlider>();
            void Walk(DependencyObject d)
            {
                if (d is UIElement { IsVisible: false } or UIElement { Opacity: 0 }) return;
                if (d is MiniSlider m) { lines.Add(m); return; }
                if (d is TextBlock t && !string.IsNullOrWhiteSpace(t.Text)) texts.Add(t);
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i));
            }
            Walk(_root);
            var tight = new List<string>();
            foreach (var m in lines)
            {
                var a = m.TranslatePoint(new Point(0, m.ActualHeight / 2), _root); var b = m.TranslatePoint(new Point(m.ActualWidth, m.ActualHeight / 2), _root);
                double left = Math.Min(a.X, b.X), right = Math.Max(a.X, b.X);
                foreach (var t in texts)
                {
                    var p = t.TranslatePoint(new Point(), _root); var q = t.TranslatePoint(new Point(t.ActualWidth, 0), _root);
                    if (Math.Max(p.X, q.X) < left || Math.Min(p.X, q.X) > right) continue;
                    double baseline = p.Y + t.BaselineOffset, top = baseline - Ui.CapHeight(t), bottom = baseline + 0.21 * t.FontSize;   // down to the tail of "р" and "у"
                    double gap = Math.Max(a.Y - MiniSlider.PillH / 2 - bottom, top - a.Y - MiniSlider.PillH / 2);
                    if (gap < 4) tight.Add($"\"{t.Text}\" {gap:0.0}");
                }
            }
            return (string.Join(", ", tight), lines.Count);
        }

        /// <summary>What share of one processor core the program takes, with the card of the player open and closed. Counted in
        /// cycles: the processor time of Windows comes in steps of 15 ms, too coarse for short work done many times a second.</summary>
        async Task Load(string dir)
        {
            var me = System.Diagnostics.Process.GetCurrentProcess();
            var lines = new List<string>();
            QueryProcessCycleTime(me.Handle, out ulong spin); var busy = System.Diagnostics.Stopwatch.StartNew();
            while (busy.ElapsedMilliseconds < 500) { }
            QueryProcessCycleTime(me.Handle, out ulong spun); double full = (spun - spin) / busy.Elapsed.TotalSeconds;   // a whole core
            async Task Measure(string what)
            {
                await Task.Delay(1500);
                int drawn = _playerCard.Backdrop.Drawn;
                QueryProcessCycleTime(me.Handle, out ulong from); var clock = System.Diagnostics.Stopwatch.StartNew();
                await Task.Delay(4500);
                QueryProcessCycleTime(me.Handle, out ulong to); double seconds = clock.Elapsed.TotalSeconds; me.Refresh();
                lines.Add($"{what}: {(to - from) / seconds / full * 100:0.0} % of a core, {me.PrivateMemorySize64 / 1048576} MB, card {(_playerCard.IsVisible ? "open" : "away")}, {(_playerCard.Backdrop.Drawn - drawn) / clock.Elapsed.TotalSeconds:0} pictures a second");
            }
            var song = _audio.AllApps.First(a => a.Name == "Spotify");
            ShowPlayer(new Track { Source = "a", Title = "Song", Artist = "A", Playing = true }, song);
            await Measure("folded");
            Expand(); await Task.Delay(700); SyncItems(); SetHovered(ItemOf(song)); await Task.Delay(6000);
            for (int i = 0; i < 3; i++)
            {
                _playerCard.Backdrop.TestOff = true; await Measure("card open, no gradient");
                _playerCard.Backdrop.TestOff = false; await Measure("card open, gradient");
                _settings.PlayerAnimations = false; await Measure("card open, gradient stands"); _settings.PlayerAnimations = true;
            }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "load.txt"), lines);
            Application.Current.Shutdown();
        }

        async Task Snapshots(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            _testH = 900;
            Placement();
            _audio.TestOutputs = SampleOutputs();
            _audio.LoadSample(SampleApps);
            async Task Shot(string name, int wait = 900) { await Task.Delay(wait); Snap(dir, name); }

            if (System.IO.Path.GetFileName(dir) == "load") { await Load(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "load-handle") { await HandleLoad(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "handle-test") { HandleTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "handle") { await HandleShots(dir, Shot); return; }
            if (System.IO.Path.GetFileName(dir) is "show-ru" or "show-en") { await ShowStills(dir); return; }
            if (System.IO.Path.GetFileName(dir).StartsWith("film-")) { await ShowFilm(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "layout") { await Layouts(Shot); return; }
            if (System.IO.Path.GetFileName(dir) is "time1" or "time2" or "time3") { _audio.LoadSample(SampleApps.Append(("Discord", @"C:\x\Discord.exe", 0.6, false)).ToArray()); await TimeShots(Shot, dir[^1] - '1'); return; }
            if (System.IO.Path.GetFileName(dir) == "mics") { await MicShots(Shot); return; }
            if (System.IO.Path.GetFileName(dir) == "values") { await ValueShots(Shot); return; }
            if (System.IO.Path.GetFileName(dir) is "switches1" or "switches2" or "switches3") { await SwitchShots(Shot, dir[^1] - '1'); return; }
            if (System.IO.Path.GetFileName(dir) == "keys-test") { KeycapTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) is "keys1" or "keys2" or "keys3") { await KeycapShots(Shot, dir[^1] - '1'); return; }
            if (System.IO.Path.GetFileName(dir) is "ai-test" or "ai-real") { await AiTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) is "ai1" or "ai2" or "ai3") { await AiShots(Shot, dir[^1] - '1'); return; }
            if (System.IO.Path.GetFileName(dir) is "ainews-test" or "ainews-pic") { await AiNewsTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "stay-pic") { await StayShots(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "stay-test") { await StayTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "sections-test") { await SectionsTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "shown-test") { await ShownTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "update-test") { await UpdateTest(dir); return; }
            if (System.IO.Path.GetFileName(dir) == "press") { await PressShots(Shot); return; }
            if (System.IO.Path.GetFileName(dir) is "update1" or "update2" or "update3" or "update4") { await UpdateShots(Shot, dir[^1] - '1'); return; }
            await Shot("1-handle", 400);
            {
                Expand(); await Task.Delay(900);
                bool artLeft = _settings.LeftEdge;
                var artSong = _audio.AllApps.First(a => a.Name == "Spotify");
                ShowPlayer(new Track { Source = "a", Title = "Never Gonna Give You Up", Artist = "Rick Astley", Playing = true }, artSong);
                SetHovered(null); await Task.Delay(700); SyncItems();
                foreach (int nr in new[] { 1, 2 })
                {
                    SetHovered(ItemOf(artSong)); await Task.Delay(900);
                    _playerCard.Backdrop.Recipe = GradientRecipe.All[nr];
                    foreach (int at in new[] { 0, 3, 6, 9 }) { _playerCard.Backdrop.Time = at; await Shot($"0-art-new{nr}-{at}", 60); }
                }
                _playerCard.Backdrop.Recipe = GradientRecipe.All[0];
                foreach (int look in new[] { 0, 2, 3 })
                {
                    SetTheme(look); SetHovered(ItemOf(artSong)); await Task.Delay(1000);
                    foreach (int at in look == 0 ? new[] { 0, 3, 6, 9 } : new[] { 3 }) { _playerCard.Backdrop.Time = at; await Shot($"0-art-{look}-{at}", 60); }
                    PointAt(_hcSlider, true); await Shot($"0-art-{look}-lit", 350); PointAt(_hcSlider, false);
                    _menuOpen = true; Wake(); await Shot($"0-art-{look}-menu", 900); _menuOpen = false;
                }
                SetTheme(0); foreach (int look in new[] { 0, 2, 3 })
                {
                    SetTheme(look); OpenPanel(Big.Mixer); await Shot("0-art-mixer-" + look, 1200);
                    _mixer.SliderOf(artSong).Show(artSong.Volume); _audio.Mic.Mute = true; await Shot("0-art-mixer-pill-" + look, 400); _audio.Mic.Mute = false;
                    var kept = _testBatteries; _testBatteries = SampleDevices().Take(5).ToList();
                    OpenPanel(Big.Devices); await Shot("0-art-devices-" + look, 1500); _testBatteries = kept;
                    OpenPanel(Big.None); await Task.Delay(500);
                }
                OpenPanel(Big.None); await Task.Delay(500);
                foreach (int look in new[] { 0, 2, 3 })
                {
                    SetTheme(look); OpenPanel(Big.Settings); await Shot("0-edge-settings-" + look, 800);
                    if (look != 3) { OpenPanel(Big.None); await Task.Delay(400); continue; }
                    foreach (var (page, nm) in new[] { (_buttonsPage, "buttons"), (_alertsPage, "alerts"), (_placePage, "place"), (_playerPage, "player"), (_keysPage, "keys") })
                    { OpenSection(page); await Shot("0-edge-" + nm, 800); }
                    OpenPanel(Big.None); await Task.Delay(400);
                }
                SetTheme(3); OpenPanel(Big.Mixer); await Task.Delay(900);
                void PillsIn(IEnumerable<MiniSlider> all) { foreach (var m in all) m.Show(m.Value); }
                PillsIn(_mixer.Apps.Select(a => _mixer.SliderOf(a))); await Shot("0-gap-mixer", 350);
                Loc.Set("ja"); await Task.Delay(900); PillsIn(_mixer.Apps.Select(a => _mixer.SliderOf(a))); await Shot("0-gap-mixer-ja", 350);
                Loc.Set("ar"); await Task.Delay(900); PillsIn(_mixer.Apps.Select(a => _mixer.SliderOf(a))); await Shot("0-gap-mixer-ar", 350); Loc.Set("ru");
                await Task.Delay(500); PillsIn(_mixer.Apps.Select(a => _mixer.SliderOf(a))); await Shot("0-gap-mixer-ru", 350); Loc.Set("en");
                OpenPanel(Big.None); await Task.Delay(500);
                _testStreams = new List<AudioStream> { new AudioStream { Pid = 1, Title = "Радио: Ретро" }, new AudioStream { Pid = 2, Title = "Подкаст про шрифты" } };
                SetHovered(_items.First(i => i.App.PinKey == "chrome.exe" && !i.Removing)); await Task.Delay(900);
                PillsIn(_streamRows.Select(r => r.Slider)); await Shot("0-gap-windows", 350); _testStreams = null; SetHovered(null); await Task.Delay(400);
                SetHovered(ItemOf(artSong)); await Task.Delay(900); PillsIn(new[] { _hcSlider }); await Shot("0-gap-player", 350); SetHovered(null); await Task.Delay(400);
                SetHovered(_items[0]); await Task.Delay(700); ToggleDeviceList(); await Shot("0-rule-outputs", 900); ToggleDeviceList(); await Task.Delay(300);
                var ruleApp = _items.First(i => i.App.PinKey == "chrome.exe" && !i.Removing);
                SetHovered(ruleApp); await Task.Delay(500); await Shot("0-rule-app", 400);
                _menuOpen = true; Wake(); await Shot("0-rule-menu", 900);
                _settings.Hidden.Add(new HiddenApp { Key = "chrome.exe" }); Wake(); await Shot("0-rule-hidden", 900); _settings.Hidden.RemoveAll(x => x.Key == "chrome.exe"); _menuOpen = false; Wake(); await Task.Delay(400);
                SetHovered(null); await Task.Delay(400);
                _testHints = true; _settings.HintsShown = false; StartHints(); await Shot("0-rule-hint", 1200); _hint = -1; _settings.HintsShown = true; _testHints = false; await Task.Delay(500);
                SetTheme(0);
                foreach (var (way, fromCard) in new[] { ("up", _items.First(i => i.App.PinKey == "chrome.exe" && !i.Removing)), ("down", ItemOf(_audio.Mic)) })
                {
                    SetHovered(fromCard); await Task.Delay(900); SetHovered(ItemOf(artSong));
                    for (int shot = 1; shot <= 4; shot++) await Shot($"0-way-{way}-{shot}", 45);
                }
                await Task.Delay(900); _menuOpen = true; Wake(); for (int shot = 1; shot <= 3; shot++) await Shot($"0-way-menu-{shot}", 60); await Shot("0-way-menu-4", 900); _menuOpen = false; Wake(); await Task.Delay(600);
                SetHovered(ItemOf(_audio.Mic)); await Task.Delay(900); PillsIn(new[] { _hcSlider }); await Shot("0-art-mic-on", 350);
                _audio.Mic.Mute = true; await Shot("0-art-mic-off", 700); _audio.Mic.Mute = false; SetHovered(null); await Task.Delay(300);
                _settings.LeftEdge = !artLeft; Placement(); SetHovered(ItemOf(artSong)); _playerCard.Backdrop.Time = 3; OpenPanel(Big.Mixer); await Shot("0-edge-left-mixer", 1000); OpenPanel(Big.None); await Task.Delay(400); OpenPanel(Big.Devices); await Shot("0-edge-left-devices", 1000); OpenPanel(Big.None); await Task.Delay(500); OpenPanel(Big.Settings); await Shot("0-edge-left-settings", 1000); OpenPanel(Big.None); await Task.Delay(500); SetHovered(ItemOf(artSong)); await Shot("0-art-left", 1100);
                _settings.LeftEdge = artLeft; Placement();
                SetHovered(null); ShowPlayer(null, null); await Task.Delay(700); SyncItems(); Collapse(); await Task.Delay(900);
            }
            var pods = new SoundDevice("p", "Наушники (AirPods Pro)", SoundKind.Headphones);
            foreach (int theme in new[] { 0, 2, 3 })
            {
                string t = theme == 2 ? "-light" : theme == 3 ? "-glass" : "-dark";
                SetTheme(theme);
                ShowNews(new DeviceNews(DeviceChange.Connected, pods), 84);
                await Shot("70-drop-growing" + t, 90);
                await Shot("71-drop-connected" + t, 900);
                ShowNews(new DeviceNews(DeviceChange.Gone, pods, "Динамики (Realtek(R) Audio)"), null);
                await Shot("72-drop-gone" + t, 900);
                ShowNews(new DeviceNews(DeviceChange.Output, LongDevice), null);
                await Shot("73-drop-long" + t, 900);
                ShowNews(new GadgetNews(true, new Gadget("m", "PRO X SUPERLIGHT Wireless Mouse", DeviceKind.Mouse, null)), 20);
                await Shot("76-drop-mouse" + t, 900);
                ShowNews(new GadgetNews(false, new Gadget("k", "HID Keyboard Device", DeviceKind.Keyboard, null)), null);
                await Shot("77-drop-keyboard" + t, 900);
                ShowNews(new GadgetNews(true, new Gadget("u", "USB DISK 2.0", DeviceKind.Drive, null)), null);
                await Shot("78-drop-stick" + t, 900);
                FoldDrop();
                await Shot("74-drop-folding" + t, 90);
                await Task.Delay(700);
            }
            SetLanguage("ar");
            ShowNews(new DeviceNews(DeviceChange.Connected, pods), 84);
            await Shot("75-drop-arabic", 900);
            FoldDrop();
            SetLanguage("ru");
            SetTheme(0);
            await Task.Delay(700);
            Expand();
            var superlight = new GadgetNews(true, new Gadget("m", "PRO X SUPERLIGHT Wireless Mouse", DeviceKind.Mouse, null));
            _owners[OwnerKey(superlight.Device)] = new BatteryDevice { Name = superlight.Device.Name, Kind = DeviceKind.Mouse };
            _testBatteries = SampleDevices().Take(3).ToList();
            async Task Told(string name, Big big = Big.None)
            {
                OpenPanel(big);
                await Task.Delay(900);
                ShowNews(superlight, 20);
                await Shot(name, 1300);
                _told = null;
                await Task.Delay(500);
                OpenPanel(Big.None);
                await Task.Delay(500);
            }
            foreach (int theme in new[] { 0, 2, 3 })
            {
                SetTheme(theme);
                await Told("90-news-button" + (theme == 2 ? "-light" : theme == 3 ? "-glass" : "-dark"));
            }
            SetTheme(0);
            ShowNews(superlight, null); await Shot("91-news-growing", 110); await Shot("91-news-arc", 180);
            ShowNews(superlight with { Came = false }, null); await Shot("92-news-gone", 330); _told = null; await Task.Delay(700);
            SetExtra(Extra.Player); await Task.Delay(700); ShowNews(superlight, 13); await Shot("92-news-player-growing", 90); await Shot("92-news-player", 1100); _told = null;
            SetTheme(2); SetHovered(_items.Where(i => !i.Removing).OrderBy(i => i.Offset.Target).Last()); await Task.Delay(700); ShowNews(superlight, 13); await Shot("92-news-lowest", 1200); _told = null; SetHovered(null); SetTheme(0); SetExtra(Extra.None); await Task.Delay(600);
            ShowNews(superlight, 76); await Shot("92-news-76", 1200); _told = null; await Task.Delay(600);
            await Told("93-news-settings", Big.Settings);
            await Told("94-news-mixer", Big.Mixer);
            await Told("95-news-devices", Big.Devices);
            SetLanguage("ar"); await Told("96-news-arabic"); SetLanguage("ru");
            _audio.LoadSample(SampleApps.Append(("Discord", @"C:\x\Discord.exe", 0.6, false)).ToArray()); SyncItems();
            await Task.Delay(700);
            AudioApp talk = _audio.AllApps.First(a => a.IsDiscord), alone = Sample(0);
            foreach (int theme in new[] { 0, 2, 3 })
            {
                string t = theme == 2 ? "-light" : theme == 3 ? "-glass" : "-dark";
                SetTheme(theme);
                ToggleSolo(alone);
                SetHovered(ItemOf(talk)); _menuOpen = true; PaintMore(true); Wake();
                await Shot("80-solo-discord" + t);
                _settings.Pinned.Add(alone.PinKey);
                SetHovered(ItemOf(alone)); _titleHot = true;
                await Shot("81-solo-name-hot" + t);
                _titleHot = false; _menuOpen = false; _settings.Pinned.Remove(alone.PinKey);
                ToggleSolo(alone);
            }
            foreach (int theme in new[] { 0, 2, 3 })
            {
                SetTheme(theme); SetHovered(ItemOf(alone)); _settings.Pinned.Add(alone.PinKey); _menuOpen = true; Wake(); await Shot("86-switch-card-" + theme, 900); _settings.Pinned.Remove(alone.PinKey);
                OpenPanel(Big.Settings); await Shot("86-switch-settings-" + theme, 1200); OpenPanel(Big.None); await Task.Delay(500);
            }
            SetTheme(0);
            {
                var music = _audio.AllApps.First(a => a.Name == "Spotify");
                ShowPlayer(new Track { Source = "a", Title = "Never Gonna Give You Up", Artist = "Rick Astley", Playing = true }, music);
                _others[alone] = new Track { Source = "c", Title = "How It’s Made", Artist = "Science Channel", Playing = true };
                SetHovered(null); await Task.Delay(700); SyncItems();
                foreach (int theme in new[] { 0, 2 }) { SetTheme(theme); SetHovered(ItemOf(alone)); await Shot("85-two-play-" + theme, 1100); }
                SetHovered(ItemOf(music)); await Shot("85-two-play-main", 1100);
                _others[alone] = _others[alone].Toggled(); SetHovered(ItemOf(alone)); _menuOpen = true; Wake(); await Shot("85-two-play-paused", 1100);
                _others.Clear(); SetHovered(null); ShowPlayer(null, null); await Task.Delay(700); SyncItems(); SetTheme(0);
            }
            foreach (int theme in new[] { 0, 2, 3 })
            {
                SetTheme(theme); SetHovered(ItemOf(alone)); _menuOpen = true; Wake(); await Shot("87-routes-closed-" + theme, 900);
                ToggleRoutes(); if (theme == 0) await Shot("87-routes-half", 90);
                if (theme == 0)
                {
                    var few = _audio.TestOutputs; ToggleRoutes();
                    _audio.TestOutputs = few.Concat(new[] { new AudioService.OutputDevice { Id = "m1", Name = "MON27Q2 (NVIDIA High Definition Audio)" }, new AudioService.OutputDevice { Id = "m2", Name = "Realtek Digital Output" } }).ToList();
                    ToggleRoutes(); await Shot("87-routes-long", 900);
                    ToggleRoutes(); _audio.TestOutputs = few; ToggleRoutes();
                }
                PointAt(_outputNames[2].row, true); await Shot("87-routes-" + theme, 900); PointAt(_outputNames[2].row, false);
                SetHovered(null); await Task.Delay(300);
            }
            foreach (int theme in new[] { 0, 2, 3 })
            {
                SetTheme(theme); OpenPanel(Big.Mixer); await Shot("88-mixer-" + theme, 1200);
                if (theme != 0) continue;
                _mixer.SliderOf(alone).Show(alone.Volume); await Shot("88-mixer-pill", 350);
                alone.Mute = _audio.Master.Mute = true; await Shot("88-mixer-muted", 900); alone.Mute = _audio.Master.Mute = false;
                ShowNews(new DeviceNews(DeviceChange.Connected, new SoundDevice("l", "PRO X SUPERLIGHT Mouse", SoundKind.Headphones)), 20); await Shot("88-mixer-news", 1300); await Task.Delay(4500);
                Loc.Set("ar"); await Shot("88-mixer-ar", 900); Loc.Set("ru");
            }
            OpenPanel(Big.None); await Task.Delay(700); SetTheme(0);
            _menuOpen = false; float loud = alone.Volume;
            foreach (int theme in new[] { 0, 2, 3 })
            {
                SetTheme(theme); SetHovered(ItemOf(alone));
                foreach (var (v, mute) in new[] { (0.8f, true), (0.2f, false), (0.45f, false), (0.8f, false) })
                {
                    alone.Volume = v; alone.Mute = mute; Wake(); await Shot($"89-vol-{theme}-{(mute ? 0 : (int)(v * 100))}", 900);
                }
            }
            alone.Volume = loud; SetTheme(0); alone.Volume = 0.02f; Wake(); _hcSlider.Show(0.02); await Shot("89-vol-pill", 350); alone.Volume = loud;
            alone.Volume = 0.63f; alone.Mute = true; Wake(); await Task.Delay(900); alone.Mute = false; Wake(); await Shot("89-vol-back", 500); alone.Volume = loud;
            SetHovered(ItemOf(_audio.Mic)); await Shot("89-vol-mic", 900);
            _settings.Pinned.Add(alone.PinKey); string plain = alone.Name;
            foreach (int theme in new[] { 0, 2 })
            {
                SetTheme(theme);
                SetHovered(ItemOf(alone)); await Shot("97-title-pin-" + theme);
                alone.Name = "Очень длинное название программы"; Wake(); await Shot("97-title-long-" + theme);
                _titleHot = true; _hcTitleRun.Hot = true; Wake(); await Shot("97-title-runs-" + theme, 2600); _titleHot = false; alone.Name = plain;
            }
            _settings.Pinned.Remove(alone.PinKey); SetHovered(ItemOf(alone)); await Shot("97-title-unpinned");
            // the player and its app are one button
            async Task Apart() { SetHovered(null); await Task.Delay(800); SyncItems(); await Task.Delay(700); }
            var song = new Track { Source = "a", Title = "Never Gonna Give You Up", Artist = "Rick Astley", Playing = true };
            var playing = Sample(1);
            foreach (int theme in new[] { 0, 2, 3 })
            {
                SetTheme(theme); ShowPlayer(song, playing); await Apart(); await Shot("98-one-ring-" + theme);
                SetHovered(ItemOf(playing)); await Shot("98-one-card-" + theme);
                _settings.Pinned.Add(playing.PinKey); _menuOpen = true; Wake(); await Shot("98-one-menu-" + theme); _settings.Pinned.Remove(playing.PinKey);
            }
            SetTheme(0); ToggleSolo(playing); await Apart(); await Shot("98-one-solo"); ToggleSolo(playing);
            ShowPlayer(new Track { Source = "a", Title = "Never Gonna Give You Up", Artist = "Rick Astley", Playing = false }, playing); await Apart(); await Shot("98-one-paused");
            var red = new DrawingVisual(); using (var dc = red.RenderOpen()) dc.DrawRectangle(Brushes.IndianRed, null, new Rect(0, 0, 80, 80));
            var cover = new RenderTargetBitmap(80, 80, 96, 96, PixelFormats.Pbgra32); cover.Render(red); cover.Freeze();
            ShowPlayer(new Track { Source = "a", Title = "Hello", Artist = "Adele", Playing = true, Cover = cover }, playing); await Apart();
            _settings.Pinned.Add(playing.PinKey); SetHovered(ItemOf(playing)); await Shot("98-one-cover");
            _settings.LeftEdge = true; Placement(); await Apart(); SetHovered(ItemOf(playing)); await Shot("98-one-left");
            _settings.LeftEdge = false; Placement(); _settings.Pinned.Remove(playing.PinKey);
            ShowPlayer(null, null); await Apart(); await Shot("99-two");
            async Task Named(string name)
            {
                ToggleSolo(alone); _settings.Pinned.Add(alone.PinKey);
                SetHovered(ItemOf(alone)); _menuOpen = true; PaintMore(true); Wake();
                await Shot(name);
                _menuOpen = false; _settings.Pinned.Remove(alone.PinKey); ToggleSolo(alone);
            }
            SetTheme(0); SetLanguage("ar");
            await Named("82-solo-arabic");
            SetLanguage("de");
            await Named("83-solo-german");
            SetLanguage("ru");
            Theme.WindowsContrast = () => true; FollowWindows();
            await Named("84-solo-contrast");
            Theme.WindowsContrast = () => SystemParameters.HighContrast; FollowWindows();
            SetHovered(null); SetTheme(0);
            _audio.LoadSample(SampleApps); SyncItems();
            await Task.Delay(700);
            foreach (int theme in new[] { 0, 2 })
            {
                string t = theme == 2 ? "-light" : "-dark";
                SetTheme(theme);
                await Shot("3-open" + t, 1200);

                var app = ItemOf(Sample(0));
                SetHovered(app);
                await Shot("4-card-growing" + t, 110);
                await Shot("5-card" + t);
                _menuOpen = true;
                await Shot("6-menu-1" + t, 110);
                await Shot("6-menu" + t);
                TogglePin();
                await Shot("6-menu-pinned" + t);
                _menuOpen = false;
                await Shot("6-pinned" + t);
                TogglePin();
                _menuOpen = true;
                await Task.Delay(700);
                ToggleHidden();
                await Shot("7-hidden-1" + t, 110);
                await Shot("7-hidden" + t);
                ToggleHidden(); _menuOpen = false;
                await Task.Delay(500);
                _hcSlider.Show(0.8);
                await Shot("5-pill" + t, 300);
                app.App.Mute = true;
                await Shot("37-mute-1" + t, 90);
                await Shot("37-mute" + t);
                _audio.Master.Mute = true;
                _audio.AllApps.First(a => a.IsSystem).Mute = true;
                await Shot("38-mute-master" + t);
                app.App.Mute = _audio.Master.Mute = false;
                _audio.AllApps.First(a => a.IsSystem).Mute = false;
                SetHovered(_items.First(i => i.App.IsMaster));
                await Shot("9-card-system" + t);
                ToggleDeviceList();
                await Shot("9a-outputs" + t);
                PointAt(_hcTitleBtn, true); PointAt(_outputNames[0].row, true);
                await Shot("9a-outputs-running" + t, 3000);
                PointAt(_hcTitleBtn, false); PointAt(_outputNames[0].row, false);
                ToggleDeviceList();
                _testStreams = new List<AudioStream> { new AudioStream { Pid = 1, Title = "YouTube — Lo-fi radio" }, new AudioStream { Pid = 2, Title = "Подкаст — выпуск 42" } };
                SetHovered(app);
                await Shot("9b-windows" + t);
                _testStreams = null;
                _audio.LoadSample(SampleApps.Append(("Discord", Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Discord\Update.exe"), 0.6, false)).ToArray());
                _audio.AllApps.Last().PinKey = "discord.exe";
                SyncItems();
                _settings.DiscordVoices = true;
                _testPeople = new List<VoicePerson> { new VoicePerson("a", "Аня", 100, false), new VoicePerson("b", "Борис", 35, false), new VoicePerson("c", "Очень длинное имя участника", 160, true) };
                SetHovered(_items.First(i => i.App.PinKey == "discord.exe" && !i.Removing));
                await Shot("79-discord" + t);
                _personRows[1].Slider.Show(0.175);
                _testPeople = Enumerable.Range(1, 9).Select(i => new VoicePerson("n" + i, "Участник " + i, 20 * i, false)).ToList();
                await Shot("79a-discord-many" + t);
                _testPeople = null; _settings.DiscordVoices = false;
                _audio.LoadSample(SampleApps); SyncItems();
                SetHovered(null);
                app = _items.First(i => i.App.Name == app.App.Name && !i.Removing);

                // devices
                var all = SampleDevices();
                foreach (int n in new[] { 1, 5, 9, 0 })
                {
                    _testBatteries = all.Take(n).ToList();
                    if (DevicesOpen) RefreshBatteries(); else SetExtra(Extra.Devices);
                    if (n == 5) await Shot("21-devices-growing" + t, 130);
                    await Shot("2x-devices-" + n + t);
                    if (n != 5) continue;
                    foreach (int i in new[] { 0, 1 })
                    {
                        _strip.SetHot(all[i].Name);
                        await Shot("24-percent-changing-" + i + t, 190);
                        await Shot("24-percent-" + i + t);
                    }
                    _strip.SetHot(null);
                }
                _testBatteries = all.Take(4).Append(LongNamed).ToList();
                OpenPanel(Big.Devices);
                await Shot("25-devices-panel-growing" + t, 160);
                PointAt(_devicesPanel.RowOf(LongNamed.Name), true);
                await Shot("25-devices-panel" + t, 3000);
                _testBatteries = new List<BatteryDevice>(); RefreshBatteries();
                await Shot("25-devices-panel-none" + t, 900);
                OpenPanel(Big.None);
                await Task.Delay(900);

                // keyboard focus
                StartKeys(); FocusOn(app.Root);
                await Shot("50-focus-ring" + t);
                _menuOpen = true;
                await Task.Delay(600); OnKey(Key.Tab); OnKey(Key.Tab);
                await Shot("51-focus-menu" + t);
                OpenPanel(Big.Mixer);
                await Task.Delay(1000); OnKey(Key.Tab);
                await Shot("52-focus-mixer" + t);
                OpenPanel(Big.Settings);
                await Task.Delay(1200); OnKey(Key.Tab); OnKey(Key.Tab);
                await Shot("53-focus-settings" + t);
                EndKeys(); OpenPanel(Big.None); SetHovered(null);
                await Task.Delay(1000);

                // player
                var music = Sample(1);
                ShowPlayer(null, null);
                SetExtra(Extra.Player);
                await Shot("40-player-none" + t);
                SetHovered(null);
                await Task.Delay(900);
                ShowPlayer(new Track { Source = "a", Title = "Never Gonna Give You Up", Artist = "Rick Astley", Playing = true }, music);
                SetExtra(Extra.Player);
                await Shot("41-player-growing" + t, 110);
                await Shot("42-player" + t);
                _playerCard.Pointed = true;
                await Shot("42-button-pointed" + t, 400);
                _playerCard.Pointed = false;
                ShowPlayer(new Track { Source = "b", Title = "Очень длинное название видео, которое не помещается в строку", Artist = "Канал", Playing = true }, Sample(0));
                await Shot("43-player-changing" + t, 130);
                await Shot("46-running" + t, 4200);
                ShowPlayer(new Track { Source = "a", Title = "Never Gonna Give You Up", Artist = "", Playing = false, CanNext = false }, music);
                await Shot("44-player-paused" + t);
                SetHovered(null);
                await Task.Delay(900);

                // mixer
                OpenPanel(Big.Mixer);
                await Shot("30-mixer-growing" + t, 160);
                await Shot("31-mixer" + t, 1200);
                _mixer.SliderOf(music).Show(1);
                music.Volume = 1;
                _mixer.SliderOf(app.App).Show(0);
                app.App.Volume = 0;
                await Shot("31-mixer-ends" + t, 400);
                music.Volume = 0.45f;
                app.App.Volume = 0.8f;
                app.App.Mute = true;
                _audio.Master.Mute = true;
                await Shot("32-mixer-muted" + t, 1200);
                app.App.Mute = false;
                _audio.Master.Mute = false;
                OpenPanel(Big.None);
                await Shot("33-mixer-closing" + t, 120);
                await Task.Delay(900);

                // settings and the hidden apps
                foreach (var (name, path, _, _) in SampleApps.Append(("Удалённая программа", @"C:\nothing\gone.exe", 1, false)))
                    _settings.Hidden.Add(new HiddenApp { Key = System.IO.Path.GetFileName(path).ToLowerInvariant(), Name = name, Path = path });
                foreach (var r in _resync) r();
                OpenSettings(true);
                await Shot("13-settings" + t, 1200);
                OpenSection(_buttonsPage);
                await Shot("16-buttons" + t, 1200);
                OpenHidden(true);
                await Shot("16-hidden" + t, 1200);
                PointAt(_hiddenRows[1].Root, true);
                await Shot("16a-row-lit" + t, 400);
                PointAt(_hiddenRows[1].Root, false);
                _settings.Hidden.RemoveAt(1);
                _hiddenRows[1].Leave();
                await Shot("16b-row-leaving" + t, 140);
                _settings.Hidden.Clear();
                foreach (var r in _hiddenRows) if (!r.Leaving) r.Leave();
                await Shot("16c-none" + t, 1200);
                foreach (string many in ManyHidden) _settings.Hidden.Add(new HiddenApp { Key = many, Name = many });
                ResetHidden();
                await Shot("16d-many" + t, 300);
                ScrollHidden(2);
                await Shot("16e-scrolled" + t, 700);
                ScrollHidden(99);
                await Shot("16f-end" + t, 700);
                _settings.Hidden.Clear(); ResetHidden();
                OpenSection(_themePage);
                await Shot("17-theme" + t, 700);
                PointAt(ChoiceRows(_themePage)[2], true);
                await Shot("17a-row-lit" + t, 100);
                PointAt(ChoiceRows(_themePage)[2], false);
                OpenSection(_keysPage);
                await Shot("18-keys" + t, 700);
                StartRecording(2);
                await Shot("18a-keys-recording" + t, 200);
                StopRecording();
                // the tray window is a window of its own: drawn into a picture
                ShowTrayMenu(new System.Drawing.Point(1700, 1040), () => { });
                await Task.Delay(500);
                void Picture(FrameworkElement el, string name)
                {
                    var bmp = new RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth + 2 * TrayShadow), (int)Math.Ceiling(el.ActualHeight + 2 * TrayShadow), 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(el);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    using (var fs = System.IO.File.Create(System.IO.Path.Combine(dir, name + ".png"))) enc.Save(fs);
                }
                if (_tray?.Content is FrameworkElement trayCard)
                {
                    Picture(trayCard, "19-tray" + t);
                    var outputRow = ((StackPanel)((Border)trayCard).Child).Children.OfType<ABorder>().ElementAt(3);
                    outputRow.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
                    await Task.Delay(400);
                    if (_traySub?.Child is FrameworkElement subCard) Picture(subCard, "19a-tray-outputs" + t);
                }
                _tray?.Close();
                OpenSettings(false);
                SyncItems();
                await Task.Delay(1000);
            }
            SetTheme(0);
            SyncItems();
            foreach (var l in Loc.Languages)
            {
                SetLanguage(l.code);
                OpenSettings(true);
                await Shot("60-settings-" + l.code, 1200);
                OpenSection(_langPage, false); OpenLanguages(true, false);
                await Shot("61-languages-" + l.code, 500);
                OpenSettings(false);
                OpenPanel(Big.Mixer);
                await Shot("62-mixer-" + l.code, 1200);
                _testBatteries = SampleDevices().Take(3).Append(LongNamed).ToList();
                OpenPanel(Big.Devices);
                await Shot("63-devices-" + l.code, 1200);
                OpenPanel(Big.None);
                await Task.Delay(800);
                SetHovered(_items.First(i => HasActions(i.App)));
                _menuOpen = true;
                await Shot("64-menu-" + l.code, 1000);
                ToggleHidden();
                await Shot("65-hidden-" + l.code, 1000);
                foreach (string many in ManyHidden) _settings.Hidden.Add(new HiddenApp { Key = many, Name = many });
                OpenSettings(true); OpenSection(_buttonsPage, false);
                await Shot("65a-buttons-" + l.code, 1000);
                OpenHidden(true, false); await Shot("65c-hidden-" + l.code, 1000);
                _settings.Hidden.Clear(); ResetHidden();
                await Shot("65b-buttons-none-" + l.code, 300);
                OpenPanel(Big.None);
                await Task.Delay(800);
                _settings.Hidden.Clear(); _hiddenAt = null; _menuOpen = false;
                SetHovered(null); SyncItems();
                await Task.Delay(600);
            }
            SetTheme(2);
            SetLanguage("en");
            OpenPanel(Big.Mixer);
            await Shot("35-mixer-english", 1200);
            OpenSettings(true);
            await Shot("13-settings-english", 1200);
            Collapse();
            await Shot("99-collapsed", 1200);
        }

        void Snap(string dir, string name)
        {
            const double scale = 2;
            double wide = WinW * _zoom, high = WinH * _zoom;
            var host = new DrawingVisual();
            using (var dc = host.RenderOpen())
            {
                var bg = new LinearGradientBrush(Color.FromRgb(0x1E, 0x33, 0x36), Color.FromRgb(0x6A, 0x70, 0x74), 30);
                var all = new Rect(0, 0, wide, high);
                dc.DrawRectangle(bg, null, all);
                dc.DrawRectangle(new VisualBrush(_root)
                {
                    Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
                    Viewbox = all, ViewboxUnits = BrushMappingMode.Absolute,
                }, null, all);
            }
            var rtb = new RenderTargetBitmap((int)(wide * scale), (int)(high * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            rtb.Render(host);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = System.IO.File.Create(System.IO.Path.Combine(dir, name + ".png"));
            enc.Save(fs);
        }

        // ------------------------------------------------------------------ self-test

        /// <summary>Sends pointer events through the real hit testing and handlers, steps the frames by hand and
        /// writes what happened. The user's mouse is neither read nor moved.</summary>
        internal async void RunSelfTest(string file)
        {
            var log = new List<string>();
            Log.Off = true;
            try { await SelfTest(log); }
            catch (Exception ex) { log.Add("FAIL exception: " + ex); }
            int bad = log.Count(l => l.StartsWith("FAIL"));
            log.Add(bad == 0 ? "all " + log.Count + " checks passed" : bad + " FAILED");
            System.IO.File.WriteAllLines(file, log);
            Ptr.Test = null;
            Application.Current.Shutdown(bad == 0 ? 0 : 1);
        }

        async Task SelfTest(List<string> log)
        {
            await Task.Delay(200);
            _awake = true;   // the frames below are stepped by hand, the render loop stays off
            _testH = 800;
            Placement();
            _audio.TestOutputs = SampleOutputs();
            _audio.LoadSample(SampleApps);
            Spring.Reduced = false;
            _colCY.Snap(AnchorCenter());

            Point at = new Point(-100, -100);
            Ptr.Test = el => _root.TranslatePoint(at, el);
            void Run(int frames = 150) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); _root.UpdateLayout(); }
            UIElement Hit() => Ptr.Held ?? _root.InputHitTest(at) as UIElement;
            void Button(RoutedEvent ev) => Hit()?.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = ev });
            void Down(Point p) { at = p; _root.UpdateLayout(); Button(Mouse.MouseDownEvent); }
            void Move(Point p) { at = p; Hit()?.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseMoveEvent }); }
            void Up(Point p) { at = p; Button(Mouse.MouseUpEvent); }
            void Click(Point p) { Down(p); Up(p); Run(); }
            void Wheel(Point p, int delta) { at = p; _root.UpdateLayout(); Hit()?.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.MouseWheelEvent }); Run(); }
            void Scroll(Point p, int delta) { at = p; _root.UpdateLayout(); Hit()?.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent }); Run(); }
            void PressAndLeave(Point p) { Down(p); var q = new Point(p.X - 80, p.Y); Move(q); Up(q); Run(); }
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            // the look of an element at rest, under the pointer, pressed, released inside, when it loses the pointer while pressed, and after the pointer left; nothing is clicked
            static string Shade(Border b) => b.Background is SolidColorBrush s ? s.Color.ToString() : "";
            void LeftDown(UIElement el) => el.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            // what the eye sees of an icon, in another element's coordinates
            static Rect SeenIn(VectorIcon icon, Visual of) => icon.TransformToAncestor(of).TransformBounds(icon.Ink);
            string[] PressLooks(UIElement el, Border paint)
            {
                var looks = new List<string> { Shade(paint) };
                PointAt(el, true); looks.Add(Shade(paint));
                LeftDown(el); looks.Add(Shade(paint));
                Ptr.Held = null; el.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent }); looks.Add(Shade(paint));
                PointAt(el, false); looks.Add(Shade(paint));
                return looks.ToArray();
            }
            // in the dark theme #242424 and #292929; elsewhere a press looks like the pointer over it, as it always did
            string PressFaults(UIElement el, Border paint, SolidColorBrush lit, Func<SolidColorBrush> rest = null)
            {
                int before = Theme.Current;
                var faults = new List<string>();
                foreach (int look in new[] { 0, 2, 3 })
                {
                    Theme.Apply(look);
                    string still = rest == null ? Colors.Transparent.ToString() : rest().Color.ToString(), over = look == 0 && lit != Theme.Veil ? "#FF242424" : lit.Color.ToString();
                    var want = new[] { still, over, look != 0 ? over : lit == Theme.Veil ? "#14FFFFFF" : "#FF292929", still, still };
                    var got = PressLooks(el, paint);
                    if (!got.SequenceEqual(want)) faults.Add($"{look}: {string.Join(" ", got)}");
                }
                Theme.Apply(before);
                return string.Join(", ", faults);
            }
            bool Hand(Point p)   // the cursor at this place, as WPF finds it: the nearest one set from the element up
            {
                _root.UpdateLayout();
                for (var d = _root.InputHitTest(p) as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
                    if (d is FrameworkElement { Cursor: not null } el) return el.Cursor == Cursors.Hand;
                return false;
            }
            bool Near(double a, double b, double e = 0.006) => Math.Abs(a - b) < e;
            Point In(UIElement el, double x, double y) => el.TranslatePoint(new Point(x, y), _root);
            Point Center(FrameworkElement el) => In(el, el.ActualWidth / 2, el.ActualHeight / 2);
            double cx = Edge - Dim.ColW / 2;
            double ColBottom() => _colCY.Value + _colH.Value / 2;
            Point Foot(int k) => new Point(cx, k == 3 ? _colCY.Value - _colH.Value / 2 + _playerOff.Value : ColBottom() - ButtonUp(k));   // 3: the player
            Point RingAt(RingItem it) => new Point(cx, _colCY.Value - _colH.Value / 2 + it.Offset.Value);

            // the letters
            var faces = new[] { FontWeights.Normal, Ui.Strong, Ui.Medium }.Select(fw => new Typeface(Ui.Text, FontStyles.Normal, fw, FontStretches.Normal).TryGetGlyphTypeface(out var gf) ? gf : null).ToList();
            Check("the font comes with the program: Geist in three weights, with Cyrillic and the measures of the layout", faces.All(gf => gf != null && gf.FamilyNames.Values.Contains("Geist") && gf.CharacterToGlyphMap.ContainsKey('Ж') && gf.StyleSimulations == StyleSimulations.None)
                  && faces[1].Weight == FontWeights.Bold && Near(Ui.Text.Baseline, 0.952, 0.001) && Near(Ui.Text.LineSpacing, 1.193, 0.001));
            var files = faces.Select(gf => gf?.FontUri.ToString().Split('/')[^1].ToLowerInvariant()).ToList();
            Check("every weight has a file of its own: " + string.Join(" ", files), faces[2]?.Weight == FontWeights.Medium && files.SequenceEqual(new[] { "geist-regular.ttf", "geist-bold.ttf", "geist-medium.ttf" }));
            Check("letters keep the distances of the font, on every screen", TextOptions.GetTextFormattingMode(_hcTitle) == TextFormattingMode.Ideal && TextOptions.GetTextHintingMode(this) == TextHintingMode.Fixed);

            // the handle
            Point handle = new Point(Edge - 3, _colCY.Value), away = new Point(Edge - 300, _colCY.Value);
            async Task Hover(bool busy) { PollAt(handle, busy); await Task.Delay(200); PollAt(handle); }
            await Hover(true);
            Check("a pointer that drags something does not open the panel", !_expanded);
            await Hover(false);
            Check("nor does it once the button is released there", !_expanded);
            PollAt(away); PollAt(handle);
            Check("passing the handle does not open it", !_expanded);
            await Task.Delay(200); PollAt(handle);
            Check("resting on the handle opens it", _expanded);
            Collapse(); Run(300);
            at = handle; _root.UpdateLayout(); Button(Mouse.MouseDownEvent);
            Check("a click on the handle opens it at once", _expanded);
            Collapse(); Run(300);

            // the whole edge, in pixels of two monitors side by side
            Check("the edge opens nothing until it is asked to, also with older settings", !new AppSettings().EdgeOpens && !AppSettings.Parse("{\"LeftEdge\":true}", out _).EdgeOpens && AppSettings.Parse("{\"EdgeOpens\":true}", out _).EdgeOpens);
            _testMonitors = new List<(string, System.Drawing.Rectangle, bool)> { (@"\\.\DISPLAY1", new System.Drawing.Rectangle(-1920, 0, 1920, 1036), false), (@"\\.\DISPLAY2", new System.Drawing.Rectangle(0, 0, 1920, 1036), true) };
            foreach (bool edgeLeft in new[] { false, true })
            {
                string edgeSide = edgeLeft ? "left edge: " : "right edge: ";
                _settings.LeftEdge = edgeLeft; Placement(); Run(300);
                double edgeDpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
                int inner = edgeLeft ? 1 : -1, rim = edgeLeft ? 0 : 1919, high = (int)(200 * edgeDpi);
                bool pressedNow = false, coveredNow = false;
                void At(int x, int y) => PollScreen(new POINT { X = x, Y = y }, new Point(Edge - (edgeLeft ? x : 1920 - x) / edgeDpi, y / edgeDpi), () => pressedNow, () => coveredNow);
                async Task<bool> Rest(int x, int y, int ms = 350) { At(x, y); await Task.Delay(ms); At(x, y); return _expanded; }
                void Off() { At(rim + inner * 600, high); if (_expanded) Collapse(); Run(300); At(rim + inner * 600, high); }
                _settings.EdgeOpens = false;
                Check(edgeSide + "switched off, only the handle opens", !await Rest(rim, high)); Off();
                _settings.EdgeOpens = true;
                Check(edgeSide + "a short touch does not open", !await Rest(rim, high, 170)); Off();
                Check(edgeSide + "resting high above the handle opens the column", await Rest(rim, high) && _cardW.Value == 0); Off();
                Check(edgeSide + "so does the last pixel but one, not one further in", await Rest(rim + inner, high)); Off();
                Check(edgeSide + "nor a pixel beside the strip", !await Rest(rim + inner * (int)Math.Ceiling(3 * edgeDpi), high)); Off();
                Check(edgeSide + "the corner with the close button is left alone", !await Rest(rim, (int)(47 * edgeDpi)) && !_expanded); Off();
                Check(edgeSide + "below the corner it opens", await Rest(rim, (int)Math.Ceiling(48 * edgeDpi))); Off();
                Check(edgeSide + "a pixel of the next monitor does not count", !await Rest(rim - inner, high)); Off();
                pressedNow = true; await Rest(rim, high); pressedNow = false; bool draggedOpen = await Rest(rim, high);
                Check(edgeSide + "dragging along it opens nothing, nor letting go there", !draggedOpen); Off();
                Check(edgeSide + "after that it opens as usual", await Rest(rim, high)); Off();
                coveredNow = true; bool overGame = await Rest(rim, high); coveredNow = false;
                Check(edgeSide + "nothing opens over a game or a film", !overGame); Off();
                int peak = (int)Math.Ceiling(50 * edgeDpi);   // above the column, however long it is
                await Rest(rim, peak); await Task.Delay(700); At(rim, peak); await Task.Delay(500); At(rim, peak);
                bool stayed = _expanded;
                At(rim + inner * 150, peak + 10); await Task.Delay(700); At(rim + inner * 150, peak + 10); await Task.Delay(500); At(rim + inner * 150, peak + 10);
                Check(edgeSide + $"the column ({_colCY.Value - _colH.Value / 2:0}) waits for a pointer above it ({peak / edgeDpi:0}) at the edge and on the way", stayed && _expanded);
                At((int)(rim + inner * 30 * edgeDpi), (int)(_colCY.Value * edgeDpi)); Run(100);
                At(rim + inner * 700, high); await Task.Delay(500); At(rim + inner * 700, high);
                Check(edgeSide + "once it was reached, it folds as usual", !_expanded); Off();
                await Rest(rim, high); Collapse(); Run(300); bool twice = await Rest(rim, high); Off();
                Check(edgeSide + "folded by a key, it stays so until the pointer has been away", !twice && await Rest(rim, high)); Off();
            }
            _settings.EdgeOpens = _settings.LeftEdge = false; _testMonitors = null; Placement(); Run(300); handle = new Point(Edge - 3, _colCY.Value);
            _testGame = true; Button(Mouse.MouseDownEvent); await Hover(true);
            Check("in a game neither a click nor the pointer opens it", !_expanded);
            StartKeys(); Expand();
            Check("the keys open it in a game too", _expanded);
            Collapse(); Run(300); _testGame = null; PollAt(away);
            {
                var tv = new System.Drawing.Rectangle(0, 0, 1920, 1080); var overTv = System.Drawing.Rectangle.FromLTRB(-8, -8, 1928, 1088);
                const int plainStyle = unchecked((int)0x90000000), titledStyle = 0x10C00000, maxStyle = 0x11C00000;
                Check("full screen: a game without a caption, with one, and one that has the screen for itself",
                      Fullscreen(plainStyle, "Game", tv, tv, false) && Fullscreen(titledStyle, "Game", tv, tv, false) && Fullscreen(maxStyle, "Game", tv, tv, true));
                Check("not full screen: a maximised window, the desktop, a game on another screen or in a window",
                      !Fullscreen(maxStyle, "Notepad", overTv, tv, false) && !Fullscreen(plainStyle, "Progman", tv, tv, false) && !Fullscreen(plainStyle, "WorkerW", tv, tv, true)
                      && !Fullscreen(plainStyle, "Game", new System.Drawing.Rectangle(1920, 0, 1920, 1080), tv, true) && !Fullscreen(titledStyle, "Game", new System.Drawing.Rectangle(100, 100, 1280, 720), tv, false));
                var film = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Opacity = 0.01, ShowActivated = false, ShowInTaskbar = false, Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight };
                film.Show(); bool filmSeen = Fullscreen(new System.Windows.Interop.WindowInteropHelper(film).Handle, System.Windows.Forms.Screen.PrimaryScreen.Bounds, false); film.Close();
                Check("a real window over the whole screen is seen as such", filmSeen);
            }

            Expand();
            Run();
            AudioApp app = Sample(0), music = Sample(1), third = Sample(2);
            var ring = ItemOf(app);
            Check("the column: master, system sounds, microphone, three apps", LiveCount == 6 && Near(_colH.Value, ColumnHeight(6)) && _items[2].App.IsMic);
            _settings.ShowMic = false; SyncItems(); Run(600);
            Check("the microphone ring goes with its switch", LiveCount == 5 && _items.All(i => i.Removing || !i.App.IsMic));
            _settings.ShowMic = true; SyncItems(); Run(600);
            Check("and comes back", LiveCount == 6);
            _audio.Mic.Mute = false; RunHotkey("mic");
            Check("the microphone key mutes the microphone and says so", _audio.Mic.Mute && _osd.Visibility == Visibility.Visible && _osdName.Text == Loc.S("Микрофон выключен", "Microphone off"));
            RunHotkey("mic");
            Check("pressed again it is on", !_audio.Mic.Mute);
            string firstOut = _audio.OutputDevices().First(d => d.IsDefault).Id;
            RunHotkey("output");
            var outs = _audio.OutputDevices();
            Check("the output key moves to the next device", outs.First(d => d.IsDefault).Id != firstOut && outs.FindIndex(d => d.IsDefault) == (outs.FindIndex(d => d.Id == firstOut) + 1) % outs.Count && _osdName.Text == outs.First(d => d.IsDefault).Name);
            foreach (var d in outs) d.IsDefault = d.Id == firstOut;
            _audio.TestSwitchFails = true; RunHotkey("output");
            Check("a refused switch says so, not that there are no other outputs", _osdName.Text == Loc.S("Не удалось переключить выход", "Couldn’t switch the output") && outs.First(d => d.IsDefault).Id == firstOut);
            _audio.TestSwitchFails = false;
            _audio.TestListFails = true; RunHotkey("output");
            Check("outputs that cannot be listed are a failure, not \"no other outputs\"", _osdName.Text == Loc.S("Не удалось переключить выход", "Couldn’t switch the output"));
            _audio.TestListFails = false;
            var roles = new[] { "old", "old", "old" };
            bool threw = false;
            try { AudioService.SwitchRoles("new", role => roles[role], (id, role) => { if (id == "new" && role == 2) return unchecked((int)0x80070005); roles[role] = id; return 0; }); }
            catch (UnauthorizedAccessException) { threw = true; }
            Check("an output refused half way is taken back whole", threw && roles.All(x => x == "old"));
            Check("a process number used again is not taken for the old program", _audio.TestReusedPid(Environment.ProcessId, @"C:\Old\old.exe") == Environment.ProcessPath);
            _audio.TestOutputs = outs.Take(1).ToList(); RunHotkey("output");
            Check("with one output it says there are no others", _osdName.Text == Loc.S("Других выходов нет", "No other outputs"));
            _audio.TestOutputs = outs;

            // a volume that cannot be read is not silence
            float known = app.Volume;
            app.TestUnreadable = true;
            Check("an unreadable volume shows the last known one", Near(app.Volume, known));
            Ui.Shift = () => false;   // a key held by the user does not disturb the checks
            Wheel(RingAt(ring), 120);
            app.TestUnreadable = false;
            Check("and the wheel does not count from zero", Near(app.Volume, known));

            // the settings file
            var damagedFile = AppSettings.Parse("{\"ShowMic\":\"yes\",\"Pinned\":[\"a.exe\"],\"Theme\":2,\"Hotkeys\":{\"mic\":\"Win+Alt+B\"}}", out string damaged);
            Check("one bad value in the settings does not lose the others", damaged != null && damaged.StartsWith("ShowMic") && damagedFile.ShowMic && damagedFile.Theme == 2 && damagedFile.Pinned.Count == 1 && damagedFile.Hotkeys["mic"] == "Win+Alt+B");
            Check("a file that is not JSON gives the defaults", AppSettings.Parse("{\"Theme\":2,", out damaged).Theme == new AppSettings().Theme && damaged != null);
            Check("nor does a file that is not an object break the start", AppSettings.Parse("[1]", out damaged).Theme == new AppSettings().Theme && damaged != null);
            var newer = AppSettings.Parse("{\"Theme\":2,\"Scenes\":{\"night\":[1,2]}}", out damaged);
            Check("settings of a newer version survive saving", damaged == null && newer.ToJson().Contains("\"Scenes\"") && AppSettings.Parse(newer.ToJson(), out _).ToJson() == newer.ToJson());

            Check("the old place of the panel is dropped from the file", !AppSettings.Parse("{\"Position\":1}", out damaged).ToJson().Contains("Position") && damaged == null && Near(AnchorCenter(), 0.7 * WinH));

            // the command line
            Check("no arguments start the app", Program.ArgsError(new string[0]) == null);
            Check("a mode with its file is accepted", Program.ArgsError(new[] { "--self-test", "a.txt" }) == null && Program.ArgsError(new[] { "--notify-test" }) == null);
            Check("an unknown argument is an error", Program.ArgsError(new[] { "--selftest", "a.txt" }) != null);
            Check("a mode without its file is an error", Program.ArgsError(new[] { "--self-test" }) != null && Program.ArgsError(new[] { "--notify-test", "a.txt" }) != null);

            // rings
            Click(RingAt(ring));
            Check("click on a ring mutes it", app.Mute && ring.MuteShown == 1);
            {
                // the icon of an app only fades, a picture as well as the tile that stands in for it; the bell and the microphone are crossed out
                bool AtRest((bool Line, bool Cut, double Opacity) d) => !d.Line && !d.Cut && d.Opacity == 1;
                bool Faded((bool Line, bool Cut, double Opacity) d) => !d.Line && !d.Cut && Near(d.Opacity, 0.35, 0.001);
                bool CrossedOut((bool Line, bool Cut, double Opacity) d) => d.Line && d.Cut && Near(d.Opacity, 0.35, 0.001);
                void Turn(RingItem muteRing, bool off, Action<(bool Line, bool Cut, double Opacity)> each = null)
                {
                    muteRing.App.Mute = off;
                    for (int k = 0; k < 60; k++) { muteRing.Update(1 / 60.0); each?.Invoke(muteRing.IconDrawn); }
                }
                var pictureRing = new RingItem(new AudioApp { Key = "exe:p", PinKey = "p", Name = "p", Sample = true, Icon = app.Icon });
                var tileRing = new RingItem(new AudioApp { Key = "exe:t", PinKey = "t", Name = "t", Sample = true });
                foreach (var (what, appRing) in new[] { ("picture", pictureRing), ("tile", tileRing) })
                {
                    bool lineSeen = false;
                    Turn(appRing, true, d => lineSeen |= d.Line || d.Cut); var offDrawn = appRing.IconDrawn;
                    Turn(appRing, false, d => lineSeen |= d.Line || d.Cut);
                    Check($"muted: the {what} of an app fades and is not crossed out, on the way neither ({offDrawn})", (appRing.App.Icon != null) == (what == "picture") && Faded(offDrawn) && !lineSeen && AtRest(appRing.IconDrawn));
                }
                foreach (var signApp in new[] { _audio.Mic, _audio.AllApps.First(a => a.IsSystem) })
                {
                    var signRing = new RingItem(signApp); bool signWas = signApp.Mute;
                    Turn(signRing, true); var offDrawn = signRing.IconDrawn;
                    Turn(signRing, false); var onDrawn = signRing.IconDrawn; signApp.Mute = signWas;
                    Check($"muted: {(signApp.IsMic ? "the microphone" : "the bell")} fades and is crossed out ({offDrawn})", CrossedOut(offDrawn) && AtRest(onDrawn));
                }
            }
            Down(RingAt(ring)); Move(new Point(cx, at.Y - 16)); Up(at); Run();
            Check("drag up by 16 adds 10 % and unmutes", Near(app.Volume, 0.9) && !app.Mute);
            PressAndLeave(RingAt(ring));
            Check("leaving a ring sideways does not mute", !app.Mute && Near(app.Volume, 0.9));
            Wheel(RingAt(ring), 120);
            Check("wheel adds 1 %", Near(app.Volume, 0.91));

            for (int i = 0; i < 12; i++) Wheel(RingAt(ring), 10);
            Check("twelve small wheel events make one notch", Near(app.Volume, 0.92));
            app.Volume = 0.92f;

            // the card of an app
            PollAt(RingAt(ring)); Run();
            Check("pointing at a ring opens its card", _hovered == ring && Near(_cardW.Value, CardW, 0.1));
            Check("the slider is a plain line until the volume changes", !_hcSlider.ShowsValue);
            await PlainLine(Check);
            Wheel(RingAt(ring), 120);
            Check("the wheel over the ring shows the number on the knob", _hcSlider.ShowsValue && Near(_hcSlider.Value, app.Volume));
            Ui.Shift = () => true;
            double coarse = app.Volume;
            Wheel(RingAt(ring), -120); bool ringFine = Near(app.Volume, coarse - 0.05, 0.004);
            for (int i = 0; i < 12; i++) Wheel(RingAt(ring), -10);
            bool smallFine = Near(app.Volume, coarse - 0.1, 0.004);
            Wheel(Center(_hcSlider), -120);
            Check($"with Shift a notch is 5 %, over the ring and over its slider ({coarse:0.00} {app.Volume:0.00})", ringFine && smallFine && Near(app.Volume, coarse - 0.15, 0.004));
            Ui.Shift = () => false;
            Down(Center(_hcSlider));
            Check("press on the slider sets 50 %", Near(app.Volume, 0.5) && Ptr.Busy);
            Move(In(_hcSlider, -50, 10));
            Check("dragging past the end stops at 0", app.Volume == 0);
            Up(at); Run();
            Check("release ends the drag", !Ptr.Busy);

            // the menu grows out of the card: at every frame what is on the card stays inside its rounded corners
            bool cornersCut = true, restShown = true;
            int growing = 0;
            double closedH = _cardBottom.Value - _cardTop.Value;
            _menuOpen = true;
            for (int i = 0; i < 60; i++)
            {
                Frame(1 / 60.0);
                double cardH = _cardBottom.Value - _cardTop.Value, r = Math.Min(_cardR.Value, cardH / 2);
                if (cardH > closedH + 1) growing++;
                Rect card = _hc.Clip.Bounds;
                double left = card.Left, right = _hc.Width - 1, foot = card.Top + cardH;
                foreach (double y in new[] { card.Top + r * 0.2, foot - r * 0.2 }) cornersCut &= !_hc.Clip.FillContains(new Point(left + r * 0.2, y));
                restShown &= _hc.Clip.FillContains(new Point(left + r * 0.4, foot - r * 0.4)) && _hc.Clip.FillContains(new Point(right, foot - 1));
            }
            Check("the growing menu stays inside the round corners of the card", growing > 10 && cornersCut);
            Check("and nothing else of the card is cut off", growing > 10 && restShown);
            _menuOpen = false; Run();
            void RightClick(Point p) { at = p; _root.UpdateLayout(); foreach (var ev in new[] { Mouse.MouseDownEvent, Mouse.MouseUpEvent }) Hit()?.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right) { RoutedEvent = ev }); Run(); }
            Point More() => Center(_hcMore);
            Point Route() => In(_hcMenu, 40, MenuRowH / 2);
            Point Keep() => In(_hcMenu, 40, MenuRowH * 1.5 + 1);
            Point Heard() => In(_hcMenu, 40, MenuRowH * 2.5 + 2);
            Point Hide() => In(_hcMenu, 40, MenuRowH * 3.5 + 3);
            Click(More());
            Check("the dots unroll the actions below the slider", _menuOpen && _hcMenu.Opacity == 1 && Near(_cardBottom.Value - _cardTop.Value, HoverCardHeight(), 0.2) && Near(HoverCardHeight(), CardH - CardPadV + MenuTop + MenuH + MenuEnd, 0.2));
            PressAndLeave(Hide());
            Check("press, leave, release on hide does nothing", !_settings.IsHidden(app.PinKey) && _menuOpen);
            {
                // the chevron of the output row: folded, then unrolled, in both directions of the text
                string turnTongue = Loc.Lang; var turnSeen = new List<string>(); bool turnRight = true;
                foreach (string tongue in new[] { "ru", "ar" })
                {
                    SetLanguage(tongue);
                    foreach (bool unrolled in new[] { false, true })
                    {
                        if (_routeOpen != unrolled) ToggleRoutes();
                        Run(); UpdateLayout();
                        var c = SeenIn(_hcRouteChev, _hcRouteBtn); double turnEnd = _hcRouteBtn.ActualWidth - c.Right;
                        turnSeen.Add($"{c.Width:0.0}x{c.Height:0.0} {turnEnd:0.0}");
                        turnRight &= Near(c.Width, unrolled ? 10 : 6, 0.15) && Near(c.Height, unrolled ? 6 : 10, 0.15) && Near(turnEnd, MenuPadX, 0.15);
                        double tip = _hcRouteChev.TransformToAncestor(_root).Transform(new Point(8, 10)).X - _hcRouteChev.TransformToAncestor(_root).Transform(new Point(8, 6)).X;
                        turnRight &= unrolled ? Near(tip, 0, 0.1) : Loc.Rtl == tip < 0;
                    }
                }
                if (_routeOpen) ToggleRoutes(); SetLanguage(turnTongue); Run(); UpdateLayout();
                Check("the chevron of the output row: 6 by 10 aside, 10 by 6 down, its end stays in line with the switches " + string.Join(", ", turnSeen), turnRight);
            }
            foreach (bool gapsLeft in new[] { false, true })
                foreach (string gapsIn in new[] { "ru", "ar" })
                {
                    bool gapsWas = _settings.LeftEdge; string gapsLang = Loc.Lang;
                    _settings.LeftEdge = gapsLeft; Placement(); SetLanguage(gapsIn); Run(); UpdateLayout();
                    double Side(FrameworkElement el, double x) => el.TranslatePoint(new Point(x, 0), _root).X;
                    var lineEnds = new[] { Side(_hcHeardLine, 0), Side(_hcHeardLine, _hcHeardLine.ActualWidth) };
                    double lineY = In(_hcSlider, 0, _hcSlider.ActualHeight / 2).Y + 2;
                    // letters are drawn on whole pixels, their measured height is not whole: up to a pixel between the two
                    double Capital(TextBlock w) => In(w, 0, 0).Y + w.BaselineOffset;
                    var firstWord = (TextBlock)((Panel)_hcRouteBtn).Children[0];
                    double gapAbove = Capital(firstWord) - Ui.CapHeight(firstWord) - lineY, gapBelow = _cardBottom.Value - Capital(_hcHideText);
                    double gapRound = lineEnds.Min() - (Edge - Dim.ColW - _cardW.Value), gapStraight = Edge - Dim.ColW - lineEnds.Max();
                    Check($"the menu of a card, {gapsIn}, {(gapsLeft ? "left" : "right")} edge: 24 over it, under it and at the round side, 14 at the other ({gapAbove:0.0} {gapBelow:0.0} {gapRound:0.0} {gapStraight:0.0})",
                        Near(gapAbove, 24, 1) && Near(gapBelow, 24, 1) && Near(gapRound, 24, 0.3) && Near(gapStraight, 14, 0.3));
                    _settings.LeftEdge = gapsWas; Placement(); SetLanguage(gapsLang); Run(); UpdateLayout();
                }
            Click(Keep());
            Check("always show: the switch is on, the pin is shown, the actions stay", _settings.Pinned.SequenceEqual(new[] { app.PinKey }) && _hcPinSwitch.IsOn && _hcPinMark.Opacity == 1 && _menuOpen);
            Click(Keep());
            Check("the same row takes it back", _settings.Pinned.Count == 0 && !_hcPinSwitch.IsOn && _hcPinMark.Opacity == 0);
            bool heardOff = !_hcHeardSwitch.IsOn; Click(Heard()); bool heardOn = _hcHeardSwitch.IsOn && _settings.SoloHeard.Contains(app.PinKey) && _settings.Pinned.Count == 0;
            Click(Heard());
            Check("heard in solo: off for an app, the row switches it on and off", heardOff && heardOn && !_hcHeardSwitch.IsOn && !_settings.SoloHeard.Contains(app.PinKey) && _menuOpen);
            _audio.TestRoutes = new Dictionary<string, string>();
            Check("the output row: as in Windows", _hcRouteValue.Text == Loc.S("Системный", "Default"));
            double stoodTop = _cardTop.Value, stoodH = _cardBottom.Value - _cardTop.Value, rowAt = Route().Y, keepAt = Center(_hcKeep).Y;
            Click(Route()); Run(400); UpdateLayout();
            Check("the output row rolls the outputs down under itself, \"as in Windows\" first", _routeOpen && _menuOpen && !_deviceListOpen && _hcRoutes.Children.Count == _audio.OutputDevices().Count + 1
                  && In(_hcRoutes, 0, 0).Y >= Route().Y + MenuRowH / 2);
            Check("the outputs stand in the place of the other rows", !_hcKeep.IsVisible && !_hcHeard.IsVisible && !_hcHide.IsVisible && Near(_hcRouteFold.ActualHeight, RoutesH, 0.6)
                  && Near(In(_hcRouteFold, 0, _hcRouteFold.ActualHeight).Y, In(_hcMenu, 0, _hcMenu.ActualHeight).Y, 0.6));
            Check("nothing above them moves", Near(_cardTop.Value, stoodTop, 0.6) && Near(Route().Y, rowAt, 0.6));
            Check("so has the output row of a card", _hcRouteValue.Foreground == Theme.Value && _hcRouteChev.Brush == Theme.Text);
            string routeFaults = PressFaults(_outputNames[1].row, (Border)_outputNames[1].row, Theme.Veil), routeRowFaults = PressFaults(_hcRouteBtn, _hcRoute, Theme.Veil) + PressFaults(_hcHide.Child, _hcHide, Theme.Veil);
            Check("the outputs of an app and their row show a press " + routeFaults + routeRowFaults, routeFaults == "" && routeRowFaults == "");
            Check("their names begin where the title of the row does", Near(FromLeft(_outputNames[0].name), FromLeft(_hcMenu) + MenuPadX, 0.6));
            Click(Route()); Run(400);
            ToggleRoutes(); UpdateHoverCard(); Frame(1 / 60.0); Frame(1 / 60.0); Frame(1 / 60.0); double halfway = _hcRouteFold.Height; ToggleRoutes(); Run(400);
            Check($"they glide ({halfway:0})", halfway > 1 && halfway < RoutesH - 1);
            {
                var few = _audio.TestOutputs;
                _audio.TestOutputs = few.Concat(Enumerable.Range(1, 3).Select(k => new AudioService.OutputDevice { Id = "more" + k, Name = "More " + k })).ToList();
                Click(Route()); Run(400); UpdateLayout();
                var lastOut = (FrameworkElement)_hcRoutes.Children[^1];
                double lacks = (few.Count + 4) * DeviceRowH + RoutesPad + RoutesEnd - RestH;
                Check($"a list too long for the room under it ends with the column and scrolls, the card above it stays ({_cardTop.Value:0.0} {stoodTop:0.0}, {_routeScroll.ScrollableHeight:0.0})", Near(_cardTop.Value, stoodTop, 0.6) && _cardBottom.Value <= WinH - 9.9 && _routeScroll.ScrollableHeight > 1 && Near(_cardBottom.Value, ColBottom(), 0.6));
                double? shortH = _testH; _testH = 1000; Placement(); Run(400); UpdateLayout(); lastOut = (FrameworkElement)_hcRoutes.Children[^1];
                Check($"a long list: the card grows by what does not fit in the place of the other rows ({_cardBottom.Value - _cardTop.Value:0.0} {stoodH:0.0} {lacks:0.0} {_outMore:0.0} {_rowMore:0.0}, {In(lastOut, 0, lastOut.ActualHeight).Y + RoutesEnd - In(_hcMenu, 0, _hcMenu.ActualHeight).Y:0.0})", lacks > 0 && Near(_cardBottom.Value - _cardTop.Value, stoodH + lacks + (few.Count + 3) * _outMore, 0.6) && !_hcKeep.IsVisible
                      && Near(In(lastOut, 0, lastOut.ActualHeight).Y + RoutesEnd, In(_hcMenu, 0, _hcMenu.ActualHeight).Y, 1.1));
                Click(Center(lastOut)); Run(400);
                Check("its last device can be picked, the card is as before", !_routeOpen && _audio.TestRoutes.TryGetValue(_cardApp.Key, out var sentTo) && sentTo == "more3" && Near(_cardBottom.Value - _cardTop.Value, stoodH, 0.6));
                _testH = shortH; Placement(); Run(400);
                Click(Route()); Run(400);
                Click(Route()); Run(400);
                _audio.TestRoutes.Clear(); _routeKey = null; _audio.TestOutputs = few.Take(2).ToList(); Run();
                Click(Route()); Run(400); UpdateLayout();
                Check("a short list: no empty room under it", _routeOpen && _hcRoutes.Children.Count == 3 && !_hcKeep.IsVisible && Near(_cardBottom.Value - _cardTop.Value, stoodH - RestH + 3 * DeviceRowH + RoutesPad + RoutesEnd, 0.6));
                Click(Route()); Run(400);
                _audio.TestOutputs = few; Run();
            }
            Check("the same row rolls them up", !_routeOpen && _menuOpen && !_hcRouteFold.IsVisible && Near(Center(_hcKeep).Y, keepAt, 0.6) && Near(_cardBottom.Value - _cardTop.Value, stoodH, 0.6));
            Click(Route()); Run(400); UpdateLayout();
            string refused = Loc.S("Не удалось переключить выход", "Couldn’t switch the output");
            _said = null; ShowOsd(IconKind.AppTile, null, "Spotify", "45"); string withValue = _said; SayOutputRefused();
            Check("a screen reader is told what the plate shows", withValue == "Spotify, 45" && _said == refused);
            _audio.TestSwitchFails = true; _osdName.Text = "";
            Click(Center((FrameworkElement)_hcRoutes.Children[2]));
            Check("a device refused for an app: it says so, the list stays", _osdName.Text == refused && _routeOpen && _audio.TestRoutes.Count == 0);
            Check("the message does not cover the card", Canvas.GetTop(_osd) >= _cardBottom.Value || Canvas.GetTop(_osd) + _osd.DesiredSize.Height <= _cardTop.Value);
            _osdName.Text = "";
            Check("a refused default output says so (card and tray)", !SwitchOutput(outs.First(d => !d.IsDefault).Id).Result && _osdName.Text == refused);
            _audio.TestSwitchFails = false;
            // Windows is slow to change the device: the pointer is free at once
            SetHovered(_items[0]); Run(); double listTop = _cardTop.Value; ToggleDeviceList(); bool listStays = true; for (int i = 0; i < 60; i++) { Frame(1 / 60.0); listStays &= Near(_cardTop.Value, listTop, 0.2); }
            Check("the list of outputs opens downwards, at no moment does the card above it move", listStays && _cardBottom.Value > listTop + CardH + 1); Run();
            string outFaults = PressFaults(_outputNames[0].row, (Border)_outputNames[0].row, Theme.Veil);
            Check("the outputs under the name of the main volume show a press, elsewhere they keep their colour " + outFaults, outFaults == "");
            var asked = new System.Collections.Concurrent.ConcurrentQueue<string>();
            _audio.TestSwitch = id => { System.Threading.Thread.Sleep(400); asked.Enqueue(id); return id != "no"; };
            at = Center((FrameworkElement)_hcDevices.Children[1]); _root.UpdateLayout();
            Button(Mouse.MouseDownEvent);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Button(Mouse.MouseUpEvent);
            Check("a click on an output does not wait for Windows, the list closes", clock.ElapsedMilliseconds < 150 && !_deviceListOpen && asked.IsEmpty);
            _osdName.Text = "";
            bool last = await SwitchOutput("no");
            Check("switches run one after another, a late refusal is told", !last && asked.SequenceEqual(new[] { outs[1].Id, "no" }) && _osdName.Text == refused);
            _audio.TestSwitch = null;
            SetHovered(ring); Run(); Click(More()); Click(Route()); Run(400); UpdateLayout();
            var target = _audio.OutputDevices().First(d => !d.IsDefault);
            Click(Center((FrameworkElement)_hcRoutes.Children[2])); Run(400);
            Check("picking a device sends only this app there", _audio.TestRoutes.TryGetValue(app.Key, out var routed) && routed == _audio.OutputDevices()[1].Id && _audio.OutputDevices().First(d => d.IsDefault).Id == firstOut && !_routeOpen && _menuOpen);
            Check("the row shows the device of the app", _hcRouteValue.Text == _audio.OutputDevices()[1].Name);
            Click(Route()); Run(400); UpdateLayout(); Click(Center((FrameworkElement)_hcRoutes.Children[0])); Run(400);
            Check("\"as in Windows\" sends it back", !_audio.TestRoutes.ContainsKey(app.Key));
            Click(More());
            Check("the dots roll the actions up", !_menuOpen && _hcMenu.Visibility == Visibility.Collapsed && Near(_cardBottom.Value - _cardTop.Value, CardH, 0.2));
            RightClick(RingAt(ring));
            Check("right click on a ring opens the actions, it does not mute", _menuOpen && _hovered == ring && !app.Mute);
            PollAt(RingAt(_items[0])); Run();
            RightClick(RingAt(_items[0]));
            Check("the main volume has no actions", !_menuOpen);
            PollAt(RingAt(ring)); Run();
            RightClick(RingAt(ring));
            Check("the menu of a card: a hand over the switch and over hide, not over the row of the switch", !Hand(Keep()) && Hand(Center(_hcPinSwitch)) && Hand(Hide()));
            PointAt((FrameworkElement)_hcHide.Child, true); bool gone = _hcHeardLine.Opacity == 0;
            PointAt((FrameworkElement)_hcHide.Child, false);
            Check("the menu of a card: no separator beside the row under the pointer", gone && _hcHeardLine.Opacity == 1);
            Click(Hide());
            double tall = _cardBottom.Value - _cardTop.Value;
            Check("hide: the same row offers to take it back, the card keeps its size", _settings.IsHidden(app.PinKey) && _menuOpen && _hcUndoText.Opacity == 1 && _hcHideText.Opacity == 0 && _hcSlider.Opacity == 0 && Near(tall, HoverCardHeight(), 0.2) && tall > CardH + MenuH - CardPadV);
            Click(at);
            Check("the second half of a double click does not", _settings.IsHidden(app.PinKey));
            SyncItems(); PollAt(at); Run();
            Check("the app stays while the pointer is on its card", !ring.Removing && _hovered == ring);
            Click(Keep());
            Check("the switch is off meanwhile", _settings.Pinned.Count == 0);
            _graceUntil = DateTime.MinValue;
            _hiddenAt = DateTime.Now.AddMinutes(-5); SyncItems();
            PollAt(Hide()); await Task.Delay(600); PollAt(Center(_hcSlider)); Run();
            Check("for as long as it likes", _expanded && _hovered == ring);
            Click(Hide());
            Check("undo by a click at the same place", !_settings.IsHidden(app.PinKey) && _hcSlider.Opacity == 1 && _hcUndoText.Opacity == 0 && _menuOpen && _hiddenAt == null);
            Click(Hide());
            PollAt(RingAt(ring)); Run();
            Check("the pointer moves on to the column: the hidden app leaves it", _expanded && ItemOf(app) == null && _hovered?.App != app);
            _settings.Hidden.Clear(); SyncItems(); Run(); ring = ItemOf(app);
            PollAt(RingAt(ring)); Run(); Click(More()); Click(Hide());
            var far = new Point(Edge - 700, _colCY.Value);   // the card with its menu is tall: well past it
            PollAt(far); await Task.Delay(600); PollAt(far); Run();
            Check("the pointer leaves the panel: it folds, the app is hidden", !_expanded && ItemOf(app) == null && _settings.IsHidden(app.PinKey));
            Expand(); Run();
            SetHovered(_items[0]); Run();
            Click(In(_hcTitleBtn, 20, 8));
            Check("the title of the main volume opens the output devices", _deviceListOpen);
            PollAt(Foot(0)); Run();
            Check("the gear only closes the card", _cardW.Value == 0 && !PanelOpen);

            // settings
            PressAndLeave(Foot(0));
            Check("press, leave, release on the gear does nothing", !PanelOpen);
            Click(Foot(0));
            Check("the gear opens settings in its corner", _big == Big.Settings && Near(_cardW.Value, SettingsTotalW - Dim.ColW, 0.1) && Near(_cardBottom.Value, ColBottom(), 0.2));
            IEnumerable<T> Parts<T>(DependencyObject d) where T : DependencyObject => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(k => VisualTreeHelper.GetChild(d, k)).SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(Parts<T>(c)));
            _testH = 820; Placement(); Run(300); UpdateLayout();   // as high as a screen of 1080 at 125 %
            Check($"the settings show their whole column ({_sideView.ExtentHeight:0.#} in {_sideView.ViewportHeight:0.#}, {Loc.Lang})", _sideView.ScrollableHeight < 0.5);
            _testH = 800; Placement(); Run(300); UpdateLayout();
            Point SectionAt(FrameworkElement page) => Center(_sections.First(s => s.Page == page).Row);
            Check("eleven sections in the column, two of its groups have names, one section is open", Parts<ABorder>(_side).Count(b => b.IsVisible) == 11 && _sections.Count == 11 && _sideCaptions.Count == 2 && _sideCaptions.All(c => c.IsVisible) && _pages.Children.OfType<FrameworkElement>().Count(p => p.IsVisible) == 1);
            Point Row(string ru, string en) => Center(Parts<ABorder>(_pages).First(b => b.IsVisible && Access.Of(b).Name?.Invoke().StartsWith(Loc.S(ru, en)) == true));
            Click(SectionAt(_aboutPage)); await Task.Delay(SectionMs); Run(); UpdateLayout();
            var shownRow = Parts<ABorder>(_aboutPage).First(b => b.IsVisible && Access.Of(b).Name().StartsWith(Loc.S("Политика конфиденциальности", "Privacy policy")));
            int webOpened = 0; var wasWeb = OpenWeb; OpenWeb = _ => webOpened++;
            var lookRows = ((StackPanel)shownRow.Parent).Children; int lookAt = lookRows.IndexOf(shownRow); UIElement lookOver = lookRows[lookAt - 1], firstLine = lookRows[lookAt + 1];
            PointAt(shownRow, true); bool lineGone = firstLine.Opacity == 0 && lookOver.Opacity == 0 && shownRow.CornerRadius.TopLeft == 0 && shownRow.CornerRadius.BottomLeft == 0;
            PointAt(shownRow, false);
            Check("a lit row of a group hides the lines over and below it", lineGone && firstLine.Opacity == 1 && lookOver.Opacity == 1);
            {
                string rowFaults = PressFaults(shownRow, shownRow, Theme.CellHover);
                Check("a settings row is lit under the pointer, darker lit while pressed in the dark theme only " + rowFaults, rowFaults == "");
                int wasLook = Theme.Current; Theme.Apply(0);
                PointAt(shownRow, true); Down(Center(shownRow)); string heldRow = Shade(shownRow);
                at = new Point(-100, -100); shownRow.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseMoveEvent });
                string dragged = Shade(shownRow); bool linesBack = firstLine.Opacity == 1;
                Button(Mouse.MouseUpEvent); string outside = Shade(shownRow); PointAt(shownRow, false);
                Check($"a press dragged off a row lets it go dark and opens nothing ({heldRow} {dragged} {outside})", heldRow == "#FF292929" && dragged == "#00FFFFFF" && linesBack && outside == "#00FFFFFF" && webOpened == 0);
                PointAt(shownRow, true); Down(Center(shownRow)); string pressedRow = Shade(shownRow); Up(at); string releasedRow = Shade(shownRow);
                PointAt(shownRow, false); string leftRow = Shade(shownRow);
                Check($"press, release and leave on a settings row ({pressedRow} {releasedRow} {leftRow})", pressedRow == "#FF292929" && releasedRow == "#FF242424" && leftRow == "#00FFFFFF" && webOpened == 1);
                OpenWeb = wasWeb; Theme.Apply(wasLook); Run(); UpdateLayout();
                var listRows = new[] { _themePage, _langPage, _keysPage, _alertsPage, _playerPage }.SelectMany(p => Inside(p).OfType<ABorder>()).Where(b => Access.Of(b)?.Press != null).ToList();
                string listFaults = string.Join("; ", listRows.Select(b => PressFaults(b, b, Theme.CellHover)).Where(f => f != "").Take(3));
                Check($"so are the {listRows.Count} rows of the theme, the languages, the keys, the player and the sample " + listFaults, listRows.Count >= 20 && listFaults == "");
                bool usable = false; var deadSeen = new List<Lighting>(); var deadRow = new ABorder();
                Ui.Click(deadRow, () => { }, Ui.Lights(deadRow, deadSeen.Add, () => usable));
                PressLooks(deadRow, deadRow); bool deadStill = deadSeen.All(l => l == Lighting.Rest);
                usable = true; PressLooks(deadRow, deadRow);
                Check("a disabled row does not react to the pointer or a press, once it can be used it does", deadStill && deadSeen.Contains(Lighting.Hover) && deadSeen.Contains(Lighting.Pressed));
                // the values and the chevrons of the rows
                static VectorIcon SignIn(ABorder row) => ((Grid)row.Child).Children.OfType<VectorIcon>().Single();
                static TextBlock ValueIn(ABorder row) => ((Grid)row.Child).Children.OfType<TextBlock>().Last();
                var pageRows = ((StackPanel)shownRow.Parent).Children.OfType<ABorder>().ToList();
                bool strong = pageRows.All(r => SignIn(r).Brush == Theme.Text && SignIn(r).Opacity == 1 && ValueIn(r).Foreground == Theme.Value);
                PointAt(shownRow, true); strong &= SignIn(shownRow).Brush == Theme.Text; PointAt(shownRow, false);
                Check("the rows of the settings have the color of values and signs as strong as their titles", pageRows.Count == 3 && strong);
                // frames: corners and the space between them
                static bool Round(CornerRadius c, double top, double end) => c.TopLeft == top && c.TopRight == top && c.BottomLeft == end && c.BottomRight == end;
                var cornerRows = new[] { _themePage, _keysPage, _placePage, _playerPage }.SelectMany(p => Inside(p).OfType<StackPanel>()).Select(p => p.Children.OfType<ABorder>().ToList()).Where(l => l.Count > 1).ToList();
                bool corners = cornerRows.Count >= 4 && cornerRows.All(l => Round(l[0].CornerRadius, 14, 0) && Round(l[^1].CornerRadius, 0, 14) && l.All(b => Access.Of(b).Radius == 14));
                var frameList = _sections.Select(s => s.Page).SelectMany(p => Inside(p).OfType<Border>()).Where(b => b.Background == Theme.Cell).ToList();
                Check($"the {frameList.Count} frames of the settings have corners of 14, their first and last rows and the focus too", corners && frameList.Count >= 12 && frameList.All(b => Round(b.CornerRadius, 14, 14)));
                List<TextBlock> TitlesOf(FrameworkElement page) => page is Border { Child: ScrollViewer { Content: StackPanel all } } ? all.Children.OfType<TextBlock>().Where(t => t.FontWeight == FontWeights.Medium).ToList() : new List<TextBlock>();
                var blockWords = _sections.SelectMany(s => TitlesOf(s.Page)).ToList(); var papersWord = TitlesOf(_aboutPage).Single();
                var wordOfRow = Parts<TextBlock>(shownRow).First();
                Check("the titles of blocks: 15 Medium in the color of the text, in line with the words in the frames", blockWords.Count == 4 && blockWords.All(t => t.FontSize == 15 && t.FontWeight == FontWeights.Medium && t.LineHeight == 20 && t.Foreground == Theme.Text && t.FontFamily == Ui.Text && t.Margin.Left == CellPadX)
                      && Near(papersWord.TranslatePoint(new Point(), _root).X, wordOfRow.TranslatePoint(new Point(), _root).X, 0.1));
                var gapFaults = new List<string>(); int directGaps = 0, afterWords = 0;
                foreach (var pageOf in _sections.Select(s => s.Page).Where(p => p != _updatePage))
                {
                    OpenSection(pageOf, false);
                    Run(); UpdateLayout();
                    var titlesOf = TitlesOf(pageOf);
                    var parts = Inside(pageOf).OfType<FrameworkElement>().Where(e => e.IsVisible && (e is Border { Background: var fill } && fill == Theme.Cell || e is TextBlock { FontSize: Ui.FsFootnote } note && note.Margin.Top == FooterTop || titlesOf.Contains(e)))
                        .Select(e => (e, top: e.TranslatePoint(new Point(), _root).Y)).OrderBy(x => x.top).ToList();
                    if (!Near(parts[0].top, _cardTop.Value + Dim.PanelBody, 0.1)) gapFaults.Add($"{_at.En} begins at {parts[0].top - _cardTop.Value:0.0}");
                    foreach (var (upper, lower) in parts.Zip(parts.Skip(1)))
                    {
                        double space = lower.top - upper.top - upper.e.ActualHeight; bool direct = upper.e is Border;
                        if (titlesOf.Contains(lower.e)) { if (!Near(space, 24, 0.1)) gapFaults.Add($"{_at.En} over the title {space:0.0}"); continue; }
                        if (lower.e is not Border) { if (direct && !Near(space, FooterTop, 0.1)) gapFaults.Add($"{_at.En} caption {space:0.0}"); continue; }
                        if (direct) directGaps++; else afterWords++;
                        if (!Near(space, direct ? 8 : titlesOf.Contains(upper.e) ? 8 : FooterBottom + 16, 0.1)) gapFaults.Add($"{_at.En} {space:0.0}");
                    }
                }
                Check($"frames that follow one another are 8 apart ({directGaps}), a caption is {FooterBottom + 16} from the next one ({afterWords}) " + string.Join(", ", gapFaults), gapFaults.Count == 0 && directGaps >= 5 && afterWords >= 2);
                Check($"the settings are 712 high and 680 wide ({SettingsH}, {SettingsTotalW})", SettingsH == 712 && SettingsTotalW == 680);
            }
            Click(SectionAt(_playerPage)); await Task.Delay(SectionMs); Run();
            Check("the player has a section: shown or not, itself or one of two browsers, a switch, three explanations", _page == _playerPage && Parts<Toggle>(_playerPage).Count() == 3 && Parts<ABorder>(_browserHost).Count() == 3
                && ScrollOf(_playerPage).ScrollableHeight < 0.5);
            Click(Row("Microsoft Edge", "Microsoft Edge")); bool edgeGiven = _settings.PlayerApp == "msedge.exe"; Click(Row("Авто", "Auto"));
            Check("a click gives the player to a browser, another one takes it back", edgeGiven && _settings.PlayerApp == "");
            Toggle SwitchOf(FrameworkElement page, string ru, string en) => Inside(page).OfType<AGrid>().Where(g => g.Children.OfType<TextBlock>().Any(b => b.Text == Loc.S(ru, en))).SelectMany(g => g.Children.OfType<Toggle>()).Single();
            IEnumerable<DependencyObject> Inside(DependencyObject d) => LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>().SelectMany(c => new[] { c }.Concat(Inside(c)));   // also of a page not opened yet
            Toggle inPlayer = SwitchOf(_playerPage, "Отображать плеер", "Show player"), shows = SwitchOf(_buttonsPage, "Плеер", "Player");
            bool hidAtFirst = inPlayer.IsOn && shows.IsOn && _settings.ShowPlayer;
            Check("the switch that shows the player is the first on its page", Center(inPlayer).Y < Center(Parts<ABorder>(_browserHost).First()).Y);
            Click(Center(inPlayer)); bool hidNow = !inPlayer.IsOn && !shows.IsOn && !_settings.ShowPlayer;
            OpenSection(_buttonsPage, false); Run(); UpdateLayout();
            Click(Center(shows)); bool shownNow = inPlayer.IsOn && shows.IsOn && _settings.ShowPlayer;
            Check("hiding the player and showing its button are one setting", hidAtFirst && hidNow && shownNow);
            Click(SectionAt(_alertsPage)); await Task.Delay(SectionMs); Run();
            Check("the notifications have a section: three switches and a sample", _page == _alertsPage && Parts<Toggle>(_alertsPage).Count() == 3 && Parts<ABorder>(_alertsPage).Count() == 1);
            OpenSection(_langPage, false); OpenLanguages(true, false); Run(); UpdateLayout();
            Check("all languages fit without scrolling", _langFold.ActualHeight == LanguagesH && ScrollOf(_langPage).ScrollableHeight < 0.5);
            Click(SectionAt(_buttonsPage)); await Task.Delay(SectionMs); Run();   // the sections change in real time
            TextBlock CountOf() => Parts<TextBlock>(_hiddenNav).Last();
            Check("the buttons have a section of their own, the hidden apps are one row in it with their number", _page == _buttonsPage && _title.Text == Loc.S("Панель", "Panel") && Parts<ABorder>(_buttonsPage).Single(b => b.IsVisible) == _hiddenNav && Parts<TextBlock>(_hiddenNav).First().Text == Loc.S("Скрытые приложения", "Hidden apps")
                && _settings.Hidden.Count > 0 && CountOf().Text == _settings.Hidden.Count.ToString() && CountOf().Foreground == Theme.Value && Hand(Center(_hiddenNav)));
            var switches = Parts<Toggle>(_root).Where(t => t.IsVisible && !_hcMenu.IsAncestorOf(t)).ToList();
            var view = new Rect(_buttonsPage.TranslatePoint(new Point(), _root), _buttonsPage.RenderSize);
            var seen = switches.Where(t => view.Contains(Center(t))).ToList();   // the list scrolls: the lower ones are out of sight
            Check("settings: a hand over the switches, not over their rows", switches.Count == 7 && seen.Count == 7 && seen.All(t => Hand(Center(t)) && !Hand(new Point(Center(t).X - 60, Center(t).Y))));
            double settingsWas = PanelH;
            {
                // three ways back, one of them leads on
                async Task Turned() { await Task.Delay(SectionMs); Run(); UpdateLayout(); }
                bool ListOpen() => _inHidden && _page == _hiddenPage && _at.Page == _buttonsPage && _title.Text == Loc.S("Скрытые приложения", "Hidden apps") && _title.Opacity == 1 && _hiddenPage.Opacity == 1 && _back.IsVisible && _back.Opacity == 1 && !_buttonsPage.IsVisible && PanelH == settingsWas;
                bool Out() => !_inHidden && _page == _buttonsPage && _title.Text == Loc.S("Панель", "Panel") && _title.Margin.Left == 0 && !_hiddenPage.IsVisible && !_back.IsVisible && _buttonsPage.Opacity == 1 && PanelH == settingsWas && PanelOpen;
                Click(Center(_hiddenNav)); await Turned();
                Check("a click opens the hidden apps in place of the section, under their own name", ListOpen() && _hiddenRows.Select(r => r.App.Key).SequenceEqual(_settings.Hidden.Select(h => h.Key)) && _hiddenRows.All(r => r.Appear.Value == 1) && _hiddenNote.IsVisible);
                Rect BoxOf(FrameworkElement el) => el.TransformToAncestor(_root).TransformBounds(new Rect(el.RenderSize));
                Rect backBox = BoxOf(_back), cellBox = BoxOf(_hiddenCell), titleBox = BoxOf(_title);
                Check($"the way back: a circle of 28 in line with the frame, 10 before the title ({titleBox.Left - backBox.Right:0.0})", backBox.Width == 28 && backBox.Height == 28 && Near(backBox.Left, cellBox.Left, 0.1) && Near(titleBox.Left - backBox.Right, 10, 0.1) && Near(backBox.Top + 14, titleBox.Top + titleBox.Height / 2, 1.1) && Hand(Center(_back)));
                Click(Center(_back)); await Turned(); bool byButton = Out();
                Click(Center(_hiddenNav)); await Turned(); Click(SectionAt(_buttonsPage)); await Turned(); bool byColumn = Out();
                Click(Center(_hiddenNav)); await Turned(); OnKey(Key.Escape); await Turned(); bool byEsc = Out() && _focus == _hiddenNav;
                Check($"back with the button, with Esc and with a click on the section ({byButton} {byEsc} {byColumn})", byButton && byEsc && byColumn);
                OnKey(Key.Enter); await Turned(); bool onApp = ListOpen() && _focus == _hiddenRows[0].Root;
                OnKey(Key.Tab, shift: true); Run(); bool onBack = _focus == _back; OnKey(Key.Enter); await Turned();
                Check($"the keyboard: Enter opens them, on the first app; the button is before it; back on the row ({onApp} {onBack})", onApp && onBack && Out() && _focus == _hiddenNav);
                EndKeys();
                Click(Center(_hiddenNav)); await Turned(); Click(SectionAt(_themePage)); await Turned(); bool leads = _page == _themePage && !_hiddenPage.IsVisible && !_back.IsVisible;
                Click(SectionAt(_buttonsPage)); await Turned(); leads &= Out();
                Click(Center(_hiddenNav)); await Turned(); OpenPanel(Big.None); Run(); OpenPanel(Big.Settings); Run(); UpdateLayout();
                Check("another section is one click away, and the settings open on the section, not on the list", leads && Out());
                Click(Center(_hiddenNav)); await Turned();
            }
            foreach (string k in new[] { "b", "c" }) _settings.Hidden.Add(new HiddenApp { Key = k, Name = k });
            ResetHidden(); Run(); UpdateLayout();
            bool Lines(params double[] want) => _hiddenRows.Select(r => Math.Round(r.LineOpacity, 2)).SequenceEqual(want);
            bool plain = Lines(0, 1, 1);
            PointAt(_hiddenRows[1].Root, true); Run();
            bool lit = Lines(0, 0, 0);
            PointAt(_hiddenRows[1].Root, false); PointAt(_hiddenRows[0].Root, true); Run();
            Check("hidden apps: no separators beside the row under the pointer", plain && lit && Lines(0, 0, 1));
            PointAt(_hiddenRows[0].Root, false); Run();
            Check("they are back when it leaves", Lines(0, 1, 1));
            string hiddenFaults = PressFaults(_hiddenRows[0].Root, _hiddenRows[0].Highlight, Theme.CellHover, () => Theme.CellHover); Run();
            Check("a hidden app is lit the same way, pressed too " + hiddenFaults, hiddenFaults == "" && Lines(0, 1, 1));
            double second = Center(_hiddenRows[1].Root).Y;
            Click(Center(_hiddenRows[1].Root));
            Check("the rows close up behind a restored app", _settings.Hidden.Select(h => h.Key).SequenceEqual(new[] { app.PinKey, "c" }) && Near(Center(_hiddenRows[1].Root).Y, second, 0.6) && _inHidden && CountOf().Text == "2");
            Click(Center(_hiddenRows[1].Root)); Click(Center(_hiddenRows[0].Root));
            UpdateLayout();
            Check("without hidden apps the list stays and says so", _settings.Hidden.Count == 0 && _hiddenRows.Count == 0 && _inHidden && _hiddenNone.IsVisible && _hiddenNone.Opacity == 1 && !_hiddenNote.IsVisible && Near(_hiddenCell.ActualHeight, CellRowH));
            {
                Click(Center(_back)); await Task.Delay(SectionMs); Run(); UpdateLayout();
                bool idle = !_inHidden && CountOf().Text == Loc.S("Нет", "None") && !Hand(Center(_hiddenNav)) && !Access.Of(_hiddenNav).Enabled() && !Parts<VectorIcon>(_hiddenNav).Any(v => v.IsVisible);
                PointAt(_hiddenNav, true); bool dark = Shade(_hiddenNav) == "#00FFFFFF"; PointAt(_hiddenNav, false);
                Click(Center(_hiddenNav)); await Task.Delay(SectionMs); Run();
                Check($"without hidden apps the row says None and is not pressed ({idle} {dark})", idle && dark && !_inHidden);
                OpenHidden(true, false); Run(); UpdateLayout();
            }
            var hiddenBad = new List<string>();
            void HideMany(int count)
            {
                _settings.Hidden.Clear();
                for (int k = 0; k < count; k++) _settings.Hidden.Add(new HiddenApp { Key = "h" + k, Name = "h" + k });
                ResetHidden(); Run(); UpdateLayout();
            }
            // where a row stands in the list, from the top of what is seen
            double RowTop(int k) => _hiddenRows[k].Root.TranslatePoint(new Point(), _hiddenCell).Y;
            for (int many = 1; many <= 20; many++)
            {
                HideMany(many);
                double frameH = _hiddenCell.ActualHeight, needsH = many * HiddenRowH - 1;
                bool allSeen = Near(frameH, needsH, 0.6), halfSeen = Near((frameH - CellRowH / 2) % HiddenRowH, 0, 0.6);
                if (!(needsH <= HiddenRoom() ? allSeen : halfSeen) || PanelH != settingsWas) hiddenBad.Add($"{many}: {frameH:0.0}");
            }
            Check($"the hidden apps: all of them or half of the next one, the window stays {settingsWas:0} high " + string.Join(", ", hiddenBad), hiddenBad.Count == 0);
            int wholeRows = HiddenWhole;
            Check($"{wholeRows} hidden apps and half of the next one in the window of {SettingsH}, no scrollbar", SettingsH == 712 && Near(_hiddenCell.ActualHeight, wholeRows * HiddenRowH + CellRowH / 2, 0.6) && _hiddenView.VerticalScrollBarVisibility == ScrollBarVisibility.Hidden
                && !Parts<System.Windows.Controls.Primitives.ScrollBar>(_hiddenPage).Any(b => b.IsVisible) && HiddenRoom() >= _hiddenCell.ActualHeight - 0.1 && wholeRows == 11);
            Point overList = Center(_hiddenCell);
            Scroll(overList, -120); Run(); UpdateLayout();
            Check("a notch of the wheel is one row, half of one is seen again", _hiddenTop == 1 && Near(RowTop(1), -1, 1.1) && Near(_hiddenCell.ActualHeight - RowTop(1 + wholeRows), CellRowH / 2 + 1, 1.1));
            for (int k = 0; k < 4; k++) Scroll(overList, -30); Run(); UpdateLayout();
            Check("so are four quarters of it from a touchpad", _hiddenTop == 2);
            for (int k = 0; k < 20; k++) Scroll(overList, -120); Run(); UpdateLayout();
            Check("at the end the last row is whole", Near(RowTop(19) + HiddenRowH, _hiddenCell.ActualHeight, 0.6) && Near(_hiddenView.VerticalOffset, _hiddenView.ScrollableHeight, 0.6));
            Click(Center(_hiddenRows[18].Root)); UpdateLayout();
            Check("restoring one there keeps the end in sight", _hiddenRows.Count == 19 && !_settings.IsHidden("h18") && Near(RowTop(18) + HiddenRowH, _hiddenCell.ActualHeight, 0.6));
            _hiddenRows[0].Root.BringIntoView(); Run(); UpdateLayout(); bool firstSeen = Near(RowTop(0), -1, 1.1);
            _hiddenRows[wholeRows].Root.BringIntoView(); Run(); UpdateLayout();
            Check("the keyboard brings a row whole into sight", firstSeen && RowTop(wholeRows) + HiddenRowH <= _hiddenCell.ActualHeight + 0.6);
            _hiddenRows[1].Leave(); Frame(0.05); double slidOut = ((TranslateTransform)((Grid)_hiddenRows[1].Root.Children[2]).RenderTransform).X;
            Check($"a restored app slides out, no icon has a motion of its own ({slidOut:0})", slidOut > 48 && _hiddenRows.All(r => ((Grid)r.Root.Children[2]).Children[0].RenderTransform == Transform.Identity));
            Run(); HideMany(0);
            Click(SectionAt(_themePage)); await Task.Delay(SectionMs); Run();
            Check("one click leads from there to any other section", _page == _themePage && _title.Text == Loc.S("Тема", "Theme") && _themePage.IsHitTestVisible && !_buttonsPage.IsVisible);
            Click(Foot(0));
            Check("settings close, the app is back", !PanelOpen && ItemOf(app) != null && _cardW.Value == 0);
            var oldQuiet = AppSettings.Parse("{\"Theme\":2,\"QuietStart\":true,\"KnownApps\":[\"a.exe\"],\"DiscordVoices\":true}", out string quietHurt);
            Check("a settings file with the former quiet start opens, the rest of it stays", quietHurt == null && oldQuiet.Theme == 2 && oldQuiet.DiscordVoices && oldQuiet.Unknown.Count == 2);
            var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"Hidden\":[{\"Key\":\"x.exe\",\"Name\":\"X\"}],\"Theme\":2}");
            OpenSection(_themePage, false); _root.UpdateLayout();
            var choices = ChoiceRows(_themePage);   // row, separator, row, separator, row
            bool Seps(double a, double b) => choices[1].Opacity == a && choices[3].Opacity == b;
            PointAt(choices[0], true); bool top = Seps(0, 1);
            PointAt(choices[0], false); PointAt(choices[2], true); bool mid = Seps(0, 0);
            PointAt(choices[2], false); PointAt(choices[4], true); bool end = Seps(1, 0);
            PointAt(choices[4], false);
            Check("theme: no separators beside the row under the pointer", top && mid && end && Seps(1, 1));
            SetTheme(3);
            Check("the glass theme is set and survives saving", Theme.Glass && System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(_settings)).Theme == 3);
            SetTheme(0); Run();
            Check("a settings file from 0.1.0 is read", old.IsHidden("x.exe") && old.Hidden[0].Path == null && old.Theme == 2);

            // colours
            Check("Spotify has its brand colour", IconColors.Accent(null, "spotify.exe") == Color.FromRgb(0x1D, 0xB9, 0x54));
            BitmapSource Plain(Color c) { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) dc.DrawEllipse(new SolidColorBrush(c), null, new Point(32, 32), 24, 24); var b = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32); b.Render(v); return b; }
            Check("a grey icon gets no made-up colour, a red one stays red", IconColors.Accent(Plain(Colors.Gray), "a.exe") == null && IconColors.Accent(Plain(Colors.Red), "a.exe") is Color red && red.R > 2 * red.G);
            Check("an icon with a margin is cut to its edge", IconColors.Trim(Plain(Colors.Red)) is BitmapSource cut && cut.PixelWidth <= 50);

            // devices
            _testBatteries = SampleDevices().Take(1).ToList();
            PollAt(Foot(1)); Run();
            double one = _cardW.Value;
            Check("pointing at the battery: one device, a round card", DevicesOpen && Near(one, Dim.ColW, 0.1) && Near(_cardBottom.Value - _cardTop.Value, Dim.ColW, 0.1));
            _testBatteries = SampleDevices().Take(5).ToList(); RefreshBatteries(); Run();
            Check("the card widens by a ring and a gap per device", Near(_cardW.Value, one + 4 * FooterStep, 0.1));
            _testBatteries = SampleDevices().Take(2).ToList(); RefreshBatteries(); Run();
            Check("and narrows when devices leave", Near(_cardW.Value, one + FooterStep, 0.1) && _strip.Count == 2);
            Check("pointer on a device ring and between rings", _strip.DeviceAt(new Point(-G - Ring / 2, G + Ring / 2)) == "Этот компьютер" && _strip.DeviceAt(new Point(-G - Ring / 2 - 28, G + Ring / 2)) == null);
            Check("the battery button is clickable", Hand(Foot(1)));
            Click(Foot(1));
            double tall0 = _cardBottom.Value - _cardTop.Value;
            Check("a click opens the devices with their names", _big == Big.Devices && _devicesPanel.Count == 2 && Near(_cardW.Value, DevicesPanel.TotalW - Dim.ColW, 0.1) && _devicesPanel.Opacity == 1 && _stripHost.Visibility == Visibility.Collapsed && Near(_cardBottom.Value, ColBottom(), 0.2));
            _testBatteries = SampleDevices().Take(8).Append(LongNamed).ToList(); RefreshBatteries(); Run();
            double grown = _cardBottom.Value - _cardTop.Value;
            Check("the panel grows with its devices", _devicesPanel.Count == 9 && grown > tall0 + 50 && grown >= Math.Min(_devicesPanel.Needed, MaxPanelH) - 0.2);
            {
                var cells = SampleDevices().Take(8).ToList(); var cellLow = cells.First(d => d.Low); var cellFine = cells.First(d => !d.Low);
                Check("devices: the percent of a low battery is red, the others are grey", _devicesPanel.PercentOf(cellLow.Name).Foreground == Theme.Warning && _devicesPanel.PercentOf(cellFine.Name).Foreground == Theme.Value);
                UpdateLayout();
                {
                    var frames = new List<string>(); int lookWas = Theme.Current;
                    foreach (int look in new[] { 0, 2, 3 })
                    {
                        SetTheme(look);
                        Color ground = Theme.Current == 3 ? Color.FromRgb(0x14, 0x16, 0x18) : Theme.Bg.Color, f = Theme.DeviceCell.Color;
                        double by = Theme.Contrast(Ui.Mix(ground, Color.FromRgb(f.R, f.G, f.B), f.A / 255.0), ground);
                        if (by < (look == 0 ? 1.07 : look == 2 ? 1.1 : 1.2))   // the dark one is #1A1A1A by the owner's choice
                            frames.Add($"{look}: {by:0.00}");
                    }
                    SetTheme(lookWas); Run();
                    Check("devices: the frames are seen in every theme, glass over a dark window too " + string.Join(", ", frames), frames.Count == 0);
                }
                Check("devices: no empty room under the cells", Near(grown, Math.Min(_devicesPanel.Needed, MaxPanelH), 0.2));
                {
                    var full = SampleDevices()[0]; full.Percent = 100;
                    var fullRing = new DevicesStrip.Circle(full, new Point(), 0);
                    var ringNum = (TextBlock)fullRing.GetType().GetField("_num", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(fullRing);
                    ringNum.Measure(new Size(200, 200)); double clear = Dim.Ring / 2 - Dim.RingStroke - ringNum.DesiredSize.Width / 2;
                    Check($"devices: \"100%\" in a ring is Bold 12 and keeps about 4 to the ring ({clear:0.0})", ringNum.Text == "100%" && ringNum.FontSize == 12 && ringNum.FontWeight == FontWeights.Bold && clear is > 3.5 and < 6);
                    var fullCell = Ui.Styled("100%", Ui.Style.Body, Theme.Text2); fullCell.Measure(new Size(200, 200));
                    Check($"devices: \"100%\" fits its place in a cell ({fullCell.DesiredSize.Width:0.0})", fullCell.DesiredSize.Width <= _devicesPanel.PercentOf(cells[0].Name).Width);
                }
                Check("devices: the percent in the size of the layout", _devicesPanel.PercentOf(cells[0].Name).FontSize == Ui.FsBody);
                Check("devices: cells of 56 with 8 between them and corners of 14", ((Border)_devicesPanel.RowOf(cells[0].Name)).CornerRadius.TopLeft == 14 && Access.Of(_devicesPanel.RowOf(cells[0].Name)).Radius == 14 && _devicesPanel.RowOf(cells[0].Name).ActualHeight == 56 && Near(In(_devicesPanel.RowOf(cells[1].Name), 0, 0).Y - In(_devicesPanel.RowOf(cells[0].Name), 0, 0).Y, 64, 0.1));
            }
            var longName = _devicesPanel.NameOf(LongNamed.Name);
            Check("a long name stands still", longName.Runs && longName.Offset == 0 && !_devicesPanel.NameOf("Этот компьютер").Runs);
            PointAt(_devicesPanel.RowOf(LongNamed.Name), true); Run();
            Check("and runs under the pointer", longName.Offset > 10);
            PointAt(_devicesPanel.RowOf(LongNamed.Name), false); Run();
            Check("and goes back when it leaves", longName.Offset == 0);
            _testBatteries = SampleDevices().Take(2).ToList(); RefreshBatteries(); Run();
            Check("an open panel never shrinks", _devicesPanel.Count == 2 && Near(_cardBottom.Value - _cardTop.Value, grown, 0.2));
            Click(Foot(0));
            Check("the devices close", !PanelOpen && _cardW.Value == 0 && !DevicesOpen);
            Click(Foot(1));
            Check("the next time the panel is as tall as it needs to be", Near(_cardBottom.Value - _cardTop.Value, tall0, 0.2));
            Click(Foot(0));

            // the names of the output devices
            SetHovered(_items[0]); Run(); ToggleDeviceList(); Run();
            Check("output devices: long names stand still", _outputNames.Count == 3 && _outputNames[0].name.Runs && !_outputNames[2].name.Runs && _outputNames[0].name.Offset == 0 && _hcTitleRun.Offset == 0);
            PointAt(_outputNames[0].row, true); Run();
            Check("only the one under the pointer runs", _outputNames[0].name.Offset > 10 && _outputNames[1].name.Offset == 0);
            PointAt(_outputNames[0].row, false); PointAt(_hcTitleBtn, true); Run();
            Check("the title does too", _outputNames[0].name.Offset == 0 && _hcTitleRun.Runs && _hcTitleRun.Offset > 10);
            PointAt(_hcTitleBtn, false); ToggleDeviceList(); SetHovered(null); Run();

            // the language
            OpenPanel(Big.Settings); Run();
            var form = (_cardTop.Value, _cardBottom.Value, _cardW.Value);
            bool same = true;
            var tight = new List<string>();
            double snug = 999;   // the least room between a word in the menu and its switch
            IEnumerable<TextBlock> Texts(DependencyObject o)
            {
                if (o is TextBlock tb) yield return tb;
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
                    foreach (var t in Texts(VisualTreeHelper.GetChild(o, i))) yield return t;
            }
            // the width the text wants against the width it has there
            void Fits(FrameworkElement part, double width)
            {
                part.Measure(new Size(width, double.PositiveInfinity)); part.Arrange(new Rect(0, 0, width, part.DesiredSize.Height)); part.UpdateLayout();
                foreach (var t in Texts(part).Where(t => t.Text.Length > 0 && t.TextWrapping == TextWrapping.NoWrap))
                {
                    var free = new TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, Language = t.Language };
                    free.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    if (free.DesiredSize.Width > t.ActualWidth + 0.5) tight.Add(Loc.Lang + " «" + t.Text + "»");
                }
            }
            var vpns = new[] { "INCY", "Happ" }.Select(n => new VpnClient { Id = n.ToLowerInvariant(), Name = n }).ToList();
            _vpn.Tell(vpns, null, DateTime.Now); await BringAi(AiPair());   // the rows they add are measured too
            List<string> offHeight = new List<string>(), tooLong = new List<string>();
            double pageMost = 0;
            var chevSeen = new List<string>(); int chevRows = 0; bool chevRight = true;
            foreach (var l in Loc.Languages)
            {
                SetLanguage(l.code); Run(); UpdateLayout();
                foreach (string state in new[] { Loc.S("Подключено", "Connected") + ", INCY", Loc.S("Отключено", "Disconnected"), Loc.S("Подключается…", "Connecting…"), Loc.S("Отключается…", "Disconnecting…") })
                    if (Ui.Wanted(Ui.Styled(state, Ui.Style.Footnote, Theme.Text2)).Width > CardW - CardPadL - CardPadR - _vpnSwitch.Width - Gap) tight.Add(Loc.Lang + " «" + state + "»");
                same &= form == (_cardTop.Value, _cardBottom.Value, _cardW.Value);
                foreach (var sect in _sections.Where(x => x.Page != _updatePage)) Fits((FrameworkElement)ScrollOf(sect.Page).Content, SectionW);
                Fits((FrameworkElement)_sideView.Content, SideW);
                double allRowsH = ((FrameworkElement)_sideView.Content).DesiredSize.Height;
                if (Ui.Wanted(_sections[0].Word).Width > SideW - SideTileAt - SideTile - Gap - SideEnd - 2 * SideDot) tight.Add(Loc.Lang + " «" + _sections[0].Name + "» beside the dot");
                foreach (var r in Inside(_aboutPage).OfType<ABorder>().Append(_langRow).Where(b => b.Child is Grid g && g.Children.OfType<VectorIcon>().Any()))
                {
                    var rowChev = ((Grid)r.Child).Children.OfType<VectorIcon>().Last();
                    var c = SeenIn(rowChev, r);   // the row itself is mirrored in Arabic: its far edge is the right one in both
                    double pointsTo = rowChev.TransformToAncestor(_root).Transform(new Point(8, 6)).X - rowChev.TransformToAncestor(_root).Transform(new Point(4, 6)).X;
                    chevRows++;
                    chevSeen.Add($"{c.Width:0.0}x{c.Height:0.0} {r.ActualWidth - c.Right:0.0}");
                    chevRight &= (r == _langRow ? Near(c.Width, 10, 0.15) && Near(c.Height, 6, 0.15) : Near(c.Width, c.Height, 0.15) && c.Width is > 7 and < 11) && Near(r.ActualWidth - c.Right, CellPadX, 0.15) && (r == _langRow || Loc.Rtl == pointsTo < 0);
                }
                if (allRowsH > SettingsH - Dim.PanelBody - Dim.CardEdge + 0.5) offHeight.Add($"{Loc.Lang} {allRowsH:0.0}");
                foreach (var (inner, what) in _sections.Where(x => x.Page != _updatePage).Select(x => (x.Page, x.En)))
                {
                    var innerList = (FrameworkElement)ScrollOf(inner).Content;
                    pageMost = Math.Max(pageMost, innerList.DesiredSize.Height);
                    if (innerList.DesiredSize.Height > SettingsBodyH + 0.5) tooLong.Add($"{Loc.Lang} {what} {innerList.DesiredSize.Height:0.0}");
                }
                foreach (var (ruWord, enWord) in new[] { ("Всегда показывать", "Always show"), ("Слышно при Соло", "Heard in Solo") })
                    snug = Math.Min(snug, MenuW - 2 * MenuPadX - _hcPinSwitch.Width - Ui.Wanted(Ui.Styled(Loc.S(ruWord, enWord), Ui.Style.Body, Theme.Text)).Width);
                Fits((FrameworkElement)_hcMenu.Child, MenuW);
                foreach (var line in new[] { app, _audio.Mic, _audio.AllApps.First(a => a.IsSystem) }.SelectMany(a => HiddenNote(a).Split('\n'))) Fits(Ui.Styled(line, Ui.Style.Footnote, Theme.Text2), NameW);
            }
            _vpn.Tell(new List<VpnClient>(), null, DateTime.Now); await BringAi(new List<AiService>());
            Check("the panel keeps its shape in every language", same);
            Check($"the words in the menu keep clear of their switches ({snug:0.0})", snug >= 8);
            Check($"the {chevRows} signs at the end of the rows in all languages are 16 from the edge of the frame, the arrows point the other way in Arabic " + string.Join(", ", chevSeen.Distinct()), chevRight && chevRows == 6 * Loc.Languages.Length);
            Check("every text fits in every language " + string.Join(", ", tight), tight.Count == 0);
            Check($"the column of the settings fits its height in every language ({SettingsH}) " + string.Join(", ", offHeight), offHeight.Count == 0);
            Check($"no section needs scrolling in any language ({pageMost:0.#} in {SettingsBodyH}) " + string.Join(", ", tooLong), tooLong.Count == 0);
            Check("every translation is there", Translations.All.Values.All(v => v.Length == Loc.Extra.Length && v.All(x => !string.IsNullOrWhiteSpace(x))));
            SetLanguage("ar"); Run(); UpdateLayout();
            OpenSection(_langPage, false); OpenLanguages(true, false); Run(); UpdateLayout();
            Check("Arabic is mirrored", _pages.FlowDirection == FlowDirection.RightToLeft && LanguageRows.Count == Loc.Languages.Length);
            var keepBatteries = _testBatteries;
            _testBatteries = new List<BatteryDevice> { new BatteryDevice { Name = "a", Percent = 10 }, new BatteryDevice { Name = "b", Percent = 80 } };
            Run();
            bool dotOn = _lowDot.Visibility == Visibility.Visible;
            _testBatteries = new List<BatteryDevice> { new BatteryDevice { Name = "a", Percent = 9, Charging = true }, new BatteryDevice { Name = "b", Percent = 11 } };
            Run();
            Check("a dot on the devices button from 10 % down, not at 11 % nor while charging", dotOn && _lowDot.Visibility == Visibility.Collapsed);

            // a notification when a device runs low: at 20, 10, 5 and 1 %, never twice for the same level
            var told = new List<string>();
            Action<string, string> note = (title, _) => told.Add(title);
            Notify += note;
            _warned.Clear();
            var mouse = new BatteryDevice { Name = "Mouse", Percent = 19 };
            WarnLow(new List<BatteryDevice> { mouse }); WarnLow(new List<BatteryDevice> { mouse });
            bool once = told.Count == 1 && told[0].StartsWith("Mouse") && told[0].Contains("19");
            mouse.Percent = 9; WarnLow(new List<BatteryDevice> { mouse }); mouse.Percent = 8; WarnLow(new List<BatteryDevice> { mouse });
            bool again = told.Count == 2;
            mouse.Charging = true; WarnLow(new List<BatteryDevice> { mouse }); mouse.Charging = false; mouse.Percent = 18; WarnLow(new List<BatteryDevice> { mouse });
            bool reset = told.Count == 3;
            mouse.Percent = 30; WarnLow(new List<BatteryDevice> { mouse }); mouse.Charging = true; mouse.Percent = 5; WarnLow(new List<BatteryDevice> { mouse });
            _settings.BatteryAlerts = false; _warned.Clear();
            WarnLow(new List<BatteryDevice> { new BatteryDevice { Name = "Pad", Percent = 7 } });
            bool silent = told.Count == 3;
            _settings.BatteryAlerts = true;
            var before20 = told.ToList(); told.Clear();
            // 0 % counts only when the next reading says so too
            var zeroAt = new DateTime(2026, 1, 1); _zeroClock = () => zeroAt;
            void Zero(int percent, DateTime? at = null) => WarnLow(new List<BatteryDevice> { new BatteryDevice { Name = "Ear", Percent = percent, At = at } });
            Zero(64); Zero(0); zeroAt = zeroAt.AddSeconds(3); Zero(0); Zero(64); zeroAt = zeroAt.AddMinutes(2); Zero(0); bool zeroCalm = told.Count == 0;
            zeroAt = zeroAt.AddMinutes(2); Zero(0); Zero(0); bool zeroSure = told.Count == 1 && told[0].EndsWith("— 0 %");
            Zero(64); told.Clear();
            Zero(0, zeroAt); zeroAt = zeroAt.AddMinutes(5); Zero(0, zeroAt.AddMinutes(-5)); zeroCalm &= told.Count == 0;   // one reading, shown again and again
            Zero(0, zeroAt); zeroSure &= told.Count == 1; Zero(64); told.Clear();
            Zero(0); Zero(19); zeroCalm &= told.Count == 1;   // the zero did not use up the warning at 20
            Check("0 % is told only after a second reading of 0 in a row", zeroCalm && zeroSure);
            _zeroClock = () => DateTime.UtcNow; _zero.Clear(); told.Clear();
            for (int left = 26; left >= 0; left--) for (int twice = 0; twice < 2; twice++) WarnLow(new List<BatteryDevice> { new BatteryDevice { Name = "Pen", Percent = left } });
            Check("a warning at 20, 10, 5 and 1 percent, once each: " + string.Join(", ", told), told.SequenceEqual(new[] { 20, 10, 5, 1 }.Select(l => "Pen — " + l + " %")));
            told.Clear(); told.AddRange(before20);
            TestNotification();
            bool sample = told.Count == 4 && told[3].Contains("15");
            Notify -= note;
            Check("the warnings can be switched off; the settings show a sample", silent && sample);
            Check("a device running low is told once at 20 %, once more at 10 %, again after charging, never while charging", once && again && reset);

            // keyboard shortcuts
            Check("keys are read and shown", ParseKeys("Win+Alt+V", out uint m1, out uint k1) && m1 == 9 && k1 == 0x56 && ParseKeys("Ctrl+Shift+Up", out uint m2, out uint k2) && m2 == 6 && k2 == 0x26
                  && !ParseKeys("V", out _, out _) && !ParseKeys("", out _, out _) && Pretty("Win+Alt+Up") == "Win + Alt + ↑" && Pretty("Ctrl+D5") == "Ctrl + 5");
            Check("Shift alone does not take a key needed for typing, but may go with F1…F24", !ParseKeys("Shift+A", out _, out _) && !ParseKeys("Shift+D1", out _, out _) && !ParseKeys("Shift+Space", out _, out _)
                  && ParseKeys("Shift+F5", out _, out _) && ParseKeys("Ctrl+Shift+A", out _, out _));
            KeyNameChecks(Check);
            var savedKeys = new Dictionary<string, string>(_settings.Hotkeys);
            _settings.Hotkeys.Clear();
            Check("every action has its default keys", Enumerable.Range(0, HotkeyActions.Length).All(i => KeysOf(i) == HotkeyActions[i].keys) && PanelHotkey == "Win + Alt + V");
            SetKeys(2, "Win+Alt+V");
            Check("keys taken from another action leave it", KeysOf(2) == "Win+Alt+V" && KeysOf(0) == "" && PanelHotkey == "");
            SetKeys(2, "");
            Check("Backspace turns an action off", KeysOf(2) == "");
            _settings.Hotkeys.Clear(); foreach (var kv in savedKeys) _settings.Hotkeys[kv.Key] = kv.Value;
            _testBatteries = keepBatteries;
            static string Of(string name) => Loc.FromCulture(System.Globalization.CultureInfo.GetCultureInfo(name));
            Check("first start speaks the language of Windows",
                Of("de-AT") == "de" && Of("pt-PT") == "pt" && Of("zh-TW") == "zh" && Of("ru-RU") == "ru" && Of("ar-EG") == "ar"
                && Of("ko-KR") == "en" && Of("uk-UA") == "en" && Loc.Known(new AppSettings().Language));
            OpenSection(_langPage, false); OpenLanguages(true, false); Run(); UpdateLayout(); Click(Center(LanguageRows[Array.FindIndex(Loc.Languages, l => l.code == "ja")]));
            Check("a click picks a language, it is saved", Loc.Lang == "ja" && _settings.Language == "ja" && _title.Text == "言語と起動");
            SetLanguage("ru"); Run();
            OpenPanel(Big.None); Run();

            PollAt(Foot(2)); Run();
            Check("the mixer button closes the card and opens nothing by itself", _extra == Extra.None && !PanelOpen && _cardW.Value == 0);

            // player
            var sent = new List<PlayerCommand>();
            int opened = 0;
            _playerCard.Command += sent.Add;
            _open = (_, __) => { };   // no program is started by the test
            _playerCard.OpenSource += () => opened++;
            Track Song(string title, string artist = "A") => new Track { Source = "s", Title = title, Artist = artist, Playing = true };
            PollAt(Foot(3)); Run();
            Check("pointing at the player opens its card", _extra == Extra.Player && Near(_cardW.Value, PlayerCard.CardW, 0.1));
            Point Part(Point p) => _playerCard.TranslatePoint(p, _root);
            Click(Part(PlayerCard.AtPlay)); Click(Part(PlayerCard.AtInfo));
            Check("with nothing playing the buttons are off", sent.Count == 0 && opened == 0);
            _testApart = true;
            ShowPlayer(Song("T"), music); Run(); UpdateLayout();
            Check("player: the volume sign stands left of its slider too", _playerCard.VolIcon.IsVisible && In(_playerCard.VolIcon, _playerCard.VolIcon.SignW, 0).X + 6 <= In(_playerCard.Slider, 0, 0).X && Near(Center(_playerCard.VolIcon).Y, Center(_playerCard.Slider).Y, 0.6));
            _playerCard.Slider.Show(music.Volume); float loudness = music.Volume; music.Mute = true; Run(); bool playerZero = _playerCard.Slider.Value == 0 && music.Volume == loudness && !_playerCard.Slider.ShowsValue; music.Mute = false; Run();
            Check("player: muted, its slider is at 0 and comes back with the number", playerZero && _playerCard.Slider.ShowsValue && Near(_playerCard.Slider.Value, loudness, 0.01));
            Check("player: a hand over every button", new[] { PlayerCard.AtPrevious, PlayerCard.AtPlay, PlayerCard.AtNext, PlayerCard.AtInfo }.All(p => Hand(Part(p))) && Hand(Center(_playerCard.Button)));
            Click(Part(PlayerCard.AtPrevious)); Click(Part(PlayerCard.AtPlay)); Click(Part(PlayerCard.AtNext));
            Check("back, play / pause, forward", sent.SequenceEqual(new[] { PlayerCommand.Previous, PlayerCommand.Toggle, PlayerCommand.Next }));
            var stuck = Song("T"); stuck.CanNext = false;
            ShowPlayer(stuck, music); Run();
            Check("no next track: no hand over its button", !Hand(Part(PlayerCard.AtNext)) && Hand(Part(PlayerCard.AtPrevious)));
            {
                var art = _playerCard.Backdrop;
                Run(500);
                Check("gradient: it lies under the player while something plays and catches no clicks", art.Shown == 1 && Near(art.Opacity, 1, 0.01) && art.IsVisible && !art.IsHitTestVisible
                    && Near(art.Width, PlayerCard.CardW, 0.01) && Near(art.Height, _playerCard.FullH, 0.01) && _root.Children.IndexOf(art) < _root.Children.IndexOf(_hc));
                double artWas = art.Time; Run(30);
                Check("gradient: it moves", art.Time != artWas);
                Spring.Reduced = true; artWas = art.Time; Run(30); bool stands = art.Time == artWas; Spring.Reduced = false;
                Check("gradient: it stands with Windows animations off", stands);
                bool early = true, uneven = true, anew = false;
                for (int opened2 = 0; opened2 < 40; opened2++)
                {
                    double before2 = art.Shore(0.5, 0).End;
                    art.Step(0, false, true); art.Step(0.001, true, true);
                    anew |= Math.Abs(art.Shore(0.5, 0).End - before2) > 0.02;
                    for (double turn = 0; turn < 6.2; turn += 0.7)
                    {
                        var ends = Enumerable.Range(0, 21).Select(i => art.Shore(i / 20.0, turn)).ToList();
                        early &= ends.All(e => e.End < 0.93 && e.End - e.Wide > 0.05);
                        uneven &= ends.Max(e => e.End) - ends.Min(e => e.End) > 0.03;
                    }
                }
                Check("gradient: it ends before the column, along an uneven line that is new each time", early && uneven && anew);
                // the colours of the recipe at four moments, worked out by the shader's own formulas
                var recipe = GradientRecipe.All[0];
                double Gap(Color c, Color d) => Math.Max(Math.Abs(c.R - d.R), Math.Max(Math.Abs(c.G - d.G), Math.Abs(c.B - d.B)));
                Check("gradient: the end of the loop meets its beginning", Gap(GradientRecipe.Rgb(recipe.At(0.3, 0.6, 217, 146, 0)), GradientRecipe.Rgb(recipe.At(0.3, 0.6, 217, 146, 2 * Math.PI))) <= 1);
                // read from the generator's own shader in a browser, a picture of 217 x 146 without grain
                var spots = new (int X, int Y)[] { (20, 20), (60, 73), (108, 30), (108, 125), (150, 73), (200, 15), (200, 130) };
                var shader = new (int Recipe, double T, uint[] Colors)[]
                {
                    (0, 0, new uint[] { 0x994f6a, 0xa2495f, 0x6a588c, 0x1d0720, 0x6b66a3, 0xedb2f1, 0x3b5092 }),
                    (0, 1.5, new uint[] { 0x874c6a, 0xa24052, 0x5a5790, 0x2a1736, 0x7274b9, 0xe9b0f0, 0x31559f }),
                    (0, 3, new uint[] { 0x814f70, 0x9f3343, 0xa76081, 0x200b24, 0x6a5180, 0xe8abe7, 0x5d5389 }),
                    (0, 4.5, new uint[] { 0x98465c, 0x9b455a, 0x78547d, 0x250f29, 0x846090, 0xe3a8e5, 0x574573 }),
                    (1, 0, new uint[] { 0x9a3977, 0x942b47, 0xa6549d, 0x1f0721, 0x873f85, 0xf1b1f2, 0x431750 }),
                    (1, 1.5, new uint[] { 0x96387b, 0xae314c, 0xa45099, 0x3c1343, 0x8c3d97, 0xe9a9ed, 0x5d2275 }),
                    (1, 3, new uint[] { 0x9d3c78, 0xb63d55, 0xc973a9, 0x270a29, 0xb669ab, 0xf6b6f5, 0x511e63 }),
                    (1, 4.5, new uint[] { 0xae4673, 0xa74767, 0xd58bcb, 0x220823, 0xc583c4, 0xf2b2f2, 0x401a49 }),
                    (2, 0, new uint[] { 0xf4a065, 0xe38955, 0xe39164, 0xbd664d, 0xb76247, 0xb14f27, 0xac6a74 }),
                    (2, 1.5, new uint[] { 0xf39e63, 0xcc6e44, 0xc0643c, 0x9e627e, 0x986287, 0xad533a, 0x9d637f }),
                    (2, 3, new uint[] { 0xf7a468, 0xc66339, 0xbe5d3c, 0x9e627c, 0x976288, 0xa94a24, 0x9f637c }),
                    (2, 4.5, new uint[] { 0xf6a367, 0xd57645, 0xd57d56, 0xc05b32, 0x9e617a, 0xad5032, 0xa46272 }),
                    (3, 0, new uint[] { 0xa7e0d6, 0x375c5d, 0x5b999b, 0x0c2429, 0x285e65, 0x2a747b, 0x226067 }),
                    (3, 1.5, new uint[] { 0x8fccc6, 0x163e44, 0x2a767f, 0x113237, 0x29737b, 0x2a767f, 0x287178 }),
                    (3, 3, new uint[] { 0x85c2be, 0x2b777f, 0x447e81, 0x276d75, 0x0c262a, 0x24666d, 0x23636a }),
                    (3, 4.5, new uint[] { 0x80b0aa, 0x477f82, 0x22474c, 0x12353a, 0x0c2428, 0x1e545a, 0x277077 }),
                };
                var round = new GradientRecipe("""{"c":["#7e30a2","#f6b6f5","#b82a36","#19051c"],"b":[[0.95,0.08,0.49,0.46],[0.15,0.5,0.49,0.49],[0.52,0.95,0.51,0.29]],"s":[1.59,4.51,3.92],"f":[[[0,1.3,2.79,0.58],[0.08,0.03,0.01,0.02],[5.45,2.63,3.76,4.43]],[[0,6.02,1.66,0.61],[0.07,0.07,0.05,0.01],[6.18,0.88,0.04,0.61]],[[0,5.5,2.62,0.85],[0.09,0.08,0.04,0.01],[5.5,0.5,0.22,3.93]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""");   // one with round spots only
                // the recipes as the generator gave them, before the star was moved: they show that the formulas are the same
                var asGiven = new[]
                {
                    """{"c":["#3056a1","#f6b6f5","#b82a36","#19051c"],"b":[[0.95,0.08,0.49,0.46],[0.15,0.5,0.49,0.49],[0.52,0.95,0.51,0.29]],"s":[1.59,4.51,3.92],"f":[[[1,5.39,2.7,0.74],[0.3,0.28,0.07,0.1],[6.2,3.36,3.44,0.51]],[[5,0.91,3,0.32],[0.13,0.04,0.04,0.01],[3.23,1.34,1.15,4.7]],[[5,3.94,6,0.48],[0.05,0.03,0.05,0.02],[3.29,4.41,5.81,1.52]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""",
                    """{"c":["#c05a30","#f7a468","#8a62a0","#a8481f"],"b":[[0.12,0.1,0.5,0.42],[0.78,0.66,0.42,0.36],[0.85,0.12,0.3,0.25]],"s":[1.16,6.09,0.36],"f":[[[1,3.42,1.47,0.65],[0.36,0.17,0.15,0.11],[0.78,4.74,4.81,4.84]],[[1,1.99,1.66,0.77],[0.14,0.28,0.03,0.04],[0.37,5.65,0.71,2.98]],[[4,5.31,2.57,0.74],[0.12,0.09,0,0.02],[2.77,5.62,1.69,2.03]]],"loop":12,"size":100,"soft":50,"drift":45,"grain":8,"form":90}""",
                    """{"c":["#2a767f","#b0eadf","#266e74","#0a2024"],"b":[[0.04,0.02,0.52,0.4],[0.95,0.4,0.3,0.4],[0.58,0.64,0.36,0.34]],"s":[4.27,1.51,4.66],"f":[[[1,5.74,1.51,0.81],[0.19,0.22,0.02,0.07],[4.65,5.82,0.14,0.22]],[[5,4.11,5,0.49],[0.13,0.05,0.07,0.03],[5.17,0.83,4.34,3.35]],[[5,2.78,7,0.32],[0.09,0.07,0.03,0],[4.63,5.25,4.85,5.49]]],"loop":12,"size":100,"soft":31,"drift":69,"grain":8,"form":100}""",
                };
                double farthest = shader.Max(row => spots.Select((s, i) => Gap(Color.FromRgb((byte)(row.Colors[i] >> 16), (byte)(row.Colors[i] >> 8), (byte)row.Colors[i]),
                    GradientRecipe.Rgb((row.Recipe == 1 ? round : new GradientRecipe(asGiven[Math.Max(0, row.Recipe - 1)])).At((s.X + 0.5) / 217, (s.Y + 0.5) / 146, 217, 146, row.T)))).Max());
                Check($"gradient: the same colours as the generator draws (at most {farthest:0} of 255 apart)", farthest <= 2);
                {
                    // rays of the dark star that are seen on the card: dips in the light on a circle around its middle
                    int RaysSeen(double sec)
                    {
                        art.Time = sec;
                        double wide = art.Width, tall = _playerCard.FullH; var (starX, starY) = art.Recipe.Star(sec / art.Recipe.Loop * 2 * Math.PI);
                        int most = 0;
                        for (double far = 28; far < 110; far += 6)
                        {
                            const int Steps = 126;
                            var ring = new double[Steps];
                            for (int i = 0; i < Steps; i++)
                            {
                                double turn = i * 2 * Math.PI / Steps, x = starX + far * Math.Cos(turn) / wide, y = starY + far * Math.Sin(turn) / tall;
                                if (x < 0 || x >= 1 || y < 0 || y >= 1) { ring[i] = double.NaN; continue; }
                                var (c, a) = art.At(x, y); var seen = Ui.Mix(Theme.Bg.Color, c, a);
                                ring[i] = 0.2126 * seen.R + 0.7152 * seen.G + 0.0722 * seen.B;
                            }
                            int from = Array.FindIndex(ring, double.IsNaN), dips = 0; double high = double.NaN, low = double.NaN;
                            if (from < 0) from = Array.IndexOf(ring, ring.Max());
                            for (int i = 0; i <= Steps; i++)
                            {
                                double z = ring[(from + i) % Steps];
                                if (double.IsNaN(z)) high = low = double.NaN;
                                else if (double.IsNaN(high)) high = z;
                                else if (double.IsNaN(low)) { if (z > high) high = z; else if (high - z > 12) low = z; }
                                else if (z < low) low = z;
                                else if (z - low > 12) { dips++; high = z; low = double.NaN; }
                            }
                            most = Math.Max(most, dips);
                        }
                        return most;
                    }
                    SetTheme(0); Run(100);
                    var starHeld = art.Recipe; double starTime = art.Time; int starAll = 0, starTwo = 0, starLeast = 99;
                    foreach (var each in GradientRecipe.All)
                        for (int laid = 0; laid < 4; laid++)
                        {
                            art.Step(0, false, true); art.Step(0.001, true, true);   // a new edge towards the column
                            art.Recipe = each;
                            for (double sec = 0; sec < each.Loop; sec += 0.5) { int n = RaysSeen(sec); starAll++; if (n >= 2) starTwo++; starLeast = Math.Min(starLeast, n); }
                        }
                    (art.Recipe, art.Time) = (starHeld, starTime);
                    Check($"gradient: the star is seen in every way to move, all through the loop (at least {starLeast} rays, two or more in {100.0 * starTwo / starAll:0} % of the moments)", starLeast >= 1 && starTwo >= 0.95 * starAll);
                }
                foreach (int look in new[] { 0, 2, 3 })
                {
                    SetTheme(look); Run(100);
                    double worst = 21, worst2 = 21, slowest = 0;
                    Color Over(Color top, Color under) => Ui.Mix(under, Color.FromRgb(top.R, top.G, top.B), top.A / 255.0);
                    foreach (var each in GradientRecipe.All)
                    for (double sec = 0; sec < recipe.Loop; sec += 0.25)
                    {
                        art.Recipe = each;
                        art.Time = sec;
                        for (double x = 0.3; x <= 0.95; x += 0.05)
                            foreach (double y in new[] { 0.2, 0.26, 0.32 })
                            {
                                var (c, a) = art.At(x, y);
                                var ground = Ui.Mix(Theme.Bg.Color, c, a);
                                worst = Math.Min(worst, Theme.Contrast(Theme.Text.Color, ground));
                                worst2 = Math.Min(worst2, Theme.Contrast(Over(Theme.ArtText2.Color, ground), ground));
                            }
                    }
                    var drawClock = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 60; i++) art.Step(0.034, true, true); slowest = drawClock.Elapsed.TotalMilliseconds / 60;
                    Check($"gradient, theme {look}: the title is readable all through the loop ({worst:0.0}, second line {worst2:0.0}; a frame {slowest:0.0} ms)", worst >= 4.5 && worst2 >= 4.5);
                    // back, the volume sign (this song has no next one), and the pin and the dots, which take the same colour: anywhere on the card, and while one gradient flows into another
                    Run(300);
                    double signWorst = 21;
                    var signInks = _playerCard.SignInks.Where((_, i) => i != 1).Append(Theme.ArtText2.Color).Distinct().ToList();
                    void Signs()
                    {
                        for (double x = 0.05; x <= 0.96; x += 0.07)
                            for (double y = 0.1; y <= 0.95; y += 0.085)
                            {
                                var (c, a) = art.At(x, y);
                                var ground = Ui.Mix(Theme.Bg.Color, c, a);
                                foreach (var ink in signInks) signWorst = Math.Min(signWorst, Theme.Contrast(Over(ink, ground), ground));
                            }
                    }
                    foreach (var each in GradientRecipe.All)
                        for (double sec = 0; sec < recipe.Loop; sec += 0.5) { art.Recipe = each; art.Time = sec; Signs(); }
                    {
                        var signClock = art.Clock; double signNow = signClock() + 1000; art.Clock = () => signNow;
                        art.Step(0.001, true, true);
                        for (int turn = 0; turn < 8; turn++)
                        {
                            signNow += 31;
                            for (int i = 0; i < 45; i++) { art.Step(0.1, true, true); if (art.Flows) Signs(); }
                        }
                        art.Clock = signClock; art.WaitAnew();
                    }
                    Check($"gradient, theme {look}: the symbols stand out all through the loop and between two gradients ({signWorst:0.0})", signInks.Count == 1 && signWorst >= 4.5);
                }
                SetTheme(0); Run(100);
                {
                    var realClock = art.Clock; double nowAt = realClock() + 100; art.Clock = () => nowAt;
                    Run(1); Run(400);   // from here the time is known
                    var artHeld = art.Recipe;
                    nowAt += 29; Run(5); bool artStays = art.Recipe == artHeld && !art.Flows;
                    double artSample = 0, artJump = 0;   // several places: at a single one two gradients may be alike by chance
                    Color[] ArtLook() => new[] { 0.1, 0.3, 0.5, 0.7, 0.9 }.SelectMany(x => new[] { 0.2, 0.5, 0.8 }.Select(y => { var (c, a) = art.At(x, y); return Ui.Mix(Theme.Bg.Color, c, a); })).ToArray();
                    Color[] artLast = ArtLook(), artStart = artLast;
                    nowAt += 1.1; Run(1); bool artFlows = art.Flows && art.Recipe.Move != artHeld.Move && !art.Recipe.SameColors(artHeld);
                    for (int i = 0; i < 260; i++) { Run(1); var c = ArtLook(); artJump = Math.Max(artJump, c.Zip(artLast, (a, b) => Gap(a, b)).Max()); artSample = Math.Max(artSample, c.Zip(artStart, (a, b) => Gap(a, b)).Max()); artLast = c; }
                    Check($"gradient: after 30 seconds it flows into another one without a jump (at most {artJump:0} a frame, {artSample:0} in all)", artStays && artFlows && !art.Flows && artJump <= 6 && artSample > 20);
                    var artMet = new HashSet<GradientRecipe>(); bool artNever = true;
                    for (int i = 0; i < 200; i++) { var was2 = art.Recipe; nowAt += 31; art.Step(0, false, true); artNever &= art.Recipe.Move != was2.Move && !art.Recipe.SameColors(was2) && !art.Flows; artMet.Add(art.Recipe); }
                    {
                        BitmapSource Banded(params Color[] bands)
                        {
                            var dots = new byte[40 * 40 * 4];
                            for (int i = 0; i < 1600; i++) { var c = bands[i / 40 * bands.Length / 40]; (dots[i * 4], dots[i * 4 + 1], dots[i * 4 + 2], dots[i * 4 + 3]) = (c.B, c.G, c.R, 255); }
                            var made = BitmapSource.Create(40, 40, 96, 96, PixelFormats.Bgra32, null, dots, 160); made.Freeze(); return made;
                        }
                        var coverA = Banded(Color.FromRgb(20, 60, 160), Color.FromRgb(240, 200, 120), Color.FromRgb(200, 40, 60)); var coverB = Banded(Color.FromRgb(20, 90, 50), Color.FromRgb(10, 20, 12));
                        var coversAll = new[] { coverA, coverB, Banded(Colors.White), Banded(Colors.Black), Banded(Colors.Yellow), Banded(Colors.Gray, Colors.White), Banded(Color.FromRgb(29, 23, 23), Color.FromRgb(112, 38, 26), Color.FromRgb(112, 38, 26), Color.FromRgb(188, 130, 100)) };
                        string Rest(string text) => text.Substring(text.IndexOf(']'));
                        Check("cover colours: the recipes are those of the gradients, only their four colours differ", coversAll.All(p => Enumerable.Range(0, 3).All(m => Rest(GradientRecipe.TextFor(p, m)) == Rest(GradientRecipe.Moves[m]))
                            && System.Text.RegularExpressions.Regex.IsMatch(GradientRecipe.TextFor(p), "^\\{\"c\":\\[(\"#[0-9a-f]{6}\",?){4}\\],")) && GradientRecipe.TextFor(coverA) != GradientRecipe.TextFor(coverB));
                        // black, dark red and a little skin, as on many a portrait: red all over, neither beige nor grey
                        var redSkin = Enumerable.Repeat(Color.FromRgb(29, 23, 23), 7).Concat(Enumerable.Repeat(Color.FromRgb(112, 38, 26), 8)).Concat(new[] { Color.FromRgb(188, 130, 100), Color.FromRgb(133, 91, 76) }).ToArray();
                        var reds = System.Text.RegularExpressions.Regex.Matches(GradientRecipe.TextFor(Banded(redSkin)), "#[0-9a-f]{6}").Take(3).Select(m => (Color)ColorConverter.ConvertFromString(m.Value)).ToList();
                        Check("cover colours: a red cover with a face gives red, not beige (" + string.Join(" ", reds) + ")", reds.All(c => c.R > 1.8 * c.G && c.R > 1.8 * c.B));
                        double coverWorst = 99, veilWorst = 99; var coverHeld = art.Recipe;
                        foreach (int coverLook in new[] { 0, 2, 3 })
                        {
                            SetTheme(coverLook);
                            foreach (var p in coversAll) for (int turnWay = 0; turnWay < 3; turnWay++)
                            {
                                art.Recipe = GradientRecipe.FromCover(p, turnWay);
                                for (double sec = 0; sec < 12; sec += 1) { art.Time = sec; for (double y = 0.05; y < 1; y += 0.1) for (double x = 0.05; x < 1; x += 0.1)
                                {
                                    var (c, a) = art.At(x, y); var under = Ui.Mix(Theme.Bg.Color, c, a);
                                    Color On(Color ink) => Ui.Mix(under, Color.FromRgb(ink.R, ink.G, ink.B), ink.A / 255.0);
                                    coverWorst = Math.Min(coverWorst, Math.Min(Theme.Contrast(On(Theme.Text.Color), under), Theme.Contrast(On(Theme.ArtText2.Color), under)));
                                    var veiled = On(Theme.Veil.Color); veilWorst = Math.Min(veilWorst, Theme.Contrast(Theme.Text.Color, veiled));
                                } }
                            }
                        }
                        art.Recipe = coverHeld; SetTheme(0); Run(5);
                        Check($"cover colours: the words can be read on any cover ({coverWorst:0.0})", coverWorst >= 4.5);
                        Check($"cover colours: the title can be read on any cover under the pointer too ({veilWorst:0.00})", veilWorst >= 4.5);
                        var coverSong = _playerCard.App; var coverTrack = _playerCard.Track;
                        Track With(BitmapSource p, string name) => new Track { Source = "a", Title = name, Artist = "x", Playing = true, Cover = p };
                        ShowPlayer(With(coverA, "one"), coverSong); Run(400); var wornA = art.Recipe; bool wearsA = !GradientRecipe.All.Contains(wornA) && !art.Flows;
                        nowAt += 31; Color wayLast = art.At(0.2, 0.5).Color; double wayJump = 0; var wayColors = art.Recipe;
                        for (int i = 0; i < 90; i++) { Run(1); var c = art.At(0.2, 0.5).Color; wayJump = Math.Max(wayJump, Gap(c, wayLast)); wayLast = c; }
                        bool wornStays = art.Flows && art.Recipe.Move != wornA.Move && art.Recipe.SameColors(wornA);
                        ShowPlayer(With(coverB, "two"), coverSong); Color wornLast = art.At(0.2, 0.5).Color; double wornJump = 0;
                        for (int i = 0; i < 150; i++) { if (i == 20) ShowPlayer(With(coverA, "three"), coverSong); Run(1); var c = art.At(0.2, 0.5).Color; wornJump = Math.Max(wornJump, Gap(c, wornLast)); wornLast = c; }
                        Check($"cover colours: they change with the track, without a jump even if one is skipped at once ({wornJump:0}), and stay as long as it plays", wearsA && wornStays && !art.Flows && wornJump <= 12);
                        Check($"cover colours: the motion changes while the track plays, the colours stay ({wayJump:0})", wornStays && wayJump <= 6);
                        _settings.CoverColors = false; WearCover(); Run(200); bool wornOff = GradientRecipe.All.Contains(art.Recipe);
                        _settings.CoverColors = true; WearCover(); Run(200); bool wornOn = !GradientRecipe.All.Contains(art.Recipe);
                        ShowPlayer(With(null, "four"), coverSong); Run(200);
                        Check("cover colours: switched off, or without a cover, the three sets of colours are back", wornOff && wornOn && GradientRecipe.All.Contains(art.Recipe));
                        ShowPlayer(coverTrack, coverSong); Run(200);
                    }
                    Check("gradient: all nine come, three ways to move in three sets of colours, never the same twice, on a closed card at once", artNever && artMet.Count == 9 && GradientRecipe.All.Count == 9);
                    art.Clock = realClock; Run(5);
                }
            }
            ShowPlayer(null, null); Run(600);
            Check("gradient: away when nothing plays", _playerCard.Backdrop.Shown == 0 && !_playerCard.Backdrop.IsVisible);
            Run();
            Check("nothing plays: no hands in the player", !new[] { PlayerCard.AtPrevious, PlayerCard.AtPlay, PlayerCard.AtNext, PlayerCard.AtInfo }.Any(p => Hand(Part(p))) && !Hand(Center(_playerCard.Button)));
            ShowPlayer(stuck, music); Run();
            Click(Part(PlayerCard.AtNext));
            Check("a command the app does not offer is off", sent.Count == 3);
            PressAndLeave(Part(PlayerCard.AtPlay));
            Check("leaving a player button cancels the click", sent.Count == 3 && !Ptr.Busy);
            Click(Part(PlayerCard.AtInfo));
            Check("the text and the icon open the app", opened == 1);
            ShowPlayer(Song("T"), music); Run();
            Click(Foot(3));
            Check("the button in the column plays and pauses too", sent.Count == 4 && sent[3] == PlayerCommand.Toggle);
            double before = music.Volume;
            Down(Foot(3)); Move(new Point(cx, at.Y - 32)); Up(at); Run();
            Check("dragging it up by 32 adds 20 % and does not pause", Near(music.Volume, before + 0.2) && Near(ItemOf(music).Vol.Value, music.Volume, 0.01) && sent.Count == 4);
            double thirdVolume = third.Volume;
            Down(Part(PlayerCard.AtSlider));
            Check("the player's volume is the volume of its app", Near(music.Volume, 0.5, 0.01));
            ShowPlayer(Song("Other"), third);
            Move(Part(new Point(0, PlayerCard.AtSlider.Y)));
            Check("a drag stays with its app when another one starts to play", music.Volume == 0 && third.Volume == thirdVolume && _playerCard.App == music);
            Up(at); Run();
            Check("the new track shows after the release", _playerCard.App == third);
            // the cover of a track
            byte[] Painted(int w, int h)   // red, with a green square in the middle
            {
                var v = new DrawingVisual();
                using (var dc = v.RenderOpen()) { dc.DrawRectangle(Brushes.Red, null, new Rect(0, 0, w, h)); double m = Math.Min(w, h); dc.DrawRectangle(Brushes.Lime, null, new Rect((w - m) / 2, (h - m) / 2, m, m)); }
                var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(v);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
                using var file = new System.IO.MemoryStream(); png.Save(file); return file.ToArray();
            }
            bool Green(BitmapSource b) { var px = new byte[4]; var c4 = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); return new[] { 3, b.PixelWidth - 4 }.All(x => { c4.CopyPixels(new Int32Rect(x, b.PixelHeight / 2, 1, 1), px, 4, 0); return px[1] > 200 && px[2] < 60; }); }
            var wideCover = PlayerService.Square(Painted(150, 82)); var bigCover = PlayerService.Square(Painted(300, 1200));
            Check("a cover becomes the middle square, a large one is made smaller", wideCover.PixelWidth == 82 && wideCover.PixelHeight == 82 && Green(wideCover)
                  && bigCover.PixelWidth == 160 && bigCover.PixelHeight == 160 && Green(bigCover) && bigCover.IsFrozen);
            Check("bytes that are no picture give no cover", PlayerService.Square(new byte[] { 1, 2, 3, 4 }) == null && PlayerService.Square(Array.Empty<byte>()) == null && PlayerService.Square(Painted(8, 8)) == null);
            Check("the same track with another cover is news", !new Track { Title = "T", Cover = wideCover }.Same(new Track { Title = "T", Cover = bigCover }) && new Track { Title = "T", Cover = wideCover }.Same(new Track { Title = "T", Cover = wideCover }));
            PollAt(Foot(3)); Run();
            ShowPlayer(Song("Plain"), music); Run();
            double plainH = _cardBottom.Value - _cardTop.Value, plainY = Center(_playerCard.Slider).Y - _hcTop;
            Track Covered(string title, BitmapSource c) { var s = Song(title); s.Cover = c; return s; }
            ShowPlayer(Covered("Plain", wideCover), music); Run();
            Check($"a cover makes the card 8 taller and moves the slider down ({_cardBottom.Value - _cardTop.Value - plainH:0.0} {Center(_playerCard.Slider).Y - _hcTop - plainY:0.0})",
                  Near(plainH, PlayerCard.CardH, 0.2) && Near(_cardBottom.Value - _cardTop.Value, plainH + 8, 0.2) && Near(Center(_playerCard.Slider).Y - _hcTop, plainY + 8, 0.1));
            int pressedBefore = sent.Count;
            Click(Part(new Point(PlayerCard.AtPlay.X, PlayerCard.AtPlay.Y + 8)));
            Check("its buttons work where they are drawn", sent.Count == pressedBefore + 1);
            ShowPlayer(Song("Next"), music);
            for (int i = 0; i < 30; i++) Frame(1 / 60.0);
            bool waits = Near(_playerCard.FullH, PlayerCard.CardH + 8, 0.01);
            ShowPlayer(Covered("Next", bigCover), music); Run();
            bool staysTall = Near(_playerCard.FullH, PlayerCard.CardH + 8, 0.01);
            ShowPlayer(Song("Bare"), music); Run();
            Check("the card waits for a late cover, without one it gets lower again", waits && staysTall && Near(_playerCard.FullH, PlayerCard.CardH, 0.01) && Near(_cardBottom.Value - _cardTop.Value, plainH, 0.2));
            // the time of the track
            Track Timed(string title, double at, double length, bool plays = false, bool seek = true)
            {
                var s = Song(title);
                (s.Playing, s.CanSeek, s.Duration, s.Position, s.At) = (plays, seek, TimeSpan.FromSeconds(length), TimeSpan.FromSeconds(at), DateTime.UtcNow);
                return s;
            }
            var sought = new List<(string Title, double To)>();
            Action<Track, TimeSpan> hears = (s, to) => { sought.Add((s.Title, to.TotalSeconds)); _mainTrack = _mainTrack?.Title == s.Title ? _mainTrack.Moved(to) : _mainTrack; };
            _playerCard.SeekTo += hears;
            double SeekLine() => Center(_playerCard.Seek).Y - _hcTop;
            double InkTop(TextBlock d) => d.TranslatePoint(new Point(), _root).Y - _hcTop + d.BaselineOffset - Ui.CapHeight(d);
            Point AtTime(double x) { _root.UpdateLayout(); return _playerCard.Seek.TranslatePoint(new Point(x * _playerCard.Seek.ActualWidth, _playerCard.Seek.ActualHeight / 2), _root); }
            ShowPlayer(Timed("Mute", 60, 240, seek: false), music); Run();
            bool noTime = _playerCard.Seek.IsVisible, noLength;
            ShowPlayer(Timed("Endless", 60, 0), music); Run(); noLength = _playerCard.Seek.IsVisible;
            ShowPlayer(Timed("Live", 60, 4e6), music); Run();
            Check("an app that tells no time or allows no seeking has the player as before", !noTime && !noLength && !_playerCard.Seek.IsVisible && Near(_cardBottom.Value - _cardTop.Value, plainH, 0.2) && Near(Center(_playerCard.Slider).Y - _hcTop, plainY, 0.1));
            ShowPlayer(Timed("Song", 65, 245), music); Run(); _root.UpdateLayout();
            var (passedT, wholeT) = _playerCard.Times;
            Check($"with the time the card is 41 taller, the buttons and the volume go down ({_cardBottom.Value - _cardTop.Value - plainH:0.0} {Center(_playerCard.Slider).Y - _hcTop - plainY:0.0})",
                  Near(_cardBottom.Value - _cardTop.Value, plainH + 41, 0.2) && Near(Center(_playerCard.Slider).Y - _hcTop, plainY + 41, 0.6));   // an odd height: the card may begin at half a pixel
            double seekLeft = _playerCard.Seek.TranslatePoint(new Point(), _playerCard).X, digitsTop = InkTop(passedT), playTop = PlayerCard.AtPlay.Y + 41 - 19;
            Check($"the line is 206 long, 24 from the round edge and 14 from the screen; 16 above it, 12 to the digits, 16 to the button ({seekLeft:0.0} {SeekLine():0.0} {digitsTop:0.0} {(SeekLine() - 70 + playTop - digitsTop - Ui.CapHeight(passedT)):0.0})",
                  _playerCard.Seek.ActualWidth == 206 && Near(seekLeft, 24, 0.01) && Near(PlayerCard.CardW - seekLeft - 206, 14, 0.01) && Near(SeekLine(), 24 + 28 + 16 + 2, 0.6) && Near(digitsTop, SeekLine() + 2 + 12, 0.6) && Near(SeekLine() - 70 + playTop - digitsTop - Ui.CapHeight(passedT), 16, 0.6));
            Check($"what has passed is left, the whole length right, 13 Regular ({passedT.Text} {wholeT.Text})", passedT.Text == "1:05" && wholeT.Text == "4:05" && passedT.FontSize == 13 && passedT.FontWeight == FontWeights.Normal && passedT.Foreground == Theme.ArtText2
                  && Near(passedT.TranslatePoint(new Point(), _playerCard).X, 24, 0.1) && Near(wholeT.TranslatePoint(new Point(wholeT.ActualWidth, 0), _playerCard).X, PlayerCard.CardW - 14, 0.1));
            Check("the line is filled as far as the track has got", Near(_playerCard.Seek.Value, 65.0 / 245, 0.002) && !_playerCard.Seek.ShowsValue);
            double loudAtSeek = music.Volume;
            Down(AtTime(0.5)); Run(2); bool heldAt = passedT.Text == "2:02" && sought.Count == 0;
            ShowPlayer(Timed("Song", 66, 245), music); Run(5);
            bool unmoved = Near(_playerCard.Seek.Value, 0.5, 0.01);
            Move(AtTime(0.8)); Run(2); bool followed = passedT.Text == "3:16" && sought.Count == 0;
            await Task.Delay(300); Run(2);
            var seekPill = Below(_playerCard.Seek).OfType<Border>().First(b => b.Child is TextBlock);
            double overDigits = digitsTop - (seekPill.TranslatePoint(new Point(0, seekPill.ActualHeight), _root).Y - _hcTop);
            Check($"the pill with the time leaves 3 to the digits under it ({seekPill.ActualWidth:0}x{seekPill.ActualHeight:0}, {overDigits:0.0})", seekPill.ActualWidth == 44 && seekPill.ActualHeight == 22 && Near(overDigits, 3, 0.6));
            Up(AtTime(0.8)); Run(3);
            Check($"a drag along the time: news of the app do not move it, the place is given out once, on release ({heldAt} {unmoved} {followed} {sought.Count})", heldAt && unmoved && followed && sought.Count == 1 && sought[0].Title == "Song" && Near(sought[0].To, 196, 1) && Near(_playerCard.Seek.Value, 0.8, 0.01) && music.Volume == loudAtSeek);
            sought.Clear(); ShowPlayer(Timed("Song", 100, 245), music); Run();
            Wheel(AtTime(0.2), 120); Wheel(AtTime(0.2), 120); Wheel(AtTime(0.2), -120); Wheel(AtTime(0.2), 120); Run(2);
            bool shownAt = passedT.Text == "1:50" && sought.Count == 0;
            await Task.Delay(400); Run(2);
            Check($"the wheel over the time: 5 seconds a step, given out once when it rests ({passedT.Text} {sought.Count})", shownAt && sought.Count == 1 && Near(sought[0].To, 110, 0.1) && music.Volume == loudAtSeek);
            sought.Clear();
            Access.Change(_playerCard.Seek, 0);
            _keys = true; _focus = _playerCard.Seek; OnKey(System.Windows.Input.Key.Right); OnKey(System.Windows.Input.Key.Right); OnKey(System.Windows.Input.Key.Left); _keys = false; _focus = null;
            await Task.Delay(400); Run(2);
            Check("the arrow keys too", sought.Count == 1 && Near(sought[0].To, 5, 0.1));
            Check("a screen reader hears the time: " + Access.Of(_playerCard.Seek).Name(), Access.Of(_playerCard.Seek).Name().EndsWith(": 0:05 / 4:05"));
            Wheel(Center(_playerCard.Slider), 120); Run(2);
            Check("the wheel elsewhere is still the volume", music.Volume > loudAtSeek && sought.Count == 1);
            sought.Clear(); Down(AtTime(0.5)); ShowPlayer(Timed("After", 0, 200), music); Run(2); Up(AtTime(0.5)); Run(3);
            Check("a place chosen as the next track began is not given to it", sought.Count == 0 && _playerCard.Track.Title == "After" && passedT.Text == "0:00");
            Down(AtTime(0.25)); Up(AtTime(0.25)); Down(AtTime(0.25)); Up(AtTime(0.25)); Run(2);
            Check("a double click on the time stays there", passedT.Text == "0:50");
            ShowPlayer(Covered("Tall", wideCover), music); Run();
            { var coveredTime = Timed("Tall", 5025, 7265); coveredTime.Cover = wideCover; ShowPlayer(coveredTime, music); Run(); _root.UpdateLayout(); }
            Check("with a cover the line keeps its 16, an hour is written out", Near(SeekLine(), 24 + 36 + 16 + 2, 0.6) && Near(_cardBottom.Value - _cardTop.Value, plainH + 49, 0.2) && passedT.Text == "1:23:45" && wholeT.Text == "2:01:05");
            int playedBefore = sent.Count;
            Click(Part(new Point(PlayerCard.AtPlay.X, PlayerCard.AtPlay.Y + 49)));
            Check("the buttons work under the time", sent.Count == playedBefore + 1);
            _playerCard.SeekTo -= hears;
            {
                var zero = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc); DateTime After(double s) => zero.AddSeconds(s);
                Track Told1(double at, double when, bool plays) => new Track { Title = "S", CanSeek = true, Playing = plays, Duration = TimeSpan.FromSeconds(100), Position = TimeSpan.FromSeconds(at), At = After(when), Told = (TimeSpan.FromSeconds(at), After(when)) };
                double Sec(Track s, double when) => s.Now(After(when)).TotalSeconds;
                var told0 = Told1(10, 0, true);
                Check("between two reports the time runs by the clock, up to the end; paused it stands", Sec(told0, 7) == 17 && Sec(told0, 500) == 100 && Sec(Told1(10, 0, false), 7) == 10);
                var toldOff = Told1(10, 0, false); toldOff.Follow(told0, After(20));
                var toldAgain = Told1(10, 0, true); toldAgain.Follow(toldOff, After(50));
                Check("an app that pauses without telling the time stays where the clock was", Sec(toldOff, 40) == 30 && Sec(toldAgain, 55) == 35);
                var twitch = Told1(17.2, 7, true); twitch.Follow(told0, After(8)); var toldFar = Told1(60, 7, true); toldFar.Follow(told0, After(8));
                Check("a report that differs by a moment does not move it, a real jump does", twitch.Position == told0.Position && twitch.At == told0.At && Sec(toldFar, 8) == 61);
                var put = told0.Moved(TimeSpan.FromSeconds(50)); var oldNews = Told1(10, 0, true); oldNews.Follow(put, put.At);
                Check("an old report after a jump does not bring it back", oldNews.Position.TotalSeconds == 50);
            }
            ShowPlayer(null, null);
            Check("a short title stands still, a long one runs", !new Marquee("T", 13, FontWeights.SemiBold, Brushes.White, 141).Runs
                  && new Marquee(string.Concat(Enumerable.Repeat("Длинное название ", 5)), 13, FontWeights.SemiBold, Brushes.White, 141).Runs);
            var tabs = new[] { "Почта", "(19) САМЫЙ ЁМКИЙ ОБЗОР – ЧАСТЬ 2 - YouTube", "Самый ёмкий обзор - Поиск в Google" };
            {
                int Chosen(string shown, string sounds, params (string, bool)[] all) => PlayerService.Choose(all, shown, s => s == sounds);
                const string store = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";
                Check("the player is Spotify, also paused while the browser plays", Chosen("Chrome", "Chrome", ("Chrome", true), ("Spotify.exe", false)) == 1 && Chosen("Chrome", "Chrome", ("Chrome", true), (store, false)) == 1);
                int Given(string to, string shown, string sounds, params (string, bool)[] all) => PlayerService.Choose(all, shown, s => s == sounds, s => s == to);
                Check("the player stays with the browser it was given to, also paused, over Spotify and a video", Given("MSEdge", "Chrome", "Chrome", ("Chrome", true), ("Spotify.exe", true), ("MSEdge", false)) == 2);
                Check("while that browser has nothing open, it chooses as always", Given("MSEdge", "", "Chrome", ("Chrome", true), ("Spotify.exe", false)) == 1);
                _settings.PlayerApp = "msedge.exe"; bool givenTo = IsPlayerApp("MSEdge") && !IsPlayerApp("Chrome") && !IsPlayerApp(null) && PlayerAppName() == "Microsoft Edge";
                _settings.PlayerApp = ""; Check("the browser is known by the name it gives Windows", givenTo && !IsPlayerApp("MSEdge") && PlayerAppName() == Loc.S("Авто", "Auto"));
                Check("without Spotify: what sounds, then what plays, then what was shown", Chosen("A", "B", ("A", true), ("B", true)) == 1 && Chosen("A", "", ("A", false), ("B", true)) == 1
                      && Chosen("B", "", ("A", true), ("B", true)) == 1 && Chosen("B", "", ("A", false), ("B", false)) == 1 && Chosen(null, "", ("A", false)) == -1 && Chosen(null, "") == -1);
            }
            Check("the tab is found by its title, Й and Ё included", SourceOpener.Pick(tabs, "САМЫЙ ЁМКИЙ ОБЗОР - ЧАСТЬ 2", "Канал") == 1 && SourceOpener.Pick(tabs, "Другое", "") == -1);
            Check("a short title is not found inside another word", SourceOpener.Pick(new[] { "Google", "Go (Official Video) - YouTube" }, "Go", "Band") == 1);

            // the tray menu closes without a second Close while it is closing
            bool trayOk = true;
            try
            {
                ShowTrayMenu(new System.Drawing.Point(1700, 1040), () => { });
                Run(10);
                var src = PresentationSource.FromVisual(this);
                double sy = src?.CompositionTarget.TransformFromDevice.M22 ?? 1;
                bool shown = _tray != null && _tray.IsVisible && _tray.Top + _tray.ActualHeight - TrayShadow <= 1040 * sy + 1 && _tray.ActualHeight > 150;
                var items = ((StackPanel)((Border)_tray.Content).Child).Children.OfType<ABorder>().Select(b => AutomationProperties.GetName(b)).ToList();
                _tray.Activate(); _tray.Close(); Run(10);
                trayOk = shown && _tray == null && !items.Any(n => n.StartsWith(Loc.S("Микрофон", "Microphone")));
            }
            catch (Exception ex) { trayOk = false; log.Add("     " + ex.Message); }
            Check("the tray menu opens upwards from the pointer and closes; it has no microphone item", trayOk);

            // the shortcuts page
            bool wasOpen = _big == Big.Settings;
            OpenPanel(Big.Settings); Run();
            OpenSection(_keysPage, false); Run();
            Check("the shortcuts page lists every action", _page == _keysPage && _keysPage.Visibility == Visibility.Visible && _hotkeyRows.Count == HotkeyActions.Length);
            StartRecording(1);
            Check("a click on a row waits for keys", _recording == 1);
            OpenSection(_playerPage, false);
            Check("leaving the page stops waiting", _recording == -1);
            OpenSection(_keysPage, false); Run();
            StartRecording(1);
            Collapse(); Run();
            Check("the panel folding stops waiting for keys", _recording == -1);
            StopRecording();
            Expand(); Run();
            if (wasOpen) { OpenPanel(Big.Settings); Run(); }

            // devices
            using (var hub = System.Text.Json.JsonDocument.Parse(@"[{""id"":""a"",""state"":""ACTIVE"",""displayName"":""Half"",""capabilities"":{""hasBatteryStatus"":true}},
                {""id"":""b"",""state"":""ACTIVE"",""displayName"":""Broken"",""capabilities"":{""hasBatteryStatus"":true}},
                {""id"":""c"",""state"":""ACTIVE"",""displayName"":""Good"",""capabilities"":{""hasBatteryStatus"":true}}]"))
            {
                string got = "";
                try
                {
                    got = string.Join(" ", BatteryService.GHubDevices(hub.RootElement, p => System.Text.Json.JsonDocument.Parse(
                        "{\"payload\":{\"percentage\":" + (p.Contains("/a/") ? "55.4" : p.Contains("/b/") ? "\"?\"" : "80") + "}}")).Select(d => d.Name + d.Percent));
                }
                catch (Exception ex) { log.Add("     " + ex.Message); }
                Check("a Logitech device with an odd charge does not hide the others", got == "Half55 Good80");
            }
            string odd = "";
            try { using var req = System.Text.Json.JsonDocument.Parse(BatteryService.GHubRequest("/battery/a\"b/state")); odd = req.RootElement.GetProperty("path").GetString(); }
            catch (System.Text.Json.JsonException) { }
            Check("a device id with a quote stays inside the request", odd == "/battery/a\"b/state");
            Check("the AirPods case starting to charge is a change", new BatteryService.AppleReading { ChargingCase = true }.Differs(new BatteryService.AppleReading())
                  && !new BatteryService.AppleReading().Differs(new BatteryService.AppleReading()));

            // mixer
            SetHovered(null); Run();
            Click(Foot(2));
            Check("the mixer opens with the system and every app", _big == Big.Mixer && _mixer.Apps.SequenceEqual(_audio.MixerApps()) && _mixer.Apps.Count() == 6 && Near(_cardW.Value, MixerPanel.TotalW - Dim.ColW, 0.1));
            UpdateLayout();
            var askew = new List<string>();
            foreach (var a in _mixer.Apps)
            {
                var (sign, name) = _mixer.PartsOf(a);
                double signMid = Center(sign).Y, letters = In(name, 0, 0).Y + name.FontFamily.Baseline * name.FontSize - Ui.CapHeight(name) / 2, lineTop = Center(_mixer.SliderOf(a)).Y - MiniSlider.Line / 2;
                double boxLeft = Center(sign).X - Dim.RingIcon / 2, titleLeft = In(_mixer.Title, 0, 0).X;
                if (!Near(letters, signMid, 0.6) || !Near(lineTop - signMid - Dim.RingIcon / 2, 12, 0.6) || !Near(boxLeft, titleLeft, 0.6) || !Near(In(_mixer.SliderOf(a), 0, 0).X, titleLeft, 0.6)
                    || !Near(In(name, 0, 0).X - boxLeft - Dim.RingIcon, Dim.Gap, 0.6) || name.FontSize != Ui.FsHeading)
                    askew.Add($"{a.Name} icon {signMid:0.0} {boxLeft:0.0} text {letters:0.0} line {lineTop:0.0}");
            }
            Check("the mixer: the icon and the name are in one line, the slider is 12 under them, all begin where the title does " + string.Join("; ", askew), askew.Count == 0);
            Check("the mixer: the names are Medium, the title is Bold", _mixer.Apps.All(x => _mixer.PartsOf(x).name.FontWeight == FontWeights.Medium) 
                && ((Typeface)typeof(TrackedText).GetField("_face", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(_mixer.Title)).Weight == FontWeights.Bold);
            {
                var stack = _mixer.Apps.ToList();
                var between = stack.Zip(stack.Skip(1), (up, low) => Center(_mixer.PartsOf(low).icon).Y - Dim.RingIcon / 2 - Center(_mixer.SliderOf(up)).Y - MiniSlider.Line / 2).ToList();
                Check("the mixer: 16 from a line to the next icon " + string.Join(" ", between.Select(g => g.ToString("0.0"))), between.Count == 5 && between.All(g => Near(g, 16, 0.1)));
                // the pointer just over and just under the border of two rows
                bool Hits(double y, FrameworkElement row) { for (var h = _root.InputHitTest(new Point(Center(_mixer.SliderOf(stack[0])).X, y)) as DependencyObject; h != null; h = VisualTreeHelper.GetParent(h)) if (h == row) return true; return false; }
                var rowsOf = stack.Select(x => (FrameworkElement)VisualTreeHelper.GetParent(_mixer.SliderOf(x))).ToList();
                double border = rowsOf[1].TranslatePoint(new Point(), _root).Y;
                Check("the mixer: a slider does not take the pointer from the next row", Hits(border - 0.5, rowsOf[0]) && Hits(border + 0.5, rowsOf[1]) && Hits(border + 2, rowsOf[1]));
                var lastPill = _mixer.SliderOf(stack[^1]); var window = (FrameworkElement)VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(rowsOf[^1]));
                double pillEnds = lastPill.TranslatePoint(new Point(0, lastPill.ActualHeight / 2 + MiniSlider.PillH / 2), window).Y;
                Check($"the mixer: the pill of the last row is not cut ({pillEnds:0.0} of {window.ActualHeight:0.0})", pillEnds <= window.ActualHeight + 0.05);
            }
            {
                // the pictures and the signs are as large as in the rings of the column
                double Drawn(FrameworkElement host) => host is Image ? host.ActualWidth : Below(host).OfType<VectorIcon>().First().ActualWidth;
                var sizesOff = _mixer.Apps.Where(x => _mixer.PartsOf(x).icon is Image or SlashHost && !Near(Drawn(_mixer.PartsOf(x).icon), x.Mono ? 20 : Dim.RingIcon, 0.1)).Select(x => $"{x.Name} {Drawn(_mixer.PartsOf(x).icon):0.0}").ToList();
                Check("the mixer: the icons are as large as in the column " + string.Join("; ", sizesOff), sizesOff.Count == 0);
            }
            Check("the mixer: the title is at the top, the rows are 55 apart", In(_mixer.Title, 0, 0).Y < In(_mixer.PartsOf(_mixer.Apps.First()).icon, 0, 0).Y
                && Near(Center(_mixer.SliderOf(_mixer.Apps.ElementAt(1))).Y - Center(_mixer.SliderOf(_mixer.Apps.First())).Y, 55, 0.1) && Near(_mixer.Needed, 56 + 6 * 55 + 68, 0.1));
            Check("the mixer: no empty room under the rows, the button stays in its corner", Near(_cardBottom.Value - _cardTop.Value, _mixer.Needed, 1) && Near(Center(_gear).Y, _cardBottom.Value - Dim.G - Dim.Ring / 2, 1));
            {
                var micName = _mixer.PartsOf(_audio.Mic).name; string micOn = micName.Text;
                _audio.Mic.Mute = true; Run(); string micOff = micName.Text; _audio.Mic.Mute = false; Run();
                Check("the mixer: the microphone says it is off, and has its name back when it is on", micOn == Loc.S("Микрофон", "Microphone") && micOff == Loc.S("Микрофон выключен", "Microphone off") && micName.Text == micOn);
                (double, double, double) KnobOf(MiniSlider m)
                {
                    m.Show(m.Value); m.UpdateLayout();
                    var parts = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                    var pill = (Border)m.GetType().GetField("_knob", parts).GetValue(m);
                    pill.BeginAnimation(WidthProperty, null); pill.BeginAnimation(HeightProperty, null);
                    return (pill.Width, pill.Height, ((TextBlock)pill.Child).FontSize);
                }
                var knobHere = KnobOf(_mixer.SliderOf(_audio.Mic));
                Check($"the mixer: the knob and its number are as large as in the cards {knobHere}", knobHere == KnobOf(_hcSlider) && knobHere.Item3 == Ui.FsFootnote);
                foreach (var m in new[] { _mixer.SliderOf(_audio.Mic), _hcSlider }) m.GetType().GetMethod("Morph", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(m, new object[] { false, false });
            }
            { var (pillTight, pillSeen) = TightSliders(); Check($"the pill keeps clear of the letters: mixer ({pillSeen}) " + pillTight, pillTight == "" && pillSeen == 6); }
            var s = _mixer.SliderOf(app);
            Check("its sliders begin under the icons and end where those of the cards do", s.ActualWidth == MixerPanel.SliderW && Near(In(s, 0, 0).X, In(_mixer.Title, 0, 0).X, 0.1) && Near(Edge - In(s, 0, 0).X - s.ActualWidth, CardPadR, 0.1));
            double other = music.Volume;
            Down(Center(s));
            Check("a mixer slider sets 50 %", Near(app.Volume, 0.5) && s.Dragging);
            Check("its knob shows the number, the others do not", s.ShowsValue && !_mixer.SliderOf(music).ShowsValue);
            Move(In(s, s.ActualWidth * 0.9, 200));
            Check("the drag stays on its app", app.Volume > 0.8 && music.Volume == other);
            Up(at); Run();
            Click(Center((FrameworkElement)_mixer.IconOf(app)));
            Check("click on the icon mutes", app.Mute);
            {
                var rowName = _mixer.PartsOf(app).name; double keptVol = app.Volume; app.Mute = false; Run(); app.Mute = true; for (int k = 0; k < 4; k++) Frame(1 / 60.0); double midWay = s.Value;
                Run(); Color greyName = ((SolidColorBrush)rowName.Foreground).Color;
                Check("the mixer: without sound the knob goes to the beginning, the volume is kept", midWay > 0.02 && midWay < keptVol - 0.02 && s.Value == 0 && !s.ShowsValue && app.Volume == keptVol && keptVol > 0.8);
                Check("the mixer: the name turns grey, the others do not", greyName == Theme.MutedName && ((SolidColorBrush)_mixer.PartsOf(music).name.Foreground).Color == Theme.Text.Color);
                OpenPanel(Big.None); Run(); OpenPanel(Big.Mixer); Frame(1 / 60.0);
                Check("the mixer: opened again, it stands muted at once", s.Value == 0 && ((SolidColorBrush)rowName.Foreground).Color == Theme.MutedName);
                Run();
            }
            Click(Center((FrameworkElement)_mixer.IconOf(app)));
            Check("and unmutes", !app.Mute);
            Run(); Check("the mixer: with the sound the knob and the name come back", Near(s.Value, app.Volume, 0.005) && ((SolidColorBrush)_mixer.PartsOf(app).name.Foreground).Color == Theme.Text.Color);
            PressAndLeave(Center((FrameworkElement)_mixer.IconOf(app)));
            Check("leaving the icon cancels the click", !app.Mute);
            double v0 = app.Volume;
            Wheel(Center(_mixer.SliderOf(app)), -120);
            Check("the wheel changes the volume of the row", Near(app.Volume, v0 - 0.01));
            _settings.HideInactive = true;
            _settings.Hidden.Add(new HiddenApp { Key = app.PinKey, Name = app.Name });
            SyncItems(); Run();
            Check("a hidden or silent app stays in the mixer", _mixer.Apps.Contains(app) && _mixer.Apps.Count() == 6 && !_audio.VisibleApps(_settings).Contains(app));
            _settings.HideInactive = false;
            _settings.Hidden.Clear();
            Click(Foot(0));
            Check("the mixer closes", !PanelOpen && _cardW.Value == 0);
            Click(Foot(0));
            Check("the gear still opens settings", _big == Big.Settings);
            OpenPanel(Big.None); Run();

            // the keyboard and the screen reader
            Collapse(); Run(); StartKeys(); Expand(); Run();
            RingItem RingOf(AudioApp a) => ItemOf(a);
            void Press(Key k, bool shift = false) { OnKey(k, shift); Run(); }
            AutomationPeer Peer(FrameworkElement el) => UIElementAutomationPeer.CreatePeerForElement(el);
            string Say(FrameworkElement el) => Peer(el)?.GetName() ?? "";
            var nameless = new List<string>();
            void Named(string where)
            {
                foreach (var e in Stops()) if (Say(e).Trim().Length == 0 || Peer(e).GetAutomationControlType() is AutomationControlType.Custom or AutomationControlType.Pane) nameless.Add(where + " " + e.GetType().Name);
            }
            static IEnumerable<DependencyObject> Below(DependencyObject o)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
                {
                    var child = VisualTreeHelper.GetChild(o, i);
                    yield return child;
                    foreach (var d in Below(child)) yield return d;
                }
            }
            void TabTo(FrameworkElement el) { for (int i = 0; i < 40 && _focus != el; i++) Press(System.Windows.Input.Key.Tab); }
            Check("keys start at the first ring, its card is open", _focus == RingOf(_audio.Master).Root && _hovered?.App == _audio.Master && _focusRing.IsVisible);
            Named("master");
            Press(System.Windows.Input.Key.Escape);
            {
                // just added, not laid out yet: it has no size, and its frame would be less than nothing
                var fresh = new Border();
                Access.Add(fresh).PadY = -2;   // like the sliders of the mixer
                var (f, k, x) = (_focus, _keys, _expanded);
                _root.Children.Add(fresh); fresh.Measure(new Size(0, 0)); fresh.Arrange(new Rect());
                (_focus, _keys, _expanded) = (fresh, true, true);
                string thrown = null;
                try { FrameFocus(); } catch (Exception ex) { thrown = ex.GetType().Name; }
                Check("the frame waits for a control that has no size yet: " + thrown, thrown == null && !_focusRing.IsVisible);
                _root.Children.Remove(fresh); (_focus, _keys, _expanded) = (f, k, x);
            }
            Check("Esc folds the panel", !_expanded && !_keys && !_focusRing.IsVisible);
            StartKeys(); Expand(); Run();
            TabTo(RingOf(app).Root);
            Check("Tab reaches an app and opens its card", _hovered?.App == app && _cardW.Value > 100);
            Named("card");
            app.Volume = 0.5f; app.Mute = false; Run();
            Press(System.Windows.Input.Key.Up); Press(System.Windows.Input.Key.PageUp);
            Check("arrows and page keys change its volume", Near(app.Volume, 0.61));
            Press(System.Windows.Input.Key.Home); double low = app.Volume; Press(System.Windows.Input.Key.End);
            Check("Home and End go to the ends", low == 0 && Near(app.Volume, 1));
            app.Volume = 0.5f;
            Press(System.Windows.Input.Key.Space);
            Check("Space mutes, the name says so", app.Mute && Say(RingOf(app).Root).Contains("выключен"));
            Press(System.Windows.Input.Key.Enter);
            var ringPeer = Peer(RingOf(app).Root);
            Check("a ring is a slider with a name and a value", !app.Mute && ringPeer.GetAutomationControlType() == AutomationControlType.Slider && ringPeer.GetName().StartsWith(app.Name) && ((IRangeValueProvider)ringPeer.GetPattern(PatternInterface.RangeValue)).Value == 50);
            ((IRangeValueProvider)ringPeer.GetPattern(PatternInterface.RangeValue)).SetValue(70); await Task.Delay(50); Run();
            Check("a screen reader sets the volume", Near(app.Volume, 0.7));
            Press(System.Windows.Input.Key.Apps); Named("menu");
            Check("the menu key opens the actions", _menuOpen);
            Press(System.Windows.Input.Key.Escape);
            Check("Esc closes only them", !_menuOpen && _expanded && _focus == RingOf(app).Root);
            Press(System.Windows.Input.Key.Apps); Press(System.Windows.Input.Key.Tab); Press(System.Windows.Input.Key.Tab);
            var pin = Stops().First(e => Access.Of(e).On != null);
            TabTo(pin);
            var pinPeer = (IToggleProvider)Peer(pin).GetPattern(PatternInterface.Toggle);
            var was = pinPeer.ToggleState;
            Press(System.Windows.Input.Key.Space); bool turned = pinPeer.ToggleState != was; Press(System.Windows.Input.Key.Space);
            Check("a switch is a check box that Space turns", turned && pinPeer.ToggleState == was);
            Press(System.Windows.Input.Key.Tab);
            Check("the next stop is \"heard in solo\"", _focus == _hcHeard && Access.Of(_hcHeard).On != null);
            Press(System.Windows.Input.Key.Tab); Press(System.Windows.Input.Key.Enter); Named("undo");
            Check("hiding an app moves the focus to the undo", _settings.IsHidden(app.PinKey) && _focus != null && _hc.IsAncestorOf(_focus));
            await Task.Delay(350); Press(System.Windows.Input.Key.Enter);
            Check("which brings it back", !_settings.IsHidden(app.PinKey) && _focus != null);
            TabTo(_playerCard.Button); Named("player");
            Check("the player button opens its card", _extra == Extra.Player);
            TabTo(_batBtn); Named("devices");
            Check("the devices button says what it shows", _extra == Extra.Devices && Say(_batBtn).Contains("%"));
            Press(System.Windows.Input.Key.Tab, true);
            Check("Shift+Tab goes back", _focus == _mixBtn);
            Press(System.Windows.Input.Key.Enter); Named("mixer");
            Check("Enter opens the mixer, the focus is inside", _big == Big.Mixer && _focus != null && _mixer.IsAncestorOf(_focus));
            var pictures = Below(_mixer).OfType<Image>().ToList();
            Check("the pictures of the apps are not read out, their names are", pictures.Count > 0 && pictures.All(p => Peer(p) == null));
            TabTo(_mixer.SliderOf(music)); double mv = music.Volume = 0.5f; OnKey(System.Windows.Input.Key.Up); Frame(1 / 60.0); OnKey(System.Windows.Input.Key.Up); Frame(1 / 60.0); Press(System.Windows.Input.Key.Down);
            Check("arrows change a mixer row by 1 %", Near(music.Volume, mv + 0.01));
            for (int i = 0; i < 9; i++) OnKey(System.Windows.Input.Key.Up, false, true);
            Check("a held arrow goes on", Near(music.Volume, mv + 0.1));
            Press(System.Windows.Input.Key.Escape);
            Check("Esc returns to the mixer button", !PanelOpen && _expanded && _focus == _mixBtn);
            TabTo(_gear); Press(System.Windows.Input.Key.Enter); Named("settings");
            var sideRows = _sections.Select(s => (FrameworkElement)s.Row).ToList();
            Check("the settings take the focus, on the row of the open section", _big == Big.Settings && _focus == _at.Row && Say(_focus).EndsWith(", выбрано"));
            foreach (var each in _sections) { OpenSection(each.Page, false); Run(2); UpdateLayout(); Named("section " + each.En); }
            OpenSection(_playerPage, false); Run(2); UpdateLayout();
            var rows = Stops();
            Check("every row of the column is reached, one of them says that it is open", rows.Take(11).SequenceEqual(sideRows) && sideRows.Count(e => Say(e).EndsWith(", выбрано")) == 1 && rows.Contains(_gear) && rows.Skip(11).Any(_playerPage.IsAncestorOf));
            FocusOn(_at.Row); Press(System.Windows.Input.Key.Down); bool stepped = _focus == sideRows[2] && _page == _playerPage;
            Press(System.Windows.Input.Key.Enter); Run(5);
            Check("the arrows walk through the column, Enter opens a section and the focus stays", stepped && _page == _discordPage && _focus == sideRows[2] && Say(_focus) == "Discord, выбрано");
            Press(System.Windows.Input.Key.Tab); bool intoSection = _discordPage.IsAncestorOf(_focus); Press(System.Windows.Input.Key.Tab, true);
            Check("Tab leads from the column into the section in one step, Shift+Tab back to its row", intoSection && _focus == sideRows[2]);
            Press(System.Windows.Input.Key.Escape); bool closedOnce = !PanelOpen; Press(System.Windows.Input.Key.Escape);
            Check("Esc closes the settings, and then everything", closedOnce && !_expanded);
            Check("everything has a name and a role " + string.Join(", ", nameless), nameless.Count == 0);
            var hiddenNow = new FrameworkElement[] { _gear, _side, _mixBtn, _batBtn, _hc }.Concat(_items.Select(i => (FrameworkElement)i.Root)).Count(e => e.IsVisible);
            Check("nothing of the folded panel is left for a screen reader", hiddenNow == 0);

            // the log
            var about = System.Diagnostics.FileVersionInfo.GetVersionInfo(Environment.ProcessPath);
            Check("the program is called Hubby: window, tray, Task Manager", Title == "Hubby" && Program.AppName == "Hubby" && about.FileDescription == "Hubby" && about.ProductName == "Hubby"
                && System.IO.Path.GetFileName(Environment.ProcessPath) == "Hubby.exe" && System.Diagnostics.Process.GetCurrentProcess().ProcessName == "Hubby");
            string logFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "EdgeMixer-test-" + Guid.NewGuid().ToString("N"), "test.log");
            try
            {
                await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() => { for (int i = 0; i < 40; i++) Log.Append(logFile, $"{t}.{i}"); })));
                int written = System.IO.File.ReadAllLines(logFile).Length;
                Check($"threads that write to the log at once lose nothing ({written} of 320)", written == 320);
            }
            finally { System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(logFile), true); }

            // the theme that follows Windows
            var askWindows = Theme.WindowsLight;
            bool light = false;
            Theme.WindowsLight = () => light;
            SetTheme(Theme.AsWindows);
            bool darkFirst = Theme.Current == 0 && _settings.Theme == Theme.AsWindows;
            light = true; FollowWindows();
            Check("the theme goes light and dark with Windows", darkFirst && Theme.Current == 2);
            SetTheme(3); light = false; FollowWindows();
            Check("a theme chosen by hand stays", Theme.Current == 3 && _settings.Theme == 3);
            Check("the choice survives saving", AppSettings.Parse("{\"Theme\":4}", out var bad4).Theme == Theme.AsWindows && bad4 == null && AppSettings.Parse("{\"Theme\":5}", out _).Theme == 0);
            Theme.WindowsLight = askWindows;
            SetTheme(0);

            // what is new among the sound devices
            var speakers = new SoundDevice("s", "Динамики", SoundKind.Speakers);
            var desk = new SoundDevice("m", "Микрофон", SoundKind.Mic);
            var pods = new SoundDevice("p", "Наушники (AirPods Pro)", SoundKind.Headphones);
            var podsMic = new SoundDevice("pm", "Микрофон (AirPods Pro)", SoundKind.Mic);
            SoundState Has(string output, string mic, params SoundDevice[] all) => new SoundState(all, output, mic);
            var alone = Has("s", "m", speakers, desk);
            var worn = Has("p", "pm", podsMic, speakers, desk, pods);
            Check("headphones with a microphone are one piece of news", SoundState.Compare(alone, worn) == new DeviceNews(DeviceChange.Connected, pods));
            Check("when they go it says where the sound is now", SoundState.Compare(worn, alone) == new DeviceNews(DeviceChange.Gone, pods, "Динамики"));
            Check("but not when the sound was elsewhere", SoundState.Compare(Has("s", "m", speakers, desk, pods), alone) == new DeviceNews(DeviceChange.Gone, pods));
            Check("a microphone alone is news too", SoundState.Compare(alone, Has("s", "m", speakers, desk, podsMic)) == new DeviceNews(DeviceChange.Connected, podsMic));
            Check("so are another output and another microphone", SoundState.Compare(Has("s", "m", speakers, desk, pods, podsMic), Has("p", "m", speakers, desk, pods, podsMic)) == new DeviceNews(DeviceChange.Output, pods)
                  && SoundState.Compare(Has("s", "m", speakers, desk, podsMic), Has("s", "pm", speakers, desk, podsMic)) == new DeviceNews(DeviceChange.Mic, podsMic));
            Check("the first look and the same devices are not", SoundState.Compare(null, worn) == null && SoundState.Compare(alone, Has("s", "m", desk, speakers)) == null);
            Check("the charge of the earbuds is the lower one, without the case", SoundState.ChargeOf(pods, SampleDevices()) == 90 && SoundState.ChargeOf(speakers, SampleDevices()) == null);
            _sound = null;
            bool quiet = TakeDevices(alone) == null;
            Check("devices that come are told about", quiet && TakeDevices(worn)?.Device == pods && _sound == worn);
            _settings.DeviceAlerts = false;
            bool off = TakeDevices(alone) == null;
            _settings.DeviceAlerts = true;
            Check("the setting turns it off", off && TakeDevices(worn) != null);
            var myOutputs = _audio.TestOutputs;
            _audio.TestOutputs = new List<AudioService.OutputDevice> { new AudioService.OutputDevice { Id = "s", Name = "s" }, new AudioService.OutputDevice { Id = "p", Name = "p", IsDefault = true } };
            await SwitchOutput("s");
            Check("an output chosen in EdgeMixer is not news", TakeDevices(Has("s", "pm", podsMic, speakers, desk, pods)) == null && TakeDevices(worn)?.What == DeviceChange.Output);
            _audio.TestOutputs = myOutputs;

            // the drop
            int Panels() => new FrameworkElement[] { _gear, _side, _mixBtn, _batBtn, _playerCard.Button, _hc }.Concat(_items.Select(i => (FrameworkElement)i.Root)).Count(e => e.IsVisible);
            bool never = true;
            void Steps(int n) { for (int i = 0; i < n; i++) { Frame(1 / 60.0); never &= Panels() == 0; } }
            _said = null;
            ShowNews(new DeviceNews(DeviceChange.Connected, pods), 84); Steps(120);
            Check("the handle flows out into a drop with the news", !_expanded && Near(_colW.Value, _dropW, 0.1) && Near(_colH.Value, DropH, 0.1) && _drop.IsVisible && _drop.Opacity == 1
                  && _dropName.Text == pods.Name && _dropWhat.Text == "Подключено" && _dropCharge.Text == "84%");
            Check("a screen reader hears it", _said == pods.Name + ", Подключено, 84%");
            double wide = _dropW;
            ShowNews(new DeviceNews(DeviceChange.Gone, pods, "Динамики"), null); Steps(120);
            Check("the next one takes the drop over", _dropWhat.Text == "Отключено. Звук: Динамики" && !_dropCharge.IsVisible && Near(_colW.Value, _dropW, 0.1) && _dropW != wide);
            ShowNews(new DeviceNews(DeviceChange.Gone, LongDevice, LongDevice.Name), null); Steps(120);
            Check($"long names are cut to the window ({_dropW})", _dropW < WinW - 100 && _dropW > 300);
            RunHotkey("mic");
            Check("a key pressed meanwhile shows its plate clear of the drop", Canvas.GetTop(_osd) >= _colCY.Value + DropH / 2 && Canvas.GetLeft(_osd) > 0);
            ShowOsd(IconKind.Mic, null, "A", ""); double shortLeft = Canvas.GetLeft(_osd); ShowOsd(IconKind.Mic, null, "A much longer name", "");
            Check("a longer text moves the plate at once", Canvas.GetLeft(_osd) < shortLeft - 60);
            FoldDrop(); Steps(200);
            Check("and flows back into the handle", Near(_colW.Value, HandleW, 0.1) && Near(_colH.Value, HandleH, 0.1) && !_drop.IsVisible && !Frame(1 / 60.0));
            Check("nothing of the panel shows on the way", never);
            ShowNews(new DeviceNews(DeviceChange.Connected, pods), 84); Run();
            ShowPanel();
            bool mixed = false;
            for (int i = 0; i < 120; i++) { Frame(1 / 60.0); mixed |= _newsAt == NewsAt.Handle && _drop.Opacity > 0.3 && _gear.Opacity > 0.3; }
            Check("the panel opens out of the drop, their contents never mix", !mixed && _expanded && Near(_colW.Value, Dim.ColW, 0.1) && _gear.Opacity == 1);
            Check("and the news goes on at the devices button", _newsOut && _drop.IsVisible && _dropName.Text == pods.Name);
            Run(300);
            Check("for a moment", _told == null && !_drop.IsVisible && _newsW.Value < 0.5);

            // the panel is open: a card out of the devices button
            double LeftOf(FrameworkElement el) => el.TranslatePoint(new Point(), _root).X;
            double MidOf(FrameworkElement el) => el.TranslatePoint(new Point(0, el.ActualHeight / 2), _root).Y;
            void Tick(int n) { for (int i = 0; i < n; i++) Frame(1 / 60.0); _root.UpdateLayout(); }
            var phones = new DeviceNews(DeviceChange.Connected, pods);
            _osd.BeginAnimation(UIElement.OpacityProperty, null); _osd.Visibility = Visibility.Collapsed;
            ShowNews(phones, 84); Tick(90);
            Check("with the panel open the news flows out of the devices button, there is no plate", _newsOut && !_osd.IsVisible && _drop.Opacity == 1 && Near(_colW.Value, Dim.ColW, 0.1)
                  && Near(_newsW.Value, _dropW, 0.5) && _mode == CardMode.None && _cardW.Value < 0.5 && Near(_shape.NewsBottom - _shape.NewsTop, DropH, 0.2) && Near((_shape.NewsTop + _shape.NewsBottom) / 2, MidOf(_batBtn), 0.2));
            Check("its words stand in the middle of the card and clear of its ends", Near(MidOf(_dropRow), MidOf(_batBtn), 0.6) && Near(LeftOf(_dropRow), Edge - Dim.ColW - _dropW + CardPadL, 0.6)
                  && LeftOf(_dropRow) + _dropRow.ActualWidth <= Edge - Dim.ColW - DropPadR + 1 && _dropName.Text == pods.Name && _dropWhat.Text == "Подключено" && _dropCharge.Text == "84%" && !_dropIcon.IsVisible);
            Check("the button shows the device instead of the battery, in a green arc as long as its charge", ((VectorIcon)_newsIcon.Children[0]).Kind == IconKind.Headphones && _newsIcon.Opacity > 0.99 && _batIcon.Opacity == 0
                  && _newsArc.Opacity == 1 && Near(_newsRun.Value, 0.84, 0.001) && _newsArc.Stroke == Theme.Charge);
            ShowNews(phones, 85); Tick(2);
            Check("the charge that comes later does not start it again", _newsRun.Value >= 0.84 && _newsRun.Value <= 0.85 && _dropCharge.Text == "85%" && _newsOut);
            Tick(300);
            Check("then the battery is back", _mode == CardMode.None && !_drop.IsVisible && _newsIcon.Opacity == 0 && _batIcon.Opacity == 1 && _newsArc.Opacity == 0);
            ShowNews(new DeviceNews(DeviceChange.Gone, pods), null); Tick(8);
            double part = _newsRun.Value; Tick(80);
            Check("gone: the circle runs back in grey", part > 0 && part < 1 && _newsRun.Value == 0 && _newsArc.Stroke == Theme.Text3 && _dropWhat.Text == "Отключено" && !_dropCharge.IsVisible);
            Tick(250);

            var someRing = _items.First(i => !i.Removing);
            SetHovered(someRing); Tick(60);
            ShowNews(phones, 84); Tick(60);
            bool Both(CardMode card, FrameworkElement what) => _mode == card && what.Opacity == 1 && _newsOut && _drop.Opacity == 1 && Near(_newsW.Value, _dropW, 0.5) && !_newsCovers
                && (_cardBottom.Value + 2 * Dim.JointFillet <= _shape.NewsTop || _cardTop.Value - 2 * Dim.JointFillet >= _shape.NewsBottom);
            Check("an open card stays, the news is beside it", Both(CardMode.Hover, _hc) && _hovered == someRing);
            Tick(250);
            Check("and goes on after it", _mode == CardMode.Hover && _hc.Opacity == 1 && _told == null && _newsW.Value < 0.5 && _newsIcon.Opacity == 0 && _batIcon.Opacity == 1);

            // the mouse itself is gone: the pointer stands still over the play button, so its card would never close
            var theMouse = new Gadget("m1", "LIGHTSPEED Receiver", DeviceKind.Mouse, "046D");
            _owners[OwnerKey(theMouse)] = new BatteryDevice { Name = "PRO X SUPERLIGHT Wireless Mouse", Kind = DeviceKind.Mouse, Vendor = "046D", Percent = 13 };
            SetHovered(null); SetExtra(Extra.Player); Tick(60);
            var restAt = new Point(Edge - Dim.ColW / 2, _colCY.Value - _colH.Value / 2 + _playerOff.Value);
            void Still(int n, Point at) { for (int i = 0; i < n; i++) { PollAt(at); Frame(1 / 60.0); } _root.UpdateLayout(); }
            var playerAt = (_cardTop.Value, _cardBottom.Value, _cardW.Value);
            bool stood = true;
            void Stand(int n) { for (int i = 0; i < n; i++) { Still(1, restAt); stood &= playerAt == (_cardTop.Value, _cardBottom.Value, _cardW.Value) && _playerCard.Opacity == 1; } }
            ShowNews(new GadgetNews(false, theMouse), null); Stand(60);
            Check("the mouse is gone: told though the pointer is stuck on the player", Both(CardMode.Player, _playerCard) && _dropName.Text == "PRO X SUPERLIGHT Mouse" && _dropWhat.Text == "Отключено" && !_dropCharge.IsVisible);
            Stand(90);
            Check("for the whole time", _newsOut);
            Stand(150);
            Check("then the button is itself again; the player has not moved", stood && _newsW.Value < 0.5 && _newsIcon.Opacity == 0 && _batIcon.Opacity == 1 && _newsArc.Opacity == 0);
            ShowNews(new GadgetNews(true, theMouse), null); Still(70, restAt);
            Check("the mouse is back: its last known charge at once, a low one in red", _dropCharge.Text == "13%" && Near(_newsRun.Value, 0.13, 0.001) && _newsArc.Stroke == Theme.BatteryLow && Both(CardMode.Player, _playerCard));
            var onNews = new Point(Edge - Dim.ColW - 60, MidOf(_batBtn));
            _leaveAt = DateTime.Now.AddSeconds(-5); Still(2, onNews);
            Check("a pointer on the news keeps the panel open", _expanded);
            ShowOsd(IconKind.Mic, null, "A", "50 %"); _root.UpdateLayout();
            double osdTop = Canvas.GetTop(_osd), osdEnd = osdTop + _osd.ActualHeight;
            Check("the plate of the keys is clear of both cards", (osdTop >= _cardBottom.Value + 11 || osdEnd <= _cardTop.Value - 11) && (osdTop >= _shape.NewsBottom + 11 || osdEnd <= _shape.NewsTop - 11));
            _osd.BeginAnimation(UIElement.OpacityProperty, null); _osd.Visibility = Visibility.Collapsed;
            Still(250, restAt);

            // no room for both: the card at the same button
            SetExtra(Extra.Devices); Tick(60);
            double stripW = _cardW.Value;
            ShowNews(new GadgetNews(false, theMouse), null); Tick(60);
            Check("the card of the same button makes way", _mode == CardMode.None && _newsCovers && _cardW.Value < 0.5 && !_stripHost.IsVisible && _newsOut && _drop.Opacity == 1);
            var inCard = new Point(Edge - Dim.ColW - 300, restAt.Y);
            _leaveAt = DateTime.Now.AddSeconds(-5); Still(2, inCard);
            Check("a pointer that rests where the covered card was keeps the panel open", _expanded && _newsOut);
            Tick(250);
            Check("and it is back after the news", _mode == CardMode.Devices && Near(_cardW.Value, stripW, 0.1) && _stripHost.Opacity == 1 && _told == null);
            _leaveAt = null;
            _owners.Clear();

            // once is enough
            SetExtra(Extra.None); SetHovered(null); Tick(60);
            ShowNews(phones, 84); Tick(20); SetHovered(someRing); Tick(60);
            Check("a ring opens its card beside the news at once", Both(CardMode.Hover, _hc));
            SetExtra(Extra.Devices); Tick(5);
            Check("the devices button leaves time to read", _newsOut && _mode == CardMode.None);
            Tick(80);
            Check("then its card opens", _mode == CardMode.Devices && _told == null);
            SetHovered(null); Tick(60);
            Check("and the news does not come again after it", _mode == CardMode.None && !_drop.IsVisible && !_newsOut);
            ShowNews(phones, 84); Tick(120); SetExtra(Extra.Devices); Tick(10); SetHovered(null); Tick(60);
            Check("nor after a look at the devices", _mode == CardMode.None && _told == null);
            ShowNews(phones, null); Tick(60); ShowNews(phones, 84); Tick(5); Collapse(); Tick(120);
            Check("nor out of the handle when the panel is left, even if the charge came late", !_dropOut && Near(_colW.Value, HandleW, 0.1));
            _testH = 1000; Placement(); ShowPanel(); Run(200); OpenPanel(Big.Settings); Run(200);   // room over the settings, or the plate tells it
            ShowNews(phones, 84); Tick(60); OpenPanel(Big.None); Tick(60);
            Check("nor at the button when a big panel is closed", _told == null && !_newsOut && !_osd.IsVisible);
            Tick(150);
            _testH = 800; Placement(); Run(200);

            // the lowest ring with its actions open reaches down to the devices button
            var lowRing = _items.Where(i => !i.Removing).OrderBy(i => i.Offset.Target).Last();
            SetHovered(lowRing); Tick(60);
            ShowNews(phones, 84); Tick(60);
            Check("the lowest ring has room beside the news", Both(CardMode.Hover, _hc));
            _menuOpen = true; Tick(60);
            Check("its actions take the room", _mode == CardMode.Hover && _hc.Opacity == 1 && _told == null && _newsW.Value < 0.5 && _cardBottom.Value + NewsGap > MidOf(_batBtn) - DropH / 2);
            ShowNews(phones, 84); Tick(60);
            Check("news that comes later goes first", _mode == CardMode.None && _newsCovers && _drop.Opacity == 1 && !_hc.IsVisible);
            Tick(250);
            Check("and the actions are open again after it", _mode == CardMode.Hover && _menuOpen && _hc.Opacity == 1);
            _dragItem = lowRing;
            ShowNews(phones, 84); Tick(60);
            Check("a drag is not interrupted, only the button tells", _mode == CardMode.Hover && _hc.Opacity == 1 && !_drop.IsVisible && _newsIcon.Opacity > 0.99);
            _dragItem = null; Tick(60);
            Check("the news comes when it ends", _newsOut && _drop.Opacity == 1);
            Tick(250);
            SetHovered(null); Tick(60);
            ShowNews(phones, 84); Tick(5); Collapse(); Tick(120);
            Check("or out of the handle, if the panel is left", !_expanded && _dropOut && _newsAt == NewsAt.Handle && _drop.Opacity == 1 && _dropIcon.IsVisible && _told == null);
            FoldDrop(); Run(200);
            ShowPanel(); Run(200);
            ShowNews(phones, 84); Tick(60); Collapse(); Tick(120);
            Check("what was seen is not told twice", !_dropOut && Near(_colW.Value, HandleW, 0.1));
            ShowPanel(); Run(200);

            _testH = 1000; Placement(); Run(200);   // room over the settings
            foreach (var big in new[] { Big.Settings, Big.Mixer, Big.Devices })
            {
                OpenPanel(big); Run(200);
                ShowNews(phones, 84); Tick(90);
                double from = _tabDown ? _cardBottom.Value : _cardTop.Value - DropH;
                Check($"an open panel, {big}: the news rises out of its edge, beside the round corner", _newsAt == NewsAt.Panel && Near(_tab.Value, DropH, 0.2) && _drop.Opacity == 1 && !_osd.IsVisible
                      && _dropW <= PanelW - Dim.PanelRadius - Dim.JointFillet && Near(MidOf(_dropRow), from + DropH / 2, 0.6) && from >= 9.9 && _dropName.Text == pods.Name);
                Tick(250);
                Check($"an open panel, {big}: and goes back", _told == null && _tab.Value < 0.1 && !_drop.IsVisible);
                OpenPanel(Big.None); Run(200);
            }
            _testH = 800; Placement(); Run(200);
            OpenPanel(Big.Mixer); Run(200);
            var longer = new SoundDevice("l", "PRO X SUPERLIGHT Mouse", SoundKind.Headphones);
            ShowNews(new DeviceNews(DeviceChange.Connected, longer), 20); Tick(90);
            Check($"the narrow mixer: the name is whole, the charge joins the second line ({_dropName.ActualWidth:0.0} of {Ui.Wanted(Ui.Styled(longer.Name, Ui.Style.Section, Theme.Text)).Width:0.0}, {_dropW:0.0} in {TabRoom:0.0}, {_dropWhat.Text})", _dropName.ActualWidth >= Ui.Wanted(Ui.Styled(longer.Name, Ui.Style.Section, Theme.Text)).Width - 0.5 && _dropWhat.Text == "Подключено, 20%" && !_dropCharge.IsVisible && _dropW <= TabRoom);
            _told = null; OpenPanel(Big.None); Run(200);
            _testH = LeastH; Placement(); Run(200); OpenPanel(Big.Settings); Run(200);
            ShowNews(phones, 84); Tick(60);
            Check("no room above the panel on a low screen: the plate", _osd.IsVisible && _osdName.Text == pods.Name && _tab.Value == 0 && _told == null);
            OpenPanel(Big.None); _testH = 800; Placement(); Run(200);
            Collapse(); Run();

            // how it is connected is no part of the name of a device with a battery
            foreach (var (raw, clean) in new[]
            {
                ("PRO X SUPERLIGHT Wireless Mouse", "PRO X SUPERLIGHT Mouse"), ("Xbox Wireless Controller", "Xbox Controller"), ("G733 LIGHTSPEED Wireless RGB Gaming Headset", "G733 LIGHTSPEED RGB Gaming Headset"),
                ("Беспроводная игровая гарнитура", "Игровая гарнитура"), ("Беспроводное устройство", "Устройство"), ("Проводное устройство", "Устройство"), ("WIRELESS KEYBOARD (Wireless)", "KEYBOARD"),
                ("Bluetooth 5.0 Mouse", "Mouse"), ("Мышь 2.4 GHz", "Мышь"), ("Kabellose Maus", "Maus"), ("Souris sans fil", "Souris"), ("Ratón inalámbrico", "Ratón"), ("ワイヤレスマウス", "マウス"), ("无线鼠标", "鼠标"),
                ("Wireless", "Wireless"), ("MX Master 3S", "MX Master 3S"), ("AirPods Pro (левый)", "AirPods Pro (левый)"), ("Wirelessly", "Wirelessly"), (null, null),
            })
                Check($"the name without the connection: {raw} ({BatteryDevice.Plain(raw)})", BatteryDevice.Plain(raw) == clean);
            var padded = new SoundDevice("w", "Динамики (PRO X Wireless Gaming Headset)", SoundKind.Headphones);
            ShowNews(new DeviceNews(DeviceChange.Connected, padded), null); bool fullName = _dropName.Text == padded.Name;
            ShowNews(new DeviceNews(DeviceChange.Connected, padded), 50); bool plainName = _dropName.Text == "Динамики (PRO X Gaming Headset)";
            ShowNews(new DeviceNews(DeviceChange.Gone, padded), null);
            Check("a sound device: only if it has a battery, also once it is gone", fullName && plainName && _dropName.Text == "Динамики (PRO X Gaming Headset)");
            FoldDrop(); Run();

            // mice, keyboards and other things that are plugged in, as Windows lists them
            GadgetPart Node(string id, char of = ' ') => new GadgetPart(id, of == 'm', of == 'k');
            Gadget Thing(string id, string name, string categories, params GadgetPart[] parts) => GadgetState.Of(id, name, categories.Split('|'), parts);
            var radio = Thing("r", "LIGHTSPEED Receiver", "Input.Keyboard|Input.Mouse", Node(@"USB\VID_046D&PID_C547\6"), Node(@"HID\VID_046D&PID_C547&MI_01&Col01\8", 'k'), Node(@"HID\VID_046D&PID_C547&MI_00\8", 'm'));
            var keys = Thing("k", "Mix 87-III", "Input.Keyboard|Input.Mouse", Node(@"USB\VID_3837&PID_300D\5"), Node(@"HID\VID_3837&PID_300D&MI_02&Col02\8", 'm'), Node(@"HID\VID_3837&PID_300D&MI_00\8", 'k'));
            var stick = Thing("u", "USB DISK 2.0", "Storage", Node(@"USB\VID_13FE&PID_4200\0"));
            Check("the receiver of a mouse is a mouse, a keyboard with a wheel a keyboard", radio?.Kind == DeviceKind.Mouse && radio.Vendor == "046D" && keys?.Kind == DeviceKind.Keyboard);
            Check("so are a paired mouse, a gamepad, a phone by cable and a stick", Thing("b", "MX Master 3", "Input.Mouse", Node(@"BTHLE\DEV_1"))?.Kind == DeviceKind.Mouse
                  && Thing("g", "Controller", "Input.Gaming", Node(@"USB\VID_045E&PID_02EA\1"))?.Kind == DeviceKind.Gamepad && Thing("i", "Apple iPhone", "Unknown", Node(@"USB\VID_05AC&PID_12A8\1"))?.Kind == DeviceKind.Phone && stick?.Kind == DeviceKind.Drive);
            Check("a program's keyboard, a headset, a screen and the radio of the computer are not", Thing("v", "HID Keyboard Device", "Input.Keyboard", Node(@"HID\VID_046D&PID_C232\2", 'k')) == null
                  && Thing("h", "PRO X", "Audio|Input", Node(@"USB\VID_046D&PID_0AAA\1")) == null && Thing("d", "Generic Monitor", "Display.Monitor|Audio", Node(@"USB\VID_1&PID_1\1")) == null
                  && Thing("n", "CSR8510 A10", "Network.Bluetooth", Node(@"USB\VID_0A12&PID_0001\1")) == null && Thing("x", "Hub", "Unknown", Node(@"USB\VID_1&PID_2\1")) == null && GadgetState.Of("y", null, null, new[] { Node(@"USB\A") }) == null);
            var superlight = new BatteryDevice { Name = "PRO X SUPERLIGHT Wireless Mouse", Kind = DeviceKind.Mouse, Vendor = "046D", Percent = 20 };
            GadgetState Plugged(params Gadget[] all) => new GadgetState(all);
            Check("the receiver is named after its mouse", Plugged(radio, keys).Own(radio, new[] { superlight }) == superlight && Plugged(radio, keys).Own(keys, new[] { superlight }) == null);
            Check("but not when there are two, or another maker's", Plugged(radio, radio with { Id = "r2" }).Own(radio, new[] { superlight }) == null && Plugged(radio).Own(radio with { Vendor = "1A2C" }, new[] { superlight }) == null);
            Check("stock names give way to plain words", stick.Title == "USB-накопитель" && radio.Title == "LIGHTSPEED Receiver" && (keys with { Name = "HID Keyboard Device" }).Title == "Клавиатура");
            _gadgets = null;
            bool still = TakeGadgets(Plugged(keys)).Count == 0;
            var plugged = TakeGadgets(Plugged(keys, radio));
            var pulled = TakeGadgets(Plugged(keys));
            Check("a mouse that comes and goes is told about", still && plugged.SequenceEqual(new[] { new GadgetNews(true, radio) }) && pulled.SequenceEqual(new[] { new GadgetNews(false, radio) }) && TakeGadgets(Plugged(keys)).Count == 0);
            _settings.DeviceAlerts = false;
            bool hushed = TakeGadgets(Plugged(keys, radio)).Count == 0;
            _settings.DeviceAlerts = true;
            _quietUntil = DateTime.Now.AddSeconds(10);
            bool woke = TakeGadgets(Plugged(keys)).Count == 0 && TakeDevices(alone) == null;
            _quietUntil = default;
            Check("not with the setting off, nor when the computer wakes up", hushed && woke && TakeGadgets(Plugged(keys, radio)).Count == 1);
            ShowNews(plugged[0], null); Steps(120);
            Check("the drop tells about it", _dropName.Text == "LIGHTSPEED Receiver" && _dropWhat.Text == "Подключено" && !_dropCharge.IsVisible && ((VectorIcon)_dropIcon.Children[0]).Kind == IconKind.Mouse);
            LearnGadgets(new List<BatteryDevice> { superlight });
            ShowNews(plugged[0], superlight.Percent); Steps(120);
            Check("with the name and the charge once they are known", _dropName.Text == "PRO X SUPERLIGHT Mouse" && _dropCharge.Text == "20%" && Near(_colW.Value, _dropW, 0.1));
            ShowNews(pulled[0], null); Steps(120);
            Check("and by the same name when it is gone", _dropName.Text == "PRO X SUPERLIGHT Mouse" && _dropWhat.Text == "Отключено" && !_dropCharge.IsVisible);
            FoldDrop(); Run();

            // contrast of the light theme
            Theme.Apply(2);
            Color cell = Theme.Cell.Color, over = Theme.Text2.Color;
            byte Blend(byte a, byte b) => (byte)(b + (a - b) * over.A / 255.0);
            Check("secondary text reads on white and on a cell", Theme.Contrast(Color.FromRgb(Blend(over.R, cell.R), Blend(over.G, cell.G), Blend(over.B, cell.B)), cell) >= 4.5);
            var bright = Enumerable.Range(0, 24).Select(i => Hue(i * 15)).Append(Color.FromRgb(0x1D, 0xB9, 0x54)).Append(Theme.Charge.Color).ToList();
            static Color Hue(double h) { double X = 1 - Math.Abs(h / 60 % 2 - 1); var (r, g, b) = ((int)(h / 60)) switch { 0 => (1.0, X, 0.0), 1 => (X, 1.0, 0.0), 2 => (0.0, 1.0, X), 3 => (0.0, X, 1.0), 4 => (X, 0.0, 1.0), _ => (1.0, 0.0, X) }; byte V(double c) => (byte)(255 * (0.35 + 0.65 * c)); return Color.FromRgb(V(r), V(g), V(b)); }
            Check("every ring colour stands out", bright.All(c => Theme.Contrast(Theme.Visible(c), cell) >= 3 && Theme.Contrast(Theme.Visible(c, 4.5), cell) >= 4.5));
            Check("the focus frame too", Theme.Contrast(Theme.Focus.Color, cell) >= 3);
            Theme.Apply(0);
            Check("the dark theme keeps the colours", bright.All(c => Theme.Visible(c) == c));
            Check("and text in them reads on a cell", bright.All(c => Theme.Contrast(Theme.VisibleText(c), Theme.Cell.Color) >= 4.5));
            Expand(); Run();

            await TestDiscord(Check);

            // the people of the voice channel on the card of Discord
            _audio.LoadSample(SampleApps.Append(("Discord", @"C:\x\Discord.exe", 0.6, false)).ToArray());
            SyncItems(); Run(200);
            RingItem Item(string name) => _items.First(i => i.App.Name == name && !i.Removing);
            List<VoicePerson> Crowd(int n) => Enumerable.Range(0, n).Select(i => new VoicePerson("p" + i, "Человек " + i, 80, i == 1)).ToList();
            Point Along(FrameworkElement el, double x) { _root.UpdateLayout(); return el.TranslatePoint(new Point(el is MiniSlider ? x * el.ActualWidth : 6 + x * (el.ActualWidth - 12), el.ActualHeight / 2), _root); }   // the line of a slider counts from end to end
            double LoudOf(int i) => _testPeople[i].Volume;
            string Column() => string.Join(",", _items.Where(i => !i.Removing).OrderBy(i => i.Offset.Target).Select(i => i.App.IsMaster ? "M" : i.App.IsSystem ? "S" : i.App.IsMic ? "I" : i.App.Name));
            string apps = string.Join(",", SampleApps.Select(a => a.name));
            Check("Discord is the first of the apps, though it came last: " + Column(), Column().EndsWith("Discord," + apps) && Column().IndexOf("Discord") == Column().Replace("Discord," + apps, "").Length);
            Check("in the mixer too, after the system's own", string.Join(",", _audio.MixerApps().SkipWhile(a => a.Mono).Select(a => a.Name)) == "Discord," + apps);
            _testPeople = Crowd(3);
            SetHovered(Item("Discord")); Run();
            bool none = _hcPeople.Visibility == Visibility.Collapsed && Near(_cardBottom.Value - _cardTop.Value, CardH, 0.2);
            _settings.DiscordVoices = true; Run();
            Check("the card of Discord grows by the people, with the switch on", none && _hcPeople.IsVisible && _personRows.Count == 3 && _personRows[2].Name.Text == "Человек 2" && Near(_cardBottom.Value - _cardTop.Value, CardH + PeopleHeight(), 0.2));
            Check("they are clear of the volume above and of the edge", _hcSlider.TranslatePoint(new Point(0, 28), _root).Y <= _hcPeople.TranslatePoint(new Point(), _root).Y + 0.1 && _personRows[2].Root.TranslatePoint(new Point(0, PersonH), _root).Y <= _cardBottom.Value - CardPadV + 0.6);
            { UpdateLayout(); var (pillTight, pillSeen) = TightSliders(); Check($"the pill keeps clear of the letters: voices of Discord ({pillSeen}) " + pillTight, pillTight == "" && pillSeen >= 4); }
            var slide = _personRows[0].Slider;
            Down(Along(slide, 0.3)); Move(Along(slide, 0.9)); bool loud = Near(LoudOf(0), 180, 1.5);
            Move(Along(slide, 0.51)); bool even = Near(LoudOf(0), 100, 0.01);
            _testPeople = Crowd(2).Skip(1).Append(_testPeople[0]).ToList(); Run(5);
            bool calm = _personRows.Count == 3;   // the rows wait: moving one would let go of the slider
            Move(Along(slide, 1)); bool held = Near(_testPeople[1].Volume, 200, 0.01);
            Up(Along(slide, 1)); Run();
            Check("a person goes up to 200 %, a drag stops at 100", loud && even);
            Check("people who come and go do not break a drag", calm && held && _personRows.Count == 2 && _personRows[1].Slider == slide && _personRows[0].Id == "p1");
            _testPeople = Crowd(3); Run();
            double own = Item("Discord").App.Volume;
            Wheel(Along(_personRows[1].Name, 0), 120);
            Check("the wheel over a name changes that person alone, and unmutes them", Near(LoudOf(1), 81, 0.01) && !_testPeople[1].Mute && LoudOf(0) == 80 && LoudOf(2) == 80 && Item("Discord").App.Volume == own);
            Check("a screen reader hears whose volume it is, out of 200", System.Windows.Automation.AutomationProperties.GetName(_personRows[2].Slider) == "Человек 2"
                  && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(_personRows[2].Slider).GetPattern(System.Windows.Automation.Peers.PatternInterface.RangeValue) is System.Windows.Automation.Provider.IRangeValueProvider { Value: 80, Maximum: 200 });
            // the sign of each person
            {
                _testPeople = Crowd(3).Select(p => p with { Mute = false, Volume = p.Id == "p2" ? 145 : 80 }).ToList(); Run(60); _root.UpdateLayout();
                var her = _personRows[2]; var mate = _personRows[1];
                double SignX(VolumeIcon s) => s.TranslatePoint(new Point(), _root).X;
                double signOff = Center(her.Sign).Y - Center(her.Slider).Y;
                Check($"each person has the speaker of the card, level with it, 10 before the line ({signOff:0.0})", Near(SignX(her.Sign), SignX(_hcVolIcon), 0.1) && Near(her.Slider.TranslatePoint(new Point(), _root).X, _hcSlider.TranslatePoint(new Point(), _root).X, 0.1)
                    && Near(her.Slider.TranslatePoint(new Point(), _root).X - SignX(her.Sign) - VolumeIcon.Wide, 10, 0.1) && Near(signOff, 0, 0.1) && her.Sign.Waves == 3);
                Click(Center(her.Sign)); Run(60);
                bool offNow = _testPeople[2] is { Mute: true, Volume: 145 } && her.Slider.Value == 0 && her.Sign.Crossed == 1 && her.Sign.Opacity < 0.7 && her.Ink.Color == Theme.MutedName;
                Check("a click turns off that person alone: the line is empty, the sign crossed out, the name grey, the volume kept", offNow && !_testPeople[0].Mute && !_testPeople[1].Mute && mate.Ink.Color == Theme.Text.Color && Near(mate.Slider.Value, 0.4, 0.001));
                Check("a screen reader hears whose sound it is", System.Windows.Automation.AutomationProperties.GetName(her.Sign) == "Человек 2" + Loc.S(", выключить звук", ", mute") && Access.Of(her.Sign).On());
                Wheel(Along(her.Name, 0), -120); Run(2); bool stayed = _testPeople[2] is { Mute: true, Volume: 145 };
                Click(Center(her.Sign)); Run(60);
                Check("the wheel down leaves it off, the second click brings the volume back", stayed && _testPeople[2] is { Mute: false, Volume: 145 } && Near(her.Slider.Value, 0.725, 0.001) && her.Sign.Crossed == 0 && her.Sign.Opacity == 1 && her.Ink.Color == Theme.Text.Color);
                Click(Center(her.Sign)); Run(60); Wheel(Along(her.Name, 0), 120); Run(2);
                Check("the wheel up turns the sound on, from the volume it had", _testPeople[2] is { Mute: false } && Near(LoudOf(2), 146, 0.01) && Near(her.Slider.Value, 0.73, 0.001));
                Click(Center(her.Sign)); Run(60); Down(Along(her.Slider, 0.25)); Up(Along(her.Slider, 0.25)); Run(60);
                Check("so does the slider", _testPeople[2] is { Mute: false } && Near(LoudOf(2), 50, 0.1) && her.Sign.Crossed == 0);
                Down(Along(her.Slider, 0)); Up(Along(her.Slider, 0)); Run(60); bool crossedOut = her.Sign.Crossed == 1 && LoudOf(2) == 0;
                Click(Center(her.Sign)); Run(60);
                Check("pulled down to 0, a click brings back the last volume", crossedOut && Near(LoudOf(2), 50, 0.1) && !_testPeople[2].Mute);
                _testPeople = Crowd(3); Run(60);
            }
            bool noBar = !_peopleBar.IsVisible && _cardBottom.Value < ColBottom() + 0.1;
            int crowd = 3;
            do { _testPeople = Crowd(++crowd); Run(); } while (!_peopleBar.IsVisible && crowd < 40);
            Check($"the list grows with the people as far as the gear, then it gets a scroll bar ({crowd})", noBar && crowd is > 5 and < 14 && Near(_cardBottom.Value, ColBottom(), 0.2));
            _testPeople = Crowd(14); Run();
            bool fits = _cardTop.Value >= 9.9 && Near(_cardBottom.Value, ColBottom(), 0.2) && Near(_peopleView.TranslatePoint(new Point(0, _peopleView.Height), _root).Y, ColBottom() - CardPadV, 0.6);
            double Shown(int i) => _personRows[i].Root.TranslatePoint(new Point(), _peopleView).Y;
            Point Bar(double y) { _root.UpdateLayout(); return _peopleBar.TranslatePoint(new Point(CardPadR / 2, y), _root); }
            double thumbH = _peopleThumb.Height, listH = _peopleView.Height, fullH = 14 * PersonPitch - StreamGap;
            Check("the thumb is as long as the part in view", Near(thumbH, listH * listH / fullH, 0.1) && _peopleThumb.Margin.Top == 0 && Bar(0).X < Edge - Dim.ColW && Bar(0).X > _personRows[0].Slider.TranslatePoint(new Point(_personRows[0].Slider.ActualWidth, 0), _root).X);
            Down(Bar(10)); Run(2); bool stays = _peopleScroll == 0;
            Move(Bar(10 + (listH - thumbH) / 2)); Run(2); bool middle = Near(_peopleScroll, (fullH - listH) / 2, 0.5);
            Move(Bar(listH + 300)); Run(2); bool ending = Near(Shown(13) + PersonH, listH, 0.6);
            Up(Bar(listH + 300)); Move(Bar(0)); Run(2);
            Check("pulling the thumb moves the list, to the last one and no further", stays && middle && ending && Near(Shown(13) + PersonH, listH, 0.6) && _barHeld == null);
            Down(Bar(thumbH / 2 + 1)); Up(Bar(thumbH / 2 + 1)); Run(2);
            Check("a click beside it brings it there, nobody's volume changes", _peopleScroll < 5 && _testPeople.All(p => p.Volume == 80));
            Down(Along(_personRows[1].Slider, 0.99)); Move(Along(_personRows[1].Slider, 1)); Run(2); await Task.Delay(350); Run(2);   // the pill opens by the clock
            var number = Below(_personRows[1].Slider).OfType<Border>().First(b => b.Child is TextBlock);
            Check($"the pill with the number keeps clear of it ({number.ActualWidth:0.0} {number.TranslatePoint(new Point(number.ActualWidth, 0), _peopleBar).X:0.0})", number.ActualWidth > 30 && number.TranslatePoint(new Point(number.ActualWidth, 0), _peopleBar).X <= 0.6);
            Up(Along(_personRows[1].Slider, 1)); _testPeople = Crowd(14); Run();
            double scrollWas = _peopleScroll;
            Wheel(Bar(listH / 2), -120);
            Check("the wheel works over the bar as well", Near(_peopleScroll - scrollWas, PersonPitch, 0.1));
            double raised = FitPeople(400, 500);
            Check("two people stay in view with hardly any room, the card goes up for them", raised < 400 && Near(_peopleRoom, 2 * PersonPitch - StreamGap, 0.1) && Near(raised + CardBaseHeight(), 500, 0.1));
            Run();
            for (int i = 0; i < 20; i++) Wheel(Along(_peopleView, 0.4) , -120);
            Run();
            Check("a crowd scrolls by the wheel to the last one", fits && _testPeople.All(p => p.Volume == 80) && Near(_personRows[13].Root.TranslatePoint(new Point(0, PersonH), _root).Y, _peopleView.TranslatePoint(new Point(0, _peopleView.Height), _root).Y, 0.6));
            Click(More());
            Check("the actions unroll below them", _menuOpen && _hcMenu.TranslatePoint(new Point(), _root).Y >= _peopleView.TranslatePoint(new Point(0, _peopleView.Height), _root).Y);
            // the keyboard: from the ring through everyone, the list follows, the actions come after the last one
            StartKeys(); FocusOn(Item("Discord").Root); Run();
            var way = new List<FrameworkElement>();
            bool up = false;   // the wheel left the list at its end: the first person has to come back
            for (int i = 0; i < 32; i++) { OnKey(System.Windows.Input.Key.Tab); Run(20); way.Add(_focus); up |= _focus == _personRows[0].Slider && _peopleScroll == 0; if (_focus == _personRows[13].Slider) break; }
            Check("Tab goes through all the people before the actions, first the sign, then the slider", _personRows.SelectMany(r => new FrameworkElement[] { r.Sign, r.Slider }).Skip(1).SequenceEqual(way.SkipWhile(e => e != _personRows[0].Slider)));
            Check("and the list follows", up && _peopleScroll > 0 && _personRows[13].Slider.TranslatePoint(new Point(0, SliderH), _root).Y <= _peopleView.TranslatePoint(new Point(0, _peopleView.Height), _root).Y + 6.6);
            OnKey(System.Windows.Input.Key.Right); bool more = Near(LoudOf(13), 81, 0.01);
            OnKey(System.Windows.Input.Key.End); bool most = Near(LoudOf(13), 200, 0.01);
            OnKey(System.Windows.Input.Key.Home);
            Check("arrows, Home and End change that person", more && most && LoudOf(13) == 0 && LoudOf(12) == 80);
            _keys = false; _focus = null; Run();
            bool scrolled = _peopleScroll > 0;
            SetHovered(Item("Spotify")); Run();
            Check("other cards have no people", _hcPeople.Visibility == Visibility.Collapsed && Near(_cardBottom.Value - _cardTop.Value, CardH, 0.2));
            SetHovered(Item("Discord")); Run();
            Check("the list starts at the top again", scrolled && _peopleScroll == 0 && _hcPeople.IsVisible);
            _testPeople = null; _settings.DiscordVoices = false;
            SetHovered(null); Run();

            // system sounds and the microphone: the same actions as an app, but their switches in the settings follow
            SetLanguage("ru");
            _settings.HideInactive = false; _settings.ShowMic = _settings.ShowSystem = true; SyncItems(); Run();
            foreach (bool micTurn in new[] { true, false })
            {
                string whose = micTurn ? "the microphone" : "system sounds";
                RingItem OwnRing() => _items.FirstOrDefault(i => !i.Removing && (micTurn ? i.App.IsMic : i.App.IsSystem));
                bool SwitchOn() => micTurn ? _settings.ShowMic : _settings.ShowSystem;
                var ownRing = OwnRing();
                PollAt(RingAt(ownRing)); Run(); RightClick(RingAt(ownRing)); Run();
                Point HideOwn() => In(_hcMenu, 40, MenuRowH / 2);
                Check(whose + ": hiding is the only action, no pin", _menuOpen && _hcMore.IsVisible && !_hcRoute.IsVisible && !_hcKeep.IsVisible && _hcHideText.IsVisible && _hcPinMark.Opacity == 0 && Near(_hcMenu.ActualHeight, MenuRowH, 0.1) && Near(_cardBottom.Value - _cardTop.Value, CardBaseHeight() + MenuTop + MenuRowH + MenuEnd - CardPadV, 0.2));
                int hiddenBefore = _settings.Hidden.Count;
                Click(HideOwn()); SyncItems(); Run();
                Check(whose + ": hiding says where it comes back from, the ring waits", !SwitchOn() && _settings.Hidden.Count == hiddenBefore && OwnRing() == ownRing && _hovered == ownRing && _hcHiddenNote.Opacity == 1
                    && _hcHiddenNote.Text == (micTurn ? "Микрофон скрыт.\nВернуть можно в настройках" : "Кнопка скрыта.\nВернуть можно в настройках"));
                await Task.Delay(UndoGuard + TimeSpan.FromMilliseconds(50));
                Click(HideOwn());
                Check(whose + ": the same row takes it back", SwitchOn() && _hcHiddenNote.Opacity == 0);
                Click(HideOwn());
                PollAt(Foot(0)); Run();
                Check(whose + ": gone once the pointer leaves the card", OwnRing() == null && !SwitchOn());
                Click(Foot(0));
                OpenSection(_buttonsPage, false); Run();
                var itsSwitch = Parts<Toggle>(_root).Where(t => t.IsVisible && !_hcMenu.IsAncestorOf(t)).ElementAt(micTurn ? 3 : 2);
                bool wasOff = !itsSwitch.IsOn;
                Click(Center(itsSwitch));
                bool nowOn = itsSwitch.IsOn && SwitchOn();
                Click(Foot(0));
                Check(whose + ": its switch in the settings is off and brings it back", wasOff && nowOn && OwnRing() != null);
                _settings.HideInactive = true; SyncItems(); Run();
                Check(whose + ": there also while silent ones are hidden", OwnRing() != null);
                _settings.HideInactive = false; SyncItems(); Run();
            }

            SetHovered(Item("Spotify")); _menuOpen = true; Run();
            Check("an app keeps all four actions", _hcRoute.IsVisible && _hcKeep.IsVisible && _hcHeard.IsVisible && _hcHideText.IsVisible && Near(_hcMenu.ActualHeight, 4 * MenuRowH + 3, 0.1) );
            SetHovered(null); Run();

            // every button of the column grows under the pointer
            foreach (var b in _grow)
            {
                bool small = b.Scale == 1;
                PointAt(b.Button, true); Run(); bool big = Near(b.Scale, 1 + RingItem.Grow, 0.002);
                PointAt(b.Button, false); Run();
                Check("a button grows under the pointer and shrinks back: " + System.Windows.Automation.AutomationProperties.GetName(b.Button), small && big && Near(b.Scale, 1, 0.002));
            }
            Check("those are the gear, devices, mixer, limits, VPN and player", _grow.Length == 6);

            _testH = 800; Placement(); SyncItems(); Run(300);
            Check("no count while every app fits", _over.Count > 0 || !_count.IsVisible && _mixBase.Clip == null);

            // solo: the middle button on a ring
            foreach (var a in _audio.AllApps) { a.Mute = false; a.Before = null; }
            var solo = _items.First(i => !i.Removing && i.App.Name == "Google Chrome").App;
            var nextApp = _audio.AllApps.First(a => a.Name == "Spotify");
            var mutedApp = _audio.AllApps.First(a => a.Name == "Командная строка");
            var sounds = _audio.AllApps.First(a => a.IsSystem);
            void Middle(Point p, Point end)
            {
                void Raise(Point where, RoutedEvent ev) { at = where; _root.UpdateLayout(); Hit()?.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Middle) { RoutedEvent = ev }); }
                Raise(p, Mouse.MouseDownEvent); Raise(end, Mouse.MouseUpEvent); Run();
            }
            mutedApp.Mute = true;
            Middle(RingAt(ItemOf(solo)), RingAt(ItemOf(nextApp)));
            Check("solo: the middle button has to go up where it went down", !_solo.On && !nextApp.Mute);
            Middle(RingAt(ItemOf(solo)), RingAt(ItemOf(solo)));
            Check("solo: only that app is heard, the system volume and the microphone stay", _solo.Is(solo) && !solo.Mute && nextApp.Mute && sounds.Mute && !_audio.Master.Mute && !_audio.Mic.Mute);
            Click(RingAt(ItemOf(nextApp))); _solo.Step(_audio.AllApps);
            Check("solo: what the user unmutes stays so", !nextApp.Mute && _solo.On);
            nextApp.Mute = true;
            Middle(RingAt(ItemOf(solo)), RingAt(ItemOf(solo)));
            Check("solo: it ends as it was, what the user muted stays muted", !_solo.On && mutedApp.Mute && nextApp.Mute && !sounds.Mute && _settings.SoloMuted.Count == 0);
            nextApp.Mute = mutedApp.Mute = false;
            Middle(RingAt(ItemOf(solo)), RingAt(ItemOf(solo))); Middle(RingAt(ItemOf(nextApp)), RingAt(ItemOf(nextApp)));
            Check("solo: it moves over to another app", _solo.Is(nextApp) && !nextApp.Mute && solo.Mute);
            _solo.Step(_audio.AllApps.Where(a => a != solo)); _solo.End(_audio.AllApps.Where(a => a != solo));
            bool owed = solo.Mute && _settings.SoloMuted.SequenceEqual(new[] { solo.PinKey + "|" + AudioApp.SampleOutput });
            new Solo(_settings.SoloMuted).Step(_audio.AllApps);   // the next start of EdgeMixer
            Check("solo: an app that was closed meanwhile gets its sound back later", owed && !solo.Mute && _settings.SoloMuted.Count == 0);
            _solo.Toggle(solo, _audio.AllApps); bool on = nextApp.Mute;
            var goneAt = DateTime.Now; var others2 = _audio.AllApps.Where(a => a != solo).ToList();
            _solo.Step(others2, goneAt); _solo.Step(others2, goneAt.AddSeconds(2)); _solo.Step(_audio.AllApps, goneAt.AddSeconds(2.5)); _solo.Step(others2, goneAt.AddSeconds(4));
            Check("solo: a gap in the list, as when the output changes, does not end it", on && _solo.On && nextApp.Mute);
            _solo.Step(others2, goneAt.AddSeconds(7.1));
            Check("solo: it ends when its app is closed", !_solo.On && !nextApp.Mute);
            StartKeys(); FocusOn(ItemOf(nextApp).Root); OnKey(System.Windows.Input.Key.S, false, false); bool byKey = _solo.Is(nextApp); OnKey(System.Windows.Input.Key.S, false, false);
            Check("solo: S does it from the keyboard", byKey && !_solo.On);
            SoloSoundChecks(Check);
            _keys = false; _focus = null; SetHovered(null); Run();

            // "Соло" is seen on the ring and does not leave the column
            RingItem soloRing = ItemOf(solo);
            string Said(RingItem i) => Access.Of(i.Root).Name();
            bool noBadge = !soloRing.SoloBadge.IsVisible && !Said(soloRing).Contains("Соло");
            Middle(RingAt(soloRing), RingAt(soloRing)); UpdateLayout();
            var badge = new Rect(soloRing.SoloBadge.TranslatePoint(new Point(), soloRing.Root), soloRing.SoloBadge.RenderSize);
            Check("solo: the badge is on its ring and within its square, as high as the +7, and a screen reader says it", noBadge && soloRing.SoloBadge.IsVisible && Near(badge.Height, CountH) && Near(badge.Right, Dim.ColW / 2 + Ring / 2, 0.1) && Near(badge.Bottom, Ring, 0.1)
                && Said(soloRing).Contains("Соло") && _items.Where(i => i != soloRing).All(i => !i.SoloBadge.IsVisible));
            _settings.HideInactive = true; SyncItems(); Run();
            bool staysSilent = ItemOf(solo) != null && ItemOf(nextApp) == null;
            _settings.HideInactive = false; SyncItems(); Run();
            _testH = LeastH; Placement(); SyncItems(); Run(300);
            bool fitted = ItemOf(solo) != null && _over.Count > 0;
            _testH = 800; Placement(); SyncItems(); Run(300);
            Check($"solo: its ring stays while the app is silent and while there is little room ({staysSilent} {fitted})", staysSilent && fitted);
            Middle(RingAt(ItemOf(solo)), RingAt(ItemOf(solo)));
            Check("solo: the badge goes with it", !_solo.On && !ItemOf(solo).SoloBadge.IsVisible);
            Middle(RingAt(ItemOf(solo)), RingAt(ItemOf(solo))); SetHovered(ItemOf(solo)); Run(); ToggleHidden(); bool endedByHiding = !_solo.On && !nextApp.Mute; ToggleHidden(); SetHovered(null); Run();
            Check("solo: it ends when its app is hidden", endedByHiding && !_settings.IsHidden(solo.PinKey));

            // a click on the name in the card opens the window of the app
            double FromLeft(FrameworkElement el) => el.TranslatePoint(new Point(), _root).X;
            var opens = new List<(Track track, AudioApp app)>();
            _open = (t, a) => opens.Add((t, a));
            SetHovered(ItemOf(solo)); Run(); UpdateLayout();
            bool hand = Hand(Center(_hcTitle));
            bool bare = Below(_hcTitleBtn).OfType<VectorIcon>().All(i => !i.IsVisible);
            Click(Center(_hcTitle));
            Check("the name in the card: no mark, a hand, and a click opens the window", bare && hand && opens.Count == 1 && opens[0].app == solo);
            Click(In(_hcTitleBtn, _hcTitleBtn.ActualWidth + 6, 8));
            Check("the name in the card: beside it nothing happens", opens.Count == 1);
            Check("the name in the card: a screen reader says what it does", Access.Of(_hcTitleBtn).Enabled() && Access.Of(_hcTitleBtn).Name().StartsWith("Открыть окно: "));
            _settings.Pinned.Add(solo.PinKey); UpdateHoverCard(); Run(); UpdateLayout();
            double dots = FromLeft(_hcMore) + _hcMore.ActualWidth - 15, pinAt = _hcPinMark.TranslatePoint(new Point(7, 7), _root).X;
            Check("the name in the card: the pin stands at the dots", _hcPinMark.Opacity == 1 && Near(pinAt, dots - 8 - 7, 0.6) && !(_hcTitleRun?.IsVisible ?? false));
            // a long name: it runs under the pointer, like the one of the output device
            string shortName = solo.Name; solo.Name = "Очень длинное название одной программы"; UpdateHoverCard(); Run(); UpdateLayout();
            Check("the name in the card: a long one ends before the pin and stands still", _hcTitleRun?.IsVisible == true && !_hcTitle.IsVisible && _hcTitleRun.Runs && _hcTitleRun.Offset == 0
                && FromLeft(_hcTitleRun) + _hcTitleRun.ActualWidth <= pinAt - 7 - 7.4 && _hcTitleRun.ActualWidth > 90 && Near(_hcPinMark.TranslatePoint(new Point(7, 7), _root).X, pinAt, 0.1));
            double withPin = _hcTitleRun.ActualWidth;
            _titleHot = true; _hcTitleRun.Hot = true; Run(); bool ran = _hcTitleRun.Offset > 10;
            _titleHot = false; _hcTitleRun.Hot = false; Run();
            Check("the name in the card: it runs under the pointer and goes back", ran && _hcTitleRun.Offset == 0);
            Click(Center(_hcTitleRun));
            Check("the name in the card: a click on the moving one opens the window too", opens.Count == 2);
            opens.RemoveAt(1);
            _settings.Pinned.Remove(solo.PinKey); UpdateHoverCard(); Run(); UpdateLayout();
            Check("the name in the card: without the pin it has more room, up to the dots", _hcTitleRun.ActualWidth > withPin + 15 && FromLeft(_hcTitleRun) + _hcTitleRun.ActualWidth <= FromLeft(_hcMore) + 0.1);
            solo.Name = shortName; UpdateHoverCard(); Run(); UpdateLayout();
            Check("the name in the card: a short one is plain text again", _hcTitle.IsVisible && !(_hcTitleRun?.IsVisible ?? false));
            bool noWindow = true;
            foreach (var without in new[] { sounds, _audio.Mic, _audio.Master })
            {
                SetHovered(ItemOf(without)); Run(); UpdateLayout();
                noWindow &= !CanOpen(without);
                if (!without.IsMaster) Click(Center(_hcTitle));
            }
            Check("the name in the card: no window for the main volume, system sounds and the microphone", noWindow && opens.Count == 1);
            SetHovered(null); Run();

            // the switches are grey in every theme, the charge of the devices stays green
            foreach (int theme in new[] { 2, 3, 0 })
            {
                SetTheme(theme);
                Color Solid(Color ground, Color over) => Ui.Mix(ground, Color.FromRgb(over.R, over.G, over.B), over.A / 255.0);
                Color swOn = Theme.ToggleOn.Color, swOff = Theme.ToggleOff.Color, swFrame = Solid(theme == 3 ? Color.FromRgb(0x14, 0x16, 0x18) : Theme.Bg.Color, Theme.Cell.Color);
                double onFrame = Theme.Contrast(swOn, swFrame), offFrame = Theme.Contrast(swOff, swFrame), onOff = Theme.Contrast(swOn, swOff), knobOn = Theme.Contrast(Theme.ToggleKnobOn, swOn);
                double knobOff = Theme.Contrast(Theme.ToggleKnob, swOff);
                // the greys are chosen by eye: on glass a white knob on #9A9A9A has 2.8; in the dark theme the knob stands out on both
                Check($"theme {theme}: switches are solid greys, the one that is on is seen on its row and far from off, the charge is green (on {swOn} to frame {onFrame:0.00}, off {swOff} to frame {offFrame:0.00}, on to off {onOff:0.00}, knob {knobOn:0.00} and {knobOff:0.00})",
                      (swOn, swOff) == (theme == 2 ? (Color.FromRgb(0x3A, 0x3A, 0x3A), Color.FromRgb(0x8A, 0x8A, 0x8A)) : theme == 3 ? (Color.FromRgb(0x9A, 0x9A, 0x9A), Color.FromRgb(0x5A, 0x5A, 0x5A)) : (Color.FromRgb(0x6A, 0x6A, 0x6A), Color.FromRgb(0x30, 0x30, 0x30)))
                      && Theme.ToggleKnobOn == Colors.White && Theme.ToggleKnob == (theme == 0 ? Color.FromRgb(0x9A, 0x9A, 0x9A) : Colors.White) && knobOn > (theme == 3 ? 2.8 : 4.5) && (theme != 0 || knobOff >= 4.5) && onFrame >= 3 && onOff >= (theme == 2 ? 3 : 2.4) && offFrame >= (theme == 2 ? 3 : theme == 3 ? 1.5 : 1.3)
                      && Theme.Charge.Color.G > 1.5 * Theme.Charge.Color.R);
                if (theme == 3)
                {
                    // the glass, plain and blurred, over a white and a black window: the menu has no frame, the settings have one
                    double Off(Color window, bool framed) => new[] { false, true }.Min(blurs => { var glass = GlassOver(window, blurs); return Theme.Contrast(swOff, framed ? Solid(glass, Theme.Cell.Color) : glass); });
                    double menuWhite = Off(Colors.White, false), rowWhite = Off(Colors.White, true), menuBlack = Off(Colors.Black, false), rowBlack = Off(Colors.Black, true);
                    Check($"glass: a switch that is off is seen over any window (white: menu {menuWhite:0.00}, frame {rowWhite:0.00}; black: menu {menuBlack:0.00}, frame {rowBlack:0.00})", new[] { menuWhite, rowWhite, menuBlack, rowBlack }.Min() >= 1.5);
                }
                Check($"theme {theme}: the ring of the VPN and the dot of a new version stay blue", Theme.Accent.Color == Color.FromRgb(0x42, 0x59, 0xFF) && _vpnRing.Stroke == Theme.Accent && _updateDot.Fill == Theme.Accent);
            }

            // the safe zone: from a button to the corners of its card, past the buttons beside it
            var astray = new List<string>(); int ways = 0;
            var starts = _items.Where(i => !i.Removing).Select(i => (i.App.Name, RingAt(i))).ToList();
            if (_merged == null && _playerCard.Button.IsVisible) starts.Add(("player", Foot(3)));
            starts.Add(("devices", Foot(1)));
            foreach (var (whose, from) in starts)
                foreach (bool downwards in new[] { false, true })
                {
                    PollAt(from); Run(200);
                    var (ring0, extra0) = (_hovered, _extra);
                    if (ring0 == null && extra0 == Extra.None) { astray.Add(whose + " opens nothing"); continue; }
                    var corner = new Point(Edge - _colW.Value - 4, downwards ? _cardBottom.Value - 2 : _cardTop.Value + 2);
                    ways++;
                    for (int k = 1; k <= 20; k++)
                    {
                        PollAt(new Point(from.X + (corner.X - from.X) * k / 20, from.Y + (corner.Y - from.Y) * k / 20));
                        if (_hovered != ring0 || _extra != extra0) { astray.Add(whose + (downwards ? " down" : " up")); break; }
                    }
                    Run(200);
                }
            Check($"the safe zone: {ways} ways from every button to the corners of its card open nothing else " + string.Join("; ", astray), ways == starts.Count * 2 && astray.Count == 0);
            {
                var (here, beside) = (ItemOf(solo), _items.Where(i => !i.Removing && i.Offset.Target > ItemOf(solo).Offset.Target).OrderBy(i => i.Offset.Target).First());
                PollAt(RingAt(here)); Run(200);
                PollAt(RingAt(beside)); Check("the safe zone: straight to the next button opens it at once", _hovered == beside);
                PollAt(RingAt(here)); Run(200); Click(More()); Run(200);   // a high card, its zone covers the next button
                var side = RingAt(beside);
                PollAt(new Point(side.X - 3, side.Y - 24)); PollAt(new Point(side.X - 6, side.Y));
                bool waited = _hovered == here; await Task.Delay(400); PollAt(new Point(side.X - 6, side.Y));
                Check("the safe zone: a pointer that stops on another button opens it", waited && _hovered == beside);
                PollAt(RingAt(here)); Run(200); PollAt(new Point(Edge - _colW.Value - 40, Center(_hcSlider).Y)); PollAt(RingAt(beside));
                Check("the safe zone: back from the card to another button opens it at once", _hovered == beside);
                SetHovered(null); Run();
            }

            // the sign of the volume, left of the slider
            SetHovered(ItemOf(solo)); Run(); UpdateLayout();
            float volWas = solo.Volume;
            int Waves(double v, bool mute = false) { solo.Volume = (float)v; solo.Mute = mute; Run(60); return _hcVolIcon.Waves; }
            var levels = new[] { 0.01, 0.3, 0.31, 0.6, 0.61, 1 }.Select(v => Waves(v)).ToArray();
            Check("the volume sign: one wave to 30 %, two to 60 %, three above (" + string.Join(" ", levels) + ")", levels.SequenceEqual(new[] { 1, 1, 2, 2, 3, 3 }));
            Check("the volume sign: a cross when muted and at 0 %", Waves(0.8, true) == 0 && _hcVolIcon.Crossed == 1 && Waves(0) == 0 && _hcVolIcon.Crossed == 1 && Waves(0.8) == 3 && _hcVolIcon.Crossed == 0);
            double signEnd = FromLeft(_hcVolIcon) + _hcVolIcon.SignW;
            Check("the volume sign: it begins where the name does and is level with the slider", Near(FromLeft(_hcVolIcon), FromLeft(_hcTitle), 1.1) && signEnd + 6 <= FromLeft(_hcSlider) && Near(Center(_hcVolIcon).Y, Center(_hcSlider).Y, 0.6)
                && Near(FromLeft(_hcSlider) + _hcSlider.ActualWidth, FromLeft(_hcMore) + _hcMore.ActualWidth, 0.6));
            Click(In(_hcVolIcon, _hcVolIcon.SignW / 2, _hcVolIcon.ActualHeight / 2)); bool byClick = solo.Mute; Click(In(_hcVolIcon, _hcVolIcon.SignW / 2, _hcVolIcon.ActualHeight / 2));
            Check("the volume sign: a click on it mutes and unmutes", byClick && !solo.Mute && Near(solo.Volume, 0.8, 0.01));
            Point Sign() => In(_hcVolIcon, _hcVolIcon.SignW / 2, _hcVolIcon.ActualHeight / 2);
            Click(Sign()); bool atZero = _hcSlider.Value == 0 && Near(solo.Volume, 0.8, 0.01); Click(Sign());
            Check("muted: the slider goes to 0, the volume is kept and comes back", atZero && Near(_hcSlider.Value, 0.8, 0.01) && Near(solo.Volume, 0.8, 0.01));
            {
                // muted while the number is still there
                string KnobSays(MiniSlider m) => ((TextBlock)m.GetType().GetField("_pct", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(m)).Text;
                var hushApp = _cardApp; bool hushWas = hushApp.Mute; hushApp.Mute = false; Run();
                _hcSlider.Show(hushApp.Volume); string toldBefore = KnobSays(_hcSlider); bool openBefore = _hcSlider.ShowsValue;
                hushApp.Mute = true; Wake(); Run(50); bool hushAtOnce = !_hcSlider.ShowsValue && KnobSays(_hcSlider) == toldBefore;
                Run(); bool still0 = !_hcSlider.ShowsValue && _hcSlider.Value == 0 && KnobSays(_hcSlider) == toldBefore;
                hushApp.Mute = false; Run();
                Check("muted: the pill folds into the line at once, its number does not count down", openBefore && toldBefore != "0" && hushAtOnce && still0 && _hcSlider.ShowsValue && KnobSays(_hcSlider) == toldBefore);
                hushApp.Mute = hushWas; Run(); await Task.Delay(900);
            }
            async Task NumberGone() { for (int i = 0; i < 40 && _hcSlider.ShowsValue; i++) await Task.Delay(100); }   // a busy computer is late
            await NumberGone(); bool closed = !_hcSlider.ShowsValue;
            Click(Sign()); bool noNumber = !_hcSlider.ShowsValue; Click(Sign());
            Check("muted: when the sound comes back the knob shows the number, when it goes it does not", closed && noNumber && _hcSlider.ShowsValue && Near(_hcSlider.Value, 0.8, 0.01));
            await NumberGone();
            Check("muted: the number goes again", !_hcSlider.ShowsValue);
            solo.Mute = true; Run(); solo.Mute = false; Run();
            Check("muted: the number shows as well when the ring or the menu brings the sound back", _hcSlider.ShowsValue);
            await NumberGone(); solo.Mute = true; Run(); SetHovered(ItemOf(_audio.Mic)); Run();
            Check("muted: another card does not show its number", !_hcSlider.ShowsValue);
            SetHovered(ItemOf(solo)); solo.Mute = false; Run(); UpdateLayout();
            solo.Mute = true; UpdateHoverCard(); Frame(1 / 60.0); Frame(1 / 60.0); Frame(1 / 60.0); double onItsWay = _hcSlider.Value; solo.Mute = false; Run();
            Check($"muted: it glides there ({onItsWay:0.00})", onItsWay > 0.01 && onItsWay < 0.79);
            solo.Mute = true; Run(); Down(In(_hcSlider, _hcSlider.ActualWidth / 2, _hcSlider.ActualHeight / 2)); Up(at); Frame(1 / 60.0);
            Check("muted: a press on the slider brings the sound with the volume there, at once", !solo.Mute && Near(solo.Volume, 0.5, 0.02) && Near(_hcSlider.Value, solo.Volume, 0.01));
            solo.Volume = 0.8f; solo.Mute = true; Run(); Wheel(Center(_hcSlider), -120);
            Check("muted: the wheel down changes nothing", solo.Mute && Near(solo.Volume, 0.8, 0.001));
            Wheel(Center(_hcSlider), 120);
            Check("muted: the wheel up goes on from the volume before", !solo.Mute && solo.Volume > 0.8 && Near(_hcSlider.Value, solo.Volume, 0.01));
            solo.Volume = 0.8f; Run(); Down(In(_hcSlider, 0.8 * _hcSlider.ActualWidth, _hcSlider.ActualHeight / 2)); Move(In(_hcSlider, -40, 10)); Up(at); Run();
            bool pulledDown = solo.Volume == 0 && _hcVolIcon.Crossed == 1; Click(Sign());
            Check("the slider pulled to 0: a click on the cross brings the volume back", pulledDown && _hcSlider.ShowsValue && !solo.Mute && Near(solo.Volume, 0.8, 0.02));
            SetHovered(ItemOf(_audio.Mic)); Run(); UpdateLayout();
            Check("the volume sign: a microphone has its own", _hcVolIcon.IsVisible && _hcVolIcon.IsMic);
            solo.Volume = volWas; SetHovered(null); Run();

            _testApart = false;
            // the app that plays and the player are one button
            AudioApp tuned = _audio.AllApps.First(a => IsApp(a) && !a.IsDiscord && a != solo && CanOpen(a)), rival = _audio.AllApps.First(a => IsApp(a) && !a.IsDiscord && a != solo && a != tuned);
            var said = new List<PlayerCommand>();
            _playerCard.Command += said.Add;
            Track Tune(string title, bool playing = true) => new Track { Source = "s", Title = title, Artist = "A", Playing = playing };
            void Settle() { SetHovered(null); Run(200); SyncItems(); Run(200); UpdateLayout(); }
            int ringsBefore = LiveCount; double tallBefore = _colH.Value;
            ShowPlayer(Tune("T"), tuned); Settle();
            RingItem duo = ItemOf(tuned);
            Check("one button: the ring of the app that plays takes the place of the player", _merged == tuned && Near(duo.Offset.Value, _playerOff.Value, 0.1) && !_playerCard.Button.IsVisible && LiveCount == ringsBefore
                && Near(_colH.Value, tallBefore - FooterStep, 0.2) && _items.Where(i => !i.Removing).Select(i => Math.Round(i.Offset.Value)).Distinct().Count() == LiveCount);
            Rect SpotOf(FrameworkElement el, RingItem on) => new Rect(el.TranslatePoint(new Point(), on.Root), el.RenderSize);
            bool Within(Rect r) => r.Left >= (Dim.ColW - Ring) / 2 - 0.1 && r.Right <= (Dim.ColW + Ring) / 2 + 0.1 && r.Top >= -0.1 && r.Bottom <= Ring + 0.1;
            Check("one button: white bars in the corner of its square, on no other ring", duo.PlayBadge.IsVisible && duo.PlayBadge.Background == Theme.Ink && Within(SpotOf(duo.PlayBadge, duo)) && _items.Where(i => i != duo).All(i => !i.PlayBadge.IsVisible));
            Click(RingAt(duo));
            Check("one button: a click pauses and does not mute", said.SequenceEqual(new[] { PlayerCommand.Toggle }) && !tuned.Mute);
            Access.Of(duo.Root).Press();
            Check("one button: so does the keyboard, and a screen reader says the track", said.Count == 2 && !tuned.Mute && Said(duo).Contains("T A"));
            Middle(RingAt(duo), RingAt(duo)); Run(200); UpdateLayout();
            Check("one button: with Solo both badges fit, side by side", duo.SoloBadge.IsVisible && duo.PlayBadge.IsVisible && Within(SpotOf(duo.SoloBadge, duo)) && Within(SpotOf(duo.PlayBadge, duo)) && !SpotOf(duo.SoloBadge, duo).IntersectsWith(SpotOf(duo.PlayBadge, duo)));
            Middle(RingAt(duo), RingAt(duo)); Settle();
            ShowPlayer(Tune("T", false), tuned); _settings.HideInactive = true; Settle();
            Check("one button: it stays one while paused, also with silent apps left out", _merged == tuned && ItemOf(tuned) != null && !_playerCard.Button.IsVisible);
            _settings.HideInactive = false; ShowPlayer(Tune("T"), tuned); Settle();

            // its card: the track, the buttons, the volume and the actions
            said.Clear(); opens.Clear();
            PollAt(RingAt(duo)); Run(200); UpdateLayout();
            Point PartAt(Point p) => _playerCard.TranslatePoint(p, _root);
            Check("one card: it is the card of the app with the player in it", _extra == Extra.None && _hovered == duo && _playerCard.IsVisible && _hcMore.IsVisible && !_hcTitleBtn.IsVisible && !_playerCard.Slider.IsVisible
                && Near(_cardBottom.Value - _cardTop.Value, PlayerCard.CardH, 1.1) && Near(Center(_hcSlider).Y - _hcTop, PlayerCard.AtSlider.Y, 0.6));
            {
                var long1 = Tune("T"); (long1.Playing, long1.CanSeek, long1.Duration, long1.Position, long1.At) = (false, true, TimeSpan.FromSeconds(200), TimeSpan.FromSeconds(50), DateTime.UtcNow);
                float volumeWas = tuned.Volume; var seekAsked = new List<double>(); Action<Track, TimeSpan> ask = (_, to) => seekAsked.Add(to.TotalSeconds);
                _playerCard.SeekTo += ask;
                ShowPlayer(long1, tuned); Run(200); UpdateLayout();
                Check("one card: the time fits in, the volume of the app goes down for it", _playerCard.Seek.IsVisible && Near(_cardBottom.Value - _cardTop.Value, PlayerCard.CardH + 41, 1.1) && Near(Center(_hcSlider).Y - _hcTop, PlayerCard.AtSlider.Y + 41, 0.6)
                    && Near(Center(_hcMore).Y - _hcTop, PlayerCard.AtInfo.Y, 0.6));
                Click(Center(_playerCard.Seek)); Run(3);
                Check("one card: a click on the line goes to that place, the volume stays", seekAsked.Count == 1 && Near(seekAsked[0], 100, 1) && tuned.Volume == volumeWas);
                _playerCard.SeekTo -= ask;
                ShowPlayer(Tune("T"), tuned); Run(200); UpdateLayout();
            }
            Click(PartAt(PlayerCard.AtPrevious)); Click(PartAt(PlayerCard.AtPlay)); Click(PartAt(PlayerCard.AtNext));
            Check("one card: back, pause, forward", said.SequenceEqual(new[] { PlayerCommand.Previous, PlayerCommand.Toggle, PlayerCommand.Next }));
            Click(PartAt(PlayerCard.AtInfo));
            Check("one card: the track opens its window", opens.Count == 1 && opens[0].app == tuned && opens[0].track?.Title == "T");
            float wheelFrom = tuned.Volume;
            Wheel(PartAt(PlayerCard.AtInfo), 120);
            Check("one card: the wheel over the track changes the volume", tuned.Volume > wheelFrom && _hcSlider.ShowsValue);
            Click(Center(_hcSlider));
            Check("one card: the slider is the volume of the app", Near(tuned.Volume, 0.5, 0.02));
            Click(Center(_hcMore)); UpdateLayout();
            Check("one card: the actions, the same as of any other app", _menuOpen && _hcRoute.IsVisible && _hcRest.Children.OfType<AGrid>().Count() == 2 && _hcKeep.IsVisible && _hcHeard.IsVisible && _hcHide.IsVisible
                && In(_hcHide, 0, _hcHide.ActualHeight).Y <= _cardBottom.Value && In(_hcMenu, 0, 0).Y > Center(_hcSlider).Y);
            Click(Center(_hcVolIcon)); bool muted = tuned.Mute && said.Count == 3; Click(Center(_hcVolIcon));
            Check("one card: the sign beside the slider mutes and unmutes, the music plays on", muted && !tuned.Mute);
            Click(Center(_hcKeep)); Run(); UpdateLayout();
            ShowPlayer(Tune("Очень длинное название песни, которое не помещается"), tuned); Run(200); UpdateLayout();
            Check("one card: the text ends before the pin", _hcPinMark.Opacity == 1 && PartAt(new Point(_playerCard.TextEnd, 0)).X <= _hcPinMark.TranslatePoint(new Point(7, 7), _root).X - 7 - 7);
            Check("one card: the pin and the dots are level with the track", Near(Center(_hcMore).Y - _hcTop, PlayerCard.AtInfo.Y, 0.6));
            Click(Center(_hcKeep)); Run();
            Click(Center(_hcRoute)); Run(200); UpdateLayout();
            Check("one card: the outputs roll down, the player stays above them", _routeOpen && _playerCard.IsVisible && In(_hcRoutes, 0, 0).Y > Center(_hcRoute).Y);
            OnKey(System.Windows.Input.Key.Escape); Run(200);
            Check("one card: Esc rolls up the outputs first, then the actions", !_routeOpen && _menuOpen);
            _keys = false; _focus = null; _menuOpen = false; Run(200);
            StartKeys(); FocusOn(duo.Root); Run(200); UpdateLayout();
            var stops = Stops();
            Check("one card: Tab goes to the player's buttons, then to the actions", stops.Count(s => _playerCard.IsAncestorOf(s)) == 4 && !stops.Contains(_playerCard.Button) && stops.FindIndex(s => _playerCard.IsAncestorOf(s)) < stops.IndexOf(_hcMore));
            _keys = false; _focus = null;

            // another app plays at the same time: it has a player of its own
            {
                var saidBefore = said.ToList();
                Settle();
                double mainAt = ItemOf(tuned).Offset.Value, rivalAt = ItemOf(rival).Offset.Value;
                var film = new Track { Source = "f", Title = "Film", Artist = "B", Playing = true };
                _others[rival] = film; Settle();
                RingItem filmRing = ItemOf(rival);
                Check("two play: the second has the bars on its ring too, both stay in their places", filmRing.PlayBadge.IsVisible && filmRing.Bars.Opacity > 0.99 && ItemOf(tuned).PlayBadge.IsVisible && _merged == tuned
                    && Near(filmRing.Offset.Value, rivalAt, 0.1) && Near(ItemOf(tuned).Offset.Value, mainAt, 0.1) && _items.Count(i => !i.Removing && i.PlayBadge.IsVisible) == 2);
                said.Clear();
                PollAt(RingAt(filmRing)); Run(200); UpdateLayout();
                Check("two play: the card of the second has its own track and buttons", _hovered == filmRing && _playerCard.IsVisible && _playerCard.Track == film && _playerCard.App == rival && _hcTitleBtn.Opacity < 0.01 | !_hcTitleBtn.IsVisible);
                Check("two play: the pointer turns its bars into \"pause\", not those of the other", filmRing.Bars.Opacity < 0.01 && ItemOf(tuned).Bars.Opacity > 0.99);
                Click(RingAt(filmRing));
                Check("two play: a click on its ring pauses it and does not mute", said.SequenceEqual(new[] { PlayerCommand.Toggle }) && !rival.Mute && Said(filmRing).Contains("Film B"));
                _others[rival] = film.Toggled(); Run(200);
                Check("two play: paused, it keeps \"play\" on its ring and the player in its card", filmRing.PlayBadge.IsVisible && filmRing.Bars.Opacity < 0.01 && _playerCard.Track is { Playing: false, Title: "Film" } && ItemOf(tuned).Bars.Opacity > 0.99);
                PollAt(RingAt(ItemOf(tuned))); Run(200); UpdateLayout();
                Check("two play: the card of the first shows the first again", _playerCard.App == tuned && _playerCard.Track.Title != "Film" && _playerCard.IsVisible);
                {
                    var line = _hcSlider; var lineOwn = ItemOf(tuned).App.Accent;
                    void Calm() => line.GetType().GetMethod("Morph", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(line, new object[] { false, false });
                    PointAt(line, false); Calm();
                    bool lineCalm = line.FillColor == Theme.Ink.Color && lineOwn != Theme.Ink.Color;
                    PointAt(line, true); bool lineLit = line.FillColor == lineOwn;
                    PointAt(line, false); bool calmAgain = line.FillColor == Theme.Ink.Color;
                    Check("slider: white at rest, the colour of the app under the pointer", lineCalm && lineLit && calmAgain);
                    line.Show(line.Value);
                    Check("slider: the colour of the app while the volume changes by the wheel or the keys", line.FillColor == lineOwn);
                    tuned.Mute = true; Run(100); Calm(); bool grey = line.FillColor == Theme.MutedFill(Theme.Text3.Color); tuned.Mute = false; Run(100); Calm();
                    SetTheme(2); Run(5); bool dark = line.FillColor == Theme.Ink.Color; SetTheme(0); Run(5);
                    Check("slider: grey without sound, dark at rest on the light theme", grey && dark);
                }
            {
                // from card to card: the gradient fills the shape in every frame of the way
                var coverWas = _cardApp; double uncovered = 0, wouldBe = 0; int coverFrames = 0;
                foreach (var coverFrom in new[] { _audio.Mic, _audio.Master })
                    foreach (bool there in new[] { false, true })
                    {
                        SetHovered(ItemOf(there ? tuned : coverFrom)); _playerCard.Backdrop.Recipe = GradientRecipe.All[0];
                        for (int i = 0; i < 90; i++)
                        {
                            Frame(1 / 60.0);
                            var under = _playerCard.Backdrop;
                            if (under.Visibility != Visibility.Visible) continue;
                            coverFrames++;
                            double shapeTop = _cardTop.Value, shapeBottom = _cardBottom.Value, shapeH = Math.Min(shapeBottom - shapeTop, under.Height), at0 = Canvas.GetTop(under);
                            uncovered = Math.Max(uncovered, Math.Max(at0 - shapeTop, shapeTop + shapeH - at0 - under.Height));
                            wouldBe = Math.Max(wouldBe, Math.Max(_hcTop - shapeTop, shapeTop + shapeH - _hcTop - under.Height));
                        }
                    }
                Check($"gradient: no dark strip over or under it while the card moves ({coverFrames} frames, {uncovered:0.0}; held still it would be {wouldBe:0.0})", coverFrames > 60 && uncovered < 0.1 && wouldBe > 8);
                // the same room at the edges of both cards, to what the eye sees: letters or picture above, the line under
                SetHovered(ItemOf(_audio.Mic)); Run(); UpdateLayout();
                double smallTop = _hcTitle.TranslatePoint(new Point(0, _hcTitle.BaselineOffset), _root).Y - Ui.CapHeight(_hcTitle) - _cardTop.Value, smallUnder = _cardBottom.Value - Center(_hcSlider).Y - 2,
                       smallIn = Center(_hcSlider).Y - 2 - _hcTitle.TranslatePoint(new Point(0, _hcTitle.BaselineOffset), _root).Y;
                SetHovered(ItemOf(tuned)); Run(); UpdateLayout();
                var sleeve = Below(_playerCard).OfType<Image>().First(i => i.IsVisible && i.ActualHeight >= 28);
                double playerTop = sleeve.TranslatePoint(new Point(), _root).Y - _cardTop.Value, playerUnder = _cardBottom.Value - Center(_hcSlider).Y - 2;
                Check($"the player has the same room above and below as the small card ({playerTop:0.0} and {smallTop:0.0}, {playerUnder:0.0} and {smallUnder:0.0}; inside {smallIn:0.0})", Near(playerTop, Dim.CardEdge, 0.1) && Near(smallTop, Dim.CardEdge, 0.5) && Near(playerUnder, Dim.CardEdge, 0.1) && Near(smallUnder, Dim.CardEdge, 0.1) && Near(smallIn, Dim.CardInside, 1));
                SetHovered(ItemOf(coverWas ?? tuned)); Run();
            }
                Check("gradient: under the card of the app that plays too", _playerCard.Backdrop.IsVisible && Near(_playerCard.Backdrop.Opacity, 1, 0.01) && _hcSlider.Rail == Theme.ArtRail);
                Check("gradient: the pin, the dots and the volume sign over it take its colour", _hcPinMark.Brush == Theme.ArtText2 && _moreInk.Color == Theme.ArtText2.Color && _hcVolIcon.InkNow == Theme.ArtText2.Color);
                PollAt(RingAt(ItemOf(solo))); Run(200); UpdateLayout();
                Check("gradient: not under the card of a silent app", !_playerCard.Backdrop.IsVisible && _hcSlider.Rail == Theme.Rail);
                Check("without the gradient they keep their own", _hcPinMark.Brush == Theme.Text2 && _moreInk.Color == Theme.Text2.Color && _hcVolIcon.InkNow == Theme.Text2.Color);
                Check("two play: the card of a silent app is a plain one", !_playerCard.IsVisible && _hcTitleBtn.IsVisible && _playerCard.App == tuned);
                _others.Clear(); Settle();
                Check("two play: the second is a plain ring once its track is gone", !filmRing.PlayBadge.IsVisible && ItemOf(tuned).PlayBadge.IsVisible);
                PollAt(RingAt(ItemOf(tuned))); Run(200); UpdateLayout(); said.Clear(); said.AddRange(saidBefore);
            }

            // nothing moves under the pointer: the others make room around it
            double RingY(RingItem it) => _colCY.Value - _colH.Value / 2 + it.Offset.Value;
            double ringStood = RingY(duo);
            ShowPlayer(Tune("Other"), rival); SyncItems(); Run(200); UpdateLayout();
            Click(RingAt(duo)); bool mutesAgain = tuned.Mute && said.Count == 3; tuned.Mute = false;
            Check("one button: another app plays while the card is open: it is the player at once, the ring under the pointer stays, its card is a plain one", Near(RingY(duo), ringStood, 0.1) && _merged == rival && _hovered == duo && !_playerCard.IsVisible && _hcTitleBtn.IsVisible && !duo.PlayBadge.IsVisible && mutesAgain);
            Settle();
            Check("one button: once it is closed the other app has the place", _merged == rival && Near(ItemOf(rival).Offset.Value, _playerOff.Value, 0.1) && ItemOf(tuned) != null && ItemOf(rival).PlayBadge.IsVisible);
            _settings.Hidden.Add(new HiddenApp { Key = rival.PinKey, Name = rival.Name }); Settle();
            Check("one button: a hidden app stays hidden, the player has its own button", _merged == null && ItemOf(rival) == null && _playerCard.Button.IsVisible);
            HiddenPlayerChecks(Check, rival, n => Run(n), Settle, Click, RightClick, said);
            _settings.Hidden.Clear(); Settle();
            SecondPlayerChecks(Check, rival, tuned, n => Run(n), Settle, Click, said);
            LiveChecks(Check, rival, tuned, n => Run(n), Settle, RightClick);
            ShowPlayer(null, null); Settle();
            Check("one button: nothing plays: two buttons again", _merged == null && _playerCard.Button.IsVisible && LiveCount == ringsBefore && Near(_colH.Value, tallBefore, 0.2) && _items.All(i => !i.PlayBadge.IsVisible));
            _keys = false; _focus = null; SetHovered(null); Run();

            // a double click on the slider takes the last change back
            solo.Volume = 0.8f; solo.Before = null;
            PollAt(RingAt(ItemOf(solo))); Run();
            double knobY = _hcSlider.ActualHeight / 2;
            Down(In(_hcSlider, 150, knobY)); Move(In(_hcSlider, 40, knobY)); Up(at); Run();
            double slipped = solo.Volume;
            void Twice() { var p = at; Down(p); Up(p); Down(p); Up(p); Run(); }
            Twice(); double back = solo.Volume;
            await Task.Delay(System.Windows.Forms.SystemInformation.DoubleClickTime + 50);
            Twice();
            Check($"a double click goes back to the volume before a slip, another one forth ({slipped:0.00} {back:0.00} {solo.Volume:0.00})", slipped < 0.3 && Near(back, 0.8) && Near(solo.Volume, slipped, 0.02));
            await Task.Delay(System.Windows.Forms.SystemInformation.DoubleClickTime + 50);
            solo.Volume = 0.6f; solo.WheelBegins(); Wheel(RingAt(ItemOf(solo)), -120); Wheel(RingAt(ItemOf(solo)), -120); Run();
            at = In(_hcSlider, 40, knobY); Twice();
            Check("also after turns of the wheel over the ring", Near(solo.Volume, 0.6));
            SetHovered(null); Run();

            // the left edge
            Point Seen(FrameworkElement el) => el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), this);
            bool Upright() => Parts<FrameworkElement>(_root).Where(e => e.IsVisible && e.ActualWidth > 0 && e is TextBlock or VectorIcon or MiniSlider or System.Windows.Controls.Image)
                .All(e =>
                {
                    // turned is fine (a chevron), mirrored is not
                    Point o = e.TranslatePoint(new Point(), this);
                    Vector x = e.TranslatePoint(new Point(1, 0), this) - o, y = e.TranslatePoint(new Point(0, 1), this) - o;
                    return Vector.CrossProduct(x, y) > -1e-6;
                });
            var volumesBefore = _audio.AllApps.Select(a => a.Volume).ToList();
            _testMonitors = new List<(string, System.Drawing.Rectangle, bool)> { (@"\\.\DISPLAY1", new System.Drawing.Rectangle(-1920, 0, 1920, 1036), false), (@"\\.\DISPLAY2", new System.Drawing.Rectangle(0, 0, 1920, 1036), true) };
            double unit = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Click(Foot(0));
            Click(SectionAt(_placePage)); await Task.Delay(SectionMs); Run();
            var places = Parts<ABorder>(_placePage).ToList();
            Check("the place has a section: two edges and two monitors", _page == _placePage && places.Count == 4 && Access.Of(places[3]).Name().StartsWith("Монитор 2, основной"));
            Toggle touches = Parts<Toggle>(_placePage).Single();
            bool touchWas = touches.IsOn || _settings.EdgeOpens; Click(Center(touches)); bool touchOn = touches.IsOn && _settings.EdgeOpens; Click(Center(touches));
            Check("the edge that opens is the last on this page, off until it is switched on", !touchWas && touchOn && !_settings.EdgeOpens && Center(touches).Y > Center(places[3]).Y);
            double gearRight = Seen(_gear).X;
            bool besideRound = Seen(_side).X < Seen(_pages).X && Seen(_pages).X < Seen(_gear).X + SectionW;
            Click(Center(places[1])); Run(); UpdateLayout();
            Check("the left edge: the open panel moves over at once", _settings.LeftEdge && Near(Left * unit, 0, 1) && Near(Seen(_gear).X, WinW - gearRight, 0.6) && _page == _placePage && Upright());
            Check("the column stands at the rounded side at both edges", besideRound && Seen(_side).X > Seen(_pages).X);
            Click(Center(places[0 + 2])); Run();
            Check("another monitor: the panel is at its edge", _settings.Monitor == @"\\.\DISPLAY1" && Near(Left * unit, -1920, 1));
            _testMonitors.RemoveAt(0); Placement();
            Check("a monitor that is gone gives way to the main one, the choice is kept", Near(Left * unit, 0, 1) && _settings.Monitor == @"\\.\DISPLAY1");
            _settings.Monitor = "";
            Click(Foot(0)); Run(); UpdateLayout();
            Check("the left edge: the column is at the edge", Near(Seen(ItemOf(solo).Root).X, Dim.ColW / 2, 0.6) && Upright());
            PollAt(RingAt(ItemOf(solo))); Run(); UpdateLayout();
            var clip = _hc.TransformToAncestor(this).TransformBounds(_hc.Clip.Bounds);
            Check("the left edge: the card is right of it, uncovered and readable", _hovered?.App == solo && Seen(_hcTitle).X > Dim.ColW && clip.Left < Dim.ColW + 1 && Near(clip.Right, Dim.ColW + CardW, 1) && Upright());
            Down(In(_hcSlider, _hcSlider.ActualWidth - 8, knobY)); Up(at); Run();
            Check("the left edge: louder is still to the right", solo.Volume > 0.95 && _hcSlider.TranslatePoint(new Point(100, 0), this).X > _hcSlider.TranslatePoint(new Point(), this).X);
            PollAt(Foot(3)); Run(); UpdateLayout();
            Check("the left edge: the player", _extra == Extra.Player && Seen(_playerCard).X > Dim.ColW && Upright());
            PollAt(Foot(1)); Run(); UpdateLayout();
            Check("the left edge: the charge", _extra == Extra.Devices && Upright());
            foreach (int k in new[] { 2, 1 }) { Click(Foot(k)); Run(); UpdateLayout(); Check("the left edge: a big panel " + _big, PanelOpen && Upright()); Click(Foot(0)); Run(); }
            foreach (var (a, v) in _audio.AllApps.Zip(volumesBefore)) a.Volume = v;
            SetHovered(null);
            _settings.LeftEdge = false; _testMonitors = null; Placement(); Run(); UpdateLayout();
            Check("and back at the right edge", Near(Seen(_gear).X, gearRight, 0.6) && _root.FlowDirection == FlowDirection.LeftToRight && Upright());

            // the corner of the column moves in step with the card beside it
            bool sysWas = _settings.ShowSystem, micWas = _settings.ShowMic;
            _settings.ShowSystem = _settings.ShowMic = false; SyncItems(); Run(); UpdateLayout();
            double Apart(Action go)
            {
                double from = _cardTop.Value, cornerFrom = _shape.TopDrawn;
                var way = new List<(double card, double corner)>();
                go();
                for (int i = 0; i < 150; i++) { Frame(1 / 60.0); foreach (var _ in _shape.Pieces()) { } way.Add((_cardTop.Value, _shape.TopDrawn)); }
                var end = way[^1];
                return Math.Abs(end.corner - cornerFrom) < 0.3 ? 9 : way.Max(w => Math.Abs((w.card - from) / (end.card - from) - (w.corner - cornerFrom) / (end.corner - cornerFrom)));
            }
            SetHovered(ItemOf(solo)); Run();
            double toPlayer = Apart(() => SetExtra(Extra.Player)), toRing = Apart(() => SetHovered(ItemOf(solo)));
            Check($"the corner of the column keeps step with the card, there and back ({toPlayer:0.00} {toRing:0.00})", toPlayer < 0.12 && toRing < 0.12);
            _settings.ShowSystem = sysWas; _settings.ShowMic = micWas; SetHovered(null); SyncItems(); Run();

            {
                // all pieces turn the same way: where two of them overlap one fill must not leave a hole
                double Turn(Geometry g)
                {
                    var pts = g.GetFlattenedPathGeometry().Figures.SelectMany(f => new[] { f.StartPoint }.Concat(f.Segments.SelectMany(x => x is PolyLineSegment p ? (IEnumerable<Point>)p.Points : new[] { ((LineSegment)x).Point }))).ToList();
                    return Enumerable.Range(0, pts.Count).Sum(k => pts[k].X * pts[(k + 1) % pts.Count].Y - pts[(k + 1) % pts.Count].X * pts[k].Y);
                }
                var turns = new List<int>();
                SetHovered(ItemOf(solo)); Run(); turns.AddRange(_shape.Pieces().Select(g => Math.Sign(Turn(g)))); SetHovered(null); Run();
                Check($"the outlines of the body all run the same way round ({turns.Count})", turns.Count >= 4 && turns.Distinct().Count() == 1);
            }

            // both ends of any card are level with the ends of the column, or far enough from them for a clean curve
            {
                var stepsSeen = new List<string>(); int cardsSeen = 0, levelSeen = 0; double lowWorst = 0;
                var hiddenWas = _settings.Hidden.ToList();
                var canHide = _items.Select(i => i.App).Where(IsApp).ToList();
                foreach (var (withSys, withMic) in new[] { (true, true), (false, true), (false, false) })
                    for (int goneBy = 0; goneBy < canHide.Count; goneBy++)
                    {
                        _settings.ShowSystem = withSys; _settings.ShowMic = withMic;
                        _settings.Hidden.Clear(); _settings.Hidden.AddRange(canHide.Take(goneBy).Select(a => new HiddenApp { Key = a.PinKey, Name = a.Name }));
                        SetHovered(null); SyncItems(); Run(150);
                        void Look(string what)
                        {
                            double colEndT = _colCY.Target - _colH.Target / 2, colEndB = _colCY.Target + _colH.Target / 2;
                            double gapT = _cardTop.Target - colEndT, gapB = colEndB - _cardBottom.Target;
                            cardsSeen++; if (Math.Abs(gapB) < 0.01) levelSeen++;
                            if (gapT > 0.01 && gapT < 23.9 || gapB > 0.01 && gapB < 23.9) stepsSeen.Add($"{what} {_items.Count}: {gapT:0.0} {gapB:0.0}");
                        }
                        foreach (var ringSeen in _items.ToList())
                        {
                            SetHovered(ringSeen); Run(6); Look(ringSeen.App.Name);
                            if (!HasActions(ringSeen.App)) continue;
                            _menuOpen = true; Run(60); UpdateLayout(); Look(ringSeen.App.Name + " menu");
                            lowWorst = Math.Max(lowWorst, Math.Abs(_cardBottom.Value - In(_hcHideText, 0, 0).Y - _hcHideText.BaselineOffset - 24));
                            if (IsApp(ringSeen.App)) { ToggleRoutes(); Run(6); Look(ringSeen.App.Name + " outputs"); ToggleRoutes(); }
                            _menuOpen = false; Run(6);
                        }
                        SetExtra(Extra.Devices); Run(6); Look("devices"); SetExtra(Extra.None); Run(6);
                    }
                _settings.Hidden.Clear(); _settings.Hidden.AddRange(hiddenWas);
                _settings.ShowSystem = sysWas; _settings.ShowMic = micWas; SetHovered(null); SyncItems(); Run(300);
                Check($"no step where a card ends beside the end of the column ({cardsSeen} cards, {levelSeen} level with it) " + string.Join("; ", stepsSeen.Take(12)), stepsSeen.Count == 0 && cardsSeen > 60 && levelSeen > 5);
                Check($"a longer card keeps its room under the last row ({lowWorst:0.0})", lowWorst < 0.9);
            }

            // the hints of the first time
            Collapse(); Run(300);
            _testHints = true; _settings.HintsShown = false;
            Expand(); Run(); UpdateLayout();
            Check("the first time the panel opens with a hint beside an app", HintOpen && _hintCard.Opacity == 1 && IsApp(_hintRing.App) && _hintTitle.Text == "Колесо" && _hintWhat.Text == "Громкость" && _cardTop.Value <= Seen(_hintRing.Root).Y && _cardBottom.Value >= Seen(_hintRing.Root).Y);
            string hintFaults = PressFaults(_hintButton, _hintButton, Theme.CellHover, () => Theme.Current == 0 ? Theme.Cell : Theme.Chip);
            Check("the button of the hints is seen under the pointer and pressed " + hintFaults, hintFaults == "" && _hint == HintWheel);
            PollAt(RingAt(ItemOf(solo))); Run();
            Check("pointing at a ring leaves the hint there", _hintCard.Opacity == 1 && !_hc.IsVisible);
            Click(RingAt(ItemOf(solo)));
            Check("another action does not take it away", _hint == HintWheel && !_hintTimer.IsEnabled);
            Click(RingAt(ItemOf(solo)));
            Wheel(RingAt(ItemOf(solo)), 120); await Task.Delay(300); bool notYet = _hint == HintWheel;   // what was done is seen first
            for (int i = 0; i < 30 && _hint == HintWheel; i++) await Task.Delay(100);   // a busy computer is late
            Run();
            Check("what it tells about, done on any ring, brings the next", notYet && _hintTitle.Text == "Клик" && _hintWhat.Text == "Без звука");
            Click(Center(_hintButton)); bool rightNext = _hintTitle.Text == "Правый клик"; Click(Center(_hintButton));
            Check("so does its button, the last one is done", rightNext && _hintTitle.Text == "Средний клик" && _hintWhat.Text == "Только это" && _hintNext.Text == "Готово");
            StartKeys(); Run(); bool forMouse = !_hintCard.IsVisible; _keys = false; _focus = null; Run();
            Check("the keyboard gets none", forMouse && _hintCard.IsVisible);
            Click(Center(_hintButton)); Run(); PollAt(RingAt(ItemOf(solo))); Run();
            Check("then the cards are back for good", _settings.HintsShown && !_hintCard.IsVisible && _hc.IsVisible);
            Collapse(); Run(300); Expand(); Run();
            Check("and the hints do not come again", _hint < 0);
            _settings.HintsShown = false; Collapse(); Run(300); Expand(); Run(); Collapse(); bool flash = !_settings.HintsShown;
            Run(300); Expand(); Run(); NextHint(); Collapse(); Run(300);
            Check("a panel that flashed by does not count, a half-read one does", flash && _settings.HintsShown);
            _testHints = false;

            Expand(); Run();

            // the tray menu from the keyboard
            ShowTrayMenu(new System.Drawing.Point(1700, 1040), () => { }); Run(10);
            string Lit() => _trayLit == null ? "" : AutomationProperties.GetName(_trayLit);
            var trayRow = ((StackPanel)((Border)_tray.Content).Child).Children.OfType<ABorder>().First();
            string trayLooks = string.Join(" ", PressLooks(trayRow, trayRow));
            Check("a row of the tray menu is lit and pressed in the dark colours " + trayLooks, trayLooks == "#00FFFFFF #FF242424 #FF292929 #00FFFFFF #00FFFFFF" && _tray != null && _trayLit == null);
            _trayKey(System.Windows.Input.Key.Down); string firstRow = Lit();
            _trayKey(System.Windows.Input.Key.Up); string lastRow = Lit();
            _trayKey(System.Windows.Input.Key.Up); string outputRow = Lit();
            _trayKey(System.Windows.Input.Key.Enter); bool subOpen = _traySub.IsOpen; string deviceRow = Lit();
            _trayKey(System.Windows.Input.Key.Escape); bool backOut = !_traySub.IsOpen && _tray != null && Lit() == outputRow;
            _trayKey(System.Windows.Input.Key.Home); _trayKey(System.Windows.Input.Key.Down); string secondRow = Lit();
            Check($"arrows walk through the tray menu ({firstRow}, {lastRow}, {outputRow}, {deviceRow})", firstRow == "Показать панель" && lastRow == "Выход" && outputRow == "Вывод звука"
                  && subOpen && deviceRow.StartsWith(_audio.OutputDevices()[0].Name) && backOut && secondRow == "Микшер");
            _trayKey(System.Windows.Input.Key.Enter); Run();
            Check("Enter chooses a row", _tray == null && _big == Big.Mixer);
            OpenPanel(Big.None); Run();

            // the big panels have the edges of the cards: 24 above and left of the title, frames as far from both sides
            {
                OpenPanel(Big.Mixer); Run(300); UpdateLayout();
                double TitleTop(TrackedText head) => head.TranslatePoint(new Point(0, Ui.LhPageTitle / 2), _root).Y - 8 - _cardTop.Value;   // capitals of 16 in the middle of the line
                double TitleLeft(FrameworkElement head) => head.TranslatePoint(new Point(), _root).X - (Edge - PanelW);
                var heads = new List<string> { $"{TitleTop(_mixer.Title):0} {TitleLeft(_mixer.Title):0}" };
                OpenPanel(Big.None); Run(); OpenPanel(Big.Settings); Run(300); UpdateLayout();
                heads.Add($"{TitleTop(_settingsTitle):0} {TitleLeft(_settingsTitle):0}"); bool oneLine = TitleTop(_title) == TitleTop(_settingsTitle) && Near(TitleLeft(_title), SectionX, 0.1);
                var frame = Below(_page).OfType<Border>().First(b => b.Background == Theme.Cell && b.IsVisible);
                double frameLeft = TitleLeft(frame), frameRight = Edge - frame.TranslatePoint(new Point(frame.ActualWidth, 0), _root).X;
                OpenPanel(Big.None); Run(); OpenPanel(Big.Devices); Run(300); UpdateLayout();
                var devHead = Below(_devicesPanel).OfType<TrackedText>().First();
                heads.Add($"{TitleTop(devHead):0} {TitleLeft(devHead):0}");
                Check($"the titles of the big panels stand in one place ({string.Join(", ", heads)}), the title of a section and its frames 234 from there and 14 from the edge of the screen ({frameLeft:0} {frameRight:0})", oneLine && heads.Distinct().Count() == 1 && heads[0] == "24 24" && Near(frameLeft, 234, 0.1) && Near(frameRight, Dim.G, 0.1));
                OpenPanel(Big.None); Run();

                string langWas = Loc.Lang; bool edgeWas = _settings.LeftEdge;
                var sides = new List<string>();
                foreach (bool atLeft in new[] { false, true })
                    foreach (string tongue in new[] { "ru", "ar" })
                    {
                        _settings.LeftEdge = atLeft; Placement(); SetLanguage(tongue); Run();
                        OpenPanel(Big.Mixer); Run(300); UpdateLayout();
                        var sidesRow = _mixer.Apps.First(a => !a.Mono);   // the drawn icons have unseen room around them for the slash
                        var ends = new[] { (FrameworkElement)_mixer.SliderOf(sidesRow), _mixer.PartsOf(sidesRow).icon }
                            .SelectMany(p => new[] { p.TranslatePoint(new Point(), _root).X, p.TranslatePoint(new Point(p.ActualWidth, 0), _root).X }).ToList();
                        sides.Add($"{ends.Min() - (Edge - PanelW):0} {Edge - ends.Max():0}");
                        OpenPanel(Big.None); Run();
                        foreach (var framed in new[] { Big.Settings, Big.Devices })
                        {
                            OpenPanel(framed); Run(300); UpdateLayout();
                            var frameSeen = framed == Big.Settings ? Below(_page).OfType<Border>().First(b => b.Background == Theme.Cell && b.IsVisible) : Below(_devicesPanel).OfType<Border>().First(b => b.Background == Theme.DeviceCell && b.IsVisible);
                            var across = new[] { framed == Big.Settings ? _at.Row : frameSeen, frameSeen }.SelectMany(p => new[] { p.TranslatePoint(new Point(), _root).X, p.TranslatePoint(new Point(p.ActualWidth, 0), _root).X }).ToList();
                            sides.Add($"{across.Min() - (Edge - PanelW):0} {Edge - across.Max():0}");
                            OpenPanel(Big.None); Run();
                        }
                    }
                _settings.LeftEdge = edgeWas; Placement(); SetLanguage(langWas); Run(); UpdateLayout();
                Check($"the rows of the mixer and the frames of the other panels keep 24 at the rounded side (the settings: their column) and 14 at the screen's, at both edges and in both directions ({string.Join(", ", sides)})", sides.All(d => d == "24 14"));
            }

            // the switches: a flat capsule in a capsule
            {
                string swLang = Loc.Lang; bool swEdge = _settings.LeftEdge;
                List<string> swShape = new List<string>(), swPlace = new List<string>(), swPressed = new List<string>(), swCut = new List<string>();
                int swBig = 0, swSmall = 0; double swLeast = 999;
                Rect SwKnob(Toggle t) => t.Knob.TransformToAncestor(t).TransformBounds(new Rect(t.Knob.RenderSize));
                void SwShape(Toggle t, bool small)
                {
                    var (trackW, trackH, knobW, knobH) = small ? (40.0, 18.0, 22.0, 14.0) : (52.0, 24.0, 32.0, 20.0);
                    if (small) swSmall++; else swBig++;
                    bool was = t.IsOn;
                    foreach (bool on in new[] { false, true })
                    {
                        t.Set(on, false); t.UpdateLayout();
                        var k = SwKnob(t); var track = (Border)t.Children[0];
                        bool fits = Near(track.ActualWidth, trackW, 0.01) && Near(track.ActualHeight, trackH, 0.01) && track.CornerRadius.TopLeft == trackH / 2
                            && Near(k.Width, knobW, 0.01) && Near(k.Height, knobH, 0.01) && t.Knob.CornerRadius.TopLeft == knobH / 2 && t.Knob.Effect == null
                            && Near(on ? trackW - k.Right : k.Left, 2, 0.01) && Near(k.Top, 2, 0.01) && Near(trackH - k.Bottom, 2, 0.01);
                        if (!fits) swShape.Add($"{track.ActualWidth}x{track.ActualHeight} {(on ? "on" : "off")} {k}");
                    }
                    t.Set(was, false);
                }
                async Task SwPress(Toggle t)
                {
                    bool was = t.IsOn;
                    foreach (bool on in new[] { false, true })
                    {
                        t.Set(on, false); t.UpdateLayout(); double rest = t.Knob.ActualWidth, widest = 0, least = 99;   // on the way the layout rounds the width, not the shift: half a pixel
                        async Task Watch()
                        {
                            for (var sw = System.Diagnostics.Stopwatch.StartNew(); sw.ElapsedMilliseconds < 340; await Task.Delay(12))
                            { t.UpdateLayout(); var k = SwKnob(t); widest = Math.Max(widest, k.Width); least = Math.Min(least, Math.Min(k.Left, t.ActualWidth - k.Right)); }
                        }
                        t.Press(true); await Watch(); var held = SwKnob(t);
                        bool toMiddle = Near(on ? t.ActualWidth - held.Right : held.Left, 2, 0.05) && held.Width >= rest + 4 - 0.05;
                        t.Set(!on, true); await Watch();
                        if (!toMiddle || least < 1.4 || widest > t.ActualWidth - 4) swPressed.Add($"{t.ActualWidth} {(on ? "on" : "off")}: {held}, least {least:0.00}, widest {widest:0.0}");
                    }
                    t.Set(was, false);
                }
                // the row ends where its frame does, less 16; in the menu where the slider does
                void SwPlace(Toggle t, FrameworkElement around, double want, string where)
                {
                    Rect In(FrameworkElement e) => e.TransformToAncestor(this).TransformBounds(new Rect(e.RenderSize));
                    var (a, b) = (In(around), In(t));
                    double got = Loc.Rtl ? b.Left - a.Left : a.Right - b.Right;
                    if (!Near(got, want, 0.1)) swPlace.Add($"{where} {Loc.Lang} {got:0.0}");
                }
                void SwLabel(Toggle t)
                {
                    var label = ((Panel)t.Parent).Children.OfType<TextBlock>().First();
                    double free = label.ActualWidth - Ui.Wanted(new TextBlock { Text = label.Text, FontFamily = label.FontFamily, FontSize = label.FontSize, FontWeight = label.FontWeight, Language = label.Language }).Width;
                    var (l, s) = (label.TransformToAncestor(_root).TransformBounds(new Rect(label.RenderSize)), t.TransformToAncestor(_root).TransformBounds(new Rect(t.RenderSize)));
                    swLeast = Math.Min(swLeast, free);
                    l.Inflate(-0.5, 0);   // the place of the label may touch the switch, not lie under it
                    if (free < -0.5 || label.Text == "" || l.IntersectsWith(s)) swCut.Add($"{Loc.Lang} «{label.Text}» {free:0.0}");
                }
                foreach (bool atLeft in new[] { false, true })
                    foreach (var l in Loc.Languages)
                    {
                        _settings.LeftEdge = atLeft; Placement(); SetLanguage(l.code); Run();
                        bool swFirst = !atLeft && l.code == "ru";
                        OpenPanel(Big.Settings); Run(200); UpdateLayout();
                        foreach (var page in _sections.Select(s => s.Page))
                        {
                            OpenSection(page, false); Run(5); UpdateLayout();
                            foreach (var t in Below(page).OfType<Toggle>().Where(t => t.IsVisible).ToList())
                            {
                                DependencyObject swUp = t; while (!(swUp is Border { Background: var swBack } && swBack == Theme.Cell)) swUp = VisualTreeHelper.GetParent(swUp);
                                SwPlace(t, (FrameworkElement)swUp, 16, "settings"); SwLabel(t);
                                if (swFirst) SwShape(t, false);
                            }
                            if (page == _alertsPage && swFirst) await SwPress(Below(page).OfType<Toggle>().First());
                        }
                        OpenPanel(Big.None); Run();
                        SetHovered(_items.First(i => i.App.PinKey == "chrome.exe" && !i.Removing)); _menuOpen = true; Run(); UpdateLayout();
                        foreach (var t in new[] { _hcPinSwitch, _hcHeardSwitch })
                        {
                            SwPlace(t, _hcMenu, MenuPadX, "menu"); SwLabel(t);
                            if (swFirst) SwShape(t, true);
                        }
                        if (swFirst)
                        {
                            var loose = new Toggle(false, small: true) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };   // the menu sets its own ones back to the state of the app
                            _root.Children.Add(loose); UpdateLayout(); await SwPress(loose); _root.Children.Remove(loose);
                        }
                        _menuOpen = false; SetHovered(null); Run();
                        // the card of the VPN has the small one too
                        double favourites = CardW - CardPadL - CardPadR - _favorites.Width - Gap - Ui.Wanted(Ui.Styled(Loc.S("Только избранные", "Favorites only"), Ui.Style.Body, Theme.Text)).Width;
                        if (favourites < 0) swCut.Add($"{Loc.Lang} VPN {favourites:0.0}");
                    }
                _settings.LeftEdge = swEdge; Placement(); SetLanguage(swLang); Run(); UpdateLayout();
                Check($"switches: 52x24 with a knob of 32x20 in the settings ({swBig}), 40x18 with one of 22x14 in the menu ({swSmall}), flat and round, 2 around the knob on and off " + string.Join(", ", swShape.Take(4)), swShape.Count == 0 && swBig == 17 && swSmall == 2);
                Check("switches: a pressed knob stretches to the middle and never leaves its track " + string.Join(", ", swPressed), swPressed.Count == 0);
                Check("switches: 16 from the edge of the frame in the settings, in line with the slider in the menu, at both edges in every language " + string.Join(", ", swPlace.Take(6)), swPlace.Count == 0);
                Check($"switches: no label is cut in any language (least room {swLeast:0.0}) " + string.Join(", ", swCut.Distinct()), swCut.Count == 0);
            }

            // two windows of one app
            _testStreams = new List<AudioStream> { new AudioStream { Pid = 1, Title = "Radio" }, new AudioStream { Pid = 2, Title = "Podcast" } };
            SetHovered(null); Run(); SetHovered(_items.First(i => i.App.PinKey == "chrome.exe" && !i.Removing)); Run();
            { UpdateLayout(); var (pillTight, pillSeen) = TightSliders(); Check($"the pill keeps clear of the letters: windows of an app ({pillSeen}) " + pillTight, pillTight == "" && pillSeen >= 2); }
            Check("the sliders of two windows have names of their own", _streamRows.Select(r => AutomationProperties.GetName(r.Slider)).SequenceEqual(new[] { "Громкость окна: Radio", "Громкость окна: Podcast" }));
            _testStreams = null; SetHovered(null); Run();

            // keys that another program holds
            OpenPanel(Big.Settings); OpenSection(_keysPage, false);
            _hotkeyFailed.Add(1); foreach (var p in _hotkeyRows) p(); Run();
            var keyRows = Parts<ABorder>(_keysPage).Where(r => Access.Of(r)?.Name != null).Select(r => Access.Of(r).Name()).ToList();
            Check("taken keys are named, not only coloured", keyRows.Count(n => n.Contains("Занято другой программой")) == 1 && keyRows[1] == "Микрофон, Win + Alt + N, Занято другой программой");
            _hotkeyFailed.Clear(); foreach (var p in _hotkeyRows) p(); OpenPanel(Big.None); Run();
            KeycapChecks(Check, frames => Run(frames));

            // the cover comes after the title, or slowly
            {
                var service = new PlayerService(Dispatcher);
                var png = Painted(64, 64);
                async Task<Windows.Storage.Streams.IRandomAccessStreamReference> Given(byte[] b)
                {
                    var s = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                    var writer = new Windows.Storage.Streams.DataWriter(s); writer.WriteBytes(b); await writer.StoreAsync();
                    return Windows.Storage.Streams.RandomAccessStreamReference.CreateFromStream(s);
                }
                var late = new Track { Source = "s", Title = "Late" };
                bool nothingYet = await service.CoverOf(late, null, true) == null;
                var arrived = await service.CoverOf(late, await Given(png), true);
                Check("a cover that comes after the title is shown", nothingYet && arrived != null && ReferenceEquals(await service.CoverOf(late, null, false), arrived));
                var slow = new Track { Source = "s", Title = "Slow" };
                bool missed = await service.CoverOf(slow, new SlowPicture(), true) == null && service.CoverStale;
                Check("a slow cover is asked for again", missed && await service.CoverOf(slow, await Given(png), service.CoverStale) != null);
            }

            // the colours the owner chose for the dark theme on 2026-12-25; the others keep theirs
            static string Frames() => string.Join(" ", new[] { Theme.Cell, Theme.DeviceCell, Theme.CellHover, Theme.Chip, Theme.CellPress }.Select(b => b.Color.ToString()));
            Theme.Apply(0); string darkFrames = Frames(); Theme.Apply(2); string lightFrames = Frames(); Theme.Apply(3); string glassFrames = Frames();
            Check("dark theme: frames #1A1A1A, lit #242424, pressed #292929 " + darkFrames, darkFrames == "#FF1A1A1A #FF1A1A1A #FF242424 #FF242424 #FF292929");
            Check("light theme: the colours stay, a press adds none " + lightFrames, lightFrames == "#FFF2F2F5 #FFF2F2F5 #FFE9E9EE #FFF0F0F3 #FFE9E9EE");
            Check("glass: the colours stay, a press adds none " + glassFrames, glassFrames == "#33000000 #17FFFFFF #1AFFFFFF #29FFFFFF #1AFFFFFF");

            // on the card and on the gradient a row that is lit lets what is under it show through; softer than the lit row of a frame
            var veils = new[] { 0, 2, 3 }.Select(look => { Theme.Apply(look); return $"{Theme.Veil.Color} {Theme.VeilPress.Color}"; }).ToList();
            Theme.Apply(0); var veilOnCard = Ui.Mix(Theme.Bg.Color, Colors.White, Theme.Veil.Color.A / 255.0);
            Check($"rows on the card light up see-through: {string.Join("; ", veils)}, on the dark card {veilOnCard}", veils.SequenceEqual(new[] { "#0DFFFFFF #14FFFFFF", "#0A000000 #0A000000", "#0DFFFFFF #0DFFFFFF" })
                  && veilOnCard.R > Theme.Bg.Color.R + 8 && veilOnCard.R < Theme.CellHover.Color.R);

            var valueColors = new[] { 0, 2, 3 }.Select(look => { Theme.Apply(look); return $"{Theme.Value.Color} {Theme.Text2.Color} {Theme.Text.Color}"; }).ToList();
            Theme.Apply(0); var valueSeen = Theme.Value.Color; double valueReads = Theme.Contrast(valueSeen, Theme.Cell.Color);
            Check($"values are a little stronger in the dark theme only: {valueSeen}, {valueReads:0.0} ({string.Join("; ", valueColors)})", valueSeen == Color.FromRgb(0xAC, 0xAC, 0xAC) && valueReads >= 7.6
                  && valueColors.SequenceEqual(new[] { "#FFACACAC #99EBEBF5 #FFFFFFFF", "#C73C3C43 #C73C3C43 #FF000000", "#E6FFFFFF #E6FFFFFF #FFFFFFFF" }));

            // the pale parts of the light theme
            Theme.Apply(2);
            Check($"light theme: switches that are off and slider lines stand out ({Theme.Contrast(Theme.ToggleOff.Color, Theme.Cell.Color):0.00} {Theme.Contrast(Theme.Rail.Color, Theme.Bg.Color):0.00})",
                  Theme.Contrast(Theme.ToggleOff.Color, Theme.Cell.Color) >= 3 && Theme.Contrast(Theme.Rail.Color, Theme.Bg.Color) > 1.8
                  && Theme.Contrast(Theme.MutedFill(Colors.Red), Theme.Cell.Color) >= 3 && Theme.Contrast(Theme.Warning.Color, Theme.Chip.Color) >= 4.4);
            Theme.Apply(0);

            // the high contrast of Windows: the four schemes of Windows 11, dark and light
            var realScheme = Theme.Scheme;
            static Color Rgb(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
            Theme.WindowsContrast = () => true;
            foreach (var (scheme, sBg, sText, sHigh, sOnHigh, sGrey) in new[] { ("Aquatic", 0x202020u, 0xFFFFFFu, 0x8EE3F0u, 0x263B50u, 0xA6A6A6u), ("Desert", 0xFFFAEFu, 0x3D3D3Du, 0x903909u, 0xFFF5E3u, 0x676767u),
                                                                    ("Dusk", 0x2D3236u, 0xFFFFFFu, 0xA1BFDEu, 0x212D3Bu, 0xA6A6A6u), ("Night sky", 0x000000u, 0xFFFFFFu, 0xD6B4FDu, 0x2B2B2Bu, 0xA6A6A6u) })
            {
                Theme.Scheme = () => (Rgb(sBg), Rgb(sText), Rgb(sHigh), Rgb(sOnHigh), Rgb(sGrey));
                FollowWindows(); Run(5);
                double On(Color a, Color b) => Theme.Contrast(a, b);
                Color marked = Theme.Contrast(Rgb(sHigh), Rgb(sBg)) < 3 ? Rgb(sText) : Rgb(sHigh);
                Check($"high contrast, {scheme}: the switches follow the scheme, not the greys of the themes", Theme.ToggleOn.Color == marked && Theme.Accent.Color == marked && Theme.ToggleOff.Color == Theme.Track.Color && Theme.ToggleKnob == Rgb(sText));
                Check("high contrast, " + scheme, Theme.HighContrast && Theme.Value.Color == Theme.Text2.Color && Theme.CellPress.Color == Theme.CellHover.Color && Theme.CellHover.Color == Ui.Mix(Rgb(sBg), Rgb(sText), 0.18) && Theme.Pressed(Theme.Chip) == Theme.Chip && Theme.Body.Color == Rgb(sBg) && Theme.Text.Color == Rgb(sText)
                      && new[] { Theme.Bg, Theme.Cell, Theme.CellHover, Theme.Chip, Theme.ChipHover }.All(b => On(Theme.Text.Color, b.Color) >= 4.5)
                      && On(Theme.Rail.Color, Theme.Cell.Color) >= 3 && On(Theme.ToggleOff.Color, Theme.Cell.Color) >= 3 && On(Theme.Visible(Colors.Yellow), Theme.Cell.Color) >= 3
                      && new[] { Theme.BtnBg, Theme.BtnHover, Theme.BtnPress }.All(b => On(Theme.BtnFg.Color, b.Color) >= 4.5) && new[] { Theme.SideBg, Theme.SideHover, Theme.SidePress }.All(b => On(Theme.Text.Color, b.Color) >= 4.5)
                      && On(Theme.OnKnob, Theme.Knob.Color) >= 4.5 && On(Theme.ToggleKnobOn, Theme.ToggleOn.Color) >= 3 && On(Theme.Focus.Color, Theme.Bg.Color) >= 3);
            }
            Theme.WindowsContrast = () => false; Theme.Scheme = realScheme;
            FollowWindows(); Run(5);
            Check("without it the chosen theme is back", !Theme.HighContrast && Theme.Current == Theme.Resolve(_settings.Theme));
            Theme.Apply(0);

            // the text size of Windows
            foreach (double text in new[] { 1.5, 2.25 })
            {
                _testH = 1000; _testText = text; Placement(); SyncItems(); Run(300);
                var there = _root.PointToScreen(new Point(100, 200)); var again2 = _root.PointFromScreen(there);
                bool larger = Near(_zoom, Math.Min(text, 1000 / 550.0), 0.001) && Near(Width, WinW * _zoom, 1) && Near((_root.PointToScreen(new Point(200, 200)) - there).X / 100, _zoom * VisualTreeHelper.GetDpi(this).DpiScaleX, 0.02);
                bool inside = _colCY.Value - _colH.Value / 2 >= 9.9 && _colCY.Value + _colH.Value / 2 <= WinH - 9.9;
                Click(Foot(0)); Run(300);
                Check($"text size {text}: the panel grows, fits and is clicked where it is seen ({_zoom:0.00})", larger && inside && Near(again2.X, 100, 1) && Near(again2.Y, 200, 1) && _big == Big.Settings
                      && _cardTop.Value >= 9.9 && _cardBottom.Value <= WinH - 9.9);
                OpenPanel(Big.None); Run();
            }
            _testH = 800; _testText = null; Placement(); SyncItems(); Run(300);
            Check("and it shrinks back", _zoom == 1 && Near(Width, WinW, 0.01) && Near(WinH, Height, 0.01));

            // a low screen, many apps
            _testH = 728;
            Placement();
            _audio.TestOutputs = SampleOutputs();
            _audio.LoadSample(Enumerable.Range(0, 14).Select(i => ("App " + i, @"C:\x\app" + i + ".exe", 0.5, false)).ToArray());
            SyncItems(); Run(300);
            Check("the column stays on a low screen", _colH.Value <= 728 - 20 + 0.1 && LiveCount == (int)Math.Floor((728 - 20 - ColumnHeight(1)) / FooterStep) + 1);
            string Rings() => string.Join(",", _items.Where(i => !i.Removing && IsApp(i.App)).OrderBy(i => i.Offset.Target).Select(i => i.App.Name.Replace("App ", "")));
            int fit = LiveCount - 3;
            Check("the mixer button counts the apps left out", _over.Count == 14 - fit && _count.IsVisible && ((TextBlock)_count.Child).Text == "+" + (14 - fit) && Access.Of(_mixBtn).Name().EndsWith(": " + (14 - fit)) && Rings() == string.Join(",", Enumerable.Range(0, fit)));
            var sounding = _audio.AllApps.First(a => a.Name == "App 12");
            var kept = _audio.AllApps.First(a => a.Name == "App 13");
            _settings.Pinned.Add(kept.PinKey); sounding.LastSound = DateTime.Now; SyncItems(); Run(300);
            Check("an app that sounds and one always shown take the room of silent ones, in the usual order: " + Rings(), Rings() == string.Join(",", Enumerable.Range(0, fit - 2).Append(12).Append(13)) && _over.Count == 14 - fit);
            foreach (var a in _audio.AllApps.Where(a => IsApp(a) && a != kept).Take(fit)) a.LastSound = DateTime.Now;
            SyncItems(); Run(300);
            Check("one that sounds goes before one always shown: " + Rings(), !Rings().Contains("13") && Rings().EndsWith("12") && _over.Contains(kept));
            var spot = _items.First(i => !i.Removing && IsApp(i.App));
            foreach (var a in _audio.AllApps) a.LastSound = DateTime.MinValue;
            sounding.LastSound = DateTime.MinValue; _settings.Pinned.Clear(); SyncItems(); Run(300);
            var heard = _over.Last();
            heard.LastSound = DateTime.Now; SyncItems(); Run(300); heard.LastSound = DateTime.Now - TimeSpan.FromMinutes(1); SyncItems(); Run(300);
            Check("the one heard last stays when it falls silent", _items.Any(i => !i.Removing && i.App == heard));
            Check("the +7 is within the square of its ring", _count.IsVisible && Near(_count.Margin.Left + _count.Width, Ring) && Near(_count.Margin.Top + _count.Height, Ring));
            Check("the player is under the microphone, above the apps", Near(_playerOff.Value, ItemOffset(3), 0.1) && Near(Center(_playerCard.Button).Y, Foot(3).Y, 0.6) && Near(spot.Offset.Value, ItemOffset(4), 0.1));
            Click(Foot(2));
            var first = _over[0];
            Check("the mixer opens at the apps left out, they stand together at the end", _mixer.Apps.TakeLast(_over.Count).SequenceEqual(_over) && Center(_mixer.SliderOf(first)).Y > _cardTop.Value && Center(_mixer.SliderOf(first)).Y < _cardBottom.Value);
            double vol = first.Volume;
            Wheel(Center(_mixer.SliderOf(first)), -120);
            Check("the mixer fits the screen and scrolls", _cardBottom.Value - _cardTop.Value <= 708.1 && first.Volume == vol && _cardTop.Value >= 9.9);
            Click(Foot(0));
            _testH = 400 + 20; Placement(); Click(Foot(0)); OpenSection(_aboutPage, false); Run(300); UpdateLayout(); var lowPage = ScrollOf(_aboutPage);
            Check("settings fit a low screen, the gear in their corner", _big == Big.Settings && _cardTop.Value >= 9.9 && _cardBottom.Value <= 410.1 && Near(_cardBottom.Value, ColBottom(), 0.2));
            Check("and start at the top", lowPage.VerticalOffset == 0 && lowPage.ScrollableHeight > 60 && _sideView.VerticalOffset == 0 && _sideView.ScrollableHeight > 60);
            Scroll(Center(_pages), -12);
            Check("a small wheel event scrolls them a little", Near(lowPage.VerticalOffset, 4.8, 0.3));
            Scroll(Center(_pages), -2400);
            Check("the wheel scrolls them to the end", Near(lowPage.VerticalOffset, lowPage.ScrollableHeight, 0.5));
            Scroll(Center(_side), -2400); UpdateLayout();
            Check("the column scrolls by itself, down to its last row", Near(_sideView.VerticalOffset, _sideView.ScrollableHeight, 0.5) && _sections[^1].Row.TranslatePoint(new Point(0, SideRowH), _sideView).Y <= _sideView.ActualHeight + 0.5);
            OpenPanel(Big.None); Run(300);

            // the VPN button
            Point Vpn() => new Point(cx, ColBottom() - ButtonUp(3));
            var orders = new List<string>(); _vpn.Open = orders.Add;
            VpnClient incy = new VpnClient { Id = "incy", Name = "INCY", Folder = @"C:\VPN\INCY", Adapters = new[] { "incy" } }, happ = new VpnClient { Id = "happ", Name = "Happ", Folder = @"C:\VPN\Happ", Adapters = new[] { "happ" } };
            var both = new List<VpnClient> { incy, happ };
            void Tell(VpnClient on, List<VpnClient> found = null, double later = 0) { _vpn.Tell(found ?? both, on, DateTime.Now.AddSeconds(later)); Run(300); UpdateLayout(); }
            foreach (double height in new[] { LeastH, 700, 1000 })
            {
                SetHovered(null); Tell(null, new List<VpnClient>());
                _testH = height; Placement(); SyncItems(); Run(300);
                double foot = ColBottom(); int shown = LiveCount;
                Check($"height {height}: without INCY and Happ there is no VPN button", !_vpnBtn.IsVisible && !_vpnShown && !Stops().Contains(_vpnBtn) && FooterAt(Vpn().Y) < 0);
                Tell(null); SyncItems(); Run(300);
                Check($"height {height}: with one of them it stands above the mixer, the end of the column stays", _vpnBtn.IsVisible && Near(Center(_vpnBtn).Y, Vpn().Y, 0.6) && Near(ColBottom(), foot, 0.2) && Near(Center(_mixBtn).Y - Center(_vpnBtn).Y, FooterStep, 0.6));
                Check($"height {height}: the column stays on the screen, no ring is under the button ({shown} → {LiveCount})", _colCY.Value - _colH.Value / 2 >= 9.9 && ColBottom() <= WinH - 9.9 && _items.Where(i => !i.Removing).All(i => Vpn().Y - RingAt(i).Y >= FooterStep - 0.5));
                PollAt(Vpn()); Run(300); UpdateLayout();
                Check($"height {height}: its card is on the screen, its ends level with the column or far from them", _mode == CardMode.Vpn && _cardTop.Value >= 9.9 && _cardBottom.Value <= WinH - 9.9 && Near(_cardBottom.Value - _cardTop.Value, VpnH, 0.2)
                      && new[] { _cardTop.Value - (_colCY.Value - _colH.Value / 2), ColBottom() - _cardBottom.Value }.All(g => g < 0.2 || g > LiquidShape.Merge - 0.2));
            }
            _testH = 420; Placement(); SyncItems(); Run(300);
            Check("a screen with no room for it goes without", !_vpnBtn.IsVisible);
            _testH = 1000; Placement(); SyncItems(); Run(300); PollAt(Foot(2)); PollAt(Vpn()); Run(300); UpdateLayout();
            double Caps(TextBlock t) => t.TranslatePoint(new Point(), _root).Y + t.BaselineOffset - Ui.CapHeight(t);
            double Baseline(TextBlock t) => t.TranslatePoint(new Point(), _root).Y + t.BaselineOffset;
            var names = _vpnRows.Select(r => Parts<TextBlock>(r.row).First()).ToList();
            double[] gaps = { Caps(_vpnTitle) - _cardTop.Value, Caps(names[0]) - Baseline(_vpnState), _cardBottom.Value - Baseline(names[^1]), _vpnTitle.TranslatePoint(new Point(), _root).X - (Edge - _colW.Value - _cardW.Value), names[0].TranslatePoint(new Point(), _root).X - (Edge - _colW.Value - _cardW.Value) };
            Check("the card of the VPN: 24 over the name, between the state and the list, under the list and at the left: " + string.Join(", ", gaps.Select(g => g.ToString("0.0"))), gaps.All(g => Near(g, 24, 0.6)));
            Check("it tells the state and has a hand over the switch and the names", _vpnState.Text == "Отключено" && !_vpnSwitch.IsOn && Hand(Center(_vpnSwitch)) && Hand(Center(_vpnRows[1].row)));
            Click(Vpn());
            Check("a click connects through the program and says so", string.Join(",", orders) == "incy://connect" && _vpnState.Text == "Подключается…" && _vpnSwitch.IsOn && Say(_vpnBtn) == "VPN: Подключается…");
            Click(Vpn()); Click(Center(_vpnSwitch));
            Check("nothing more is asked for until it is done", orders.Count == 1);
            Tell(null, null, 5); bool stillWaits = _vpn.Wanted == true;
            Tell(incy);
            Check("then it is on: the blue ring, the name of the program", stillWaits && _vpn.Wanted == null && _vpnState.Text == "Подключено, INCY" && Near(_vpnRing.Opacity, 1) && Near(_vpnOffIcon.Opacity, 0));
            Click(Center(_vpnRows[1].row));
            Check("a click on a name chooses the program for the next time, the VPN stays", orders.Count == 1 && _settings.VpnClient == "happ" && _vpnRows[1].check.Opacity == 1 && _vpnRows[0].check.Opacity == 0 && _vpnState.Text == "Подключено, INCY");
            Click(Center(_vpnSwitch));
            Check("the switch disconnects the one that is on", orders.Last() == "incy://disconnect" && _vpnState.Text == "Отключается…" && !_vpnSwitch.IsOn);
            Tell(null); Click(Vpn());
            Check("and connects through the chosen one", orders.Count == 3 && orders.Last() == "happ://connect");
            Tell(null, null, 16);
            Check("a program that does not connect is not waited for for ever", _vpn.Wanted == null && _vpnState.Text == "Отключено" && !_vpnSwitch.IsOn);
            Tell(null, new List<VpnClient> { incy }); PollAt(Foot(2)); PollAt(Vpn()); Run(300); UpdateLayout();
            Check($"one program needs no list: {_cardBottom.Value - Baseline(_vpnState):0.0} under the state", _vpnRows.Count == 0 && Near(_cardBottom.Value - Baseline(_vpnState), 24, 0.6));
            Tell(incy); PollAt(Foot(2)); Run(300);
            Check("the card closes over the next button", _mode == CardMode.None && _cardW.Value < 1);
            Press(System.Windows.Input.Key.Tab); for (int i = 0; i < 60 && _focus != _vpnBtn; i++) Press(System.Windows.Input.Key.Tab);
            Press(System.Windows.Input.Key.Tab); bool within = _focus == _vpnHead && _mode == CardMode.Vpn;
            for (int i = 0; i < 9 && _focus != _mixBtn; i++) Press(System.Windows.Input.Key.Tab);
            Check("the keyboard goes from the button into its card, then to the mixer", within && _focus == _mixBtn);
            EndKeys(); SetHovered(null); Run(300);

            // the servers of INCY
            void ServersOfIncy()
            {
                void Pump() { Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); Run(100); }
                void Show(List<VpnServer> servers, string current, bool tunnel = false) { _vpn.TellServers(servers, current, tunnel); Run(300); UpdateLayout(); }
                var forty = SampleServers(40);
                orders.Clear(); _settings.VpnClient = "incy"; Tell(incy); Show(forty, "0");
                PollAt(Vpn()); Run(300); UpdateLayout();
                Check("the row of INCY tells its server and the list is folded", _serverNow.Text == "Турция" && !_serverFold.IsVisible && Near(_cardBottom.Value - _cardTop.Value, VpnClosedH, 0.2));
                double shut = VpnClosedH;
                double headAt = _cardTop.Value;
                Click(Center(_vpnRows[0].row)); UpdateLayout();
                Check($"it opens downwards: the card above it stays where it was, what does not fit is scrolled to ({_cardTop.Value:0.0} {headAt:0.0}, {ServersH / VpnServerH:0.0} of {_serverRows.Count})", Near(_cardTop.Value, headAt, 0.2) && _cardBottom.Value <= WinH - 9.9 && ServersH < 7 * VpnServerH && Near(_serverScroll.ScrollableHeight, 7 * VpnServerH - _serverScroll.ActualHeight, 0.6) && _serverScroll.OpacityMask != null);
                Click(Center(_vpnRows[0].row)); UpdateLayout(); Check("folded again it has not moved", Near(_cardTop.Value, headAt, 0.2) && Near(_cardBottom.Value - _cardTop.Value, VpnClosedH, 0.2));
                // with room for all of them under the card
                Show(forty.Where(v => v.Favorite).Take(2).ToList(), "0"); Click(Center(_vpnRows[0].row)); UpdateLayout();
                Check($"a short list is seen whole ({_cardTop.Value:0.0} {headAt:0.0}, {_serverRows.Count} rows, {ServersH:0} high, {_serverScroll.ScrollableHeight:0.0} hidden)", _serverRows.Count == 2 && Near(_cardTop.Value, headAt, 0.2) && _serverScroll.ScrollableHeight < 0.6 && _serverScroll.OpacityMask == null);
                Click(Center(_vpnRows[0].row)); Show(forty, "0"); Click(Center(_vpnRows[0].row)); UpdateLayout();
                Check("a click rolls out the favourites with their delay", _serversOpen && _serverRows.Count == 7 && _serverRows.All(r => r.server.Favorite) && _serverRows[0].ms.Text == "40 мс" && _serverRows[2].ms.Text == "—" && orders.Count == 0 && Near(VpnH, shut + 1 + VpnRowH + ServersH) && ServersH >= 1.5 * VpnServerH);
                var lineOf = Parts<TextBlock>(_serverRows[0].row).First(); var nextOf = Parts<TextBlock>(_serverRows[1].row).First();
                double cardLeft = Edge - _colW.Value - _cardW.Value, cardRight = Edge - _colW.Value;
                var msAt = _serverRows[0].ms.TranslatePoint(new Point(_serverRows[0].ms.ActualWidth, 0), _root).X; var last = Parts<TextBlock>(_vpnRows[1].row).First();
                double[] space = { lineOf.TranslatePoint(new Point(), _root).X - cardLeft, cardRight - msAt, _cardBottom.Value - Baseline(last), Caps(nextOf) - Baseline(lineOf) };
                Check("24 at the left and under the list, 14 at the right, 25 between the servers: " + string.Join(", ", space.Select(g => g.ToString("0.0"))), Near(space[0], 24, 0.6) && Near(space[1], G, 0.6) && Near(space[2], 24, 0.6) && Near(space[3], 25 + _serverMore, 0.8));
                Check("the server in use has a check, the others have none", Parts<VectorIcon>(_serverRows[0].row).Count() == 1 && _serverRows.Skip(1).All(r => !Parts<VectorIcon>(r.row).Any()));
                Check("and the server in use", _serverNow.Foreground == Theme.Value && _serverChev.Brush == Theme.Text);
                var serverTurn = SeenIn(_serverChev, _vpnRows[0].row);
                Check($"its chevron is 10 by 6 ({serverTurn.Width:0.0}x{serverTurn.Height:0.0})", Near(serverTurn.Width, 10, 0.15) && Near(serverTurn.Height, 6, 0.15));
                string serverFaults = PressFaults(_serverRows[1].row, (Border)_serverRows[1].row.Parent, Theme.CellHover) + PressFaults(_vpnRows[1].row, (Border)_vpnRows[1].row.Parent, Theme.CellHover);
                Check("the servers and the programs show a press " + serverFaults, serverFaults == "");
                Check("a hand is over the servers and the switch", Hand(Center(_serverRows[1].row)) && Hand(Center(_favorites)));
                foreach (double height in new[] { LeastH, 700, 1000 })
                {
                    _testH = height; Placement(); SyncItems(); Run(300);
                    foreach (bool only in new[] { true, false })
                    {
                        if (_settings.VpnFavorites != only) { Click(Center(_favorites)); Run(300); UpdateLayout(); }
                        bool fits = _cardTop.Value >= 9.9 && _cardBottom.Value <= WinH - 9.9 && Near(_cardBottom.Value - _cardTop.Value, VpnH, 0.2) && new[] { _cardTop.Value - (_colCY.Value - _colH.Value / 2), ColBottom() - _cardBottom.Value }.All(g => g < 0.2 || g > LiquidShape.Merge - 0.2);
                        Check($"height {height}, {(only ? "favourites" : "all")}: {_serverRows.Count} servers, {ServersH / VpnServerH} seen, the card fits", fits && _serverRows.Count == (only ? 7 : 40) && Near(_serverScroll.ActualHeight, ServersH, 0.6) && ServersH >= 1.5 * VpnServerH);
                    }
                    Scroll(Center(_serverScroll), -24000); Run(100); UpdateLayout();
                    Check($"height {height}: the wheel goes to the last server", Near(_serverScroll.VerticalOffset, _serverScroll.ScrollableHeight, 0.5) && _serverScroll.ScrollableHeight > 100 && _serverScroll.OpacityMask != null);
                    Click(Center(_favorites)); Run(300); UpdateLayout();
                    Check($"height {height}: the switch comes back to the favourites", _settings.VpnFavorites && _serverRows.Count == 7 && _serverScroll.VerticalOffset == 0);
                }
                string closing = null; Action<bool> done = null;
                _vpn.Choose = (c, id, then) => { closing = c.Id + " " + id; done = then; };
                Click(Center(_serverRows[1].row));
                Check("another server: first INCY disconnects, nothing is closed yet", string.Join(",", orders) == "incy://disconnect" && closing == null && _vpnState.Text == "Подключается…" && _vpnSwitch.IsOn && _serverNow.Text == "Нидерланды");
                Click(Center(_serverRows[3].row)); Click(Center(_vpnSwitch)); Tell(incy);
                Check("meanwhile nothing else is asked for", orders.Count == 1 && closing == null && _serverNow.Text == "Нидерланды");
                Tell(null);
                Check("then it is closed and gets the server, not connected before that", closing == "incy 1" && orders.Count == 1 && _vpn.Wanted == true);
                Tell(null, null, 60);
                Check("closing it may take its time", _vpn.Wanted == true && orders.Count == 1);
                done(true); Run(300);
                Check("and it starts again by its link", orders.Last() == "incy://connect" && orders.Count == 2 && _vpn.Server.Id == "1");
                Tell(null, null, 30); bool patient = _vpn.Wanted == true; Tell(incy); Show(forty, "1");
                Check("on with the new server", patient && _vpn.Wanted == null && _vpnState.Text == "Подключено, INCY" && _serverNow.Text == "Нидерланды");
                closing = null; Click(Center(_serverRows[0].row)); Tell(null); done(false); Run(300);
                Check("if it cannot be closed, the VPN comes back with the server it had", closing == "incy 0" && orders.Last() == "incy://connect" && orders.Count == 4 && _vpn.Server.Id == "1");
                Tell(incy); closing = null; Click(Center(_serverRows[0].row)); Tell(incy, null, 16);
                Check("if it does not disconnect, all stays as it was", closing == null && _vpn.Wanted == null && _vpn.Server.Id == "1" && orders.Count == 5 && _vpnSwitch.IsOn);
                Tell(null); orders.Clear(); Click(Center(_serverRows[0].row));
                Check("switched off, the server only waits for the next time", orders.Count == 0 && closing == null && _vpn.Server.Id == "0" && _vpn.Wanted == null);
                Click(Center(_vpnSwitch)); bool closedFirst = closing == "incy 0" && orders.Count == 0; done(true); Run(300);
                Check("then it connects with it", closedFirst && string.Join(",", orders) == "incy://connect");
                Tell(incy); Show(forty, "0"); Tell(null); orders.Clear();
                var asked = new List<string>(); var answers = new List<TaskCompletionSource<int?>>();
                _vpn.Probe = s => { asked.Add(s.Id); var t = new TaskCompletionSource<int?>(); answers.Add(t); return t.Task; };
                Click(Center(_vpnSwitch));
                Check($"switching on tests the servers of the list and does not wait: {asked.Count}", asked.Count == 7 && asked.Distinct().Count() == 7 && string.Join(",", orders) == "incy://connect");
                foreach (var t in answers) t.SetResult(12); Pump();
                Check("the answers are in the list", _serverRows.All(r => r.ms.Text == "12 мс"));
                Tell(incy); Tell(null); orders.Clear(); asked.Clear(); answers.Clear(); Show(forty, "0", tunnel: true);
                Click(Center(_vpnSwitch)); bool waits = orders.Count == 0 && asked.Count == 7 && _vpnState.Text == "Подключается…";
                foreach (var t in answers) t.SetResult(13); Pump();
                Check("a tunnel comes after the answers", waits && string.Join(",", orders) == "incy://connect");
                Tell(incy); Show(forty.Where(s => !s.Favorite).ToList(), "2");
                Check("no favourites: it says where they are marked", _serverRows.Count == 0 && _serverNone.IsVisible && _serverNone.Text == "Отметьте серверы в INCY");
                Show(forty, "0"); Click(Center(_vpnRows[1].row)); bool otherOne = _settings.VpnClient == "happ" && _serversOpen; Click(Center(_vpnRows[0].row)); bool still = _serversOpen && _settings.VpnClient == "incy"; Click(Center(_vpnRows[0].row));
                Check("the row of INCY chooses it, then folds the list", otherOne && still && !_serversOpen && Near(VpnH, shut));
                Click(Center(_vpnRows[0].row)); Tell(incy, new List<VpnClient> { incy }); UpdateLayout();
                Check("INCY alone has the list too", _vpnRows.Count == 1 && _serversOpen && _serverRows[0].row.IsVisible && _cardBottom.Value - _cardTop.Value > 200);
                SetHovered(null); Run(300); PollAt(Vpn()); Run(300);
                Check("with the card the list folds", !_serversOpen);
                Tell(incy); Click(Center(_vpnRows[0].row)); PollAt(Foot(2)); Run(300);
                Press(System.Windows.Input.Key.Tab); for (int i = 0; i < 60 && _focus != _vpnBtn; i++) Press(System.Windows.Input.Key.Tab);
                for (int i = 0; i < 2; i++) Press(System.Windows.Input.Key.Tab);
                bool onIncy = _focus == _vpnRows[0].row; Press(System.Windows.Input.Key.Enter); Run(300); UpdateLayout();
                Press(System.Windows.Input.Key.Tab); bool onSwitch = _focus == _favoritesRow; Press(System.Windows.Input.Key.Tab);
                Check("the keyboard opens the list and goes through it", onIncy && _serversOpen && onSwitch && _focus == _serverRows[0].row);
                EndKeys(); SetHovered(null); Show(new List<VpnServer>(), null); Run(300);
            }
            ServersOfIncy();

            string Field(string n) => n switch { "subscriptionId" => "S", "address" => "Host.X", "port" => "443", "proxyProtocol" => "VLESS", "security" => "Reality", "publicKey" => "Key", "uuid" => "u-1", "network" => "xhttp", "path" => "/P", "xhttpMode" => "auto", "name" => " Имя 1 ", _ => null };
            Check("the mark of a favourite is made as INCY makes it", IncyServers.Mark(Field) == "S:host.x:443:VLESS:reality:key::u-1::xhttp:/P::::auto:::" && IncyServers.Mark(n => n == "fullConfigJson" ? "{}" : Field(n)) == "S:fullconfig:имя 1");
            Check("names go without flags", IncyServers.Plain("\U0001F1F9\U0001F1F7 Турция  | 1 \u26A1") == "Турция | 1" && IncyServers.Plain("\U0001F1F9\U0001F1F7") == "\U0001F1F9\U0001F1F7" && IncyServers.Plain("東京") == "東京");
            const string prefs = "{\n  \"a\": 1,\n  \"selectedServerId\": \"x-1\",\n  \"b\": \"é\"\n}";
            Check("only the chosen server changes in the settings of INCY", IncyServers.Rewrite(prefs, "y-2") == prefs.Replace("x-1", "y-2") && IncyServers.Rewrite(prefs.Replace("\"x-1\"", "null"), "y-2") == prefs.Replace("x-1", "y-2") && IncyServers.Rewrite("{}", "y") == null && IncyServers.Rewrite(prefs, "a\"b") == null && IncyServers.Rewrite(prefs, null) == null);

            Check("the command line of a link leads to the program", VpnService.Program("\"C:\\Program Files\\INCY\\incy.exe\" \"%1\"") == @"C:\Program Files\INCY\incy.exe" && VpnService.Program(@"C:\Happ.exe %1") == @"C:\Happ.exe" && VpnService.Program("") == null && VpnService.Program(null) == null);
            Check("only a proxy on this computer counts", VpnService.LocalPort("127.0.0.1:10808") == 10808 && VpnService.LocalPort("http=localhost:81;https=localhost:81") == 81 && VpnService.LocalPort("proxy.example.com:8080") == 0 && VpnService.LocalPort(null) == 0);
            Check("a process belongs to a program by its folder, else by its name", VpnService.Whose(@"c:\vpn\happ\core\xray.exe", "xray", both) == happ && VpnService.Whose(@"C:\VPN\Happier\x.exe", "happ", both) == null && VpnService.Whose(null, "incy-worker", both) == incy && VpnService.Whose(null, null, both) == null);
            var door = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); door.Start();
            int port = ((System.Net.IPEndPoint)door.LocalEndpoint).Port;
            Check("the process that listens on a port is found", VpnService.Listener(port) == Environment.ProcessId);
            door.Stop();

            // which program is on, from made-up ports and adapters
            string[] cable = { "Ethernet" };
            (VpnClient, bool) OnBy(int systemPort, string[] adaptersUp, int serverPort, params (int port, VpnClient whose)[] open) =>
                VpnService.State(both, systemPort, adaptersUp, serverPort, p => open.FirstOrDefault(o => o.port == p).whose);
            Check("INCY as a server: its open port tells that it is on, not as a tunnel", OnBy(0, cable, 10808, (10808, incy)) == (incy, false));
            Check("INCY as a server but disconnected: its port is closed, it is off", OnBy(0, cable, 10808) == (null, false) && OnBy(0, cable, 10808, (10813, incy)) == (null, false));
            Check("another process on the port of INCY does not count", OnBy(0, cable, 10808, (10808, null)) == (null, false) && OnBy(0, cable, 10808, (10808, happ)) == (null, false));
            Check("in the other modes an open port alone does not count", OnBy(0, cable, 0, (10808, incy)) == (null, false));
            Check("the system proxy tells the program as before", OnBy(10808, cable, 0, (10808, incy)) == (incy, false) && OnBy(2080, cable, 10808, (2080, happ), (10808, incy)) == (happ, false) && OnBy(3128, cable, 0) == (null, false));
            Check("a tunnel tells the program as before", OnBy(0, new[] { "Ethernet", "INCY Tunnel" }, 0) == (incy, true) && OnBy(0, new[] { "happ-tun" }, 0, (10808, incy)) == (happ, true));
            (bool, int) ModeOf(string json) { using var modeDoc = System.Text.Json.JsonDocument.Parse(json); return IncyServers.Mode(modeDoc.RootElement); }
            Check("the modes of INCY: only the server has a port, only TUN is a tunnel", ModeOf("{\"tunnelMode\":\"PROXY_ONLY\",\"socksPort\":10808}") == (false, 10808) && ModeOf("{\"tunnelMode\":\"SYSTEM_PROXY\",\"socksPort\":10808}") == (false, 0) && ModeOf("{\"tunnelMode\":\"TUN\",\"socksPort\":10808}") == (true, 0));
            Check("settings of INCY without a mode or a port are no server", ModeOf("{}") == (false, 0) && ModeOf("{\"tunnelMode\":\"PROXY_ONLY\"}") == (false, 0) && ModeOf("{\"tunnelMode\":\"PROXY_ONLY\",\"socksPort\":\"x\"}") == (false, 0) && ModeOf("{\"tunnelMode\":null}") == (false, 0));

            // without the player
            var tune = _audio.AllApps.First(IsApp); tune.LastSound = DateTime.Now;
            ShowPlayer(new Track { Source = "x", Title = "Song", Artist = "A", Playing = true }, tune); SyncItems(); Run(300);
            bool played = _merged == tune;
            string songFaults = PressFaults(_playerCard.SongArea.Button, _playerCard.SongArea.Lit, Theme.Veil, () => Theme.Veil);
            Check("the name of the song shows a press " + songFaults, songFaults == "");
            ShowPlayer(null, null); Run(300); SyncItems(); Run(300);
            bool alone2 = _merged == null && _playerCard.Button.IsVisible; double withIt = ColumnHeight(3), lowEnd = ColBottom();
            _settings.ShowPlayer = false; SyncItems(); Run(300);
            var column = _items.Where(i => !i.Removing).OrderBy(i => i.Offset.Value).ToList();
            Check("the player is hidden, the rings close up and the end of the column stays", played && alone2 && !_playerCard.Button.IsVisible && Near(withIt - ColumnHeight(3), FooterStep) && Near(ColBottom(), lowEnd, 0.2)
                  && column.Select((it, i) => Near(it.Offset.Value, ItemOffset(i), 0.2)).All(x => x) && !Stops().Contains(_playerCard.Button));
            Check($"the gap to the buttons under them stays {Group + Gap}", Near(Vpn().Y - RingAt(column[^1]).Y - Ring, Group, 0.6));
            ShowPlayer(new Track { Source = "x", Title = "Song", Artist = "A", Playing = true }, tune); SyncItems(); Run(300);
            bool open = true;
            foreach (var it in _items.Where(i => !i.Removing).ToList()) { PollAt(RingAt(it)); Run(300); open &= _hovered == it && !_playerCard.IsVisible; }
            Check("nothing of it is left: every ring opens its own card, without the track", open && _merged == null && !PlaysIn(tune));
            SetHovered(null); Run(300); _settings.ShowPlayer = true; SyncItems(); Run(300);
            Check("switched on it is back", _merged == tune);
            OpenPanel(Big.Settings); Run(300); double colBefore = ColumnNow; _settings.ShowPlayer = false; _settings.ShowVpn = false; SyncItems(); Run(300);
            bool kept2 = Near(ColumnNow, colBefore); OpenPanel(Big.None); Run(300);
            Check("the switches count once the settings are closed, with the VPN button too", kept2 && !_playerShown && _merged == null && !_vpnBtn.IsVisible && !_playerCard.Button.IsVisible);
            _settings.ShowPlayer = _settings.ShowVpn = true; Tell(null, new List<VpnClient>()); ShowPlayer(null, null); SyncItems(); Run(300);

            Collapse(); Run(300);
            MicrophoneChecks(Check);
            HidBatteryChecks(Check);
            HandleChecks(Check);
            await MicrophoneChoiceChecks(Check, Run, Click);
            await UpdateServiceChecks(Check);
            await UpdateWindowChecks(Check, Run, Click);
            await AiServiceChecks(Check);
            await AiWindowChecks(Check, Run, Click);
            await AiResetChecks(Check); await AiNewsChecks(Check, Run);
            StayChecks(Check, Run);
            await SectionChecks(Check, Run, Click);
            await DiscordShownChecks(Check, Run, Click);
            AnimationChecks(Check, Run, Click);
            GlassChecks(Check, n => Run(n));

            Collapse();
            for (int i = 0; i < 600 && Frame(1 / 60.0); i++) { }
            Check("the folded panel comes to rest", !Frame(1 / 60.0) && Near(_colW.Value, HandleW, 0.1));
        }

        /// <summary>A picture that takes longer than the player waits.</summary>
        sealed class SlowPicture : Windows.Storage.Streams.IRandomAccessStreamReference
        {
            public Windows.Foundation.IAsyncOperation<Windows.Storage.Streams.IRandomAccessStreamWithContentType> OpenReadAsync() =>
                Task.Delay(1500).ContinueWith(_ => (Windows.Storage.Streams.IRandomAccessStreamWithContentType)null).AsAsyncOperation();
        }
    }
}
