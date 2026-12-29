using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>News about the devices, those for sound and the others: the folded handle flows out into a drop with it and back.</summary>
    public sealed partial class OverlayWindow
    {
        const double DropH = 56, DropPadL = 22, DropPadR = G, DropGap = 8, DropTextMax = 285;

        DeviceWatch _watch;
        SoundState _sound;      // the devices as last told about
        GadgetWatch _gadgetWatch;
        GadgetState _gadgets;
        /// <summary>The device with a battery that a receiver belongs to, or that is the gadget itself, by its maker and name: found out while it is connected, to be told when it is not.</summary>
        readonly Dictionary<string, BatteryDevice> _owners = new Dictionary<string, BatteryDevice>();
        DateTime _quietUntil;   // the computer woke up: its devices come back by themselves
        bool _reading;
        int _readFailed;
        /// <summary>One pair of headphones makes Windows report many changes: they are looked at once these have stopped.</summary>
        readonly DispatcherTimer _settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        string _chosen;         // the output chosen in EdgeMixer itself: the user knows about it
        DateTime _chosenAt;

        bool _dropOut;          // the drop is wanted
        bool _dropBody;         // the body, however wide it is now, is the drop's and not the column's
        News _dropNews;         // the last one told
        double _dropW = 200;
        readonly Canvas _drop = new Canvas { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Height = DropH };   // a click goes to the body and opens the panel
        Grid _dropRow, _dropIcon;
        TextBlock _dropName, _dropWhat, _dropCharge;
        StackPanel _dropLines;
        readonly DispatcherTimer _dropTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

        void BuildDrop()
        {
            _dropIcon = new Grid { Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
            TextBlock Line(Ui.Style style, Brush ink)
            {
                var t = Ui.Styled("", style, ink);
                t.TextTrimming = TextTrimming.CharacterEllipsis;
                t.MaxWidth = DropTextMax;
                t.HorizontalAlignment = HorizontalAlignment.Left;
                return t;
            }
            _dropName = Line(Ui.Style.Section, Theme.Text);
            _dropName.FlowDirection = FlowDirection.LeftToRight;   // or the bracket that ends a name jumps to its start among Arabic
            _dropWhat = Line(Ui.Style.Footnote, Theme.Text2);
            _dropCharge = Ui.Styled("", Ui.Style.Body, Theme.Text2);
            _dropCharge.VerticalAlignment = VerticalAlignment.Center;
            _dropCharge.Margin = new Thickness(G, 0, 0, 0);
            _dropLines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(DropGap, 0, 0, 0), Children = { _dropName, _dropWhat } };
            _dropRow = new Grid { Height = DropH };
            foreach (var part in new FrameworkElement[] { _dropIcon, _dropLines, _dropCharge })
            {
                _dropRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(part, _dropRow.Children.Count);
                _dropRow.Children.Add(part);
            }
            Loc.Mirror(_dropRow);
            Canvas.SetLeft(_dropRow, DropPadL);
            _drop.Children.Add(_dropRow);
            _root.Children.Add(_drop);
            _dropTimer.Tick += (_, __) => FoldDrop();
        }

        void FoldDrop()
        {
            _dropTimer.Stop();
            _dropOut = false;
            Wake();
        }

        /// <summary>The first look only learns what there is.</summary>
        void WatchDevices()
        {
            _settle.Tick += async (_, __) => { _settle.Stop(); await LookAtDevices(); };
            _watch = new DeviceWatch();
            _watch.Changed += () => Dispatcher.BeginInvoke(new Action(() => { _audio.MicsChanged(); LookSoon(); }));
            try { _watch.Start(); }
            catch (Exception ex) { Log.Error("Devices.Watch", ex); }
            _gadgetWatch = new GadgetWatch();
            _gadgetWatch.Changed += () => Dispatcher.BeginInvoke(new Action(LookSoon));
            try { _gadgetWatch.Start(); }
            catch (Exception ex) { Log.Error("Gadgets.Watch", ex); }
            Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
            {
                if (e.Mode == Microsoft.Win32.PowerModes.Resume) Dispatcher.BeginInvoke(new Action(() => _quietUntil = DateTime.Now.AddSeconds(10)));
            };
            _settle.Start();
            Closed += (_, __) => { _settle.Stop(); _watch.Dispose(); _gadgetWatch.Dispose(); };
        }

        void LookSoon() { _settle.Stop(); _settle.Start(); }

        async Task LookAtDevices()
        {
            if (_reading) { _settle.Start(); return; }
            _reading = true;
            try
            {
                var before = _sound;
                var had = _gadgets;
                var reading = Task.Run(() => SoundState.Read(before));
                var have = await Task.Run(() => GadgetState.Read(had));
                var now = await reading;
                RefreshDeviceList();
                if (now != null && have != null) _readFailed = 0;
                else if (++_readFailed <= 5) _settle.Start();
                var news = now != null ? TakeDevices(now) : null;
                var others = have != null ? TakeGadgets(have) : Array.Empty<GadgetNews>();
                bool told = false;
                if (news != null)
                {
                    int? charge = null;
                    if (news.What == DeviceChange.Connected)
                    {
                        try { charge = await Task.Run(() => SoundState.ChargeOf(news.Device, BatteryService.Scan())); }
                        catch (Exception ex) { Log.Error("Devices.Charge", ex); }
                    }
                    if (told = !Covered()) ShowNews(news, charge);
                }
                foreach (var n in others.Take(3))   // a hub brings several at once
                {
                    if (told) await Task.Delay(2200);
                    if (Covered()) continue;
                    told = true;
                    ShowNews(n, null);
                    if (n.Came && n.Device.Kind != DeviceKind.Drive && n.Device.Kind != DeviceKind.Phone) _ = AskCharge(n);
                }
            }
            finally { _reading = false; }
        }

        /// <summary>A game or a film is on the screen: nothing is told over it.</summary>
        bool Covered()
        {
            if (_testCovered is bool told) return told;
            // next to the open column, which is a window of this program itself
            var beside = _root.PointToScreen(new Point(Edge - (_expanded ? Dim.ColW + 30 : 1), _colCY.Value));
            return FullscreenAt(new POINT { X = (int)beside.X, Y = (int)beside.Y });
        }

        /// <summary>The charge comes from the maker's program, which needs a few seconds to find a device that was just
        /// connected: it joins the drop that is still out.</summary>
        async Task AskCharge(GadgetNews n)
        {
            try
            {
                for (int i = 0; i < 10 && _gadgets.All.Contains(n.Device); i++)
                {
                    var list = await Task.Run(BatteryService.Scan);
                    LearnGadgets(list);
                    if (_gadgets.Own(n.Device, list) is BatteryDevice own)
                    {
                        if (StillTold(n)) ShowNews(n, own.Percent);
                        return;
                    }
                    await Task.Delay(700);
                }
            }
            catch (Exception ex) { Log.Error("Gadgets.Charge", ex); }
        }

        static string OwnerKey(Gadget g) => g.Vendor + "|" + g.Name;

        void LearnGadgets(List<BatteryDevice> batteries)
        {
            if (_gadgets == null) return;
            foreach (var g in _gadgets.All)
                if (_gadgets.Own(g, batteries) is BatteryDevice own) _owners[OwnerKey(g)] = own;
        }

        IReadOnlyList<GadgetNews> TakeGadgets(GadgetState now)
        {
            var news = GadgetState.Compare(_gadgets, now);
            bool first = _gadgets == null;
            _gadgets = now;
            if (first && _lastBatteries != null) LearnGadgets(_lastBatteries);   // read before the gadgets were
            return _settings.DeviceAlerts && DateTime.Now >= _quietUntil ? news : Array.Empty<GadgetNews>();
        }

        /// <summary>Takes the devices as known from now on and returns what to tell about them, or null.</summary>
        DeviceNews TakeDevices(SoundState now)
        {
            var news = SoundState.Compare(_sound, now);
            _sound = now;
            if (news == null || !_settings.DeviceAlerts || DateTime.Now < _quietUntil) return null;
            bool ours = news.What == DeviceChange.Output && news.Device.Id == _chosen && DateTime.Now - _chosenAt < TimeSpan.FromSeconds(5);
            return ours ? null : news;
        }

        static string Tidings(DeviceNews n, bool whole) => n.What switch
        {
            DeviceChange.Connected => Loc.S("Подключено", "Connected"),
            DeviceChange.Gone when whole && n.Now != null => string.Format(Loc.S("Отключено. Звук: {0}", "Disconnected. Sound: {0}"), n.Now),
            DeviceChange.Gone => Loc.S("Отключено", "Disconnected"),
            DeviceChange.Output => Loc.S("Звук идёт сюда", "Sound plays here"),
            _ => Loc.S("Основной микрофон", "Main microphone"),
        };

        void ShowNews(DeviceNews n, int? charge)
        {
            // the names of what stands in the list of batteries lose "Wireless" and the like, also once it is gone
            if (charge != null || SoundState.ChargeOf(n.Device, _testBatteries ?? _lastBatteries ?? new List<BatteryDevice>()) != null) _withBattery.Add(n.Device.Id);
            ShowNews(new News(n,
                n.Device.Kind switch { SoundKind.Headphones => IconKind.Headphones, SoundKind.Mic => IconKind.Mic, _ => IconKind.SpeakerWaves },
                _withBattery.Contains(n.Device.Id) ? BatteryDevice.Plain(n.Device.Name) : n.Device.Name,
                Tidings(n, whole: true), Tidings(n, whole: false), n.What == DeviceChange.Connected, n.What == DeviceChange.Gone, charge) { Low = charge <= 20 });
        }

        void ShowNews(GadgetNews n, int? charge)
        {
            _owners.TryGetValue(OwnerKey(n.Device), out var owner);
            // the maker's program finds the device only some seconds later; until then the charge is the last known one
            if (n.Came && owner != null && owner.Percent > 0) charge ??= owner.Percent;
            string what = n.Came ? Loc.S("Подключено", "Connected") : Loc.S("Отключено", "Disconnected");
            string name = owner == null ? n.Device.Title : n.Device.Vague ? owner.Title.Trim() : BatteryDevice.Plain(n.Device.Title);
            ShowNews(new News(n, DevicesStrip.IconFor(owner?.Kind ?? n.Device.Kind), name, what, what, n.Came, !n.Came, charge) { Low = charge <= 20 && owner?.Charging != true });
        }

        /// <param name="About">The change it tells of: the charge that is found out later belongs to the same one.</param>
        /// <param name="Brief">For the plate, which has less room.</param>
        sealed record News(object About, IconKind Icon, string Name, string What, string Brief, bool Came, bool Gone, int? Charge)
        {
            public bool Low { get; init; }
            /// <summary>How far the arc runs on the button.</summary>
            public double Level => Gone ? 0 : Came && Charge is int c ? c / 100.0 : 1;
            public Brush Arc => Gone ? Theme.Text3 : Came ? Low ? Theme.BatteryLow : Theme.Charge : Theme.Ink;
        }

        /// <summary>Shows the news for a moment: in a drop that flows out of the handle or, when the panel is there, in a card
        /// that flows out of the devices button. New news takes over what is out.</summary>
        void ShowNews(News n)
        {
            if (_expanded || !_dropBody && _colW.Value > HandleW + 1) TellInColumn(n);
            else OpenDrop(n);
            Tell(n.Name + ", " + n.What + (n.Charge != null ? ", " + n.Charge + "%" : ""));
        }

        void OpenDrop(News n)
        {
            _dropNews = n;
            _newsAt = NewsAt.Handle;
            LayNews(n, icon: true);
            _dropOut = _dropBody = true;
            _dropSince = DateTime.Now;
            _dropTimer.Stop();
            _dropTimer.Start();
            Wake();
        }

        /// <param name="room">The greatest width there is.</param>
        void LayNews(News n, bool icon, double room = double.PositiveInfinity)
        {
            _dropRow.Width = double.NaN;
            _dropIcon.Children.Clear();
            _dropIcon.Children.Add(new VectorIcon(n.Icon, 22, n.Gone ? Theme.Text2 : Theme.Ink));
            _dropName.Text = n.Name;
            _dropWhat.Text = n.What;
            _dropCharge.Text = n.Charge != null ? n.Charge + "%" : "";
            _dropCharge.Visibility = n.Charge != null ? Visibility.Visible : Visibility.Collapsed;
            double padL = DropPadL, gap = DropGap;
            if (n.About is UpdateNews)
            {
                LayUpdate();
                return;
            }
            double Lay(bool withIcon, double text, bool close = false)
            {
                _dropIcon.Visibility = withIcon ? Visibility.Visible : Visibility.Collapsed;
                _dropLines.Margin = new Thickness(withIcon ? gap : 0, 0, 0, 0);
                _dropName.MaxWidth = _dropWhat.MaxWidth = text;
                double left = close ? G : withIcon ? padL : CardPadL;
                Canvas.SetLeft(_dropRow, left);
                return Math.Ceiling(Ui.Wanted(_dropRow).Width) + left + (close ? G : DropPadR);
            }
            _dropW = Lay(icon, DropTextMax);
            // beside a narrow panel the name is worth more than the picture and a place of its own for the charge
            if (_dropW > room) _dropW = Lay(false, DropTextMax);
            if (_dropW > room && n.Charge != null)
            {
                _dropWhat.Text += ", " + _dropCharge.Text;
                _dropCharge.Visibility = Visibility.Collapsed;
                _dropW = Lay(false, DropTextMax);
            }
            if (_dropW > room) _dropW = Lay(false, DropTextMax, close: true);
            if (_dropW > room) _dropW = Lay(false, Math.Max(40, Math.Max(_dropName.DesiredSize.Width, _dropWhat.DesiredSize.Width) - (_dropW - room)), close: true);
        }

        /// <summary>News of the program itself, measured to what the eye sees of the sign and the letters: CardEdge at the
        /// rounded end, CardInside from the sign to the words, G at the edge of the screen.</summary>
        void LayUpdate()
        {
            var sign = ((VectorIcon)_dropIcon.Children[0]).Ink;
            double before = 1 + sign.Left, after = _dropIcon.Width - 1 - sign.Right;
            if (Loc.Rtl) (before, after) = (after, before);
            var (a, b) = (LineInk(_dropName), LineInk(_dropWhat));
            double from = Math.Min(a.From, b.From), to = Math.Max(a.To, b.To);
            bool signAtScreen = Loc.Rtl != _settings.LeftEdge;
            _dropIcon.Visibility = Visibility.Visible;
            _dropName.MaxWidth = _dropWhat.MaxWidth = DropTextMax;
            // the layout stands on whole pixels, so every step is rounded before the next one is measured from it
            double gap = Math.Round(Dim.CardInside - after - from), words = Math.Ceiling(Math.Max(a.Width, b.Width));
            _dropLines.Margin = new Thickness(gap, 0, 0, 0);
            _dropRow.Width = _dropIcon.Width + gap + words;
            // the row starts where the sign does; the root is mirrored at the left edge, the row in Arabic
            double start = Math.Round((signAtScreen ? G : CardPadL) - before), end = signAtScreen ? CardPadL : G;
            _dropW = Math.Round(start + _dropIcon.Width + gap + to + end);
            Canvas.SetLeft(_dropRow, signAtScreen ? _dropW - start - _dropRow.Width : start);
        }

        /// <summary>Where the letters of a line begin and end, from the side where it starts.</summary>
        static (double From, double To, double Width) LineInk(TextBlock t)
        {
            var text = new FormattedText(t.Text, Loc.Culture, t.FlowDirection, new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black, null, TextFormattingMode.Ideal, 1);
            double width = Ui.Wanted(t).Width;
            var ink = text.BuildGeometry(new Point()).Bounds;
            if (ink.IsEmpty) return (0, 0, width);
            // written from the right, its place is to the left of the point it is drawn at
            double left = t.FlowDirection == FlowDirection.RightToLeft ? text.WidthIncludingTrailingWhitespace + ink.Left : ink.Left, right = left + ink.Width;
            return Loc.Rtl ? (width - right, width - left, width) : (left, right, width);
        }

        // ---- the panel is open: the news comes out of the devices button ----

        enum NewsAt { None, Handle, Button, Panel }
        /// <summary>Where the words are laid out for. They move over only while they are not seen.</summary>
        NewsAt _newsAt;
        News _told;                 // what the open panel tells or is about to
        /// <summary>The footer button it comes out of: the devices, or the limits of AI for what they tell.</summary>
        int _newsFrom = 1;
        double NewsUp => ButtonUp(_newsFrom);
        int NewsButton => _told?.About is AiNews && _aiShown ? AiAt : 1;
        double _toldFor, _toldWait; // seconds it has been seen, and has waited for a drag to end
        const double NewsTime = 3, NewsGlance = 1.5, NewsSeen = 0.4, NewsPatience = 10;
        CardMode _mode;
        bool _newsCut;              // the user goes on: a glance is enough
        Point? _pointAt;            // where the pointer was when the news covered a card
        DateTime _dropSince;

        bool Dragging => _dragItem != null || Ptr.Busy;

        /// <summary>The news has a card of its own, so an open one stays beside it.</summary>
        readonly Spring _newsW = new Spring(0, Motion.K, Motion.D, 0.05);
        bool _newsOut;
        /// <summary>The open card had to make way: there is no room for both. It comes back after the news.</summary>
        bool _newsCovers;
        (CardMode, RingItem) _newsBeside;   // the card that was open in the last frame
        /// <summary>Between two cards: a joint fillet of each, and a straight piece of the column.</summary>
        const double NewsGap = 2 * Dim.JointFillet + 4;
        /// <summary>It sprouts as a drop around the button and gets its height with its width.</summary>
        double NewsH => Ring + (DropH - Ring) * Math.Clamp(_newsW.Value / Math.Max(1, _dropW), 0, 1);

        /// <summary>Lets the news out of its button. An open card that is too near makes way, whatever the pointer is on: when
        /// the mouse itself is gone, the pointer stands still and the card would never close. Only a drag is not interrupted.</summary>
        /// <param name="any">There is a card, from <paramref name="top"/> to <paramref name="bottom"/>.</param>
        /// <returns>true if the card has to make way.</returns>
        bool PlaceNews(double center, CardMode mode, bool any, double top, double bottom)
        {
            var beside = (mode, _hovered);
            bool wanted = _told != null && _newsFrom == NewsButton && _newsAt == NewsAt.Button && _expanded && !PanelOpen && _settingsFade.Value < 0.1;
            bool near = wanted && any && bottom + NewsGap > center - DropH / 2 && top - NewsGap < center + DropH / 2;
            if (near && !_newsOut) wanted = near = !Dragging;
            else if (near && !_newsCovers && beside == _newsBeside)
            {
                // the user opened something in the card beside it, and that needs the room
                _told = null;
                wanted = near = false;
            }
            else if (near && (Dragging || beside != _newsBeside)) _newsCut = true;   // the user went on to that card
            _newsBeside = beside;
            _newsOut = wanted;
            _newsCovers = near;
            _newsW.Target = wanted ? _dropW : 0;
            return near;
        }

        /// <summary>What was seen is not told again in another place.</summary>
        void SeenNews() { if (_toldFor >= NewsSeen) _told = null; }

        void WatchPointer(Point pt)
        {
            if (!_newsCovers) { _pointAt = null; return; }
            _pointAt ??= pt;
            if ((pt - _pointAt.Value).Length > 4) _newsCut = true;
        }
        readonly HashSet<string> _withBattery = new HashSet<string>();   // sound devices, by id

        /// <summary>On the devices button the picture of the device takes the place of the battery, and an arc runs round:
        /// as long as the charge when it came, red if that is low; grey and back when it is gone.</summary>
        readonly Spring _newsT = new Spring(0, Motion.K, Motion.D, 0.002);
        readonly Tween _newsRun = new Tween(0);
        readonly VectorIcon _batIcon = new VectorIcon(IconKind.Battery, 22, Theme.Ink) { IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform() };
        readonly Grid _newsIcon = new Grid { Width = 22, Height = 22, IsHitTestVisible = false, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform() };
        readonly System.Windows.Shapes.Path _newsArc = new System.Windows.Shapes.Path { StrokeThickness = Dim.RingStroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false, Opacity = 0 };

        /// <summary>A card, a tab of an open panel or, on a low screen, the plate.</summary>
        void TellInColumn(News n)
        {
            bool more = _told != null && ReferenceEquals(_told.About, n.About);   // the charge of the same device
            _dropNews = _told = n;
            if (more) _toldFor = Math.Min(_toldFor, NewsTime - NewsGlance);   // time to read the charge
            else { _toldFor = _toldWait = 0; _newsCut = false; }
            if (_newsAt == NewsAt.Panel || _newsAt == NewsAt.Button && _newsFrom == NewsButton) LayNews(n, _newsAt == NewsAt.Panel, TabRoom);
            if (!more && _newsFrom == NewsButton)
            {
                _newsIcon.Children.Clear();
                _newsIcon.Children.Add(new VectorIcon(n.Icon, 22, n.Gone ? Theme.Text2 : Theme.Ink));
                _newsRun.Snap(n.Gone ? 1 : 0);
            }
            if (_newsFrom != NewsButton) { Wake(); return; }
            _newsArc.Stroke = n.Arc;
            if (_newsRun.Target != n.Level) _newsRun.Go(n.Level, 700);
            Wake();
        }

        /// <summary>The panel opens while the drop is out: the news goes on at the button.</summary>
        void DropToColumn()
        {
            _dropTimer.Stop();
            if ((DateTime.Now - _dropSince).TotalSeconds >= NewsGlance || _dropNews.About is UpdateNews) return;
            TellInColumn(_dropNews);
            _toldFor = 1;
        }

        bool StillTold(object about) => (_dropOut || _told != null) && ReferenceEquals(_dropNews?.About, about);

        /// <summary>The news belongs to another button: what is out of this one folds first.</summary>
        void ChangeButton()
        {
            if (_told == null || _newsFrom == NewsButton || _newsW.Value > 0.5 || _newsT.Value > 0.01) return;
            _newsFrom = NewsButton;
            _batIcon.Opacity = _aiIcon.Opacity = 1;
            Grid from = _newsFrom == 1 ? _aiBtn : _batBtn, to = _newsFrom == 1 ? _batBtn : _aiBtn;
            foreach (var part in new UIElement[] { _newsArc, _newsIcon }) { from.Children.Remove(part); to.Children.Insert(to.Children.IndexOf(_newsFrom == 1 ? _batIcon : _aiIcon) + 1, part); }
            if (_newsAt == NewsAt.Button) _newsAt = NewsAt.None;   // the words are laid out anew
            _newsIcon.Children.Clear();
            _newsIcon.Children.Add(new VectorIcon(_told.Icon, 22, _told.Gone ? Theme.Text2 : Theme.Ink));
            _newsRun.Snap(_told.Gone ? 1 : 0);
            _newsArc.Stroke = _told.Arc;
            _newsRun.Go(_told.Level, 700);
        }

        void SettleNews()
        {
            ChangeButton();
            if (_drop.Visibility == Visibility.Visible || _dropOut) return;
            var at = _told == null || !_expanded ? NewsAt.None : PanelOpen ? NewsAt.Panel : NewsAt.Button;
            if (at == _newsAt) return;
            if (at != NewsAt.None && _tab.Value > 0.5) return;   // the tab is as wide as the words
            _newsAt = at;
            if (at != NewsAt.None) LayNews(_told, at == NewsAt.Panel, at == NewsAt.Panel ? TabRoom : double.PositiveInfinity);
        }

        // ---- a tab that rises out of an open panel ----

        readonly Spring _tab = new Spring(0, Motion.K, Motion.D, 0.05);
        bool _tabDown;
        /// <summary>Beside the round corner of the panel.</summary>
        double TabRoom => _newsAt == NewsAt.Panel ? PanelW - Dim.PanelRadius - Dim.JointFillet : double.PositiveInfinity;

        void PlaceTab(double top, double bottom)
        {
            bool wanted = _told != null && _newsAt == NewsAt.Panel && _settingsFade.Value > 0.9;
            if (wanted && _tab.Value < 0.5)
            {
                if (top - DropH >= 10) _tabDown = false;
                else if (WinH - 10 - bottom >= DropH) _tabDown = true;
                else
                {
                    ShowOsd(_told.Icon, null, _told.Name, _told.Brief);
                    _told = null;
                    wanted = false;
                }
            }
            _tab.Target = wanted ? DropH : 0;
        }

        /// <returns>true while anything of it moves.</returns>
        bool StepNews(double dt)
        {
            if (_told != null)
            {
                if (_newsAt == NewsAt.Button && _newsOut || _newsAt == NewsAt.Panel && _tab.Target > 0) _toldFor += dt;
                else _toldWait += dt;
                if (_toldFor >= (_newsCut ? NewsGlance : NewsTime) || _toldWait >= NewsPatience) _told = null;
                else if (!_expanded && _colW.Value < HandleW + 1)
                {
                    // the panel was left before it was seen: the handle tells it
                    var n = _told;
                    _told = null;
                    OpenDrop(n);
                    return true;
                }
            }
            _newsT.Target = _told != null && _expanded && _newsFrom == NewsButton ? 1 : 0;
            bool moving = _newsT.Step(dt) | _newsRun.Step(dt) | _tab.Step(dt);
            if (!moving) return _told != null && _expanded;   // its time runs with the frames, also when the column rests ("Отображать всегда")
            double t = Math.Clamp(_newsT.Value, 0, 1);
            var own = _newsFrom == 1 ? _batIcon : _aiIcon;
            own.Opacity = 1 - Math.Min(1, 1.4 * t);
            _newsIcon.Opacity = t;
            _newsArc.Opacity = Math.Min(1, 1.5 * t);
            Scale(own, 1 - 0.5 * t);
            Scale(_newsIcon, 0.5 + 0.5 * Math.Max(0, _newsT.Value));
            _newsArc.Data = RingItem.Arc(_newsRun.Value);
            return true;
            static void Scale(UIElement el, double k) { var s = (ScaleTransform)el.RenderTransform; s.ScaleX = s.ScaleY = k; }
        }

        /// <summary>The words hold still while the body grows or shrinks around them.</summary>
        void PlaceDrop(double colW, double colH, double cardTop, double cardBottom, double newsY)
        {
            double tab = Math.Max(0, _tab.Value), newsW = Math.Max(0, _newsW.Value), newsH = NewsH;
            double a = _newsAt switch
            {
                NewsAt.Handle => colW > Dim.ColW + 8 ? Ui.Smooth((colW / _dropW - 0.7) / 0.25) : 0,
                NewsAt.Button => Ui.Smooth((newsW / _dropW - 0.7) / 0.25),
                NewsAt.Panel => Ui.Smooth((tab / DropH - 0.6) / 0.3),
                _ => 0,
            };
            _drop.Opacity = a;
            _drop.Visibility = a > 0.005 ? Visibility.Visible : Visibility.Collapsed;
            if (a <= 0.005) return;
            _drop.Width = _dropW;
            double left, top, r;
            Rect seen;
            if (_newsAt == NewsAt.Handle)
            {
                (left, top) = (Edge - _dropW, _colCY.Value - DropH / 2);
                r = Math.Min(Dim.ColRadius, Math.Min(colW, colH) / 2);
                seen = new Rect(_dropW - colW, (DropH - colH) / 2, colW + r, colH);
            }
            else if (_newsAt == NewsAt.Button)
            {
                (left, top) = (Edge - colW - _dropW, newsY - DropH / 2);
                r = Math.Min(Dim.CardRadius, Math.Min(newsW, newsH) / 2);
                seen = new Rect(_dropW - newsW, (DropH - newsH) / 2, newsW + r, newsH);
            }
            else
            {
                (left, top) = (Edge - _dropW, _tabDown ? cardBottom : cardTop - DropH);
                r = Math.Min(Dim.CardRadius, tab / 2);
                seen = new Rect(0, _tabDown ? -r : DropH - tab, _dropW + r, tab + r);
            }
            Canvas.SetLeft(_drop, left);
            Canvas.SetTop(_drop, top);
            _drop.Clip = Reveal(_drop, seen, r);
        }
    }
}
