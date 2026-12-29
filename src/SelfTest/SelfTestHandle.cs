using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        // ------------------------------------------------------------------ pictures of the handle, for looking at while it is made

        /// <summary>The folded handle, many times larger, one picture beside the other: the wave frame by frame.</summary>
        /// <param name="over">what the small window shows above it</param>
        void HandleSheet(string dir, string name, int frames, Action<int> to, HandleLight over = null)
        {
            const double zoom = 7, w = 26, h = 84;
            var host = new DrawingVisual();
            using (var dc = host.RenderOpen())
                for (int i = 0; i < frames; i++)
                {
                    to(i);
                    UpdateLayout();
                    var part = new Rect(Edge - w, _colCY.Value - h / 2, w, h);
                    var bmp = new RenderTargetBitmap((int)(w * zoom), (int)(h * zoom), 96, 96, PixelFormats.Pbgra32);
                    var one = new DrawingVisual();
                    using (var d = one.RenderOpen())
                    {
                        d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1E, 0x33, 0x36), Color.FromRgb(0xC8, 0xD0, 0xD4), 90), null, new Rect(0, 0, w * zoom, h * zoom));
                        d.DrawRectangle(new VisualBrush(_root) { Viewbox = part, ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill }, null, new Rect(0, 0, w * zoom, h * zoom));
                        if (over != null) { d.PushTransform(new MatrixTransform(zoom, 0, 0, zoom, (w - HandleLight.W) * zoom, 0)); over.Paint(d); d.Pop(); }
                    }
                    bmp.Render(one);
                    dc.DrawImage(bmp, new Rect(i * (w * zoom + 4), 0, w * zoom, h * zoom));
                }
            var all = new RenderTargetBitmap((int)(frames * (w * zoom + 4)), (int)(h * zoom), 96, 96, PixelFormats.Pbgra32);
            all.Render(host);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(all));
            using var fs = System.IO.File.Create(System.IO.Path.Combine(dir, name + ".png"));
            enc.Save(fs);
        }

        async Task HandleShots(string dir, Func<string, int, Task> shot)
        {
            Collapse(); await Task.Delay(700);
            var song = new Track { Source = "a", Title = "Song", Artist = "A", Playing = true };
            foreach (int theme in new[] { 0, 2, 3, Theme.Contrasty })
            {
                Theme.WindowsContrast = () => theme == Theme.Contrasty; SetTheme(theme == Theme.Contrasty ? 0 : theme); FollowWindows(); await Task.Delay(500);
                foreach (string color in theme == 0 ? new[] { "white", "lime", "blue", PlayerColor } : new[] { "white", "lime" })
                {
                    _settings.WaveColor = color; ResetHandle(); ShowPlayer(color == PlayerColor ? song : null, null); Frame(1 / 60.0);
                    StepHandle(WaveSoon + 0.01);
                    HandleSheet(dir, $"wave-{theme}-{color}", 14, i => { if (i > 0) StepHandle(WaveAct / 14); });
                }
                // as it is seen in real life: the small window over the panel, whose own dot it covers, or which hides it under glass
                ResetHandle(); Frame(1 / 60.0); var over = new HandleLight { Covers = !Theme.Glass, Shades = WaveShades() }; _light.Opacity = Theme.Glass ? 0 : 1;
                HandleSheet(dir, $"film-{theme}", 14, i => { double t = WaveAct * i / 13; over.Show(WaveAt(t), DotAt(t), 1); }, over);
                _light.Opacity = 1;
                foreach (bool left in new[] { false, true })
                {
                    _settings.LeftEdge = left; Placement(); ResetHandle(); Frame(1 / 60.0); StepHandle(WaveSoon + 0.01); StepHandle(WaveAct / 2);
                    await shot($"edge-{theme}-{(left ? "left" : "right")}", 400);
                }
                _settings.LeftEdge = false; Placement(); ResetHandle();
            }
            Theme.WindowsContrast = () => false; SetTheme(0); FollowWindows();
            Expand(); await Task.Delay(700);
            foreach (string lang in Loc.Languages.Select(l => l.code))
                foreach (int theme in lang is "ru" ? new[] { 0, 2, 3, Theme.Contrasty } : lang is "ar" or "ja" ? new[] { 0, 2, 3 } : new[] { 0 })
                {
                    Theme.WindowsContrast = () => theme == Theme.Contrasty; SetTheme(theme == Theme.Contrasty ? 0 : theme); FollowWindows(); SetLanguage(lang);
                    _settings.WaveColor = theme == 2 ? "lime" : theme == 3 ? PlayerColor : "white"; _settings.WaveWithMusic = lang != "de"; _syncColors();
                    OpenPanel(Big.Settings); PushPage(_themePage, "Тема", "Theme", false); await shot($"page-{lang}-{theme}", 700);
                    OpenPanel(Big.None); await Task.Delay(400);
                }
            _settings.WaveWithMusic = true; Theme.WindowsContrast = () => false; FollowWindows(); SetLanguage("ru"); SetTheme(0);
            _settings.LeftEdge = true; Placement(); OpenPanel(Big.Settings); PushPage(_themePage, "Тема", "Theme", false); await shot("page-left", 700);
            PopPage(false); PushPage(_buttonsPage, "Отображение кнопок", "Buttons shown", false); await shot("buttons-left", 700); OpenPanel(Big.None);
            Application.Current.Shutdown();
        }

        // ------------------------------------------------------------------ checks

        /// <summary>The handle, its time moved by hand.</summary>
        void HandleChecks(Action<string, bool> check)
        {
            bool Near(double a, double b, double e) => Math.Abs(a - b) <= e;
            const double Tick = 1 / 60.0;
            var song = new Track { Source = "a", Title = "Song", Artist = "A", Playing = true };
            bool wasWave = _settings.WaveWithMusic, wasPlayer = _settings.ShowPlayer; string wasColor = _settings.WaveColor; var wasOthers = _others;
            void Quiet() { Silence(); _others = new Dictionary<AudioApp, Track>(); }
            void Fold() { Collapse(); for (int i = 0; i < 600 && Frame(Tick); i++) { } }
            void Fresh(Track track) { Fold(); Quiet(); ResetHandle(); ShowPlayer(track, null); Frame(Tick); Silence(); }
            // what begins when, in so many seconds
            List<(double At, HandleAct Act)> Watch(double seconds, Action<double> each = null)
            {
                var seen = new List<(double, HandleAct)>(); var last = _act;
                for (int i = 1; i <= seconds * 60; i++)
                {
                    StepHandle(Tick);
                    if (_act != last && _act != HandleAct.None) seen.Add((i * Tick, _act));
                    last = _act; each?.Invoke(i * Tick);
                }
                return seen;
            }
            _settings.WaveWithMusic = _settings.ShowPlayer = true; _settings.WaveColor = "white";

            Fresh(null);
            check("handle: at rest it is folded and lives", HandleLives && _light.IsVisible && !_handleRuns);
            check("handle: the dot is 4 px and white in the dark theme", HandleLight.DotR == 2 && Theme.HandleDot == Colors.White && _light.Dot == 1 && Bright(3, 0) == 1 && Bright(3, 3) == 0);
            check("handle: no light rim around it", _shape.Effect == null);

            // in silence, with music, with a sound of no player, with the player hidden: always the same
            foreach (var (what, set) in new (string, Action)[] { ("in silence", () => Fresh(null)), ("with music", () => Fresh(song)), ("while an app sounds", () => { Fresh(null); _audio.AllApps.First(a => !a.IsMic).LastSound = DateTime.Now.AddSeconds(60); }),
                ("with the player hidden in the settings", () => { _settings.ShowPlayer = false; Fresh(song); }), ("with the player hidden, in silence", () => { _settings.ShowPlayer = false; Fresh(null); }) })
            {
                set(); bool stopped = true; var lights = new List<double>(); double lightEnd = 0; bool lit0 = false;
                var acts = Watch(WaveSoon + 2 * WavePeriod + WaveAct + 0.2, t => { if (_light.Waves && !lit0) lights.Add(t); if (!_light.Waves && lit0) lightEnd = t; lit0 = _light.Waves; if (_act == HandleAct.None) stopped &= !_handleRuns && _light.Dot == 1; });
                check($"handle: {what} a wave every seven seconds, two seconds long ({string.Join(" ", lights.Select(d => $"{d:0.0}"))})", WavePeriod == 7 && WaveRun == 2 && acts.Count == 3 && lights.Count == 3 && lights[0] < 1 && Near(lights[1] - lights[0], 7, 0.06) && Near(lights[2] - lights[1], 7, 0.06) && Near(lightEnd - lights[2], 2, 0.04));
                check($"handle: {what} no frame is asked for between two of them, the dot is there", stopped);
                _settings.ShowPlayer = true; Silence();
            }
            // music that begins or stops changes nothing
            Fresh(null); StepHandle(WaveSoon + Tick); Watch(1); ShowPlayer(song, null); Frame(Tick); bool begun = _act == HandleAct.Wave && !_actStops; ShowPlayer(song.Toggled(), null); Frame(Tick);
            check("handle: music that begins or pauses in the middle of a wave does not stop it", begun && _act == HandleAct.Wave && !_actStops && _light.Gain == 1);

            // the dot, counted from the start of the light
            {
                Fresh(null); StepHandle(WaveSoon + 0.0001); double seenAt = 0; var dots = new List<double>();
                foreach (double t in new[] { -0.3, 0.2, 1, 1.8, 2.3 - 0.0001 }) { StepHandle(t + 0.3 - seenAt); seenAt = t + 0.3; dots.Add(_light.Dot); }
                check($"handle: the dot is whole 0.3 s before the light, gone at 0.2, away in the middle, still away at 1.8 and whole at 2.3 ({string.Join(" ", dots.Select(d => $"{d:0.00}"))})", dots[0] == 1 && Near(dots[1], 0, 0.001) && dots[2] == 0 && Near(dots[3], 0, 0.001) && Near(dots[4], 1, 0.001));
                check($"handle: half of the dot at -0.05 and at 2.05 ({DotAt(0.25):0.00} {DotAt(2.35):0.00})", Near(DotAt(0.25), 0.5, 0.001) && Near(DotAt(2.35), 0.5, 0.001) && WaveAt(0.29) == -1 && WaveAt(0.3) == 0 && WaveAt(2.31) == -1 && Near(WaveAct, 2.6, 0.0001));
                Fresh(null); StepHandle(WaveSoon + Tick); double dotWas = 1, dotLeap = 0; bool unseen = true; Watch(WaveAct + 0.2, _ => { dotLeap = Math.Max(dotLeap, Math.Abs(_light.Dot - dotWas)); dotWas = _light.Dot; if (_light.Dot == 0) unseen &= Bright(3, 0) < 0.35; });
                check($"handle: the dot fades without a jump ({dotLeap:0.00} a frame), nothing is drawn of it while it is away, whole at the end", dotLeap < 0.06 && unseen && dotWas == 1);
            }
            Fresh(song); StepHandle(WaveSoon + Tick); double brightest = 0, atEnds = 0, first = -1, lastLight = 0, leap = 0, was = 0;
            Watch(WaveAct - 0.03, _ =>
            {
                if (!_light.Waves) return;
                double now = 0; for (double y = -HandleH / 2 - 6; y <= HandleH / 2 + 6; y++) now = Math.Max(now, _light.Light(y));
                brightest = Math.Max(brightest, now); if (first < 0) first = now; lastLight = now; leap = Math.Max(leap, Math.Abs(now - was)); was = now;
                atEnds = Math.Max(atEnds, Math.Max(_light.Light(-31), _light.Light(31)));

            });
            check($"handle: the wave comes and goes softly and is nothing at both ends ({first:0.00} {brightest:0.00} {lastLight:0.00}, {leap:0.00} a frame, ends {atEnds:0.00})", first < 0.05 && brightest > 0.9 && lastLight < 0.05 && leap < 0.12 && atEnds < 0.01);
            {
                Fresh(song); StepHandle(WaveSoon + Tick); StepHandle(WaveAct / 2);
                double edge = Bright(5.5, 4.5), outside = Bright(7.5, 4.5) + Bright(10, 4.5), far = Bright(5.5, 22);
                check($"handle: the light is at the edge and nowhere outside the handle or away from the wave ({edge:0.00} {outside:0.00} {far:0.00})", edge > 0.5 && outside == 0 && far < 0.02);
            }

            // it grows into the column: the light goes, the dot comes back from what there is of it
            foreach (var (when, at) in new[] { ("as the dot goes", 0.2), ("in the middle of the wave", 1.3), ("as the dot comes back", 2.3) })
                foreach (bool folded in new[] { false, true })
                {
                    Fresh(null); StepHandle(WaveSoon + Tick); Watch(at); double d0 = _light.Dot, g0 = _light.Gain;
                    if (folded) _settings.WaveWithMusic = false; else Expand();
                    Frame(Tick); StepHandle(Tick); double d1 = _light.Dot, last0 = d1, g1 = _light.Gain, step0 = 0; bool up = d1 >= d0; int frames = 1;
                    while (_act != HandleAct.None && frames < 60) { Frame(Tick); StepHandle(Tick); frames++; up &= _light.Dot >= last0; step0 = Math.Max(step0, _light.Dot - last0); last0 = _light.Dot; }
                    check($"handle: {(folded ? "switched off" : "the panel opens")} {when}: the light fades, the dot comes back smoothly within {frames} frames ({d0:0.00} {d1:0.00}, at most {step0:0.00} a frame)", (folded ? frames is > 10 and < 22 : frames is > 2 and < 14) && g0 == 1 && g1 > 0.5 && Math.Abs(d1 - d0) < 0.15 && up && step0 < 0.5 && _light.Dot == 1 && !_light.Waves && !_handleRuns);
                    _settings.WaveWithMusic = true;
                    if (folded) continue;
                    for (int i = 0; i < 60; i++) Frame(Tick);
                    check($"handle: the panel opens {when}: nothing is planned while it is open", _planned == HandleAct.None && Watch(12).Count == 0 && (Theme.Current != 0 || _shape.Effect != null));
                    Fold(); check($"handle: the panel opens {when}: folded again it goes on, with its dot", _light.Dot == 1 && Watch(1).Count == 1);
                }

            // the reasons not to
            foreach (var (what, off, on) in new (string, Action, Action)[] { ("the display is off", () => _displayOff = true, () => _displayOff = false), ("the session is locked", () => _locked = true, () => _locked = false) })
            {
                Fresh(null); off(); SettleHandle(); bool still = _planned == HandleAct.None && Watch(12).Count == 0; on(); SettleHandle();
                check($"handle: nothing while {what}, then it goes on", still && Watch(6).Count == 1 && _light.Dot is >= 0 and <= 1);
            }
            Fresh(song); _settings.WaveWithMusic = false; SettleHandle(); check("handle: the wave switched off: no timer, no frames, only the dot", _planned == HandleAct.None && !_handleTimer.IsEnabled && Watch(16).Count == 0 && !_handleRuns && _light.Dot == 1 && !_light.Waves);
            _settings.WaveWithMusic = true;
            {
                bool reduced = Spring.Reduced; Spring.Reduced = true;
                try
                {
                    foreach (bool music in new[] { false, true })
                    {
                        Fresh(music ? song : null); int drawn = _light.Drawn; bool light = false; int begins = Watch(16, _ => light |= _light.Waves).Count;
                        check($"handle: Windows animations off{(music ? ", with music" : "")}: no wave and no light that stands, only the dot", _planned == HandleAct.None && begins == 0 && !light && !_handleRuns && _light.Dot == 1 && _light.Light(0) == 0 && Bright(3, 0) == 1 && Bright(5.5, 4.5) == 0);
                    }
                }
                finally { Spring.Reduced = reduced; }
            }
            // the small window: the same picture as in the panel, turned at the left edge, played to its end and stopped at once
            foreach (int theme in new[] { 0, 2, 3 })
            {
                int before3 = Theme.Current; Theme.Apply(theme);
                using (var film = new HandleFilm(IntPtr.Zero))
                {
                    double worst = 0, turnedBy = 0, sumA = 0, sumM = 0; int lit = 0; int w = (int)HandleLight.W + 1, h = (int)HandleLight.H + 1;
                    foreach (double t in new[] { 0.35, 0.9, 1.3, 2.25 })
                    {
                        foreach (var l in new[] { film._light, _light }) { l.Shades = new[] { Colors.White }; l.Show(WaveAt(t), DotAt(t), 1); }
                        var a = film.Draw(0, 0, w, h, 1, false); var m = film.Draw(1, 0, w, h, 1, true);
                        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); var one = new DrawingVisual(); using (var dc = one.RenderOpen()) _light.Paint(dc); bmp.Render(one);
                        var b = new byte[w * h * 4]; bmp.CopyPixels(b, w * 4, 0);
                        for (int i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
                        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { if (a[(y * w + x) * 4 + 3] > 0) lit++; sumA += a[(y * w + x) * 4 + 3]; sumM += m[(y * w + x) * 4 + 3]; turnedBy = Math.Max(turnedBy, Math.Abs(a[(y * w + x) * 4 + 3] - m[(y * w + w - 1 - x) * 4 + 3])); }
                    }
                    // WPF softens a turned curve and the thin lines of the light a little differently: a point at the rim may differ, not the whole
                    check($"handle, theme {theme}: the small window draws what the panel draws, turned at the left edge ({worst:0} {turnedBy:0} of 255, {lit} points, {sumA / sumM:0.000} of the light)", worst <= 1 && turnedBy <= 24 && Math.Abs(sumA / sumM - 1) < 0.05 && lit > 20);
                    // the dot of the panel under it: painted over where the handle is solid, not where it is glass
                    film._light.Covers = !Theme.Glass; film._light.Show(WaveAt(0.8), 0, 1); var none = film.Draw(0, 0, w, h, 1, false); int mid = ((int)HandleLight.H / 2 * w + (int)HandleLight.W - 3) * 4;
                    var ground = Theme.Bg.Color; bool covered = none[mid + 3] == 255 && Math.Abs(none[mid] - ground.B) < 4 && Math.Abs(none[mid + 1] - ground.G) < 4 && Math.Abs(none[mid + 2] - ground.R) < 4;
                    check($"handle, theme {theme}: the small window {(theme == 3 ? "paints nothing over the glass" : "covers the dot of the panel")}", theme == 3 ? none[mid + 3] < 90 : covered);
                }
                Theme.Apply(before3);
            }
            using (var film = new HandleFilm(IntPtr.Zero))
            {
                // unseen: nothing of it is let through
                var spot = new Rect(0, 0, HandleLight.W, HandleLight.H); int asked = 0; void Draws(HandleLight l, double t) { asked++; l.Show(-1, 0.1 + t, 1); }
                bool Go(double t) => film.Show("x", t, 0.3, spot, false, 0, Draws);
                bool opened = Go(0); bool early = film.Play(0.3, spot, 0, () => { });
                for (double t = 0; t < 0.32; t += 0.5 / HandleFilm.Fps) Go(t);
                int once = asked; for (double t = 0; t < 0.3; t += 0.01) Go(t);
                check($"handle: the small window opens, its pictures are drawn once ({once}, then {asked - once})", opened && film.Shown && !early && once is >= 19 and <= 22 && asked == once);
                using (var end = new System.Threading.ManualResetEventSlim()) { var clock = System.Diagnostics.Stopwatch.StartNew(); bool plays = film.Play(0.3, spot, 0, end.Set); bool ended = end.Wait(3000); check($"handle: the kept film plays to its end ({clock.Elapsed.TotalSeconds:0.00})", plays && ended && clock.Elapsed.TotalSeconds >= 0.29); }
                using (var end = new System.Threading.ManualResetEventSlim()) { bool plays = film.Play(0.3, spot, 0, end.Set); film.Halt(); bool ended = end.Wait(600); film.Hide(); check("handle: stopped, it shows nothing more", plays && !ended && !film.Shown); }
            }

            // the panel and the small window together: where the handle is glass the panel hides its own dot, and has it again at the end or when it is stopped
            {
                int lookWas = Theme.Current;
                foreach (int theme in new[] { 0, 2, 3 })
                {
                    Theme.Apply(theme); Fresh(null); HandleByHand = false; _planned = HandleAct.Wave; Begin();
                    bool filmed = _filming, own = _light.IsVisible, whole = _light.Dot == 1; Apply(0); bool sameSeen = _light.IsVisible == own;
                    _settings.WaveWithMusic = false; System.Threading.Thread.Sleep(450); SettleHandle(); double part = _light.Dot; bool goesOn = _light.IsVisible && !_filming && _actStops && part < 0.3; int left = _filmStays;
                    HandleByHand = true; Watch(0.6); bool home = _act == HandleAct.None && _light.Dot == 1 && _light.IsVisible; ResetHandle(); _settings.WaveWithMusic = true;
                    check($"handle, theme {theme}: under the small window the panel {(theme == 3 ? "hides its own dot" : "keeps its dot, covered")}", filmed && whole && sameSeen && own == (theme != 3));
                    check($"handle, theme {theme}: stopped, the panel goes on from there ({part:0.00}) to its whole dot", goesOn && home && left == (theme == 3 ? 1 : 3));
                    Fresh(null); HandleByHand = false; _planned = HandleAct.Wave; Begin(); End(); bool after = _light.IsVisible && _light.Dot == 1 && _filmStays == 3 && _handleTimer.IsEnabled && Near(_handleTimer.Interval.TotalSeconds, WavePeriod - WaveAct, 0.01); ResetHandle(); HandleByHand = true;
                    check($"handle, theme {theme}: at the end the panel has its dot before the small window goes", after);
                }
                Theme.Apply(lookWas);
            }

            // the timer of real life
            Fresh(null); HandleByHand = false; ResetHandle(); SettleHandle(); bool waits = _handleTimer.IsEnabled && Near(_handleTimer.Interval.TotalSeconds, WaveSoon, 0.01) && !_handleRuns;
            _settings.WaveWithMusic = false; SettleHandle(); check("handle: one timer waits for the next wave, switched off it is gone", waits && !_handleTimer.IsEnabled); _settings.WaveWithMusic = true; ResetHandle(); HandleByHand = true;

            // colours and themes
            int look = Theme.Current;
            foreach (int theme in new[] { 0, 2, 3, Theme.Contrasty })
            {
                Theme.Apply(theme);
                Color ground = theme == 3 ? Theme.HandleGlass : Theme.Bg.Color;
                double worst = 99; foreach (var c in WaveColors.Where(c => c.Id != PlayerColor)) { _settings.WaveColor = c.Id; worst = Math.Min(worst, WaveShades().Min(s => Theme.Contrast(s, ground))); }
                check($"handle, theme {theme}: the dot and every colour of the wave can be seen ({Theme.Contrast(Theme.HandleDot, ground):0.0} {worst:0.0})", Theme.Contrast(Theme.HandleDot, ground) >= 3 && worst >= 2.9);
            }
            Theme.Apply(0);
            _settings.WaveColor = "lime"; bool limeNow = WaveShades().SequenceEqual(new[] { Color.FromRgb(0xD2, 0xFF, 0x30) });
            _settings.WaveColor = PlayerColor; ShowPlayer(song, null); bool plain = WaveShades().SequenceEqual(new[] { Colors.White });
            var dark = new DrawingVisual(); using (var dc = dark.RenderOpen()) { dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x20, 0x08, 0x50)), null, new Rect(0, 0, 80, 80)); dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x50, 0x10, 0x10)), null, new Rect(0, 0, 80, 40)); }
            var cover = new RenderTargetBitmap(80, 80, 96, 96, PixelFormats.Pbgra32); cover.Render(dark); cover.Freeze();
            ShowPlayer(new Track { Source = "a", Title = "Dark", Artist = "B", Playing = true, Cover = cover }, null); var shades = WaveShades();
            check($"handle: the colours of the cover, light enough on #1A1A1A, white without a cover ({string.Join(" ", shades)})", limeNow && plain && shades.Length == 3 && shades.All(s => Theme.Contrast(s, Color.FromRgb(0x1A, 0x1A, 0x1A)) >= 2.95));
            ShowPlayer(null, null); check("handle: the gradient of the player without a player is white", WaveShades().SequenceEqual(new[] { Colors.White }));
            Theme.Apply(look); ShowPlayer(null, null);

            // the settings
            Expand(); for (int i = 0; i < 100; i++) Frame(Tick); OpenPanel(Big.Settings); PushPage(_themePage, "Тема", "Theme", false); for (int i = 0; i < 200; i++) Frame(Tick); UpdateLayout();
            void Press(FrameworkElement el) => Access.Of(el).Press();
            string wasLang = Loc.Lang; SetLanguage("ru"); _settings.WaveColor = "white"; _syncColors(); UpdateLayout();
            double Middle(FrameworkElement el) => el.TranslatePoint(new Point(el.ActualWidth / 2, 0), _colorRow.Parent as UIElement).X;
            var mids = WaveSpots.Select(s => Middle(s.Circle)).ToList(); double width = ((FrameworkElement)_colorRow.Parent).ActualWidth;
            check($"theme page: nine circles of 24 in one row, 16 from the frame at both ends, evenly apart ({mids[0]:0.0} {width - mids[^1]:0.0})", mids.Count == 9 && WaveSpots.All(s => s.Circle.ActualWidth == 24) && Near(mids[0], 28, 0.6) && Near(width - mids[^1], 28, 0.6) && mids.Zip(mids.Skip(1), (a, b) => b - a).All(d => Near(d, (mids[^1] - mids[0]) / 8, 1)));
            check("theme page: every circle answers over 44 by 44", WaveSpots.All(s => s.Spot.ActualWidth >= 43.9 && s.Spot.ActualHeight >= 43.9));
            check("theme page: the order and the colours of the circles", string.Join(" ", WaveSpots.Take(8).Select(s => ((SolidColorBrush)s.Circle.Fill).Color.ToString().Substring(3))) == "FFFFFF D2FF30 30D158 64D2FF 4259FF BF5AF2 FF6FB5 FF9F0A" && WaveSpots[8].Circle.Fill is LinearGradientBrush);
            check("theme page: it fits without scrolling", ((ScrollViewer)((Border)_themePage).Child).ScrollableHeight < 0.5);
            Press(WaveSpots[1].Spot);
            check("theme page: a click takes the colour at once, a check marks it, a screen reader is told", _settings.WaveColor == "lime" && WaveSpots[1].Check.IsVisible && WaveSpots.Count(s => s.Check.IsVisible) == 1 && Access.Of(WaveSpots[1].Spot).Name() == "Цвет волны: Лайм, выбрано" && Access.Of(WaveSpots[0].Spot).Name() == "Цвет волны: Белый");
            var switches = new List<FrameworkElement>(); void Look(DependencyObject o) { if (o is AGrid g && Access.Of(g)?.On != null) switches.Add(g); for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Look(VisualTreeHelper.GetChild(o, i)); } Look(_themePage);
            Press(switches[0]); bool rowOff = !_settings.WaveWithMusic && _colorRow.Opacity < 0.5 && !_colorRow.IsHitTestVisible && !Access.Of(WaveSpots[0].Spot).Enabled(); Press(switches[0]);
            check("theme page: one switch; without the wave its colours are pale and cannot be chosen", switches.Count == 1 && rowOff && _settings.WaveWithMusic && _colorRow.Opacity == 1);
            var said = switches.Select(s => System.Windows.Automation.AutomationProperties.GetName(s)).ToList();
            check("theme page: the switch has a name: " + string.Join(", ", said), said.SequenceEqual(new[] { "Волна у края экрана" }));
            check("theme page: the frame ends with the colours, no line under them", ((StackPanel)_colorRow.Parent).Children is var rows && rows.Count == 3 && rows[2] == _colorRow);
            {
                // the caption: whole in every language, as is the name of the switch
                var cut = new List<string>(); var lineCounts = new List<string>(); var pageList = (StackPanel)((ScrollViewer)((Border)_themePage).Child).Content; var foot = (TextBlock)pageList.Children[^1]; var nameOf = (TextBlock)((AGrid)((StackPanel)_colorRow.Parent).Children[0]).Children[0];
                foreach (string l in Loc.Languages.Select(l => l.code))
                {
                    SetLanguage(l); UpdateLayout();
                    var free = new TextBlock { Text = foot.Text, FontFamily = foot.FontFamily, FontSize = foot.FontSize, Language = foot.Language, LineHeight = foot.LineHeight, LineStackingStrategy = foot.LineStackingStrategy, TextWrapping = TextWrapping.Wrap };
                    free.Measure(new Size(foot.ActualWidth, double.PositiveInfinity)); double lines = foot.ActualHeight / Ui.LhFootnote; lineCounts.Add($"{l} {lines:0.#}");
                    if (free.DesiredSize.Height > foot.ActualHeight + 0.5 || lines > 2.05 || foot.TranslatePoint(new Point(0, foot.ActualHeight), _pages).Y > _pages.ActualHeight || foot.ActualWidth > pageList.ActualWidth - 2 * CellPadX + 0.5
                        || Ui.Wanted(Ui.Styled(nameOf.Text, Ui.Style.Body, Theme.Text)).Width > nameOf.ActualWidth + 0.5 || l is not ("ru" or "en") && (foot.Text.StartsWith("Light runs") || nameOf.Text.StartsWith("Wave at"))) cut.Add(l);
                }
                SetLanguage("ru"); UpdateLayout();
                check($"theme page: the caption and the name of the switch are whole in all {lineCounts.Count} languages ({string.Join(", ", lineCounts)}) {string.Join(" ", cut)}", lineCounts.Count == 10 && cut.Count == 0);
                check("theme page: the caption says how often the wave comes", foot.Text.Contains($"{WavePeriod:0} секунд"));
            }
            SetLanguage("ar"); UpdateLayout(); bool turned = WaveSpots[0].Circle.TranslatePoint(new Point(12, 0), _root).X > WaveSpots[8].Circle.TranslatePoint(new Point(12, 0), _root).X; SetLanguage(wasLang);
            check("theme page: in Arabic the first colour is at the right", turned);
            OpenPanel(Big.None); Fold();

            // the file
            var old = AppSettings.Parse("{\"Theme\":2}", out string hurt);
            check("a settings file without the handle: on, white", hurt == null && old.Theme == 2 && old.WaveWithMusic && old.WaveColor == "white");
            var kept = AppSettings.Parse(new AppSettings { WaveWithMusic = false, WaveColor = "violet" }.ToJson(), out _);
            check("the switch and the colour are kept, an unknown colour is white", !kept.WaveWithMusic && kept.WaveColor == "violet" && AppSettings.Parse("{\"WaveColor\":\"mud\"}", out _).WaveColor == "white" && AppSettings.Parse("{\"WaveColor\":null}", out _).WaveColor == "white");

            foreach (bool on in new[] { true, false })
            {
                var older = AppSettings.Parse($"{{\"DropInSilence\":false,\"WaveWithMusic\":{(on ? "true" : "false")},\"WaveColor\":\"pink\",\"FromTheFuture\":1}}", out string damage); string json = older.ToJson();
                check($"a settings file with the drop, the wave {(on ? "on" : "off")}: the switch and the colour stay, the drop is gone from it, what is unknown stays", damage == null && older.WaveWithMusic == on && older.WaveColor == "pink" && !json.Contains("DropInSilence") && json.Contains("FromTheFuture"));
            }

            // step 1: who gets a player
            var steered = new HashSet<string>();
            PlayerService.Learn(steered, new[] { ("a", true), ("b", false) }); bool onlyA = steered.SetEquals(new[] { "a" });
            PlayerService.Learn(steered, new[] { ("a", false), ("b", false) }); bool stays = steered.SetEquals(new[] { "a" });
            PlayerService.Learn(steered, new[] { ("b", false) });
            check("an app that takes no command gets no player; one that did keeps it until it is gone", onlyA && stays && steered.Count == 0 && !PlayerService.Steers(false, false, false, false) && PlayerService.Steers(true, false, false, false) && PlayerService.Steers(false, true, false, false));

            // step 1: the gradient under the menu
            var back = new Backdrop(); back.Size(300, 150, 0); back.Step(0, true, true); back.Step(0.5, true, true); back.Time = 3;
            var spots = new[] { (0.1, 0.1), (0.3, 0.5), (0.2, 0.95) }; var seenBefore = spots.Select(p => back.At(p.Item1, p.Item2)).ToList(); double timeBefore = back.Time;
            back.Size(300, 150, 160); var seenAfter = spots.Select(p => back.At(p.Item1, p.Item2)).ToList(); var below = back.At(0.1, 1.6);
            check("the gradient behind the player does not change when the menu opens and goes on under it", seenBefore.SequenceEqual(seenAfter) && back.Time == timeBefore && below.Alpha > 0.5 && back.Height == 310);

            (_settings.WaveWithMusic, _settings.ShowPlayer, _settings.WaveColor, _others) = (wasWave, wasPlayer, wasColor, wasOthers);
            ResetHandle(); SyncItems();
        }

        /// <summary>How bright the light layer is this far from the edge of the screen and from the middle of the handle, 0…1. The body is not in it.</summary>
        double Bright(double fromEdge, double y)
        {
            var bmp = new RenderTargetBitmap((int)HandleLight.W * 4, (int)HandleLight.H * 4, 384, 384, PixelFormats.Pbgra32);
            var one = new DrawingVisual();
            using (var dc = one.RenderOpen()) _light.Paint(dc);
            bmp.Render(one);
            var px = new byte[4];
            bmp.CopyPixels(new Int32Rect((int)((HandleLight.W - fromEdge) * 4), (int)((HandleLight.H / 2 + y) * 4), 1, 1), px, 4, 0);
            return px[3] / 255.0;
        }

        void Silence() { foreach (var a in _audio.AllApps) a.LastSound = default; }

        void ResetHandle()
        {
            if (_filming) StopFilm();
            _filmTimer.Stop(); _film?.Hide();
            _handleTimer.Stop(); RunHandle(false);
            (_act, _planned, _actStops) = (HandleAct.None, HandleAct.None, false);
            _light.Show(-1, 1, 1);
        }

        /// <summary>--snapshot …\\handle-test: only the checks of this file; the report is report.txt in the folder.</summary>
        void HandleTest(string dir)
        {
            var log = new List<string>();
            _awake = true; Spring.Reduced = false; Ptr.Test = _ => new Point(-100, -100);
            for (int i = 0; i < 150; i++) Frame(1 / 60.0);
            HandleChecks((name, ok) => log.Add((ok ? "ok   " : "FAIL ") + name));
            System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "report.txt"), log);
            Application.Current.Shutdown();
        }

        /// <summary>What the handle takes of one processor core: the wave switched off and on, in silence. Four waves long each, the
        /// window is all but invisible and no pointer or sound of the user is touched.</summary>
        async Task HandleLoad(string dir)
        {
            Collapse(); ShowPlayer(null, null); await Task.Delay(1500);
            HandleByHand = false; Opacity = 0.01;
            var me = System.Diagnostics.Process.GetCurrentProcess();
            QueryProcessCycleTime(me.Handle, out ulong spin); var busy = System.Diagnostics.Stopwatch.StartNew();
            while (busy.ElapsedMilliseconds < 500) { }
            QueryProcessCycleTime(me.Handle, out ulong spun); double full = (spun - spin) / busy.Elapsed.TotalSeconds;
            var lines = new List<string>();
            async Task Measure(string what, int first)
            {
                await Task.Delay(first);
                _filmSpent = 0;
                int drawn = _light.Drawn, seen = _film?.Seen ?? 0, made = _film?.Drawn ?? 0;
                QueryProcessCycleTime(me.Handle, out ulong from); var clock = System.Diagnostics.Stopwatch.StartNew();
                await Task.Delay((int)(4 * WavePeriod * 1000));
                QueryProcessCycleTime(me.Handle, out ulong to);
                lines.Add($"{what}: {(to - from) / clock.Elapsed.TotalSeconds / full * 100:0.000} % of a core, {(_film?.Seen ?? 0) - seen} pictures, {(_film?.Drawn ?? 0) - made} of them drawn, {_light.Drawn - drawn} in the panel, {_filmSpent * 1000:0} ms in all to show them, in {clock.Elapsed.TotalSeconds:0} s");
                System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "handle-load.txt"), lines);
            }
            void Again() { ResetHandle(); Silence(); Wake(); }
            _settings.WaveWithMusic = false; Again(); await Measure("the wave off", 1500);
            _settings.WaveWithMusic = true; Again(); await Measure("the wave on, its pictures drawn", 8000);
            Application.Current.Shutdown();
        }
    }
}
