using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>
    /// Transparent, click-through strip on the right screen edge. Everything visible is drawn on it:
    /// the collapsed handle, the liquid column with volume rings, the detail card and the settings panel.
    /// </summary>
    public sealed partial class OverlayWindow : Window
    {
        const double WinW = 580;
        const double HandleW = 6, HandleH = 52;
        const double G = Dim.G, Gap = Dim.Gap, Group = Dim.Group, Ring = Dim.Ring;

        // hover card: padding + title row + slider + padding. To the eye it is CardEdge above the letters, CardInside down to the
        // line of the slider and CardEdge under it; the rows are taller than what is seen in them, so the numbers are smaller.
        const double CardPadL = Dim.CardEdge, CardPadR = G;   // the straight side joins the column
        const double SliderH = 22, CardPadV = Dim.CardEdge - (SliderH - 4) / 2;
        const double TitleRow = 24, CardPadTop = 18;   // the letters are 11 tall, in the middle of the row
        const double TitleLift = 7;   // the letters sit low in their line box: this much under it puts them in the middle
        const double CardW = 244;
        // the card is just the title and the volume slider; the slider shows the percent itself while it moves
        const double CardH = CardPadTop + TitleRow + SliderH + CardPadV;
        // several windows of one app with sound: a subtitle, then a label + slider per window
        const double SubH = 18, StreamLabelH = Ui.LhBody, StreamGap = 6;
        const double DeviceRowH = 36;
        const double NameW = CardW - CardPadL - CardPadR, ChevronW = 12 + Dim.Tight;   // room for the name of an output device
        // the actions under "⋯": rows without a frame, on the card itself. Their words begin where the cover and the name do and
        // their switches end with the slider: the menu is moved off the rounded side by as much as that side has more padding.
        const double MenuShift = CardPadL - CardPadR, MenuW = CardW - MenuShift, MenuRowH = 40, MenuPadX = CardPadR;
        const double MenuLit = 4, MenuRadius = 10;   // the row under the pointer: this far from the edges of the menu
        const double PinGap = 8;   // between the app name, the pin and the dots
        const double DotsW = 15;   // what the eye sees of the "⋯" button
        // to the eye CardEdge from the line of the slider to the first letters, and from the last ones to the end of the card
        const double MenuTop = 0, MenuEnd = 10;
        const double RoutesPad = MenuLit, RoutesEnd = 2;   // around the list of outputs in the menu; its rows are lower than those of the menu
        /// <summary>The app's own output can be chosen (Windows 10 21H2 and later); the self-test always has it.</summary>
        bool Routes => _test || AudioRouting.Available;
        bool RouteRow => Routes && IsApp(_cardApp);
        /// <summary>The rows of the menu, without the list of outputs. System sounds and the microphone have "Скрыть из панели" alone.</summary>
        int MenuRows => RouteRow ? 4 : _cardApp == null || IsApp(_cardApp) ? 3 : 1;
        double MenuH => MenuRows * MenuRowH + (MenuRows - 1) * (1 + _rowMore);
        // A card that would end a little above the end of the column gets that much longer: the rows of its menu, or of the list of
        // outputs, share it, so that the room over the first and under the last one stays as it is:
        // this much more between the words of two rows.
        double _rowMore, _outMore;
        static readonly TimeSpan UndoGuard = TimeSpan.FromMilliseconds(300);

        // settings panel: the title, the body and the footer (Ring high, like the gear) as in the other big panels
        const double SettingsTotalW = 448;
        const double PanelPadL = Dim.CardEdge;
        // iOS-style grouped lists: cells of 44 px rows with titles only; related rows share a cell, the space between the
        // cells separates the groups.
        const double CellRowH = 44, CellRadius = Dim.FrameRadius, CellPadX = Dim.FramePad;
        // The chevron of a row fills 10 by 6 of its box: from the edge of the box to what is seen there are 5 when it points aside, 3 when it points down
        const double ChevBox = 16, ChevAside = 5, ChevDown = 3;
        const double FooterTop = 5, FooterBottom = 4;   // footnote under a cell: nearer to it than to the next one, which is CardEdge below its letters
        const double BlockTop = 24, BlockBottom = 8;     // the title of a block: from what is above it and to its own frame
        // as high as the first page needs, the longest one. Only a low screen makes a page scroll.
        const double SettingsBodyH = UpdateH + 10 * CellRowH + 5 + 4 * Dim.FrameGap + FooterTop + 2 * Ui.LhFootnote + FooterBottom   // the footnote of Discord has two lines
                                     + BlockTop - FooterBottom + Ui.LhSection + BlockBottom;                                      // "Внешний вид"
        const double SettingsH = Dim.PanelBody + SettingsBodyH + Dim.PanelFooter;

        /// <summary>Size of the open panel, column included. Settings have a fixed height; the mixer and the devices are as tall as
        /// their rows need, the column folds down into them. An open panel may grow but never shrinks. On a screen too low for them both get the height there is and scroll.</summary>
        double PanelW => _bigShown == Big.Mixer ? MixerPanel.TotalW : SettingsTotalW;
        double PanelH => Math.Min(Math.Max(_keptH, PanelNeeds), MaxPanelH);
        double PanelNeeds => _bigShown == Big.Settings ? SettingsH
            : _bigShown == Big.Mixer ? _mixer.Needed : _devicesPanel.Needed;
        double _keptH;   // the greatest height since the panel was opened
        double MaxPanelH => Math.Max(200, WinH - 20);

        static double Edge => WinW;

        /// <summary>Free-standing text (tabs, option captions) is nudged in so it lines up optically with text inside shapes.</summary>
        const double TextInset = 4;

        readonly AudioService _audio = new AudioService();
        readonly AppSettings _settings;
        readonly PlayerService _player;

        readonly Canvas _root = new Canvas();
        readonly LiquidShape _shape = new LiquidShape();
        readonly Canvas _itemsLayer = new Canvas();
        readonly List<RingItem> _items = new List<RingItem>();
        readonly Dictionary<string, RingItem> _byKey = new Dictionary<string, RingItem>();

        // every structural motion uses the same spring
        readonly Spring _colW = new Spring(HandleW, Motion.K, Motion.D, 0.05);
        readonly Spring _colH = new Spring(HandleH, Motion.K, Motion.D, 0.05);
        readonly Spring _colCY = new Spring(0, Motion.K, Motion.D, 0.05);
        readonly Spring _cardW = new Spring(0, Motion.K, Motion.D, 0.05);
        readonly Spring _cardTop = new Spring(0, Motion.K, Motion.D, 0.05);
        readonly Spring _cardBottom = new Spring(0, Motion.K, Motion.D, 0.05);
        readonly Spring _gearRot = new Spring(0, Motion.K, Motion.D, 0.05);
        readonly Spring _settingsFade = new Spring(0, Motion.K, Motion.D, 0.002);
        readonly Spring _topShare = new Spring(1, Motion.K, Motion.D, 0.002), _bottomShare = new Spring(1, Motion.K, Motion.D, 0.002);   // see LiquidShape
        double _cardFull = CardW;
        readonly Spring _cardR = new Spring(Dim.CardRadius, Motion.K, Motion.D, 0.05);

        bool _pinTop, _pinBottom;   // hover card ends flush with the column top / bottom

        /// <summary>What has grown out of the column: the card of a ring, of the battery or the play button, or a big panel.</summary>
        enum CardMode { None, Hover, Devices, Player, Vpn, Hint, Panel }
        CardMode _lastMode = CardMode.None;

        /// <summary>The card belongs to a footer button: the pointer is (or was last) on it.</summary>
        enum Extra { None, Devices, Player, Vpn }
        Extra _extra;

        enum Big { None, Settings, Mixer, Devices }
        Big _big, _bigShown = Big.Settings;   // the open panel; the second one is kept while the panel folds away
        bool PanelOpen => _big != Big.None;
        double _fullH;                        // the panel counts as grown from here on: a new row does not hide it again

        readonly DevicesStrip _strip = new DevicesStrip();
        readonly PlayerCard _playerCard = new PlayerCard();
        readonly MixerPanel _mixer = new MixerPanel();
        readonly DevicesPanel _devicesPanel = new DevicesPanel();
        readonly Tween _stripOut = new Tween(0);   // the rings of the devices card fade while the panel grows out of it

        /// <summary>The footer button a big panel belongs to, counted from the bottom.</summary>
        static int ButtonOf(Big b) => b == Big.Mixer ? 2 : b == Big.Devices ? 1 : 0;

        bool _expanded, _deviceListOpen, _awake;
        RingItem _hovered;
        AudioApp _cardApp;
        DateTime? _leaveAt, _handleAt;
        bool _handleBlocked;   // the pointer came to the handle for something else; it has to leave first
        DateTime _graceUntil = DateTime.MinValue;
        TimeSpan? _lastFrame;
        int _pollCount;

        RingItem _dragItem;
        double _dragStartY, _dragStartVol;
        bool _dragMoved;

        // chrome
        Grid _gear;
        RingBase _gearBase;
        RotateTransform _gearRotT;
        VectorIcon _gearIcon, _backIcon;
        readonly ScaleTransform _gearScaleT = new ScaleTransform(), _backScaleT = new ScaleTransform();
        readonly RotateTransform _backRotT = new RotateTransform(-180);
        Grid _placeholder;

        // hover card
        Grid _hc;
        TextBlock _hcTitle;
        AudioApp _titleOf;   // whose name it shows
        Grid _hcTitleBox;
        /// <summary>In place of the title: the name of the output device, or one of an app that is too long. Runs under the pointer.</summary>
        Marquee _hcTitleRun;
        (string Text, double Room) _titleFor;
        bool _titleHot;
        readonly List<(FrameworkElement row, Marquee name)> _outputNames = new List<(FrameworkElement, Marquee)>();
        VectorIcon _hcChevron;
        double _hcTop;       // hover-card content top: the open card's top, kept while it closes
        DockPanel _hcTitleBtn;
        Grid _hcInner;
        Border _hcMore, _hcMenu;
        VectorIcon _hcPinMark;
        Toggle _hcPinSwitch, _hcHeardSwitch;
        TextBlock _hcHiddenNote, _hcHideText, _hcUndoText;
        Border _hcRoute, _hcRouteLine, _hcKeepLine, _hcHeardLine, _hcHide;
        AGrid _hcKeep, _hcHeard;
        readonly SolidColorBrush _moreInk = new SolidColorBrush(), _undoInk = new SolidColorBrush();
        bool _menuOpen, _moreLit, _moreOnArt;
        DateTime? _hiddenAt;   // when the app was hidden: its card offers to bring it back until the pointer leaves it
        string _menuKey;        // the app whose state the card shows
        /// <summary>0…1: the actions are shown; the app is hidden and "Вернуть" has replaced "Скрыть из панели"; the pin beside the name.</summary>
        readonly Tween _menuT = new Tween(0), _undoT = new Tween(0), _pinT = new Tween(0);
        readonly Tween _silentT = new Tween(0);   // 1: muted, the slider is at 0
        FrameworkElement _hcValues;
        StackPanel _hcStreams;
        TextBlock _hcSub;
        double _subW;   // measured width of the subtitle, once
        string _streamSig = "";
        readonly List<(AudioStream Stream, TextBlock Label, MiniSlider Slider)> _streamRows = new List<(AudioStream, TextBlock, MiniSlider)>();
        List<AudioStream> _testStreams;   // snapshot mode only: two fake windows to lay out the multi-window card
        StackPanel _hcDevices;
        MiniSlider _hcSlider;
        VolumeIcon _hcVolIcon;
        List<AudioService.OutputDevice> _devices = new List<AudioService.OutputDevice>();
        // the outputs of the app itself, rolled down under the row "Вывод"
        bool _routeOpen;
        readonly Tween _routeT = new Tween(0);
        AGrid _hcRouteBtn;
        Border _hcRouteFold;       // as high as the list is rolled down
        AGrid _hcBelow;            // the place under the row: the other rows or the list
        StackPanel _hcRest;        // the other rows
        StackPanel _hcRoutes;
        RotateTransform _routeTurn;
        /// <summary>The place of the rows under "Вывод".</summary>
        double RestH => Math.Max(0, MenuH - MenuRowH - Math.Round(_rowMore / 2) - 1);
        /// <summary>The list takes their place; the card grows only by what does not fit there.</summary>
        /// <summary>As much as the outputs need, so that no empty room is left under them.</summary>
        double RoutesH => _hcRoutes is { Children.Count: > 0 } ? Math.Min(_listRoom, _hcRoutes.Children.Count * DeviceRowH + (_hcRoutes.Children.Count - 1) * _outMore) + RoutesPad + RoutesEnd : RestH;
        ScrollViewer _deviceScroll, _routeScroll;
        /// <summary>What an open list of outputs or microphones may take: it opens downwards, the card above it stays where it is, and what does not fit is scrolled to.</summary>
        double _listRoom = double.PositiveInfinity;
        double DevicesH => Math.Min(_listRoom, Math.Max(1, _devices.Count) * DeviceRowH + Math.Max(0, _devices.Count - 1) * _outMore);
        string _routeKey;          // the app whose output the menu shows now
        TextBlock _hcRouteValue;
        string _routeId, _routeName;   // the device of the app in the menu, null when it follows Windows
        void RouteText() { if (_hcRouteValue != null) _hcRouteValue.Text = _routeName ?? Loc.S("Системный", "Default"); }

        // settings panel
        Grid _sc;
        readonly bool _test;   // snapshots and the self-test: sample apps, nothing is read from or written to the real settings
        readonly List<Action> _resync = new List<Action>();   // repaint each control from _settings

        readonly DispatcherTimer _pollTimer;
        readonly DispatcherTimer _audioTimer;

        public OverlayWindow(bool test = false)
        {
            _test = test;
            _settings = test ? new AppSettings() : AppSettings.Load();
            _audio.Use(_settings, Persist);
            _solo = new Solo(_settings.SoloMuted, a => _settings.SoloHeard.Contains(a.PinKey));
            _player = new PlayerService(Dispatcher) { Sounding = id => _audio.IsSounding(_audio.AppBySource(id)), Chosen = IsPlayerApp };
            _player.Changed += SyncPlayer;
            _vpn = new VpnService(Dispatcher);
            if (test) (_vpn.Open, _vpn.Choose, _vpn.Probe) = (_ => { }, (_, __, done) => done(true), s => System.Threading.Tasks.Task.FromResult<int?>(s.Port > 0 ? s.Port : null));   // the checks never touch the VPN of this computer, its programs and servers
            _playerCard.Command += c => _player.Send(c, _playerCard.Track?.Source);
            _playerCard.SeekTo += (t, to) => _player.Seek(t.Source, to);
            _playerCard.OpenSource += () => _open(_playerCard.Track, _playerCard.App);
            if (test) Theme.WindowsContrast = () => false;   // the checks and pictures do not depend on this computer
            UseUpdates(test ? TestUpdates(null, NewTestFolder()) : new UpdateService(AppSettings.Dir, System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Hubby-update")));
            Theme.Apply(Theme.Resolve(_settings.Theme));
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, __) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(FollowWindows));   // after WPF has read the new colours
            Loc.Set(_settings.Language);
            // Chinese and Japanese share characters that are drawn differently: the language picks the font
            void Script() => Language = System.Windows.Markup.XmlLanguage.GetLanguage(Loc.Culture.Name);
            Script();
            Loc.Changed += Script;
            // honour Windows "Animation effects" (Settings → Accessibility → Visual effects)
            Spring.Reduced = !SystemParameters.ClientAreaAnimation;
            SystemParameters.StaticPropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
                {
                    Spring.Reduced = !SystemParameters.ClientAreaAnimation;
                    SettleHandle();
                }
                if (e.PropertyName == nameof(SystemParameters.HighContrast)) FollowWindows();
            };

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Title = Program.AppName;
            // Text: ClearType smoothing (the panels under the text are opaque, so the layered window can use it),
            // glyphs and layout snapped to whole pixels so text never lands between pixels and goes soft.
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Fixed);
            RenderOptions.SetClearTypeHint(_root, ClearTypeHint.Enabled);
            UseLayoutRounding = true;
            Placement();

            Content = _root;
            _root.Children.Add(_shape);
            _shape.MouseLeftButtonDown += (_, __) =>   // a click on the handle itself opens it, but not in a game
            {
                if (_expanded || InGame()) return;
                bool offer = _dropOut && _dropNews?.About is UpdateNews { Done: false };
                ShowPanel();
                if (offer) OpenUpdate();
            };
            _root.Children.Add(_itemsLayer);
            BuildChrome();
            BuildHoverCard();
            BuildPlayerMenu();
            BuildSettings();
            BuildDrop();
            BuildHints();
            KeepUpright();
            BuildHotkeys();   // before the panel's own keys: typing new keys must reach the settings page first
            BuildKeys();
            // background scan, so the battery page opens with its devices (after Loaded: the dispatcher is running then)
            Loaded += (_, __) => { PrimeBatteries(); if (!_test && _settings.DiscordVoices) UseDiscord(true); };
            // AirPods announce their level every few seconds: refresh the open card when it changes
            BatteryService.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (DevicesOpen) RefreshBatteries(); }));
            _batteryTimer.Tick += (_, __) => { if (DevicesOpen) RefreshBatteries(); else _batteryTimer.Stop(); };
            _lowTimer.Tick += (_, __) => { if (!DevicesOpen) RefreshBatteries(); };
            if (!_test) _lowTimer.Start();

            _colCY.Snap(AnchorCenter());
            Theme.Changed += ApplyGlass;
            ApplyGlass();

            _pollTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
            _pollTimer.Tick += (_, __) => Poll();
            _audioTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _audioTimer.Tick += (_, __) => AudioTick();

            SourceInitialized += (_, __) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
            };
            Loaded += (_, __) =>
            {
                if (_test) return;
                WatchLongReads();
                _audio.Refresh();
                _ = _player.Start();
                _vpn.Watch(true);   // once, so the button is there when the panel opens for the first time
                _vpn.Watch(_expanded);
                _pollTimer.Start();
                _audioTimer.Start();
                WatchDevices();
                WatchUpdates();
                Wake();
            };
            _uiSettings.TextScaleFactorChanged += (_, __) => Dispatcher.BeginInvoke(new Action(Placement));
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, __) => Dispatcher.BeginInvoke(new Action(Placement));
            Closed += (_, __) =>
            {
                if (_solo.On) { _solo.End(_audio.AllApps); Persist(); }
                _audio.Dispose();
            };
        }

        /// <summary>A reading of the charge that must not be cut off (G435): the program waits for its end before it closes, is updated or the computer sleeps.</summary>
        void WatchLongReads()
        {
            BatteryService.AllowLongReads();
            Microsoft.Win32.PowerModeChangedEventHandler power = (_, e) =>
            {
                if (e.Mode == Microsoft.Win32.PowerModes.Suspend) BatteryService.HaltReads();
                else if (e.Mode == Microsoft.Win32.PowerModes.Resume && !_closed) BatteryService.ResumeReads();
            };
            Microsoft.Win32.SystemEvents.PowerModeChanged += power;
            Closed += (_, __) => { _closed = true; Microsoft.Win32.SystemEvents.PowerModeChanged -= power; BatteryService.HaltReads(); };
        }
        volatile bool _closed;

        void Placement()
        {
            var wa = WorkArea();
            _zoom = Zoom(_testH ?? wa.Height);
            _root.LayoutTransform = _zoom == 1 ? Transform.Identity : new ScaleTransform(_zoom, _zoom);
            Ui.Sharpen(this);
            Left = _settings.LeftEdge ? wa.Left : wa.Right - WinW * _zoom;
            Top = wa.Top;
            Width = WinW * _zoom;
            Height = _testH ?? wa.Height;
            ApplySide();
            _shape.Width = WinW;
            _shape.Height = WinH;
            // the frame loop sleeps while collapsed: move the handle to the new work area and wake it to redraw
            if (!_expanded) _colCY.Snap(AnchorCenter());
            Wake();
        }

        /// <summary>
        /// The work area of the panel's monitor in this window's units. SystemParameters.WorkArea is measured with the
        /// scale Windows had when the app started, so it goes wrong once the scale of the screen is changed.
        /// </summary>
        Rect WorkArea()
        {
            var px = MonitorOf(Monitors()).Area;
            var dpi = VisualTreeHelper.GetDpi(this);
            return new Rect(px.Left / dpi.DpiScaleX, px.Top / dpi.DpiScaleY, px.Width / dpi.DpiScaleX, px.Height / dpi.DpiScaleY);
        }

        /// <summary>The monitors as Windows numbers them; the self-test has its own.</summary>
        List<(string Name, System.Drawing.Rectangle Area, bool Main)> Monitors() => _testMonitors
            ?? System.Windows.Forms.Screen.AllScreens.Select(s => (s.DeviceName, s.WorkingArea, s.Primary)).OrderBy(s => s.DeviceName, StringComparer.Ordinal).ToList();
        List<(string Name, System.Drawing.Rectangle Area, bool Main)> _testMonitors;

        /// <summary>The chosen one, or the main one while that is not connected.</summary>
        (string Name, System.Drawing.Rectangle Area, bool Main) MonitorOf(List<(string Name, System.Drawing.Rectangle Area, bool Main)> all)
        {
            int i = all.FindIndex(m => m.Name == _settings.Monitor);
            return all[Math.Max(0, i >= 0 ? i : all.FindIndex(m => m.Main))];
        }

        // Everything is laid out for the right edge. At the left one the root is mirrored as a whole, and what is to be
        // read (text, icons, sliders) is turned back in its own place. Points of the pointer are taken in the root, so
        // the code that compares them with the layout does not know the side.
        void ApplySide()
        {
            bool left = _settings.LeftEdge;
            var flow = left ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (_root.FlowDirection == flow) return;
            _root.FlowDirection = flow;
            // ">" folds the panel into the right edge; at the left one it would look like the "‹" next to it that goes one page back
            _backIcon.Kind = left ? IconKind.Close : IconKind.ChevronDown;
            _backIcon.Margin = new Thickness(left ? 0 : 2, 0, 0, 0);
            // its button is mirrored, "‹" has to stay "‹"
            _navIcon.Margin = new Thickness(left ? 2 : -2, 0, 0, 0);
            ((RotateTransform)_navIcon.RenderTransform).Angle = left ? -90 : 90;
        }

        /// <summary>What is not mirrored with the root.</summary>
        void KeepUpright()
        {
            foreach (var el in new FrameworkElement[] { _gear, _batBtn, _mixBtn, _vpnBtn, _playerCard.Button, _playerCard, _mixer, _devicesPanel, _placeholder, _hintCard }
                         .Concat(_hc.Children.OfType<FrameworkElement>().Where(c => c.ReadLocalValue(FlowDirectionProperty) == DependencyProperty.UnsetValue)))
                el.FlowDirection = FlowDirection.LeftToRight;
        }

        /// <summary>The part of an element that the growing body has uncovered, given for the right edge.</summary>
        static Geometry Reveal(FrameworkElement el, Rect r, double radius)
        {
            if (el.Parent is FrameworkElement { FlowDirection: FlowDirection.RightToLeft } && el.FlowDirection == FlowDirection.LeftToRight) r.X = el.Width - r.Right;
            return new RectangleGeometry(r, radius, radius);
        }

        /// <summary>A card that is not mirrored has more room at its left, where the rounded end is at the right edge: it
        /// moves by the difference at the left one.</summary>
        double Turned(FrameworkElement el) => el == _mixer ? _settings.LeftEdge != Loc.Rtl ? MixerPanel.PadMore : 0   // its rows are mirrored with the language
            : !_settings.LeftEdge ? 0 : el == _playerCard ? PlayerCard.PadMore : el == _hintCard ? CardPadL - CardPadR : el == _devicesPanel ? DevicesPanel.PadMore : 0;

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            Placement();
        }

        /// <summary>The height of the window in the units of the panel.</summary>
        double WinH => (double.IsNaN(Height) ? WorkArea().Height : Height) / _zoom;

        // "Text size" of Windows. The panel is drawn around its text, so all of it grows, like on a screen with a larger scale.
        double _zoom = 1;
        readonly Windows.UI.ViewManagement.UISettings _uiSettings = new Windows.UI.ViewManagement.UISettings();
        internal double? _testText;

        /// <summary>The text size, but never so large that less than this many units of height are left: the column needs
        /// them for the three fixed volumes, the player, two apps and its buttons.</summary>
        const double LeastH = 550;
        double Zoom(double height)
        {
            double text = _testText ?? (_test ? 1 : _uiSettings.TextScaleFactor);
            return Math.Clamp(text, 1, Math.Max(1, height / LeastH));
        }
        /// <summary>Where the collapsed handle sits: below the middle of the screen.</summary>
        double AnchorCenter() => WinH * 0.7;

        /// <summary>The expanded column keeps its bottom here and grows upwards when more apps appear.</summary>
        double ColumnBottom() => AnchorCenter() + (2 * G + 4 * Ring + 3 * Gap + Group + 2 * FooterStep + Ring) / 2;   // the VPN button and the player do not move it

        /// <summary>The column footer, from the bottom: gear (0), devices (1), mixer (2), VPN (3).</summary>
        const double FooterStep = Ring + Gap;
        double FooterH => (_vpnShown ? 3 : 2) * FooterStep + Ring;
        /// <summary>How far the centre of a footer button is above the column's end.</summary>
        double ButtonUp(int k) => G + Ring / 2 + k * FooterStep;

        double ItemOffset(int i) => G + i * FooterStep + Ring / 2;

        /// <summary>The player stands below the main volume, system sounds and the microphone, above the apps.</summary>
        readonly Spring _playerOff = new Spring(0, Motion.K, Motion.D, 0.05), _playerIn = new Spring(0, Motion.K, Motion.D, 0.002);

        /// <summary>The height of the column as it is. The app that plays stands in for the player.</summary>
        double ColumnNow => ColumnHeight(_merged != null ? LiveCount - 1 : Math.Max(1, LiveCount));

        /// <param name="n">volume rings; the player comes on top of them</param>
        double ColumnHeight(int n)
        {
            if (!_playerShown) n--;
            double items = (n + 1) * Ring + n * Gap;
            return G + items + Group + FooterH + G;
        }

        // ------------------------------------------------------------------ public entry points (tray)

        public void ShowPanel()
        {
            _graceUntil = DateTime.Now.AddSeconds(4);
            Expand();
        }

        public void ShowSettings()
        {
            _graceUntil = DateTime.Now.AddSeconds(6);
            Expand();
            OpenPanel(Big.Settings);
        }

        public void ShowMixer()
        {
            _graceUntil = DateTime.Now.AddSeconds(6);
            Expand();
            OpenPanel(Big.Mixer);
        }

        // ------------------------------------------------------------------ state changes

        void Expand()
        {
            _handleAt = null;
            _leaveAt = null;
            if (_expanded) return;
            _expanded = true;
            _audio.Refresh();
            _audio.Microphones.Open();
            SyncPlayer();   // first: the app that plays has the place of the player
            SyncItems();
            StartHints();
            _ = _player.Refresh();
            if (!_test) _vpn.Watch(true);
            Wake();
        }

        void Collapse()
        {
            _expanded = _owed = _listsOwed = false;   // it is read anew when the panel opens
            _restAt = null;
            _audio.Microphones.Close();
            _reachUntil = default;
            if (_onEdge) _handleBlocked = true;   // folded by a key: the edge opens it again only once the pointer has been away
            _vpn.Watch(false);
            SeenNews();
            LeaveHints();
            StopRecording();   // or the shortcuts stay off and the next keys pressed are taken as new ones
            SetHovered(null);
            _playerCard.Pointed = false;
            _ringUnder = null;
            _big = Big.None;
            ShowNavBack(false, false);   // the panel closed by itself on a sub-page: drop the "‹" with it
            _leaveAt = null;
            EndKeys();
            Wake();
        }

        void SetHovered(RingItem it)
        {
            if (_extra == Extra.Vpn) OpenServers(false);
            if (_extra != Extra.None) { _extra = Extra.None; _strip.SetHot(null); Wake(); }
            if (_hovered == it) return;
            var left = _hovered;
            _hovered = it;
            _menuOpen = _routeOpen = false;
            _hiddenAt = null;
            // a hidden app stayed while its card was open; now it goes
            if (left != null && _settings.IsHidden(left.App.PinKey)) SyncItems();
            _deviceListOpen = false;
            Wake();
        }

        /// <summary>Opens the card of the battery or the play button. It stays until the pointer moves on to a ring or
        /// to another footer button.</summary>
        void SetExtra(Extra x)
        {
            if (_extra == x || PanelOpen) return;
            if (x == Extra.Player && _merged != null) { SetHovered(_items.FirstOrDefault(i => !i.Removing && i.App == _merged)); return; }
            SetHovered(null);
            _extra = x;
            if (x == Extra.Devices)
            {
                // the last known list shows at once (no wait for the scan); the scan then updates it in place
                _strip.Show(_testBatteries ?? _lastBatteries ?? new List<BatteryDevice>());
                RefreshBatteries();
                _batteryTimer.Start();
            }
            Wake();
        }

        /// <summary>The card with the rings or the panel with the names is open.</summary>
        bool DevicesOpen => _expanded && (_extra == Extra.Devices || _big == Big.Devices);

        void ShowDevices(List<BatteryDevice> list)
        {
            _strip.Show(list);
            if (_big == Big.Devices) _devicesPanel.Show(list, opening: false);
        }

        void SyncPlayer()
        {
            if (_test && _testPlays == null) return;
            var (track, second) = _test ? _testPlays() : (_player.Track, _player.Others);
            var app = _audio.AppPlaying(track);
            // an app that was only known by its sound is still the one while it is paused
            if (app == null && track is { Playing: false } && track.Source == _mainTrack?.Source && _audio.AllApps.Contains(_mainApp)) app = _mainApp;
            var others = new Dictionary<AudioApp, Track>();
            foreach (var t in second)
            {
                var its = _audio.AppBySource(t.Source) ?? _others.FirstOrDefault(o => o.Value.Source == t.Source && _audio.AllApps.Contains(o.Key)).Key;
                if (its != null && its != app && IsApp(its)) others.TryAdd(its, t);
            }
            // another track of the same app changes no place; another player would, and the open menu would move from under the pointer
            if (Held && (app != _mainApp || !others.Keys.ToHashSet().SetEquals(_others.Keys))) { _owed = true; return; }
            _others = others;
            ShowPlayer(track, app);
        }

        Func<(Track First, IReadOnlyList<Track> Others)> _testPlays;   // the self-test: what Windows says that plays
        Track _mainTrack;      // of the player
        AudioApp _mainApp;
        /// <summary>The other apps that play or are paused: each has the mark on its ring and the player in its card.</summary>
        Dictionary<AudioApp, Track> _others = new Dictionary<AudioApp, Track>();

        void ShowPlayer(Track track, AudioApp app)
        {
            (_mainTrack, _mainApp) = (track, app);
            FeedPlayer();
            if (_expanded && !Held && ToMerge() != _merged) SyncItems();
            Wake();
        }

        /// <summary>The player is one element: it shows the track of the app whose card is open.</summary>
        void FeedPlayer()
        {
            // the player's own card is open: what lay under the pointer before it does not matter
            var app = _hovered?.App ?? (_cardW.Value > 4 && _lastMode != CardMode.Player && _extra != Extra.Player ? _cardApp : null);
            var track = TrackOf(app);
            if (track == null)
            {
                if (app != null && _playerCard.Merged && _headT.Value > 0.01) return;   // it still fades out of the card
                (track, app) = (_mainTrack, _mainApp);
            }
            // in the card of an app it gives only the track and the buttons, also while the first app has the player in a button of its own
            bool within = _merged != null || app != null && app != _mainApp, turns = within != _playerCard.Merged;
            _playerCard.Merged = within;
            if (!ReferenceEquals(track, _playerCard.Track) || app != _playerCard.App) _playerCard.Show(track, app, turns);
            WearCover();
        }

        /// <summary>The gradient takes the colours of the cover; once nothing plays it leaves as it is.</summary>
        void WearCover() { if (_playerCard.Track is Track t) _playerCard.Backdrop.Wear(_settings.CoverColors ? t.Cover : null); }

        // ------------------------------------------------------------------ the app that plays is the player

        /// <summary>The app whose ring stands in the place of the player; null: the player has a button of its own.</summary>
        AudioApp _merged;

        /// <summary>Its track is in its card and a click on its ring pauses. False if another app has begun to play while the card is open.</summary>
        bool PlaysIn(AudioApp app) => TrackOf(app) != null;

        /// <summary>The first app has its track in its card only while its ring stands for the player; the others always, unless the player is switched off.</summary>
        Track TrackOf(AudioApp app) => app == null || !_playerShown ? null : app == _mainApp ? _merged == null ? null : _mainTrack : _others.TryGetValue(app, out var t) ? t : null;

        bool _testApart;   // the self-test: the player keeps its own button
        AudioApp ToMerge() => !_testApart && _playerShown && _mainTrack != null && _mainApp is AudioApp a && IsApp(a) && !_settings.IsHidden(a.PinKey) && _audio.AllApps.Contains(a) ? a : null;

        void SettleMerged()
        {
            var to = ToMerge();
            // an app that was just hidden stays until its card is closed
            if (to == null && _merged != null && _playerShown && _hovered?.App == _merged && _settings.IsHidden(_merged.PinKey) && _audio.AllApps.Contains(_merged)) to = _merged;
            if (to == _merged) return;
            _merged = to;
            if (_hovered == null) _menuKey = null;   // the next card shows its state at once; an open one changes smoothly
        }

        void OpenSettings(bool open) => OpenPanel(open ? Big.Settings : Big.None);

        /// <summary>A big panel grows out of its button, the gear or the mixer, and folds back into it.</summary>
        void OpenPanel(Big b)
        {
            if (b == _big) return;
            SeenNews();
            AutomationProperties.SetName(_gear, b != Big.None ? Loc.S("Закрыть", "Close") : Loc.S("Настройки", "Settings"));
            if (b == Big.None)
            {
                _cameFrom = _big == Big.Mixer ? _mixBtn : _big == Big.Devices ? _batBtn : _gear;
                _big = b;
                ShowNavBack(false);
                SyncItems();
                Wake();
                return;
            }
            _stripOut.Snap(_extra == Extra.Devices ? 1 : 0);
            _stripOut.Go(0, 140, always: true);
            SetHovered(null);
            _focus = _cameFrom = null;   // the keyboard goes into the panel
            ResetPages();
            if (b == Big.Mixer) _mixer.Show(MixerList(), opening: true, _over.FirstOrDefault());
            if (b == Big.Mixer && _over.Count > 0) _cameFrom = _mixer.SliderOf(_over[0]);   // the keyboard starts there too
            if (b == Big.Devices) _devicesPanel.Show(_testBatteries ?? _lastBatteries ?? new List<BatteryDevice>(), opening: true);
            _big = _bigShown = b;
            _keptH = 0;
            _fullH = PanelH;
            if (b == Big.Settings)
            {
                ShowUpdate();
                if (HasUpdate && !_update.Postponed) OpenUpdatePage(false);
                if (_update.DueInSettings) _ = _update.Check();
            }
            if (b == Big.Devices) { RefreshBatteries(); _batteryTimer.Start(); }
            if (_cardW.Value < 60)
            {
                UpdateTargets();
                double y = _colCY.Target + _colH.Target / 2 - ButtonUp(ButtonOf(b));
                _cardW.Snap(0);
                _cardTop.Snap(y - Ring / 2);
                _cardBottom.Snap(y + Ring / 2);
            }
            Wake();
        }

        void Wake()
        {
            if (_awake) return;
            _awake = true;
            _lastFrame = null;
            CompositionTarget.Rendering += OnFrame;
        }

        // ------------------------------------------------------------------ items

        /// <summary>Apps the column has no room for, in the order of the panel. The mixer button counts them.</summary>
        List<AudioApp> _over = new List<AudioApp>();

        /// <summary>Everything the mixer shows; the apps left out of the column stand together at the end.</summary>
        List<AudioApp> MixerList() => _audio.MixerApps().OrderBy(a => _over.Contains(a)).ToList();

        /// <summary>
        /// The apps that stay in the column if there is only room for <paramref name="room"/> of them, in their usual
        /// order: the one with the open card, the one with "Соло", then those that sound now, the ones kept by "Всегда показывать", Discord,
        /// and the rest by when they were last heard. Among those that sound, the ones already there stay.
        /// </summary>
        List<AudioApp> Fitting(List<AudioApp> apps, int room)
        {
            if (apps.Count <= room) return apps;
            var now = DateTime.Now;
            bool Sounds(AudioApp a) => now - a.LastSound < AudioService.Linger;
            var stay = apps.OrderByDescending(a => a == _hovered?.App)
                .ThenByDescending(_solo.Is)   // or there would be nothing to end it with
                .ThenByDescending(Sounds)
                .ThenByDescending(a => _settings.Pinned.Contains(a.PinKey))
                .ThenByDescending(a => a.IsDiscord)
                .ThenByDescending(a => Sounds(a) ? DateTime.MaxValue : a.LastSound)
                .ThenByDescending(a => _items.Any(i => !i.Removing && i.App == a))
                .Take(Math.Max(0, room)).ToHashSet();
            return apps.Where(stay.Contains).ToList();
        }

        void SyncItems()
        {
            // While settings are open the column (and the panel built on top of it) keeps its size;
            // changes such as "show all apps" are applied once the panel closes.
            if (_big == Big.Mixer) _mixer.Show(MixerList(), opening: false);
            if (PanelOpen) return;
            double? stood = Standing();
            (_playerShown, _vpnShown) = (_settings.ShowPlayer, VpnShown);
            if (_extra == Extra.Player && !_playerShown || _extra == Extra.Vpn && !_vpnShown) SetHovered(null);
            SettleMerged();
            var list = new List<AudioApp>();
            if (_settings.ShowMaster && _audio.HasOutput) list.Add(_audio.Master);
            var system = _audio.AllApps.FirstOrDefault(a => a.IsSystem);
            if (system != null && _audio.Shows(system, _settings)) list.Add(system);
            if (_audio.HasMic && _audio.Shows(_audio.Mic, _settings)) list.Add(_audio.Mic);
            list.AddRange(_audio.VisibleApps(_settings).Where(a => !a.IsSystem));
            var kept = new List<AudioApp>();
            if (_hovered != null && !_hovered.Removing && !list.Contains(_hovered.App) && (_hovered.App.IsMic ? _audio.HasMic : _audio.AllApps.Contains(_hovered.App))) kept.Add(_hovered.App);
            // the app with "Соло" stays while that is on, also silent with "Скрывать неактивные"
            if (_solo.On && _audio.AllApps.FirstOrDefault(_solo.Is) is AudioApp alone && !list.Contains(alone) && !kept.Contains(alone)) kept.Add(alone);
            // so does the one that plays, while it is paused
            if (_merged != null && !list.Contains(_merged) && !kept.Contains(_merged)) kept.Add(_merged);
            if (_playerShown) kept.AddRange(_others.Keys.Where(a => _audio.AllApps.Contains(a) && !_settings.IsHidden(a.PinKey) && !list.Contains(a) && !kept.Contains(a)));
            if (kept.Count > 0)
            {
                list.AddRange(kept);
                list = AudioService.InOrder(list).OrderByDescending(a => a.IsMaster).ThenByDescending(a => a.IsSystem).ThenByDescending(a => a.IsMic).ToList();
            }
            // apps that do not fit on the screen are left out, the column never grows past it
            var own = list.Where(a => !IsApp(a)).ToList();
            var apps = list.Where(a => IsApp(a) && a != _merged).ToList();
            var fitting = Fitting(apps, Math.Max(1, (int)Math.Floor((WinH - 20 - ColumnHeight(1)) / FooterStep) + 1) - own.Count);
            _over = apps.Except(fitting).ToList();
            ShowCount(_over.Count);
            if (_merged != null) own.Add(_merged);   // in the place of the player
            list = own.Concat(fitting).ToList();
            int playerAt = _merged != null ? own.Count - 1 : list.Count == 0 ? 1 : own.Count;   // slot 0 says that nothing plays
            _playerOff.Target = ItemOffset(playerAt);
            if (!_expanded || _playerOff.Value == 0) _playerOff.Snap(_playerOff.Target);

            foreach (var it in _items)
            {
                if (!it.Removing && !list.Contains(it.App))
                {
                    it.Removing = true;
                    if (_hovered == it) SetHovered(null);
                }
            }

            for (int i = 0; i < list.Count; i++)
            {
                var app = list[i];
                double off = ItemOffset(i < playerAt || _merged != null || !_playerShown ? i : i + 1);
                if (_byKey.TryGetValue(app.Key, out var it) && it.App == app)
                {
                    it.Removing = false;
                    it.Offset.Target = off;
                    continue;
                }
                it = CreateItem(app);
                it.Offset.Snap(off);
                it.Vol.Snap(app.Volume);
                _byKey[app.Key] = it;
                _items.Add(it);
                _itemsLayer.Children.Add(it.Root);
            }
            if (_extra == Extra.Player && _merged != null) SetHovered(_items.FirstOrDefault(i => !i.Removing && i.App == _merged));   // the card of the player is that of its app now
            KeepStanding(stood);
            Wake();
        }

        int LiveCount => _items.Count(i => !i.Removing);

        RingItem CreateItem(AudioApp app)
        {
            var it = new RingItem(app);
            var root = it.Root;
            root.FlowDirection = FlowDirection.LeftToRight;
            it.Press = () =>
            {
                if (TrackOf(app) is { CanToggle: true } t)
                {
                    if (_playerCard.App == app) _playerCard.Toggle(); else _player.Send(PlayerCommand.Toggle, t.Source);
                    return;
                }
                app.Mute = !app.Mute;
                HintDone(HintClick);
            };
            it.More = () => TrackOf(app) is Track t ? ", " + t.Title + " " + t.Artist + (t.Playing ? "" : Loc.S(", пауза", ", paused")) : "";
            Access.Of(root).SetValue = v => { app.SetVolume(v, v > app.Volume); ShowVolume(app); };
            root.MouseWheel += (_, e) =>
            {
                e.Handled = true;
                app.WheelBegins();
                app.ChangeVolume(Ui.WheelStep(e), e.Delta > 0);
                ShowVolume(app);
                HintDone(HintWheel);
            };
            root.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _dragItem = it;
                _dragStartY = Ptr.Pos(e, _root).Y;
                _dragStartVol = app.Volume;
                _dragMoved = false;
                Ptr.Capture(root);
            };
            root.MouseMove += (_, e) =>
            {
                if (_dragItem != it) return;
                double dy = _dragStartY - Ptr.Pos(e, _root).Y;
                if (!_dragMoved && Math.Abs(dy) >= 3) { _dragMoved = true; app.Before = _dragStartVol; }
                if (!_dragMoved) return;
                app.SetVolume(_dragStartVol + dy / 160.0, dy > 0);
                ShowVolume(app);
            };
            root.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                // a click counts only if it ends where it began
                if (_dragItem == it && !_dragMoved && Ui.Inside(root, e)) it.Press();
                _dragItem = null;
                Ptr.Release(root);
            };
            root.LostMouseCapture += (_, __) => { if (_dragItem == it) _dragItem = null; };
            // middle click: only this app is heard, another one ends it
            bool middle = false;
            root.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; middle = true; } };
            root.MouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                e.Handled = true;
                if (middle && Ui.Inside(root, e)) { ToggleSolo(app); HintDone(HintMiddle); }
                middle = false;
            };
            root.MouseLeave += (_, __) => middle = false;
            // right click: the card with its actions already open
            bool right = false;
            root.MouseRightButtonDown += (_, e) => { e.Handled = true; right = true; };
            root.MouseLeave += (_, __) => right = false;
            root.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (!right || !HasActions(app) || _settings.IsHidden(app.PinKey)) return;
                right = false;
                bool open = _hovered != it || !_menuOpen;
                SetHovered(it);
                if (_menuOpen = open) _deviceListOpen = false;
                HintDone(HintRight);
                Wake();
            };
            return it;
        }

        readonly Solo _solo;
        Action<Track, AudioApp> _open = SourceOpener.Open;   // the self-test must not open programs

        /// <summary>Only this app is heard until the same is done again.</summary>
        void ToggleSolo(AudioApp app)
        {
            if (!IsApp(app)) return;
            _solo.Toggle(app, _audio.AllApps);
            Persist();
            Wake();
        }

        /// <summary>The volume was changed past the slider (wheel, ring): its knob on the open card shows the number.</summary>
        void ShowVolume(AudioApp app)
        {
            if (_cardApp != app || _hovered?.App != app || _deviceListOpen) return;
            if (!app.Mute) _silentT.Snap(0);   // the wheel has brought the sound back: the knob is at its number at once
            _hcSlider.Show(app.Mute ? 0 : app.Volume);
            foreach (var r in _streamRows) r.Slider.Show(r.Stream.Volume);
        }

        // ------------------------------------------------------------------ timers

        void AudioTick()
        {
            _audio.Refresh();
            if (_solo.Step(_audio.AllApps)) { Persist(); Wake(); }
            FillHiddenPaths();
            if (_expanded)
            {
                Renew();
                _ = _player.Refresh();   // another app may have started to sound
            }
            if (_pollCount % 4 == 0) KeepTopmost();
        }

        void Poll()
        {
            _pollCount++;
            if (_pollCount % 5 == 0) _audio.SampleSound();
            if (!GetCursorPos(out POINT p)) return;
            Point pt;
            try { pt = _root.PointFromScreen(new Point(p.X, p.Y)); } catch { return; }
            if (KeysLead(p, pt)) return;
            PollScreen(p, pt, MouseButtonDown, () => FullscreenAt(p));
        }

        void PollScreen(POINT p, Point pt, Func<bool> pressed, Func<bool> covered)
        {
            bool edge = _settings.EdgeOpens && Math.Abs(pt.X - Edge) < HandleZone && AtEdge(p.X, p.Y);
            PollAt(pt, !_expanded && (OverHandle(pt) || edge) && (pressed() || covered()), edge);
        }

        RingItem _ringUnder;   // the pointer is on it
        const double HandleZone = 10;
        static readonly TimeSpan HandleDwell = TimeSpan.FromMilliseconds(150);

        bool OverHandle(Point pt) => pt.X >= Edge - HandleZone && pt.X <= Edge + 2 && Math.Abs(pt.Y - _colCY.Value) <= HandleH / 2 + 30;

        // "Открывать касанием края": the outermost pixels of the monitor, without the corner where maximised windows are closed
        const double EdgeZone = 2, EdgeCorner = 48;
        static readonly TimeSpan EdgeDwell = TimeSpan.FromMilliseconds(300), EdgeReach = TimeSpan.FromSeconds(1.5);
        bool _onEdge;              // the pointer rests there, away from the handle
        DateTime _reachUntil;      // the way from there to the column

        /// <summary>In pixels of the screen, so that at an edge between two monitors only those of the panel's own one count.</summary>
        bool AtEdge(int x, int y)
        {
            var own = MonitorOf(Monitors()).Area;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            int wide = Math.Max(1, (int)Math.Round(EdgeZone * scale));
            return y >= own.Top + EdgeCorner * scale && y < own.Bottom
                && (_settings.LeftEdge ? x >= own.Left && x < own.Left + wide : x < own.Right && x >= own.Right - wide);
        }

        /// <summary>Something is being dragged: a scroll bar, a selection, a window.</summary>
        static bool MouseButtonDown() => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0;

        /// <summary>A window covers the whole screen the handle is on (a game, a video): the one next to the handle or the one
        /// in front. The second look is for games with something small of another program above them. Zero if there is none.</summary>
        IntPtr FullscreenWindow(POINT p)
        {
            p.X += _settings.LeftEdge ? 40 : -40;   // past the handle, which is a window of its own
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(p.X, p.Y)).Bounds;
            IntPtr own = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            IntPtr beside = GetAncestor(WindowFromPoint(p), 2), front = GetForegroundWindow();
            if (beside != own && Fullscreen(beside, screen, false)) return beside;
            // 3: Windows says that a game has the screen for itself; such a window may keep any style
            return front != own && Fullscreen(front, screen, SHQueryUserNotificationState(out int state) == 0 && state == 3) ? front : IntPtr.Zero;
        }

        bool FullscreenAt(POINT p) => FullscreenWindow(p) != IntPtr.Zero;

        static bool Fullscreen(IntPtr h, System.Drawing.Rectangle screen, bool alone)
        {
            if (h == IntPtr.Zero || !GetWindowRect(h, out RECT r)) return false;
            var name = new System.Text.StringBuilder(64);
            GetClassName(h, name, name.Capacity);
            return Fullscreen(GetWindowLong(h, -16), name.ToString(), System.Drawing.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), screen, alone);
        }

        /// <summary>A maximised window with a caption is an ordinary one, also when the taskbar hides itself; some games keep the
        /// caption but are not maximised. The desktop covers the screen as well but is not an app.</summary>
        internal static bool Fullscreen(int style, string name, System.Drawing.Rectangle window, System.Drawing.Rectangle screen, bool alone)
        {
            if (name is "Progman" or "WorkerW" || !window.Contains(screen)) return false;
            return alone || (style & 0xC00000) != 0xC00000 || (style & 0x1000000) == 0;
        }

        bool? _testGame;   // the checks say whether a game is on the screen

        /// <summary>A game covers the screen: there only the keys open the panel. A film in a browser is not a game, a click opens it.</summary>
        bool InGame()
        {
            if (_test) return _testGame == true;
            if (!GetCursorPos(out POINT p)) return false;
            IntPtr h = FullscreenWindow(p);
            if (h == IntPtr.Zero) return false;
            GetWindowThreadProcessId(h, out uint pid);
            return !(AudioService.ProcessPath((int)pid) is string path && SourceOpener.IsBrowser(path));
        }

        /// <summary>The footer button at this height of the column, or -1.</summary>
        int FooterAt(double y)
        {
            double up = _colCY.Value + _colH.Value / 2 - y;
            for (int k = 0; k < (_vpnShown ? 4 : 3); k++) if (Math.Abs(up - ButtonUp(k)) <= Ring / 2) return k;
            return -1;
        }

        double _aimX;
        DateTime _aimAt;
        static readonly TimeSpan AimPause = TimeSpan.FromMilliseconds(300);

        /// <summary>The safe zone: a triangle from the button at the screen edge to the near corners of its card. A pointer that
        /// moves in it towards the card passes over the other buttons without opening them. As soon as it stops or turns back,
        /// the button under it opens as usual.</summary>
        bool Aiming(Point pt, DateTime now, double colTop, double colBottom)
        {
            if (pt.X <= _aimX - 1) (_aimX, _aimAt) = (pt.X, now);
            else if (pt.X > _aimX + 3) (_aimX, _aimAt) = (pt.X, default);
            if (PanelOpen || _cardW.Value <= 24 || now - _aimAt > AimPause) return false;
            double from;
            if (_hovered != null) from = colTop + _hovered.Offset.Value;
            else if (_extra == Extra.Player) from = colTop + _playerOff.Value;
            else if (_extra == Extra.Devices) from = colBottom - ButtonUp(1);
            else if (_extra == Extra.Vpn) from = colBottom - ButtonUp(3);
            else return false;
            if (Math.Abs(pt.Y - from) <= Ring / 2) return false;   // still on the button itself
            double t = (Edge - pt.X) / _colW.Value;
            const double slack = 6;
            return t > 0 && t <= 1.1 && pt.Y >= from + (_cardTop.Value - from) * t - slack && pt.Y <= from + (_cardBottom.Value - from) * t + slack;
        }

        /// <param name="busy">The pointer is at the handle by the way: the panel stays folded until it comes back.</param>
        /// <param name="edge">The pointer is at the edge that opens the panel.</param>
        void PollAt(Point pt, bool busy = false, bool edge = false)
        {
            var now = DateTime.Now;
            _onEdge = edge && !OverHandle(pt);

            double colTop = _colCY.Value - _colH.Value / 2, colBottom = _colCY.Value + _colH.Value / 2;
            double colLeft = Edge - _colW.Value;

            if (!_expanded)
            {
                bool over = OverHandle(pt) || edge;
                _handleBlocked = over && (busy || _handleBlocked);
                if (!over || _handleBlocked) _handleAt = null;
                else
                {
                    _handleAt ??= now;
                    if (now - _handleAt.Value > (_onEdge ? EdgeDwell : HandleDwell)) { if (edge) _reachUntil = now + EdgeReach; Expand(); }
                }
                return;
            }

            bool dragging = Dragging, resting = Resting(pt);
            WatchPointer(pt);
            double cardTop = _cardTop.Value, cardBottom = _cardBottom.Value;
            bool inCol = new Rect(colLeft - G, colTop - G, _colW.Value + 2 * G, Math.Max(0, colBottom - colTop) + 2 * G).Contains(pt);
            bool inCard = _cardW.Value > 24 &&
                          new Rect(colLeft - _cardW.Value - G, cardTop - G, _cardW.Value + _colW.Value + 2 * G, Math.Max(0, cardBottom - cardTop) + 2 * G).Contains(pt);

            bool inNews = _newsW.Value > 24 && Math.Abs(pt.Y - (colBottom - ButtonUp(1))) <= DropH / 2 + G && pt.X >= colLeft - _newsW.Value - G && pt.X <= Edge + G;
            // the column stays in its place, which may be far from the pointer: it waits for it there and on the way
            _inColumn = inCol;
            if (inCol || inCard) _reachUntil = default;
            else if (edge) _reachUntil = now + EdgeReach;
            if (inCol || inCard || inNews || dragging || _newsCovers || now < _graceUntil || now < _reachUntil) _leaveAt = null;
            else
            {
                _leaveAt ??= now;
                var limit = TimeSpan.FromMilliseconds(PanelOpen ? 2500 : 420);
                if (now - _leaveAt.Value > limit) { Collapse(); return; }
            }

            bool aiming = Aiming(pt, now, colTop, colBottom);
            bool overColumn = !aiming && pt.X >= colLeft - 2 && pt.X <= Edge + 2 && pt.Y >= colTop && pt.Y <= colBottom;
            int footer = overColumn && !PanelOpen ? FooterAt(pt.Y) : -1;
            // a ring or the player, with half of the gaps around it
            bool At(double offset) => pt.Y >= colTop + offset - Ring / 2 - Gap / 2 && pt.Y < colTop + offset - Ring / 2 - Gap / 2 + FooterStep;
            bool player = _playerShown && overColumn && !PanelOpen && footer < 0 && At(_playerOff.Value);
            _playerCard.Pointed = player;
            _ringUnder = overColumn && !PanelOpen && footer < 0 ? _items.FirstOrDefault(i => !i.Removing && At(i.Offset.Value)) : null;
            if (PanelOpen || dragging) return;
            // off the card and on to the column: the app just hidden goes, even from its own ring
            if (_hiddenAt != null && overColumn) SetHovered(null);
            _strip.SetHot(_extra == Extra.Devices ? _strip.DeviceAt(new Point(pt.X - colLeft, pt.Y - _hcTop)) : null);

            if (!overColumn || resting) return;
            switch (footer)
            {
                case 0: case 2: SetHovered(null); return;   // these open by a click; passing over them only closes the card
                case 1: SetExtra(Extra.Devices); return;
                case 3: SetExtra(Extra.Vpn); return;
            }
            if (player && _merged == null) { SetExtra(Extra.Player); return; }
            foreach (var it in _items)
            {
                if (it.Removing) continue;
                if (At(it.Offset.Value))
                {
                    SetHovered(it);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ frame

        double _slow = 1;   // the promo recording runs slower than life

        void OnFrame(object sender, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (_lastFrame == t) return;
            double dt = _lastFrame.HasValue ? Math.Clamp((t - _lastFrame.Value).TotalSeconds, 0.001, 0.05) : 1 / 60.0;
            _lastFrame = t;
            dt /= _slow;

            if (!Frame(dt) && !_expanded)
            {
                _awake = false;
                CompositionTarget.Rendering -= OnFrame;
            }
        }

        /// <returns>true while anything moves.</returns>
        bool Frame(double dt)
        {
            PayOwed();
            FeedPlayer();
            UpdateTargets();

            bool moving = false;
            moving |= _colW.Step(dt);
            moving |= _colH.Step(dt);
            moving |= _colCY.Step(dt);
            moving |= _cardW.Step(dt);
            moving |= _newsW.Step(dt);
            moving |= _cardTop.Step(dt);
            moving |= _cardBottom.Step(dt);
            moving |= _gearRot.Step(dt);
            moving |= _settingsFade.Step(dt);
            moving |= _cardR.Step(dt);
            moving |= _topShare.Step(dt);
            moving |= _bottomShare.Step(dt);
            moving |= _menuT.Step(dt);
            moving |= _routeT.Step(dt);
            moving |= _undoT.Step(dt);
            moving |= _pinT.Step(dt);
            moving |= _headT.Step(dt);
            moving |= _hcVolIcon.Step(dt);
            moving |= StepPeople(dt);
            moving |= _silentT.Step(dt);
            moving |= StepNews(dt);
            moving |= _strip.Step(dt);
            moving |= _stripOut.Step(dt);
            moving |= _mixer.Step(dt, PanelH, _bigShown == Big.Mixer ? _cardBottom.Value - _cardTop.Value : PanelH);
            moving |= _devicesPanel.Step(dt, PanelH, _bigShown == Big.Devices ? _cardBottom.Value - _cardTop.Value : PanelH, _keys ? _focus : null);
            foreach (var (el, name) in _outputNames) moving |= name.Step(dt, _keys && _focus == el);
            if (_hcTitleRun != null) moving |= _hcTitleRun.Step(dt, _keys && _focus == _hcTitleBtn);
            _playerCard.Open = _expanded && (_extra == Extra.Player || _hovered != null && PlaysIn(_hovered.App));
            moving |= _playerCard.Step(dt, _expanded && !PanelOpen && _colW.Value > Dim.ColW - 1);
            moving |= _playerCard.Backdrop.Step(dt, _playerCard.Visibility == Visibility.Visible, _playerCard.Track != null);
            moving |= StepPlayerMenu(dt);
            moving |= StepHidden(dt);
            moving |= StepKeyNames(dt);
            foreach (var it in _items)
            {
                moving |= it.Offset.Step(dt);
                moving |= it.Appear.Step(dt);
                moving |= it.Vol.Step(dt);
                moving |= it.Hover.Step(dt);
                var track = TrackOf(it.App);
                moving |= it.StepBadges(dt, _solo.Is(it.App), track != null);
                if (track == null) continue;
                moving |= it.StepMarks(dt, track.Playing, it == _ringUnder && track.CanToggle);
                if (_expanded && !PanelOpen && track.Playing && !Spring.Reduced) it.Bars.Run(dt);
            }
            moving |= _playerOff.Step(dt);
            moving |= _playerIn.Step(dt);
            moving |= StepVpn(dt);
            foreach (var b in _grow) moving |= b.Step(dt, b.Button == _playerCard.Button ? _playerIn.Value : 1, _expanded && (b.Over || _keys && _focus == b.Button || IsOpen(b.Button)));

            Apply(dt);
            StepKeys();
            SettleHandle();
            return moving;
        }

        double HoverCardHeight() => CardBaseHeight() + (_menuOpen ? MenuTop + MenuH + (_routeOpen ? RoutesH - RestH : 0) + MenuEnd - CardPadV : 0);

        /// <summary>The track and the buttons of the player push the volume down by this much, and the dots with the pin to the middle of the track.</summary>
        double HeadMore => PlayerCard.AtSlider.Y - (CardPadTop + TitleRow + SliderH / 2) + _playerCard.Lower;
        double HeadDown => PlayerCard.AtInfo.Y - (CardPadTop + TitleRow / 2) + _playerCard.Tall / 2;
        double Head => !_deviceListOpen && PlaysIn(_cardApp) ? HeadMore : 0;
        /// <summary>0…1: the player is in the card in place of the name.</summary>
        readonly Tween _headT = new Tween(0);
        /// <summary>The gradient of the player lies under the head of the card.</summary>
        bool OnArt => _headT.Value > 0.5;

        /// <summary>The card without its actions.</summary>
        double CardBaseHeight()
        {
            if (_deviceListOpen) return CardPadTop + TitleRow + DevicesH + CardPadV;
            var multi = MultiStreams();
            if (multi != null) return CardPadTop + TitleRow + Head + StreamsHeight(multi.Count) + CardPadV + PeopleHeight();
            return CardH + Head + PeopleHeight();
        }

        /// <summary>The card widens just enough for the "several windows" subtitle to fit on one line.</summary>
        double HoverCardWidth()
        {
            if (_deviceListOpen || MultiStreams() == null) return CardW;
            if (_subW == 0)
            {
                var ft = new FormattedText(_hcSub.Text, Loc.Culture, FlowDirection.LeftToRight,
                    new Typeface(_hcSub.FontFamily, _hcSub.FontStyle, _hcSub.FontWeight, _hcSub.FontStretch), _hcSub.FontSize,
                    Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                _subW = Math.Ceiling(ft.WidthIncludingTrailingWhitespace) + 2;
            }
            return Math.Max(CardW, CardPadL + _subW + CardPadR);
        }

        static double StreamsHeight(int n) => SubH + Gap + n * (StreamLabelH + NameGap + SliderH) + (n - 1) * StreamGap;

        /// <summary>The hovered app's windows when two or more of them play sound; otherwise null.</summary>
        List<AudioStream> MultiStreams()
        {
            var app = _cardApp;
            if (!IsApp(app)) return null;
            if (_testStreams != null) return _testStreams;
            var list = app.ActiveStreams();
            return list.Count >= 2 ? list : null;
        }

        void UpdateTargets()
        {
            if (PanelOpen) _keptH = PanelH;
            double H = WinH;
            double colHExp = ColumnNow;
            bool showCol = _expanded || _cardW.Value > 30 || _newsW.Value > 30;
            if (showCol && _dropOut) DropToColumn();
            if (showCol) _dropOut = _dropBody = false;   // the column takes the body over
            else if (!_dropOut && _colW.Value < HandleW + 1) _dropBody = false;
            double h = showCol ? colHExp : _dropOut ? DropH : HandleH;
            // A column taller than the panel would stick out above it: while the panel is open the
            // column folds down into the panel (its bottom, where the gear sits, stays put).
            if (showCol && PanelOpen) h = Math.Min(h, PanelH);
            if (!_expanded || _hovered == null && _extra == Extra.None && !PanelOpen && !_inColumn) _shift = 0;
            double cy = showCol ? ColumnCentre(h) : Math.Clamp(AnchorCenter(), 10 + h / 2, Math.Max(10 + h / 2, H - 10 - h / 2));
            // on a low screen the column moves down with the panel, so the gear stays in the panel's corner
            if (PanelOpen) cy = Math.Max(cy, Math.Min(10 + PanelH, H - 10) - h / 2);
            _colW.Target = showCol ? Dim.ColW : _dropOut ? _dropW : HandleW;
            _colH.Target = h;
            _colCY.Target = cy;

            double colTopT = cy - h / 2, colBotT = cy + h / 2;
            PlaceHint();
            SettleNews();
            CardMode mode = !_expanded ? CardMode.None
                : PanelOpen ? CardMode.Panel
                : HintOpen ? CardMode.Hint
                : _extra == Extra.Devices ? CardMode.Devices
                : _extra == Extra.Player ? CardMode.Player
                : _extra == Extra.Vpn ? CardMode.Vpn
                : _hovered != null && !_hovered.Removing ? CardMode.Hover
                : CardMode.None;
            // the card grows out of the centre of its ring or button
            void Grow(double center, double w, double ch, double top, double r)
            {
                if (_cardW.Value < 4)
                {
                    _cardTop.Snap(center - Ring / 2);
                    _cardBottom.Snap(center + Ring / 2);
                    _cardR.Snap(r);
                }
                // A card that ends flush with the column must not overshoot past the column end while the
                // spring settles, otherwise it pokes out with a square corner at the screen edge.
                _pinTop = Math.Abs(top - colTopT) < 0.5;
                _pinBottom = Math.Abs(top + ch - colBotT) < 0.5;
                _cardW.Target = w;
                _cardTop.Target = top;
                _cardBottom.Target = top + ch;
                _cardR.Target = r;
                _hcTop = top;   // the content stays here while the card later folds away
            }
            // placed around its ring, within the column if it fits there, and on the screen
            double Around(double center, double ch)
            {
                // on a whole pixel, like its content: a card of an odd height had its edges between pixels and 1 px more room above than below
                double dpi = VisualTreeHelper.GetDpi(this).DpiScaleY, middle = Math.Round((center - ch / 2) * dpi) / dpi;
                double top = h >= ch ? Math.Clamp(middle, colTopT, colBotT - ch) : middle;
                return Math.Clamp(top, 10, Math.Max(10, H - 10 - ch));
            }

            // An end of the card is level with the end of the column, or far enough from it for a clean curve: a small gap looked
            // like a broken corner. The card moves to the nearest such place, if there is one for all of these heights.
            double Level(double top, params double[] heights)
            {
                const double far = LiquidShape.Merge;
                bool Clean(double gap) => gap < 0.01 || gap > far - 0.01;
                bool Good(double t) => t >= 10 && heights.All(x => t + x <= H - 9.99 && Clean(t - colTopT) && Clean(colBotT - t - x));
                if (Good(top)) return top;
                return heights.SelectMany(x => new[] { colBotT - x, colBotT - x - far }).Concat(new[] { colTopT, colTopT + far })
                    .Where(t => Math.Abs(t - top) <= far && Good(t)).OrderBy(t => Math.Abs(t - top)).DefaultIfEmpty(top).First();
            }

            // The room of a list that opens downwards from this height, with so much of the card under it. Its end is level with the end of
            // the column or far enough from it: a little short of that the rows share the difference, a little past it the list scrolls.
            (double Room, double More) ListRoom(double from, double under, int rows, double rowH)
            {
                const double far = LiquidShape.Merge;
                double all = rows * rowH, room = H - 10 - from - under, level = colBotT - from - under, past = level + far;
                double seen = Math.Min(all, room), least = Math.Min(all, 1.5 * rowH);
                if (seen > level - 0.01 && seen < level + 0.01 || seen <= level - far || seen >= past) return (Math.Max(least, seen), 0);
                double to = seen < level ? level : seen >= all && past <= room && rows > 1 ? past : level;
                return to < least ? (Math.Max(least, seen), 0) : (to, to > all && rows > 1 ? (to - all) / (rows - 1) : 0);
            }

            // the place of a card: the centre of its ring or button, its size, top and corner
            (double Center, double W, double H, double Top, double R) Card()
            {
                switch (mode)
                {
                    case CardMode.Devices:
                    {
                        var size = _strip.CardSize;
                        double center = colBotT - ButtonUp(1);
                        // its corners are concentric with the rings inside
                        return (center, size.Width, size.Height, Level(Math.Clamp(center - size.Height / 2, 10, Math.Max(10, H - 10 - size.Height)), size.Height), Dim.ColRadius);
                    }
                    case CardMode.Player:
                    {
                        double center = colTopT + _playerOff.Target, shut = _playerCard.FullH;
                        if (HiddenPlayer == null) return (center, PlayerCard.CardW, shut, Level(Around(center, shut), shut), Dim.CardRadius);
                        // its menu of a single row cannot be stretched: the card stands where both its heights are right
                        double ch = shut + (_ownOpen ? OwnMenuH : 0), top = Level(Around(center, shut), shut, shut + OwnMenuH);
                        if (top + ch > H - 10) top = Math.Max(10, H - 10 - ch);
                        return (center, PlayerCard.CardW, ch, top, Dim.CardRadius);
                    }
                    case CardMode.Vpn:
                    {
                        double center = colBotT - ButtonUp(3);
                        // as if the list were folded: it opens downwards
                        double top = Level(Around(center, VpnClosedH), VpnClosedH);
                        (_serversRoom, _serverMore) = ListRoom(top + VpnClosedH + 1 + VpnRowH, 0, Math.Max(1, _serverRows.Count), VpnServerH);
                        SpreadRows(_serverList, _serverMore);
                        SizeVpn();
                        return (center, CardW, VpnH, top, Dim.CardRadius);
                    }
                    case CardMode.Hint:
                    {
                        double center = colTopT + _hintRing.Offset.Target;
                        return (center, CardW, HintH, Level(Around(center, HintH), HintH), Dim.CardRadius);
                    }
                    default:
                    {
                        // the regular card is placed around its ring; the device list then unrolls downwards from it
                        double center = colTopT + _hovered.Offset.Target, top = Around(center, CardH + (PlaysIn(_cardApp) ? HeadMore : 0));
                        top = FitPeople(top, colBotT);
                        double shut = _deviceListOpen ? CardH : CardBaseHeight();   // an open list hangs from where the card stood
                        // a menu of a single row cannot be stretched: its card stands where both its heights are right
                        if (People().Count == 0)
                            top = HasActions(_cardApp) && !IsApp(_cardApp) ? Level(top, shut, shut + MenuTop + MenuRowH + MenuEnd - CardPadV) : Level(top, shut);
                        if (!_routeOpen) _rowMore = 0;
                        if (!(_routeT.Value > 0) || _routeOpen) (_outMore, _listRoom) = (0, double.PositiveInfinity);   // rolling up it keeps its size
                        double ch = HoverCardHeight() - (_menuOpen && _routeOpen ? RoutesH - RestH : 0);
                        if (!_deviceListOpen && top + ch > H - 10) top = Math.Max(10, H - 10 - ch);
                        if (_deviceListOpen) (_listRoom, _outMore) = ListRoom(top + CardPadTop + TitleRow, CardPadV, Math.Max(1, _devices.Count), DeviceRowH);
                        else if (_menuOpen && _routeOpen)
                            (_listRoom, _outMore) = ListRoom(top + CardBaseHeight() - CardPadV + MenuTop + MenuH - RestH + RoutesPad, RoutesEnd + MenuEnd, _hcRoutes.Children.Count, DeviceRowH);
                        ch = HoverCardHeight();
                        double lacks = colBotT - top - ch;
                        if (_menuOpen && !_routeOpen && RouteRow && MenuRows > 1 && lacks > 0 && lacks < LiquidShape.Merge)
                        {
                            _rowMore = lacks / (MenuRows - 1);
                            ch += lacks;
                        }
                        if (_menuOpen) StretchRows();
                        if (_deviceListOpen) SpreadRows(_hcDevices, _outMore);
                        FitLists();
                        return (center, HoverCardWidth(), ch, top, Dim.CardRadius);
                    }
                }
            }

            var card = default((double Center, double W, double H, double Top, double R));
            bool any = mode != CardMode.None && mode != CardMode.Panel;
            var cardApp = _cardApp;
            if (any)
            {
                if (mode == CardMode.Hover) _cardApp = _hovered.App;
                card = Card();
            }
            if (PlaceNews(colBotT - ButtonUp(1), mode, any, card.Top, card.Top + card.H))
            {
                // the news needs its place: it folds away as it is and comes back after it
                mode = CardMode.None;
                _cardApp = cardApp;
            }
            _mode = mode;

            switch (mode)
            {
                case CardMode.Panel:
                {
                    double top = Math.Max(10, colBotT - PanelH);
                    _fullH = Math.Min(_fullH, PanelH);
                    _cardW.Target = PanelW - Dim.ColW;
                    _cardTop.Target = top;
                    _cardBottom.Target = top + PanelH;
                    PlaceTab(top, top + PanelH);
                    break;
                }
                case CardMode.Devices: case CardMode.Player: case CardMode.Vpn: case CardMode.Hint: case CardMode.Hover:
                    Grow(card.Center, card.W, card.H, card.Top, card.R);
                    break;
                default:
                {
                    // fold back into the ring or the button it grew out of (not into the card's own middle, which with
                    // a short column lies elsewhere and made the drop slide)
                    var from = _lastMode == CardMode.Hover ? _items.FirstOrDefault(i => i.App == _cardApp && !i.Removing) : null;
                    double mid = _lastMode switch
                    {
                        CardMode.Panel => colBotT - ButtonUp(ButtonOf(_bigShown)),
                        CardMode.Devices => colBotT - ButtonUp(1),
                        CardMode.Vpn => colBotT - ButtonUp(3),
                        CardMode.Player => colTopT + _playerOff.Target,
                        CardMode.Hint when _hintRing != null => colTopT + _hintRing.Offset.Target,
                        _ => from != null ? colTopT + from.Offset.Target : (_cardTop.Target + _cardBottom.Target) / 2,
                    };
                    _cardW.Target = 0;
                    _cardTop.Target = mid - Ring / 2;
                    _cardBottom.Target = mid + Ring / 2;
                    break;
                }
            }
            if (mode != CardMode.None) _lastMode = mode;
            if (mode != CardMode.Panel) _tab.Target = 0;
            // the corners of the column go where the card will leave them, in the same time as the card
            bool beside = _cardW.Target > 0 && _cardBottom.Target > colTopT && _cardTop.Target < colBotT;
            _topShare.Target = beside ? LiquidShape.ShareAt(_cardTop.Target - colTopT) : 1;
            _bottomShare.Target = beside ? LiquidShape.ShareAt(colBotT - _cardBottom.Target) : 1;
            if (_cardW.Target > 0) _cardFull = _cardW.Target;

            _gearRot.Target = PanelOpen ? 90 : 0;
            _settingsFade.Target = PanelOpen ? 1 : 0;

            double colTop = _colCY.Value - _colH.Value / 2, colBottom = _colCY.Value + _colH.Value / 2;
            // the buttons come out once the growing column reaches them
            bool Covered(double offset) => _expanded && colTop + offset + Ring / 2 < colBottom - (G + FooterH) * 0.4 && _colW.Value > 36;
            _playerIn.Target = _playerShown && _merged == null && Covered(_playerOff.Value) ? 1 : 0;
            foreach (var it in _items)
            {
                it.Appear.Target = !it.Removing && Covered(it.Offset.Value) ? 1 : 0;
                it.Hover.Target = it == _hovered && !PanelOpen ? 1 : 0;
                it.Vol.Target = it.App.Volume;
            }
        }

        (double, double, double, double, double, double, double, double, double, double, double, double) _body;
        // Nothing blurs what is under the panel (the system blur of a second window ignores its cut-out and covers
        // the whole strip): with much less tint, text there mixes with the panel's own; with 0.85 it looks like the dark theme.
        const double GlassTint = 0.77;

        void ApplyGlass()
        {
            // ClearType needs an opaque background; without the hint WPF smooths the text on glass in grey by itself.
            // TextRenderingMode.Grayscale must not be set for that: it smooths only sideways and leaves ragged letters
            RenderOptions.SetClearTypeHint(_root, Theme.Glass ? ClearTypeHint.Auto : ClearTypeHint.Enabled);
            _body = default;   // paint the body again
            _shape.InvalidateVisual();
            Wake();
        }

        void Apply(double dt)
        {
            double colW = Math.Max(_colW.Value, HandleW);   // the spring swings past its end: the handle never gets narrower than its dot needs
            double colTop = _colCY.Value - _colH.Value / 2;
            double colBottom = _colCY.Value + _colH.Value / 2;
            double cardW = Math.Max(0, _cardW.Value);
            double cardTop = _cardTop.Value;
            double cardBottom = _cardBottom.Value;
            if (_lastMode != CardMode.Panel)
            {
                // a card that ends flush with the column never overshoots past the column end
                if (_pinTop) cardTop = Math.Max(cardTop, colTop);
                if (_pinBottom) cardBottom = Math.Min(cardBottom, colBottom);
            }
            cardBottom = Math.Max(cardTop, cardBottom);
            double cardH = cardBottom - cardTop;
            double sf = _settingsFade.Value;

            double radius = _cardR.Value + (Dim.PanelRadius - _cardR.Value) * Math.Clamp(sf, 0, 1);
            double tab = Math.Max(0, _tab.Value) * (_tabDown ? -1 : 1);
            double newsW = Math.Max(0, _newsW.Value), newsH = NewsH, newsY = colBottom - ButtonUp(1);
            var body = (colW, colTop, colBottom, cardW, cardTop, cardBottom, radius, _topShare.Value, _bottomShare.Value, _dropW, tab, newsW);
            if (body != _body)   // a still body is not painted again because of what moves on it
            {
                _body = body;
                _shape.Edge = Edge;
                _shape.ColW = colW;
                _shape.ColTop = colTop;
                _shape.ColBottom = colBottom;
                _shape.CardW = cardW;
                _shape.CardTop = cardTop;
                _shape.CardBottom = cardBottom;
                _shape.CardRadius = radius;
                _shape.CardFull = _cardFull;
                _shape.TopShare = _topShare.Value;
                _shape.BottomShare = _bottomShare.Value;
                _shape.TabW = _dropW;
                _shape.TabH = tab;
                _shape.NewsW = newsW;
                _shape.NewsTop = newsY - newsH / 2;
                _shape.NewsBottom = newsY + newsH / 2;
                _shape.NewsFull = _dropW;
                _shape.InvalidateVisual();
            }

            // rings and gear show only once the column is wide enough to hold them (they are Ring wide), so they
            // never stick out past a column that is still unfolding from the handle or folding back into it
            // A drop of news is as wide, but it is not the column: they come only once it has shrunk to the column's width.
            double contentA = _dropBody ? 0 : Ui.Smooth((colW - (Ring + 4)) / (Dim.ColW - Ring - 4)) * (1 - Ui.Smooth((colW - Dim.ColW - 8) / 40));
            PlaceDrop(colW, colBottom - colTop, cardTop, cardBottom, newsY);
            // rings leave during the first half of the settings morph, the panel content arrives in the second
            double ringsA = 1 - Ui.Smooth(sf * 2);

            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var it = _items[i];
                if (it.Removing && it.Appear.Value < 0.02 && it.Appear.Target == 0)
                {
                    _itemsLayer.Children.Remove(it.Root);
                    _items.RemoveAt(i);
                    if (_byKey.TryGetValue(it.App.Key, out var cur) && cur == it) _byKey.Remove(it.App.Key);
                    continue;
                }
                if (it.Appear.Value > 0.01) it.Update(dt);
                Canvas.SetLeft(it.Root, Edge - colW / 2 - Dim.ColW / 2);
                Canvas.SetTop(it.Root, colTop + it.Offset.Value - Ring / 2);
                double op = Math.Clamp(it.Appear.Value, 0, 1) * contentA * ringsA;
                it.Root.Opacity = op;
                it.Root.IsHitTestVisible = op > 0.4;
                it.Root.Visibility = op > 0.005 ? Visibility.Visible : Visibility.Hidden;   // a screen reader must not find what is not shown
            }

            // gear — same size as the rings, sits G above the column bottom
            Canvas.SetLeft(_gear, Edge - colW / 2 - Ring / 2);
            Canvas.SetTop(_gear, colBottom - G - Ring);
            _gear.Opacity = contentA;
            _gear.IsHitTestVisible = contentA > 0.5;
            _gear.Visibility = contentA > 0.005 ? Visibility.Visible : Visibility.Hidden;
            Canvas.SetLeft(_navBack, Edge - colW / 2 - Ring / 2 - Ring - Gap);
            Canvas.SetTop(_navBack, colBottom - G - Ring);
            _navBack.Opacity = contentA;
            _navBack.IsHitTestVisible = contentA > 0.5 && _big == Big.Settings && _subPage != null;
            // not only transparent on the first page: a screen reader would still find it
            _navBack.Visibility = contentA > 0.005 && _big == Big.Settings && (_subPage != null || _navBackInner.Opacity > 0) ? Visibility.Visible : Visibility.Hidden;
            // the other footer buttons leave with the rings while a panel is open
            double footA = contentA * ringsA;
            foreach (var (b, y, a) in new (FrameworkElement, double, double)[]
            {
                (_batBtn, colBottom - ButtonUp(1), footA), (_mixBtn, colBottom - ButtonUp(2), footA),
                (_vpnBtn, colBottom - ButtonUp(3), _vpnShown ? footA : 0),
                (_playerCard.Button, colTop + _playerOff.Value, footA * Math.Clamp(_playerIn.Value, 0, 1)),
            })
            {
                Canvas.SetLeft(b, Edge - colW / 2 - Ring / 2);
                Canvas.SetTop(b, y - Ring / 2);
                b.Opacity = a;
                b.IsHitTestVisible = a > 0.5;
                b.Visibility = a > 0.005 ? Visibility.Visible : Visibility.Hidden;
            }
            _batBase.Track.Stroke = _batBtn.IsMouseOver || _extra == Extra.Devices ? Theme.Text3 : Theme.Track;
            var low = AnyLow ? Visibility.Visible : Visibility.Collapsed;
            if (_lowDot.Visibility != low)
            {
                _lowDot.Visibility = low;
                _batBase.Clip = _newsArc.Clip = low == Visibility.Visible ? LowCut : null;
            }
            // settings open: the gear turns a quarter, shrinks and fades while a ">" turns in from "^" in its place.
            // The ">" means "back": it closes the panel and drops unsaved changes.
            double gp = Math.Clamp(_gearRot.Value / 90, 0, 1);
            _gearRotT.Angle = _gearRot.Value;
            PlaceUpdateDot(gp);
            _gearIcon.Opacity = 1 - Ui.Smooth(gp * 1.6);
            _gearScaleT.ScaleX = _gearScaleT.ScaleY = 1 - 0.4 * gp;
            _backIcon.Opacity = Ui.Smooth(gp * 1.6 - 0.6);
            _backRotT.Angle = -180 + _gearRot.Value;
            _backScaleT.ScaleX = _backScaleT.ScaleY = 0.6 + 0.4 * gp;

            double folded = 1 - Ui.Smooth((colW - HandleW) / 12);
            PlaceHandle(colW, folded);
            // a strip of glass as thin as the folded handle cannot be seen, so it is painted
            _shape.Opacity = Theme.Glass ? GlassTint + (Theme.HandleGlassTint - GlassTint) * folded : 1;
            if (Theme.Glass) Theme.Body.Color = Ui.Mix(Colors.Black, Theme.HandleGlass, folded);

            bool empty = LiveCount == 0;
            _placeholder.Opacity = empty ? contentA * ringsA : 0;
            Canvas.SetLeft(_placeholder, Edge - colW / 2 - Dim.ColW / 2);
            Canvas.SetTop(_placeholder, colTop + G);

            // hover card content sits inside the card's final rectangle and is revealed by the growing shape
            double hcH = HoverCardHeight();
            double full = _lastMode == CardMode.Devices ? _strip.CardSize.Width : CardW;
            double cardA = _lastMode == CardMode.Panel ? 0 : Ui.Smooth((cardW - full * 0.55) / (full * 0.35)) * ringsA;
            PlaceExtra(_stripHost, _lastMode == CardMode.Devices ? cardA : _lastMode == CardMode.Panel ? _stripOut.Value : 0, 0, colW, cardW, cardTop, cardH, radius);
            PlaceExtra(_vpnCard, _lastMode == CardMode.Vpn ? cardA : 0, CardW, colW, cardW, cardTop, cardH, radius);
            PlaceExtra(_hintCard, _lastMode == CardMode.Hint ? cardA : 0, CardW, colW, cardW, cardTop, cardH, radius);
            double hcA = _cardApp == null || _lastMode != CardMode.Hover ? 0 : cardA;
            _hc.Opacity = hcA;
            _hc.IsHitTestVisible = hcA > 0.5;
            _hc.Visibility = hcA > 0.005 ? Visibility.Visible : Visibility.Hidden;
            if (hcA > 0.01)
            {
                double hcW = HoverCardWidth();
                double left = Edge - colW - hcW;
                _hc.Width = hcW;
                // content hangs from the card's top (so the device list unrolls down) and holds still while the card
                // folds away: only the shape shrinks around it, the text does not slide
                double top = _hcTop;
                _hc.Height = hcH;
                Canvas.SetLeft(_hc, left);
                Canvas.SetTop(_hc, top);
                // rounded like the card (the right side ends under the column), or the growing menu shows a square corner outside it
                double hcR = Math.Min(radius, cardH / 2);
                _hc.Clip = Reveal(_hc, new Rect(Edge - colW - cardW - left, cardTop - top, cardW + hcR, cardH), hcR);
                UpdateHoverCard();
            }
            // the player: a card of its own, or over the card of the app that plays, at its rounded side
            PlaceExtra(_playerCard, _lastMode == CardMode.Player ? cardA : hcA * _headT.Value,
                       _lastMode == CardMode.Player || _settings.LeftEdge ? PlayerCard.CardW : HoverCardWidth(), colW, cardW, cardTop, cardH, radius);

            PlacePlayerMenu(_lastMode == CardMode.Player ? cardA : 0, colW, cardW, cardTop, cardH, radius);

            var back = _playerCard.Backdrop;
            double backW = _lastMode == CardMode.Player ? PlayerCard.CardW : HoverCardWidth(), backA = _playerCard.Opacity * back.Shown;
            back.Size(backW, _playerCard.FullH, cardH - _playerCard.FullH);
            // The content waits where the card will be, the gradient goes with the shape that is still on its way there: it is
            // moved just as far as it takes to fill the shape. Under a taller card (a menu, voices) it hangs from the top and goes on downwards.
            back.Opacity = backA;
            back.Visibility = backA > 0.005 ? Visibility.Visible : Visibility.Collapsed;
            if (backA > 0.005)
            {
                double fullH = _playerCard.FullH, backTop = cardH >= fullH ? cardTop : Math.Clamp(_hcTop, cardTop + cardH - fullH, cardTop);
                double backLeft = Edge - colW - Math.Max(backW, cardW), r = Math.Min(radius, Math.Min(cardH / 2, cardW));
                Canvas.SetLeft(back, backLeft);
                Canvas.SetTop(back, backTop);
                back.Clip = Reveal(back, new Rect(Edge - colW - cardW - backLeft, cardTop - backTop, cardW + r, cardH), r);
            }
            _hcSlider.Rail = OnArt ? Theme.ArtRail : Theme.Rail;

            // a big panel is revealed as the shape grows up: settings are anchored to the bottom (where the gear is),
            // the mixer and the devices hang from the top, so a new row unrolls under the others
            double targetW = PanelW - Dim.ColW, panelH = PanelH;
            double grow = Math.Min(cardW / targetW, cardH / Math.Max(1, Math.Min(_fullH, panelH)));
            double scA = _lastMode == CardMode.Panel ? Ui.Smooth((grow - 0.7) / 0.28) * sf : 0;
            foreach (var (el, big) in new (FrameworkElement, Big)[] { (_sc, Big.Settings), (_mixer, Big.Mixer), (_devicesPanel, Big.Devices) })
            {
                double a = _bigShown == big ? scA : 0;
                el.Opacity = a;
                el.IsHitTestVisible = a > 0.5;
                el.Visibility = a > 0.005 ? Visibility.Visible : Visibility.Collapsed;
                if (a <= 0.005) continue;
                if (big == Big.Settings && el.Height != panelH) el.Height = panelH;   // a low screen changes it
                double left = Edge - PanelW + Turned(el), top = big == Big.Settings ? cardBottom - panelH : cardTop;
                Canvas.SetLeft(el, left);
                Canvas.SetTop(el, top);
                el.Clip = Reveal(el, new Rect(Edge - colW - cardW - left, cardTop - top, cardW + colW, cardH), Dim.PanelRadius);
            }
        }

        /// <summary>The content of a footer button's card holds still while the shape grows or shrinks around it, and
        /// never sticks out of the rounded end.</summary>
        void PlaceExtra(FrameworkElement el, double a, double width, double colW, double cardW, double cardTop, double cardH, double radius)
        {
            el.Opacity = a;
            el.IsHitTestVisible = a > 0.5;
            el.Visibility = a > 0.005 ? Visibility.Visible : Visibility.Collapsed;
            if (a <= 0.005) return;
            Canvas.SetLeft(el, Edge - colW - width + Turned(el));
            Canvas.SetTop(el, _hcTop);
            double r = Math.Min(radius, Math.Min(cardH / 2, cardW));
            el.Clip = Reveal(el, new Rect(width - cardW - Turned(el), cardTop - _hcTop, cardW + r, cardH), r);
        }

        // ------------------------------------------------------------------ chrome

        /// <summary>A round button that is no volume ring (gear, back, devices, mixer, player) grows under the pointer or
        /// the keyboard focus, and while its card is open, exactly like the rings.</summary>
        sealed class GrowingButton
        {
            public readonly FrameworkElement Button;
            public bool Over;
            readonly Spring _t = new Spring(0, Motion.K, Motion.D, 0.002);
            readonly ScaleTransform _scale = new ScaleTransform(1, 1, Ring / 2, Ring / 2);   // around the ring, not around its name

            public GrowingButton(FrameworkElement button, Action wake)
            {
                Button = button;
                button.RenderTransform = _scale;
                button.MouseEnter += (_, __) => { Over = true; wake(); };
                button.MouseLeave += (_, __) => { Over = false; wake(); };
            }

            public double Scale => _scale.ScaleX;

            /// <param name="appear">0..1 while it comes out, like a ring</param>
            public bool Step(double dt, double appear, bool grown)
            {
                _t.Target = grown ? 1 : 0;
                bool moving = _t.Step(dt);
                _scale.ScaleX = _scale.ScaleY = (0.55 + 0.45 * appear) * (1 + RingItem.Grow * _t.Value);
                return moving;
            }
        }

        GrowingButton[] _grow = Array.Empty<GrowingButton>();

        bool IsOpen(FrameworkElement button) => !PanelOpen && (button == _batBtn && (_extra == Extra.Devices || _newsOut) || button == _playerCard.Button && _extra == Extra.Player || button == _vpnBtn && _extra == Extra.Vpn);

        void BuildChrome()
        {
            BuildHandle();

            _gearBase = new RingBase();
            // gear and "back" chevron share the button and turn into each other (see Layout)
            var g = new VectorIcon(IconKind.Gear, 20, Theme.Ink) { IsHitTestVisible = false };
            _gearIcon = g;
            _gearRotT = new RotateTransform();
            var gt = new TransformGroup();
            gt.Children.Add(_gearScaleT);
            gt.Children.Add(_gearRotT);
            g.RenderTransform = gt;
            g.RenderTransformOrigin = new Point(0.5, 0.5);
            _backIcon = new VectorIcon(IconKind.ChevronDown, 24, Theme.Ink) { IsHitTestVisible = false, Opacity = 0, Margin = new Thickness(2, 0, 0, 0) };
            var bt = new TransformGroup();
            bt.Children.Add(_backScaleT);
            bt.Children.Add(_backRotT);
            _backIcon.RenderTransform = bt;
            _backIcon.RenderTransformOrigin = new Point(0.5, 0.5);
            _gear = new AGrid { Width = Ring, Height = Ring, Cursor = Cursors.Hand, Opacity = 0, Background = Brushes.Transparent };
            AutomationProperties.SetName(_gear, Loc.S("Настройки", "Settings"));
            _gear.Children.Add(_gearBase);
            _gear.Children.Add(g);
            _gear.Children.Add(_backIcon);
            _gear.Children.Add(_updateDot);
            _gear.MouseEnter += (_, __) => _gearBase.Track.Stroke = Theme.Text3;
            _gear.MouseLeave += (_, __) => _gearBase.Track.Stroke = Theme.Track;
            Ui.Click(_gear, () => OpenPanel(PanelOpen ? Big.None : Big.Settings));
            Access.Of(_gear).Name = () => PanelOpen ? Loc.S("Закрыть", "Close") : Loc.S("Настройки", "Settings") + (HasUpdate ? ", " + Loc.S("Доступно обновление", "Update available") : "");
            Access.Of(_gear).Round = Ring;
            _root.Children.Add(_gear);

            // "‹" — back from a settings sub-page to the list. Sits left of the ">" that closes the panel and only
            // shows while a sub-page is open: it grows out of the close button (scale + slide + fade).
            var navBase = new RingBase();
            _navIcon = new VectorIcon(IconKind.ChevronDown, 24, Theme.Ink)
            {
                IsHitTestVisible = false, Margin = new Thickness(-2, 0, 0, 0),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(90),
            };
            _navBackInner = new Grid { Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
            var nt = new TransformGroup();
            nt.Children.Add(_navBackScale);
            nt.Children.Add(_navBackX);
            _navBackInner.RenderTransform = nt;
            _navBackInner.Children.Add(navBase);
            _navBackInner.Children.Add(_navIcon);
            _navBack = new AGrid { Width = Ring, Height = Ring, Cursor = Cursors.Hand, Background = Brushes.Transparent, IsHitTestVisible = false };
            _navBack.Children.Add(_navBackInner);
            Loc.Name(_navBack, "Назад", "Back");
            _navBack.MouseEnter += (_, __) => navBase.Track.Stroke = Theme.Text3;
            _navBack.MouseLeave += (_, __) => navBase.Track.Stroke = Theme.Track;
            Ui.Click(_navBack, () => PopPage());
            Access.Of(_navBack).Round = Ring;
            _root.Children.Add(_navBack);

            // battery: pointing at it brings the charge of this computer and the connected devices, a click their names
            _batBtn = new AGrid { Width = Ring, Height = Ring, Cursor = Cursors.Hand, Background = Brushes.Transparent };
            _batBtn.Children.Add(_batBase);
            _batBtn.Children.Add(_newsArc);
            _batBtn.Children.Add(_batIcon);
            _batBtn.Children.Add(_newsIcon);
            _batBtn.Children.Add(_lowDot);
            Ui.Click(_batBtn, () => OpenPanel(Big.Devices));
            var bat = Access.Of(_batBtn);
            bat.Round = Ring;
            bat.Name = () => Loc.S("Устройства: ", "Devices: ") + ((_testBatteries ?? _lastBatteries) is { Count: > 0 } found
                ? string.Join("; ", found.Select(d => d.Title + ", " + d.Percent + "%" + (d.Charging ? Loc.S(", заряжается", ", charging") : "")))
                : Loc.S("нет устройств с батареей", "none with a battery"));
            _root.Children.Add(_batBtn);

            var mixBase = _mixBase;
            _mixBtn = new AGrid { Width = Ring, Height = Ring, Cursor = Cursors.Hand, Background = Brushes.Transparent };
            _mixBtn.Children.Add(_mixFace);
            _mixFace.Children.Add(mixBase);
            _mixFace.Children.Add(new VectorIcon(IconKind.Sliders, 20, Theme.Ink) { IsHitTestVisible = false });
            Loc.Name(_mixBtn, "Микшер", "Mixer");
            _mixBtn.MouseEnter += (_, __) => mixBase.Track.Stroke = Theme.Text3;
            _mixBtn.MouseLeave += (_, __) => mixBase.Track.Stroke = Theme.Track;
            Ui.Click(_mixBtn, () => OpenPanel(Big.Mixer));
            _mixBtn.Children.Add(_count);
            Access.Of(_mixBtn).Round = Ring;
            Access.Of(_mixBtn).Name = () => Loc.S("Микшер", "Mixer") + (_over.Count > 0 ? Loc.S(", не показано: ", ", not shown: ") + _over.Count : "");
            _root.Children.Add(_mixBtn);

            BuildVpn();
            _root.Children.Add(_playerCard.Button);
            _grow = new FrameworkElement[] { _gear, _navBack, _batBtn, _mixBtn, _vpnBtn, _playerCard.Button }.Select(b => new GrowingButton(b, Wake)).ToArray();
            _stripHost.Children.Add(_strip);
            _root.Children.Add(_stripHost);
            _root.Children.Add(_playerCard);
            Panel.SetZIndex(_playerCard, 1);   // over the card of the app
            _playerCard.VolumeChanged += () => ShowVolume(_playerCard.App);
            Panel.SetZIndex(_mixer, 1);
            _root.Children.Add(_mixer);
            Panel.SetZIndex(_devicesPanel, 1);
            _root.Children.Add(_devicesPanel);

            // "nothing is playing" — an empty ring with a muted speaker, same size as an item
            _placeholder = new Grid { Width = Dim.ColW, Height = Dim.ItemH, IsHitTestVisible = false, Opacity = 0 };
            var pr = new Grid { Width = Ring, Height = Ring, VerticalAlignment = VerticalAlignment.Top };
            pr.Children.Add(new RingBase());
            var silent = new SlashHost(new VectorIcon(IconKind.SpeakerWaves, 20, Theme.Ink), Ring, 20);
            silent.Set(1);
            pr.Children.Add(silent);
            _placeholder.Children.Add(pr);
            _root.Children.Add(_placeholder);
        }

        // ------------------------------------------------------------------ hover card

        void BuildHoverCard()
        {
            _hc = new Grid { Width = CardW, Height = CardH, Opacity = 0, Background = Brushes.Transparent };
            var inner = new Grid { Margin = new Thickness(CardPadL, CardPadTop, CardPadR, CardPadV) };
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TitleRow) });
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });   // room for the player, see UpdateHoverCard
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            inner.VerticalAlignment = VerticalAlignment.Top;   // the actions unroll below it
            _hc.Children.Add(inner);
            _hcInner = inner;

            // title row: name (+ chevron for the output device and the microphone), and at the right a small pin if the app is pinned, and "⋯"
            // its buttons are taller than the row and reach into the one of the slider: there they come first
            var titleRow = new Grid { Margin = new Thickness(0, (TitleRow - Dim.Button) / 2, 0, (TitleRow - Dim.Button) / 2) };
            Panel.SetZIndex(titleRow, 1);
            // the chevron sits at the far right of the row, so the device name gets all the room before it
            // the 28 px line box puts the letters ~3 px below the middle of the row: lift the name (and chevron)
            // so their cap height lines up with the centre of the "⋯" button
            var titleBtn = new ADock { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, TitleLift) };
            _hcChevron = new VectorIcon(IconKind.ChevronDown, 12, Theme.Text2);
            _hcChevron.Margin = new Thickness(Dim.Tight, TitleLift - 1, 0, 0);   // level with the letters
            _hcChevron.RenderTransformOrigin = new Point(0.5, 0.5);
            _hcChevron.RenderTransform = new RotateTransform();
            DockPanel.SetDock(_hcChevron, Dock.Right);
            titleBtn.Children.Add(_hcChevron);
            _hcTitle = Ui.Styled("", Ui.Style.Heading, Theme.Text);
            _hcTitle.VerticalAlignment = VerticalAlignment.Center;
            _hcTitle.HorizontalAlignment = HorizontalAlignment.Left;
            _hcTitleBox = new Grid { Children = { _hcTitle } };
            titleBtn.Children.Add(_hcTitleBox);
            Ui.Click(titleBtn, () =>
            {
                if (HasDevices(_cardApp)) ToggleDeviceList();
                else if (CanOpen(_cardApp)) _open(_playerCard.App == _cardApp ? _playerCard.Track : null, _cardApp);   // a browser: the tab the player shows
            });
            Access.Of(titleBtn).Enabled = () => HasDevices(_cardApp) || CanOpen(_cardApp);
            Access.Of(titleBtn).Name = () => (_cardApp?.IsMaster == true ? Loc.S("Устройство вывода: ", "Output device: ") : _cardApp?.IsMic == true ? (_cardApp.Mute ? Loc.S("Микрофон выключен", "Microphone off") : Loc.S("Микрофон", "Microphone")) + ": " : CanOpen(_cardApp) ? Loc.S("Открыть окно: ", "Open the window: ") : "") + _hcTitle.Text;
            titleBtn.MouseEnter += (_, __) => { _titleHot = true; if (_hcTitleRun != null) _hcTitleRun.Hot = true; if (HasDevices(_cardApp)) _hcChevron.Hot = true; };
            titleBtn.MouseLeave += (_, __) => { _titleHot = false; if (_hcTitleRun != null) _hcTitleRun.Hot = false; _hcChevron.Hot = false; };
            titleRow.Children.Add(titleBtn);
            _hcTitleBtn = titleBtn;

            _hcPinMark = new VectorIcon(IconKind.Pin, 14, Theme.Text2)
            {
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, DotsW + PinGap, 0), IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(45),   // the needle points to the bottom-left
            };
            titleRow.Children.Add(_hcPinMark);

            // "⋯" has no frame: the dots themselves light up. They end where the slider ends, the target is larger
            _hcMore = new ABorder
            {
                Width = Dim.Button, Height = Dim.Button, Background = Brushes.Transparent, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right,
                Child = new VectorIcon(IconKind.Dots, 16, _moreInk) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, -1, 0) },
            };
            Loc.Name(_hcMore, "Действия", "Actions");
            _hcMore.MouseEnter += (_, __) => PaintMore(true);
            _hcMore.MouseLeave += (_, __) => PaintMore(true);
            Theme.Changed += () => PaintMore(false);
            PaintMore(false);
            Ui.Click(_hcMore, () => { if (_menuOpen = !_menuOpen) _deviceListOpen = false; PaintMore(true); Wake(); });
            titleRow.Children.Add(_hcMore);
            inner.Children.Add(titleRow);

            // volume slider: a plain line at rest, a pill with the percent while it is being moved
            _hcSlider = new MiniSlider(Colors.White) { VerticalAlignment = VerticalAlignment.Center, Inside = true };   // the pill keeps clear of the sign
            _hcSlider.ValueChanged += v =>
            {
                if (_cardApp == null) return;
                _cardApp.SetVolume(v, v > 0);
                if (!_cardApp.Mute) _silentT.Snap(0);   // the knob is where it was put
            };
            _hcSlider.Real = () => _cardApp?.Volume ?? 0;
            (_hcSlider.ReadBefore, _hcSlider.WriteBefore) = (() => _cardApp?.Before, v => { if (_cardApp != null) _cardApp.Before = v; });
            _hcSlider.Margin = new Thickness(VolumeIcon.Room, -6, 0, -6);   // taller hit target than the row
            Grid.SetRow(_hcSlider, 2);
            inner.Children.Add(_hcSlider);
            _hcVolIcon = new VolumeIcon(() =>
            {
                if (_cardApp == null) return;
                _cardApp.ToggleSound();
                if (!_cardApp.Mute) _hcSlider.Show(_hcSlider.Value);
                Wake();
            }) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -6, 0, -6) };
            Grid.SetRow(_hcVolIcon, 2);
            inner.Children.Add(_hcVolIcon);
            _hcValues = _hcSlider;

            // in place of the slider once the app is hidden: says so, and where to find it later
            _hcHiddenNote = Ui.Styled("", Ui.Style.Footnote, Theme.Text2);   // the words depend on what it is, see UpdateHoverCard
            _hcHiddenNote.VerticalAlignment = VerticalAlignment.Top;
            _hcHiddenNote.Margin = new Thickness(0, -3, 0, -2 * Ui.LhFootnote);   // two lines, taller than the slider's row
            _hcHiddenNote.IsHitTestVisible = false;
            Loc.Mirror(_hcHiddenNote);
            Grid.SetRow(_hcHiddenNote, 2);
            inner.Children.Add(_hcHiddenNote);

            // per-window volume (several windows of the app play sound)
            _hcStreams = new StackPanel { Visibility = Visibility.Collapsed };
            Loc.Changed += () => _subW = 0;   // the subtitle width is measured per language
            _hcSub = Loc.Bind(Ui.Styled("", Ui.Style.Footnote, Theme.Text2), "У вас несколько активных окон", "You have several active windows");
            Loc.Mirror(_hcSub);
            _hcSub.Height = SubH;
            _hcSub.Margin = new Thickness(0, 0, 0, Gap);
            _hcStreams.Children.Add(_hcSub);
            Grid.SetRow(_hcStreams, 2);
            inner.Children.Add(_hcStreams);

            // the list of outputs or microphones
            _hcDevices = new StackPanel();
            _deviceScroll = Ui.Scroll(_hcDevices);
            _deviceScroll.ScrollChanged += (_, __) => FadeEnds(_deviceScroll, DeviceRowH);
            _deviceScroll.Visibility = Visibility.Collapsed;
            _deviceScroll.VerticalAlignment = VerticalAlignment.Top;
            _deviceScroll.Margin = new Thickness(-Gap, 0, -Gap, 0);   // a lit row reaches past the words
            Grid.SetRow(_deviceScroll, 2);
            inner.Children.Add(_deviceScroll);

            BuildPeople();
            BuildActions();

            _hc.MouseWheel += (_, e) =>
            {
                e.Handled = true;
                if (WheelPeople(e)) return;
                if (_cardApp == null || _deviceListOpen) return;
                _cardApp.ChangeVolume(Ui.WheelStep(e), e.Delta > 0);
                ShowVolume(_cardApp);
            };
            _root.Children.Add(_playerCard.Backdrop);
            _root.Children.Add(_hc);
        }

        /// <summary>The card of the main volume lists the outputs, the one of the microphone the microphones.</summary>
        bool HasDevices(AudioApp app) => app != null && (app.IsMaster || app.IsMic && !_settings.IsHidden(app.PinKey));

        /// <summary>The list under the name of the device: a click sets the Windows default.</summary>
        void ToggleDeviceList()
        {
            _deviceListOpen = !_deviceListOpen && HasDevices(_cardApp);
            if (_deviceListOpen)
            {
                _menuOpen = false;
                FillDeviceList(CardDevices());
            }
            Wake();
        }

        /// <summary>The rows of a list share this much more room, in whole pixels counted from the first one.</summary>
        static void SpreadRows(Panel list, double more)
        {
            for (int i = 0; i < list.Children.Count; i++)
            {
                var row = (FrameworkElement)list.Children[i];
                double top = i == 0 ? 0 : Math.Round(i * more) - Math.Round((i - 1) * more);
                if (row.Margin.Top != top) row.Margin = new Thickness(row.Margin.Left, top, row.Margin.Right, row.Margin.Bottom);
            }
        }

        void FitLists()
        {
            if (_deviceListOpen && _deviceScroll.Height != DevicesH) _deviceScroll.Height = DevicesH;
            double routes = Math.Max(0, RoutesH - RoutesPad - RoutesEnd);
            if (_routeOpen && _routeScroll.Height != routes) _routeScroll.Height = routes;
        }

        List<AudioService.OutputDevice> CardDevices() => _cardApp.IsMic ? _audio.InputDevices() : _audio.OutputDevices();

        /// <param name="again">The list is open already: it stays where it is scrolled to.</param>
        void FillDeviceList(List<AudioService.OutputDevice> devices, bool again = false)
        {
            bool mic = _cardApp.IsMic;
            _devices = devices.ToList();
            if (!again) _deviceScroll.ScrollToTop();
            OutputRows(_hcDevices, _devices, NameW, 0, Theme.Veil, dev =>
            {
                if (!dev.IsDefault || mic) _ = mic ? SwitchInput(dev.Id) : SwitchOutput(dev.Id);   // the card does not wait for Windows. The microphone shown may not be the default one yet
                _deviceListOpen = false;
                SyncItems();
            });
            if (_devices.Count == 0)
            {
                var none = Ui.Styled(mic ? Loc.S("Нет микрофона", "No microphone") : Loc.S("Нет устройств вывода", "No output devices"), Ui.Style.Body, Theme.Text2);
                none.Margin = new Thickness(Gap, 0, Gap, 0);
                _hcDevices.Children.Add(none);
            }
        }

        static bool SameDevices(List<AudioService.OutputDevice> a, List<AudioService.OutputDevice> b) =>
            a.Select(d => (d.Id, d.Name, d.IsDefault)).SequenceEqual(b.Select(d => (d.Id, d.Name, d.IsDefault)));

        /// <summary>A device came or went while a list of them is open: that of the card, or that of the outputs for one app.</summary>
        void RefreshDeviceList()
        {
            if (Dragging) { _listsOwed = true; return; }   // a row that is pressed stays till it is let go
            if (!_menuOpen || !_routeOpen) _routeKey = null;   // the row of the app names its output again
            if (_routeOpen && IsApp(_cardApp))
            {
                var routes = RouteChoices(_cardApp);
                if (SameDevices(routes, _routes)) return;
                Refocus(_hcRoutes, () => FillRoutes(_cardApp, routes), _hcRouteBtn);
                Wake();
                return;
            }
            if (!_deviceListOpen || !HasDevices(_cardApp)) return;
            var now = CardDevices();
            if (SameDevices(now, _devices)) return;
            Refocus(_hcDevices, () => FillDeviceList(now, again: true), _hcTitleBtn);
            Wake();
        }

        /// <summary>The rows are made anew; the keyboard stays on the one with the same number, or goes to what opened the list.</summary>
        void Refocus(Panel list, Action fill, FrameworkElement opener)
        {
            int at = _focus == null ? -1 : list.Children.IndexOf(_focus);
            bool within = _focus != null && list.IsAncestorOf(_focus);
            fill();
            if (within) FocusOn(at >= 0 && at < list.Children.Count && list.Children[at] is ABorder row ? row : opener);
        }

        /// <summary>The outputs for this app alone, "as in Windows" first. They roll down under their row and push the rows below out of the menu.</summary>
        void ToggleRoutes()
        {
            var app = _cardApp;
            if (!IsApp(app) || _broughtAt != null && DateTime.Now - _broughtAt < UndoGuard) return;
            _routeOpen = !_routeOpen;
            if (_routeOpen)
            {
                _routeScroll.ScrollToTop();
                FillRoutes(app, RouteChoices(app));
            }
            else if (_focus != null && _hcRoutes.IsAncestorOf(_focus)) FocusOn(_hcRouteBtn);
            Wake();
        }

        List<AudioService.OutputDevice> _routes = new List<AudioService.OutputDevice>();

        List<AudioService.OutputDevice> RouteChoices(AudioApp app)
        {
            string chosen = _audio.RouteOf(app);
            var rows = _audio.OutputDevices().Select(d => new AudioService.OutputDevice { Id = d.Id, Name = d.Name, IsDefault = d.Id == chosen }).ToList();
            bool own = rows.Any(d => d.IsDefault);   // the chosen device may be gone
            rows.Insert(0, new AudioService.OutputDevice { Id = null, Name = Loc.S("Как в системе", "Same as Windows"), IsDefault = !own });
            return rows;
        }

        void FillRoutes(AudioApp app, List<AudioService.OutputDevice> rows)
        {
            _routes = rows;
            OutputRows(_hcRoutes, rows, MenuW - 2 * MenuPadX, RoutesPad, Theme.Veil, idle: OnArt ? Theme.ArtText2 : Theme.TabIdle, pick: dev =>
            {
                if (!dev.IsDefault && !_audio.Route(app, dev.Id)) { SayOutputRefused(); return; }
                _routeKey = null;   // the row reads its device again
                ToggleRoutes();
            }, pad: MenuPadX - RoutesPad);
        }

        /// <param name="margin">of a row at its sides; its text begins <paramref name="pad"/> further in</param>
        void OutputRows(StackPanel list, List<AudioService.OutputDevice> devices, double nameW, double margin, Brush lit, Action<AudioService.OutputDevice> pick, double pad = Gap, Brush idle = null)
        {
            list.Children.Clear();
            _outputNames.Clear();
            foreach (var d in devices)
            {
                var dev = d;
                var name = new Marquee(() => Ui.CenterIn(Ui.Styled(dev.Name, Ui.Style.Body, dev.IsDefault ? Theme.Text : idle ?? Theme.TabIdle)), nameW, DeviceRowH);
                var row = new ABorder { Height = DeviceRowH, CornerRadius = new CornerRadius(Dim.SegPillRadius), Background = Brushes.Transparent, Cursor = Cursors.Hand, Padding = new Thickness(pad, 0, pad, 0), Margin = new Thickness(margin, 0, margin, 0), Child = name };
                _outputNames.Add((row, name));
                Ui.Click(row, () => pick(dev), Ui.Lights(row, l =>
                {
                    row.Background = l == Lighting.Rest ? Brushes.Transparent : l == Lighting.Hover ? lit : Theme.Pressed(lit);
                    name.Hot = l != Lighting.Rest;
                }));
                AutomationProperties.SetName(row, dev.Name + (dev.IsDefault ? Loc.S(", выбрано", ", selected") : ""));
                list.Children.Add(row);
            }
        }

        void UpdateHoverCard()
        {
            var app = _cardApp;
            if (app == null) return;
            bool mute = app.Mute;
            float vol = app.Volume;

            string title = app.IsMaster ? _audio.DeviceName : app.IsSystem ? Loc.S("Системные звуки", "System sounds") : app.IsMic ? _audio.MicName ?? Loc.S("Микрофон", "Microphone") : app.Name;
            if (_hcTitle.Text != title)
            {
                if (_titleOf == app && app.IsMic) Ui.FadeIn(_hcTitleBox);
                _hcTitle.Text = title;
            }
            _titleOf = app;
            // the pin and the dots stay where they are, the name gets the room before them
            bool marked = IsApp(app) && _settings.Pinned.Contains(app.PinKey) && !_settings.IsHidden(app.PinKey);
            bool lists = HasDevices(app);
            double dots = app.IsMaster ? 0 : Dim.Button;   // the chevron comes before the dots
            double after = lists ? dots + ChevronW : marked ? DotsW + PinGap + _hcPinMark.Width + PinGap : Dim.Button;
            if (_titleFor != (title, NameW - after))
            {
                _titleFor = (title, NameW - after);
                _hcTitleBox.Children.Remove(_hcTitleRun);
                _hcTitleRun = null;
                TextBlock Line() => Ui.Styled(title, Ui.Style.Heading, Theme.Text);
                if (lists || Ui.Wanted(Line()).Width > NameW - after)
                {
                    _hcTitleRun = new Marquee(Line, NameW - after, Ui.LhHeading) { Hot = _titleHot, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                    _hcTitleBox.Children.Add(_hcTitleRun);
                }
            }
            _hcTitle.Visibility = _hcTitleRun != null ? Visibility.Hidden : Visibility.Visible;   // it still gives the row its height
            _hcChevron.Visibility = lists ? Visibility.Visible : Visibility.Collapsed;
            ((RotateTransform)_hcChevron.RenderTransform).Angle = _deviceListOpen ? 180 : 0;
            var multi = _deviceListOpen ? null : MultiStreams();
            _hcValues.Visibility = _deviceListOpen || multi != null ? Visibility.Collapsed : Visibility.Visible;
            _hcStreams.Visibility = multi != null ? Visibility.Visible : Visibility.Collapsed;
            if (multi != null) SyncStreamRows(multi, app);
            _deviceScroll.Visibility = _deviceListOpen ? Visibility.Visible : Visibility.Collapsed;

            _hcSlider.Tint(mute ? Theme.MutedFill(Theme.Text3.Color) : app.Mono ? Theme.Ink.Color : app.Accent, mute ? 1 : 0);

            // the main volume is shown or hidden by its switch in the settings
            bool actions = HasActions(app);
            bool hidden = actions && _settings.IsHidden(app.PinKey), pinned = IsApp(app) && _settings.Pinned.Contains(app.PinKey);
            string note = HiddenNote(app);
            if (_hcHiddenNote.Text != note) _hcHiddenNote.Text = note;
            _hcRoute.Visibility = _hcRouteLine.Visibility = RouteRow ? Visibility.Visible : Visibility.Collapsed;
            _hcKeep.Visibility = _hcKeepLine.Visibility = _hcHeard.Visibility = _hcHeardLine.Visibility = IsApp(app) ? Visibility.Visible : Visibility.Collapsed;
            // another app's card shows its state at once; a click on the same card is animated
            bool same = app.PinKey == _menuKey;
            _menuKey = app.PinKey;
            void Show(Tween t, bool on, double ms)
            {
                double to = on ? 1 : 0;
                if (!same) t.Snap(to);
                else if (t.Target != to) t.Go(to, ms, always: true);
            }
            Show(_menuT, _menuOpen, _menuOpen ? 220 : 120);
            if (!_menuOpen) _routeOpen = false;
            Show(_routeT, _routeOpen, _routeOpen ? 220 : 180);
            double rolled = RoutesH * _routeT.Value;
            _hcRouteFold.Height = rolled;
            _hcRouteFold.Visibility = rolled > 0.5 ? Visibility.Visible : Visibility.Collapsed;
            _hcRouteFold.IsHitTestVisible = _routeOpen;
            _routeTurn.Angle = -90 * (1 - _routeT.Value);
            // pointing aside it is narrower: what is seen of it always ends on the line where the switches end
            double free = ChevAside + (ChevDown - ChevAside) * _routeT.Value;
            _hcRouteChev.Margin = new Thickness(Dim.Tight + free - ChevDown - 1, 1, MenuPadX - free, 0);
            double extra = (RoutesH - RestH) * _routeT.Value;
            _hcMenu.Height = MenuH + extra;
            _hcBelow.Height = RouteRow ? RestH + extra : double.NaN;
            ((TranslateTransform)_hcRest.RenderTransform).Y = rolled;
            _hcRest.Opacity = 1 - _routeT.Value;
            _hcRest.Visibility = _routeT.Value < 0.995 ? Visibility.Visible : Visibility.Hidden;
            _hcRest.IsHitTestVisible = !_routeOpen;
            if (!_menuOpen) _routeKey = null;
            else if (RouteRow && _routeKey != app.Key)
            {
                _routeKey = app.Key;
                _routeId = _audio.RouteOf(app);
                _routeName = _routeId == null ? null : _audio.OutputDevices().FirstOrDefault(d => d.Id == _routeId)?.Name;
                RouteText();
            }
            // without sound the slider stands at 0, the volume itself is kept
            bool back = same && !mute && _silentT.Value > 0;
            if (same && mute && vol > 0 && _silentT.Target != 1) _hcSlider.Hush();
            Show(_silentT, mute, 220);
            double at = vol * (1 - _silentT.Value);
            if (back) _hcSlider.Show(at);   // on its way back it tells the volume, and for a moment after
            else _hcSlider.SetValue(at);
            Show(_undoT, hidden, 220);
            Show(_headT, Head > 0, 200);
            Show(_pinT, pinned && !hidden, 200);
            if (!same || _hcPinSwitch.IsOn != pinned) _hcPinSwitch.Set(pinned, same);
            bool heard = _settings.SoloHeard.Contains(app.PinKey);
            if (!same || _hcHeardSwitch.IsOn != heard) _hcHeardSwitch.Set(heard, same);

            double gone = _undoT.Value, pin = _pinT.Value;
            SyncPeople(app);
            _hcPeople.Opacity = 1 - gone;
            _hcPeople.IsHitTestVisible = !hidden;
            // the name gives way to the track; its row with the pin and the dots goes to the middle of it, the volume below the buttons
            double head = _headT.Value, down = HeadDown * head, more = HeadMore * head;
            _hcInner.Margin = new Thickness(CardPadL, CardPadTop + down, CardPadR, CardPadV);
            _hcInner.RowDefinitions[1].Height = new GridLength(more - down);
            _hcInner.Height = CardBaseHeight() - Head + more - down - PeopleHeight() - CardPadTop - CardPadV;
            _hcTitleBtn.Opacity = 1 - head;
            _hcTitleBtn.Visibility = head < 0.99 ? Visibility.Visible : Visibility.Hidden;
            _hcTitleBtn.IsHitTestVisible = head < 0.5;
            if (PlaysIn(app)) _playerCard.Less = pinned && !hidden ? DotsW + PinGap + _hcPinMark.Width + PinGap : Dim.Button;
            _hcMenu.Margin = new Thickness(MenuShift, CardBaseHeight() - CardPadV + MenuTop, 0, 0);
            _hcMenu.Opacity = _menuT.Value;
            _hcMenu.Visibility = _menuT.Value > 0.005 ? Visibility.Visible : Visibility.Collapsed;
            _hcMenu.IsHitTestVisible = _menuOpen;
            _hcMore.Visibility = actions ? Visibility.Visible : Visibility.Collapsed;
            _hcMore.Opacity = 1 - gone;
            _hcMore.IsHitTestVisible = !hidden;
            PaintMore(same);
            _hcSlider.Opacity = _hcVolIcon.Opacity = 1 - gone;
            _hcSlider.IsHitTestVisible = _hcVolIcon.IsHitTestVisible = !hidden;
            _hcVolIcon.Visibility = _hcValues.Visibility;
            _hcVolIcon.Show(vol, mute, app.IsMic, same);
            _hcStreams.Opacity = 1 - gone;
            _hcStreams.IsHitTestVisible = !hidden;
            _hcHiddenNote.Opacity = _hcUndoText.Opacity = gone;
            _hcHiddenNote.Visibility = gone > 0.005 ? Visibility.Visible : Visibility.Collapsed;
            _hcHideText.Opacity = 1 - gone;
            _hcKeep.Opacity = _hcHeard.Opacity = 1 - 0.65 * gone;
            _hcKeep.IsHitTestVisible = _hcHeard.IsHitTestVisible = !hidden;
            var undoInk = app.Mono ? Theme.Ink.Color : Theme.VisibleText(app.Accent);
            if (_undoInk.Color != undoInk) _undoInk.Color = undoInk;
            _hcPinMark.Opacity = pin;
            _hcPinMark.Brush = OnArt ? Theme.ArtText2 : Theme.Text2;
            _hcVolIcon.OnArt = OnArt;
            PaintOver();
            bool opens = CanOpen(app);
            _hcTitleBtn.HorizontalAlignment = opens ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;   // only the name is clicked
            _hcTitleBtn.Margin = new Thickness(0, 0, lists ? dots : after, TitleLift);
            // a title that can be clicked shows the hand cursor
            _hcTitleBtn.Cursor = lists || opens ? Cursors.Hand : null;

        }

        /// <summary>The gradient goes on under the menu and the voices: what is grey there would be lost in it.</summary>
        void PaintOver()
        {
            Brush second = OnArt ? Theme.ArtText2 : Theme.Text2, line = OnArt ? Theme.ArtRail : Theme.Sep;
            if (_hcRouteLine.Background == line && _peopleHead.Foreground == second && _hcHiddenNote.Foreground == second) return;
            _hcRouteValue.Foreground = OnArt ? Theme.ArtText2 : Theme.Value;
            _hcRouteLine.Background = _hcKeepLine.Background = _hcHeardLine.Background = line;
            _hcHiddenNote.Foreground = _peopleHead.Foreground = second;
        }

        /// <summary>Everything but the main volume can be hidden from the panel.</summary>
        static bool HasActions(AudioApp app) => app != null && !app.IsMaster;
        /// <summary>A program: it can be kept in the panel while it is silent, and have an output and several windows of its own.</summary>
        static bool IsApp(AudioApp app) => HasActions(app) && !app.IsSystem && !app.IsMic;

        /// <summary>A click on its name in the card opens its window.</summary>
        static bool CanOpen(AudioApp app) => IsApp(app) && app.Path != null;

        static string HiddenNote(AudioApp app) =>
            app.IsMic ? Loc.S("Микрофон скрыт.\nВернуть можно в настройках", "The microphone is hidden.\nYou can restore it in Settings")
            : app.IsSystem ? Loc.S("Кнопка скрыта.\nВернуть можно в настройках", "The button is hidden.\nYou can restore it in Settings")
            : Loc.S("Приложение скрыто.\nВернуть можно в настройках", "The app is hidden.\nYou can restore it in Settings");

        void PaintMore(bool animate)
        {
            bool lit = _menuOpen || _hcMore.IsMouseOver;
            if (animate && lit == _moreLit && OnArt == _moreOnArt) return;
            (_moreLit, _moreOnArt) = (lit, OnArt);
            Ui.FadeInk(_moreInk, OnArt ? (lit ? Theme.Text : Theme.ArtText2).Color : (lit ? Theme.Ink : Theme.Text2).Color, animate);
        }

        /// <summary>What "⋯" opens: the output, switches that keep the app in the panel and heard during "Соло", and "hide". Once the app is hidden the same
        /// row, still under the pointer, takes that back; the card keeps its size.</summary>
        VectorIcon _hcRouteChev;
        void StretchRows()
        {
            void Set(FrameworkElement el, double h) { if (el.Height != h) el.Height = h; }
            // whole pixels, counted from the first row, or the rounding of every row would add up
            var rows = !RouteRow || MenuRows < 2 ? new List<FrameworkElement>() : new List<FrameworkElement> { _hcRoute, _hcKeep, _hcHeard, _hcHide };
            if (rows.Count == 0) foreach (var row in new FrameworkElement[] { _hcKeep, _hcHeard, _hcHide }) Set(row, MenuRowH);
            // the first and the last row get only half of it, on the side of the other rows
            double End(int k) => k == 0 ? 0 : Math.Round((k == rows.Count ? k - 1 : k - 0.5) * _rowMore);
            for (int k = 0; k < rows.Count; k++) Set(rows[k], MenuRowH + End(k + 1) - End(k));
            SpreadRows(_hcRoutes, _outMore);
        }

        void BuildActions()
        {
            // "Выход звука": the device of this app alone; rolls the list of outputs down under itself
            _hcRouteValue = Ui.Styled(Loc.S("Системный", "Default"), Ui.Style.Body, Theme.Value);
            _hcRouteValue.TextTrimming = TextTrimming.CharacterEllipsis;
            _hcRouteValue.TextAlignment = TextAlignment.Right;
            _hcRouteValue.Margin = new Thickness(Dim.Tight, 0, 0, 0);
            _hcRouteValue.VerticalAlignment = VerticalAlignment.Center;
            var routeChev = _hcRouteChev = new VectorIcon(IconKind.RowChevron, ChevBox, Theme.Text)
            {
                Margin = new Thickness(Dim.Tight, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _routeTurn = new RotateTransform(-90),
            };
            routeChev.ClearValue(FlowDirectionProperty);   // it points along the text, so it is mirrored with it
            var route = new AGrid { Height = MenuRowH, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            route.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            route.ColumnDefinitions.Add(new ColumnDefinition());
            route.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var routeTitle = Loc.Bind(RowTitle(""), "Вывод", "Output");
            routeTitle.VerticalAlignment = VerticalAlignment.Center;
            routeTitle.Margin = new Thickness(MenuPadX, 0, 0, 0);
            route.Children.Add(routeTitle);
            // a long device name ends in "…" before the chevron
            Grid.SetColumn(_hcRouteValue, 1);
            route.Children.Add(_hcRouteValue);
            Grid.SetColumn(routeChev, 2);
            route.Children.Add(routeChev);
            Loc.Changed += RouteText;
            var routeCell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(MenuRadius), Child = route };
            var routeLine = Separator();
            routeLine.Margin = new Thickness(MenuPadX, 0, MenuPadX, 0);
            Ui.Click(route, ToggleRoutes, LightRow(route, routeCell, Theme.Veil, routeLine));
            Loc.Name(route, "Вывод звука", "Output");
            Access.Of(route).Name = () => Loc.S("Вывод звука", "Output") + ", " + _hcRouteValue.Text;
            (_hcRoute, _hcRouteLine, _hcRouteBtn) = (routeCell, routeLine, route);
            _hcRoutes = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            _routeScroll = Ui.Scroll(_hcRoutes);
            _routeScroll.ScrollChanged += (_, __) => FadeEnds(_routeScroll, DeviceRowH);
            _routeScroll.VerticalAlignment = VerticalAlignment.Top;
            _routeScroll.Margin = new Thickness(0, RoutesPad, 0, RoutesEnd);
            _hcRouteFold = new Border { ClipToBounds = true, Height = 0, VerticalAlignment = VerticalAlignment.Top, Child = _routeScroll };

            AGrid Row(string ru, string en, double rightPad)
            {
                var row = new AGrid { Height = MenuRowH, Background = Brushes.Transparent };
                var text = Loc.Bind(RowTitle(""), ru, en);
                text.VerticalAlignment = VerticalAlignment.Center;
                text.Margin = new Thickness(MenuPadX, 0, rightPad, 0);
                row.Children.Add(text);
                return row;
            }
            (AGrid, Toggle) Switch(string ru, string en, Action click)
            {
                var sw = new Toggle(false, small: true) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, MenuPadX, 0) };
                var row = Row(ru, en, sw.Width + MenuPadX);
                row.Children.Add(sw);
                Loc.Name(row, ru, en);
                Ui.Click(row, click, sw.Press);
                Access.Of(row).On = () => sw.IsOn;
                return (row, sw);
            }
            (_hcKeep, _hcPinSwitch) = Switch("Всегда показывать", "Always show", TogglePin);
            (_hcHeard, _hcHeardSwitch) = Switch("Слышно при Соло", "Heard in Solo", ToggleHeard);

            var hide = Row("Скрыть из панели", "Hide from panel", MenuPadX);
            hide.Cursor = Cursors.Hand;
            _hcHideText = (TextBlock)hide.Children[0];
            _hcUndoText = Loc.Bind(Ui.Styled("", Ui.Style.Section, _undoInk), "Вернуть", "Undo");
            _hcUndoText.VerticalAlignment = VerticalAlignment.Center;
            _hcUndoText.Margin = _hcHideText.Margin;
            hide.Children.Add(_hcUndoText);
            var hideCell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(MenuRadius), Child = hide };
            Border keepLine = Separator(), line = Separator();
            keepLine.Margin = line.Margin = new Thickness(MenuPadX, 0, MenuPadX, 0);
            Ui.Click(hide, () =>
            {
                // the second half of a double click must not bring the app straight back
                if (_hiddenAt != null && DateTime.Now - _hiddenAt < UndoGuard) return;
                ToggleHidden();
            }, LightRow(hide, hideCell, Theme.Veil, line));
            Access.Of(hide).Name = () => _cardApp != null && _settings.IsHidden(_cardApp.PinKey) ? Loc.S("Вернуть в панель", "Show in panel again") : Loc.S("Скрыть из панели", "Hide from panel");

            route.VerticalAlignment = VerticalAlignment.Top;
            hide.VerticalAlignment = VerticalAlignment.Bottom;
            (_hcKeepLine, _hcHeardLine, _hcHide) = (keepLine, line, hideCell);
            _hcRest = new StackPanel { VerticalAlignment = VerticalAlignment.Top, RenderTransform = new TranslateTransform(), Children = { _hcKeep, keepLine, _hcHeard, line, hideCell } };
            _hcBelow = new AGrid { ClipToBounds = true, Children = { _hcRest, _hcRouteFold } };
            _hcMenu = new Border
            {
                Background = Brushes.Transparent, Height = MenuH, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
                Child = new StackPanel { Children = { routeCell, routeLine, _hcBelow } },
            };
            Loc.Mirror(_hcMenu);
            // lit, a row is a pill a little wider than its words; it still answers over the whole width
            foreach (var cell in new[] { routeCell, hideCell })
            {
                cell.Margin = new Thickness(MenuLit, 0, MenuLit, 0);
                ((FrameworkElement)cell.Child).Margin = new Thickness(-MenuLit, 0, -MenuLit, 0);
            }
            _hc.Children.Add(_hcMenu);
        }

        /// <summary>One label + slider per window; rebuilt only when the set of windows changes.</summary>
        void SyncStreamRows(List<AudioStream> streams, AudioApp app)
        {
            string sig = string.Join(",", streams.Select(s => s.Pid));
            if (sig != _streamSig)
            {
                _streamSig = sig;
                foreach (var r in _streamRows) _hcStreams.Children.Remove(r.Label.Parent as UIElement);
                _streamRows.Clear();
                for (int i = 0; i < streams.Count; i++)
                {
                    var st = streams[i];
                    var row = new StackPanel { Margin = new Thickness(0, i == 0 ? 0 : StreamGap, 0, 0) };
                    var label = Ui.Styled("", Ui.Style.Body, Theme.Text);
                    label.Height = StreamLabelH;
                    label.TextTrimming = TextTrimming.CharacterEllipsis;
                    row.Children.Add(label);
                    var slider = new MiniSlider(Colors.White) { Height = SliderH + 12, Margin = new Thickness(0, NameGap - 6, 0, -6), Inside = true };
                    slider.ValueChanged += v =>
                    {
                        st.Volume = (float)v;
                        if (st.Mute && v > 0) st.Mute = false;
                    };
                    row.Children.Add(slider);
                    _hcStreams.Children.Add(row);
                    _streamRows.Add((st, label, slider));
                }
            }
            foreach (var (st, label, slider) in _streamRows)
            {
                if (label.Text != st.Title) label.Text = st.Title ?? "";
                AutomationProperties.SetName(slider, Loc.S("Громкость окна", "Window volume") + (label.Text == "" ? "" : ": " + label.Text));
                bool mute = st.Mute;
                slider.Tint(mute ? Theme.MutedFill(Theme.Text3.Color) : app.Accent, mute ? 1 : 0);
                slider.SetValue(st.Volume);
            }
        }

        /// <summary>Hides the app or takes that back. A hidden app stays in the column until
        /// the pointer leaves its card. System sounds and the microphone have a switch in the settings for it.</summary>
        void ToggleHidden()
        {
            var app = _cardApp;
            if (!HasActions(app)) return;
            bool hide = !_settings.IsHidden(app.PinKey);
            if (hide && _solo.Is(app)) _solo.End(_audio.AllApps);   // without its ring there would be nothing to end it with
            if (app.IsMic) _settings.ShowMic = !hide;
            else if (app.IsSystem) _settings.ShowSystem = !hide;
            else if (hide) _settings.Hidden.Add(new HiddenApp { Key = app.PinKey, Name = app.Name, Path = app.Path });
            else _settings.Hidden.RemoveAll(h => h.Key == app.PinKey);
            _hiddenAt = hide ? DateTime.Now : null;
            Persist();
            foreach (var r in _resync) r();
            Wake();
        }

        void TogglePin()
        {
            var app = _cardApp;
            if (!IsApp(app)) return;
            if (!_settings.Pinned.Remove(app.PinKey)) _settings.Pinned.Add(app.PinKey);
            Persist();
            UpdateHoverCard();
        }

        /// <summary>"Слышно при Соло": works at once if that is on.</summary>
        void ToggleHeard()
        {
            var app = _cardApp;
            if (!IsApp(app)) return;
            if (!_settings.SoloHeard.Remove(app.PinKey)) _settings.SoloHeard.Add(app.PinKey);
            _solo.Step(_audio.AllApps);
            Persist();
            UpdateHoverCard();
            Wake();
        }

        // ------------------------------------------------------------------ settings panel

        /// <summary>The row of the volumes in Discord.</summary>
        static readonly (string Ru, string En) DiscordRow = ("Собеседники в Discord", "People in Discord");

        void BuildSettings()
        {
            _sc = new Grid { Width = SettingsTotalW, Height = SettingsH, Opacity = 0, Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
            var inner = new Grid { Margin = new Thickness(PanelPadL, Dim.PanelTop, G, G) };
            Loc.Mirror(inner);
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.Button) });
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.PanelBody - Dim.PanelTop - Dim.Button) });
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });   // body: what the panel height leaves
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.CardInside) });
            inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Ring) });
            _sc.Children.Add(inner);

            // header: the title on the left, lined up with the cells, which also keeps it
            // clear of the rounded corner. There is no close button: the gear below turns into a "back" arrow.
            var header = new Grid { ClipToBounds = true };
            // page title: Geist Bold 24 / line 28 / tracking −0.3, Primary Label. Two titles, so the
            // settings title and a sub-page title can cross over during the push like iOS navigation titles.
            _title = PageTitle();
            _titleOff = PageTitle();
            _titleOff.Opacity = 0;
            void Title() => _title.Text = TitleOf();
            Loc.Changed += Title;
            Title();
            header.Children.Add(_title);
            header.Children.Add(_titleOff);
            inner.Children.Add(header);

            var body = new StackPanel();
            void AddGroup(params Action<StackPanel>[] rows)
            {
                if (body.Children.Count > 0 && body.Children[^1] is Border) body.Children.Add(new Border { Height = Dim.FrameGap });   // under words they have the room they need
                var group = new StackPanel();
                foreach (var add in rows) add(group);
                body.Children.Add(Cell(group));
            }
            // its own version
            AddGroup(g => g.Children.Add(BuildUpdate()), g => AddToggle(g, "Проверять обновления", "Check for updates", () => _settings.CheckUpdates, SwitchUpdates));
            AddGroup(g => AddNav(g, "Плеер", "Player", PlayerAppName, () => { FillBrowsers(); PushPage(_playerPage, "Плеер", "Player"); }));
            // a cell of its own, so that the footnote is about its switch alone
            AddGroup(g => AddToggle(g, DiscordRow.Ru, DiscordRow.En, () => _settings.DiscordVoices, on => { _settings.DiscordVoices = on; UseDiscord(on); }));
            body.Children.Add(SectionFooter("Громкость каждого участника голосового канала.\nПримите запрос Hubby в окне Discord", "A volume for everyone in your voice channel.\nAccept Hubby’s request in the Discord window"));
            // how the panel looks
            body.Children.Add(Loc.Bind(BlockTitle("", body.Children[^1]), "Внешний вид", "Appearance"));
            AddGroup(
                g => AddNav(g, "Отображение кнопок", "Buttons shown", () => "", () => { ResetHidden(); PushPage(_buttonsPage, "Отображение кнопок", "Buttons shown"); }),
                g => AddNav(g, "Тема", "Theme", () => _settings.Theme == Theme.AsWindows ? Loc.S("Как в Windows", "Match Windows") : _settings.Theme == 2 ? Loc.S("Светлая", "Light") : _settings.Theme == 3 ? Loc.S("Стекло", "Glass") : Loc.S("Тёмная", "Dark"),
                            () => PushPage(_themePage, "Тема", "Theme")),
                g => AddNav(g, "Расположение", "Position", () => _settings.LeftEdge ? Loc.S("Слева", "Left") : Loc.S("Справа", "Right"),
                            () => { FillMonitors(); PushPage(_placePage, "Расположение", "Position"); }));
            // what it does
            AddGroup(
                g => AddNav(g, "Горячие клавиши", "Keyboard shortcuts", () => "", () => PushPage(_keysPage, "Горячие клавиши", "Keyboard shortcuts")),
                g => AddNav(g, "Уведомления", "Notifications", () => "", () => PushPage(_alertsPage, "Уведомления", "Notifications")));
            // the program
            AddGroup(
                g => AddNav(g, "Язык", "Language", () => Loc.NativeName, () => PushPage(_langPage, "Язык", "Language")),
                g => AddToggle(g, "Запуск с Windows", "Start with Windows", () => _settings.Autostart, on => _settings.Autostart = on));

            // sub-pages: a single cell of choices with a check mark on the current one
            _langPage = ChoicePage(Loc.Languages.Select(l => (l.name, l.name, (Func<bool>)(() => Loc.Lang == l.code), (Action)(() => SetLanguage(l.code)))).ToArray());
            _themePage = BuildThemePage(new (string ru, string en, Func<bool> on, Action pick)[]
            {
                ("Как в Windows", "Match Windows", () => _settings.Theme == Theme.AsWindows, () => SetTheme(Theme.AsWindows)),
                ("Тёмная", "Dark", () => _settings.Theme == 0, () => SetTheme(0)),
                ("Светлая", "Light", () => _settings.Theme == 2, () => SetTheme(2)),
                ("Стекло", "Glass", () => _settings.Theme == 3, () => SetTheme(3)),
            });

            // the pages share one clipped area; a sub-page slides over the list (with an opaque background)
            // on a low screen the list is taller than the panel and scrolls under the title
            body.Background = Brushes.Transparent;
            _rootScroll = Ui.Scroll(body);
            _rootPage = _rootScroll;
            _pages = new Grid { ClipToBounds = true };
            _placePage = BuildPlacePage();
            _buttonsPage = BuildButtonsPage();
            _alertsPage = BuildAlertsPage();
            _playerPage = BuildPlayerPage();
            _keysPage = BuildHotkeysPage();
            _updatePage = BuildUpdatePage();
            _subPages = new[] { _buttonsPage, _alertsPage, _langPage, _themePage, _placePage, _playerPage, _keysPage, _updatePage };
            foreach (var p in _subPages.Prepend(_rootPage))
            {
                p.RenderTransform = new TranslateTransform();
                _pages.Children.Add(p);
            }
            foreach (var p in _subPages) p.Visibility = Visibility.Collapsed;
            AddBody(inner, _pages);
            _sc.Children.Add(BuildUpdateFeet());
            ShowUpdate();

            _root.Children.Add(_sc);
            // the gear sits in the panel's footer, so it must stay above the panel to get hover and clicks
            Panel.SetZIndex(_sc, 1);
            if (_gear != null) Panel.SetZIndex(_gear, 2);
            if (_navBack != null) Panel.SetZIndex(_navBack, 2);   // same for the "‹" next to it
        }

        // ---- settings navigation (iOS-style push / pop) ----

        Grid _pages;
        ScrollViewer _rootScroll;
        FrameworkElement _rootPage, _buttonsPage, _alertsPage, _langPage, _themePage, _placePage, _playerPage;
        FrameworkElement[] _subPages;
        /// <summary>The pages opened from the settings list, the top one last, each with the row the keyboard was on.</summary>
        readonly List<(FrameworkElement Page, string Ru, string En, FrameworkElement From)> _opened = new();
        FrameworkElement _subPage => _opened.Count > 0 ? _opened[^1].Page : null;
        string TitleOf() => _opened.Count > 0 ? Loc.S(_opened[^1].Ru, _opened[^1].En) : Loc.S("Настройки", "Settings");

        // ---- device batteries ----

        Grid _batBtn, _mixBtn;
        readonly RingBase _batBase = new RingBase();
        /// <summary>
        /// A device is nearly empty (10 % or less): a dot in the red of a low battery in the devices menu, sitting on the
        /// ring at the bottom right with a gap cut out of the ring around it.
        /// </summary>
        const double LowDot = 10, LowGap = 2.5;
        static readonly Point LowAt = new Point(Ring / 2 + (Ring - Dim.RingStroke) / 2 * Math.Sqrt(0.5), Ring / 2 + (Ring - Dim.RingStroke) / 2 * Math.Sqrt(0.5));
        static readonly Geometry LowCut = Geometry.Combine(new RectangleGeometry(new Rect(0, 0, Ring, Ring)),
            new EllipseGeometry(LowAt, LowDot / 2 + LowGap, LowDot / 2 + LowGap), GeometryCombineMode.Exclude, null);
        readonly System.Windows.Shapes.Ellipse _lowDot = new System.Windows.Shapes.Ellipse
        {
            Width = LowDot, Height = LowDot, Fill = Theme.BatteryLow, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(LowAt.X - LowDot / 2, LowAt.Y - LowDot / 2, 0, 0),
        };
        /// <summary>"+7": how many apps the column has no room for, on the ring of the mixer at the bottom right and within its
        /// square, with the same gap around it as the red dot.</summary>
        const double CountH = 16;
        readonly RingBase _mixBase = new RingBase();
        readonly Grid _mixFace = new Grid { Width = Ring, Height = Ring };   // the ring and the sign, the gap is cut out of both
        readonly Border _count = new Border
        {
            Height = CountH, CornerRadius = new CornerRadius(CountH / 2), Background = Theme.Ink, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = Ui.T("", 10, Theme.OnInk, Ui.Strong),
        };

        void ShowCount(int n)
        {
            var text = (TextBlock)_count.Child;
            string s = n > 0 ? "+" + n : "";
            if (text.Text == s) return;
            text.Text = s;
            _count.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (n == 0) { _mixFace.Clip = null; return; }
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = Math.Max(CountH, Math.Ceiling(text.DesiredSize.Width) + 8);
            var at = new Rect(Ring - w, Ring - CountH, w, CountH);
            _count.Width = w;
            _count.Margin = new Thickness(at.X, at.Y, 0, 0);
            at.Inflate(LowGap, LowGap);
            _mixFace.Clip = Geometry.Combine(new RectangleGeometry(new Rect(0, 0, Ring, Ring)), new RectangleGeometry(at, at.Height / 2, at.Height / 2), GeometryCombineMode.Exclude, null);
        }
        /// <summary>Looks at the charge now and then while the menu is closed, so the dot can appear.</summary>
        readonly DispatcherTimer _lowTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        bool AnyLow => (_testBatteries ?? _lastBatteries)?.Any(d => d.Critical) == true;
        readonly Canvas _stripHost = new Canvas();
        // while the card is open it is live: a scan takes ~15 ms, so it can run every few seconds (AirPods also push changes)
        readonly DispatcherTimer _batteryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        List<BatteryDevice> _testBatteries;   // snapshots and the self-test: fixed devices instead of this PC's
        int _batteryGen;
        List<BatteryDevice> _lastBatteries;   // last scan, shown at once the next time the card opens

        /// <summary>Scans once in the background at start-up (and starts listening for AirPods), so the first
        /// open of the card already has the devices.</summary>
        void PrimeBatteries()
        {
            if (_test) return;
            System.Threading.Tasks.Task.Run(BatteryService.Scan).ContinueWith(t =>
            {
                if (!t.IsFaulted) Dispatcher.BeginInvoke(new Action(() => { if (_lastBatteries == null) _lastBatteries = t.Result; LearnGadgets(t.Result); WarnLow(t.Result); Wake(); }));
            });
        }

        /// <summary>A Windows notification (from the tray icon): title, text.</summary>
        public event Action<string, string> Notify;
        static readonly int[] LowLevels = { 1, 5, 10, 20 };
        readonly Dictionary<string, int> _warned = new Dictionary<string, int>();   // device → the last level warned about

        /// <summary>
        /// Tells once when a device goes down to each of the <see cref="LowLevels"/>, unless it is charging. Charging or
        /// above 25 % starts over.
        /// </summary>
        internal void WarnLow(List<BatteryDevice> list)
        {
            if (!_settings.BatteryAlerts) return;
            foreach (var d in list)
            {
                if (Doubtful(d)) continue;
                if (d.Charging || d.Percent > 25) { _warned.Remove(d.Name); continue; }
                int level = LowLevels.FirstOrDefault(l => d.Percent <= l);
                if (level == 0) continue;
                if (_warned.TryGetValue(d.Name, out int was) && was <= level) continue;
                _warned[d.Name] = level;
                Notify?.Invoke(d.Title + " — " + d.Percent + " %", LowText);
            }
        }

        readonly Dictionary<string, (DateTime? At, DateTime Seen, bool Sure)> _zero = new Dictionary<string, (DateTime?, DateTime, bool)>();
        internal Func<DateTime> _zeroClock = () => DateTime.UtcNow;

        /// <summary>0 % is more often a misreading than an empty battery, for example while a headset wakes up. It counts when the next reading says so too.
        /// The same reading comes here many times: where its time is not known, a later minute is another one.</summary>
        bool Doubtful(BatteryDevice d)
        {
            if (d.Percent != 0) { _zero.Remove(d.Name); return false; }
            var now = _zeroClock();
            if (!_zero.TryGetValue(d.Name, out var first)) { _zero[d.Name] = (d.At, now, false); return true; }
            if (first.Sure) return false;
            if (d.At != null ? d.At == first.At : now - first.Seen < TimeSpan.FromSeconds(50)) return true;
            _zero[d.Name] = (d.At, now, true);
            return false;
        }

        public static string LowText => Loc.S("Низкий заряд", "Low battery");

        /// <summary>What a warning looks like, from the settings.</summary>
        void TestNotification() => Notify?.Invoke(Loc.S("Наушники", "Headphones") + " — 15 %", LowText);

        /// <summary>Reads the levels off the UI thread (enumerating devices takes a moment) and updates the open card.</summary>
        void RefreshBatteries()
        {
            if (_test) { if (_testBatteries != null) ShowDevices(_testBatteries); return; }
            int gen = ++_batteryGen;
            System.Threading.Tasks.Task.Run(BatteryService.Scan).ContinueWith(t =>
            {
                if (gen != _batteryGen || t.IsFaulted) return;
                _lastBatteries = t.Result;
                LearnGadgets(t.Result);
                WarnLow(t.Result);
                if (DevicesOpen) ShowDevices(t.Result);
                Wake();   // the low-charge dot
            }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        // ---- hidden apps ----

        /// <summary>The app's name without a file extension ("SnippingTool.exe" → "SnippingTool").</summary>
        static string DisplayName(HiddenApp h)
        {
            var n = (h.Name ?? h.Key ?? "").Trim();
            return System.Text.RegularExpressions.Regex.Replace(n, @"\.(exe|com|bat|cmd|scr)$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        const double HiddenIcon = 21.5, HiddenTextX = CellPadX + HiddenIcon + Gap;

        /// <summary>A hidden app. The rows come with their page and have no entrance of their own; a click brings the app back,
        /// and its row slides out to the right, where the column is, just as a page does.</summary>
        sealed class HiddenRow
        {
            public readonly HiddenApp App;
            public readonly Grid Root = new AGrid { ClipToBounds = true, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            public readonly Tween Appear = new Tween(1), Size = new Tween(1);
            public bool Leaving;
            readonly Tween _hover = new Tween(0);
            readonly Border _line, _highlight;
            public double LineOpacity => _line.Opacity;
            public Border Highlight => _highlight;   // for the self-test
            readonly Grid _content;
            readonly TranslateTransform _shift = new TranslateTransform();

            public HiddenRow(HiddenApp app, ImageSource icon, string name, Action<HiddenRow> click)
            {
                App = app;
                // the line starts where the text does
                _line = new Border { Height = 1, Background = Theme.Sep, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(HiddenTextX, 0, CellPadX, 0) };
                _highlight = new Border { Background = Theme.CellHover, Margin = new Thickness(0, 1, 0, 0), Opacity = 0 };
                _content = new Grid { Height = CellRowH, Margin = new Thickness(0, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransform = _shift };
                FrameworkElement pic = icon != null ? Ui.Picture(icon, HiddenIcon) : new VectorIcon(IconKind.AppDashed, HiddenIcon, Theme.Text3);
                pic.HorizontalAlignment = HorizontalAlignment.Left;
                pic.VerticalAlignment = VerticalAlignment.Center;
                pic.Margin = new Thickness(CellPadX, 0, 0, 0);
                var t = RowTitle(name);
                t.VerticalAlignment = VerticalAlignment.Center;
                t.Margin = new Thickness(HiddenTextX, 0, CellPadX, 0);
                t.FlowDirection = pic.FlowDirection = FlowDirection.LeftToRight;   // app names are mostly Latin
                if (Loc.Rtl) t.TextAlignment = TextAlignment.Right;
                _content.Children.Add(pic);
                _content.Children.Add(t);
                Root.Children.Add(_highlight);
                Root.Children.Add(_line);
                Root.Children.Add(_content);
                AutomationProperties.SetName(Root, Loc.S("Вернуть ", "Show ") + name);
                Ui.Click(Root, () => { if (!Leaving) click(this); }, Ui.Lights(Root, l =>
                {
                    _highlight.Background = l == Lighting.Pressed ? Theme.Pressed(Theme.CellHover) : Theme.CellHover;
                    double to = l == Lighting.Rest ? 0 : 1;
                    if (_hover.Target != to) _hover.Go(to, to == 1 ? 140 : 220, always: true);
                }, () => !Leaving));
                Access.Of(Root).Enabled = () => !Leaving;
            }

            public void Leave()
            {
                Leaving = true;
                _hover.Go(0, 220, always: true);
                Appear.Go(0, Spring.Reduced ? NavFadeMs : NavMs, curve: Curve.Page, always: true);
                Size.Go(0, NavMs, curve: Curve.Page);
            }

            /// <summary>How much the row is lit up under the pointer, 0..1.</summary>
            public double Lit => _hover.Value * Appear.Value;

            /// <param name="above">height of the row above, 0..1 (0 for the first row)</param>
            /// <param name="aboveLit">how much that row is lit up: the line between a lit row and its neighbour is hidden</param>
            public bool Step(double dt, double above, double aboveLit)
            {
                bool moving = Appear.Step(dt) | Size.Step(dt) | _hover.Step(dt);
                double a = Appear.Value, s = Size.Value;
                Root.Height = (CellRowH + 1) * s;
                _line.Opacity = Math.Min(s, above) * (1 - Math.Max(Lit, aboveLit));
                _highlight.Opacity = Lit;
                _content.Opacity = a;
                _shift.X = Spring.Reduced ? 0 : Root.ActualWidth * (1 - a);
                return moving;
            }
        }

        readonly List<HiddenRow> _hiddenRows = new List<HiddenRow>();
        readonly StackPanel _hiddenList = new StackPanel { Margin = new Thickness(0, -1, 0, 0) };   // the line above the first row stays outside
        ScrollViewer _hiddenView;
        Border _hiddenCell;
        TextBlock _hiddenCaption, _hiddenNone, _hiddenNote;
        FrameworkElement _shownCell;
        const double HiddenRowH = CellRowH + 1;   // with the line above it
        /// <summary>How high the list is, and how far it is scrolled.</summary>
        readonly Tween _hiddenH = new Tween(CellRowH), _hiddenY = new Tween(0);
        int _hiddenTop;    // rows scrolled away
        int _hiddenWheel;
        long _hiddenWheelAt;

        /// <summary>One setting with two switches: "Плеер" among the buttons and "Отображать плеер" on the page of the player.</summary>
        void SetPlayerShown(bool on)
        {
            _settings.ShowPlayer = on;
            foreach (var r in _resync) r();
            SyncItems();
        }

        /// <summary>"Отображение кнопок": which buttons the column shows, and under a caption the apps hidden from it.</summary>
        FrameworkElement BuildButtonsPage()
        {
            var shown = new StackPanel();
            AddToggle(shown, "Общая громкость", "Main volume", () => _settings.ShowMaster, on =>
            {
                _settings.ShowMaster = on;
                SyncItems();
            });
            AddToggle(shown, "Системные звуки", "System sounds", () => _settings.ShowSystem, on =>
            {
                _settings.ShowSystem = on;
                SyncItems();
            });
            AddToggle(shown, "Микрофон", "Microphone", () => _settings.ShowMic, on =>
            {
                _settings.ShowMic = on;
                SyncItems();
            });
            AddToggle(shown, "Плеер", "Player", () => _settings.ShowPlayer, SetPlayerShown);
            int upTo = shown.Children.Count;
            AddToggle(shown, "VPN", "VPN", () => _settings.ShowVpn, on =>
            {
                _settings.ShowVpn = on;
                SyncItems();
            });
            // without INCY and Happ there is nothing to switch
            var vpnRow = shown.Children.Cast<UIElement>().Skip(upTo).ToList();
            void Offer() { foreach (var el in vpnRow) el.Visibility = _vpn.Clients.Count > 0 ? Visibility.Visible : Visibility.Collapsed; }
            Offer();
            _vpn.Changed += Offer;
            AddToggle(shown, "Скрывать неактивные", "Hide inactive", () => _settings.HideInactive, on =>   // on: hide silent apps
            {
                _settings.HideInactive = on;
                SyncItems();
            });
            _shownCell = Cell(shown);
            _hiddenCaption = Loc.Bind(BlockTitle("", _shownCell), "Скрытые приложения", "Hidden apps");
            _hiddenNote = SectionFooter("Нажмите на приложение, чтобы вернуть его в панель", "Click an app to bring it back to the panel");
            var page = new Border
            {
                Background = Theme.Page,
                Child = Ui.Scroll(new StackPanel { Background = Brushes.Transparent, Children = { _shownCell, _hiddenCaption, BuildHidden(), _hiddenNote } }),
            };
            // before the page itself, which scrolls on a low screen once the list has nothing left to show
            page.PreviewMouseWheel += (_, e) => { if (_hiddenCell.IsMouseOver || e.OriginalSource is DependencyObject d && _hiddenCell.IsAncestorOf(d)) e.Handled = WheelHidden(e.Delta); };
            return page;
        }

        readonly StackPanel _monitorHost = new StackPanel();
        string _monitorsShown;

        /// <summary>"Расположение": the edge of the screen and, with more than one, the monitor.</summary>
        FrameworkElement BuildPlacePage()
        {
            var touch = new StackPanel();
            AddToggle(touch, "Открывать касанием края", "Open by touching the edge", () => _settings.EdgeOpens, on => _settings.EdgeOpens = on);
            return new Border
            {
                Background = Theme.Page,
                Child = Ui.Scroll(new StackPanel
                {
                    Background = Brushes.Transparent,
                    Children =
                    {
                        ChoiceCell(new (Func<string>, Func<bool>, Action)[]
                        {
                            (() => Loc.S("Правый край", "Right edge"), () => !_settings.LeftEdge, () => SetPlace(false, _settings.Monitor)),
                            (() => Loc.S("Левый край", "Left edge"), () => _settings.LeftEdge, () => SetPlace(true, _settings.Monitor)),
                        }),
                        _monitorHost,
                        new Border { Height = Dim.FrameGap },
                        Cell(touch), SectionFooter("Наведите курсор на любое место выбранного края", "Point at any spot on the chosen edge"),
                    },
                }),
            };
        }

        void FillMonitors()
        {
            var all = Monitors();
            string now = string.Join("|", all.Select(m => m.Name + m.Main));
            if (now == _monitorsShown) return;
            _monitorsShown = now;
            _monitorHost.Children.Clear();
            if (all.Count < 2) return;
            _monitorHost.Children.Add(new Border { Height = Dim.FrameGap });
            _monitorHost.Children.Add(ChoiceCell(all.Select((m, i) =>
            {
                string number = new string(m.Name.Where(char.IsDigit).ToArray());
                return ((Func<string>)(() => Loc.S("Монитор ", "Monitor ") + (number.Length > 0 ? number : (i + 1).ToString()) + (m.Main ? Loc.S(", основной", ", main") : "")),
                        (Func<bool>)(() => MonitorOf(Monitors()).Name == m.Name),
                        (Action)(() => SetPlace(_settings.LeftEdge, m.Main ? "" : m.Name)));
            }).ToArray()));
        }

        void SetPlace(bool left, string monitor)
        {
            _settings.LeftEdge = left;
            _settings.Monitor = monitor;
            Persist();
            Placement();
            _leaveAt = null;   // the panel went away from the pointer, not the other way round
            foreach (var r in _resync) r();
        }

        /// <summary>"Chrome" and "MSEdge" are the names of their program files; another browser is found by its windows.</summary>
        bool IsPlayerApp(string source) => _settings.PlayerApp != "" && source != null &&
            (string.Equals(source, System.IO.Path.GetFileNameWithoutExtension(_settings.PlayerApp), StringComparison.OrdinalIgnoreCase) || _audio.AppBySource(source)?.PinKey == _settings.PlayerApp);

        readonly StackPanel _browserHost = new StackPanel();
        List<(string Exe, string Name)> _browsers;
        List<(string Exe, string Name)> _testBrowsers;
        List<(string Exe, string Name)> Browsers() => _testBrowsers?.ToList() ?? (_test ? new() { ("chrome.exe", "Google Chrome"), ("msedge.exe", "Microsoft Edge") } : SourceOpener.Browsers());
        string PlayerAppName() => _settings.PlayerApp == "" ? Loc.S("Авто", "Auto")
            : (_browsers ??= Browsers()).FirstOrDefault(b => b.Exe == _settings.PlayerApp).Name ?? System.IO.Path.GetFileNameWithoutExtension(_settings.PlayerApp);

        /// <summary>"Авто" and the browsers there are now; one that was chosen and is gone stays in the list.</summary>
        void FillBrowsers()
        {
            var now = Browsers();
            if (_settings.PlayerApp != "" && now.All(b => b.Exe != _settings.PlayerApp)) now.Add((_settings.PlayerApp, PlayerAppName()));
            if (_browserHost.Children.Count > 0 && now.SequenceEqual(_browsers)) return;
            _browsers = now;
            _browserHost.Children.Clear();
            _browserHost.Children.Add(ChoiceCell(now.Prepend(("", null)).Select(b => ((Func<string>)(() => b.Item2 ?? Loc.S("Авто", "Auto")),
                (Func<bool>)(() => _settings.PlayerApp == b.Item1), (Action)(() => SetPlayerApp(b.Item1)))).ToArray()));
        }

        void SetPlayerApp(string exe)
        {
            _settings.PlayerApp = exe;
            Persist();
            foreach (var r in _resync) r();
            _ = _player.Refresh();
        }

        FrameworkElement BuildPlayerPage()
        {
            FillBrowsers();
            StackPanel shown = new StackPanel(), look = new StackPanel();
            AddToggle(shown, "Отображать плеер", "Show player", () => _settings.ShowPlayer, SetPlayerShown);
            AddToggle(look, "Адаптивные цвета", "Adaptive colors", () => _settings.CoverColors, on => { _settings.CoverColors = on; WearCover(); });
            return new Border { Background = Theme.Page, Child = Ui.Scroll(new StackPanel { Background = Brushes.Transparent, Children =
            {
                Cell(shown),
                new Border { Height = Dim.FrameGap },
                _browserHost,
                SectionFooter("Авто: сначала Spotify, иначе то, что играет", "Auto: Spotify first, otherwise whatever is playing"),
                SectionFooter("Музыка на сайте? Выберите для неё отдельный браузер и открывайте в нём только её, например Spotify в Edge. Плеер останется за ним, даже если в другом браузере играет видео. Громкость тоже будет отдельной",
                              "Music on a website? Choose a separate browser and open only the music there, for example Spotify in Edge. The player stays with it even while a video plays in another browser. Its volume is separate too"),
                new Border { Height = Dim.CardInside },
                Cell(look), SectionFooter("Градиент повторяет цвета обложки песни", "The gradient takes its colors from the song’s cover"),
            } }) };
        }

        /// <summary>"Уведомления": what is told about, and a sample to see how one looks.</summary>
        FrameworkElement BuildAlertsPage()
        {
            var alerts = new StackPanel();
            AddToggle(alerts, "Низкий заряд устройств", "Low device battery", () => _settings.BatteryAlerts, on => _settings.BatteryAlerts = on);
            AddToggle(alerts, "Подключение устройств", "Device connections", () => _settings.DeviceAlerts, on => _settings.DeviceAlerts = on);
            var line = Separator();
            alerts.Children.Add(line);
            var sample = new ABorder { Height = CellRowH, Background = Brushes.Transparent, Cursor = Cursors.Hand, CornerRadius = new CornerRadius(0, 0, CellRadius, CellRadius) };
            var text = Loc.Bind(RowTitle(""), "Тестовое уведомление", "Test notification");
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(CellPadX, 0, CellPadX, 0);
            sample.Child = text;
            Ui.Click(sample, TestNotification, LightRow(sample, sample, line));
            Loc.Name(sample, "Тестовое уведомление", "Test notification");
            Access.Of(sample).Radius = CellRadius;
            alerts.Children.Add(sample);
            return new Border { Background = Theme.Page, Child = Ui.Scroll(new StackPanel { Background = Brushes.Transparent, Children = { Cell(alerts) } }) };
        }

        FrameworkElement BuildHidden()
        {
            _hiddenView = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, Content = _hiddenList };
            _hiddenNone = Loc.Bind(RowTitle(""), "Скрытых приложений нет", "No hidden apps");
            _hiddenNone.Foreground = Theme.Text3;
            _hiddenNone.VerticalAlignment = VerticalAlignment.Center;
            _hiddenNone.Margin = new Thickness(CellPadX, 0, CellPadX, 0);
            var clip = new Grid { ClipToBounds = true, Background = Brushes.Transparent, Children = { _hiddenNone, _hiddenView } };
            clip.SizeChanged += (_, e) =>
            {
                double r = Math.Min(CellRadius, e.NewSize.Height / 2);
                clip.Clip = new RectangleGeometry(new Rect(e.NewSize), r, r);
            };
            // the keyboard: the row comes whole into the list, then the list into the page
            _hiddenList.RequestBringIntoView += (_, e) =>
            {
                int at = _hiddenRows.FindIndex(r => r.Root == e.TargetObject);
                if (at < 0) return;
                e.Handled = true;
                int whole = HiddenWhole;
                if (at < _hiddenTop) ScrollHidden(at);
                else if (at >= _hiddenTop + whole) ScrollHidden(at - whole + 1);
                _hiddenCell.BringIntoView();
            };
            return _hiddenCell = Cell(clip);
        }

        int HiddenCount => _hiddenRows.Count(r => !r.Leaving);

        /// <summary>What the page leaves for the list: the panel never grows for it.</summary>
        double HiddenRoom()
        {
            var width = new Size(SettingsTotalW - PanelPadL - G, double.PositiveInfinity);
            double taken = 0;
            foreach (var el in new FrameworkElement[] { _shownCell, _hiddenCaption, _hiddenNote }) { el.Measure(width); taken += el.DesiredSize.Height; }
            return (_bigShown == Big.Settings ? PanelH : SettingsH) - Dim.PanelBody - Dim.PanelFooter - taken;
        }

        /// <summary>How many rows are seen whole when not all of them fit; there is half of one more, which tells that the list goes
        /// on. On a low screen at least two, and the page scrolls.</summary>
        int HiddenWhole => Math.Max(2, (int)((HiddenRoom() - CellRowH / 2) / HiddenRowH));

        double HiddenNeeds(int rows) => Math.Max(1, rows) * HiddenRowH - 1;

        double HiddenFit(int rows)
        {
            double needs = HiddenNeeds(rows), cut = HiddenWhole * HiddenRowH + CellRowH / 2;
            return needs <= Math.Max(HiddenRoom(), cut) ? needs : cut;
        }

        /// <summary>By whole rows, so that half of one is always seen at the bottom; at the very end the last one is whole and the half is at the top.</summary>
        void ScrollHidden(int top)
        {
            int rows = HiddenCount;
            double most = HiddenNeeds(rows) - HiddenFit(rows);
            _hiddenTop = Math.Clamp(top, 0, most < 0.5 ? 0 : (int)Math.Ceiling(most / HiddenRowH));
            double to = Math.Min(_hiddenTop * HiddenRowH, most);
            if (to != _hiddenY.Target) _hiddenY.Go(to, NavMs, curve: Curve.Page);
            Wake();
        }

        /// <returns>false when the list has nothing more to show that way</returns>
        bool WheelHidden(int delta)
        {
            long now = Environment.TickCount64;
            if (now - _hiddenWheelAt > 400 || Math.Sign(delta) != Math.Sign(_hiddenWheel)) _hiddenWheel = 0;   // a new movement
            _hiddenWheelAt = now;
            int before = _hiddenTop;
            _hiddenWheel += delta;
            int rows = _hiddenWheel / 120;   // touchpads send small parts of a notch
            _hiddenWheel -= rows * 120;
            if (rows == 0) return HiddenNeeds(HiddenCount) > HiddenFit(HiddenCount);
            ScrollHidden(_hiddenTop - rows);
            return _hiddenTop != before;
        }

        /// <summary>The app is back in the panel.</summary>
        void Unhide(string key)
        {
            _settings.Hidden.RemoveAll(h => h.Key == key);
            Persist();
            foreach (var r in _resync) r();
        }

        /// <summary>The rows as the settings have them now, from the first one.</summary>
        void ResetHidden()
        {
            _hiddenRows.Clear();
            _hiddenList.Children.Clear();
            foreach (var h in _settings.Hidden)
            {
                // the icon it runs with, else the one on the disk; a program that was deleted has none
                var running = _audio.AllApps.FirstOrDefault(a => a.PinKey == h.Key);
                var icon = running?.VisibleIcon ?? (h.Path != null && System.IO.File.Exists(h.Path) ? IconColors.Trim(AudioService.LoadIcon(h.Path) as BitmapSource) : null);
                var row = new HiddenRow(h, icon, DisplayName(h), r =>
                {
                    Unhide(r.App.Key);
                    r.Leave();
                    ScrollHidden(_hiddenTop);
                });
                _hiddenRows.Add(row);
                _hiddenList.Children.Add(row.Root);
            }
            _hiddenTop = 0;
            _hiddenY.Snap(0);
            _hiddenH.Snap(HiddenFit(HiddenCount));
            StepHidden(0);
        }

        bool StepHidden(double dt)
        {
            if (_subPage != _buttonsPage && dt > 0) return false;
            bool moving = false;
            double above = 0, aboveLit = 0;
            foreach (var r in _hiddenRows) { moving |= r.Step(dt, above, aboveLit); above = r.Size.Value; aboveLit = r.Lit; }
            foreach (var r in _hiddenRows.Where(r => r.Leaving && r.Size.Value < 0.001 && r.Appear.Value < 0.001).ToList())
            {
                _hiddenRows.Remove(r);
                _hiddenList.Children.Remove(r.Root);
            }
            // the room changes with the language, the VPN row and an update; only a row that leaves takes its time
            double fit = HiddenFit(HiddenCount);
            if (Math.Abs(fit - _hiddenH.Target) > 0.01)
            {
                if (_hiddenRows.Any(r => r.Leaving)) _hiddenH.Go(fit, NavMs, curve: Curve.Page); else _hiddenH.Snap(fit);
                ScrollHidden(_hiddenTop);
            }
            moving |= _hiddenH.Step(dt) | _hiddenY.Step(dt);
            _hiddenCell.Height = _hiddenH.Value;
            _hiddenView.ScrollToVerticalOffset(_hiddenY.Value);
            double shown = _hiddenRows.Count > 0 ? _hiddenRows.Max(r => r.Appear.Value) : 0;
            _hiddenNone.Opacity = 1 - shown;
            _hiddenNone.Visibility = shown < 0.995 ? Visibility.Visible : Visibility.Hidden;
            _hiddenNote.Opacity = shown;
            _hiddenNote.Visibility = shown > 0.005 ? Visibility.Visible : Visibility.Hidden;   // it keeps its place
            return moving;
        }

        /// <summary>Settings written by 0.1.0 have no program paths; they are added once the app runs.</summary>
        void FillHiddenPaths()
        {
            bool added = false;
            foreach (var h in _settings.Hidden.Where(h => h.Path == null))
                if (_audio.AllApps.FirstOrDefault(a => a.PinKey == h.Key)?.Path is string path) { h.Path = path; added = true; }
            if (added) Persist();
        }

        TrackedText _title, _titleOff;   // the title of the page on top, and the one that leaves or waits; they swap
        int _navGen;   // bumps on every push / pop, so a finished older animation does not hide the newer page

        // iOS navigation push: the new page slides in from the right edge, the old one slides a third of the way
        // left and dims; ~0.4 s on the iOS drawer curve. Reduced motion: a short crossfade, nothing moves.
        static readonly KeySpline NavEase = new KeySpline(0.32, 0.72, 0, 1);
        const int NavMs = 400, NavFadeMs = 150;

        static TrackedText PageTitle() => new TrackedText("", Ui.PageTitleFont, FontWeights.Bold, Ui.FsPageTitle, Ui.LhPageTitle, Ui.TrackPageTitle, Theme.Text)
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = new TranslateTransform(),
        };

        void SetLanguage(string code)
        {
            _settings.Language = code;
            Loc.Set(code);
            foreach (var r in _resync) r();
            Persist();
        }

        void SetTheme(int theme)
        {
            _settings.Theme = theme;
            theme = Theme.Resolve(theme);
            if (Theme.Current != theme) Theme.Apply(theme);
            foreach (var r in _resync) r();
            Persist();
        }

        /// <summary>Windows may have been switched between light and dark, or to high contrast.</summary>
        void FollowWindows()
        {
            int theme = Theme.Resolve(_settings.Theme);
            if (Theme.Current != theme || Theme.HighContrast) Theme.Apply(theme);   // one scheme may follow another
        }

        static void Slide(UIElement e, double from, double to, double opFrom, double opTo, Action done = null)
        {
            var t = (TranslateTransform)e.RenderTransform;
            int ms = Spring.Reduced ? NavFadeMs : NavMs;
            if (Spring.Reduced) from = to = 0;
            var x = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
            x.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            x.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), NavEase));
            var o = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
            o.KeyFrames.Add(new DiscreteDoubleKeyFrame(opFrom, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            o.KeyFrames.Add(new SplineDoubleKeyFrame(opTo, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), NavEase));
            if (done != null) o.Completed += (_, __) => done();
            t.BeginAnimation(TranslateTransform.XProperty, x, HandoffBehavior.SnapshotAndReplace);
            e.BeginAnimation(OpacityProperty, o, HandoffBehavior.SnapshotAndReplace);
        }

        static void Settle(UIElement e, double x, double opacity)
        {
            ((TranslateTransform)e.RenderTransform).BeginAnimation(TranslateTransform.XProperty, null);
            ((TranslateTransform)e.RenderTransform).X = x;
            e.BeginAnimation(OpacityProperty, null);
            e.Opacity = opacity;
        }

        void PushPage(FrameworkElement page, string ru, string en, bool animate = true)
        {
            if (_opened.Any(o => o.Page == page)) return;
            var below = _subPage ?? _rootPage;
            _opened.Add((page, ru, en, _focus));
            int gen = ++_navGen;
            double w = _pages.ActualWidth > 0 ? _pages.ActualWidth : SettingsTotalW;
            (_title, _titleOff) = (_titleOff, _title);
            _title.Text = TitleOf();
            LeaveOnly(page, below);
            ShowNavBack(true, animate);
            if (page == _updatePage) ShowFeet(true, animate);
            Wake();   // re-run Layout so the "‹" becomes clickable
            if (!animate)
            {
                Settle(page, 0, 1); Settle(below, 0, 0); below.Visibility = Visibility.Hidden;
                Settle(_title, 0, 1); Settle(_titleOff, 0, 0);
                return;
            }
            Slide(page, w, 0, Spring.Reduced ? 0 : 1, 1);
            Slide(below, 0, -w / 3, 1, 0.0, () => { if (gen == _navGen) below.Visibility = Visibility.Hidden; });
            Slide(_title, w / 2, 0, 0, 1);
            Slide(_titleOff, 0, -w / 3, 1, 0);
        }

        /// <summary>One page back.</summary>
        void PopPage(bool animate = true)
        {
            var page = _subPage;
            if (page == null) return;
            _cameFrom = _opened[^1].From;
            _opened.RemoveAt(_opened.Count - 1);
            var below = _subPage ?? _rootPage;
            StopRecording();   // leaving the shortcuts page while it waits for keys
            int gen = ++_navGen;
            double w = _pages.ActualWidth > 0 ? _pages.ActualWidth : SettingsTotalW;
            (_title, _titleOff) = (_titleOff, _title);
            _title.Text = TitleOf();
            LeaveOnly(below, page);
            ShowNavBack(_subPage != null, animate);
            if (page == _updatePage) ShowFeet(false, animate);
            Wake();
            foreach (var r in _resync) r();
            if (!animate)
            {
                Settle(page, 0, 1); page.Visibility = Visibility.Collapsed; Settle(below, 0, 1);
                Settle(_titleOff, 0, 0); Settle(_title, 0, 1);
                return;
            }
            Slide(page, 0, w, 1, Spring.Reduced ? 0 : 1, () => { if (gen == _navGen) page.Visibility = Visibility.Collapsed; });
            Slide(below, -w / 3, 0, 0, 1);
            Slide(_titleOff, 0, w / 2, 1, 0);
            Slide(_title, -w / 3, 0, 0, 1);
        }

        /// <summary>Only the two pages that change places are drawn: one before may still be sliding. A deeper page lies
        /// above the others, and only the one that stays takes clicks.</summary>
        void LeaveOnly(FrameworkElement stays, FrameworkElement leaves)
        {
            foreach (var p in _subPages.Prepend(_rootPage))
            {
                bool drawn = p == stays || p == leaves;
                p.Visibility = drawn ? Visibility.Visible : p == _rootPage ? Visibility.Hidden : Visibility.Collapsed;
                p.IsHitTestVisible = p == stays;
                int at = _opened.FindIndex(o => o.Page == p) + 1;
                Panel.SetZIndex(p, p == leaves && at == 0 && p != _rootPage ? _subPages.Length + 1 : at);
            }
        }

        Grid _navBack, _navBackInner;
        readonly ScaleTransform _navBackScale = new ScaleTransform(0.6, 0.6);
        VectorIcon _navIcon;
        readonly TranslateTransform _navBackX = new TranslateTransform(Ring / 2, 0);
        static readonly KeySpline BtnEase = new KeySpline(0.23, 1, 0.32, 1);   // strong ease-out

        /// <summary>Shows or hides the "‹" button: in 220 ms growing out of the close button, out in 160 ms.
        /// Reduced motion: a fade only.</summary>
        void ShowNavBack(bool show, bool animate = true)
        {
            if (_navBackInner == null) return;
            double op = show ? 1 : 0, s = show || Spring.Reduced ? 1 : 0.6, x = show || Spring.Reduced ? 0 : Ring / 2;
            int ms = animate ? (show ? 220 : 160) : 0;
            void A(IAnimatable t, DependencyProperty p, double to)
            {
                var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
                a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), BtnEase));
                t.BeginAnimation(p, a, HandoffBehavior.SnapshotAndReplace);
            }
            A(_navBackInner, OpacityProperty, op);
            if (Spring.Reduced) { _navBackScale.ScaleX = _navBackScale.ScaleY = 1; _navBackX.X = 0; return; }
            A(_navBackScale, ScaleTransform.ScaleXProperty, s);
            A(_navBackScale, ScaleTransform.ScaleYProperty, s);
            A(_navBackX, TranslateTransform.XProperty, x);
        }

        /// <summary>Back to the settings list at once (the panel opens on it every time).</summary>
        void ResetPages()
        {
            if (_pages == null) return;
            while (_subPage != null) PopPage(false);
            _rootScroll.ScrollToTop();
        }

        /// <summary>A row that opens a sub-page: title, current value (Secondary Label) and a "›" chevron. One of several in a cell: lit up, it hides the separators that touch it.</summary>
        void AddNav(StackPanel host, string ru, string en, Func<string> value, Action open)
        {
            if (host.Children.Count > 0) host.Children.Add(Separator());
            ABorder row = null;
            row = NavRow(ru, en, value, open, Brushes.Transparent, light: Lit);
            host.Children.Add(row);
            void Lines(double opacity)
            {
                int at = host.Children.IndexOf(row);
                if (at > 0) host.Children[at - 1].Opacity = opacity;
                if (at < host.Children.Count - 1) host.Children[at + 1].Opacity = opacity;
            }
            void Lit(bool on)
            {
                if (!on) { Lines(1); return; }
                int at = host.Children.IndexOf(row);
                double top = at == 0 ? CellRadius : 0, end = at == host.Children.Count - 1 ? CellRadius : 0;
                row.CornerRadius = new CornerRadius(top, top, end, end);
                Lines(0);
            }
        }

        ABorder NavRow(string ru, string en, Func<string> value, Action open, Brush rest, Action<bool> light = null)
        {
            var row = new ABorder { Height = CellRowH, Background = rest, Cursor = Cursors.Hand };
            var g = new Grid { Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = Loc.Bind(RowTitle(""), ru, en);
            t.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(t);
            var val = Ui.Styled(value(), Ui.Style.Body, Theme.Value);
            val.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(val, 1);
            g.Children.Add(val);
            _resync.Add(() => val.Text = value());
            Loc.Changed += () => val.Text = value();
            // as strong as the title already, so it does not light up under the pointer
            var chev = new VectorIcon(IconKind.RowChevron, ChevBox, Theme.Text)
            {
                Margin = new Thickness(Dim.Tight, 1, -ChevAside, 0), VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-90),
            };
            chev.ClearValue(FlowDirectionProperty);   // points where the page comes from, so it is mirrored too
            Grid.SetColumn(chev, 2);
            g.Children.Add(chev);
            row.Child = g;
            Loc.Name(row, ru, en);
            Ui.Click(row, open, Ui.Lights(row, l =>
            {
                row.Background = l == Lighting.Rest ? rest : l == Lighting.Hover ? Theme.CellHover : Theme.Pressed(Theme.CellHover);
                light?.Invoke(l != Lighting.Rest);
            }));
            var acc = Access.Of(row);
            acc.Radius = CellRadius;
            acc.Name = () => Loc.S(ru, en) + (value() is { Length: > 0 } v ? ", " + v : "");
            return row;
        }

        /// <summary>A sub-page: one cell of options, a check mark on the chosen one. Picking applies and saves at once.</summary>
        FrameworkElement ChoicePage((string ru, string en, Func<bool> on, Action pick)[] items) =>
            // an opaque page, so it covers the list while it slides over it
            new Border
            {
                Background = Theme.Page, VerticalAlignment = VerticalAlignment.Stretch,
                Child = Ui.Scroll(new StackPanel { Background = Brushes.Transparent, Children = { ChoiceCell(items.Select(i => ((Func<string>)(() => Loc.S(i.ru, i.en)), i.on, i.pick)).ToArray()) } }),
            };

        Border ChoiceCell((Func<string> name, Func<bool> on, Action pick)[] items)
        {
            var list = new StackPanel();
            var checks = new List<(VectorIcon icon, Func<bool> on)>();
            var lines = new Border[items.Length + 1];   // [i] is above row i; none above the first and below the last
            for (int i = 1; i < items.Length; i++) lines[i] = Separator();
            void Sync() { foreach (var (icon, on) in checks) icon.Visibility = on() ? Visibility.Visible : Visibility.Hidden; }
            for (int i = 0; i < items.Length; i++)
            {
                var it = items[i];
                if (i > 0) list.Children.Add(lines[i]);
                bool first = i == 0, last = i == items.Length - 1;
                var row = new ABorder
                {
                    Height = CellRowH, Background = Brushes.Transparent, Cursor = Cursors.Hand,
                    CornerRadius = new CornerRadius(first ? CellRadius : 0, first ? CellRadius : 0, last ? CellRadius : 0, last ? CellRadius : 0),
                };
                var g = new Grid { Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var t = RowTitle("");
                void Name() { t.Text = it.name(); AutomationProperties.SetName(row, t.Text); }
                Name();
                Loc.Changed += Name;
                t.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(t);
                var check = new VectorIcon(IconKind.Check, 14, Theme.Ink) { VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(check, 1);
                g.Children.Add(check);
                checks.Add((check, it.on));
                row.Child = g;
                Ui.Click(row, () => { it.pick(); Sync(); }, LightRow(row, row, lines[i], lines[i + 1]));
                Access.Of(row).Radius = CellRadius;
                Access.Of(row).Name = () => it.name() + (it.on() ? Loc.S(", выбрано", ", selected") : "");
                list.Children.Add(row);
            }
            Sync();
            _resync.Add(Sync);
            return Cell(list);
        }

        /// <summary>A rounded grouped-list cell (iOS settings style).</summary>
        static Border Cell(UIElement child) => new Border { Background = Theme.Cell, CornerRadius = new CornerRadius(CellRadius), Child = child };

        /// <summary>Hairline between rows, inset to the text like in iOS.</summary>
        static Border Separator() => new Border { Height = 1, Background = Theme.Sep, Margin = new Thickness(CellPadX, 0, CellPadX, 0), IsHitTestVisible = false };

        /// <summary>Lights a row of a list up under the pointer and while it is pressed; the separators that touch it are hidden meanwhile.
        /// Returns the press for <see cref="Ui.Click"/>.</summary>
        static Action<bool> LightRow(FrameworkElement row, Border paint, params Border[] lines) => LightRow(row, paint, Theme.CellHover, lines);
        static Action<bool> LightRow(FrameworkElement row, Border paint, Brush lit, params Border[] lines) => Ui.Lights(row, l =>
        {
            paint.Background = l == Lighting.Rest ? Brushes.Transparent : l == Lighting.Hover ? lit : Theme.Pressed(lit);
            foreach (var line in lines) if (line != null) line.Opacity = l == Lighting.Rest ? 1 : 0;
        });

        /// <summary>Explanation under a settings cell, like an iOS footnote: Geist 13 / 18, Secondary Label, lined up
        /// with the text inside the cells.</summary>
        static TextBlock SectionFooter(string ru, string en)
        {
            var t = Loc.Bind(Ui.Styled("", Ui.Style.Footnote, Theme.Text2), ru, en);
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(CellPadX, FooterTop, CellPadX, FooterBottom);
            return t;
        }

        /// <summary>The title over a frame that names the block, the same everywhere: Geist 15 Medium, in line with the words in the frames,
        /// 24 under a frame or a caption, 8 over its own frame. The first one on a page has no room of its own above.</summary>
        static TextBlock BlockTitle(string text, UIElement above)
        {
            var t = Ui.Styled(text, Ui.Style.Block, Theme.Text);
            t.Margin = BlockRoom(above);
            return t;
        }

        static Thickness BlockRoom(UIElement above) =>
            new Thickness(CellPadX, above == null ? 0 : above is TextBlock ? BlockTop - FooterBottom : BlockTop, CellPadX, BlockBottom);

        static TextBlock RowTitle(string s)
        {
            var t = Ui.Styled(s, Ui.Style.Body, Theme.Text);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            return t;
        }

        /// <summary>A settings row: the title on the left, a switch on the right, and optionally the current value
        /// (Secondary Label, body size) just before the switch. The whole row is clickable. Changes apply and are saved at once.</summary>
        void AddToggle(Panel host, string ru, string en, Func<bool> read, Action<bool> onChange, Func<string> value = null)
        {
            if (host.Children.Count > 0) host.Children.Add(Separator());
            // the switch ends where the separators and the chevrons of the other rows end
            var row = new AGrid { Height = CellRowH, Background = Brushes.Transparent, Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = Loc.Bind(RowTitle(""), ru, en);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(0, 0, Gap, 0);
            row.Children.Add(text);
            if (value != null)
            {
                var val = Ui.Styled(value(), Ui.Style.Body, Theme.Value);
                val.VerticalAlignment = VerticalAlignment.Center;
                val.Margin = new Thickness(0, 0, Dim.Tight + 2, 0);
                Grid.SetColumn(val, 1);
                row.Children.Add(val);
                _resync.Add(() => val.Text = value());
                Loc.Changed += () => val.Text = value();
            }
            var sw = new Toggle(read()) { VerticalAlignment = VerticalAlignment.Center };
            _resync.Add(() => sw.Set(read(), false));
            Loc.Name(row, ru, en);
            Grid.SetColumn(sw, 2);
            row.Children.Add(sw);
            Ui.Click(row, () =>
            {
                sw.Set(!sw.IsOn, true);
                onChange(sw.IsOn);
                Persist();
            }, sw.Press);
            Access.Of(row).On = () => sw.IsOn;
            Access.Of(row).PadX = CellPadX - 6;
            Access.Of(row).PadY = -3;
            host.Children.Add(row);
        }

        void AddBody(Grid host, FrameworkElement body)
        {
            Grid.SetRow(body, 2);
            host.Children.Add(body);
        }

        /// <summary>Every change in the panel is written to disk at once; there is no "Сохранить" button.
        /// A failed write is logged by <see cref="AppSettings.Save"/> and the change stays applied for this run.</summary>
        void Persist()
        {
            if (!_test) _settings.Save();
        }

        // ------------------------------------------------------------------ win32

        void KeepTopmost()
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
                SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        const int GWL_EXSTYLE = -20;
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TOOLWINDOW = 0x00000080;

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}
