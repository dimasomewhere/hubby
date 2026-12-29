using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>--snapshot …\stay-test: these checks alone, then how much of the processor the resting column takes.</summary>
        async Task StayTest(string dir)
        {
            var log = new List<string>();
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            _awake = true; Spring.Reduced = false; Ptr.Test = el => _root.TranslatePoint(new Point(-100, -100), el);
            void Run(int frames) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); }
            SetLanguage("ru"); SetTheme(0); Collapse(); Run(300);
            try { StayChecks(Check, Run); } catch (Exception ex) { Check("exception: " + ex, false); }
            var me = System.Diagnostics.Process.GetCurrentProcess();
            async Task Measure(string what)
            {
                _awake = false; Wake(); await Task.Delay(2500);
                me.Refresh(); var from = me.TotalProcessorTime; int slept = 0; string when = ""; var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 160; i++) { await Task.Delay(50); if (i % 14 == 0) AudioTick(); if (!_awake) slept++; if (i % 4 == 0) when += _awake ? "x" : "."; }
                me.Refresh(); log.Add($"ok   {what}: {(me.TotalProcessorTime - from).TotalSeconds / clock.Elapsed.TotalSeconds * 100:0.00} % of a core, the frames sleep {slept * 100 / 160} % of the time {when}");
            }
            for (int round = 0; round < 2; round++)
            {
                _settings.AlwaysShown = false; Collapse(); await Measure("folded");
                _settings.AlwaysShown = true; KeepShown(() => false); await Measure("resting column");
                Rouse(); await Measure("open column");
            }
            File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
        }

        /// <summary>--snapshot …\stay-pic: the settings and the section of the version.</summary>
        async Task StayShots(string dir)
        {
            void Run(int frames) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); }
            _awake = true;
            _settings.AlwaysShown = true;
            async Task Shot(string name, string tongue, int theme, bool left, bool page)
            {
                _testH = 820; _settings.LeftEdge = left; SetLanguage(tongue); SetTheme(theme); Placement(); Expand(); OpenPanel(Big.Settings); foreach (var r in _resync) r(); OpenSection(page ? _updatePage : _playerPage, false); Run(300); UpdateLayout(); await Task.Delay(150);
                Snap(dir, name); OpenPanel(Big.None); Run(100);
            }
            await Shot("ru", "ru", 0, false, false); await Shot("ru-page", "ru", 0, false, true); await Shot("ar", "ar", 2, true, false); await Shot("de", "de", 2, false, false);
        }

        void StayChecks(Action<string, bool> check, Action<int> run)
        {
            static bool Near(double a, double b, double e = 0.6) => Math.Abs(a - b) < e;
            double height = _testH ?? 800; bool wasLeft = _settings.LeftEdge; int wasTheme = _settings.Theme;
            var away = new Point(-900, 500);
            void Leave() { PollAt(away); _leaveAt = DateTime.Now.AddSeconds(-9); PollAt(away); run(300); UpdateLayout(); }
            bool Column() => _expanded && Near(_colW.Value, Dim.ColW) && Near(_colH.Value, ColumnNow) && _cardW.Value < 1 && !PanelOpen;
            Point On() => new Point(Edge - Dim.ColW / 2, _colCY.Value + _colH.Value / 2 - ButtonUp(1));
            _testH = 1000; _settings.LeftEdge = false; Placement();
            try
            {
                StayRowChecks(check, run);
                _settings.AlwaysShown = false; Collapse(); run(300); KeepShown(() => false); run(200);
                bool folds = !_expanded; Expand(); run(200); Leave();
                check("stay: off, the column folds as before", folds && !_expanded && Near(_colW.Value, HandleW));
                check("stay: a settings file from before has it off", !AppSettings.Parse("{\"Theme\":2}", out _).AlwaysShown);
                _settings.AlwaysShown = true;
                check("stay: the switch is kept", AppSettings.Parse(System.Text.Json.JsonSerializer.Serialize(_settings), out _).AlwaysShown);
                bool active = IsActive;   // an earlier check may have left the window in front
                KeepShown(() => false); run(300);
                check("stay: on, the column opens by itself, without hints, keys and the focus", Column() && _rest && !_keys && _hint < 0 && IsActive == active);
                Leave(); check("stay: it stays with the pointer away", Column() && _rest);
                check("stay: at rest nothing moves", !Frame(1 / 60.0) && !Frame(1 / 60.0));
                PollAt(On()); PollAt(On()); run(200);
                check($"stay: a button opens its card as usual", !_rest && _extra == Extra.Devices && _cardW.Value > 50);
                Leave(); check("stay: the card closes, the column stays", Column() && _rest && _extra == Extra.None);
                Expand(); OpenPanel(Big.Settings); run(300); bool settings = PanelOpen; Leave();
                check("stay: so do the settings", settings && Column() && _rest);
                Expand(); StartKeys(); run(60); Fold(); run(200);
                check("stay: Escape and the shortcut give the keys back, the column stays", Column() && !_keys && _focus == null);
                foreach (var (left, theme, high) in new[] { (true, 2, 1000.0), (false, 3, 700), (true, 0, 1000) })
                {
                    _settings.LeftEdge = left; _testH = high; Placement(); SetTheme(theme); Renew(); run(300); UpdateLayout();   // the tick of the sound renews it
                    check($"stay: another edge, theme or screen ({(left ? "left" : "right")}, {theme}, {high:0}: {_colCY.Value - _colH.Value / 2:0.0} … {_colCY.Value + _colH.Value / 2:0.0} of {WinH:0.0}, {_colH.Value:0.0}/{ColumnNow:0.0} {_rest})", Column() && _rest && _colCY.Value + _colH.Value / 2 <= WinH + 0.6 && _colCY.Value - _colH.Value / 2 >= -0.6);
                }
                _settings.LeftEdge = false; _testH = 1000; Placement(); run(300);
                KeepShown(() => true); Leave();
                check("stay: a game or a film on the whole screen folds it", !_expanded && Near(_colW.Value, HandleW));
                KeepShown(() => true); run(60); bool stillFolded = !_expanded; Expand(); run(200); bool byHand = Column(); Leave();
                check("stay: over it the panel opens and folds by hand", stillFolded && byHand && !_expanded);
                KeepShown(() => false); run(300); check("stay: afterwards it is back", Column() && _rest);
                PollAt(On()); KeepShown(() => true); PollAt(On()); run(60); check("stay: it does not fold under the pointer", _expanded);
                KeepShown(() => false); _settings.AlwaysShown = false; Leave();
                check("stay: switched off, it folds again", !_expanded && Near(_colW.Value, HandleW));
            }
            finally
            {
                _settings.AlwaysShown = false; _taken = false; Collapse();
                _testH = height; _settings.LeftEdge = wasLeft; Placement(); SetTheme(wasTheme); run(300);
            }
        }

        /// <summary>The column on a screen of 820, the switch in "Панель", and "Обновления" without an update.</summary>
        void StayRowChecks(Action<string, bool> check, Action<int> run)
        {
            static IEnumerable<T> Of<T>(DependencyObject d) where T : DependencyObject => Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(d)).Select(i => System.Windows.Media.VisualTreeHelper.GetChild(d, i)).SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(Of<T>(c)));
            static string Name(FrameworkElement e) => System.Windows.Automation.AutomationProperties.GetName(e);
            double was = _testH ?? 800; string tongue = Loc.Lang; var bad = new List<string>(); bool on = _settings.CheckUpdates;
            _testH = 820; Placement(); Expand(); OpenPanel(Big.Settings); run(300);
            foreach (var (l, left) in from l in Loc.Languages from e in new[] { false, true } select (l.code, e))
            {
                _settings.LeftEdge = left; Placement(); SetLanguage(l); run(30); UpdateLayout();
                if (_sideView.ScrollableHeight > 0.5) bad.Add($"{l} scrolls {_sideView.ScrollableHeight:0.0}");
                foreach (var t in Of<System.Windows.Controls.TextBlock>(_side).Where(t => t.IsVisible && t.TextWrapping == TextWrapping.NoWrap && t.Text.Length > 0))
                {
                    double want = Ui.Wanted(new System.Windows.Controls.TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, Language = t.Language }).Width;
                    if (want > t.ActualWidth + 0.5) bad.Add($"{l} «{t.Text}» {want:0} in {t.ActualWidth:0}");
                }
            }
            check($"stay: the column of the settings fits a screen of 820 in every language at both edges ({SettingsH:0}) " + string.Join(", ", bad.Take(5)), bad.Count == 0 && SettingsH == 712);
            _settings.LeftEdge = false; Placement(); SetLanguage("ru"); run(30); UpdateLayout();
            OpenSection(_buttonsPage, false); run(5); UpdateLayout();
            var blocks = ((System.Windows.Controls.StackPanel)ScrollOf(_buttonsPage).Content).Children.OfType<FrameworkElement>().ToList();
            var names = Of<FrameworkElement>(blocks[0]).Where(e => Access.Of(e) != null).ToList();
            check("stay: the switch is the first of its section, in a frame of its own, over the buttons", names.Count == 1 && Name(names[0]) == "Отображать всегда" && Access.Of(names[0]).On() == false && blocks[1] is System.Windows.Controls.TextBlock { Text: "Кнопки" });
            Access.Of(names[0]).Press(); bool turned = _settings.AlwaysShown && Access.Of(names[0]).On() == true; Access.Of(names[0]).Press();
            check("stay: it turns the setting on and off", turned && !_settings.AlwaysShown);
            if (!HasUpdate)
            {
                Access.Of(_sections[0].Row).Press(); run(5); UpdateLayout();
                var sw = Of<FrameworkElement>(((System.Windows.Controls.Grid)((System.Windows.Controls.Border)_updatePage).Child).Children[0]).Where(e => Access.Of(e) != null).ToList();
                check("stay: without an update the section has the version, the button that asks and the switch, no buttons at the bottom and no dot",
                    _page == _updatePage && _updateName.Text == "Hubby " + _update.Current && sw.Count == 2 && sw[0] == _updateButton && _updateButton.IsVisible && Name(sw[1]) == "Проверять обновления" && !_updateFeet.IsHitTestVisible && !_updateFeet.IsVisible && !_sectionDot.IsVisible);
                OpenSection(_playerPage, false);
            }
            else check("stay: the page is checked without an update", false);
            _settings.CheckUpdates = on; OpenPanel(Big.None); Collapse(); _testH = was; SetLanguage(tongue); Placement(); run(300);
        }
    }
}
