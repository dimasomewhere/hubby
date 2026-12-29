using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>--snapshot …\\shown-test: these checks alone; the report is report.txt in the folder.</summary>
        async Task ShownTest(string dir)
        {
            var log = new List<string>(); var at = new Point(-100, -100);
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            _awake = true; Spring.Reduced = false; Ptr.Test = el => _root.TranslatePoint(at, el);
            void Run(int frames) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); }
            void Click(Point p)
            {
                at = p; _root.UpdateLayout();
                foreach (var what in new[] { Mouse.MouseDownEvent, Mouse.MouseUpEvent })
                    (Ptr.Held ?? _root.InputHitTest(p) as UIElement)?.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what });
                Run(5);
            }
            SetLanguage("ru"); SetTheme(0); Collapse(); Run(300);
            try { await DiscordShownChecks(Check, Run, Click); AnimationChecks(Check, Run, Click); } catch (Exception ex) { Check("exception: " + ex, false); }
            File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
        }

        /// <summary>"Анимации": the gradient and the bars stand still, on the fly and without a jump, and no picture is drawn in vain.</summary>
        void AnimationChecks(Action<string, bool> check, Action<int> run, Action<Point> click)
        {
            static IEnumerable<T> Of<T>(DependencyObject d) where T : DependencyObject => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(i => VisualTreeHelper.GetChild(d, i)).SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(Of<T>(c)));
            Point Mid(FrameworkElement el) { UpdateLayout(); return el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), _root); }
            static BitmapSource Cover(byte r, byte g, byte b)
            {
                var dots = new byte[64 * 64 * 4];
                for (int i = 0; i < dots.Length; i += 4) (dots[i], dots[i + 1], dots[i + 2], dots[i + 3]) = (b, g, r, 255);
                var all = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, dots, 64 * 4); all.Freeze(); return all;
            }
            var art = _playerCard.Backdrop; var clock = art.Clock; double now = 1000; string tongue = Loc.Lang; bool moves = _settings.PlayerAnimations, colors = _settings.CoverColors; double? height = _testH;
            try
            {
                var kept = AppSettings.Parse(new AppSettings { PlayerAnimations = false }.ToJson(), out _);
                check("animations: kept in the file, on in a file from before", !kept.PlayerAnimations && AppSettings.Parse("{\"Theme\":2}", out _).PlayerAnimations);
                art.Clock = () => now; art.WaitAnew(); SetLanguage("ru"); _testH = 820; Placement(); _settings.PlayerAnimations = _settings.CoverColors = true; foreach (var r in _resync) r();

                Expand(); SetHovered(null); OpenPanel(Big.Settings); run(300); OpenSection(_playerPage, false); run(3); UpdateLayout();
                var rows = Of<AGrid>(_playerPage).Where(g => g.Children.OfType<Toggle>().Any()).ToList(); AGrid RowOf(string word) => rows.Single(g => g.Children.OfType<TextBlock>().Any(t => t.Text == word));
                AGrid own = RowOf("Анимации"), below = RowOf("Адаптивные цвета"); var frame = (StackPanel)own.Parent; Toggle sw = own.Children.OfType<Toggle>().Single();
                check("animations: on from the start, first in the frame of the adaptive colors, a line between them, nothing scrolls", sw.IsOn && ReferenceEquals(below.Parent, frame) && frame.Children.Count == 3 && frame.Children[0] == own && frame.Children[1] is Border { Height: 1 } && frame.Children[2] == below
                    && ScrollOf(_playerPage).ScrollableHeight < 0.5 && Access.Of(own).On() );
                click(Mid(sw)); bool off = !_settings.PlayerAnimations && !sw.IsOn; OpenPanel(Big.None); run(300);

                var song = _audio.AllApps.First(a => a.Name == "Spotify"); var first = new Track { Source = "s", Title = "One", Artist = "A", Playing = true, Cover = Cover(200, 30, 40) };
                void OpenCard() { SyncItems(); SetHovered(ItemOf(song)); run(300); UpdateLayout(); }
                Color[] Look() => new[] { 0.1, 0.3, 0.5, 0.7, 0.9 }.SelectMany(x => new[] { 0.2, 0.5, 0.8 }.Select(y => { var (c, a) = art.At(x, y); return Ui.Mix(Theme.Bg.Color, c, a); })).ToArray();
                static int Gap(Color[] a, Color[] b) => a.Zip(b, (p, q) => Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B)))).Max();
                double Waves() => _playerCard._bars.Wave + _items.Sum(i => i.Bars.Wave);
                _settings.PlayerAnimations = true; ShowPlayer(first, song); OpenCard(); run(200);
                double was = art.Time, waves = Waves(); int drawn = art.Drawn; run(60);
                check("animations: on, the gradient moves and the bars dance", off && art.Shown == 1 && art.Time > was + 0.9 && art.Drawn > drawn + 20 && Waves() > waves + 0.9);

                // off, and for long
                var before = Look(); _settings.PlayerAnimations = false; run(1); var held = art.Recipe; int jump = Gap(before, Look());
                (was, waves, drawn) = (art.Time, Waves(), art.Drawn);
                for (int i = 0; i < 6; i++) { now += 31; run(60); }
                check($"animations: off, it stands where it was, also after three minutes, and nothing is drawn ({art.Drawn - drawn}, {jump})", jump <= 6 && art.Time == was && Waves() == waves && art.Drawn == drawn && art.Recipe == held && !art.Flows && art.Shown == 1);
                before = Look(); SetHovered(null); run(300); now += 200; OpenCard();
                check("animations: the card opens on the same picture", art.Time == was && art.Recipe == held && Gap(before, Look()) == 0 && art.Shown == 1);

                // another song
                drawn = art.Drawn; ShowPlayer(new Track { Source = "s", Title = "Two", Artist = "B", Playing = true, Cover = Cover(30, 90, 220) }, song); run(1); int at = art.Drawn - drawn; var changed = Look(); bool flows = art.Flows; run(200);
                check($"animations: a new cover changes the colors at once ({Gap(before, changed)}), in one picture ({at}, {art.Drawn - drawn})", !flows && Gap(before, changed) > 20 && Gap(changed, Look()) == 0 && art.Recipe.Move == held.Move && at == 1 && art.Drawn - drawn == 1 && art.Time == was);
                before = Look(); _settings.PlayerAnimations = true; run(1); jump = Gap(before, Look()); run(60);
                check($"animations: on again it goes on from there without a jump ({jump})", jump <= 6 && art.Time > was + 0.9 && !art.Flows);

                // switched off while the colours still flow
                ShowPlayer(first, song); run(10); bool began = art.Flows; _settings.PlayerAnimations = false; was = art.Time; int most = 0; before = Look();
                for (int i = 0; i < 120; i++) { run(1); var next = Look(); most = Math.Max(most, Gap(before, next)); before = next; }
                drawn = art.Drawn; run(60);
                check($"animations: switched off while the colors change, they come to their end and stand ({most})", began && !art.Flows && most <= 12 && art.Drawn == drawn && art.Time <= was + 0.001);

                // what does not depend on it
                SetHovered(null); Collapse(); run(400); var still = WantedAct(); _settings.PlayerAnimations = true; run(2);
                check("animations: the wave at the edge has a switch of its own", still == WantedAct() && still == HandleAct.Wave);
            }
            finally
            {
                art.Clock = clock; art.WaitAnew(); (_settings.PlayerAnimations, _settings.CoverColors) = (moves, colors); foreach (var r in _resync) r();
                ShowPlayer(null, null); SetHovered(null); OpenPanel(Big.None); _testH = height; SetLanguage(tongue); Placement(); SyncItems(); run(300);
            }
        }

        /// <summary>"Отображать Discord": one setting with two switches, and the button in the card is a third way to it.</summary>
        async Task DiscordShownChecks(Action<string, bool> check, Action<int> run, Action<Point> click)
        {
            static IEnumerable<T> Of<T>(DependencyObject d) where T : DependencyObject => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(i => VisualTreeHelper.GetChild(d, i)).SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(Of<T>(c)));
            Point Mid(FrameworkElement el) { UpdateLayout(); return el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), _root); }
            Toggle SwitchOf(FrameworkElement page, string word) => Of<AGrid>(page).Where(g => g.Children.OfType<TextBlock>().Any(b => b.Text == word)).SelectMany(g => g.Children.OfType<Toggle>()).Single();
            string tongue = Loc.Lang; double? height = _testH; bool shown = _settings.ShowDiscord, inactive = _settings.HideInactive;
            try
            {
                // the file
                var old = AppSettings.Parse("{\"Theme\":2,\"SoloHeard\":[\"a.exe\"],\"Hidden\":[{\"Key\":\"x.exe\",\"Name\":\"X\"},{\"Key\":\"discordptb.exe\",\"Name\":\"Discord PTB\"},{\"Key\":\"y.exe\",\"Name\":\"Y\"}]}", out string hurt);
                check("discord shown: a file that had it among the hidden apps: switched off, the rest stays", hurt == null && !old.ShowDiscord && old.Hidden.Select(h => h.Key).SequenceEqual(new[] { "x.exe", "y.exe" }) && old.Theme == 2 && old.SoloHeard.SequenceEqual(new[] { "a.exe" })
                    && AudioApp.DiscordKeys.All(old.IsHidden) && old.IsHidden("x.exe") && !old.IsHidden("z.exe"));
                var again = AppSettings.Parse(old.ToJson(), out _); var plain = AppSettings.Parse("{\"Theme\":2}", out _);
                check("discord shown: kept in the file; on in a file from before", !again.ShowDiscord && again.Hidden.Count == 2 && plain.ShowDiscord && !AudioApp.DiscordKeys.Any(plain.IsHidden));

                // the two switches
                SetLanguage("ru"); _testH = 820; Placement(); _settings.ShowDiscord = true; _settings.HideInactive = false;
                _audio.LoadSample(SampleApps.Append(("Discord", @"C:\x\Discord.exe", 0.6, false)).ToArray());
                Expand(); SetHovered(null); SyncItems(); run(200);
                RingItem Ring() => _items.FirstOrDefault(i => !i.Removing && i.App.IsDiscord);
                var talk = Ring().App; double volume = talk.Volume; bool heard = _settings.SoloHeard.Contains(talk.PinKey), voices = _settings.DiscordVoices; int rings = _items.Count(i => !i.Removing), hidden = _settings.Hidden.Count;
                OpenPanel(Big.Settings); run(300); OpenSection(_discordPage, false); run(3); UpdateLayout();
                Toggle own = SwitchOf(_discordPage, "Отображать Discord"), people = SwitchOf(_discordPage, DiscordRow.Ru);
                OpenSection(_buttonsPage, false); run(3); UpdateLayout(); Toggle button = SwitchOf(_buttonsPage, "Discord");
                var words = Of<TextBlock>(_buttonsPage).Select(t => t.Text).ToList();
                bool both = own.IsOn && button.IsOn && words[words.IndexOf("Плеер") + 1] == "Discord";
                click(Mid(button)); bool off = !own.IsOn && !button.IsOn && !_settings.ShowDiscord;
                OpenSection(_discordPage, false); run(3); bool first = Mid(own).Y < Mid(people).Y;
                check("discord shown: one setting with two switches, right after the player and first in its section", both && off && first);
                OpenPanel(Big.None); run(300);
                check("discord shown: off, its ring is not in the column, the others are", Ring() == null && _items.Count(i => !i.Removing) == rings - 1);
                check("discord shown: the volume, solo and the voices stay as they were, it is not among the hidden apps", talk.Volume == volume && !talk.Mute && _settings.SoloHeard.Contains(talk.PinKey) == heard && _settings.DiscordVoices == voices && _settings.Hidden.Count == hidden);
                check("discord shown: it stays in the mixer, as every hidden app does", MixerList().Contains(talk));
                OpenPanel(Big.Settings); run(300); OpenSection(_discordPage, false); run(3); click(Mid(own)); bool on = own.IsOn && button.IsOn && _settings.ShowDiscord; OpenPanel(Big.None); run(300);
                check("discord shown: on, the ring is back", on && Ring() != null && _items.Count(i => !i.Removing) == rings);

                // the button in its card, and back
                SetHovered(Ring()); _menuOpen = true; run(200); ToggleHidden(); run(60);
                bool gone = !_settings.ShowDiscord && !own.IsOn && !button.IsOn && _settings.Hidden.Count == hidden && Ring() != null;
                ToggleHidden(); run(60); bool back = _settings.ShowDiscord && own.IsOn && button.IsOn;
                ToggleHidden(); SetHovered(null); run(300);
                check($"discord shown: the button in its card is the same switch, and can be taken back there ({gone} {back})", gone && back && Ring() == null && !button.IsOn);
                SetDiscordShown(true); run(200);

                // the section has room for all its rows
                var clients = _vpn.Clients.ToList(); var tall = new List<string>();
                _vpn.Tell(new[] { "INCY", "Happ" }.Select(n => new VpnClient { Id = n.ToLowerInvariant(), Name = n, Adapters = Array.Empty<string>() }).ToList(), null, DateTime.Now); await BringAi(AiPair());
                OpenPanel(Big.Settings); run(300); OpenSection(_buttonsPage, false);
                foreach (string l in Loc.Languages.Select(l => l.code)) { SetLanguage(l); run(20); UpdateLayout(); if (ScrollOf(_buttonsPage).ScrollableHeight > 0.5 || PanelH != 712) tall.Add(l); }
                _testH = 560; Placement(); run(200); UpdateLayout(); ScrollOf(_buttonsPage).ScrollToBottom(); UpdateLayout();
                bool reach = ScrollOf(_buttonsPage).ScrollableHeight > 1 && Mid(_hiddenNav).Y + CellRowH / 2 <= _pages.TranslatePoint(new Point(0, _pages.ActualHeight), _root).Y + 0.6;
                check("discord shown: \"Панель\" with every row fits in 712 in every language, on a low screen it scrolls " + string.Join(" ", tall), tall.Count == 0 && reach && SwitchOf(_buttonsPage, "Discord").IsVisible);
                _vpn.Tell(clients, null, DateTime.Now); await BringAi(new List<AiService>());
            }
            finally
            {
                _settings.ShowDiscord = shown; _settings.HideInactive = inactive; foreach (var r in _resync) r();
                OpenSection(_playerPage, false); OpenPanel(Big.None); SetHovered(null); _testH = height; SetLanguage(tongue); Placement(); _audio.LoadSample(SampleApps); SyncItems(); run(300);
            }
        }
    }
}
