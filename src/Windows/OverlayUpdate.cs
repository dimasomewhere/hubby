using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>A newer version: a drop at the edge once, a blue dot on the gear, and a page of the settings with everything that is new in it.
    /// The first frame of the settings always says which version this is and asks for a newer one.</summary>
    public sealed partial class OverlayWindow
    {
        const double UpdateH = 63, UpdateBarH = 4;

        UpdateService _update;
        /// <summary>The new version is installed after this one has closed.</summary>
        public event Action Quit;

        // the first frame of the settings
        TextBlock _updateName, _updateWhat;
        TextButton _updateButton;
        // the page
        FrameworkElement _updatePage;
        TextBlock _newName, _newWhat, _loadWhat;
        ScrollViewer _changesView;
        readonly StackPanel _changesHost = new StackPanel { Background = Brushes.Transparent };
        Grid _updateFeet, _loadRow;
        StackPanel _goRow;
        TextButton _goButton, _laterButton, _stopButton;
        Border _loadFill, _loadRail;
        /// <summary>The button "Проверить" rests for some seconds after it was used.</summary>
        readonly DispatcherTimer _askRest = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        /// <summary>Opens a page in the browser; the checks put their own here.</summary>
        internal Action<string> OpenWeb = link => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
        static readonly TimeSpan FirstLook = TimeSpan.FromSeconds(3);
        readonly DispatcherTimer _updateTimer = new DispatcherTimer { Interval = FirstLook };
        /// <summary>The drop waits: a game is on the screen or the panel is open.</summary>
        readonly DispatcherTimer _updateWait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        internal bool? _testCovered;

        bool HasUpdate => _update.Step != UpdateStep.None;

        sealed class NoNetwork : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => throw new HttpRequestException("no network in the checks");
        }

        /// <summary>The checks and pictures never ask GitHub, and keep what they write in a folder of their own.</summary>
        static UpdateService TestUpdates(HttpMessageHandler network, string folder, Version current = null) =>
            new UpdateService(folder, System.IO.Path.Combine(folder, "load"), network ?? new NoNetwork(), current ?? new Version(0, 1, 6, 5)) { Launch = _ => false, Pause = TimeSpan.Zero, Seen = TimeSpan.Zero };

        static string NewTestFolder() => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hubby-check-" + Guid.NewGuid().ToString("N"));

        void UseUpdates(UpdateService service)
        {
            if (_update != null) { _update.Changed -= ShowUpdate; _update.Quit -= Leave; }
            _update = service;
            _update.On = _settings.CheckUpdates;
            _update.Changed += ShowUpdate;
            _update.Quit += Leave;
        }

        void Leave() { BatteryService.HaltReads(); Quit?.Invoke(); }

        /// <summary>Soon after the start, then whenever the module says it is time, and when the computer wakes up.</summary>
        void WatchUpdates()
        {
            _updateWait.Tick += (_, __) => TellUpdate();
            bool first = true, closed = false;
            _updateTimer.Tick += async (_, __) =>
            {
                _updateTimer.Stop();
                if (first) { first = false; TellUpdate(); }   // "Обновлено"
                await LookForUpdates();
                if (closed) return;
                _updateTimer.Interval = _update.Wait;
                _updateTimer.Start();
            };
            _updateTimer.Start();
            Microsoft.Win32.PowerModeChangedEventHandler woke = (_, e) =>
            {
                if (e.Mode == Microsoft.Win32.PowerModes.Resume) Dispatcher.BeginInvoke(new Action(() => { if (!closed) _ = WakeUpdates(); }));
            };
            Microsoft.Win32.SystemEvents.PowerModeChanged += woke;
            if (_update.JustUpdated && _settings.Autostart) _settings.ApplyAutostart();   // the new version may stand in another folder
            Closed += (_, __) => { closed = true; Microsoft.Win32.SystemEvents.PowerModeChanged -= woke; _updateTimer.Stop(); _updateWait.Stop(); };
        }

        async Task LookForUpdates() { if (_update.Due) await _update.Check(); }

        /// <summary>The network may need a moment after sleep: without an answer the timer asks again a minute later.</summary>
        Task WakeUpdates() { _update.Woke(); return LookForUpdates(); }

        // ---- the first frame of the settings ----

        /// <summary>A name in bold and, under it, what there is to say; between them and the edges the room of every frame.</summary>
        static Grid UpdateHead(out TextBlock name, out TextBlock what)
        {
            name = Ui.Styled("", Ui.Style.Section, Theme.Text);
            name.FlowDirection = FlowDirection.LeftToRight;
            name.HorizontalAlignment = HorizontalAlignment.Left;
            what = Ui.Styled("", Ui.Style.Footnote, Theme.Text2);
            var inner = new Grid { Height = UpdateH, Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inner.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, what } });
            return inner;
        }

        /// <summary>Which version this is, when it asked for a newer one, and the button that asks now or shows what was found.</summary>
        FrameworkElement BuildUpdate()
        {
            var inner = UpdateHead(out _updateName, out _updateWhat);
            _updateButton = new TextButton(false, () => { if (HasUpdate) OpenUpdatePage(); else _ = _update.Check(byHand: true); }) { Margin = new Thickness(Dim.CardInside, 0, 0, 0) };
            Access.Of(_updateButton).Name = () => _updateButton.Word + ", " + _updateWhat.Text;
            Grid.SetColumn(_updateButton, 1);
            inner.Children.Add(_updateButton);
            _askRest.Tick += (_, __) => ShowUpdate();
            Closed += (_, __) => _askRest.Stop();
            Loc.Changed += ShowUpdate;
            return inner;
        }

        void SwitchUpdates(bool on)
        {
            _settings.CheckUpdates = _update.On = on;
            ShowUpdate();
            if (on) _ = _update.Check();
        }

        // ---- the page ----

        /// <summary>"Обновление": the version, and under it the list of what is new, which scrolls inside rounded corners.</summary>
        FrameworkElement BuildUpdatePage()
        {
            _changesView = Ui.Scroll(_changesHost);
            _changesView.SizeChanged += (_, __) => _changesView.Clip = new RectangleGeometry(new Rect(_changesView.RenderSize), CellRadius, CellRadius);
            var page = new Grid();
            page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.FrameGap) });
            page.RowDefinitions.Add(new RowDefinition());
            page.Children.Add(Cell(UpdateHead(out _newName, out _newWhat)));
            Grid.SetRow(_changesView, 2);
            page.Children.Add(_changesView);
            return new Border { Background = Theme.Page, Child = page };
        }

        /// <summary>The buttons of the page, in one line with the round ones at the bottom of the panel. Outside of the page, which ends above them.</summary>
        FrameworkElement BuildUpdateFeet()
        {
            _goButton = new TextButton(true, () => _ = _update.Install());
            Access.Of(_goButton).Name = () => _goButton.Word + ", " + _newName.Text;
            _laterButton = new TextButton(false, () => { _update.Postpone(); if (_subPage == _updatePage) PopPage(); }) { Margin = new Thickness(Dim.Gap, 0, 0, 0) };
            _goRow = new StackPanel { Orientation = Orientation.Horizontal, Children = { _goButton, _laterButton } };

            _stopButton = new TextButton(false, () => _update.Cancel()) { Margin = new Thickness(Dim.CardInside, 0, 0, 0) };
            _loadWhat = Ui.Styled("", Ui.Style.Footnote, Theme.Text2);
            _loadWhat.TextWrapping = TextWrapping.Wrap;
            _loadFill = new Border { Width = 0, CornerRadius = new CornerRadius(UpdateBarH / 2), Background = Theme.Ink, HorizontalAlignment = HorizontalAlignment.Left };
            _loadRail = new Border { Height = UpdateBarH, CornerRadius = new CornerRadius(UpdateBarH / 2), Background = Theme.Rail, Margin = new Thickness(0, 6, 0, 0), Child = _loadFill };
            _loadRail.SizeChanged += (_, __) => FillBar();
            _loadRow = new Grid();
            _loadRow.ColumnDefinitions.Add(new ColumnDefinition());
            _loadRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _loadRow.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _loadWhat, _loadRail } });
            Grid.SetColumn(_stopButton, 1);
            _loadRow.Children.Add(_stopButton);

            _updateFeet = new Grid
            {
                Height = Ring, VerticalAlignment = VerticalAlignment.Bottom, Opacity = 0, Visibility = Visibility.Collapsed,
                Margin = new Thickness(PanelPadL, 0, G + Ring + Gap + Ring + Dim.CardInside, G),   // the gear and the way back
                Children = { _goRow, _loadRow },
            };
            Loc.Mirror(_updateFeet);
            return _updateFeet;
        }

        /// <summary>They come and go together with the page.</summary>
        void ShowFeet(bool show, bool animate)
        {
            _updateFeet.IsHitTestVisible = show;
            if (show) _updateFeet.Visibility = Visibility.Visible;
            if (!animate)
            {
                _updateFeet.BeginAnimation(OpacityProperty, null);
                _updateFeet.Opacity = show ? 1 : 0;
                if (!show) _updateFeet.Visibility = Visibility.Collapsed;
                return;
            }
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
            a.KeyFrames.Add(new SplineDoubleKeyFrame(show ? 1 : 0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(show ? 220 : 160)), BtnEase));
            if (!show) a.Completed += (_, __) => { if (_subPage != _updatePage) _updateFeet.Visibility = Visibility.Collapsed; };
            _updateFeet.BeginAnimation(OpacityProperty, a, HandoffBehavior.SnapshotAndReplace);
        }

        void OpenUpdatePage(bool animate = true)
        {
            _changesView.ScrollToTop();
            PushPage(_updatePage, "Обновление", "Software update", animate);
        }

        /// <summary>A click on the drop that tells of a new version goes straight to it.</summary>
        void OpenUpdate()
        {
            OpenPanel(Big.Settings);
            if (HasUpdate && _subPage != _updatePage) OpenUpdatePage(false);
        }

        void FillBar()
        {
            double part = _update.Release is Release r ? Math.Clamp((double)_update.Loaded / r.Size, 0, 1) : 0;
            _loadFill.Width = part == 0 ? 0 : Math.Max(UpdateBarH, _loadRail.ActualWidth * part);
        }

        object _changesShown;
        TextBlock _changesWait;
        Border _changesLink;

        /// <summary>The list: with more than one version each under its name, each block under its heading with the number of its items.</summary>
        void FillChanges()
        {
            var changes = _update.Changes;
            object now = changes != null ? changes : _update;   // the service itself: it is still on its way
            if (now == _changesShown) return;
            _changesShown = now;
            _changesHost.Children.Clear();
            _changesHost.ClearValue(FlowDirectionProperty);
            _changesView.ScrollToTop();
            if (changes == null)
            {
                if (_changesWait == null)
                {
                    _changesWait = SectionFooter("Загружаю список изменений", "Loading the list of changes");
                    _changesWait.Margin = new Thickness(CellPadX, Dim.CardInside - Dim.FrameGap, CellPadX, FooterBottom);
                }
                _changesHost.Children.Add(_changesWait);
                return;
            }
            if (changes.Count == 0)
            {
                if (_changesLink == null)
                {
                    var link = new StackPanel();
                    AddNav(link, "Список изменений на GitHub", "List of changes on GitHub", () => "", () => { if (_update.Release is Release r) OpenWeb(r.Page); });
                    _changesLink = Cell(link);
                }
                _changesHost.Children.Add(_changesLink);
                return;
            }
            // the file is written in Russian or in English, whatever the language around it
            _changesHost.FlowDirection = FlowDirection.LeftToRight;
            FrameworkElement last = null;
            void Title(FrameworkElement line)
            {
                var room = BlockRoom(last is StackPanel ? null : last ?? _changesView);   // right under the name of the version there is its room already
                if (last == null) room.Top -= Dim.FrameGap;                               // that much is above the list, under the first frame
                line.Margin = room;
                _changesHost.Children.Add(last = line);
            }
            foreach (var version in changes)
            {
                if (changes.Count > 1) Title(new StackPanel { Children = { Ui.Styled(Program.AppName + " " + UpdateService.Short(version.Version), Ui.Style.Section, Theme.Text) } });
                foreach (var part in version.Parts)
                {
                    if (part.Title != null)
                    {
                        var number = Ui.Styled(part.Items.Count > 0 ? part.Items.Count.ToString(CultureInfo.InvariantCulture) : "", Ui.Style.Body, Theme.Value);
                        number.Margin = new Thickness(Dim.FrameGap, 0, 0, 0);
                        var word = BlockTitle(part.Title, null);
                        word.Margin = default;
                        Title(new StackPanel { Orientation = Orientation.Horizontal, Children = { word, number } });
                    }
                    else if (last is Border or TextBlock) _changesHost.Children.Add(new Border { Height = Dim.FrameGap });
                    if (part.Items.Count > 0)
                    {
                        var rows = new StackPanel();
                        foreach (string item in part.Items)
                        {
                            if (rows.Children.Count > 0) rows.Children.Add(Separator());
                            var words = Ui.Styled(item, Ui.Style.Body, Theme.Text);
                            words.TextWrapping = TextWrapping.Wrap;
                            words.TextTrimming = TextTrimming.None;
                            var row = new ABorder { Background = Brushes.Transparent, Padding = new Thickness(CellPadX, (CellRowH - Ui.LhBody) / 2, CellPadX, (CellRowH - Ui.LhBody) / 2), Child = words };
                            var a = Access.Add(row);   // the arrows walk through the items, which scrolls the list
                            a.Name = () => item;
                            a.Radius = CellRadius;
                            rows.Children.Add(row);
                        }
                        _changesHost.Children.Add(last = Cell(rows));
                    }
                    if (part.Note != null)
                    {
                        var note = Ui.Styled(part.Note, Ui.Style.Footnote, Theme.Text2);
                        note.TextWrapping = TextWrapping.Wrap;
                        note.TextTrimming = TextTrimming.None;
                        note.Margin = new Thickness(CellPadX, FooterTop, CellPadX, FooterBottom);
                        _changesHost.Children.Add(last = note);
                    }
                }
            }
        }

        // ---- both ----

        UpdateStep _updateSaid;

        void ShowUpdate()
        {
            if (_updateFeet == null) return;
            var step = _update.Step;
            _updateName.Text = Program.AppName + " " + _update.Current;
            _updateWhat.Text = UpdateState();
            _updateButton.Main = HasUpdate;
            _updateButton.Word = HasUpdate ? Loc.S("Посмотреть", "View") : Loc.S("Проверить", "Check");
            _updateButton.Usable = HasUpdate || _update.CanAsk;
            _updateButton.Visibility = step == UpdateStep.Installing ? Visibility.Collapsed : Visibility.Visible;   // Hubby closes in a moment
            _askRest.IsEnabled = !_updateButton.Usable && !_update.Asking;
            if (_update.Release is Release r)
            {
                _ = _update.LookUpChanges(Loc.Lang == "ru");
                bool loading = step == UpdateStep.Loading, installing = step == UpdateStep.Installing;
                _newName.Text = Program.AppName + " " + r.Name;
                _newWhat.Text = step is UpdateStep.NotLoaded or UpdateStep.NotInstalled ? UpdateText(step, r, 0) : SizeText(_update.Current, r);
                _goButton.Word = step is UpdateStep.NotLoaded or UpdateStep.NotInstalled ? Loc.S("Повторить", "Try again") : Loc.S("Обновить", "Update");
                _laterButton.Word = Loc.S("Позже", "Later");
                _stopButton.Word = Loc.S("Отменить", "Cancel");
                _goRow.Visibility = loading || installing ? Visibility.Collapsed : Visibility.Visible;
                _loadRow.Visibility = loading || installing ? Visibility.Visible : Visibility.Collapsed;
                _stopButton.Visibility = _loadRail.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
                _loadWhat.Text = loading || installing ? UpdateText(step, r, _update.Loaded) : "";
                FillBar();
                FillChanges();
                if (step != _updateSaid && step is not (UpdateStep.None or UpdateStep.Offered)) Tell(_newName.Text + ": " + UpdateText(step, r, _update.Loaded));
            }
            else if (_subPage == _updatePage) PopPage();   // it is gone again
            _updateSaid = step;
            TellUpdate();
            Wake();
        }

        /// <summary>What the first frame says under the version.</summary>
        string UpdateState()
        {
            if (_update.Release is Release r)
                return _update.Step == UpdateStep.Offered ? string.Format(Loc.S("Доступна версия {0}", "Version {0} is available"), r.Name) : UpdateText(_update.Step, r, _update.Loaded);
            if (_update.Asking) return Loc.S("Проверяю", "Checking");
            if (_update.Failed) return Loc.S("Не проверено, нет соединения", "Not checked, no connection");
            if (_update.Checked is not DateTime at) return Loc.S("Ещё не проверялось", "Not checked yet");
            if (at.Date != _update.Now().Date) return string.Format(Loc.S("Проверено {0}", "Checked on {0}"), at.ToString("d", Loc.Culture));
            return string.Format(_update.UpToDate ? Loc.S("Последняя версия, проверено в {0}", "Latest version, checked at {0}") : Loc.S("Проверено в {0}", "Checked at {0}"), at.ToString("t", Loc.Culture));
        }

        static string SizeText(string current, Release r) => string.Format(Loc.S("Сейчас {0}, скачать {1} МБ", "You have {0}, download {1} MB"), current, r.Megabytes);

        static string UpdateText(UpdateStep step, Release r, long loaded) => step switch
        {
            UpdateStep.Loading => string.Format(Loc.S("Скачиваю, {0} из {1} МБ", "Downloading, {0} of {1} MB"), UpdateService.Mb(loaded), r.Megabytes),
            UpdateStep.Installing => Loc.S("Устанавливаю, Hubby сейчас перезапустится", "Installing, Hubby will restart now"),
            UpdateStep.NotLoaded => Loc.S("Не скачалось. Проверьте соединение", "Download failed. Check your connection"),
            UpdateStep.NotInstalled => Loc.S("Не установилось", "Couldn’t install it"),
            _ => "",
        };

        // ---- the drop ----

        /// <summary>News of the program itself. It has no button of its own to go on at when the panel opens.</summary>
        sealed record UpdateNews(string Version, bool Done);

        /// <summary>Once for a version, and once after it was installed; never over a game or a film, and not beside other things that are shown.</summary>
        void TellUpdate()
        {
            if (!IsLoaded) return;   // the first look comes from WatchUpdates
            bool done = _update.JustUpdated, offer = _update.Step == UpdateStep.Offered && _update.Untold;
            if (!done && !offer) { _updateWait.Stop(); return; }
            if (_expanded || _dropOut || _dropBody || _colW.Value > HandleW + 1 || Covered())
            {
                if (offer && !done && _big == Big.Settings) { _update.Tell(); _updateWait.Stop(); }   // it is seen there
                else _updateWait.Start();
                return;
            }
            _updateWait.Stop();
            string version = done ? _update.Current : _update.Release.Name, what = done ? Loc.S("Обновлено", "Updated") : Loc.S("Доступно обновление", "Update available");
            if (done) _update.Greeted(); else _update.Tell();
            ShowNews(new News(new UpdateNews(version, done), done ? IconKind.Check : IconKind.Download, Program.AppName + " " + version, what, what, false, false, null));
            if (done && _update.Step == UpdateStep.Offered && _update.Untold) _updateWait.Start();
        }

        // ---- the dot on the gear ----

        readonly Ellipse _updateDot = new Ellipse
        {
            Width = LowDot, Height = LowDot, Fill = Theme.Accent, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(LowAt.X - LowDot / 2, LowAt.Y - LowDot / 2, 0, 0), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(),
        };
        double _dotSize;   // as drawn, 0…1

        /// <summary>Like the red dot on the devices button. It goes while the gear is the arrow that closes the panel.</summary>
        void PlaceUpdateDot(double arrow)
        {
            double size = HasUpdate ? 1 - Ui.Smooth(arrow * 1.6) : 0;
            if (size < 0.01) size = 0;
            if (size == _dotSize) return;
            _dotSize = size;
            _updateDot.Visibility = size > 0 ? Visibility.Visible : Visibility.Collapsed;
            var s = (ScaleTransform)_updateDot.RenderTransform;
            s.ScaleX = s.ScaleY = size;
            double r = (LowDot / 2 + LowGap) * size;
            _gearBase.Clip = size == 0 ? null : size == 1 ? LowCut
                : Geometry.Combine(new RectangleGeometry(new Rect(0, 0, Ring, Ring)), new EllipseGeometry(LowAt, r, r), GeometryCombineMode.Exclude, null);
        }
    }
}
