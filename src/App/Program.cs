using System;
using System.Linq;
using System.Threading;
using System.Windows;

namespace EdgeMixer
{
    static class Program
    {
        /// <summary>The modes of the command line and whether each one takes a path to write to.</summary>
        static readonly System.Collections.Generic.Dictionary<string, bool> Modes = new System.Collections.Generic.Dictionary<string, bool>
        {
            ["--batteries"] = true, ["--notify-test"] = false, ["--snapshot"] = true, ["--promo-video"] = true,
            ["--glass"] = true, ["--self-test"] = true, ["--player"] = true,
        };

        /// <summary>What the user sees. The file, the folder of the settings and the autostart entry keep the first name, EdgeMixer.</summary>
        internal const string AppName = "Hubby";

        /// <summary>What is wrong with the arguments, or null. Without arguments the app itself starts.</summary>
        internal static string ArgsError(string[] args)
        {
            if (args.Length == 0) return null;
            if (!Modes.TryGetValue(args[0], out bool path)) return $"unknown argument {args[0]}; known: {string.Join(", ", Modes.Keys)}";
            return args.Length == (path ? 2 : 1) ? null : args[0] + (path ? " needs one path" : " takes no path");
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (ArgsError(args) is string wrong)   // a mistyped mode must not start the mixer
            {
                Console.Error.WriteLine(AppName + ": " + wrong);
                Environment.ExitCode = 2;
                return;
            }
            if (args.Length == 2 && args[0] == "--batteries")   // diagnostics: what the battery panel would list
            {
                BatteryService.Scan();                       // starts listening for AirPods advertisements
                System.Threading.Thread.Sleep(8000);         // give them a few seconds to arrive
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var lines = BatteryService.Scan().Select(b => $"{b.Kind}\t{b.Percent}%\t{(b.Charging ? "charging" : "")}\t{b.Name}\t{b.Detail}");
                System.IO.File.WriteAllLines(args[1], lines.Append($"# scan {sw.ElapsedMilliseconds} ms: {BatteryService.LastTimings}"));
                return;
            }
            if (args.Length == 1 && args[0] == "--notify-test")   // a sample warning from a tray icon of its own
            {
                Loc.Set(AppSettings.Load().Language);
                using var icon = new System.Windows.Forms.NotifyIcon { Icon = TrayIcon(), Visible = true, Text = AppName };
                icon.ShowBalloonTip(5000, Loc.S("Наушники", "Headphones") + " — 15 %", OverlayWindow.LowText, System.Windows.Forms.ToolTipIcon.None);
                var until = DateTime.Now.AddSeconds(8);
                while (DateTime.Now < until) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(50); }
                icon.Visible = false;
                return;
            }
            if (args.Length == 2 && args[0] == "--snapshot")
            {
                var snapApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var w = new OverlayWindow(test: true) { Opacity = 0.01 };
                w.Loaded += (_, __) => w.RunSnapshots(args[1]);
                w.Show();
                snapApp.Run();
                return;
            }
            if (args.Length == 2 && args[0] == "--promo-video")   // plays and records the panel for the promo video
            {
                var promoApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var w = new OverlayWindow(test: true) { Opacity = 0.01 };
                w.Loaded += (_, __) => w.RunPromoVideo(args[1]);
                w.Show();
                promoApp.Run();
                return;
            }
            if (args.Length == 2 && args[0] == "--glass")
            {
                var glassApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var w = new OverlayWindow(test: true);
                w.Loaded += (_, __) => w.RunGlassShots(args[1]);
                w.Show();
                glassApp.Run();
                return;
            }
            if (args.Length == 2 && args[0] == "--self-test")   // clicks and drags on sample apps; the report goes to the file
            {
                var testApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var w = new OverlayWindow(test: true) { Opacity = 0.01 };
                w.Loaded += (_, __) => w.RunSelfTest(args[1]);
                w.Show();
                testApp.Run();
                return;
            }
            if (args.Length == 2 && args[0] == "--player")   // diagnostics: what plays, and which app's volume belongs to it
            {
                var probe = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                probe.Startup += async (_, __) =>
                {
                    try { System.IO.File.WriteAllLines(args[1], await DescribePlayer(probe.Dispatcher)); }
                    catch (Exception ex) { System.IO.File.WriteAllText(args[1], ex.ToString()); }
                    probe.Shutdown();
                };
                probe.Run();
                return;
            }

            using var mutex = new Mutex(true, "EdgeMixer.SingleInstance", out bool created);
            using var show = new EventWaitHandle(false, EventResetMode.AutoReset, "EdgeMixer.Show");
            if (!created) { show.Set(); return; }   // it runs already: that copy opens its panel

            // exceptions on the UI thread end up in the first handler too: the app still stops, but the reason is kept
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
                Log.Crash("unhandled", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("background task", e.Exception.GetBaseException());
            Log.Note($"started {typeof(Program).Assembly.GetName().Version}");

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var win = new OverlayWindow();

            var tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = TrayIcon(),
                Text = AppName,
                Visible = true,
            };
            win.Notify += (title, text) => tray.ShowBalloonTip(5000, title, text, System.Windows.Forms.ToolTipIcon.None);
            tray.MouseClick += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left) win.ShowPanel();
                // the tray window, in the panel's style, instead of a plain menu
                else if (e.Button == System.Windows.Forms.MouseButtons.Right) win.ShowTrayMenu(System.Windows.Forms.Cursor.Position, app.Shutdown);
            };
            win.Quit += app.Shutdown;   // its new version is installed now and starts by itself
            app.Exit += (_, __) =>
            {
                tray.Visible = false;
                tray.Dispose();
                Log.Note("exited");
            };

            win.Show();
            ThreadPool.RegisterWaitForSingleObject(show, (_, __) => win.Dispatcher.BeginInvoke(new Action(win.ShowPanel)), null, Timeout.Infinite, executeOnlyOnce: false);
            app.Run();
        }

        static async System.Threading.Tasks.Task<System.Collections.Generic.List<string>> DescribePlayer(System.Windows.Threading.Dispatcher ui)
        {
            using var audio = new AudioService();
            audio.Refresh();
            for (int i = 0; i < 10; i++) { audio.SampleSound(); await System.Threading.Tasks.Task.Delay(50); }
            audio.Refresh();   // the apps that have not played yet are found in the background
            var player = new PlayerService(ui) { Sounding = id => audio.IsSounding(audio.AppBySource(id)) };
            await player.Start();
            var lines = await player.Describe(id => audio.AppBySource(id)?.PinKey ?? "-");
            lines.Add("shown app: " + (audio.AppPlaying(player.Track)?.PinKey ?? "-"));
            lines.AddRange(await System.Threading.Tasks.Task.Run(() => SourceOpener.DescribeTabs(audio.AllApps.Select(a => a.Path).Where(p => p != null).ToList())));
            return lines;
        }

        /// <summary>The app icon in the size the tray uses at the current display scale.</summary>
        static System.Drawing.Icon TrayIcon()
        {
            using var file = typeof(Program).Assembly.GetManifestResourceStream("app.ico");
            return new System.Drawing.Icon(file, System.Windows.Forms.SystemInformation.SmallIconSize);
        }
    }
}
