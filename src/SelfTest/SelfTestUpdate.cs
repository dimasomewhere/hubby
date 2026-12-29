using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>A GitHub for the self-test: one release with a file of made-up bytes. Nothing goes over the network and nothing is started.</summary>
    sealed class FakeGitHub : HttpMessageHandler
    {
        public string Tag = "v0.1.7", Digest, Name, Url, Extra = "";
        public byte[] File = Enumerable.Range(0, 3 << 20).Select(i => (byte)(i * 31 >> 3)).ToArray(), Sent;
        public bool Offline, Empty, CutsOff;
        public int Asked, Loads, Tried, Listed;
        /// <summary>The two lists of changes; null is a file that is not there.</summary>
        public string Ru = Sample("[English](CHANGELOG.md)", "Новое", "Изменилось", "Исправлено", "Настройки останутся."), En = Sample("[Русский](CHANGELOG.ru.md)", "New", "Changed", "Fixed", "The settings stay.");
        public bool ListOffline;
        public TaskCompletionSource ListHold;
        public string ListAt;

        static string Sample(string link, string a, string b, string c, string note)
        {
            string Items(string of, int n) => string.Concat(Enumerable.Range(1, n).Select(i => $"- {of} {i}: `Hubby.exe` " + string.Concat(Enumerable.Repeat("**words** that go on ", i % 3 * 2)) + "\n"));
            return $"# Hubby\n\n{link}\n\n## 0.1.8\n### {a}\n{Items("next", 2)}\n## 0.1.7\n### {a}\n{Items(a, 7)}\n### {b}\n{Items(b, 6)}\n### Empty\n\n### {c}\n{Items(c, 4)}\n{note}\n\n## 0.1.6.6\n{Items("plain", 2)}\n## 0.1.6.5\n- old\n";
        }

        public readonly List<string> Bad = new List<string>();
        /// <summary>The file waits here after its first part.</summary>
        public TaskCompletionSource Gate;
        /// <summary>The answer about the latest version waits here.</summary>
        public TaskCompletionSource Hold;

        public string Json()
        {
            string v = Tag.TrimStart('v'), sum = Digest ?? "sha256:" + Convert.ToHexString(SHA256.HashData(File)).ToLowerInvariant();
            string name = Name ?? $"Hubby-{v}-x64-setup.exe", url = Url ?? $"https://github.com/{UpdateService.Repository}/releases/download/{Tag}/{name}";
            return $$"""{"tag_name":"{{Tag}}",{{Extra}}"assets":[{"name":"notes.txt","size":3,"digest":null,"browser_download_url":"https://github.com/x"},{"name":"{{name}}","size":{{File.Length}},"digest":"{{sum}}","browser_download_url":"{{url}}"}]}""";
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            bool list = request.RequestUri.AbsolutePath.Contains("/contents/");
            if (list) { Listed++; ListAt = request.RequestUri + " " + request.Headers.Accept; if (ListHold != null) await ListHold.Task; }
            else if (request.RequestUri.Host == "api.github.com") { Tried++; if (Hold != null) await Hold.Task; }
            if (request.RequestUri.Scheme != "https" || request.Headers.Authorization != null || request.Headers.UserAgent.ToString() != "Hubby") Bad.Add(request.RequestUri.ToString());
            if (Offline || list && ListOffline) throw new HttpRequestException("offline");
            var answer = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request };
            if (list)
            {
                string text = request.RequestUri.AbsolutePath.EndsWith(".ru.md") ? Ru : En;
                if (text == null) answer.StatusCode = HttpStatusCode.NotFound;
                answer.Content = new StringContent(text ?? "{}");
            }
            else if (request.RequestUri.Host == "api.github.com")
            {
                Asked++;
                if (Empty) answer.StatusCode = HttpStatusCode.NotFound;
                answer.Content = new StringContent(Empty ? "{}" : Json());
            }
            else { Loads++; answer.Content = new StreamContent(new Slow(this)); }
            return answer;
        }

        sealed class Slow : MemoryStream
        {
            readonly FakeGitHub _hub;
            public Slow(FakeGitHub hub) : base(hub.Sent ?? hub.File) => _hub = hub;
            public override async ValueTask<int> ReadAsync(Memory<byte> to, CancellationToken cancel = default)
            {
                if (Position > Length * 2 / 5)
                {
                    if (_hub.Gate != null) await _hub.Gate.Task.WaitAsync(cancel);
                    if (_hub.CutsOff) throw new IOException("the connection is gone");
                }
                return Read(to.Span);
            }
        }
    }

    public sealed partial class OverlayWindow
    {
        /// <summary>The module alone: versions, the answer of GitHub, the download, what is kept.</summary>
        static async Task UpdateServiceChecks(Action<string, bool> check)
        {
            Version V(string s) => UpdateService.Parse(s);
            check("update: versions of three and four numbers compare", V("0.1.7") > V("0.1.6.5") && V("v0.1.6.5") == V("0.1.6.5") && V("0.1.6") == V("0.1.6.0") && V("0.1.10") > V("0.1.9.9") && V("0.1.6.4") < V("0.1.6.5") && V("1.0.0") > V("0.99.99.99"));
            check("update: anything else is no version", new[] { null, "", "0.1", "0.1.7-beta", "0.1.7.1.1", "latest", "0.1.x", " 0.1.7", "0.1.99999999999" }.All(s => V(s) == null));
            check("update: the version is written as it was given", UpdateService.Short(V("0.1.7")) == "0.1.7" && UpdateService.Short(V("0.1.6.5")) == "0.1.6.5");

            var hub = new FakeGitHub();
            check("update: the answer of GitHub is read", UpdateService.Read(hub.Json()) is Release { Name: "0.1.7", Megabytes: 3 });
            bool None(Action<FakeGitHub> spoil) { var h = new FakeGitHub(); spoil(h); return UpdateService.Read(h.Json()) == null; }
            check("update: without a SHA-256 there is no update", None(h => h.Digest = "") && None(h => h.Digest = "md5:12") && None(h => h.Digest = "sha256:12"));
            check("update: nor from another address or without HTTPS", None(h => h.Url = "http://github.com/" + UpdateService.Repository + "/releases/download/v0.1.7/a.exe") && None(h => h.Url = "https://example.com/a.exe")
                && None(h => h.Url = "https://github.com/someone/else/releases/download/v0.1.7/a.exe") && None(h => h.Url = "https://github.com.example.com/" + UpdateService.Repository + "/releases/download/a.exe"));
            check("update: nor a draft, a trial version or the installer of another version", None(h => h.Extra = "\"draft\":true,") && None(h => h.Extra = "\"prerelease\":true,") && None(h => h.Name = "Hubby-0.1.8-x64-setup.exe") && None(h => h.Name = "other.exe"));

            int Files(string f) => Directory.Exists(Path.Combine(f, "load")) ? Directory.GetFiles(Path.Combine(f, "load")).Length : 0;
            foreach (var (tag, offered) in new[] { ("v0.1.7", true), ("0.1.6.6", true), ("v0.1.6.5", false), ("v0.1.6", false), ("v0.1.5", false) })
            {
                var u = TestUpdates(new FakeGitHub { Tag = tag }, NewTestFolder());
                await u.Check();
                check($"update: {tag} is {(offered ? "" : "not ")}offered to 0.1.6.5", (u.Step == UpdateStep.Offered) == offered && u.Checked != null);
            }

            foreach (var (from, to, offered) in new[] { ("0.1.7", "v0.1.8", true), ("0.1.7.1", "v0.1.8", true), ("0.1.8", "v0.1.8", false), ("0.1.8", "v0.1.7.1", false) })
            {
                var u = TestUpdates(new FakeGitHub { Tag = to }, NewTestFolder(), V(from));
                await u.Check();
                check($"update: {to} is {(offered ? "" : "not ")}offered to {from}", (u.Step == UpdateStep.Offered) == offered && u.Checked != null);
            }

            // no network, nothing published
            hub = new FakeGitHub { Offline = true };
            var s = TestUpdates(hub, NewTestFolder());
            await s.Check();
            check("update: without a network nothing is shown", s.Step == UpdateStep.None && s.Checked == null);
            hub.Offline = false; hub.Empty = true; await s.Check();
            check("update: a repository without releases is no failure", s.Step == UpdateStep.None && s.Checked != null && !s.Due);

            // when it asks: a clock of its own, and an answer that came or did not
            var clock = new DateTime(2026, 1, 2, 3, 4, 5);
            UpdateService Clocked(FakeGitHub h) { var u = TestUpdates(h, NewTestFolder()); u.Now = () => clock; return u; }
            bool After(TimeSpan wait, Func<bool> due) { clock += wait - TimeSpan.FromSeconds(1); bool early = due(); clock += TimeSpan.FromSeconds(1); return !early && due(); }
            TimeSpan Min(double n) => TimeSpan.FromMinutes(n);
            hub = new FakeGitHub(); s = Clocked(hub);
            check("update: a start always asks, also with a fresh answer from the last run", s.Due && s.DueInSettings);
            await s.Check();
            check("update: every four hours", !s.Due && After(Min(240), () => s.Due));
            hub = new FakeGitHub { Offline = true }; s = Clocked(hub); var waits = new List<bool>();
            foreach (double n in new[] { 1, 5, 60, 60 }) { await s.Check(); waits.Add(After(Min(n), () => s.Due)); }
            check("update: without an answer again after a minute, five, then every hour " + string.Join(" ", waits), waits.All(w => w));
            hub.Offline = false; await s.Check(); bool calm = After(Min(240), () => s.Due);
            hub.Offline = true; await s.Check();
            check("update: an answer starts the waits anew", calm && After(Min(1), () => s.Due));
            hub = new FakeGitHub(); s = Clocked(hub); await s.Check();
            bool five = After(Min(5), () => s.DueInSettings); hub.Offline = true; await s.Check();
            check("update: the settings ask five minutes after an answer, a minute after none", five && After(Min(1), () => s.DueInSettings));
            hub.Offline = false; await s.Check(); clock += Min(10); bool before = s.Due; s.Woke();
            check("update: after sleep it asks at once", !before && s.Due);
            await s.Check(); s.Woke();
            check("update: but not twice for one awakening", !s.Due);
            hub.Offline = true; clock += Min(240); await s.Check(); clock += Min(5); await s.Check(); s.Woke(); await s.Check();
            check("update: after sleep the waits start anew", After(Min(1), () => s.Due));
            clock -= Min(600);
            check("update: a clock that was set back does not stop it", s.Due && s.DueInSettings);
            hub = new FakeGitHub { Hold = new TaskCompletionSource() }; s = Clocked(hub);
            var one = s.Check(); var two = s.Check(); bool single = hub.Tried == 1 && !s.Due && !s.DueInSettings; hub.Hold.SetResult(); await one; await two;
            check("update: one question at a time", single && hub.Tried == 1 && s.Step == UpdateStep.Offered);
            hub = new FakeGitHub(); s = Clocked(hub); s.On = false; bool silent = true;
            for (int i = 0; i < 4; i++) { silent &= !s.Due && !s.DueInSettings; s.Woke(); silent &= !s.Due && !s.DueInSettings; await s.Check(); clock += Min(300); }
            check("update: switched off nothing asks, however long, not after sleep either", silent && hub.Tried == 0);

            // switched off
            hub = new FakeGitHub(); s = TestUpdates(hub, NewTestFolder()); s.On = false; await s.Check();
            check("update: switched off it does not ask", hub.Asked == 0 && !s.Due && s.Step == UpdateStep.None);
            s.On = true; await s.Check(); bool came = s.Step == UpdateStep.Offered; s.On = false;
            check("update: switching off takes the offer away", came && s.Step == UpdateStep.None && s.Release == null);

            await UpdateListChecks(check);

            // another sum, a file cut short, too long, a broken connection: nothing is started, nothing stays
            foreach (var (what, spoil) in new (string, Action<FakeGitHub>)[]
            {
                ("another content", h => { h.Sent = (byte[])h.File.Clone(); h.Sent[77]++; }), ("a file cut short", h => h.Sent = h.File.Take(1 << 20).ToArray()),
                ("a longer file", h => h.Sent = h.File.Concat(new byte[9]).ToArray()), ("a broken connection", h => h.CutsOff = true), ("no network", h => h.Offline = true),
            })
            {
                string f = NewTestFolder(); hub = new FakeGitHub(); s = TestUpdates(hub, f); int starts = 0, quits = 0;
                s.Launch = _ => { starts++; return true; }; s.Quit += () => quits++;
                await s.Check(); spoil(hub); await s.Install();
                bool refused = s.Step == UpdateStep.NotLoaded && starts == 0 && quits == 0 && Files(f) == 0;
                hub.Sent = null; hub.CutsOff = hub.Offline = false; await s.Install();
                check($"update: {what}: deleted and not started, a second try works", refused && s.Step == UpdateStep.Installing && starts == 1 && quits == 1);
            }

            // the whole way, with a fake installer
            string dir = NewTestFolder(); hub = new FakeGitHub(); s = TestUpdates(hub, dir);
            string started = null; bool same = false; int left = 0; var steps = new List<UpdateStep>();
            s.Launch = file => { started = file; using var read = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); same = SHA256.HashData(read).SequenceEqual(SHA256.HashData(hub.File)); return true; };
            s.Quit += () => left++; s.Changed += () => { if (steps.LastOrDefault() != s.Step) steps.Add(s.Step); };
            await s.Check();
            check("update: nothing is downloaded before the button is pressed", hub.Loads == 0 && started == null);
            await s.Install();
            check("update: downloaded, compared, started, then the program closes", steps.SequenceEqual(new[] { UpdateStep.Offered, UpdateStep.Loading, UpdateStep.Installing }) && same && left == 1 && Path.GetFileName(started) == "Hubby-0.1.7-x64-setup.exe");
            check("update: the installer runs without a window and knows what to open again", UpdateService.Arguments(@"C:\a b\Hubby.exe").SequenceEqual(new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", @"/HUBBYUPDATE=C:\a b\Hubby.exe" }));
            var next = TestUpdates(hub, dir, new Version(0, 1, 7));
            check("update: the new version knows it is new, the installer is deleted", next.JustUpdated && Files(dir) == 0);
            next.Greeted();
            check("update: and says so once", !TestUpdates(hub, dir, new Version(0, 1, 7)).JustUpdated);
            s = TestUpdates(hub, dir = NewTestFolder()); await s.Check(); s.Launch = _ => true; await s.Install();
            next = TestUpdates(hub, dir); await next.Check();
            check("update: if the old version starts again, the update is offered again", !next.JustUpdated && next.Step == UpdateStep.Offered);
            s = TestUpdates(hub, dir = NewTestFolder()); await s.Check(); await s.Install();
            check("update: an installer that does not start leaves the program running", s.Step == UpdateStep.NotInstalled && Files(dir) == 0 && !TestUpdates(hub, dir).JustUpdated);
            check("update: every request goes over HTTPS, without a token and without a name", hub.Bad.Count == 0);

            s = TestUpdates(hub, dir = NewTestFolder()); await s.Check(); bool fresh = s.Untold; s.Tell();
            next = TestUpdates(hub, dir); await next.Check(); bool again = next.Untold;
            hub.Tag = "v0.1.8"; await next.Check();
            check("update: a version is told about once, also after a restart; the next one again", fresh && !again && next.Untold);
            File.WriteAllText(Path.Combine(dir, "update.json"), "{ broken");
            check("update: a damaged file does no harm", !TestUpdates(hub, dir).JustUpdated);
            check("update: on from the start, also in older settings", AppSettings.Parse("{}", out _).CheckUpdates && !AppSettings.Parse("{\"CheckUpdates\":false}", out _).CheckUpdates);
        }

        /// <summary>The drop, the dot and the frame. The panel is folded at the beginning and at the end.</summary>
        async Task UpdateWindowChecks(Action<string, bool> check, Action<int> run, Action<Point> click)
        {
            static bool Near(double a, double b, double e = 0.6) => Math.Abs(a - b) < e;
            async Task Until(Func<bool> done) { for (int i = 0; i < 400 && !done(); i++) await Task.Delay(10); }
            string dir = NewTestFolder();
            var was = _update; double height = _testH ?? 800;
            _testH = 1000; Placement(); _testCovered = true;
            var hub = new FakeGitHub(); UseUpdates(TestUpdates(hub, dir)); int left = 0; void Left() => left++; Quit += Left;
            try
            {
                await _update.Check(); run(120);
                check("update: no drop over a game or a film", !_dropOut && _update.Untold);
                _testCovered = false; TellUpdate(); run(120); UpdateLayout();
                check("update: a drop at the edge", _dropOut && _dropName.Text == "Hubby 0.1.7" && _dropWhat.Text == "Доступно обновление" && Near(_colW.Value, _dropW, 0.1));
                check("update: it folds after three seconds", _dropTimer.Interval == TimeSpan.FromSeconds(3) && _dropTimer.IsEnabled);
                var uneven = new List<string>();
                foreach (var (tongue, atLeft) in from l in Loc.Languages from e in new[] { false, true } select (l.code, e))
                {
                    _settings.LeftEdge = atLeft; Placement(); SetLanguage(tongue); OpenDrop(_dropNews); run(120); UpdateLayout();
                    // the outlines of the letters and of the sign, where the layout has put them
                    Rect Drawn(FrameworkElement v, double from, double to) => v.TransformToAncestor(_drop).TransformBounds(new Rect(from, 0, to - from, 1));
                    Rect Letters(TextBlock t)
                    {
                        var (from, to, width) = LineInk(t);
                        return Loc.Rtl && t.FlowDirection == FlowDirection.LeftToRight ? Drawn(t, width - to, width - from) : Drawn(t, from, to);
                    }
                    var ink = (VectorIcon)_dropIcon.Children[0];
                    Rect a = Drawn(ink, ink.Ink.Left, ink.Ink.Right), b = Rect.Union(Letters(_dropName), Letters(_dropWhat));
                    double atRound = Math.Min(a.Left, b.Left), atScreen = _dropW - Math.Max(a.Right, b.Right), between = Math.Max(a.Left, b.Left) - Math.Min(a.Right, b.Right);
                    if (!Near(atRound, 24, 0.6) || !Near(between, 16, 0.6) || !Near(atScreen, 14, 0.6)) uneven.Add($"{tongue} {(atLeft ? "left" : "right")} {atRound:0.0} {between:0.0} {atScreen:0.0}");
                }
                check("update: the drop, every language and both edges: 24 at the round end, 16 between, 14 at the screen " + string.Join(", ", uneven), uneven.Count == 0);
                _settings.LeftEdge = false; Placement(); SetLanguage("ru"); run(60);
                ShowPanel(); run(200);
                check("update: the panel opens: the drop does not go on at the devices button", _told == null && !_drop.IsVisible);
                check("update: a blue dot on the ring of the gear, the ring is cut around it", _updateDot.IsVisible && ((SolidColorBrush)_updateDot.Fill).Color == Theme.Accent.Color && _updateDot.Width == 10 && _gearBase.Clip == LowCut && _dotSize == 1);
                Collapse(); run(300); TellUpdate(); run(60);
                check("update: the drop comes once for a version", !_dropOut);

                await UpdatePageChecks(check, run, click, hub, Until);
                check("update: it is installed and Hubby closes", left == 1);

                Point Middle(FrameworkElement el) { UpdateLayout(); return el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), _root); }
                // off, on, and the first start of the new version
                UseUpdates(TestUpdates(hub, dir = NewTestFolder())); await _update.Check(); run(100);
                OpenPanel(Big.None); run(200); _update.Postpone(); OpenPanel(Big.Settings); run(200);
                OpenSection(_updatePage, false); run(5); double tall = PanelNeeds; SwitchUpdates(false); run(100);
                check("update: switched off, the offer leaves, the window stays", _updateButton.IsVisible && _updateButton.Word == "Проверить" && !_updateButton.Main && _updateWhat.Text.StartsWith("Проверено в ") && tall == PanelNeeds && !_settings.CheckUpdates && !_updateFeet.IsHitTestVisible && !_sectionDot.IsVisible);
                int asked = hub.Asked; SwitchUpdates(true); await Until(() => hub.Asked > asked && HasUpdate); run(100);
                check("update: switched on it asks at once", !_updateButton.IsVisible && _goButton.IsVisible && _sectionDot.IsVisible && _page == _updatePage && _settings.CheckUpdates); OpenSection(_playerPage, false);
                OpenPanel(Big.None); Collapse(); run(300);
                Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "update.json"), "{\"Installing\":\"0.1.7\"}");
                UseUpdates(TestUpdates(hub, dir, new Version(0, 1, 7))); TellUpdate(); run(120);
                bool greeted = _dropOut && _dropName.Text == "Hubby 0.1.7" && _dropWhat.Text == "Обновлено" && ((VectorIcon)_dropIcon.Children[0]).Kind == IconKind.Check;
                FoldDrop(); run(300); TellUpdate(); run(30);
                check("update: after it a drop with a check mark, once, and no dot", greeted && !_dropOut && !_updateDot.IsVisible);

                // a version that comes out while Hubby runs
                var hour = new DateTime(2026, 1, 2, 3, 4, 5);
                double Y(FrameworkElement el) => el.TranslatePoint(new Point(), _root).Y;
                string Places() => $"{Y(_title):0.0} " + string.Join(" ", _sections.Select(s => (FrameworkElement)s.Row).Concat(((StackPanel)ScrollOf(_playerPage).Content).Children.OfType<FrameworkElement>()).Select(c => $"{Y(c):0.0}+{c.ActualHeight:0.0}")) + $" {_cardTop.Value:0.0} {_cardBottom.Value:0.0}";
                hub = new FakeGitHub { Tag = "v0.1.6.5" }; var late = TestUpdates(hub, NewTestFolder()); late.Now = () => hour; UseUpdates(late);
                await LookForUpdates();
                check("update: the first look comes three seconds after the start", FirstLook == TimeSpan.FromSeconds(3) && hub.Tried == 1 && !HasUpdate);
                await LookForUpdates();
                ShowPanel(); run(200); OpenPanel(Big.Settings); run(300); bool dotless = !_sectionDot.IsVisible;
                check("update: the settings do not ask while the answer is fresh", hub.Tried == 1);
                OpenPanel(Big.None); run(300);
                hub.Tag = "v0.1.7"; hour = hour.AddMinutes(6); hub.Hold = new TaskCompletionSource();
                OpenPanel(Big.Settings); run(300); UpdateLayout();
                bool waiting = hub.Tried == 2 && _updateWhat.Text == "Проверяю" && !_updateButton.Usable; string before = Places();
                hub.Hold.SetResult(); hub.Hold = null; await Until(() => HasUpdate);
                var moved = new List<string>();
                for (int i = 0; i < 40; i++) { Frame(1 / 60.0); UpdateLayout(); string now = Places(); if (now != before) moved.Add($"{i}: {now}"); }
                check("update: opening the settings finds a version that came out after the start", waiting && dotless && _updateName.Text == "Hubby 0.1.7" && _sectionDot.IsVisible && _page == _playerPage && !_update.Untold);
                check($"update: nothing in the open settings moves when it comes, frame by frame ({before}) " + string.Join(", ", moved.Take(2)), moved.Count == 0 && _sideView.ScrollableHeight < 0.5 && hub.Tried == 2);
                OpenPanel(Big.None); Collapse(); run(300); TellUpdate(); run(60);
                check("update: seen in the settings, it needs no drop", !_dropOut);
                hub.Tag = "v0.1.8"; hour = hour.AddMinutes(20); await WakeUpdates(); run(120);
                check("update: after sleep the next version comes with its drop", hub.Tried == 3 && _dropOut && _dropName.Text == "Hubby 0.1.8");
                FoldDrop(); run(300); hour = hour.AddHours(5); await LookForUpdates(); run(60);
                check("update: a later look at the same version brings no drop", hub.Tried == 4 && !_dropOut);
                SwitchUpdates(false); hour = hour.AddHours(9);
                await LookForUpdates(); await WakeUpdates(); ShowPanel(); run(200); OpenPanel(Big.Settings); OpenSection(_updatePage, false); run(200);
                check("update: switched off neither the clock, sleep nor the settings ask", hub.Tried == 4 && _updateButton.Word == "Проверить");
                click(Middle(_updateButton)); await Until(() => HasUpdate); run(5);
                check("update: but the button asks, and what it finds stays", hub.Tried == 5 && _updateName.Text == "Hubby 0.1.8" && _goButton.IsVisible && !_settings.CheckUpdates);
                OpenPanel(Big.None); Collapse(); run(300);
            }
            finally
            {
                hub.Gate?.TrySetResult(); Quit -= Left; _testCovered = null; _settings.CheckUpdates = true; UseUpdates(was); ShowUpdate(); SetLanguage("ru");
                FoldDrop(); Collapse(); _testH = height; Placement(); run(300);
            }
        }

        /// <summary>--snapshot …\\update-test: only the checks of the update, in some seconds.</summary>
        async Task UpdateTest(string dir)
        {
            var log = new List<string>(); var at = new Point(-100, -100);
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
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
            try { await UpdateServiceChecks(Check); await UpdateWindowChecks(Check, Run, Click); }
            catch (Exception ex) { Check("exception: " + ex, false); }
            foreach (string name in new[] { "CHANGELOG.ru.md", "CHANGELOG.md" }.Where(n => File.Exists(Path.Combine(dir, n))))   // the real list, before a release: how it will be read
                foreach (var v in Changelog.Read(File.ReadAllText(Path.Combine(dir, name)), new Version(0, 1, 6, 5), new Version(99, 0, 0, 0)))
                    log.Add($"ok   {name} {UpdateService.Short(v.Version)}: " + string.Join("; ", v.Parts.Select(p => $"{p.Title} {p.Items.Count}{(p.Note != null ? " + " + p.Note : "")}")));
            File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
        }

        /// <summary>The list of changes, the button that asks, "Позже" and "Отменить", in the module alone.</summary>
        static async Task UpdateListChecks(Action<string, bool> check)
        {
            Version V(string s) => UpdateService.Parse(s);
            string Told(IEnumerable<ChangesOf> all) => string.Join(" / ", all.Select(v => UpdateService.Short(v.Version) + ": " + string.Join("; ", v.Parts.Select(p => $"{p.Title}={string.Join("|", p.Items)}{(p.Note != null ? "~" + p.Note : "")}"))));
            string file = "# What\n\n[Русский](x.md)\n\n## 0.1.8\r\n### New\r\n- a `b` **c**\r\n  goes on\r\n* d\r\n### Empty\r\n### Fixed\r\n- e\r\n\r\nGo back first.\r\n\r\n## 0.1.7\n- f\n\n## 0.1.6.5\n- g\n## later\n- h\n";
            string both = Told(Changelog.Read(file, V("0.1.6.5"), V("0.1.8")));
            check("list: blocks, items, words under them, versions from the newest " + both, both == "0.1.8: New=a b c goes on|d; Fixed=e~Go back first. / 0.1.7: =f");
            check("list: only what is newer than this version and no newer than the release", Told(Changelog.Read(file, V("0.1.7"), V("0.1.8"))).StartsWith("0.1.8") && Changelog.Read(file, V("0.1.7"), V("0.1.8")).Count == 1 && Told(Changelog.Read(file, V("0.1.6.5"), V("0.1.7"))) == "0.1.7: =f");
            string turned = Told(Changelog.Read("## 0.1.6.6\n- a\n## 0.1.8\n- b\n## 0.1.7\n- c", V("0.1.6.5"), V("0.1.8")));
            check("list: a file in another order is put in order " + turned, turned == "0.1.8: =b / 0.1.7: =c / 0.1.6.6: =a");
            var foul = Changelog.Read("## 0.1.7\n- [press](http://evil.example/x) <b onclick=1>me</b> https://evil.example now\n- \u202Eabc\u0007\u200Bd\n- ![p](http://evil.example/p.png)\n- " + new string('x', 5000) + "\n<!-- hidden\n- secret -->\n" + string.Concat(Enumerable.Repeat("- y\n", 2000)), V("0.1.6.5"), V("0.1.7"))[0].Parts[0].Items;
            check($"list: addresses, tags and hidden signs are taken out, everything has a limit ({foul[0]}, {foul[1]}, {foul[2].Length}, {foul.Count})", foul[0] == "press me now" && foul[1] == "abcd" && foul[2].Length <= 601 && foul.Count <= 300 && !foul.Any(t => t.Contains("evil") || t.Contains("secret")));
            check("list: nothing usable gives an empty list", new[] { null, "", "just words", "## \n###\n- ", "{\"a\":1}", "\0\u0001", new string('#', 300000) }.All(t => Changelog.Read(t, V("0.1"), V("9.9.9")).Count == 0 && t != "x"));

            async Task<UpdateService> Asked(FakeGitHub h, bool ru) { var u = TestUpdates(h, NewTestFolder()); await u.Check(); await u.LookUpChanges(ru); return u; }
            var hub = new FakeGitHub(); var s = await Asked(hub, true);
            check("list: the Russian file at the tag of the release " + hub.ListAt, hub.ListAt == $"https://api.github.com/repos/{UpdateService.Repository}/contents/CHANGELOG.ru.md?ref=v0.1.7 application/vnd.github.raw+json" && s.Changes.Count == 2 && s.Changes[0].Parts[0].Title == "Новое" && s.Changes[0].Parts[^1].Note == "Настройки останутся.");
            await s.LookUpChanges(true); await s.Check(); await s.LookUpChanges(true); bool once = hub.Listed == 1; await s.LookUpChanges(false);
            check("list: asked for once, and again in another language", once && hub.Listed == 2 && hub.ListAt.Contains("/CHANGELOG.md?ref=v0.1.7") && s.Changes[0].Parts[0].Title == "New" && hub.Bad.Count == 0);
            string body = "\"body\":\"## Changes\\r\\n- one\\r\\n- two\",";
            foreach (var (what, spoil) in new (string, Action<FakeGitHub>)[] { ("missing", h => h.Ru = null), ("broken", h => h.Ru = "\u0001<html>"), ("about other versions", h => h.Ru = "## 0.1.2\n- x"), ("too long", h => h.Ru = "## 0.1.7\n- x\n" + new string('z', 300 << 10)), ("out of reach", h => h.ListOffline = true) })
            {
                hub = new FakeGitHub { Extra = body }; spoil(hub); s = await Asked(hub, true); string fromBody = Told(s.Changes);
                hub = new FakeGitHub(); spoil(hub); var bare = await Asked(hub, true); int starts = 0; bare.Launch = _ => { starts++; return true; }; await bare.Install();
                check($"list: a file that is {what}: the words of the release, without them none, and it installs all the same ({fromBody})", fromBody == "0.1.7: Changes=one|two" && bare.Changes.Count == 0 && starts == 1);
            }
            var clock = new DateTime(2026, 1, 2, 3, 4, 5);
            hub = new FakeGitHub { ListOffline = true }; s = TestUpdates(hub, NewTestFolder()); s.Now = () => clock; await s.Check(); await s.LookUpChanges(true); await s.LookUpChanges(true); bool waits = hub.Listed == 1;
            hub.ListOffline = false; clock = clock.AddMinutes(1); await s.LookUpChanges(true);
            check("list: without a network it is asked for again after a minute", waits && hub.Listed == 2 && s.Changes.Count == 2);
            hub = new FakeGitHub { ListHold = new TaskCompletionSource() }; s = TestUpdates(hub, NewTestFolder()); await s.Check(); var first = s.LookUpChanges(true); var second = s.LookUpChanges(false); hub.ListHold.SetResult(); await first; await second;
            check("list: the language changed meanwhile: the last one counts", s.Changes[0].Parts[0].Title == "New");

            // the button
            hub = new FakeGitHub { Tag = "v0.1.6.5" }; s = TestUpdates(hub, NewTestFolder()); s.Now = () => clock; s.On = false;
            await s.Check(byHand: true); bool latest = hub.Tried == 1 && s.UpToDate && !s.CanAsk; for (int i = 0; i < 9; i++) await s.Check(byHand: true);
            bool rests = hub.Tried == 1; clock += s.Rest; hub.Tag = "v0.1.7"; bool can = s.CanAsk; await s.Check(byHand: true);
            check("ask: the button works with the switch off, not many times in a row", latest && rests && can && hub.Tried == 2 && s.Step == UpdateStep.Offered && !s.UpToDate);
            clock = clock.AddHours(9); await s.Check(); s.On = true; s.On = false;
            check("ask: what it found stays, and nothing asks by itself", hub.Tried == 2 && s.Release?.Name == "0.1.7" && !s.Due);
            hub.Offline = true; s = TestUpdates(hub, NewTestFolder()); await s.Check(byHand: true); bool failed = s.Failed && !s.UpToDate && s.Checked == null; hub.Offline = false; s.Rest = TimeSpan.Zero; await s.Check(byHand: true);
            check("ask: without a network it says so, until the next answer", failed && !s.Failed);
            hub = new FakeGitHub { Hold = new TaskCompletionSource() }; s = TestUpdates(hub, NewTestFolder()); var own = s.Check(); bool asking = s.Asking; s.On = false; var pressed = s.Check(byHand: true); hub.Hold.SetResult(); await own; await pressed;
            check("ask: pressed while a question is on its way, its answer counts", asking && !s.Asking && hub.Tried == 1 && s.Step == UpdateStep.Offered);
            s = TestUpdates(new FakeGitHub { Tag = "v0.1.6.5" }, NewTestFolder()); s.Seen = TimeSpan.FromMilliseconds(120); var since = System.Diagnostics.Stopwatch.StartNew(); await s.Check(byHand: true);
            check("ask: \"Проверяю\" does not only flash", since.ElapsedMilliseconds >= 110);

            // later
            string dir = NewTestFolder(); hub = new FakeGitHub(); s = TestUpdates(hub, dir); await s.Check(); bool at = s.Postponed; s.Postpone();
            var next = TestUpdates(hub, dir); await next.Check(); bool kept = next.Postponed; hub.Tag = "v0.1.8"; await next.Check();
            check("later: kept for this version, also after a restart, and not for the next one", !at && s.Postponed && kept && !next.Postponed && File.ReadAllText(Path.Combine(dir, "update.json")).Contains("\"Later\":\"0.1.7\""));

            // cancelled
            dir = NewTestFolder(); hub = new FakeGitHub { Gate = new TaskCompletionSource() }; s = TestUpdates(hub, dir); int ran = 0; s.Launch = _ => { ran++; return true; };
            await s.Check(); var load = s.Install(); for (int i = 0; i < 300 && s.Loaded == 0; i++) await Task.Delay(10);
            bool some = s.Loaded > 0 && Directory.GetFiles(Path.Combine(dir, "load")).Length == 1; s.Cancel(); await load;
            check("cancel: the file is deleted, the version is offered again, nothing starts", some && s.Step == UpdateStep.Offered && s.Loaded == 0 && ran == 0 && Directory.GetFiles(Path.Combine(dir, "load")).Length == 0);
            hub.Gate = null; s.Cancel(); await s.Install();
            check("cancel: and it can be downloaded after all", s.Step == UpdateStep.Installing && ran == 1);
        }

        /// <summary>The section with the list and its buttons, and the dot in the column. Begins folded and ends with the installer started and the settings open.</summary>
        async Task UpdatePageChecks(Action<string, bool> check, Action<int> run, Action<Point> click, FakeGitHub hub, Func<Func<bool>, Task> until)
        {
            static bool Near(double a, double b, double e = 0.6) => Math.Abs(a - b) < e;
            Rect At(FrameworkElement el) => el.TransformToAncestor(_root).TransformBounds(new Rect(el.RenderSize));
            Point Mid(FrameworkElement el) { UpdateLayout(); var b = At(el); return new Point(b.X + b.Width / 2, b.Y + b.Height / 2); }
            static IEnumerable<T> Of<T>(DependencyObject d) where T : DependencyObject => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(i => VisualTreeHelper.GetChild(d, i)).SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(Of<T>(c)));
            async Task Slid() { await Task.Delay(SectionMs); run(5); UpdateLayout(); }

            OpenSection(_playerPage, false);
            // the drop is there: a click on it goes straight to the version
            UseUpdates(TestUpdates(hub, NewTestFolder())); await _update.Check(); run(120); UpdateLayout();
            bool dropped = _dropOut; var narrow = new List<string>();
            click(new Point(Edge - _dropW + 20, _colCY.Value)); run(300); UpdateLayout();
            check("page: a click on the drop opens the version itself", dropped && _big == Big.Settings && _page == _updatePage);
            OpenPanel(Big.None); Collapse(); run(300);
            ShowNews(new News(new UpdateNews("0.1.7", false), IconKind.Download, "Hubby 0.1.7", "x", "x", false, false, null)); run(120); FoldDrop();
            for (int i = 0; i < 90; i++) { Frame(1 / 60.0); double beyond = Canvas.GetLeft(_light) + HandleLight.W - Edge; if (beyond > 0.01) narrow.Add($"{i}: {HandleW - 2 * beyond:0.0}"); }
            check("drop: folding, the handle never gets narrower than 6 " + string.Join(" ", narrow.Take(4)), narrow.Count == 0 && _light.Visibility == Visibility.Visible);
            run(200);

            ShowPanel(); run(200); OpenPanel(Big.Settings); await until(() => _update.Changes != null); run(300); UpdateLayout();
            check("page: with a new version the settings open on it", _page == _updatePage && _title.Text == "Обновления" && _updateName.Text == "Hubby 0.1.7" && _updateWhat.Text == "Сейчас 0.1.6.5, скачать 3 МБ" && !_updateButton.IsVisible && _updateFeet.IsVisible && _updateFeet.Opacity == 1 && !_updateDot.IsVisible);
            var frame = (Border)((Grid)((Border)_updatePage).Child).Children[0]; var list = At(_changesView);
            var dot = At(_sectionDot); var dotRow = At(_sections[0].Row);
            check($"column: a blue dot of 8 at the end of the row, 12 from its edge ({dotRow.Right - dot.Right:0.0})", _sectionDot.IsVisible && _sectionDot.Fill == Theme.Accent && dot.Width == 8 && Near(dotRow.Right - dot.Right, 12, 0.1) && Near(dot.Top + dot.Bottom, dotRow.Top + dotRow.Bottom, 0.2) && At(_sections[0].Word).Right <= dot.Left - 7.9 && Access.Of(_sections[0].Row).Name() == "Обновления, Доступно обновление, выбрано");
            check($"page: the frame of 63 and a row of 44, the list 8 under it, 16 over the buttons' line, as wide as every frame ({frame.ActualHeight}, {list.Top - At(frame).Bottom:0.0}, {At(_updateFeet).Top - list.Bottom:0.0})", frame.ActualHeight == 108 && Near(list.Top - At(frame).Bottom, 8, 0.1) && Near(At(_updateFeet).Top - list.Bottom, 16, 0.1) && list.Left == At(frame).Left && list.Width == At(frame).Width && Near(list.Width, SectionW));
            check("page: the button in one line with the round one, in line with the frames, 10 between them", Near(Mid(_goButton).Y, Mid(_gear).Y, 0.1) && Near(At(_goButton).Left, list.Left, 0.1) && Near(At(_laterButton).Left - At(_goButton).Right, 10, 0.1));
            string Heads() => string.Join(", ", _changesHost.Children.OfType<StackPanel>().Select(h => string.Join(" ", h.Children.OfType<TextBlock>().Select(t => t.Text))));
            check("list: headings in the order of the file with the number of items, an empty block is left out: " + Heads(), Heads() == "Hubby 0.1.7, Новое 7, Изменилось 6, Исправлено 4, Hubby 0.1.6.6");
            var frames = _changesHost.Children.OfType<Border>().Where(b => b.Child is StackPanel).ToList(); var rows = Of<ABorder>(_changesHost).ToList();
            check($"list: every block in a frame of its own, 16 to the words, the text of a row, lines between ({rows.Count})", frames.Count == 4 && rows.Count == 19 && frames.All(b => b.CornerRadius.TopLeft == 14 && b.Background == Theme.Cell && ((StackPanel)b.Child).Children.Count == 2 * ((StackPanel)b.Child).Children.OfType<ABorder>().Count() - 1)
                  && rows.All(r => r.Child is TextBlock { FontSize: Ui.FsBody, TextWrapping: TextWrapping.Wrap } t && Near(t.TranslatePoint(new Point(), r).X, 16, 0.1) && t.Inlines.All(x => x is System.Windows.Documents.Run) && !t.Text.Contains('`') && !t.Text.Contains('*')) && rows.Min(r => r.ActualHeight) == 44 && rows.Max(r => r.ActualHeight) > 60);
            var gaps = new List<string>(); FrameworkElement above = null;
            foreach (var part in _changesHost.Children.OfType<FrameworkElement>().Where(p => p is not Border { Child: null }))
            {
                double top = At(part).Top, over = above == null ? top - At(frame).Bottom : top - At(above).Bottom, want = part is StackPanel ? above is StackPanel ? 8 : 24 : part is TextBlock ? 5 : 8;
                if (!Near(over, want, 0.1)) gaps.Add($"{part.GetType().Name} {over:0.0}"); above = part;
            }
            check("list: 24 over the title of a block, 8 under it, 5 to the words under a frame " + string.Join(", ", gaps), gaps.Count == 0);
            var titles = _changesHost.Children.OfType<StackPanel>().Select(h => (TextBlock)h.Children[0]).ToList();
            check("list: the titles of blocks 15 Medium, the version over them bold, the number grey", titles.All(t => t.FontSize == 15 && t.Foreground == Theme.Text && t.FontWeight == (t.Text.StartsWith("Hubby") ? FontWeights.Bold : FontWeights.Medium) && Near(At(t).Left, At(_updateName).Left, 0.1)) && _changesHost.Children.OfType<StackPanel>().Where(h => h.Children.Count > 1).All(h => ((TextBlock)h.Children[1]).Foreground == Theme.Value));
            check("list: the words under the last block are a caption", _changesHost.Children.OfType<TextBlock>().Single() is { Text: "Настройки останутся.", FontSize: Ui.FsFootnote } cap && cap.Foreground == Theme.Text2);
            bool Rounded() => _changesView.Clip is RectangleGeometry { RadiusX: 14, RadiusY: 14 } c && c.Rect == new Rect(_changesView.RenderSize);
            bool round = Rounded(); double shape = PanelNeeds;
            _changesView.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent }); UpdateLayout();
            bool wheel = _changesView.VerticalOffset == 48; _changesView.ScrollToBottom(); UpdateLayout();
            check("list: it scrolls inside corners of 14, without a bar, the frame and the buttons stay", round && Rounded() && wheel && _changesView.ScrollableHeight > 100 && !Of<System.Windows.Controls.Primitives.ScrollBar>(_changesView).Any(b => b.IsVisible) && Near(At(frames[^1]).Bottom, list.Bottom) && _goButton.IsVisible && PanelNeeds == shape);

            // the keyboard
            _changesView.ScrollToTop(); UpdateLayout(); var stops = Stops();
            check("page: after the column the keyboard begins at the button and walks through the switch and the list", stops.Take(11).SequenceEqual(_sections.Select(s => s.Row)) && stops[11] == _goButton && stops[12] == _laterButton && System.Windows.Automation.AutomationProperties.GetName(stops[13]) == "Проверять обновления" && stops.Skip(14).Take(19).SequenceEqual(rows));
            check("page: a screen reader hears the words", Access.Of(_goButton).Name() == "Обновить, Hubby 0.1.7" && Access.Of(rows[0]).Name() == ((TextBlock)rows[0].Child).Text);

            // later
            click(Mid(_laterButton)); await Slid();
            check("later: it leads to the section used last, the dot stays", _page == _playerPage && _title.Text == "Плеер" && !_updateFeet.IsVisible && _update.Postponed && _sectionDot.IsVisible);
            OpenPanel(Big.None); run(300); OpenPanel(Big.Settings); run(300);
            check("later: the settings open on the section used last again", _page == _playerPage && HasUpdate && _sectionDot.IsVisible);
            double colour = Theme.Contrast(Theme.BtnFg.Color, Theme.BtnBg.Color);
            click(Mid(_sections[0].Row)); await Slid();
            check("column: its row opens the version, the buttons are there", _page == _updatePage && _updateFeet.Opacity == 1 && _goButton.IsVisible && _laterButton.IsVisible);
            click(Mid(_sections[5].Row)); await Slid(); click(Mid(_sections[0].Row)); await Slid(); click(Mid(_laterButton)); await Slid();
            check("later: from there to the section before", _page == _themePage);
            hub.Tag = "v0.1.8"; await _update.Check(); await until(() => _update.Changes?[0].Version.Build == 8); OpenPanel(Big.None); run(300); OpenPanel(Big.Settings); run(300);
            check("later: for the next version the page comes again, with three versions " + Heads(), _page == _updatePage && _updateName.Text == "Hubby 0.1.8" && Heads().StartsWith("Hubby 0.1.8, Новое 2, Hubby 0.1.7, Новое 7"));
            click(Mid(_sections[8].Row)); await Slid(); OpenPanel(Big.None); run(300); OpenPanel(Big.Settings); run(300);
            check("later: by itself the page comes once for a version, also without the button", _page == _alertsPage && !_update.Postponed && _sectionDot.IsVisible);
            OpenSection(_updatePage, false); run(5);
            hub.Tag = "v0.1.7"; await _update.Check(); await until(() => _update.Changes?[0].Version.Build == 7);

            // one version alone needs no name; without a list there is a link
            hub.Ru = "## 0.1.7\n- a\n- b"; SetLanguage("en"); await until(() => _update.Changes != null && Heads().Contains("New")); bool english = Heads().Contains("New 7") && _title.Text == "Updates";
            SetLanguage("ru"); await until(() => _update.Changes?.Count == 1); run(5); UpdateLayout();
            check("list: in every language but Russian the English file; one version without blocks is one frame", english && Heads() == "" && _changesHost.Children.Count == 1 && Of<ABorder>(_changesHost).Count() == 2);
            hub.Ru = null; SetLanguage("en"); await until(() => _update.Changes != null && Heads() != ""); SetLanguage("ru"); await until(() => _update.Changes?.Count == 0); run(5);
            string gone = null; OpenWeb = l => gone = l; click(Mid(Of<ABorder>(_changesHost).Single()));
            check("list: without one a link to the release, and the button works " + gone, gone == "https://github.com/" + UpdateService.Repository + "/releases/tag/v0.1.7" && _goButton.Usable);
            hub.ListHold = new TaskCompletionSource(); SetLanguage("de"); run(5); bool says = _changesHost.Children.Count == 1 && _changesHost.Children[0] is TextBlock; hub.ListHold.SetResult(); hub.ListHold = null; await until(() => _update.Changes?.Count > 0);
            check("list: until it is there, a line says so", says && Heads().Contains("New 7"));

            // every language at both edges, every state; a screen of 1080 at 125 % with the taskbar of 44: 820
            hub.Ru = hub.En; _testH = 820; Placement(); run(200);
            var tight = new List<string>(); var places = new List<string>(); var long_ = new Release(new Version(0, 10, 17, 15), new Uri("https://github.com"), 153L << 20, "");
            void Fits(TextBlock t, string what) { double w = Ui.Wanted(new TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, Language = t.Language }).Width; if (w > t.ActualWidth + 0.5) tight.Add($"{Loc.Lang} {what} «{t.Text}» {w:0} in {t.ActualWidth:0}"); }
            foreach (var (l, atLeft) in from l in Loc.Languages from e in new[] { false, true } select (l.code, e))
            {
                _settings.LeftEdge = atLeft; Placement(); SetLanguage(l); await until(() => _update.Changes != null); run(60); UpdateLayout();
                string where = $"{l} {(atLeft ? "left" : "right")}";
                Rect feet = At(_updateFeet), back = At(_gear);   // _root itself is mirrored at the left edge, so this is one and the same for both
                double fromRound = feet.Left - (Edge - SettingsTotalW), toBack = back.Left - feet.Right;
                if (!Near(fromRound, 234, 0.1) || toBack < 15.9) places.Add($"{where} {fromRound:0.0} {toBack:0.0}");
                if (At(_goButton).Left < feet.Left - 0.1 || At(_laterButton).Right > feet.Right + 0.1 || At(_laterButton).Left < feet.Left - 0.1 || At(_goButton).Right > feet.Right + 0.1) places.Add(where + " buttons");
                bool Upright(FrameworkElement e) { var m = e.TransformToAncestor(this); double way = m.Transform(new Point(10, 0)).X - m.Transform(new Point(0, 0)).X; return way > 0 == (e.FlowDirection == FlowDirection.LeftToRight); }
                if (!Of<TextBlock>(_updatePage).Concat(Of<TextBlock>(_updateFeet)).Where(t => t.IsVisible).All(Upright)) places.Add(where + " mirrored letters");
                var item = Of<ABorder>(_changesHost).First(); var words = (TextBlock)item.Child; double fromLeft = words.TransformToAncestor(this).TransformBounds(new Rect(words.RenderSize)).Left - item.TransformToAncestor(this).TransformBounds(new Rect(item.RenderSize)).Left;
                if (!Near(fromLeft, 16, 0.1)) places.Add($"{where} item {fromLeft:0.0}");
                Fits(_updateName, "name"); _updateWhat.Text = SizeText("0.10.17.15", long_); UpdateLayout(); Fits(_updateWhat, "size"); if (atLeft) continue;
                foreach (var step in new[] { UpdateStep.NotLoaded, UpdateStep.NotInstalled }) { _updateWhat.Text = UpdateText(step, long_, 0); UpdateLayout(); Fits(_updateWhat, step.ToString()); }
                _goButton.Word = Loc.S("Повторить", "Try again"); UpdateLayout(); if (_goRow.DesiredSize.Width > feet.Width) tight.Add(l + " again");
                _goRow.Visibility = Visibility.Collapsed; _loadRow.Visibility = _stopButton.Visibility = _loadRail.Visibility = Visibility.Visible; _loadWhat.Text = UpdateText(UpdateStep.Loading, long_, 148L << 20); UpdateLayout();
                Fits(_loadWhat, "loading"); if (!Near(At(_stopButton).Width + Math.Abs(At(_loadWhat).Width) + 16, feet.Width, 1)) places.Add(where + " loading");
                _stopButton.Visibility = _loadRail.Visibility = Visibility.Collapsed; _loadWhat.Text = UpdateText(UpdateStep.Installing, long_, 0); UpdateLayout(); if (_loadWhat.ActualHeight > 37) tight.Add(l + " installing");
                ShowUpdate();
            }
            check("page: the buttons in line with the frames, 16 at least to the round one, letters upright, every language and both edges " + string.Join(", ", places.Take(6)), places.Count == 0);
            check("page: every state fits in every language " + string.Join(", ", tight), tight.Count == 0);
            tight.Clear(); var scrolls = new List<string>(); _settings.LeftEdge = false; Placement();
            foreach (var l in Loc.Languages)
            {
                SetLanguage(l.code); run(30); var at = new DateTime(2026, 12, 28, 22, 48, 0);
                var said = new List<(string Text, bool Offered)> { (SizeText("0.10.17.15", long_), true), (Loc.S("Проверяю", "Checking"), false), (Loc.S("Не проверено, нет соединения", "Not checked, no connection"), false), (Loc.S("Ещё не проверялось", "Not checked yet"), false),
                    (string.Format(Loc.S("Проверено {0}", "Checked on {0}"), at.ToString("d", Loc.Culture)), false), (string.Format(Loc.S("Последняя версия, проверено в {0}", "Latest version, checked at {0}"), at.ToString("t", Loc.Culture)), false), (string.Format(Loc.S("Проверено в {0}", "Checked at {0}"), at.ToString("t", Loc.Culture)), false) };
                foreach (var step in new[] { UpdateStep.NotLoaded, UpdateStep.NotInstalled }) said.Add((UpdateText(step, long_, 0), true));
                foreach (var (text, offered) in said)
                {
                    _updateWhat.Text = text; _updateButton.Visibility = offered ? Visibility.Collapsed : Visibility.Visible; UpdateLayout(); Fits(_updateWhat, "frame");
                    if (frame.ActualHeight != 108 || !Near(PanelNeeds, 712)) scrolls.Add($"{l.code} {frame.ActualHeight:0.#} {PanelNeeds:0.#}");
                }
                if (Ui.Wanted(Ui.Styled(Loc.S("Доступно обновление", "Update available"), Ui.Style.Footnote, Theme.Text)).Width > DropTextMax) tight.Add(l.code + " drop");
            }
            check("frame: every state fits beside its button in every language " + string.Join(", ", tight), tight.Count == 0);
            check($"frame: it stays as high as it is, the window too, at 1080 and 125 %, every language and state ({PanelNeeds:0.#} in {MaxPanelH:0.#}) " + string.Join(", ", scrolls.Distinct().Take(4)), scrolls.Count == 0 && PanelNeeds <= MaxPanelH);
            _testH = 1000; Placement(); SetLanguage("ru"); ShowUpdate(); run(100);

            // the two kinds of buttons in every theme
            int look = Theme.Current; var paints = new List<string>(); var weak = new List<string>();
            foreach (int theme in new[] { 0, 2, 3 })
            {
                Theme.Apply(theme); Color ground = theme == 3 ? GlassOver(Colors.White, true) : Theme.Bg.Color;   // glass over a white window: the worst there is; with the blur it is lighter than without
                Color On(Color under, Color c) => Ui.Mix(under, Color.FromRgb(c.R, c.G, c.B), c.A / 255.0);
                paints.Add(string.Join(" ", new[] { Theme.BtnBg, Theme.BtnHover, Theme.BtnPress, Theme.BtnFg, Theme.SideBg, Theme.SideHover, Theme.SidePress }.Select(b => b.Color.ToString()[3..])));
                foreach (var (fill, ink) in new[] { (Theme.BtnBg, Theme.BtnFg), (Theme.BtnHover, Theme.BtnFg), (Theme.BtnPress, Theme.BtnFg), (Theme.SideBg, Theme.Text), (Theme.SideHover, Theme.Text), (Theme.SidePress, Theme.Text) })
                { double c = Theme.Contrast(On(ground, fill.Color), On(On(ground, fill.Color), ink.Color)); if (c < 4.5) weak.Add($"{theme} {fill.Color} {c:0.0}"); }
            }
            Theme.Apply(look);
            check("buttons: their greys in the dark theme " + paints[0], paints[0] == "9A9A9A ACACAC 8A8A8A 121212 242424 292929 303030");
            check("buttons: words with a contrast of 4.5 at least, in every theme " + string.Join(", ", weak), weak.Count == 0);
            var dark = Theme.Current; Theme.Apply(0); var kinds = new List<string>(); int presses = 0;
            foreach (bool main in new[] { true, false })
            {
                var b = new TextButton(main, () => presses++) { Word = "Проба" }; _root.Children.Add(b); Canvas.SetLeft(b, 40); Canvas.SetTop(b, 40); Panel.SetZIndex(b, 9); UpdateLayout();
                string Paint() => ((SolidColorBrush)b.Background).Color.ToString()[3..];
                string rest = Paint(); b.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent }); string over = Paint();
                b.Usable = false; string dead = Paint() + (b.Ink == Theme.Text3 ? " grey" : ""); Access.Do(b); b.Usable = true;
                kinds.Add($"{rest} {over} {dead} {b.ActualHeight} {b.Padding.Left} {b.CornerRadius.TopLeft} {((TextBlock)b.Child).FontSize} {((TextBlock)b.Child).FontWeight} {b.BorderThickness.Left}"); _root.Children.Remove(b);
            }
            Theme.Apply(dark);
            check("buttons: 32 high, 18 at the sides, 15 Medium, no outline; one that cannot be used is grey and does nothing: " + string.Join("; ", kinds), presses == 0 && kinds.SequenceEqual(new[] { "9A9A9A ACACAC 9A9A9A grey 32 18 16 15 Medium 0", "242424 292929 242424 grey 32 18 16 15 Medium 0" }));

            // the way through
            OpenSection(_updatePage, false); run(5);
            hub.Gate = new TaskCompletionSource(); click(Mid(_goButton)); await until(() => _update.Loaded > (hub.File.Length >> 2)); await Task.Delay(100); run(5); UpdateLayout();
            check($"page: a click downloads it, the bar follows ({_loadWhat.Text}, {_loadFill.Width:0.0} of {_loadRail.ActualWidth:0.0})", _update.Step == UpdateStep.Loading && _loadRail.IsVisible && _loadRail.ActualHeight == 4 && Near(_loadFill.Width, _loadRail.ActualWidth * _update.Loaded / hub.File.Length) && _loadFill.Width > 30 && !_goButton.IsVisible && !_laterButton.IsVisible && _loadWhat.Text == "Скачиваю, 1 из 3 МБ" && !_stopButton.Main && Near(Mid(_stopButton).Y, Mid(_gear).Y, 0.1));
            click(Mid(_sections[1].Row)); await Slid(); long meanwhile = _update.Loaded; bool goesOn = _page == _playerPage && _update.Step == UpdateStep.Loading && !_updateFeet.IsVisible && _sectionDot.IsVisible;
            click(Mid(_sections[0].Row)); await Slid();
            check("page: another section does not stop the download, its bar is there on the way back", goesOn && _update.Step == UpdateStep.Loading && _update.Loaded >= meanwhile && _loadRail.IsVisible && _stopButton.IsVisible && _updateFeet.Opacity == 1);
            click(Mid(_stopButton)); await until(() => _update.Step == UpdateStep.Offered); run(5);
            check("page: cancelled, it is offered as before", _goButton.IsVisible && _goButton.Word == "Обновить" && _laterButton.IsVisible && !_stopButton.IsVisible && _updateWhat.Text == "Сейчас 0.1.6.5, скачать 3 МБ");
            click(Mid(_goButton)); await until(() => _update.Loaded > (hub.File.Length >> 2)); hub.CutsOff = true; hub.Gate.SetResult(); hub.Gate = null; await until(() => _update.Step == UpdateStep.NotLoaded); run(5);
            check("page: a broken download can be repeated", _updateWhat.Text == "Не скачалось. Проверьте соединение" && _goButton.Word == "Повторить" && _goButton.IsVisible && _laterButton.IsVisible);
            hub.CutsOff = false; string installer = null; _update.Launch = f => { installer = f; return true; };
            click(Mid(_goButton)); await until(() => installer != null); run(5);
            check("page: while it is installed there is nothing to press", _loadWhat.Text == "Устанавливаю, Hubby сейчас перезапустится" && !_goButton.IsVisible && !_stopButton.IsVisible && !_loadRail.IsVisible);
        }

        /// <summary>Pictures of all this in four parts that can be taken at the same time: --snapshot &lt;folder&gt;\update1 to update4.</summary>
        async Task UpdateShots(Func<string, int, Task> shot, int part)
        {
            _testH = 1000; Placement(); _testCovered = false;
            var hub = new FakeGitHub { File = new byte[53 << 20] };
            var cases = Loc.Languages.Select(l => (l.code, 3, false)).Concat(new[] { ("ru", 0, false), ("ru", 2, false), ("ru", 3, true), ("ar", 2, true), ("ja", 0, true), ("ar", 0, false) }).Where((_, i) => i % 4 == part);
            foreach (var (tongue, look, atLeft) in cases)
            {
                string name = $"{tongue}-{look}-{(atLeft ? "left" : "right")}";
                _settings.LeftEdge = atLeft; Placement(); SetTheme(look); SetLanguage(tongue); Collapse(); await Task.Delay(500);
                string dir = NewTestFolder(); UseUpdates(TestUpdates(hub, dir)); await _update.Check(); await shot("drop-" + name, 900);
                FoldDrop(); await Task.Delay(500); Expand(); await shot("gear-" + name, 900);
                OpenPanel(Big.Settings); await shot("offer-" + name, 900); _changesView.ScrollToVerticalOffset(150); await shot("scrolled-" + name, 300);
                hub.Gate = new TaskCompletionSource(); _ = _update.Install(); await shot("loading-" + name, 700);
                hub.CutsOff = true; hub.Gate.SetResult(); hub.Gate = null; await shot("failed-" + name, 500); hub.CutsOff = false;
                OpenSection(_playerPage); await shot("view-" + name, 700); OpenSection(_updatePage); await Task.Delay(500);
                _update.Pause = TimeSpan.FromSeconds(2); _ = _update.Install(); await shot("installing-" + name, 1500); await Task.Delay(1500);
                OpenPanel(Big.None); Collapse(); await Task.Delay(600);
                File.WriteAllText(Path.Combine(dir, "update.json"), "{\"Installing\":\"0.1.7\"}");
                UseUpdates(TestUpdates(new FakeGitHub { Empty = true }, dir, new Version(0, 1, 7))); TellUpdate(); await shot("done-" + name, 900); FoldDrop();
                await _update.Check(); await Task.Delay(400); Expand(); await Task.Delay(400); OpenPanel(Big.Settings); await shot("plain-" + name, 900); OpenPanel(Big.None);
                var quiet = new FakeGitHub { File = hub.File, Empty = true }; UseUpdates(TestUpdates(quiet, NewTestFolder())); await _update.Check(); await Task.Delay(400); OpenPanel(Big.Settings); await Task.Delay(700);
                quiet.Empty = false; await _update.Check(); await shot("arrived-" + name, 900); OpenPanel(Big.None);
            }
        }
    }
}
