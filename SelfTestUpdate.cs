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
        public int Asked, Loads;
        public readonly List<string> Bad = new List<string>();
        /// <summary>The file waits here after its first part.</summary>
        public TaskCompletionSource Gate;

        public string Json()
        {
            string v = Tag.TrimStart('v'), sum = Digest ?? "sha256:" + Convert.ToHexString(SHA256.HashData(File)).ToLowerInvariant();
            string name = Name ?? $"Hubby-{v}-x64-setup.exe", url = Url ?? $"https://github.com/{UpdateService.Repository}/releases/download/{Tag}/{name}";
            return $$"""{"tag_name":"{{Tag}}",{{Extra}}"assets":[{"name":"notes.txt","size":3,"digest":null,"browser_download_url":"https://github.com/x"},{"name":"{{name}}","size":{{File.Length}},"digest":"{{sum}}","browser_download_url":"{{url}}"}]}""";
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (request.RequestUri.Scheme != "https" || request.Headers.Authorization != null || request.Headers.UserAgent.ToString() != "Hubby") Bad.Add(request.RequestUri.ToString());
            if (Offline) throw new HttpRequestException("offline");
            var answer = new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request };
            if (request.RequestUri.Host == "api.github.com")
            {
                Asked++;
                if (Empty) answer.StatusCode = HttpStatusCode.NotFound;
                answer.Content = new StringContent(Empty ? "{}" : Json());
            }
            else { Loads++; answer.Content = new StreamContent(new Slow(this)); }
            return Task.FromResult(answer);
        }

        sealed class Slow : MemoryStream
        {
            readonly FakeGitHub _hub;
            public Slow(FakeGitHub hub) : base(hub.Sent ?? hub.File) => _hub = hub;
            public override async ValueTask<int> ReadAsync(Memory<byte> to, CancellationToken cancel = default)
            {
                if (Position > Length * 2 / 5)
                {
                    if (_hub.Gate != null) await _hub.Gate.Task;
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
            check("update: without a network nothing is shown and it asks again", s.Step == UpdateStep.None && s.Checked == null && s.Due);
            hub.Offline = false; hub.Empty = true; await s.Check();
            check("update: a repository without releases is no failure", s.Step == UpdateStep.None && s.Checked != null && !s.Due);
            var clock = DateTime.Now; s.Now = () => clock.AddHours(23); bool early = s.Due; s.Now = () => clock.AddHours(25);
            check("update: once a day", !early && s.Due);

            // switched off
            hub = new FakeGitHub(); s = TestUpdates(hub, NewTestFolder()); s.On = false; await s.Check();
            check("update: switched off it does not ask", hub.Asked == 0 && !s.Due && s.Step == UpdateStep.None);
            s.On = true; await s.Check(); bool came = s.Step == UpdateStep.Offered; s.On = false;
            check("update: switching off takes the offer away", came && s.Step == UpdateStep.None && s.Release == null);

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
            check("update: the installer runs without a window and knows what to open again", UpdateService.Arguments(@"C:\a b\EdgeMixer.exe").SequenceEqual(new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", @"/HUBBYUPDATE=C:\a b\EdgeMixer.exe" }));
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
                check("update: a blue dot on the ring of the gear, the ring is cut around it", _updateDot.IsVisible && ((SolidColorBrush)_updateDot.Fill).Color == Theme.ToggleOn.Color && _updateDot.Width == 10 && _gearBase.Clip == LowCut && _dotSize == 1);
                Collapse(); run(300); TellUpdate(); run(60);
                check("update: the drop comes once for a version", !_dropOut);

                ShowPanel(); run(200); OpenPanel(Big.Settings); run(300); UpdateLayout();
                var frame = (Border)_updateTop.Children[0]; var second = ((StackPanel)_rootScroll.Content).Children.OfType<Border>().First();
                double Y(FrameworkElement el) => el.TranslatePoint(new Point(), _root).Y;
                check($"update: the first frame of the settings, 63 high, 16 to the next one ({frame.ActualHeight}, {Y(second) - Y(frame) - UpdateH:0.0}, {_rootScroll.ScrollableHeight:0.0})", _updateTop.IsVisible && frame.ActualHeight == 63 && Near(Y(second) - Y(frame) - UpdateH, 16, 0.1) && _rootScroll.ScrollableHeight < 0.5);
                check("update: 16 inside the frame, a button of 28", Near(_updateName.TranslatePoint(new Point(), frame).X, 16) && Near(frame.ActualWidth - _updateButton.TranslatePoint(new Point(_updateButton.ActualWidth, 0), frame).X, 16) && _updateButton.ActualHeight == 28);
                check("update: the frame says what and how much", _updateWhat.Text == "Доступно обновление, 3 МБ" && _updateGo.Text == "Обновить" && !_updateBar.IsVisible && Access.Of(_updateButton).Name() == "Обновить, Hubby 0.1.7");
                check("update: the dot leaves while the gear is an arrow", !_updateDot.IsVisible && _gearBase.Clip == null);
                check("update: which version it is, and nothing else", _updateFoot.Text == "Версия 0.1.6.5");

                // a screen of 1080 at 125 % with the taskbar of 44: 820
                _testH = 820; Placement(); run(200); UpdateLayout();
                var scrolls = new List<string>(); double needs = PanelNeeds, most = MaxPanelH;
                foreach (var l in Loc.Languages)
                {
                    SetLanguage(l.code); run(30);
                    foreach (var step in Enum.GetValues<UpdateStep>().Where(k => k != UpdateStep.None))
                    {
                        _updateWhat.Text = UpdateText(step, _update.Release, 1 << 20);
                        _updateGo.Text = step == UpdateStep.Offered ? Loc.S("Обновить", "Update") : Loc.S("Повторить", "Try again");
                        _updateButton.Visibility = step is UpdateStep.Loading or UpdateStep.Installing ? Visibility.Collapsed : Visibility.Visible;
                        _updateBar.Visibility = step == UpdateStep.Loading ? Visibility.Visible : Visibility.Collapsed;
                        UpdateLayout();
                        if (_rootScroll.ScrollableHeight >= 0.5 || frame.ActualHeight != UpdateH) scrolls.Add($"{l.code} {step} {_rootScroll.ExtentHeight:0.#} in {_rootScroll.ViewportHeight:0.#}");
                    }
                }
                SetLanguage("ru"); ShowUpdate();
                check($"update: with its frame the settings still need no scrolling at 1080 and 125 %, every language and state ({needs:0.#} in {most:0.#}) " + string.Join(", ", scrolls), scrolls.Count == 0);
                _testH = 1000; Placement(); run(200); UpdateLayout();

                Point Middle(FrameworkElement el) { UpdateLayout(); return el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), _root); }
                hub.Gate = new TaskCompletionSource(); click(Middle(_updateButton)); await Until(() => _update.Loaded > (hub.File.Length >> 2)); await Task.Delay(100); run(5); UpdateLayout();
                double bar = _updateFill.Width;
                check($"update: a click downloads it, the bar follows ({_updateWhat.Text}, {bar:0.0})", _update.Step == UpdateStep.Loading && _updateBar.IsVisible && _updateBar.ActualWidth == 120 && _updateBar.ActualHeight == 4 && Near(bar, 120.0 * _update.Loaded / hub.File.Length) && bar > 20 && !_updateButton.IsVisible && _updateWhat.Text == "Скачиваю, 1 из 3 МБ");
                hub.CutsOff = true; hub.Gate.SetResult(); hub.Gate = null; await Until(() => _update.Step == UpdateStep.NotLoaded); run(5);
                check("update: a broken download can be repeated", _updateWhat.Text == "Не скачалось. Проверьте соединение" && _updateGo.Text == "Повторить" && _updateButton.IsVisible && left == 0);
                hub.CutsOff = false; string installer = null; _update.Launch = f => { installer = f; return true; };
                click(Middle(_updateButton)); await Until(() => left > 0); run(5);
                check("update: it is installed and Hubby closes", left == 1 && installer != null && _updateWhat.Text == "Устанавливаю, Hubby сейчас перезапустится" && !_updateButton.IsVisible && !_updateBar.IsVisible);

                // every state in every language
                var tight = new List<string>(); var r = new Release(new Version(0, 10, 17, 15), new Uri("https://github.com"), 153L << 20, "");
                double room = SettingsTotalW - PanelPadL - G - 2 * CellPadX;
                double Wide(string s, Ui.Style style) => Ui.Wanted(Ui.Styled(s, style, Theme.Text)).Width;
                foreach (var l in Loc.Languages)
                {
                    SetLanguage(l.code);
                    foreach (var step in Enum.GetValues<UpdateStep>().Where(k => k != UpdateStep.None))
                    {
                        double side = step == UpdateStep.Loading ? UpdateBarW + 16 : step == UpdateStep.Installing ? 0 : 16 + 28 + Wide(step == UpdateStep.Offered ? Loc.S("Обновить", "Update") : Loc.S("Повторить", "Try again"), Ui.Style.Body);
                        double w = Wide(UpdateText(step, r, 148L << 20), Ui.Style.Footnote);
                        if (w > room - side) tight.Add($"{l.code} {step} {w:0} in {room - side:0}");
                    }
                    if (Wide(VersionText("0.10.17.15"), Ui.Style.Footnote) > room) tight.Add(l.code + " version");
                    if (Wide(Loc.S("Доступно обновление", "Update available"), Ui.Style.Footnote) > DropTextMax) tight.Add(l.code + " drop");
                }
                SetLanguage("ru");
                check("update: every state fits in every language " + string.Join(", ", tight), tight.Count == 0);

                // off, on, and the first start of the new version
                UseUpdates(TestUpdates(hub, dir = NewTestFolder())); await _update.Check(); run(100);
                double tall = PanelNeeds; SwitchUpdates(false); run(100);
                check("update: switched off, the frame leaves", !_updateTop.IsVisible && Near(tall - PanelNeeds, 79) && !_settings.CheckUpdates);
                int asked = hub.Asked; SwitchUpdates(true); await Until(() => hub.Asked > asked && HasUpdate); run(100);
                check("update: switched on it asks at once", _updateTop.IsVisible && _settings.CheckUpdates);
                OpenPanel(Big.None); Collapse(); run(300);
                Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "update.json"), "{\"Installing\":\"0.1.7\"}");
                UseUpdates(TestUpdates(hub, dir, new Version(0, 1, 7))); TellUpdate(); run(120);
                bool greeted = _dropOut && _dropName.Text == "Hubby 0.1.7" && _dropWhat.Text == "Обновлено" && ((VectorIcon)_dropIcon.Children[0]).Kind == IconKind.Check;
                FoldDrop(); run(300); TellUpdate(); run(30);
                check("update: after it a drop with a check mark, once, and no dot", greeted && !_dropOut && !_updateDot.IsVisible);
            }
            finally
            {
                hub.Gate?.TrySetResult(); Quit -= Left; _testCovered = null; _settings.CheckUpdates = true; UseUpdates(was); ShowUpdate(); SetLanguage("ru");
                FoldDrop(); Collapse(); _testH = height; Placement(); run(300);
            }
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
                OpenPanel(Big.Settings); await shot("offer-" + name, 900);
                hub.Gate = new TaskCompletionSource(); _ = _update.Install(); await shot("loading-" + name, 700);
                hub.CutsOff = true; hub.Gate.SetResult(); hub.Gate = null; await shot("failed-" + name, 500); hub.CutsOff = false;
                _update.Pause = TimeSpan.FromSeconds(2); _ = _update.Install(); await shot("installing-" + name, 1500); await Task.Delay(1500);
                OpenPanel(Big.None); Collapse(); await Task.Delay(600);
                File.WriteAllText(Path.Combine(dir, "update.json"), "{\"Installing\":\"0.1.7\"}");
                UseUpdates(TestUpdates(new FakeGitHub { Empty = true }, dir, new Version(0, 1, 7))); TellUpdate(); await shot("done-" + name, 900); FoldDrop();
                await _update.Check(); await Task.Delay(400); Expand(); await Task.Delay(400); OpenPanel(Big.Settings); await shot("plain-" + name, 900); OpenPanel(Big.None);
            }
        }
    }
}
