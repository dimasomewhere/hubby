using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EdgeMixer
{
    /// <summary>The VPN button above the mixer: a click connects or disconnects, its card tells the state and lets choose
    /// between INCY and Happ, and between the servers of INCY. Without one of them on the computer there is no button.</summary>
    public sealed partial class OverlayWindow
    {
        const double VpnHeadTop = 19, VpnHeadH = Ui.LhBody + Ui.LhFootnote;   // the capitals of the name are CardEdge under the end of the card
        const double VpnRows = 62, VpnRowH = 40;                               // and those of the first row as far under the state
        const double VpnServerH = DeviceRowH, VpnMsW = 52;                     // a server, the room for its delay

        readonly VpnService _vpn;
        readonly RingBase _vpnBase = new RingBase();
        readonly Ellipse _vpnRing = new Ellipse { Width = Ring, Height = Ring, StrokeThickness = Dim.RingStroke, Stroke = Theme.ToggleOn, IsHitTestVisible = false, Opacity = 0 };
        readonly VectorIcon _vpnOffIcon = new VectorIcon(IconKind.Shield, 22, Theme.Ink) { IsHitTestVisible = false },
                            _vpnOnIcon = new VectorIcon(IconKind.ShieldOn, 22, Theme.Ink) { IsHitTestVisible = false, Opacity = 0 };
        readonly Tween _vpnLit = new Tween(0);
        AGrid _vpnBtn, _vpnHead;
        readonly Grid _vpnCard = new Grid { Width = CardW, Background = Brushes.Transparent, Opacity = 0, Visibility = Visibility.Collapsed };
        TextBlock _vpnTitle, _vpnState;
        Toggle _vpnSwitch;
        readonly StackPanel _vpnList = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, VpnRows, 0, 0) };
        readonly List<(VpnClient client, AGrid row, VectorIcon check)> _vpnRows = new List<(VpnClient, AGrid, VectorIcon)>();

        // the servers of INCY roll out under its row
        bool _serversOpen;
        StackPanel _serverFold;
        TextBlock _serverNow, _serverNone;
        VectorIcon _serverChev;
        Toggle _favorites;
        AGrid _favoritesRow;
        ScrollViewer _serverScroll;
        readonly StackPanel _serverList = new StackPanel();
        readonly List<(AGrid row, Marquee name)> _serverNames = new List<(AGrid, Marquee)>();
        readonly List<(VpnServer server, AGrid row, TextBlock ms)> _serverRows = new List<(VpnServer, AGrid, TextBlock)>();
        (string shown, string current, string tongue) _serversFor;

        bool HasServers => _vpn.Servers.Count > 0 && _vpn.Clients.Any(c => c.Id == "incy");
        bool VpnListed => _vpn.Clients.Count > 1 || HasServers;
        List<VpnServer> ServersListed => _vpn.Servers.Where(s => s.Favorite || !_settings.VpnFavorites).ToList();

        /// <summary>What the column has now. The switches count once the panel with the settings is closed.</summary>
        bool _playerShown = true, _vpnShown;

        /// <summary>A very low screen has no room for it under the volumes that always stay.</summary>
        bool VpnShown => _settings.ShowVpn && _vpn.Clients.Count > 0 && WinH >= LeastH;

        /// <summary>On, or on its way there.</summary>
        bool VpnOn => _vpn.Wanted ?? _vpn.On != null;

        /// <summary>Connects next time: the one chosen, or the first there is.</summary>
        VpnClient VpnChosen => _vpn.Clients.FirstOrDefault(c => c.Id == _settings.VpnClient) ?? _vpn.On ?? _vpn.Clients.FirstOrDefault();

        /// <summary>One program without servers needs no list.</summary>
        double VpnClosedH => VpnListed ? VpnRows + _vpn.Clients.Count * (VpnRowH + 1) - 1 + 10 : VpnHeadTop + VpnHeadH + 20;
        double VpnH => VpnClosedH + (_serversOpen ? 1 + VpnRowH + ServersH : 0);

        /// <summary>As many servers as fit beside the column; the last one fades if the list goes on.</summary>
        double ServersH
        {
            get
            {
                double all = Math.Max(1, _serverRows.Count) * VpnServerH, room = Math.Min(_colH.Target, WinH - 20) - LiquidShape.Merge - VpnClosedH - 1 - VpnRowH;
                return all <= room ? all : Math.Max(2, Math.Floor(room / VpnServerH)) * VpnServerH;
            }
        }

        string VpnText() => _vpn.Wanted == true ? Loc.S("Подключается…", "Connecting…")
            : _vpn.Wanted == false ? Loc.S("Отключается…", "Disconnecting…")
            : _vpn.On != null ? Loc.S("Подключено", "Connected") + (Loc.Rtl ? "، " : ", ") + _vpn.On.Name
            : Loc.S("Отключено", "Disconnected");

        void BuildVpn()
        {
            _vpnBtn = new AGrid { Width = Ring, Height = Ring, Cursor = Cursors.Hand, Background = Brushes.Transparent, Opacity = 0, Children = { _vpnBase, _vpnRing, _vpnOffIcon, _vpnOnIcon } };
            Ui.Click(_vpnBtn, SwitchVpn);
            var a = Access.Of(_vpnBtn);
            a.Round = Ring;
            a.Name = () => "VPN: " + VpnText();
            a.On = () => VpnOn;
            _root.Children.Add(_vpnBtn);

            _vpnTitle = Ui.Styled("VPN", Ui.Style.Section, Theme.Text);
            _vpnState = Ui.Styled("", Ui.Style.Footnote, Theme.Text2);
            _vpnState.TextTrimming = TextTrimming.CharacterEllipsis;
            _vpnSwitch = new Toggle(false, 32, 19) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var words = new StackPanel { Margin = new Thickness(0, 0, _vpnSwitch.Width + Gap, 0), Children = { _vpnTitle, _vpnState } };
            _vpnHead = new AGrid { Height = VpnHeadH, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent, Margin = new Thickness(CardPadL, VpnHeadTop, CardPadR, 0), Children = { words, _vpnSwitch } };
            Ui.Click(_vpnHead, SwitchVpn, _vpnSwitch.Press);
            Access.Of(_vpnHead).Name = () => "VPN: " + VpnText();
            Access.Of(_vpnHead).On = () => VpnOn;
            Loc.Mirror(_vpnHead);
            _vpnCard.Children.Add(_vpnHead);
            BuildServers();
            _vpnCard.Children.Add(_vpnList);
            _root.Children.Add(_vpnCard);
            Loc.Changed += () => ShowVpn(false);
            _vpn.Changed += () => { ShowVpn(true); if (_expanded) SyncItems(); Wake(); };
            ShowVpn(false);
        }

        void SwitchVpn() => _vpn.Switch(VpnChosen, ServersListed.Append(_vpn.Server));

        void ChooseVpn(VpnClient client)
        {
            bool chosen = client == VpnChosen;
            if (client.Id == "incy" && HasServers) OpenServers(!chosen || !_serversOpen);
            _settings.VpnClient = client.Id;
            Persist();
            ShowVpn(true);
        }

        void ShowVpn(bool animate)
        {
            if (_rowsFor != (string.Join(",", VpnListed ? _vpn.Clients.Select(c => c.Id) : Array.Empty<string>()), HasServers)) BuildVpnRows();
            if (_serversOpen && !HasServers) _serversOpen = false;
            ShowServers();
            _vpnState.Text = VpnText();
            _vpnSwitch.Set(VpnOn, animate && _vpnCard.IsVisible);
            foreach (var (client, _, check) in _vpnRows) check.Opacity = client == VpnChosen ? 1 : 0;
            if (!animate) _vpnLit.Snap(VpnOn ? 1 : 0);
            else if (_vpnLit.Target != (VpnOn ? 1 : 0)) _vpnLit.Go(VpnOn ? 1 : 0, 220, always: true);
            SizeVpn();
            Wake();
        }

        void SizeVpn()
        {
            if (_vpnCard.Height != VpnH) _vpnCard.Height = VpnH;
            if (_serverScroll.Height != ServersH) _serverScroll.Height = ServersH;
        }

        (string, bool) _rowsFor;

        /// <summary>What rolls out: the switch between the favourites and all, the servers with their delay, a line before the next program.</summary>
        void BuildServers()
        {
            _favorites = new Toggle(_settings.VpnFavorites, 32, 19) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var text = Loc.Bind(RowTitle(""), "Только избранные", "Favorites only");
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(0, 0, _favorites.Width + Gap, 0);
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            _favoritesRow = new AGrid { Height = VpnRowH, Background = Brushes.Transparent, Margin = new Thickness(CardPadL, 0, CardPadR, 0), Children = { text, _favorites } };
            Ui.Click(_favoritesRow, () =>
            {
                _settings.VpnFavorites = !_settings.VpnFavorites;
                Persist();
                _favorites.Set(_settings.VpnFavorites, true);
                ShowVpn(true);
                _serverScroll.ScrollToTop();
                _vpn.Test(ServersListed);
            }, _favorites.Press);
            Loc.Name(_favoritesRow, "Только избранные", "Favorites only");
            Access.Of(_favoritesRow).On = () => _settings.VpnFavorites;
            Loc.Mirror(_favoritesRow);

            _serverNone = Loc.Bind(Ui.Styled("", Ui.Style.Footnote, Theme.Text2), "Отметьте серверы в INCY", "Mark servers in INCY");
            _serverNone.Height = VpnServerH;
            _serverNone.Padding = new Thickness(0, (VpnServerH - Ui.LhFootnote) / 2, 0, 0);
            _serverNone.Margin = new Thickness(CardPadL, 0, CardPadR, 0);
            Loc.Mirror(_serverNone);

            _serverScroll = Ui.Scroll(_serverList);
            _serverScroll.ScrollChanged += (_, __) => FadeServers();
            _serverFold = new StackPanel { Children = { _favoritesRow, _serverScroll }, Visibility = Visibility.Collapsed };
        }

        /// <summary>The list fades where it goes on, a name is not cut in two by the edge.</summary>
        void FadeServers()
        {
            double h = _serverScroll.ActualHeight, fade = VpnServerH;
            if (h <= 0) return;
            double above = Math.Min(fade, _serverScroll.VerticalOffset), below = Math.Min(fade, _serverScroll.ScrollableHeight - _serverScroll.VerticalOffset);
            _serverScroll.OpacityMask = above + below < 0.5 ? null : new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(above > 0.5 ? Colors.Transparent : Colors.Black, 0), new GradientStop(Colors.Black, above / h),
                new GradientStop(Colors.Black, 1 - below / h), new GradientStop(below > 0.5 ? Colors.Transparent : Colors.Black, 1),
            }, 90);
        }

        void OpenServers(bool open)
        {
            if (_serversOpen == open) return;
            _serversOpen = open;
            if (open)
            {
                _serverScroll.ScrollToTop();
                Ui.FadeIn(_serverFold);
                _vpn.Test(ServersListed);
            }
            ShowVpn(true);
        }

        void ShowServers()
        {
            var listed = HasServers ? ServersListed : new List<VpnServer>();
            var now = _vpn.Server;
            var shown = (string.Join("\n", listed.Select(s => s.Id + s.Name)), now?.Id, Loc.S("мс", "ms") + Loc.Rtl);
            if (shown != _serversFor || _serverList.Children.Count == 0)
            {
                _serversFor = shown;
                _serverRows.Clear();
                _serverNames.Clear();
                _serverList.Children.Clear();
                foreach (var server in listed) _serverList.Children.Add(ServerRow(server, server == now));
                if (listed.Count == 0) _serverList.Children.Add(_serverNone);
            }
            foreach (var (server, _, ms) in _serverRows) ms.Text = Delay(server);
            if (_serverNow != null) _serverNow.Text = now?.Name ?? "";
            if (_serverChev != null) ((RotateTransform)_serverChev.RenderTransform).Angle = _serversOpen ? 180 : 0;
            _serverFold.Visibility = _serversOpen ? Visibility.Visible : Visibility.Collapsed;
        }

        string Delay(VpnServer server) => !_vpn.Measured(server, out int? ms) ? "" : ms == null ? "—" : ms + " " + Loc.S("мс", "ms");

        Border ServerRow(VpnServer server, bool now)
        {
            TextBlock Line() => Ui.CenterIn(Ui.Styled(server.Name, Ui.Style.Body, now ? Theme.Text : Theme.TabIdle));
            var full = Line();
            full.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // as wide as its text, so the check stands right beside it; a name is read from its own beginning in every language
            double room = NameW - VpnMsW - Dim.Tight - (now ? 14 + Dim.Tight : 0);
            var name = new Marquee(Line, Math.Min(Math.Ceiling(full.DesiredSize.Width), room), VpnServerH) { FlowDirection = FlowDirection.LeftToRight };
            var words = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Children = { name } };
            if (now) words.Children.Add(new VectorIcon(IconKind.Check, 14, Theme.Ink) { Margin = new Thickness(Dim.Tight, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            var ms = Ui.Styled("", Ui.Style.Footnote, Theme.Text2);
            ms.HorizontalAlignment = HorizontalAlignment.Right;
            ms.VerticalAlignment = VerticalAlignment.Center;
            ms.FlowDirection = FlowDirection.LeftToRight;
            var inner = new Grid { Margin = new Thickness(CardPadL, 0, CardPadR, 0), Children = { words, ms }, FlowDirection = Loc.Direction };
            var row = new AGrid { Height = VpnServerH, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(-MenuLit, 0, -MenuLit, 0), Children = { inner } };
            var cell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(MenuRadius), Margin = new Thickness(MenuLit, 0, MenuLit, 0), Child = row };
            Ui.Click(row, () => UseServer(server));
            Access.Of(row).Name = () => server.Name + (ms.Text.Length > 0 ? ", " + ms.Text : "");
            Access.Of(row).On = () => now;
            LightRow(row, cell);
            row.MouseEnter += (_, __) => name.Hot = true;
            row.MouseLeave += (_, __) => name.Hot = false;
            _serverNames.Add((row, name));
            _serverRows.Add((server, row, ms));
            return cell;
        }

        void UseServer(VpnServer server)
        {
            var incy = _vpn.Clients.FirstOrDefault(c => c.Id == "incy");
            if (incy == null || _vpn.Wanted != null) return;
            _settings.VpnClient = incy.Id;
            Persist();
            _vpn.Use(server);
            ShowVpn(true);
        }

        void BuildVpnRows()
        {
            _rowsFor = (string.Join(",", VpnListed ? _vpn.Clients.Select(c => c.Id) : Array.Empty<string>()), HasServers);
            (_serverNow, _serverChev) = (null, null);
            _vpnRows.Clear();
            _vpnList.Children.Clear();
            Border above = null;
            var rows = VpnListed ? _vpn.Clients : new List<VpnClient>();
            foreach (var client in rows)
            {
                var text = RowTitle(client.Name);
                text.VerticalAlignment = VerticalAlignment.Center;
                var check = new VectorIcon(IconKind.Check, 14, Theme.Ink) { Margin = new Thickness(Dim.Tight, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                var inner = new Grid { Margin = new Thickness(CardPadL, 0, CardPadR, 0) };   // 24 px are at the rounded end of the card, on either edge of the screen
                foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) inner.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
                void Put(UIElement el, int column) { Grid.SetColumn(el, column); inner.Children.Add(el); }
                Put(text, 0);
                Put(check, 1);
                bool servers = client.Id == "incy" && HasServers;
                if (servers)
                {
                    _serverNow = Ui.Styled("", Ui.Style.Body, Theme.Text2);
                    _serverNow.TextTrimming = TextTrimming.CharacterEllipsis;
                    _serverNow.FlowDirection = FlowDirection.LeftToRight;
                    _serverNow.HorizontalAlignment = HorizontalAlignment.Right;
                    _serverNow.VerticalAlignment = VerticalAlignment.Center;
                    _serverNow.Margin = new Thickness(Gap, 0, 0, 0);
                    _serverChev = new VectorIcon(IconKind.ChevronDown, 14, Theme.Text3) { Margin = new Thickness(Dim.Tight, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform() };
                    Put(_serverNow, 2);
                    Put(_serverChev, 3);
                }
                Loc.Mirror(inner);
                var row = new AGrid
                {
                    Height = VpnRowH, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(-MenuLit, 0, -MenuLit, 0),
                    Children = { inner },
                };
                var cell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(MenuRadius), Margin = new Thickness(MenuLit, 0, MenuLit, 0), Child = row };
                Ui.Click(row, () => ChooseVpn(client));
                Access.Of(row).Name = () => client.Name + (servers && _vpn.Server is VpnServer s ? ", " + s.Name : "");
                Access.Of(row).On = () => client == VpnChosen;
                _vpnList.Children.Add(cell);
                Border below = null;
                Border Line() { var line = Separator(); line.Margin = new Thickness(CardPadL, 0, CardPadR, 0); return line; }
                bool last = client == rows[^1];
                if (!last) _vpnList.Children.Add(below = Line());
                LightRow(row, cell, above, below);
                if (servers)
                {
                    // one line above the servers and one under them, if a program follows
                    while (_serverFold.Children.Count > 2) _serverFold.Children.RemoveAt(_serverFold.Children[0] == _favoritesRow ? 2 : 0);
                    (_serverFold.Parent as Panel)?.Children.Remove(_serverFold);
                    var line = Line();
                    if (last) _serverFold.Children.Insert(0, line);
                    else { _serverFold.Children.Add(line); below = line; }
                    _vpnList.Children.Add(_serverFold);
                }
                above = below;
                _vpnRows.Add((client, row, check));
            }
        }

        bool StepVpn(double dt)
        {
            bool moving = _vpnLit.Step(dt);
            foreach (var (row, name) in _serverNames) moving |= name.Step(dt, _keys && _focus == row);
            _vpnRing.Opacity = _vpnOnIcon.Opacity = _vpnLit.Value;
            _vpnOffIcon.Opacity = 1 - _vpnLit.Value;
            _vpnBase.Track.Stroke = _vpnBtn.IsMouseOver || _extra == Extra.Vpn ? Theme.Text3 : Theme.Track;
            return moving;
        }
    }
}
