using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>The checks of the limits of AI. Programs made up on the spot answer in place of Claude Code and Codex; the real ones are not started.</summary>
    public sealed partial class OverlayWindow
    {
        /// <summary>A Tuesday, 14:05 by the clock of the computer.</summary>
        static readonly DateTime AiNoon = new DateTime(2026, 12, 29, 14, 5, 0, DateTimeKind.Local).ToUniversalTime();

        static AiLimit Limit(int minutes, double told, double hours, string model = null) => new AiLimit { Minutes = minutes, Told = told, Model = model, Resets = AiNoon.AddHours(hours) };

        static AiAnswer AiSays(string plan, params AiLimit[] limits) => new AiAnswer { State = AiState.Ready, Plan = plan, Limits = limits.ToList() };

        static AiService AiFake(string name, AiAnswer answer, string program = null) =>
            new AiService { Id = name.ToLowerInvariant(), Name = name, Open = _ => Task.CompletedTask, Program = program ?? name, Find = () => name, Ask = (_, _) => Task.FromResult(answer) };

        static List<AiService> AiPair() => new List<AiService>
        {
            AiFake("Claude", AiSays("Max", Limit(300, 62, 8.92), Limit(10080, 35, 124)), "Claude Code"),
            AiFake("Codex", AiSays("Plus", Limit(300, 18, 2.5), Limit(10080, 84, 51))),
        };

        static List<AiService> AiFour() => AiPair().Concat(new[] { AiFake("Gemini", AiSays("Pro", Limit(1440, 12, 9))), AiFake("Cursor", AiSays("Pro", Limit(43200, 91, 300))) }).ToList();

        async Task BringAi(List<AiService> all)
        {
            _ai.All = all;
            _ai.Now = () => AiNoon;
            await _ai.Look(TimeSpan.Zero);
            _aiRefill();
            OfferAi();
            foreach (var r in _resync) r();
            SyncItems();
        }

        /// <summary>--snapshot …\ai-test: these checks alone. …\ai-real: what the real programs of this computer answer; it is not a part of the self-test.</summary>
        async Task AiTest(string dir)
        {
            var log = new List<string>(); var at = new Point(-100, -100);
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            if (Path.GetFileName(dir) == "ai-real")
            {
                var real = new AiLimitsService(); await real.Look(TimeSpan.Zero);
                foreach (var s in real.All) log.Add($"{s.Name}: installed {s.Installed}, {s.State}, {s.Plan}, " + string.Join("; ", s.Limits.Select(l => $"{AiName(l)} {l.Spent(DateTime.UtcNow)}% {AiUntil(l, DateTime.UtcNow)[0]}")));
                File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
                return;
            }
            _awake = true; Spring.Reduced = false; Ptr.Test = el => _root.TranslatePoint(at, el);
            void Run(int frames) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); }
            void Click(Point p)
            {
                at = p; _root.UpdateLayout();
                foreach (var what in new[] { System.Windows.Input.Mouse.MouseDownEvent, System.Windows.Input.Mouse.MouseUpEvent })
                    (Ptr.Held ?? _root.InputHitTest(p) as UIElement)?.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = what });
                Run(150);
            }
            SetLanguage("ru"); SetTheme(0); Collapse(); Run(300);
            try { await AiServiceChecks(Check); await AiWindowChecks(Check, Run, Click); }
            catch (Exception ex) { Check("exception: " + ex, false); }
            File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
        }

        static async Task AiServiceChecks(Action<string, bool> check)
        {
            // ------------------------------------------------------------ where the programs are
            string root = NewTestFolder(), home = Path.Combine(root, "home"), local = Path.Combine(root, "local"), roaming = Path.Combine(root, "roaming"), bin = Path.Combine(root, "bin dir");
            string Put(string text, params string[] parts) { string f = Path.Combine(parts); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, text); return f; }
            try
            {
                string Claude(string path = "") => AiPrograms.FindClaude(home, local, roaming, path);
                string Codex(string path = "") => AiPrograms.FindCodex(home, local, roaming, path);
                check("ai: neither program is there", Claude() == null && Codex(null) == null);
                Put("", local, @"Claude-Data\claude_x\claude-code\2.1.99\ab\claude.exe");
                string newest = Put("", local, @"Claude-Data\claude_x\claude-code\2.1.358\cd\claude.exe");
                check("ai: Claude Code from the Claude app, the newest version", Claude() == newest);
                string store = Put("", local, @"Packages\Claude_abc\LocalCache\Roaming\Claude\claude-code\3.0.1\claude.exe");
                check("ai: and from the app of the Store", Claude() == store);
                string npm = Put("", roaming, @"npm\claude.cmd"), native = null; bool order = Claude() == npm;
                native = Put("", home, @".local\bin\claude.exe"); order &= Claude() == native;
                string onPath = Put("", bin, "claude.exe"); order &= Claude("relative;;\"" + bin + "\"") == onPath;
                check("ai: the program the user installed goes first", order);
                string old = Put("", local, @"OpenAI\Codex\bin\aa\codex.exe"), late = Put("", local, @"OpenAI\Codex\bin\bb\codex.exe");
                File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3)); bool codex = Codex() == late;
                string codexNpm = Put("", roaming, @"npm\codex.cmd"); codex &= Codex() == codexNpm;
                string shop = Path.Combine(root, @"Microsoft\WindowsApps"); Put("", shop, "codex.exe"); codex &= Codex(shop) == codexNpm;
                check("ai: Codex the same way, but not the entry of the Store", codex);

                // -------------------------------------------------------- the programs asked for real, through made-up ones
                using var calm = new CancellationTokenSource(20000);
                string args = Path.Combine(root, "args.txt");
                string report = "{\"type\":\"assistant\",\"usage_report\":{\"rate_limits\":{\"limits\":[{\"group\":\"session\",\"percent\":41,\"resets_at\":\"2026-12-29T20:00:00Z\"},{\"group\":\"weekly\",\"percent\":7.4,\"resets_at\":null}]}}}";
                string claude = Put("@echo off\r\n>>\"" + args + "\" echo %*\r\nif \"%1\"==\"auth\" (\r\necho {\"loggedIn\":true,\"subscriptionType\":\"max\",\"email\":\"a@b.c\"}\r\n) else (\r\necho {\"type\":\"system\"}\r\necho " + report + "\r\n)\r\n", root, "with space", "claude.cmd");
                var got = await AiPrograms.AskClaude(claude, calm.Token);
                check("ai: Claude Code answers " + Told(got), Told(got) == "Ready Max 300:41@2026-12-29T20:00 10080:7.4@-");
                string said = File.ReadAllText(args).Replace("\r", "");
                check("ai: it is asked only for its state and its report, without settings, tools and servers of the user", said.Trim() == "auth status\n-p /usage --output-format stream-json --verbose --setting-sources \"\" --strict-mcp-config --tools \"\" --no-session-persistence");
                File.Delete(args);
                string outside = Put("@echo off\r\n>>\"" + args + "\" echo %*\r\necho {\"loggedIn\":false}\r\nexit /b 1\r\n", root, "out", "claude.cmd");
                got = await AiPrograms.AskClaude(outside, calm.Token);
                check("ai: Claude Code not signed in: nothing more is asked", got.State == AiState.SignedOut && File.ReadAllText(args).Trim() == "auth status");
                string Server(string account, string limits) => "@echo off\r\nif not \"%1\"==\"app-server\" exit /b 2\r\nset /p a=\r\necho {\"id\":1,\"result\":{}}\r\necho {\"method\":\"news\",\"params\":{}}\r\necho {\"id\":2,\"result\":" + account + "}\r\necho " + limits + "\r\nmore >nul\r\n";   // then it stays until its input is closed, like the real one
                string codexOn = Put(Server("{\"account\":{\"type\":\"chatgpt\"},\"requiresOpenaiAuth\":true}", "{\"id\":3,\"result\":{\"rateLimits\":{\"planType\":\"plus\",\"primary\":{\"usedPercent\":74,\"windowDurationMins\":300,\"resetsAt\":1798560000},\"secondary\":null}}}"), root, "on", "codex.cmd");
                got = await AiPrograms.AskCodex(codexOn, calm.Token);
                check("ai: Codex answers, without its second window " + Told(got), Told(got) == "Ready Plus 300:74@" + DateTime.UnixEpoch.AddSeconds(1798560000).ToString("yyyy-MM-ddTHH:mm"));
                got = await AiPrograms.AskCodex(Put(Server("{\"account\":null,\"requiresOpenaiAuth\":true}", "x"), root, "off", "codex.cmd"), calm.Token);
                check("ai: Codex not signed in", got.State == AiState.SignedOut);
                string mark = "hubbywait" + Guid.NewGuid().ToString("N"), hangs = Put("@echo off\r\ntitle " + mark + "\r\n:a\r\nping -n 2 127.0.0.1 >nul\r\necho x>>\"" + Path.Combine(root, "alive.txt") + "\"\r\ngoto a\r\n", root, "hang", "claude.cmd");
                string opens = Put("@echo off\r\n>\"" + args + "\" echo [%*] %cd%\r\n", root, "own window", "claude.cmd");
                var window = AiPrograms.Window(opens); bool seen = window.UseShellExecute && !window.CreateNoWindow && window.WindowStyle == ProcessWindowStyle.Normal;
                window.WindowStyle = ProcessWindowStyle.Hidden;   // here nothing appears on the screen
                using (var shown = Process.Start(window)) await shown.WaitForExitAsync(calm.Token);
                var plainExe = AiPrograms.Window(@"C:\a b\claude.exe");
                check("ai: the program opens as it is, without arguments, in a window and in an empty folder", seen && File.ReadAllText(args).Trim() == "[] " + window.WorkingDirectory && plainExe.FileName == @"C:\a b\claude.exe" && plainExe.Arguments == "" && plainExe.UseShellExecute);
                using var soon = new CancellationTokenSource(1500); bool gaveUp = false; var clock = Stopwatch.StartNew();
                try { await AiPrograms.AskClaude(hangs, soon.Token); } catch (OperationCanceledException) { gaveUp = true; }
                await Task.Delay(300); long Size() => new FileInfo(Path.Combine(root, "alive.txt")) is { Exists: true } f ? f.Length : 0; long then = Size(); await Task.Delay(2500);
                check($"ai: a program that hangs is given up and ended ({clock.ElapsedMilliseconds} ms)", gaveUp && Size() == then);
            }
            finally { try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

            static string Told(AiAnswer a) => $"{a.State} {a.Plan} " + string.Join(" ", a.Limits.Select(l => $"{l.Model}{l.Minutes}:{l.Told.ToString(System.Globalization.CultureInfo.InvariantCulture)}@{l.Resets?.ToString("yyyy-MM-ddTHH:mm") ?? "-"}"));

            // ------------------------------------------------------------ answers that are not as expected
            string[] foul = { "", "x", "{}", "[]", "null", "{\"id\":3}", "{\"id\":3,\"result\":{\"rateLimits\":null}}", "{\"id\":3,\"result\":{\"rateLimits\":{\"primary\":{\"usedPercent\":\"9\"},\"secondary\":7}}}", "{\"id\":3,\"error\":{\"message\":\"boom\"}}" };
            check("ai: a broken answer of Codex is no data", foul.All(f => AiPrograms.ReadCodex(f).State == AiState.NoData));
            check("ai: a refused one is a sign-in", AiPrograms.ReadCodex("{\"id\":3,\"error\":{\"message\":\"codex account authentication required to read rate limits\"}}").State == AiState.SignedOut);
            check("ai: a broken report of Claude is no data", foul.Append("{\"type\":\"assistant\",\"usage_report\":null}").Append("{\"type\":\"assistant\",\"usage_report\":{\"rate_limits\":{\"limits\":[]}}}").All(f => AiPrograms.ReadClaude(f, "Max").State == AiState.NoData));
            string Row(string group, int percent, string model = null) => $"{{\"group\":\"{group}\",\"percent\":{percent},\"resets_at\":\"2027-01-01T00:00:00+03:00\"" + (model == null ? "" : $",\"scope\":{{\"model\":{{\"display_name\":\"{model}\"}}}}") + "}";
            var many = AiPrograms.ReadClaude("{\"type\":\"assistant\",\"usage_report\":{\"rate_limits\":{\"limits\":[" + string.Join(",", Row("session", 1), Row("weekly", 2), Row("weekly", 3, "Sonnet"), Row("weekly", 40, "Opus")) + "]}}}", null);
            check("ai: of the limits of the models only the one closest to its end " + Told(many), Told(many) == "Ready  300:1@2026-12-31T21:00 10080:2@2026-12-31T21:00 Opus10080:40@2026-12-31T21:00");
            check("ai: only what looks like a plan is shown", AiPrograms.PlanName("plus") == "Plus" && AiPrograms.PlanName("a@b.c") == null && AiPrograms.PlanName(null) == null && AiPrograms.PlanName(new string('x', 30)) == null);

            // ------------------------------------------------------------ the clock
            var now = AiNoon; int asked = 0, looked = 0; bool wanted = true, there = true; Func<AiAnswer> answer = () => AiSays("Max", Limit(300, 85, 1), Limit(10080, 20, 50));
            var one = new AiService { Id = "a", Name = "A", Program = "A", Find = () => { looked++; return there ? "a" : null; }, Ask = (_, _) => { asked++; return Task.FromResult(answer()); } };
            var service = new AiLimitsService(new List<AiService> { one }) { Now = () => now, Wanted = _ => wanted };
            wanted = false; await service.Look(TimeSpan.Zero); await service.AskDue(TimeSpan.Zero);
            check("ai: switched off, the program is looked for but not asked", looked == 1 && asked == 0 && one.Installed && service.Shown.Count == 0);
            wanted = true; await service.Look(); check("ai: only a look asks nothing", asked == 0);
            await service.Look(AiLimitsService.Rest); await service.Look(AiLimitsService.Rest); now = now.AddSeconds(59); await service.AskDue(AiLimitsService.Rest);
            check("ai: not asked again within a minute", asked == 1 && one.State == AiState.Ready && one.Limits[0].Low(now) && !one.Limits[1].Low(now));
            now = now.AddSeconds(1); await service.AskDue(AiLimitsService.Again); bool waits = asked == 1; now = now.AddMinutes(3); await service.AskDue(AiLimitsService.Again);
            check("ai: asked by itself every four minutes", waits && asked == 2);
            answer = () => throw new IOException("secret@mail"); now = now.AddMinutes(11); await service.AskDue(AiLimitsService.Again);
            check("ai: no answer: the numbers from before stay and are told to be old", asked == 3 && one.State == AiState.Ready && one.Limits[0].Spent(now) == 85 && one.Old(now));
            now = AiNoon.AddHours(1).AddSeconds(-1); int before = one.Limits[0].Spent(now); now = now.AddSeconds(1);
            check("ai: at the time of the reset nothing is spent, the other limit stays", before == 85 && one.Limits[0].Spent(now) == 0 && one.Limits[0].Over(now) && !one.Limits[0].Low(now) && one.Limits[1].Spent(now) == 20);
            answer = () => AiSays("Max", Limit(300, 3, 6), Limit(10080, 21, 50)); await service.AskDue(TimeSpan.FromDays(1));
            check("ai: and the program is asked for the new ones", asked == 4 && one.Limits[0].Spent(now) == 3 && !one.Old(now));
            now = now.AddHours(-5); await service.AskDue(AiLimitsService.Again); check("ai: a clock set back does not stop it", asked == 5);
            answer = () => AiAnswer.Of(AiState.SignedOut); now = now.AddHours(1); await service.AskDue(AiLimitsService.Again);
            check("ai: signed out: the old numbers go", one.State == AiState.SignedOut && one.Limits.Count == 0);
            there = false; await service.Look(AiLimitsService.Rest); check("ai: removed from the computer: it leaves the card", !one.Installed && service.Shown.Count == 0 && asked == 6);
        }

        async Task AiWindowChecks(Action<string, bool> check, Action<int> run, Action<Point> click)
        {
            static bool Near(double a, double b, double e = 0.6) => Math.Abs(a - b) < e;
            double height = _testH ?? 800; bool wasLeft = _settings.LeftEdge;
            var wasAll = _ai.All; var wasNow = _ai.Now;
            _testH = 1000; _settings.LeftEdge = false; Placement(); SetLanguage("ru"); SetTheme(0);
            Point Middle(FrameworkElement el) => el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), _root);
            double Caps(TextBlock t) => t.TranslatePoint(new Point(), _root).Y + t.BaselineOffset - Ui.CapHeight(t);
            double Line(TextBlock t) => t.TranslatePoint(new Point(), _root).Y + t.BaselineOffset;
            Rect In(FrameworkElement el) => el.TransformToAncestor(_aiCard).TransformBounds(new Rect(0, 0, el.ActualWidth, el.ActualHeight));
            bool Whole(TextBlock t) { double has = t.ActualWidth; var most = t.MaxWidth; t.MaxWidth = double.PositiveInfinity; double wants = Ui.Wanted(t).Width - t.Margin.Left - t.Margin.Right; t.MaxWidth = most; _root.UpdateLayout(); return wants <= has + 0.6; }
            void Open() { SetExtra(Extra.Ai); run(200); UpdateLayout(); }
            try
            {
                await BringAi(new List<AiService>()); Expand(); run(200); UpdateLayout();
                double bare = _colH.Value;
                check("ai: without the programs there is no button and nothing to switch", !_aiShown && !_aiBtn.IsVisible && _aiRow.All(e => e.Visibility == Visibility.Collapsed));
                await BringAi(AiPair()); run(200); UpdateLayout();
                check($"ai: the button over the mixer, one step from it ({Middle(_mixBtn).Y - Middle(_aiBtn).Y:0.0})", _aiShown && _aiBtn.IsVisible && _aiBtn.Opacity == 1 && Near(Middle(_mixBtn).Y - Middle(_aiBtn).Y, FooterStep) && Near(Middle(_aiBtn).X, Middle(_mixBtn).X) && FooterAt(Middle(_aiBtn).Y) == AiAt);
                Open();
                var h = _aiHeads;
                check($"ai: the card of the approved picture is 279 high ({_aiCard.Height:0.0})", _mode == CardMode.Ai && Near(_aiCard.Height, 279, 1) && Near(_cardBottom.Value - _cardTop.Value, _aiCard.Height, 0.2) && Near(_cardW.Value, CardW, 0.2) && _aiMore == null);
                check("ai: names, plans, limits and their times " + string.Join(" / ", _aiLines.Select(l => l.Name.Text + " " + l.Until.Text + " " + l.Percent.Text)), string.Join("|", h.Select(x => x.Name.Text + " " + x.Side.Text)) == "Claude Max|Codex Plus"
                    && _aiLines[0].Name.Text == "5 часов" && _aiLines[0].Until.Text == "до 23:00" && _aiLines[0].Percent.Text == "62%" && _aiLines[1].Name.Text == "Неделя" && _aiLines[1].Until.Text.StartsWith("до "));
                check("ai: red only where 20 % or less is left", _aiLines.Select(l => l.Fill.Background == Theme.BatteryLow && l.Percent.Foreground == Theme.Warning).SequenceEqual(new[] { false, false, false, true }) && _aiLines.Take(3).All(l => l.Fill.Background == Theme.Ink && l.Percent.Foreground == Theme.Text));
                check("ai: the lines are as long as what is spent", _aiLines.All(l => Near(l.Fill.ActualWidth, l.Rail.ActualWidth * l.Limit.Told / 100, 0.6) && l.Rail.ActualHeight == 4));
                string spoken = AiSpoken();
                check("ai: read aloud " + spoken, spoken.StartsWith("Лимиты AI; Claude, 5 часов 62% до 23:00") && spoken.Contains("Codex"));

                // ---------------------------------------------------- every language, both edges, several fillings
                var fillings = new (string Name, Func<List<AiService>> All, DateTime Now)[]
                {
                    ("two", AiPair, AiNoon), ("four", AiFour, AiNoon), ("old", AiPair, AiNoon.AddHours(3)),
                    ("reset", () => new List<AiService> { AiFake("Claude", AiSays("Max", Limit(300, 99, 0.5), Limit(10080, 100, 143.5), Limit(10080, 100, 300, "Opus"))), AiFake("Codex", AiSays(null, new AiLimit { Told = 100, Minutes = 0 })) }, AiNoon.AddHours(1)),
                    ("sign-in", () => new List<AiService> { AiFake("Claude", AiAnswer.Of(AiState.SignedOut), "Claude Code"), AiFake("Codex", AiAnswer.Of(AiState.SignedOut)), AiFake("Gemini", AiSays("Pro", Limit(1440, 12, 9))) }, AiNoon),
                    ("shut", () => { var all = new List<AiService> { AiFake("Claude", AiAnswer.Of(AiState.SignedOut), "Claude Code") }; all[0].Shut = true; return all; }, AiNoon),
                    ("messages", () => new List<AiService> { AiFake("Claude", AiAnswer.Of(AiState.SignedOut), "Claude Code"), AiFake("Codex", AiAnswer.Of(AiState.NoData)) }, AiNoon),
                };
                foreach (var (what, all, now) in fillings)
                {
                    await BringAi(all()); _ai.Now = () => now;
                    var bad = new List<string>();
                    foreach (var (tongue, atLeft) in from l in Loc.Languages from e in new[] { false, true } select (l.code, e))
                    {
                        _settings.LeftEdge = atLeft; Placement(); SetLanguage(tongue); SetHovered(null); run(60); Open(); ShowAi(); run(60); UpdateLayout();
                        string at = tongue + (atLeft ? " left " : " right ");
                        for (int page = 0; page < (_aiMore == null ? 1 : 2); page++)
                        {
                            if (page == 1) { _aiFrom = 1; ShowAi(); run(60); UpdateLayout(); }
                            var texts = _aiHeads.SelectMany(x => new[] { x.Name, x.Side, x.Note }).Concat(_aiLines.SelectMany(l => new[] { l.Name, l.Until, l.Percent })).Append(_aiMoreText).Append(_aiMoreNote).Where(t => t != null && t.Text != "").ToList();
                            foreach (var t in texts.Where(t => !Whole(t))) bad.Add(at + "cut: " + t.Text);
                            // 24 at the round edge, 14 at the column, whatever the direction of the writing; the card counts from its round edge
                            const double from = 24, to = CardW - 14; bool turned = Loc.Rtl != atLeft;
                            foreach (var t in texts) if (In(t).Left < from - 0.6 || In(t).Right > to + 0.6) bad.Add(at + $"outside {In(t).Left:0.0} {In(t).Right:0.0}: " + t.Text);
                            foreach (var l in _aiLines)
                            {
                                if (!Near(In(l.Rail).Left, from) || !Near(In(l.Rail).Right, to)) bad.Add(at + $"line {In(l.Rail).Left:0.0} {In(l.Rail).Right:0.0}");
                                if (l.Fill.Width > 0 && !Near(turned ? In(l.Fill).Right : In(l.Fill).Left, turned ? to : from)) bad.Add(at + "the line begins at the wrong side");
                            }
                            foreach (var x in _aiHeads)
                            {
                                if ((x.Open != null) != (x.Service.State == AiState.SignedOut)) bad.Add(at + "the button");
                                if (x.Open == null) continue;
                                double under = x.Open.TranslatePoint(new Point(), _root).Y - Line(x.Name);
                                if (!Near(under, 16, 1) || x.Open.ActualHeight != 32) bad.Add(at + $"{under:0.0} over the button");
                                if (!Near(turned ? In(x.Open).Right : In(x.Open).Left, turned ? to : from) || In(x.Open).Left < from - 0.6 || In(x.Open).Right > to + 0.6 || !Whole((TextBlock)x.Open.Child)) bad.Add(at + $"the button {In(x.Open).Left:0.0} {In(x.Open).Right:0.0}");
                            }
                            var rows = _aiHeads.Select(x => new[] { x.Name, x.Side }).Concat(_aiLines.Select(l => new[] { l.Name, l.Until, l.Percent })).Append(new[] { _aiMoreText, _aiMoreNote });
                            foreach (var row in rows)
                            {
                                var seen = row.Where(t => t != null && t.Text != "").Select(t => In(t)).OrderBy(r => r.Left).ToList();
                                for (int i = 1; i < seen.Count; i++) if (seen[i].Left - seen[i - 1].Right < 7) bad.Add(at + $"{seen[i].Left - seen[i - 1].Right:0.0} between the words of a row");
                            }
                            double top = Caps(_aiHeads[0].Name) - _cardTop.Value, end = _aiMoreText != null ? Line(_aiMoreText) : _aiHeads[^1].Open is TextButton last ? last.TranslatePoint(new Point(0, 32), _root).Y : _aiHeads[^1].Note != null ? Line(_aiHeads[^1].Note) : _aiLines[^1].Rail.TranslatePoint(new Point(0, 4), _root).Y;
                            if (!Near(top, 24, 1) || !Near(_cardBottom.Value - end, 24, 1)) bad.Add(at + $"edges {top:0.0} {_cardBottom.Value - end:0.0}");
                            if (_cardTop.Value < 9.9 || _cardBottom.Value > WinH - 9.9 || !Near(_cardBottom.Value - _cardTop.Value, _aiCard.Height, 0.2)) bad.Add(at + "the card is off the screen");
                        }
                    }
                    check($"ai: \"{what}\", every language and both edges: nothing is cut or touches, 24 at the edges and 14 at the column " + string.Join("; ", bad.Distinct().Take(12)), bad.Count == 0);
                }
                _settings.LeftEdge = false; Placement(); SetLanguage("ru"); run(60);

                // ---------------------------------------------------- the words
                await BringAi(fillings[3].All()); _ai.Now = () => fillings[3].Now; Open(); ShowAi();
                check("ai: after the reset: " + _aiLines[0].Percent.Text + " " + _aiLines[0].Until.Text, _aiLines[0].Percent.Text == "0%" && _aiLines[0].Until.Text == "лимит обновился" && _aiLines[0].Fill.Width == 0 && _aiLines[2].Name.Text == "Opus" && _aiLines[3].Name.Text == "Лимит" && _aiLines[3].Until.Text == "");
                await BringAi(AiPair()); _ai.Now = () => AiNoon.AddMinutes(11); ShowAi();
                check("ai: old numbers tell their time " + _aiHeads[0].Side.Text, _aiHeads[0].Side.Text == "данные от 14:05");
                await BringAi(fillings[6].All()); ShowAi();
                check("ai: " + string.Join(", ", _aiHeads.Select(x => x.Note?.Text ?? x.Open?.Word)), _aiHeads[0].Note == null && _aiHeads[0].Open.Word == "Войти в Claude Code" && !_aiHeads[0].Open.Main && _aiHeads[1].Open == null && _aiHeads[1].Note.Text == "Нет данных о лимитах" && _aiLines.Count == 0);

                // ---------------------------------------------------- the button that opens the program
                var door = fillings[4].All(); var closed = new TaskCompletionSource(); int opened = 0, questions = 0; bool signed = false, refuses = false;
                door[0].Open = path => { opened++; if (refuses) throw new System.ComponentModel.Win32Exception(5); return path == "Claude" ? closed.Task : Task.CompletedTask; };
                door[0].Ask = (_, _) => { questions++; return Task.FromResult(signed ? AiSays("Max", Limit(300, 62, 8.92)) : AiAnswer.Of(AiState.SignedOut)); };
                await BringAi(door); SetHovered(null); run(100); Open();
                check("ai: Codex has the same button " + _aiHeads[1].Open.Word, _aiHeads[1].Open.Word == "Войти в Codex");
                check("ai: the button is read aloud and reached by Tab " + Access.Of(_aiHeads[0].Open).Name(), Access.Of(_aiHeads[0].Open).Name() == "Войти в Claude Code");
                refuses = true; click(Middle(_aiHeads[0].Open)); await Task.Delay(50); UpdateLayout();
                check("ai: a program that does not open: " + _aiHeads[0].Side.Text, opened == 1 && _aiHeads[0].Side.Text == "не удалось открыть" && _aiHeads[0].Open != null);
                refuses = false; questions = 0; click(Middle(_aiHeads[0].Open)); await Task.Delay(50); UpdateLayout();
                check("ai: a press opens Claude Code, nothing is asked at once", opened == 2 && questions == 0 && door[0].Windows == 1 && _aiHeads[0].Side.Text == "");
                _ai.Now = () => AiNoon.AddSeconds(9); await _ai.AskDue(AiLimitsService.Again); bool early = questions == 0; _ai.Now = () => AiNoon.AddSeconds(10); await _ai.AskDue(AiLimitsService.Again);
                check("ai: while its window is open it is asked every ten seconds", early && questions == 1 && door[0].State == AiState.SignedOut);
                signed = true; closed.SetResult(); for (int i = 0; i < 100 && questions < 2; i++) await Task.Delay(10); await Task.Delay(30); run(60); UpdateLayout();
                check("ai: the window is closed: asked again, the numbers are there", questions == 2 && door[0].Windows == 0 && _aiHeads[0].Open == null && _aiLines[0].Percent.Text == "62%");

                // ---------------------------------------------------- more than two
                await BringAi(AiFour()); SetHovered(null); run(100); Open();
                double cardTop = _cardTop.Value, cardEnd = _cardBottom.Value; var moreAt = Middle(_aiMore);
                bool firstPage = _aiMoreText.Text == "Ещё 2" && _aiMoreNote.Text == "Cursor 91%" && _aiMoreNote.Foreground == Theme.Warning && _aiHeads[0].Name.Text == "Claude";
                click(moreAt); UpdateLayout();
                check($"ai: \"Ещё 2\" turns the page in its place ({_aiHeads[0].Name.Text}, {_aiMoreNote.Text})", firstPage && _aiHeads.Select(x => x.Name.Text).SequenceEqual(new[] { "Gemini", "Cursor" }) && Near(_cardTop.Value, cardTop, 0.2) && Near(_cardBottom.Value, cardEnd, 0.2) && Near(Middle(_aiMore).Y, moreAt.Y, 0.2) && _aiMoreNote.Text == "Codex 84%" && _mode == CardMode.Ai);
                click(moreAt); check("ai: and back", _aiHeads[0].Name.Text == "Claude");
                click(moreAt); SetHovered(null); run(200); Open(); check("ai: a card opened anew begins with the first page", _aiHeads[0].Name.Text == "Claude");
                await BringAi(AiFour().Take(3).ToList()); check("ai: three services: one more " + _aiMoreText?.Text, _aiMoreText?.Text == "Ещё 1");

                // ---------------------------------------------------- low screens
                var low = new List<string>();
                foreach (double screen in new[] { 1000.0, 700, 620, 560, 500 })
                {
                    _testH = screen; Placement(); await BringAi(AiFour()); SetHovered(null); run(200);
                    if (_aiShown != WinH >= LeastH) low.Add($"{screen}: the button");
                    if (!_aiShown) continue;
                    Open();
                    if (_cardTop.Value < 9.9 || _cardBottom.Value > WinH - 9.9 || _colCY.Value - _colH.Value / 2 < 9.9) low.Add($"{screen}: {_cardTop.Value:0.0} {_cardBottom.Value:0.0}");
                    if (new[] { _cardTop.Value - (_colCY.Value - _colH.Value / 2), ColumnBottomNow() - _cardBottom.Value }.Any(g => g > 0.2 && g < LiquidShape.Merge - 0.2)) low.Add($"{screen}: an end close to that of the column");
                }
                double ColumnBottomNow() => _colCY.Value + _colH.Value / 2;
                check("ai: on low screens the card fits or the button is not there " + string.Join(", ", low), low.Count == 0);
                _testH = 1000; Placement(); await BringAi(AiPair()); SetHovered(null); run(200);

                // ---------------------------------------------------- the switches
                OpenPanel(Big.Settings); OpenSection(_buttonsPage, false); run(200); UpdateLayout();
                var wrong = new List<string>();
                foreach (string tongue in Loc.Languages.Select(l => l.code))
                {
                    SetLanguage(tongue); run(30); UpdateLayout();
                    double over = ScrollOf(_buttonsPage).ScrollableHeight;
                    if (over > 0.5 || HiddenWhole < 1) wrong.Add($"{tongue} scrolls {over:0.0}, {HiddenWhole} rows");
                }
                SetLanguage("ru"); run(30); UpdateLayout();
                check("ai: the page of the buttons has room for the switch and a hidden app and a half, every language " + string.Join(", ", wrong), wrong.Count == 0);
                var names = Texts(_aroundHidden[2]).Select(t => t.Text).ToList();
                check("ai: the switch is right after the VPN", names.IndexOf("Лимиты AI") is > 0 and int nr && names[nr - 1] == "VPN" && _settings.ShowAi && _aiRow.All(e => e.Visibility == Visibility.Visible));
                int asked = 0; foreach (var s in _ai.All) { var was = s.Ask; s.Ask = (p, c) => { asked++; return was(p, c); }; }
                click(Middle((FrameworkElement)_aiRow[^1])); await _ai.AskDue(TimeSpan.Zero);
                var kept = AppSettings.Parse(System.Text.Json.JsonSerializer.Serialize(_settings), out _);
                check("ai: switched off: kept, nothing is asked", !_settings.ShowAi && !kept.ShowAi && asked == 0);
                OpenPanel(Big.None); run(300); UpdateLayout();
                check($"ai: and the button is gone, the column is as without it ({_colH.Value:0.0} {bare:0.0})", !_aiShown && !_aiBtn.IsVisible && Near(_colH.Value, bare));
                _settings.ShowAi = true; OfferAi(); SyncItems(); run(200);
                OpenPanel(Big.Settings); OpenSection(_aiPage, false); run(200); UpdateLayout();
                var switches = Texts(_aiPage).Where(t => t.Text is "Claude" or "Codex").ToList();
                click(Middle(switches[0]));
                kept = AppSettings.Parse(System.Text.Json.JsonSerializer.Serialize(_settings), out _);
                check("ai: a service switched off is kept and left out of the card", _settings.AiHidden.SequenceEqual(new[] { "claude" }) && kept.AiHidden.SequenceEqual(new[] { "claude" }) && _ai.Shown.Single().Name == "Codex");
                _settings.AiHidden.Add("codex"); OpenPanel(Big.None); SyncItems(); run(200); check("ai: without any service there is no button", !_aiShown);
                _settings.AiHidden.Clear();
                var plain = AppSettings.Parse("{\"Theme\":2}", out _);
                check("ai: a settings file from before: shown, nothing left out", plain.ShowAi && plain.AiHidden.Count == 0);
                var gone = AiPair(); gone[0].Find = () => null; await BringAi(gone); SyncItems(); run(200);
                check("ai: only what is installed is in the card", _aiShown && _ai.Shown.Single().Name == "Codex" && Texts(_aiPage).Any(t => t.Text == "Не установлен"));
            }
            finally
            {
                _settings.ShowAi = true; _settings.AiHidden.Clear();
                OpenPanel(Big.None); SetHovered(null);
                _ai.Now = wasNow; _ai.All = wasAll; await _ai.Look(); _aiRefill(); OfferAi(); ShowAi(); SyncItems();
                _testH = height; _settings.LeftEdge = wasLeft; Placement(); SetLanguage("ru"); Collapse(); run(300);
            }
        }

        static IEnumerable<TextBlock> Texts(DependencyObject d) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(k => VisualTreeHelper.GetChild(d, k)).SelectMany(c => (c is TextBlock t ? new[] { t } : Array.Empty<TextBlock>()).Concat(Texts(c)));

        /// <summary>--snapshot …\ai1 … ai3 (dark, light, glass; can run at the same time): the card, its pages and messages, the switches.</summary>
        async Task AiShots(Func<string, int, Task> shot, int part)
        {
            _testH = 1000; Placement(); Ptr.Test = _ => new Point(-1, -1);
            foreach (var (tongue, left) in new[] { ("ru", false), ("ar", true), ("ja", true), ("ar", false) })
            {
                string at = $"{new[] { "dark", "light", "glass" }[part]}-{tongue}-{(left ? "left" : "right")}";
                _settings.LeftEdge = left; Placement(); SetTheme(new[] { 0, 2, 3 }[part]); SetLanguage(tongue); Expand();
                await BringAi(AiPair()); await Task.Delay(500); SetExtra(Extra.Ai); await shot("two-" + at, 900); SetHovered(null);
                await BringAi(AiFour()); await Task.Delay(500); SetExtra(Extra.Ai); await shot("four-" + at, 900); _aiFrom = 1; ShowAi(); await shot("page2-" + at, 500); SetHovered(null);
                await BringAi(new List<AiService> { AiFake("Claude", AiAnswer.Of(AiState.SignedOut), "Claude Code"), AiFake("Codex", AiAnswer.Of(AiState.SignedOut)) });
                await Task.Delay(500); SetExtra(Extra.Ai); await shot("signin-" + at, 900); SetHovered(null);
                await BringAi(new List<AiService> { AiFake("Claude", AiAnswer.Of(AiState.SignedOut), "Claude Code"), AiFake("Codex", AiSays("Plus", Limit(300, 74, 0.5), Limit(10080, 26, 51))) });
                _ai.Now = () => AiNoon.AddHours(1); await Task.Delay(500); SetExtra(Extra.Ai); ShowAi(); await shot("messages-" + at, 900); SetHovered(null);
                await BringAi(AiPair()); OpenPanel(Big.Settings); OpenSection(_buttonsPage, false); await shot("buttons-" + at, 900);
                OpenSection(_aiPage, false); await shot("services-" + at, 900); OpenPanel(Big.None); await Task.Delay(500);
            }
        }
    }
}
