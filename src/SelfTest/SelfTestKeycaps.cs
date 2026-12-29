using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>Checks and pictures of the shortcuts page: the names of the keys, the keycaps and the room beside them.</summary>
    public sealed partial class OverlayWindow
    {
        const string FiveKeys = "Win+Ctrl+Alt+Shift+PageDown";

        /// <summary>Every key that can be recorded has a name people know, and the settings keep the one they had.</summary>
        static void KeyNameChecks(Action<string, bool> check)
        {
            // both words of a key that has two: either may stand in a settings file
            var words = Enum.GetNames<Key>().Where(w => !IsModifier(Enum.Parse<Key>(w)) && ParseKeys("Ctrl+" + w, out _, out _)).ToList();
            string was = Loc.Lang;
            var odd = new List<string>();
            foreach (var (code, _, _) in Loc.Languages)
            {
                Loc.Set(code);
                foreach (string w in words)
                {
                    string shown = Pretty("Ctrl+" + w), name = KeyNames.Of(Enum.Parse<Key>(w));
                    bool raw = name == w && name.Length > 1 && !(w[0] == 'F' && int.TryParse(w[1..], out _)) && !Plain.Contains(w);
                    if (shown != "Ctrl + " + name || name.Trim().Length == 0 || name.Length > 11 || raw || name.StartsWith("Oem", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Dbe")) odd.Add($"{code} {w}: {name}");
                }
            }
            Loc.Set("ru");
            check($"all {words.Count} words for keys have a readable name in every language, none is \"Oem…\" " + string.Join(", ", odd.Take(6)), words.Count > 150 && odd.Count == 0);
            var want = new Dictionary<string, string>
            {
                ["Oem3"] = "`", ["OemTilde"] = "`", ["OemMinus"] = "-", ["OemPlus"] = "=", ["Oem4"] = "[", ["OemOpenBrackets"] = "[", ["Oem6"] = "]", ["OemCloseBrackets"] = "]",
                ["Oem5"] = "\\", ["OemPipe"] = "\\", ["Oem102"] = "\\", ["OemBackslash"] = "\\", ["Oem1"] = ";", ["OemSemicolon"] = ";", ["Oem7"] = "'", ["OemQuotes"] = "'",
                ["OemComma"] = ",", ["OemPeriod"] = ".", ["Oem2"] = "/", ["OemQuestion"] = "/", ["Return"] = "Enter", ["Enter"] = "Enter", ["Back"] = "Backspace",
                ["Capital"] = "Caps", ["CapsLock"] = "Caps", ["Snapshot"] = "PrtSc", ["PrintScreen"] = "PrtSc", ["Scroll"] = "ScrLk", ["Space"] = "Пробел", ["D0"] = "0", ["D9"] = "9",
                ["NumPad5"] = "Num 5", ["Multiply"] = "Num *", ["Add"] = "Num +", ["Subtract"] = "Num -", ["Divide"] = "Num /", ["Decimal"] = "Num .", ["Prior"] = "PgUp", ["PageUp"] = "PgUp",
                ["Next"] = "PgDn", ["PageDown"] = "PgDn", ["Insert"] = "Ins", ["Delete"] = "Del", ["Up"] = "↑", ["Down"] = "↓", ["Left"] = "←", ["Right"] = "→", ["F13"] = "F13", ["V"] = "V",
            };
            var wrong = want.Where(p => Pretty("Win+Alt+" + p.Key) != "Win + Alt + " + p.Value).Select(p => p.Key + ": " + Pretty("Win+Alt+" + p.Key)).ToList();
            check($"{want.Count} keys are named as on the keyboard, by either of their words " + string.Join(", ", wrong), wrong.Count == 0);
            check("the plus of the number pad is one key, not a break between two", KeyNames.Of("Ctrl+Add").SequenceEqual(new[] { "Ctrl", "Num +" }) && KeyNames.Of("").Length == 0);
            Loc.Set(was);
        }

        // keys whose word is what stands on the keyboard
        static readonly HashSet<string> Plain = new HashSet<string>
        {
            "Enter", "Tab", "Pause", "Home", "End", "Sleep", "Clear", "Select", "Print", "Help", "Attn", "Play", "Zoom", "NoName", "Space", "CrSel", "ExSel",
        };

        /// <summary>The names, the notes and the keycaps of the rows on the open shortcuts page.</summary>
        List<(ABorder row, Border keysAt, StackPanel words)> KeyRowParts() => _keyNames.Select(k =>
        {
            var row = (ABorder)k.row; var g = (Grid)row.Child;
            return (row, g.Children.OfType<Border>().Single(), g.Children.OfType<StackPanel>().Single());
        }).ToList();

        void RepaintKeys() { foreach (var p in _hotkeyRows) p(); }

        void KeycapChecks(Action<string, bool> check, Action<int> run)
        {
            var saved = new Dictionary<string, string>(_settings.Hotkeys);
            var (tongue, side, look) = (Loc.Lang, _settings.LeftEdge, Theme.Current);
            OpenPanel(Big.Settings); OpenSection(_keysPage, false); run(150);
            static List<Border> Caps(Border keysAt) => ((StackPanel)keysAt.Child).Children.OfType<Border>().ToList();
            Rect Seen(FrameworkElement el, Visual of) => el.TransformToAncestor(of).TransformBounds(new Rect(el.RenderSize));
            static string Read(IEnumerable<Border> caps) => string.Join(" ", caps.Select(c => c.Child is TextBlock t ? t.Text : c.Child is VectorIcon { Kind: IconKind.Windows } ? "Win" : "?"));

            // what is typed is kept as before and only shown differently
            SetLanguage("ru"); _settings.Hotkeys.Clear();
            SetKeys(0, "Win+Alt+Oem3"); SetKeys(1, "Ctrl+Add"); RepaintKeys(); run(5); UpdateLayout();
            var parts = KeyRowParts();
            check("the settings keep the word of the key, the page shows its sign", _settings.Hotkeys["panel"] == "Win+Alt+Oem3" && ParseKeys("Win+Alt+Oem3", out uint mods, out uint vk) && mods == 9 && vk == 0xC0
                && Read(Caps(parts[0].keysAt)) == "Win Alt `" && Access.Of(parts[0].row).Name() == "Открыть панель, Win + Alt + `" && Read(Caps(parts[1].keysAt)) == "Ctrl Num +");
            var small = Caps(parts[0].keysAt);
            check("a keycap: 28 high, at least 28 wide, corners of 8, no frame, 4 to the next one, a mark in 18 and a word in 13", small.All(c => c.ActualHeight == 28 && c.ActualWidth >= 28 && c.CornerRadius.TopLeft == 8 && c.BorderThickness.Left == 0 && c.Background == Theme.Keycap)
                && small.Skip(1).All(c => c.Margin.Left == 4) && ((TextBlock)small[2].Child).FontSize == 18 && ((TextBlock)small[1].Child).FontSize == 13 && ((VectorIcon)small[0].Child).Width == 13);

            double Low(string mark) { var t = KeycapSign(mark, Theme.Text); return (t.RenderTransform as TranslateTransform)?.Y ?? 0; }
            check($"` and ' come nearer to the middle of the keycap, a comma and a full stop stay low ({Low("`")} {Low("'")} {Low(",")} {Low(".")})", Low("`") > 0 && Low("'") > 0 && Low(",") == 0 && Low(".") == 0);

            // keycaps differ from the row at rest, under the pointer and pressed
            var flat = new List<string>();
            foreach (int t in new[] { 0, 2, 3 })
            {
                Theme.Apply(t);
                Color Over(Color top, Color under) => Color.FromRgb((byte)(under.R + (top.R - under.R) * top.A / 255), (byte)(under.G + (top.G - under.G) * top.A / 255), (byte)(under.B + (top.B - under.B) * top.A / 255));
                var ground = Over(Theme.Cell.Color, t == 3 ? Color.FromRgb(0x40, 0x40, 0x40) : Theme.Bg.Color);
                foreach (var (state, lit) in new[] { ("rest", ground), ("hover", Over(Theme.CellHover.Color, ground)), ("pressed", Over(((SolidColorBrush)Theme.Pressed(Theme.CellHover)).Color, ground)) })
                {
                    var cap = Over(Theme.Keycap.Color, lit);
                    if (Math.Abs(cap.R - lit.R) < 7) flat.Add($"{t} {state} {cap} on {lit}");
                }
            }
            Theme.Apply(look);
            check("keycaps are seen on a row at rest, under the pointer and pressed in every theme " + string.Join(", ", flat), flat.Count == 0);

            // every language at both edges: five keys everywhere, then the usual ones and a taken row
            var off = new List<string>(); int cut = 0, whole = 0;
            foreach (bool left in new[] { false, true })
            {
                _settings.LeftEdge = left; Placement();
                foreach (var (code, _, _) in Loc.Languages)
                {
                    SetLanguage(code);
                    foreach (var action in HotkeyActions) _settings.Hotkeys[action.id] = FiveKeys;
                    _hotkeyFailed.Add(1); RepaintKeys(); run(5); UpdateLayout();
                    foreach (var (row, keysAt, words) in KeyRowParts())
                    {
                        string at = $"{code}{(left ? " left" : "")} {Access.Of(row).Name()}";
                        var caps = Caps(keysAt);
                        var places = caps.Select(c => c.TranslatePoint(new Point(), row).X).ToList();
                        var all = Seen(keysAt, row); var name = (FrameworkElement)words.Children[0];
                        double end = Loc.Rtl ? 0 : row.ActualWidth;
                        // in its own coordinates a row always reads from its start: 16 are left at its end
                        double rest = row.ActualWidth - all.Right;
                        if (Read(caps) != "Win Ctrl Alt Shift PgDn") off.Add(at + " order");
                        if (Math.Abs(rest - 16) > 0.1) off.Add($"{at} ends at {rest:0.0}");
                        if (row.ActualHeight != 44 || words.ActualHeight > 40) off.Add(at + " height");
                        // on the screen the keys go from left to right in every language
                        var screen = caps.Select(c => c.TransformToAncestor(this).TransformBounds(new Rect(c.RenderSize)).Left).ToList();
                        if (!screen.SequenceEqual(screen.OrderBy(x => x))) off.Add(at + " mirrored");
                        if (caps.Any(c => c.Child is TextBlock t && t.ActualWidth + 0.5 < Ui.Wanted(Ui.T(t.Text, t.FontSize, t.Foreground)).Width)) off.Add(at + " a key is cut");
                        var named = Seen(name, row);
                        if (named.Left < 15.9 || named.Right > all.Left - 9.9) off.Add($"{at} name {named.Left:0} to {named.Right:0}, keys from {all.Left:0}");
                        if (name is Marquee) cut++; else whole++;
                        if (name is TextBlock plain && plain.ActualWidth + 0.5 < Ui.Wanted(Ui.Styled(plain.Text, Ui.Style.Body, plain.Foreground)).Width) off.Add(at + " a name is cut without running");
                        if (words.Children.Count == 2 && Ui.Wanted(words.Children[1]).Width > all.Left - 26) off.Add($"{at} the note is cut");
                    }
                    // the usual keys leave room for every name
                    _settings.Hotkeys.Clear(); RepaintKeys(); run(5); UpdateLayout();
                    foreach (var (row, keysAt, words) in KeyRowParts())
                        if (words.Children[0] is not TextBlock || Caps(keysAt).Count != 3) off.Add($"{code} the usual keys push {Access.Of(row).Name()}");
                    _hotkeyFailed.Clear();
                }
            }
            check($"five keys fit in ten languages at both edges, from left to right, 16 from the edge of the frame ({whole} names whole, {cut} run) " + string.Join("; ", off.Take(6)), off.Count == 0 && whole > cut);

            // a long name runs under the pointer
            _settings.LeftEdge = side; Placement(); _settings.Hotkeys["up"] = _settings.Hotkeys["down"] = FiveKeys;
            // whichever language still has a name that is too long beside five keys
            foreach (var l in Loc.Languages) { SetLanguage(l.code); RepaintKeys(); run(5); UpdateLayout(); if (KeyRowParts().Any(k => k.words.Children[0] is Marquee)) break; }
            var (longRow, _, longWords) = KeyRowParts().FirstOrDefault(k => k.words.Children[0] is Marquee) is { words: not null } one ? one : KeyRowParts()[2];
            var runner = longWords.Children[0] as Marquee;
            run(120); bool still = runner?.Offset == 0;
            PointAt(longRow, true); run(120); bool ran = runner?.Offset > 0; PointAt(longRow, false); run(60);
            check($"a name without room runs under the pointer and comes back ({runner?.Runs} {still} {ran} {runner?.Offset:0.0})", runner != null && still && ran && runner.Offset == 0);

            // taken, typed and none
            SetLanguage("ru"); _settings.Hotkeys.Clear(); _hotkeyFailed.Add(1); RepaintKeys(); run(5); UpdateLayout();
            var taken = KeyRowParts()[1]; var red = Caps(taken.keysAt);
            check("taken keys are red with a second line under the name, the row is as high as the others", red.All(c => c.Child is TextBlock t ? t.Foreground == Theme.Warning : ((VectorIcon)c.Child).Brush == Theme.Warning)
                && taken.words.Children.Count == 2 && ((TextBlock)taken.words.Children[1]).Text == "Занято другой программой" && taken.row.ActualHeight == 44 && KeyRowParts().Count(r => r.words.Children.Count == 2) == 1);
            StartRecording(1); run(5); UpdateLayout();
            var plate = KeyRowParts()[1];
            check("while keys are typed the plate stands there, as high as a keycap", plate.keysAt.Child is Border { ActualHeight: 28, CornerRadius.TopLeft: 8, BorderThickness.Left: 1.5, Child: TextBlock { Text: "Нажмите клавиши" } } && plate.words.Children.Count == 1);
            StopRecording(); _hotkeyFailed.Clear(); _settings.Hotkeys["mic"] = ""; RepaintKeys(); run(5); UpdateLayout();
            var none = KeyRowParts()[1];
            check("an action without keys says so, without a keycap", none.keysAt.Child is TextBlock { Text: "Нет" } && Access.Of(none.row).Name() == "Микрофон, Нет" && Math.Abs(none.row.ActualWidth - Seen(none.keysAt, none.row).Right - 16) < 0.1);

            _settings.Hotkeys.Clear(); foreach (var kv in saved) _settings.Hotkeys[kv.Key] = kv.Value;
            SetLanguage(tongue); RepaintKeys(); OpenPanel(Big.None); run(150);
        }

        /// <summary>--snapshot …\\keys-test: only the checks of this file, in a few seconds; the report is report.txt in the folder.</summary>
        void KeycapTest(string dir)
        {
            var log = new List<string>();
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            _awake = true; Spring.Reduced = false; Ptr.Test = _ => new Point(-100, -100);
            void Run(int frames) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); _root.UpdateLayout(); }
            Expand(); Run(150); SetLanguage("ru"); SetTheme(0);
            KeyNameChecks(Check); KeycapChecks(Check, Run);
            System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "report.txt"), log);
        }

        /// <summary>--snapshot …\\keys1 … keys3 (dark, light, glass; can run at the same time): the shortcuts page with few and many keys, a taken row, one under the pointer and one being typed.</summary>
        async Task KeycapShots(Func<string, int, Task> shot, int part)
        {
            Ptr.Test = _ => new Point(-1, -1);
            Expand(); await Task.Delay(700);
            foreach (var (tongue, look, left) in from l in new[] { new[] { 0, 2, 3 }[part] } from t in new[] { "ru", "ar", "ja", "es" } from e in new[] { false, true } select (t, l, e))
            {
                string at = $"{new[] { "dark", "", "light", "glass" }[look]}-{tongue}-{(left ? "left" : "right")}";
                _settings.LeftEdge = left; Placement(); SetTheme(look); SetLanguage(tongue);
                _settings.Hotkeys.Clear();
                foreach (var (id, keys) in new[] { ("panel", "Win+Alt+Oem3"), ("up", FiveKeys), ("down", FiveKeys), ("mute", ""), ("output", "Ctrl+Alt+Space") }) _settings.Hotkeys[id] = keys;
                _hotkeyFailed.Clear(); _hotkeyFailed.Add(1); _hotkeyFailed.Add(3); RepaintKeys();
                OpenPanel(Big.Settings); OpenSection(_keysPage, false);
                PointAt(KeyRowParts()[0].row, true); await shot("many-" + at, 900); PointAt(KeyRowParts()[0].row, false);
                _settings.Hotkeys.Clear(); _settings.Hotkeys["mute"] = "Ctrl+Shift+Up"; _settings.Hotkeys["output"] = "Ctrl+OemComma"; _hotkeyFailed.Clear();
                StartRecording(1); await shot("usual-" + at, 300); StopRecording();
                OpenPanel(Big.None); await Task.Delay(500);
            }
        }
    }
}
