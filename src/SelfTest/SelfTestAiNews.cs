using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>The checks of the notice that a limit has started anew: a clock and programs of their own.</summary>
    public sealed partial class OverlayWindow
    {
        static async Task AiResetChecks(Action<string, bool> check)
        {
            var now = AiNoon; int asked = 0; bool on = true, wanted = true; Func<AiAnswer> answer = null;
            AiLimitsService service = null; AiService one = null;
            // the program answers with these limits; each case begins anew
            async Task Begin(params AiLimit[] limits)
            {
                now = AiNoon; on = wanted = true; answer = () => AiSays("Plus", limits);
                one = new AiService { Id = "codex", Name = "Codex", Program = "Codex", Find = () => "codex", Ask = (_, _) => { asked++; return Task.FromResult(answer()); } };
                service = new AiLimitsService(new List<AiService> { one }) { Now = () => now, Wanted = _ => wanted, Telling = () => on };
                service.TellFromNow(); await service.Look(TimeSpan.Zero); asked = 0;
            }
            string News() => service.HasNews ? string.Join(" ", service.TakeNews().Select(n => n.Limit.Minutes + n.Limit.Model)) : "";
            async Task<string> At(double hours) { now = AiNoon.AddHours(hours); await service.Tick(); return News(); }

            await Begin(Limit(300, 60, 1), Limit(10080, 20, 50));
            string early = await At(0.5); int none = asked;
            answer = () => AiSays("Plus", Limit(300, 0, 6), Limit(10080, 21, 50)); string told = await At(1);
            check($"reset: at its time the program is asked and the limit told ({told})", early == "" && none == 0 && asked == 1 && told == "300");
            string again = await At(1.01) + await At(1.2) + await At(1.5); check("reset: and only once", again == "" && asked == 1);
            answer = () => AiSays("Plus", Limit(300, 12, 6), Limit(10080, 22, 50)); await At(5.99); answer = () => AiSays("Plus", Limit(300, 1, 11), Limit(10080, 22, 50));
            check("reset: used after the panel was closed: a minute before the next one it is asked, and that one is told", asked == 2 && await At(6.01) == "300");

            await Begin(Limit(300, 60, 1)); answer = () => throw new IOException("x");
            check("reset: no answer: the clock decides", await At(1) == "300" && asked == 1 && await At(1.02) + await At(1.1) == "");
            answer = () => AiSays("Plus", Limit(300, 2, 6)); check("reset: the answer that comes later tells nothing more", await At(1.6) == "" && one.Limits[0].Told == 2);

            await Begin(Limit(10080, 60, 1)); answer = () => AiSays("Plus", Limit(10080, 61, 25));
            check("reset: an answer that puts it off is believed", await At(1) + await At(1.1) + await At(2) == "");
            answer = () => AiSays("Plus", Limit(10080, 0, 193)); check("reset: and it is told at the new time", await At(25) == "10080");
            await Begin(Limit(300, 5, 1)); answer = () => AiSays("Plus", Limit(300, 30, 6)); check("reset: more spent already in the new window is a reset too", await At(1.01) == "300");
            await Begin(Limit(300, 60, 1)); string stale = await At(1) + await At(1.03); int twice = asked;
            check("reset: the program still says the old: asked again, after five minutes the clock decides", stale == "" && twice == 2 && await At(1.09) == "300" && await At(1.2) == "");

            await Begin(Limit(300, 0, 1), Limit(10080, 0, 1)); answer = () => AiSays("Plus", Limit(300, 0, 6), Limit(10080, 0, 169));
            check("reset: a limit that was not used is not told", await At(1) == "");
            await Begin(Limit(300, 60, 1), Limit(10080, 30, 1)); answer = () => AiSays("Plus", Limit(300, 0, 6), Limit(10080, 0, 169)); check("reset: two at once are one piece of news", await At(1) == "300 10080");
            await Begin(Limit(10080, 60, 50)); answer = () => AiSays("Plus", Limit(10080, 0, 170)); now = AiNoon.AddHours(2); await service.AskDue(TimeSpan.Zero);
            check("reset: before its time, seen in a new answer", News() == "10080" && await At(50) == "");
            await Begin(Limit(10080, 60, 50)); answer = () => AiSays("Plus", Limit(10080, 59, 50.01)); now = AiNoon.AddHours(2); await service.AskDue(TimeSpan.Zero); check("reset: a small difference is not one", News() == "");

            await Begin(Limit(300, 60, 1)); answer = () => throw new IOException("x"); check("reset: missed in sleep it is told once on waking", await At(30) == "300" && await At(30.1) + await At(31) == "");
            await Begin(Limit(300, 60, 1)); on = false; string off = await At(1.1); int silent = asked; on = true; service.TellFromNow();
            check("reset: switched off nothing is asked or told, nor later when it is on again", off == "" && silent == 0 && await At(1.3) == "");
            await Begin(Limit(300, 60, 1)); wanted = false; check("reset: nor for a service that is switched off", await At(1) == "" && asked == 0);
            await Begin(Limit(300, 60, 1)); answer = () => AiAnswer.Of(AiState.SignedOut); check("reset: nor when signed out", await At(1) + await At(2) == "" && asked == 1);
            await Begin(Limit(300, 60, 1)); now = AiNoon.AddHours(1); answer = () => AiSays("Plus", Limit(300, 0, 6)); await service.Tick(); wanted = false; check("reset: switched off before it was told", News() == "");

            // a restart: only what was told is kept
            await Begin(Limit(300, 60, 1)); answer = () => throw new IOException("x"); await At(1); News();
            var kept = AppSettings.Parse(JsonSerializer.Serialize(new AppSettings { AiResetsTold = service.Told, AiAlerts = false }), out _);
            check("reset: kept across a restart: the limit and its time, no numbers " + JsonSerializer.Serialize(kept.AiResetsTold), kept.AiResetsTold.Count == 1 && kept.AiResetsTold["codex|300"] == AiNoon.AddHours(1) && !kept.AiAlerts && AppSettings.Parse("{}", out _).AiAlerts);
            var once = service.Told; await Begin(Limit(300, 60, 1)); service.Told = kept.AiResetsTold; answer = () => throw new IOException("x"); check("reset: not told again after it", await At(1.01) == "" && once.Count == 1);
            await Begin(Limit(300, 60, -1)); check("reset: one missed while Hubby was closed is not told", await At(0.01) + await At(0.2) == "");
            await Begin(Limit(300, 0, 1)); one.Limits[0].Resets = null; await At(0.4); int soon = asked; await At(0.5); check("reset: no reset known: asked every half an hour", soon == 0 && asked == 1);
        }

        async Task AiNewsChecks(Action<string, bool> check, Action<int> run)
        {
            static bool Near(double a, double b, double e = 0.6) => Math.Abs(a - b) < e;
            double height = _testH ?? 800; bool wasLeft = _settings.LeftEdge; int wasTheme = _settings.Theme; var covered = _testCovered; var wasAll = _ai.All; var wasNow = _ai.Now; var at = AiNoon;
            _testH = 1000; _settings.LeftEdge = false; _testCovered = false; Placement(); SetLanguage("ru"); SetTheme(0); Collapse(); run(300);
            // the hour passes, the programs have no answer: the clock tells
            async Task Pass(List<AiService> all, bool deaf = true)
            {
                _told = null; FoldDrop(); run(200); _settings.AiResetsTold.Clear(); at = AiNoon; await BringAi(all); _ai.Now = () => at; _ai.TellFromNow(); run(60);
                if (deaf) foreach (var s in all) s.Ask = (_, _) => Task.FromException<AiAnswer>(new IOException("x"));
                at = AiNoon.AddHours(1); await _ai.Tick(); TellAi();
            }
            List<AiService> Codex(params AiLimit[] limits) => new List<AiService> { AiFake("Codex", AiSays("Plus", limits)) };
            List<AiService> Five() => Codex(Limit(300, 60, 1), Limit(10080, 20, 50));
            void Until(Func<bool> done) { for (int i = 0; i < 900 && !done(); i++) run(1); }
            double Middle(FrameworkElement el) => el.TranslatePoint(new Point(0, el.ActualHeight / 2), _root).Y;
            try
            {
                await Pass(Five()); run(120); UpdateLayout();
                check($"notice: folded, a drop tells it ({_dropName.Text}, {_dropWhat.Text})", _dropOut && _drop.IsVisible && _dropName.Text == "Codex" && _dropWhat.Text == "Лимит на 5 часов обновился");
                FoldDrop(); run(300); await _ai.Tick(); TellAi(); run(30); check("notice: once", !_dropOut);
                await Pass(Codex(Limit(300, 60, 20), Limit(10080, 20, 1))); check("notice: " + _dropWhat.Text, _dropOut && _dropWhat.Text == "Недельный лимит обновился");
                await Pass(new List<AiService> { AiFake("Claude", AiSays("Max", Limit(300, 60, 1), Limit(10080, 20, 1))), AiFake("Codex", AiSays("Plus", Limit(300, 60, 1))) }); check("notice: several are one " + _dropName.Text + ", " + _dropWhat.Text, _dropOut && _dropName.Text == "Claude, Codex" && _dropWhat.Text == "Лимиты обновились");
                FoldDrop(); run(300);
                _testCovered = true; await Pass(Five()); run(30); bool waits = !_dropOut; _testCovered = false; TellAi(); run(60); check("notice: not over a game or a film, it waits for the end", waits && _dropOut);
                FoldDrop(); run(300);

                // the open column: out of its own button
                foreach (bool left in new[] { false, true })
                {
                    _settings.LeftEdge = left; Placement(); Expand(); run(200); await Pass(Five()); run(90); UpdateLayout();
                    double button = Middle(_aiBtn);
                    check($"notice: from the button of the limits, {(left ? "left" : "right")} ({Middle(_drop):0.0} at {button:0.0})", _newsW.Value > 100 && Near(Middle(_drop), button) && Near((_shape.NewsTop + _shape.NewsBottom) / 2, button) && _aiBtn.Children.Contains(_newsArc) && _newsArc.Opacity > 0.9 && _batIcon.Opacity == 1);
                    Until(() => _told == null && _newsW.Value < 0.5 && _newsT.Value == 0); check("notice: then the button is itself again", _aiIcon.Opacity == 1 && _newsArc.Opacity == 0 && _newsIcon.Opacity == 0);
                }
                _settings.LeftEdge = false; Placement(); run(60);
                var pods = new DeviceNews(DeviceChange.Connected, new SoundDevice("p", "AirPods Pro", SoundKind.Headphones));
                await Pass(Five()); run(60); ShowNews(pods, 84); bool folds = true; for (int i = 0; i < 300 && _newsFrom != 1; i++) { run(1); folds &= _newsFrom == 1 || _dropName.Text == "Codex"; } run(90); UpdateLayout();
                check("notice: a device that comes meanwhile is told at its own button after it", folds && _newsFrom == 1 && _dropName.Text.StartsWith("AirPods") && Near(Middle(_drop), Middle(_batBtn)) && _batBtn.Children.Contains(_newsIcon) && _aiIcon.Opacity == 1);
                await _ai.Tick(); Until(() => _told == null); run(200); ShowNews(pods, 84); run(60);
                _settings.AiResetsTold.Clear(); at = AiNoon; await BringAi(Five()); _ai.Now = () => at; _ai.TellFromNow(); _ai.All[0].Ask = (_, _) => Task.FromException<AiAnswer>(new IOException("x")); at = AiNoon.AddHours(1); await _ai.Tick(); TellAi();
                bool behind = _told.About is DeviceNews; Until(() => _told == null); run(200); TellAi(); run(90); check("notice: and it waits for the end of the news of a device", behind && _told?.About is AiNews && _newsFrom == AiAt);
                Until(() => _told == null); run(200);
                SetExtra(Extra.Ai); run(200); await Pass(Five()); SetExtra(Extra.Ai); run(120); bool way = _newsCovers && _newsW.Value > 100; Until(() => _told == null); run(200); check("notice: its open card makes way and comes back", way && _mode == CardMode.Ai && _cardW.Value > 100);
                SetHovered(null); OpenPanel(Big.Settings); run(300); await Pass(Five()); run(90); check("notice: over an open window it is a tab", _tab.Value > 50 && _dropWhat.Text == "Лимит на 5 часов обновился"); Until(() => _told == null); run(200); OpenPanel(Big.None); run(200);

                // "Отображать всегда": the frames of the resting column sleep as soon as nothing moves
                Collapse(); run(300); _settings.AlwaysShown = true; KeepShown(() => false); run(300); await Pass(Five());
                int frames = 0; while (Frame(1 / 60.0) && frames < 900) frames++;
                check($"notice: the resting column tells it for three seconds and rests again ({frames / 60.0:0.0} s)", _rest && _told == null && _newsW.Value < 0.5 && frames is > 180 and < 420);
                _settings.AlwaysShown = false; Collapse(); run(300);

                // every language, both edges, every theme: whole words
                var bad = new List<string>(); var limits = new[] { new[] { Limit(300, 9, 1) }, new[] { Limit(10080, 9, 1) }, new[] { Limit(10080, 9, 1, "Sonnet") }, new[] { Limit(0, 9, 1) }, new[] { Limit(300, 9, 1), Limit(10080, 9, 1) } };
                foreach (var (tongue, left, theme) in Loc.Languages.SelectMany((l, i) => new[] { (l.code, false, new[] { 0, 2, 3 }[i % 3]), (l.code, true, new[] { 0, 2, 3 }[(i + 1) % 3]) }))
                {
                    _settings.LeftEdge = left; Placement(); SetLanguage(tongue); SetTheme(theme);
                    foreach (bool open in new[] { false, true })
                    {
                        if (open) Expand(); else Collapse(); run(200);
                        foreach (var some in limits)
                        {
                            string what = AiTidings(some.ToList()); _told = null; FoldDrop(); run(120);
                            ShowNews(new News(new AiNews(), IconKind.Gauge, "Claude, Codex", what, what, false, false, null)); run(90); UpdateLayout();
                            foreach (var t in new[] { _dropName, _dropWhat })
                                if (Ui.Wanted(new TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, Language = t.Language }).Width > t.ActualWidth + 0.5) bad.Add($"{tongue} {t.Text}");
                            if (!_drop.IsVisible || _dropW > 380 || tongue != "ru" && what.Any(c => c is >= 'а' and <= 'я')) bad.Add($"{tongue} {(left ? "left" : "right")} {(open ? "open" : "folded")} {what} {_dropW:0}");
                        }
                        _told = null; FoldDrop(); run(200);
                    }
                }
                check("notice: whole words in every language, at both edges, in every theme " + string.Join(", ", bad.Distinct().Take(6)), bad.Count == 0);
                _settings.LeftEdge = false; Placement(); SetLanguage("ru"); SetTheme(0);

                // one setting, two switches
                await BringAi(AiPair()); Expand(); OpenPanel(Big.Settings); run(200);
                (AGrid Row, Toggle Switch) Find(FrameworkElement page, string words)
                {
                    IEnumerable<DependencyObject> All(DependencyObject d) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(i => VisualTreeHelper.GetChild(d, i)).SelectMany(c => All(c).Prepend(c));
                    UpdateLayout(); var row = All(page).OfType<AGrid>().Single(r => System.Windows.Automation.AutomationProperties.GetName(r) == words); return (row, All(row).OfType<Toggle>().Single());
                }
                OpenSection(_alertsPage, false); run(30); var first = Find(_alertsPage, "Обновление лимитов AI"); var order = Texts(_alertsPage).Select(t => t.Text).Where(t => t != "").ToList(); bool seen = first.Row.IsVisible;
                OpenSection(_aiPage, false); run(30); var second = Find(_aiPage, "Уведомлять об обновлении лимитов");
                check("switches: on from the start, in both places; on the page of notifications after the devices " + string.Join(", ", order), seen && second.Row.IsVisible && _settings.AiAlerts && first.Switch.IsOn && second.Switch.IsOn && order.SequenceEqual(new[] { "Низкий заряд устройств", "Подключение устройств", "Обновление лимитов AI", "Тестовое уведомление" }));
                Access.Of(second.Row).Press(); bool bothOff = !_settings.AiAlerts && !first.Switch.IsOn && !second.Switch.IsOn && !AppSettings.Parse(JsonSerializer.Serialize(_settings), out _).AiAlerts; Access.Of(first.Row).Press();
                check("switches: one setting: each moves the other, and it is kept", bothOff && _settings.AiAlerts && first.Switch.IsOn && second.Switch.IsOn);
                var tight = new List<string>();
                foreach (var l in Loc.Languages)
                {
                    SetLanguage(l.code); run(10); UpdateLayout();
                    foreach (var (page, title) in new[] { (_aiPage, "limits"), (_alertsPage, "alerts") })
                    {
                        OpenSection(page, false); run(10); UpdateLayout();
                        if (((ScrollViewer)((Border)page).Child).ScrollableHeight > 0.5) tight.Add(l.code + " scrolls " + title);
                        foreach (var t in Texts(page).Where(t => t.IsVisible && t.TextWrapping == TextWrapping.NoWrap && t.Text != ""))
                            if (Ui.Wanted(new TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, Language = t.Language }).Width > t.ActualWidth + 0.5) tight.Add(l.code + " " + t.Text);
                    }
                }
                check("switches: whole words in every language " + string.Join(", ", tight), tight.Count == 0);
                SetLanguage("ru"); await BringAi(new List<AiService>()); check("switches: without the programs there is none among the notifications", first.Row.Visibility == Visibility.Collapsed);
            }
            finally
            {
                _settings.AiAlerts = true; _settings.AlwaysShown = false; _settings.AiResetsTold.Clear(); _told = null; FoldDrop(); OpenPanel(Big.None);
                _ai.Now = wasNow; _ai.All = wasAll; await _ai.Look(); _aiRefill(); OfferAi(); ShowAi(); SyncItems(); _ai.TellFromNow();
                _testCovered = covered; _testH = height; _settings.LeftEdge = wasLeft; Placement(); SetLanguage("ru"); SetTheme(wasTheme); Collapse(); run(300);
            }
        }

        /// <summary>--snapshot …\ainews-test: these checks alone. …\ainews-pic: pictures of the notice and of both pages.</summary>
        async Task AiNewsTest(string dir)
        {
            _awake = true; Spring.Reduced = false; Ptr.Test = el => _root.TranslatePoint(new Point(-100, -100), el);
            void Run(int frames) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); }
            SetLanguage("ru"); SetTheme(0); Collapse(); Run(300);
            if (Path.GetFileName(dir) == "ainews-pic")
            {
                _testH = 820; _testCovered = false;
                foreach (var (tongue, theme, left) in new[] { ("ru", 0, false), ("de", 2, true), ("ar", 3, false) })
                {
                    _settings.LeftEdge = left; Placement(); SetLanguage(tongue); SetTheme(theme); await BringAi(AiPair());
                    void Say() { string w = AiTidings(new List<AiLimit> { Limit(300, 9, 1) }); ShowNews(new News(new AiNews(), IconKind.Gauge, "Codex", w, w, false, false, null)); Run(100); UpdateLayout(); }
                    async Task Take(string what) { UpdateLayout(); await Task.Delay(120); Snap(dir, what + "-" + tongue); }
                    Collapse(); Run(300); Say(); await Take("1-folded"); FoldDrop(); Run(300);
                    Expand(); Run(300); Say(); await Take("2-open"); _told = null; Run(300);
                    OpenPanel(Big.Settings); OpenSection(_alertsPage, false); Run(300); await Take("3-alerts");
                    OpenSection(_aiPage, false); Run(300); await Take("4-limits"); OpenPanel(Big.None); Run(200);
                }
                return;
            }
            var log = new List<string>();
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            try { await AiResetChecks(Check); await AiNewsChecks(Check, Run); } catch (Exception ex) { Check("exception: " + ex, false); }
            File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
        }
    }
}
