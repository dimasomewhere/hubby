using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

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
            try { await DiscordShownChecks(Check, Run, Click); } catch (Exception ex) { Check("exception: " + ex, false); }
            File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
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
