using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>The window of the settings: a column with the sections at the rounded side and the open section beside it. One click opens any section.
    /// Only the hidden apps are a screen of their own inside "Панель". Everything has the same size, so the window never moves while they change places.</summary>
    public sealed partial class OverlayWindow
    {
        // across: the edge of the panel, the column, the section, G to the edge of the screen. The round button stands under the section at either edge.
        const double SideW = 194, SectionX = PanelPadL + SideW + Dim.CardInside, SectionW = SettingsTotalW - SectionX - G;
        // the column: rows with a tile for the sign, captions over the groups
        const double SideRowH = 40, SideStep = 42, SideCaption = 38, SideRadius = 12, SideTile = 28, SideTileRadius = 8, SideTileAt = 8, SideSign = 16, SideDot = 8, SideEnd = 12;
        // one section leaves, then the other comes; nothing moves
        const int SectionOut = 90, SectionIn = 160;

        sealed class Section
        {
            public string Ru, En;
            public IconKind Sign;
            public FrameworkElement Page;
            public ABorder Row;
            public Border Tile;
            public TextBlock Word;
            public Lighting Light;
            public string Name => Loc.S(Ru, En);
        }

        readonly List<Section> _sections = new List<Section>();
        /// <summary>The section on show; the one the user opened last, where the settings open again; the last one that is not "Обновления", where "Позже" leads.</summary>
        Section _at, _last, _lastOther;
        /// <summary>The hidden apps are open, in place of the section they belong to.</summary>
        bool _inHidden;
        FrameworkElement _page => _inHidden ? _hiddenPage : _at?.Page;
        string PageName => _inHidden ? Loc.S("Скрытые приложения", "Hidden apps") : _at.Name;
        FrameworkElement _playerPage, _discordPage, _aiPage, _buttonsPage, _themePage, _placePage, _alertsPage, _langPage, _aboutPage, _hiddenPage;
        ABorder _back, _hiddenNav;
        Grid _side, _pages;
        ScrollViewer _sideView;
        TrackedText _settingsTitle;
        readonly List<TextBlock> _sideCaptions = new List<TextBlock>();
        readonly System.Windows.Shapes.Ellipse _sectionDot = new System.Windows.Shapes.Ellipse
        {
            Width = SideDot, Height = SideDot, Fill = Theme.Accent, IsHitTestVisible = false, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center,
        };

        void BuildSettings()
        {
            _sc = new Grid { Width = SettingsTotalW, Height = SettingsH, Opacity = 0, Visibility = Visibility.Collapsed, Background = Brushes.Transparent };
            Section Add(string ru, string en, IconKind sign, FrameworkElement page)
            {
                var s = new Section { Ru = ru, En = en, Sign = sign, Page = page };
                _sections.Add(s);
                return s;
            }
            Add("Обновления", "Updates", IconKind.Download, _updatePage = BuildUpdatePage());
            _last = _lastOther = Add("Плеер", "Player", IconKind.MusicNote, _playerPage = BuildPlayerPage());
            Add("Discord", "Discord", IconKind.Headphones, _discordPage = BuildDiscordPage());
            Add("Лимиты AI", "AI limits", IconKind.Gauge, _aiPage = BuildAiPage());
            Add("Панель", "Panel", IconKind.Squares, _buttonsPage = BuildButtonsPage());
            Add("Тема", "Theme", IconKind.HalfCircle, _themePage = BuildThemePage(new (string ru, string en, Func<bool> on, Action pick)[]
            {
                ("Как в Windows", "Match Windows", () => _settings.Theme == Theme.AsWindows, () => SetTheme(Theme.AsWindows)),
                ("Тёмная", "Dark", () => _settings.Theme == 0, () => SetTheme(0)),
                ("Светлая", "Light", () => _settings.Theme == 2, () => SetTheme(2)),
                ("Стекло", "Glass", () => _settings.Theme == 3, () => SetTheme(3)),
            }));
            Add("Расположение", "Position", IconKind.SideStrip, _placePage = BuildPlacePage());
            Add("Горячие клавиши", "Keyboard shortcuts", IconKind.Keyboard, _keysPage = BuildHotkeysPage());
            Add("Уведомления", "Notifications", IconKind.Bell, _alertsPage = BuildAlertsPage());
            Add("Язык и запуск", "Language & startup", IconKind.Globe, _langPage = BuildLanguagePage());
            Add("О программе", "About", IconKind.Info, _aboutPage = BuildAboutPage());

            _sc.Children.Add(BuildSide());
            var main = new Grid { Margin = new Thickness(SectionX, Dim.PanelTop, G, G) };
            Loc.Mirror(main);
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.Button) });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.PanelBody - Dim.PanelTop - Dim.Button) });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });   // what the height of the panel leaves
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.CardInside) });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Ring) });
            // two titles, so that one can leave while the other comes
            _title = PageTitle();
            _titleOff = PageTitle();
            _titleOff.Opacity = 0;
            Loc.Changed += () => _title.Text = PageName;
            main.Children.Add(new Grid { ClipToBounds = true, Children = { _title, _titleOff } });
            main.Children.Add(BuildBack());
            _pages = new Grid { ClipToBounds = true };
            foreach (var page in _sections.Select(s => s.Page).Append(_hiddenPage = BuildHidden()))
            {
                page.Visibility = Visibility.Collapsed;
                _pages.Children.Add(page);
            }
            Grid.SetRow(_pages, 2);
            main.Children.Add(_pages);
            _sc.Children.Add(main);
            _sc.Children.Add(BuildUpdateFeet());
            OpenSection(_playerPage, false);
            ShowUpdate();

            _root.Children.Add(_sc);
            // the gear sits in the panel's footer, so it must stay above the panel to get hover and clicks
            Panel.SetZIndex(_sc, 1);
            if (_gear != null) Panel.SetZIndex(_gear, 2);
        }

        // ------------------------------------------------------------------ the column

        FrameworkElement BuildSide()
        {
            _side = new Grid { Width = SideW, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(PanelPadL, Dim.PanelTop, 0, Dim.CardEdge) };
            Loc.Mirror(_side);
            _side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Dim.PanelBody - Dim.PanelTop) });
            _side.RowDefinitions.Add(new RowDefinition());
            _settingsTitle = PageTitle();
            _settingsTitle.Height = Dim.Button;
            _settingsTitle.VerticalAlignment = VerticalAlignment.Top;
            void Title() => _settingsTitle.Text = Loc.S("Настройки", "Settings");
            Title();
            Loc.Changed += Title;
            _side.Children.Add(_settingsTitle);

            var list = new StackPanel();
            foreach (var s in _sections)
            {
                if (s.Page == _buttonsPage) list.Children.Add(Caption("Внешний вид", "Appearance"));
                if (s.Page == _keysPage) list.Children.Add(Caption("Программа", "App"));
                BuildRow(s);
                if (s.Page != _aboutPage) list.Children.Add(s.Row);
            }
            // "О программе" stands apart at the very bottom. On a low screen the column scrolls, with a gap between the two
            var about = _sections[^1].Row;
            about.Margin = default;
            var all = new Grid { Background = Brushes.Transparent, Children = { list, about } };
            all.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            all.RowDefinitions.Add(new RowDefinition { MinHeight = Dim.FrameGap });
            all.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(about, 2);
            _sideView = Ui.Scroll(all);
            _sideView.SizeChanged += (_, e) => all.MinHeight = e.NewSize.Height;
            Grid.SetRow(_sideView, 1);
            _side.Children.Add(_sideView);
            return _side;
        }

        /// <summary>The name of a group: 8 over its first row, in line with the tiles.</summary>
        TextBlock Caption(string ru, string en)
        {
            var t = Loc.Bind(Ui.Styled("", Ui.Style.Footnote, Theme.Caption), ru, en);
            t.Margin = new Thickness(SideTileAt, SideCaption - Ui.LhFootnote - BlockBottom, SideTileAt, BlockBottom);
            _sideCaptions.Add(t);
            return t;
        }

        void BuildRow(Section s)
        {
            s.Tile = SignTile(s.Sign, SideTile, SideTileRadius, SideSign);
            s.Tile.Margin = new Thickness(SideTileAt, 0, Gap, 0);
            s.Word = Loc.Bind(RowTitle(""), s.Ru, s.En);
            s.Word.VerticalAlignment = VerticalAlignment.Center;
            var g = new Grid { Margin = new Thickness(0, 0, SideEnd, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(s.Tile);
            Grid.SetColumn(s.Word, 1);
            g.Children.Add(s.Word);
            if (s.Page == _updatePage)
            {
                _sectionDot.Margin = new Thickness(SideDot, 0, 0, 0);
                Grid.SetColumn(_sectionDot, 2);
                g.Children.Add(_sectionDot);
            }
            s.Row = new ABorder { Height = SideRowH, Margin = new Thickness(0, 0, 0, SideStep - SideRowH), CornerRadius = new CornerRadius(SideRadius), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = g };
            Ui.Click(s.Row, () => OpenSection(s.Page), Ui.Lights(s.Row, l => { s.Light = l; PaintRow(s); }));
            var a = Access.Of(s.Row);
            a.Radius = SideRadius;
            a.Name = () => s.Name + (s.Page == _updatePage && HasUpdate ? ", " + Loc.S("Доступно обновление", "Update available") : "") + (s == _at ? Loc.S(", выбрано", ", selected") : "");
            PaintRow(s);
        }

        /// <summary>The open section is filled like a row under the pointer, its tile a step lighter. The others light up as a frame does.</summary>
        void PaintRow(Section s)
        {
            s.Row.Background = s == _at ? Theme.CellHover : s.Light == Lighting.Rest ? Brushes.Transparent : s.Light == Lighting.Hover ? Theme.Cell : Theme.CellHover;
            s.Tile.Background = s == _at || s.Light == Lighting.Pressed ? Theme.Keycap : Theme.Chip;
        }

        static Border SignTile(IconKind sign, double size, double radius, double icon) => new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = Theme.Chip, VerticalAlignment = VerticalAlignment.Center,
            Child = new VectorIcon(sign, icon, Theme.Ink) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };

        // ------------------------------------------------------------------ one section after another

        /// <param name="used">The user chose it: the settings open on it next time. False when a new version opens "Обновления" by itself.</param>
        void OpenSection(FrameworkElement page, bool animate = true, bool used = true)
        {
            var to = _sections.First(s => s.Page == page);
            if (used) Remember(to);
            if (to != _at || _inHidden) Turn(to, false, animate);
        }

        /// <summary>The hidden apps in place of "Панель", and back.</summary>
        void OpenHidden(bool open, bool animate = true)
        {
            if (open == _inHidden || _at.Page != _buttonsPage) return;
            Turn(_at, open, animate);
            _cameFrom = open ? _hiddenRows.FirstOrDefault()?.Root : _hiddenNav;   // where the keyboard goes on
        }

        void Turn(Section to, bool hidden, bool animate)
        {
            StopRecording();   // leaving the shortcuts while they wait for keys
            var from = _page;
            (_at, _inHidden) = (to, hidden);
            var page = _page;
            int gen = ++_navGen;
            (_title, _titleOff) = (_titleOff, _title);
            _title.Text = PageName;
            _title.Margin = new Thickness(hidden ? Dim.Button + Gap : 0, 0, 0, 0);
            foreach (FrameworkElement p in _pages.Children)
            {
                // of a page before these two nothing is left, also when it was still fading
                bool drawn = p == page || animate && p == from;
                if (!drawn || !animate) Settle(p, p == page ? 1 : 0);
                else if (p.Visibility != Visibility.Visible) Settle(p, 0);
                p.Visibility = drawn ? Visibility.Visible : Visibility.Collapsed;
                p.IsHitTestVisible = p == page;
            }
            foreach (var s in _sections) PaintRow(s);
            _back.IsHitTestVisible = hidden;
            if (hidden) _back.Visibility = Visibility.Visible;
            EnterSection(animate);
            if (animate)
            {
                Fade(from, 0, SectionOut, 0, () => { if (gen == _navGen) from.Visibility = Visibility.Collapsed; });
                Fade(_titleOff, 0, SectionOut, 0);
                Fade(page, 1, SectionIn, SectionOut / 2);
                Fade(_title, 1, SectionIn, SectionOut / 2);
                if (hidden) Fade(_back, 1, SectionIn, SectionOut / 2);
                else Fade(_back, 0, SectionOut, 0, () => { if (!_inHidden) _back.Visibility = Visibility.Collapsed; });
            }
            else
            {
                Settle(_title, 1); Settle(_titleOff, 0); Settle(_back, hidden ? 1 : 0);
                if (!hidden) _back.Visibility = Visibility.Collapsed;
            }
            Wake();
        }

        /// <summary>The way back stands before the title and is as high as its row.</summary>
        FrameworkElement BuildBack()
        {
            var sign = new VectorIcon(IconKind.RowChevron, ChevBox, Theme.Ink)
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 1, 0),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(90),
            };
            sign.ClearValue(FlowDirectionProperty);   // it points against the text, so it is mirrored with it
            _back = new ABorder
            {
                Width = Dim.Button, Height = Dim.Button, CornerRadius = new CornerRadius(Dim.Button / 2), Background = Theme.Chip, Cursor = Cursors.Hand, Child = sign,
                HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0, IsHitTestVisible = false, Visibility = Visibility.Collapsed,
            };
            Ui.Click(_back, () => OpenHidden(false), Ui.Lights(_back, l => _back.Background = l == Lighting.Rest ? Theme.Chip : l == Lighting.Hover ? Theme.Keycap : Theme.Pressed(Theme.Keycap)));
            Loc.Name(_back, "Назад", "Back");
            Access.Of(_back).Round = Dim.Button;
            return _back;
        }

        void Remember(Section s)
        {
            _last = s;
            if (s.Page != _updatePage) _lastOther = s;
        }

        /// <summary>The open section as the settings and the computer have it now, from its top.</summary>
        void EnterSection(bool animate)
        {
            if (_inHidden) ResetHidden();
            else if (_page == _placePage) FillMonitors();
            else if (_page == _playerPage) FillBrowsers();
            OpenLanguages(false, false);
            ((_page as Border)?.Child as ScrollViewer)?.ScrollToTop();
            _changesView.ScrollToTop();
            ShowFeet(_page == _updatePage && HasUpdate, animate);
            if (_page == _updatePage) ShowUpdate();   // its list is asked for only when somebody looks at it
            foreach (var r in _resync) r();
        }

        /// <summary>The settings open: once on a new version, otherwise where the user was last.</summary>
        void OpenSettingsPage()
        {
            _sideView.ScrollToTop();
            ShowUpdate();
            bool offer = _update.OpensSettings;
            if (offer) _update.SettingsOpened();
            var to = offer ? _sections[0] : _last;
            if (to == _at && !_inHidden) EnterSection(false);
            else OpenSection(to.Page, false, used: false);
        }

        static void Fade(UIElement e, double to, int ms, int after, Action done = null)
        {
            var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
            a.KeyFrames.Add(new LinearDoubleKeyFrame(e.Opacity, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(after))));
            a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(after + ms)), BtnEase));
            if (done != null) a.Completed += (_, __) => done();
            e.BeginAnimation(OpacityProperty, a, HandoffBehavior.SnapshotAndReplace);
        }

        static void Settle(UIElement e, double opacity)
        {
            e.BeginAnimation(OpacityProperty, null);
            e.Opacity = opacity;
        }

        TrackedText _title, _titleOff;   // the title of the open section, and the one that leaves or waits; they swap
        int _navGen;   // so that a finished older animation does not hide the newer section
        static readonly KeySpline BtnEase = new KeySpline(0.23, 1, 0.32, 1);   // strong ease-out

        // ------------------------------------------------------------------ Discord

        FrameworkElement BuildDiscordPage()
        {
            StackPanel shown = new StackPanel(), voices = new StackPanel();
            AddToggle(shown, "Отображать Discord", "Show Discord", () => _settings.ShowDiscord, SetDiscordShown);
            AddToggle(voices, DiscordRow.Ru, DiscordRow.En, () => _settings.DiscordVoices, on => { _settings.DiscordVoices = on; UseDiscord(on); });
            return ScrollPage(Cell(shown), FrameSpace(), Cell(voices),
                SectionFooter("Громкость каждого участника голосового канала.\nПримите запрос Hubby в окне Discord", "A volume for everyone in your voice channel.\nAccept Hubby’s request in the Discord window"));
        }

        static Border ScrollPage(params UIElement[] parts)
        {
            var body = new StackPanel { Background = Brushes.Transparent };
            foreach (var p in parts) body.Children.Add(p);
            return new Border { Background = Theme.Page, Child = Ui.Scroll(body) };
        }

        static Border FrameSpace() => new Border { Height = Dim.FrameGap };

        // ------------------------------------------------------------------ the language and the start

        ABorder _langRow;
        Border _langFold;
        bool _langOpen;
        readonly RotateTransform _langTurn = new RotateTransform();
        static double LanguagesH => Loc.Languages.Length * (CellRowH + 1);

        FrameworkElement BuildLanguagePage()
        {
            var host = new StackPanel();
            AddToggle(host, "Запуск с Windows", "Start with Windows", () => _settings.Autostart, on => _settings.Autostart = on);
            Border over = Separator(), under = Separator();
            var sign = new VectorIcon(IconKind.RowChevron, ChevBox, Theme.Text)
            {
                Margin = new Thickness(Dim.Tight, 1, -ChevDown, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _langTurn,
            };
            _langRow = NavRow("Язык", "Language", () => Loc.NativeName, () => OpenLanguages(!_langOpen), Brushes.Transparent, on =>
            {
                double end = _langOpen ? 0 : CellRadius;
                _langRow.CornerRadius = new CornerRadius(0, 0, end, end);
                over.Opacity = under.Opacity = on ? 0 : 1;
            }, sign);
            var list = ChoiceList(Loc.Languages.Select(l => ((Func<string>)(() => l.name), (Func<bool>)(() => Loc.Lang == l.code), (Action)(() =>
            {
                SetLanguage(l.code);
                _cameFrom = _langRow;   // the keyboard goes back to the row
                OpenLanguages(false);
            }))).ToArray(), under);
            _langFold = new Border { Height = 0, ClipToBounds = true, Visibility = Visibility.Collapsed, Child = list };
            list.VerticalAlignment = VerticalAlignment.Top;
            host.Children.Add(over);
            host.Children.Add(_langRow);
            host.Children.Add(_langFold);
            return ScrollPage(Cell(host));
        }

        /// <summary>The languages unroll under their row; the row and the window stay where they are.</summary>
        void OpenLanguages(bool open, bool animate = true)
        {
            if (_langFold == null || open == _langOpen && animate) return;
            _langOpen = open;
            _langFold.IsHitTestVisible = open;   // while it folds nothing in it can be pressed
            int ms = !animate || Spring.Reduced ? 0 : 220;
            if (open) { _langFold.Visibility = Visibility.Visible; _langRow.CornerRadius = default; }
            void Go(IAnimatable what, DependencyProperty p, double to, Action done = null)
            {
                if (ms == 0) { what.BeginAnimation(p, null); ((DependencyObject)what).SetValue(p, to); done?.Invoke(); return; }
                var a = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.HoldEnd };
                a.KeyFrames.Add(new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), BtnEase));
                if (done != null) a.Completed += (_, __) => done();
                what.BeginAnimation(p, a, HandoffBehavior.SnapshotAndReplace);
            }
            Go(_langTurn, RotateTransform.AngleProperty, open ? 180 : 0);
            Go(_langFold, HeightProperty, open ? LanguagesH : 0, () =>
            {
                if (_langOpen) return;
                _langFold.Visibility = Visibility.Collapsed;
                _langRow.CornerRadius = new CornerRadius(0, 0, CellRadius, CellRadius);
            });
            Wake();
        }

        // ------------------------------------------------------------------ about the program

        const string Site = "https://github.com/" + UpdateService.Repository, Sponsor = "https://github.com/sponsors/dimasomewhere";
        const double AboutH = 80, AboutPicture = 48, HubTile = 36, HubRowH = HubTile + 2 * Dim.CardInside, LinkSign = 14, LinkLeast = 8, CopyPad = 14;
        internal Action<string> CopyText = text => Clipboard.SetDataObject(text, true);
        TextButton[] _links;
        WrapPanel _linkRow;
        TextButton _copyButton;
        TextBlock _aboutVersion;
        readonly DispatcherTimer _copied = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1.5) };

        string ThemeName() => _settings.Theme == Theme.AsWindows ? Loc.S("Как в Windows", "Match Windows") : _settings.Theme == 2 ? Loc.S("Светлая", "Light")
            : _settings.Theme == 3 ? Loc.S("Стекло", "Glass") : Loc.S("Тёмная", "Dark");

        /// <summary>What a report of a mistake needs, and nothing about the user: the two versions, the theme and the language.</summary>
        string AboutFacts()
        {
            var w = Environment.OSVersion.Version;
            return string.Join(Environment.NewLine, Program.AppName + " " + _update.Current, $"Windows {(w.Build >= 22000 ? 11 : 10)} ({w.ToString(3)})",
                Loc.S("Тема", "Theme") + ": " + ThemeName(), Loc.S("Язык", "Language") + ": " + Loc.NativeName.TrimEnd('\u200E'));
        }

        FrameworkElement BuildAboutPage()
        {
            // the program
            var name = Ui.T(Program.AppName, 20, Theme.Text, Ui.Strong);
            name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            name.LineHeight = 24;
            name.FlowDirection = FlowDirection.LeftToRight;
            name.HorizontalAlignment = HorizontalAlignment.Left;
            _aboutVersion = Ui.Styled("", Ui.Style.Footnote, Theme.Caption);
            var head = new Grid { Height = AboutH, Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
            var picture = Ui.Picture(AppPicture(), AboutPicture);
            picture.HorizontalAlignment = HorizontalAlignment.Left;
            head.Children.Add(picture);
            head.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(AboutPicture + Dim.CardInside, 0, 0, 0), Children = { name, _aboutVersion } });

            // GitHub
            var line = Separator();
            var tile = SignTile(IconKind.GitHub, HubTile, SideTileRadius + 2, 20);
            tile.Margin = new Thickness(0, 0, Gap, 0);
            var address = Ui.Styled(UpdateService.Repository, Ui.Style.Footnote, Theme.Text2);
            address.FlowDirection = FlowDirection.LeftToRight;
            address.HorizontalAlignment = HorizontalAlignment.Left;
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Styled("GitHub", Ui.Style.Block, Theme.Text), address } };
            var at = new Grid { Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
            at.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            at.ColumnDefinitions.Add(new ColumnDefinition());
            at.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var away = Outside();
            Grid.SetColumn(words, 1);
            Grid.SetColumn(away, 2);
            foreach (var el in new UIElement[] { tile, words, away }) at.Children.Add(el);
            var hub = new ABorder { Height = HubRowH, Background = Brushes.Transparent, CornerRadius = new CornerRadius(CellRadius, CellRadius, 0, 0), Cursor = Cursors.Hand, Child = at };
            Ui.Click(hub, () => OpenWeb(Site), Ui.Lights(hub, l =>
            {
                hub.Background = l == Lighting.Rest ? Brushes.Transparent : l == Lighting.Hover ? Theme.CellHover : Theme.Pressed(Theme.CellHover);
                tile.Background = l == Lighting.Rest ? Theme.Chip : Theme.Keycap;
                line.Opacity = l == Lighting.Rest ? 1 : 0;
            }));
            Access.Of(hub).Radius = CellRadius;
            Access.Of(hub).Name = () => "GitHub, " + UpdateService.Repository;
            var pages = new (string Ru, string En, IconKind Sign, string Path)[]
            {
                ("Проблемы", "Issues", IconKind.Issue, "/issues"), ("Обсуждения", "Discussions", IconKind.Bubble, "/discussions"), ("Выпуски", "Releases", IconKind.Tag, "/releases"),
            };
            _links = pages.Select(p => new TextButton(false, () => OpenWeb(Site + p.Path), p.Sign, LinkSign)).ToArray();
            // every button has the gap after it and under it, so the row is that much wider and lower than its place
            _linkRow = new WrapPanel { Margin = new Thickness(CellPadX, Dim.CardInside, CellPadX - Dim.FrameGap, Dim.CardInside - Dim.FrameGap) };
            foreach (var b in _links) { b.Margin = new Thickness(0, 0, Dim.FrameGap, Dim.FrameGap); _linkRow.Children.Add(b); }

            // the documents
            var papers = new StackPanel();
            void Paper(string ru, string en, string value, Func<string> file) => AddNav(papers, ru, en, () => value, () => OpenWeb(Site + "/blob/main/" + file()), Outside());
            Paper("Условия использования", "Terms of use", "", () => Loc.Lang == "ru" ? "TERMS.ru.md" : "TERMS.md");
            Paper("Политика конфиденциальности", "Privacy policy", "", () => Loc.Lang == "ru" ? "PRIVACY.ru.md" : "PRIVACY.md");
            Paper("Лицензия", "License", "GPL-3.0", () => "LICENSE");

            var sponsor = new StackPanel();
            AddNav(sponsor, "Стать спонсором", "Become a sponsor", () => "", () => OpenWeb(Sponsor), Outside(), IconKind.Heart);

            // the facts for a report
            // a little narrower than the others: the long name beside it stays whole
            _copyButton = new TextButton(false, CopyFacts) { Margin = new Thickness(Gap, 0, 0, 0), Padding = new Thickness(CopyPad, 0, CopyPad, 0) };
            var told = Loc.Bind(Ui.Styled("", Ui.Style.Body, Theme.Text), "Сведения для сообщения об ошибке", "Details for a bug report");
            var what = Loc.Bind(Ui.Styled("", Ui.Style.Footnote, Theme.Text2), "Версии Hubby и Windows, тема и язык", "Hubby and Windows versions, theme, language");
            var facts = new Grid { Height = UpdateH, Margin = new Thickness(CellPadX, 0, CellPadX, 0) };
            facts.ColumnDefinitions.Add(new ColumnDefinition());
            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            facts.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { told, what } });
            Grid.SetColumn(_copyButton, 1);
            facts.Children.Add(_copyButton);
            Access.Of(_copyButton).Name = () => _copyButton.Word + ", " + told.Text;
            _copied.Tick += (_, __) => { _copied.Stop(); _copyButton.Word = Loc.S("Скопировать", "Copy"); };
            Closed += (_, __) => _copied.Stop();

            void Words()
            {
                _aboutVersion.Text = string.Format(Loc.S("Версия {0}", "Version {0}"), _update.Current);
                for (int i = 0; i < _links.Length; i++) _links[i].Word = Loc.S(pages[i].Ru, pages[i].En);
                LayLinks();
                _copied.Stop();
                // as wide as the longer of its two words, so that nothing moves when they change
                _copyButton.MinWidth = 0;
                _copyButton.Word = Loc.S("Скопировано", "Copied");
                double wide = _copyButton.Bare;
                _copyButton.Word = Loc.S("Скопировать", "Copy");
                _copyButton.MinWidth = Math.Ceiling(Math.Max(wide, _copyButton.Bare)) + 2 * CopyPad;
            }
            Words();
            Loc.Changed += Words;
            _resync.Add(() => _aboutVersion.Text = string.Format(Loc.S("Версия {0}", "Version {0}"), _update.Current));

            return ScrollPage(
                Cell(head), FrameSpace(),
                Cell(new StackPanel { Children = { hub, line, _linkRow } }),
                Loc.Bind(BlockTitle("", _linkRow), "Документы", "Documents"),
                Cell(papers), SectionFooter("Hubby не собирает данные", "Hubby collects no data"),
                new Border { Height = Dim.CardInside }, Cell(sponsor), FrameSpace(), Cell(facts));
        }

        /// <summary>The three buttons fill the frame from side to side, each with the same room beside its words. In a language that leaves too little of it they go on in a second line.</summary>
        void LayLinks()
        {
            double all = SectionW - 2 * CellPadX - (_links.Length - 1) * Dim.FrameGap;
            var bare = _links.Select(b => b.Bare).ToArray();
            double pad = (all - bare.Sum()) / (2 * _links.Length), left = all;
            for (int i = 0; i < _links.Length; i++)
            {
                bool fits = pad >= LinkLeast;
                double w = !fits ? Math.Ceiling(bare[i]) + 2 * Dim.TextButtonPad : i == _links.Length - 1 ? left : Math.Round(bare[i] + 2 * pad);
                _links[i].Padding = default;
                _links[i].Width = w;
                left -= w;
            }
        }

        void CopyFacts()
        {
            try { CopyText(AboutFacts()); }
            catch (Exception ex) { Log.Error("About.Copy", ex); return; }   // another program holds the clipboard
            _copyButton.Word = Loc.S("Скопировано", "Copied");
            Tell(_copyButton.Word);
            _copied.Stop();
            _copied.Start();
        }

        /// <summary>The sign at the end of a row that opens a page in the browser.</summary>
        static VectorIcon Outside()
        {
            var sign = new VectorIcon(IconKind.ArrowOut, ChevBox, Theme.Text) { Margin = new Thickness(Dim.Tight, 1, -ChevDown, 0), VerticalAlignment = VerticalAlignment.Center };
            sign.ClearValue(FlowDirectionProperty);   // it points out of the row, so it is mirrored with it
            return sign;
        }

        static ImageSource AppPicture()
        {
            using var file = typeof(Program).Assembly.GetManifestResourceStream("app.ico");
            var all = new IconBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.OrderBy(f => f.PixelWidth).ToList();
            return all.FirstOrDefault(f => f.PixelWidth >= 2 * AboutPicture) ?? all[^1];
        }
    }
}
