using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>
    /// Global keys: open the panel, switch the microphone, change the volume of the window in front, switch the output
    /// device. Each one can be changed or switched off on the "Горячие клавиши" page of the settings. What a key did
    /// is shown for a moment in a small plate next to the handle; the panel itself does not open.
    /// </summary>
    public sealed partial class OverlayWindow
    {
        /// <summary>Every action: its id in the settings file, its name, its default keys, whether holding repeats it.</summary>
        // Win+Alt+M, Win+Alt+K and Win+Alt+Up/Down are taken by Windows 11 itself
        public static readonly (string id, string ru, string en, string keys, bool repeat)[] HotkeyActions =
        {
            ("panel", "Открыть панель", "Open the panel", "Win+Alt+V", false),
            ("mic", "Микрофон", "Microphone", "Win+Alt+N", false),
            ("up", "Громче активное окно", "Active window louder", "Win+Alt+PageUp", true),
            ("down", "Тише активное окно", "Active window quieter", "Win+Alt+PageDown", true),
            ("mute", "Звук активного окна", "Mute active window", "Win+Alt+End", false),
            ("output", "Следующий выход звука", "Next output device", "Win+Alt+O", false),
        };

        const double FocusStep = 0.05;
        readonly HashSet<int> _hotkeyFailed = new HashSet<int>();   // taken by another program
        int _recording = -1;                                          // the action whose keys are being typed
        readonly List<Action> _hotkeyRows = new List<Action>();

        /// <summary>The keys of an action as stored: "Win+Alt+V", or "" when it is switched off.</summary>
        string KeysOf(int i) => _settings.Hotkeys.TryGetValue(HotkeyActions[i].id, out var k) ? k ?? "" : HotkeyActions[i].keys;

        /// <summary>The keys of the panel action as people read them, for the tray menu.</summary>
        public string PanelHotkey => Pretty(KeysOf(0));

        /// <summary>"Win+Alt+Oem3" → "Win + Alt + `", for text; the settings page draws the same names as keycaps.</summary>
        public static string Pretty(string keys) => string.Join(" + ", KeyNames.Of(keys));

        /// <summary>Modifiers (MOD_* flags) and the virtual key of "Win+Alt+V"; false for "", anything unreadable and keys
        /// that would block typing elsewhere: Shift alone goes only with F1…F24.</summary>
        public static bool ParseKeys(string keys, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(keys)) return false;
            var parts = keys.Split('+');
            foreach (var p in parts.Take(parts.Length - 1))
                mods |= p switch { "Alt" => 1u, "Ctrl" => 2u, "Shift" => 4u, "Win" => 8u, _ => 0u };
            if (mods == 0 || !Enum.TryParse(parts[^1], out Key key)) return false;
            if (mods == 4u && key is < Key.F1 or > Key.F24) return false;
            vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            return vk != 0;
        }

        /// <summary>The keys held now plus a key, as stored: "Ctrl+Shift+F5".</summary>
        static string ComposeKeys(Key key)
        {
            var parts = new List<string>();
            if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) parts.Add("Win");
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) parts.Add("Shift");
            if (key != Key.None) parts.Add(key == Key.Next ? "PageDown" : key == Key.Prior ? "PageUp" : key.ToString());
            return string.Join("+", parts);
        }

        static bool IsModifier(Key k) => k is Key.LWin or Key.RWin or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift;

        void BuildHotkeys()
        {
            BuildOsd();
            // typing new keys on the settings page comes before the keyboard navigation of the panel
            PreviewKeyDown += (_, e) =>
            {
                if (_recording < 0) return;
                e.Handled = true;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Escape) { StopRecording(); return; }
                if (key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None) { SetKeys(_recording, ""); return; }
                if (IsModifier(key)) return;
                string keys = ComposeKeys(key);
                if (!ParseKeys(keys, out uint _, out uint _)) return;   // it would block typing elsewhere
                SetKeys(_recording, keys);
            };
            Deactivated += (_, __) => { if (_recording >= 0) StopRecording(); };
        }

        void RegisterHotkeys()
        {
            if (_test) return;   // a test run must not take the keys of the running app
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            _hotkeyFailed.Clear();
            for (int i = 0; i < HotkeyActions.Length; i++)
            {
                UnregisterHotKey(hwnd, i + 1);
                if (!ParseKeys(KeysOf(i), out uint mods, out uint vk)) continue;
                if (!HotkeyActions[i].repeat) mods |= 0x4000;   // MOD_NOREPEAT: once per press
                if (!RegisterHotKey(hwnd, i + 1, mods, vk))
                {
                    _hotkeyFailed.Add(i);
                    Log.Error("Hotkey " + KeysOf(i), new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                }
            }
            foreach (var p in _hotkeyRows) p();   // the page is built before the first call: it has to learn what is taken
        }

        void UnregisterHotkeys()
        {
            if (_test) return;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            for (int i = 0; i < HotkeyActions.Length; i++) UnregisterHotKey(hwnd, i + 1);
        }

        /// <summary>A global key other than the panel's was pressed.</summary>
        internal void RunHotkey(string id)
        {
            switch (id)
            {
                case "mic":
                    if (!_audio.HasMic) { ShowOsd(IconKind.Mic, null, Loc.S("Нет микрофона", "No microphone"), ""); break; }
                    _audio.Microphones.Scan();   // the panel is closed: nobody has looked which one is in use
                    _audio.Mic.Mute = !_audio.Mic.Mute;
                    ShowOsd(IconKind.Mic, null, _audio.Mic.Mute ? Loc.S("Микрофон выключен", "Microphone off") : Loc.S("Микрофон включён", "Microphone on"), "");
                    break;
                case "up":
                case "down":
                case "mute":
                {
                    var app = FocusedApp(out string name);
                    if (app == null) { ShowOsd(IconKind.AppTile, null, name, Loc.S("нет звука", "no sound")); break; }
                    if (id == "mute") app.Mute = !app.Mute;
                    else app.ChangeVolume(id == "up" ? FocusStep : -FocusStep, id == "up");
                    ShowOsd(IconKind.AppTile, app.Icon, app.Name, app.Mute ? Loc.S("без звука", "muted") : Math.Round(app.Volume * 100) + "");
                    break;
                }
                case "output":
                    _ = SwitchToNext();
                    break;
            }
            Wake();
        }

        async Task SwitchToNext()
        {
            if (!_audio.NextOutput(out var next)) SayOutputRefused();
            else if (next == null) ShowOsd(IconKind.SpeakerWaves, null, Loc.S("Других выходов нет", "No other outputs"), "");
            else if (await SwitchOutput(next.Id)) ShowOsd(IconKind.SpeakerWaves, null, next.Name, "");
        }

        /// <summary>Changes the Windows default output without holding up the interface; a refusal is shown.</summary>
        async Task<bool> SwitchOutput(string id)
        {
            _chosen = id;
            _chosenAt = DateTime.Now;
            bool ok = await _audio.SetDefaultOutput(id);
            if (!ok) SayOutputRefused();
            SyncItems();
            return ok;
        }

        /// <summary>The same for the microphone.</summary>
        async Task<bool> SwitchInput(string id)
        {
            bool ok = await _audio.SetDefaultInput(id);
            if (!ok) ShowOsd(IconKind.Mic, null, Loc.S("Не удалось переключить микрофон", "Couldn’t switch the microphone"), "");
            SyncItems();
            return ok;
        }

        void SayOutputRefused() => ShowOsd(IconKind.SpeakerWaves, null, Loc.S("Не удалось переключить выход", "Couldn’t switch the output"), "");

        /// <summary>The app of the window in front; its program name when it has no sound.</summary>
        AudioApp FocusedApp(out string name)
        {
            name = Loc.S("Это окно", "This window");
            var h = GetForegroundWindow();
            if (h == new WindowInteropHelper(this).Handle) h = _before;
            if (h == IntPtr.Zero) return null;
            GetWindowThreadProcessId(h, out uint pid);
            string path = AudioService.ProcessPath((int)pid);
            if (path != null) name = System.IO.Path.GetFileNameWithoutExtension(path);
            string key = path != null ? "exe:" + path.ToLowerInvariant() : null;
            var app = _audio.AllApps.FirstOrDefault(a => !a.IsSystem && (a.Key == key || a.Pid == pid || a.StreamsByPid.ContainsKey((int)pid)));
            if (app != null) name = app.Name;
            return app != null && (app.Sessions.Count > 0 || _test) ? app : null;
        }

        // ---- the plate that shows what a key did ----

        Border _osd;
        Grid _osdIcon;
        TextBlock _osdName, _osdValue;
        string _said;   // the last message given to a screen reader
        readonly DispatcherTimer _osdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };

        void BuildOsd()
        {
            _osdIcon = new Grid { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center };
            _osdName = Ui.Styled("", Ui.Style.Body, Theme.Text);
            _osdName.TextTrimming = TextTrimming.CharacterEllipsis;
            _osdName.MaxWidth = 190;
            _osdName.Margin = new Thickness(10, 0, 0, 0);
            _osdName.VerticalAlignment = VerticalAlignment.Center;
            _osdValue = Ui.Styled("", Ui.Style.Heading, Theme.Text);
            _osdValue.Margin = new Thickness(10, 0, 0, 0);
            _osdValue.VerticalAlignment = VerticalAlignment.Center;
            _osd = new Border
            {
                Background = Theme.Body, CornerRadius = new CornerRadius(20), Padding = new Thickness(12, 8, 14, 8),
                IsHitTestVisible = false, Opacity = 0, Visibility = Visibility.Collapsed,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _osdIcon, _osdName, _osdValue } },
            };
            Loc.Mirror(_osd);
            Panel.SetZIndex(_osd, 5);
            _root.Children.Add(_osd);
            _osdTimer.Tick += (_, __) =>
            {
                _osdTimer.Stop();
                var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(200));
                fade.Completed += (_, __) => { if (!_osdTimer.IsEnabled) _osd.Visibility = Visibility.Collapsed; };
                _osd.BeginAnimation(OpacityProperty, fade);
            };
        }

        /// <summary>Shows the plate beside the handle (or the open column) for a moment; a new key restarts the time.
        /// With a card open it goes under the card, or above it if there is no room.</summary>
        void ShowOsd(IconKind kind, ImageSource picture, string name, string value)
        {
            _osdIcon.Children.Clear();
            _osdIcon.Children.Add(picture != null ? Ui.Picture(picture, 22) : new VectorIcon(kind, 20, Theme.Ink));
            _osdName.Text = name ?? "";
            _osdValue.Text = value ?? "";
            _osdValue.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            _osd.Visibility = Visibility.Visible;
            var size = Ui.Wanted(_osd);
            Canvas.SetLeft(_osd, Edge - (_dropBody ? HandleW : Math.Max(_colW.Value, HandleW)) - 12 - size.Width);
            double top = _dropBody ? _colCY.Value + DropH / 2 + 12 : _colCY.Value - size.Height / 2;   // under a drop of news
            // clear of the cards that are out
            var cards = new List<(double Top, double Bottom)>();
            if (_cardW.Value > 24) cards.Add((_cardTop.Value - (_tabDown ? 0 : _tab.Value), _cardBottom.Value + (_tabDown ? _tab.Value : 0)));
            double news = _colCY.Value + _colH.Value / 2 - ButtonUp(1);
            if (_newsW.Value > 24) cards.Add((news - DropH / 2, news + DropH / 2));
            if (cards.Count > 0)
            {
                bool Free(double t) => t >= 0 && t + size.Height <= WinH && cards.All(c => t >= c.Bottom + 11.9 || t + size.Height <= c.Top - 11.9);
                var places = cards.SelectMany(c => new[] { c.Bottom + 12, c.Top - 12 - size.Height });
                top = (_cardW.Value > 24 ? places : places.Prepend(top)).Where(Free).DefaultIfEmpty(top).First();
            }
            Canvas.SetTop(_osd, top);
            _osd.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Spring.Reduced ? 0 : 120)));
            _osdTimer.Stop();
            _osdTimer.Start();
            Tell(string.IsNullOrEmpty(value) ? _osdName.Text : _osdName.Text + ", " + value);
        }

        /// <summary>Gives a message to a screen reader. The window tells it, as the plate comes and goes; of messages
        /// that come quickly, like those of a held volume key, only the last one is read out.</summary>
        void Tell(string text)
        {
            _said = text;
            UIElementAutomationPeer.FromElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, text, "EdgeMixer.Message");
        }

        // ---- the settings page ----

        FrameworkElement _keysPage;
        readonly List<(FrameworkElement row, Func<Marquee> name)> _keyNames = new List<(FrameworkElement, Func<Marquee>)>();

        // a keycap: as high as the small round buttons, at least as wide, with a corner that fits into the one of the frame
        const double KeycapH = Dim.Button, KeycapRadius = 8, KeycapPad = 8, KeycapGap = 4, KeycapMark = 18, WindowsSign = 13;
        const double ManyKeysPad = 6, ManyKeysGap = 2;   // all four modifiers and a key: closer, for the sake of the name beside them
        const double KeysRowW = SettingsTotalW - PanelPadL - G - 2 * CellPadX;

        /// <summary>A shortcut as keycaps. They read from left to right in every language, like the keys on the keyboard.</summary>
        static StackPanel Keycaps(string keys, Brush ink)
        {
            var names = KeyNames.Of(keys);
            bool many = names.Length > 4;
            var caps = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight };
            foreach (string name in names)
            {
                FrameworkElement sign = name == "Win"
                    ? new VectorIcon(IconKind.Windows, WindowsSign, ink) { VerticalAlignment = VerticalAlignment.Center }
                    : KeyNames.IsMark(name) ? KeycapSign(name, ink) : Ui.CapCentred(Ui.T(name, Ui.FsFootnote, ink), KeycapH);
                sign.HorizontalAlignment = HorizontalAlignment.Center;
                double pad = many ? ManyKeysPad : KeycapPad;
                caps.Children.Add(new Border
                {
                    Height = KeycapH, MinWidth = KeycapH, CornerRadius = new CornerRadius(KeycapRadius), Background = Theme.Keycap,
                    Padding = new Thickness(pad, 0, pad, 0), Margin = new Thickness(caps.Children.Count == 0 ? 0 : many ? ManyKeysGap : KeycapGap, 0, 0, 0), Child = sign,
                });
            }
            return caps;
        }

        /// <summary>A mark is small in its line, so it is drawn larger. One at the top (` and ') comes half of the way to the middle,
        /// or it would touch the edge; a comma and a full stop stay low, higher up a comma would look like an apostrophe.</summary>
        static TextBlock KeycapSign(string mark, Brush ink)
        {
            var t = Ui.CapCentred(Ui.T(mark, KeycapMark, ink, Ui.Medium), KeycapH);
            var seen = new FormattedText(mark, Loc.Culture, FlowDirection.LeftToRight, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), KeycapMark, ink, 1).BuildGeometry(new Point()).Bounds;
            double above = seen.IsEmpty ? 0 : KeycapH / 2 - (t.Margin.Top + seen.Top + seen.Height / 2);
            if (above > 0) t.RenderTransform = new TranslateTransform(0, Math.Round(above / 2));
            return t;
        }

        /// <summary>In place of the keycaps while the keys are typed.</summary>
        static Border RecordingPlate(string text) => new Border
        {
            Height = KeycapH, CornerRadius = new CornerRadius(KeycapRadius), Background = Theme.Chip, BorderBrush = Theme.Focus, BorderThickness = new Thickness(1.5),
            Padding = new Thickness(9, 0, 9, 0), Child = Ui.CapCentred(Ui.T(text, Ui.FsBody, Theme.Ink), KeycapH - 3),
        };

        bool StepKeyNames(double dt)
        {
            bool moving = false;
            foreach (var (row, name) in _keyNames) moving |= name()?.Step(dt, _keys && _focus == row) == true;
            return moving;
        }

        FrameworkElement BuildHotkeysPage()
        {
            var list = new StackPanel();
            for (int i = 0; i < HotkeyActions.Length; i++)
            {
                int index = i;
                var (_, ru, en, _, _) = HotkeyActions[i];
                Border line = null;
                if (i > 0) { line = Separator(); list.Children.Add(line); }
                bool first = i == 0, last = i == HotkeyActions.Length - 1;
                var row = new ABorder
                {
                    Height = CellRowH, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    CornerRadius = new CornerRadius(first ? CellRadius : 0, first ? CellRadius : 0, last ? CellRadius : 0, last ? CellRadius : 0),
                };
                var g = new Grid { Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                g.Children.Add(words);
                var keysAt = new Border { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gap, 0, 0, 0) };
                Grid.SetColumn(keysAt, 1);
                g.Children.Add(keysAt);
                row.Child = g;
                string said = "";
                Marquee runs = null;
                bool over = false;
                void Paint()
                {
                    string keys = KeysOf(index);
                    bool rec = _recording == index, taken = !rec && keys.Length > 0 && _hotkeyFailed.Contains(index);
                    string takenNote = Loc.S("Занято другой программой", "Taken by another program");
                    said = rec ? Loc.S("Нажмите клавиши", "Press keys") : keys.Length == 0 ? Loc.S("Нет", "None") : Pretty(keys) + (taken ? ", " + takenNote : "");
                    keysAt.Child = rec ? RecordingPlate(said) : keys.Length == 0 ? Ui.Styled(said, Ui.Style.Body, Theme.Text3) : Keycaps(keys, taken ? Theme.Warning : Theme.Text);
                    // the keys are never cut: a name that has no room beside them runs under the pointer, as other long names do
                    double room = KeysRowW - Gap - Ui.Wanted(keysAt.Child).Width;
                    TextBlock Name() => RowTitle(Loc.S(ru, en));
                    words.Children.Clear();
                    runs = Ui.Wanted(Name()).Width > room ? new Marquee(Name, room, Ui.LhBody) { Hot = over } : null;
                    words.Children.Add(runs ?? (UIElement)Name());
                    if (taken) words.Children.Add(Ui.Styled(takenNote, Ui.Style.Footnote, Theme.Warning));
                }
                row.MouseEnter += (_, __) => { over = true; if (runs != null) { runs.Hot = true; Wake(); } };
                row.MouseLeave += (_, __) => { over = false; if (runs != null) { runs.Hot = false; Wake(); } };
                _keyNames.Add((row, () => runs));
                Paint();
                _hotkeyRows.Add(Paint);
                Loc.Changed += Paint;
                Ui.Click(row, () => { if (_recording == index) StopRecording(); else StartRecording(index); }, LightRow(row, row, line));
                var acc = Access.Of(row);
                acc.Radius = CellRadius;
                acc.Name = () => Loc.S(ru, en) + ", " + said;
                list.Children.Add(row);
            }
            var page = new StackPanel { Background = Brushes.Transparent };
            page.Children.Add(Cell(list));
            page.Children.Add(SectionFooter(
                "Нажмите на строку и введите сочетание. Esc — отмена, Backspace — отключить.",
                "Click a row and press the keys. Esc cancels, Backspace turns it off."));
            return new Border { Background = Theme.Page, VerticalAlignment = VerticalAlignment.Stretch, Child = Ui.Scroll(page) };
        }

        void StartRecording(int i)
        {
            _recording = i;
            UnregisterHotkeys();   // the old keys must reach this window, not run their action
            Activate();
            Focus();
            foreach (var p in _hotkeyRows) p();
        }

        void StopRecording()
        {
            if (_recording < 0) return;
            _recording = -1;
            RegisterHotkeys();
            foreach (var p in _hotkeyRows) p();
        }

        /// <summary>Gives the action new keys; another action that had them loses them.</summary>
        void SetKeys(int i, string keys)
        {
            for (int j = 0; j < HotkeyActions.Length; j++)
                if (j != i && keys.Length > 0 && KeysOf(j) == keys) _settings.Hotkeys[HotkeyActions[j].id] = "";
            _settings.Hotkeys[HotkeyActions[i].id] = keys;
            Persist();
            StopRecording();
        }

        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    }
}
