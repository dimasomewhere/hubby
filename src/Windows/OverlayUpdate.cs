using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>A newer version: a drop at the edge once, a blue dot on the gear and a frame at the top of the settings until it is installed.</summary>
    public sealed partial class OverlayWindow
    {
        const double UpdateH = 63, UpdateBarW = 120, UpdateBarH = 4;

        UpdateService _update;
        /// <summary>The new version is installed after this one has closed.</summary>
        public event Action Quit;

        StackPanel _updateTop;   // the frame and the room under it
        TextBlock _updateName, _updateWhat, _updateGo, _updateFoot;
        ABorder _updateButton;
        Grid _updateBar;
        Border _updateFill;
        static readonly TimeSpan FirstLook = TimeSpan.FromSeconds(3);
        readonly DispatcherTimer _updateTimer = new DispatcherTimer { Interval = FirstLook };
        /// <summary>The drop waits: a game is on the screen or the panel is open.</summary>
        readonly DispatcherTimer _updateWait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        internal bool? _testCovered;

        bool HasUpdate => _update.Step != UpdateStep.None;
        double UpdateRoom => HasUpdate ? UpdateH + Dim.FrameGap : 0;

        sealed class NoNetwork : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => throw new HttpRequestException("no network in the checks");
        }

        /// <summary>The checks and pictures never ask GitHub, and keep what they write in a folder of their own.</summary>
        static UpdateService TestUpdates(HttpMessageHandler network, string folder, Version current = null) =>
            new UpdateService(folder, System.IO.Path.Combine(folder, "load"), network ?? new NoNetwork(), current ?? new Version(0, 1, 6, 5)) { Launch = _ => false, Pause = TimeSpan.Zero };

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

        // ---- the frame in the settings ----

        /// <summary>The first frame of the settings, only while there is something to install.</summary>
        StackPanel BuildUpdate()
        {
            _updateName = Ui.Styled("", Ui.Style.Section, Theme.Text);
            _updateName.FlowDirection = FlowDirection.LeftToRight;
            _updateName.HorizontalAlignment = HorizontalAlignment.Left;
            _updateWhat = Ui.Styled("", Ui.Style.Footnote, Theme.Text2);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _updateName, _updateWhat } };
            _updateGo = Ui.CenterIn(Ui.Styled("", Ui.Style.Body, Theme.BtnFg));
            _updateButton = new ABorder
            {
                Height = Dim.Button, CornerRadius = new CornerRadius(Dim.Button / 2), Padding = new Thickness(14, 0, 14, 0), Background = Theme.BtnBg,
                Margin = new Thickness(Dim.CardInside, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, Child = _updateGo,
            };
            _updateButton.MouseEnter += (_, __) => _updateButton.Background = Theme.BtnHover;
            _updateButton.MouseLeave += (_, __) => _updateButton.Background = Theme.BtnBg;
            Ui.Click(_updateButton, () => _ = _update.Install());
            Access.Of(_updateButton).Name = () => _updateGo.Text + ", " + _updateName.Text;
            Access.Of(_updateButton).Radius = Dim.Button / 2;
            _updateFill = new Border { Height = UpdateBarH, CornerRadius = new CornerRadius(UpdateBarH / 2), Background = Theme.Ink, HorizontalAlignment = HorizontalAlignment.Left };
            _updateBar = new Grid
            {
                Width = UpdateBarW, Height = UpdateBarH, Margin = new Thickness(Dim.CardInside, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Children = { new Border { CornerRadius = new CornerRadius(UpdateBarH / 2), Background = Theme.Rail }, _updateFill },
            };
            var inner = new Grid { Height = UpdateH, Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inner.Children.Add(words);
            foreach (var part in new FrameworkElement[] { _updateButton, _updateBar }) { Grid.SetColumn(part, 1); inner.Children.Add(part); }
            _updateTop = new StackPanel { Visibility = Visibility.Collapsed, Children = { Cell(inner), new Border { Height = Dim.FrameGap } } };
            return _updateTop;
        }

        /// <summary>The switch at the end of the settings and, under it, which version this is and when it asked.</summary>
        TextBlock BuildUpdateFoot()
        {
            _updateFoot = Ui.Styled("", Ui.Style.Footnote, Theme.Text2);
            _updateFoot.Margin = new Thickness(CellPadX, FooterTop, CellPadX, FooterBottom);
            Loc.Changed += ShowUpdate;
            return _updateFoot;
        }

        void SwitchUpdates(bool on)
        {
            _settings.CheckUpdates = _update.On = on;
            ShowUpdate();
            if (on) _ = _update.Check();
        }

        UpdateStep _updateSaid;

        void ShowUpdate()
        {
            if (_updateTop == null || _updateFoot == null) return;
            var step = _update.Step;
            _updateFoot.Text = VersionText(_update.Current);
            _updateTop.Visibility = HasUpdate ? Visibility.Visible : Visibility.Collapsed;
            if (_update.Release is Release r)
            {
                _updateName.Text = Program.AppName + " " + r.Name;
                _updateWhat.Text = UpdateText(step, r, _update.Loaded);
                _updateGo.Text = step == UpdateStep.Offered ? Loc.S("Обновить", "Update") : Loc.S("Повторить", "Try again");
                _updateButton.Visibility = step is UpdateStep.Offered or UpdateStep.NotLoaded or UpdateStep.NotInstalled ? Visibility.Visible : Visibility.Collapsed;
                _updateBar.Visibility = step == UpdateStep.Loading ? Visibility.Visible : Visibility.Collapsed;
                double part = Math.Clamp((double)_update.Loaded / r.Size, 0, 1);
                _updateFill.Width = part == 0 ? 0 : Math.Max(UpdateBarH, UpdateBarW * part);
                if (step != _updateSaid && step is not (UpdateStep.None or UpdateStep.Offered)) Tell(_updateName.Text + ": " + _updateWhat.Text);
            }
            _updateSaid = step;
            TellUpdate();
            Wake();
        }

        static string UpdateText(UpdateStep step, Release r, long loaded) => step switch
        {
            UpdateStep.Loading => string.Format(Loc.S("Скачиваю, {0} из {1} МБ", "Downloading, {0} of {1} MB"), UpdateService.Mb(loaded), r.Megabytes),
            UpdateStep.Installing => Loc.S("Устанавливаю, Hubby сейчас перезапустится", "Installing, Hubby will restart now"),
            UpdateStep.NotLoaded => Loc.S("Не скачалось. Проверьте соединение", "Download failed. Check your connection"),
            UpdateStep.NotInstalled => Loc.S("Не установилось", "Couldn’t install it"),
            _ => string.Format(Loc.S("Доступно обновление, {0} МБ", "Update available, {0} MB"), r.Megabytes),
        };

        static string VersionText(string version) => string.Format(Loc.S("Версия {0}", "Version {0}"), version);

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
