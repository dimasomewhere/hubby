using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeMixer
{
    public sealed partial class OverlayWindow
    {
        /// <summary>One section has left and the other has come, in real time.</summary>
        const int SectionMs = SectionOut + SectionIn + 150;

        static ScrollViewer ScrollOf(FrameworkElement page) => (ScrollViewer)((Border)page).Child;
        List<ABorder> LanguageRows => ((StackPanel)_langFold.Child).Children.OfType<ABorder>().ToList();

        /// <summary>--snapshot …\sections-test: these checks alone; the report is report.txt in the folder.</summary>
        async Task SectionsTest(string dir)
        {
            var log = new List<string>(); var at = new Point(-100, -100);
            void Check(string name, bool ok) => log.Add((ok ? "ok   " : "FAIL ") + name);
            _awake = true; Spring.Reduced = false; Ptr.Test = el => _root.TranslatePoint(at, el);
            void Run(int frames) { for (int i = 0; i < frames; i++) Frame(1 / 60.0); }
            void Click(Point p)
            {
                at = p; _root.UpdateLayout();
                foreach (var what in new[] { Mouse.MouseDownEvent, Mouse.MouseUpEvent })
                    (Ptr.Held ?? _root.InputHitTest(p) as UIElement)?.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = what });
                Run(5);
            }
            SetLanguage("ru"); SetTheme(0); Collapse(); Run(300);
            try { await SectionChecks(Check, Run, Click); } catch (Exception ex) { Check("exception: " + ex, false); }
            File.WriteAllLines(Path.Combine(dir, "report.txt"), log);
        }

        /// <summary>The window of the settings: every section in every theme and language, at both edges, on a screen of 820; what leads where; nothing moves.</summary>
        async Task SectionChecks(Action<string, bool> check, Action<int> run, Action<Point> click)
        {
            static bool Near(double a, double b, double e = 0.6) => Math.Abs(a - b) < e;
            static IEnumerable<T> Of<T>(DependencyObject d) where T : DependencyObject => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(i => VisualTreeHelper.GetChild(d, i)).SelectMany(c => (c is T t ? new[] { t } : Array.Empty<T>()).Concat(Of<T>(c)));
            Rect At(FrameworkElement el) => el.TransformToAncestor(_root).TransformBounds(new Rect(el.RenderSize));
            Point Mid(FrameworkElement el) { UpdateLayout(); var b = At(el); return new Point(b.X + b.Width / 2, b.Y + b.Height / 2); }
            void Go(FrameworkElement page) { OpenSection(page, false); run(3); UpdateLayout(); }
            double height = _testH ?? 800; bool wasLeft = _settings.LeftEdge; string tongue = Loc.Lang; int theme = _settings.Theme; var clientsWere = _vpn.Clients.ToList(); var hiddenWere = _settings.Hidden.ToList(); var (web, copy) = (OpenWeb, CopyText);
            var clients = new[] { "INCY", "Happ" }.Select(n => new VpnClient { Id = n.ToLowerInvariant(), Name = n, Adapters = Array.Empty<string>() }).ToList();
            try
            {
                _testH = 820; _settings.LeftEdge = false; Placement(); SetLanguage("ru"); SetTheme(0); _vpn.Tell(clients, null, DateTime.Now); await BringAi(AiPair());
                Expand(); SetHovered(null); run(200); OpenPanel(Big.Settings); run(300); UpdateLayout();

                // the column
                check("sections: their order, names and groups", string.Join(", ", _sections.Select(s => s.Word.Text)) == "Обновления, Плеер, Discord, Лимиты AI, Панель, Тема, Расположение, Горячие клавиши, Уведомления, Язык и запуск, О программе" && string.Join(", ", _sideCaptions.Select(c => c.Text)) == "Внешний вид, Программа");
                double top = _cardTop.Value, left = Edge - PanelW;
                var rowTops = _sections.Select(s => At(s.Row).Top - top).ToList();
                check("sections: rows of 40 every 42 from 64, 38 for the name of a group, the last one 24 from the bottom: " + string.Join(" ", rowTops.Select(y => y.ToString("0.#"))),
                    rowTops.Zip(new double[] { 64, 106, 148, 190, 270, 312, 354, 434, 476, 518, 648 }).All(p => Near(p.First, p.Second, 0.1)) && _sections.All(s => Near(At(s.Row).Left - left, 24, 0.1) && s.Row.ActualWidth == 194 && s.Row.ActualHeight == 40 && s.Row.CornerRadius.TopLeft == 12));
                check("sections: a tile of 28 with a sign of 16, 8 from the edge of the row, the words 10 after it, 15 Regular", _sections.All(s => Near(At(s.Tile).Left - At(s.Row).Left, 8, 0.1) && s.Tile.ActualWidth == 28 && s.Tile.ActualHeight == 28 && s.Tile.CornerRadius.TopLeft == 8 && ((VectorIcon)s.Tile.Child).ActualWidth == 16 && Near(At(s.Word).Left - At(s.Tile).Right, 10, 0.1) && s.Word.FontSize == 15 && s.Word.FontWeight == FontWeights.Normal));
                Go(_playerPage);
                bool Filled(Section on) => _sections.All(s => s == on ? ((SolidColorBrush)s.Row.Background).Color == Theme.CellHover.Color && s.Tile.Background == Theme.Keycap : s.Light == Lighting.Hover ? s.Row.Background == Theme.Cell   // the real mouse may rest over the window
                    : ((SolidColorBrush)s.Row.Background).Color.A == 0 && s.Tile.Background == Theme.Chip);
                check($"sections: only the open one is filled ({Theme.CellHover.Color} {Theme.Keycap.Color})", Filled(_sections[1]) && Theme.CellHover.Color == Color.FromRgb(0x24, 0x24, 0x24) && Theme.Keycap.Color == Color.FromRgb(0x30, 0x30, 0x30) && Theme.Chip.Color == Color.FromRgb(0x24, 0x24, 0x24));

                // one after another: nothing around them moves, and there is one of them in the end
                string Shape() => $"{_cardTop.Value:0.00} {_cardBottom.Value:0.00} {_cardW.Value:0.00} {At(_pages)} {At(_side)} " + string.Join(" ", _sections.Select(s => At(s.Row).Top.ToString("0.00")));
                string shape = Shape(); var moved = new List<string>(); var titles = new List<string>();
                foreach (var s in _sections.Append(_sections[1]))
                {
                    click(Mid(s.Row));
                    for (int i = 0; i < 12; i++) { Frame(1 / 60.0); await Task.Delay(15); UpdateLayout(); if (Shape() != shape) moved.Add(s.En); }
                    await Task.Delay(SectionMs); run(2); UpdateLayout();
                    if (_title.Text != s.Name || _title.Opacity != 1 || _titleOff.Opacity != 0 || s.Page.Opacity != 1 || _pages.Children.OfType<FrameworkElement>().Count(p => p.IsVisible) != 1 || !Filled(s)) titles.Add($"{s.En} {_title.Text} {_title.Opacity} {_titleOff.Opacity} {s.Page.Opacity} {_pages.Children.OfType<FrameworkElement>().Count(p => p.IsVisible)} {Filled(s)} {string.Join(" ", _sections.Select(x => x.Light))}");
                }
                check("sections: nothing moves while they change " + string.Join(", ", moved.Distinct()), moved.Count == 0);
                check("sections: each opens with one click, alone, under its name " + string.Join(", ", titles), titles.Count == 0);
                foreach (int i in new[] { 5, 9, 3, 8, 2 }) { click(Mid(_sections[i].Row)); await Task.Delay(30); }
                await Task.Delay(SectionMs); run(2);
                check("sections: fast clicks end on the last one", _page == _discordPage && _pages.Children.OfType<FrameworkElement>().Count(p => p.IsVisible) == 1 && _discordPage.Opacity == 1);
                OpenPanel(Big.None); run(200); OpenPanel(Big.Settings); run(200);
                check("sections: the settings open where they were left", _page == _discordPage);

                // everything that could be set before is here
                string Has(FrameworkElement page) { Go(page); return string.Join("|", Of<TextBlock>(page).Where(t => t.IsVisible && t.Text.Length > 0).Select(t => t.Text)); }
                var want = new (FrameworkElement Page, string[] Words)[]
                {
                    (_updatePage, new[] { "Проверять обновления", "Проверить" }), (_playerPage, new[] { "Отображать плеер", "Авто", "Анимации", "Адаптивные цвета" }), (_discordPage, new[] { "Отображать Discord", DiscordRow.Ru }),
                    (_aiPage, new[] { "Отображать лимиты", "Сервисы", "Claude", "Codex", "Уведомлять об обновлении лимитов" }),
                    (_buttonsPage, new[] { "Отображать всегда", "Кнопки", "Общая громкость", "Системные звуки", "Микрофон", "Плеер", "Discord", "VPN", "Лимиты AI", "Скрывать неактивные", "Скрытые приложения" }),
                    (_themePage, new[] { "Как в Windows", "Тёмная", "Светлая", "Стекло", "Ручка", "Волна у края экрана" }), (_placePage, new[] { "Правый край", "Левый край", "Открывать касанием края" }),
                    (_keysPage, new[] { "Открыть панель", "Микрофон" }), (_alertsPage, new[] { "Обновление лимитов AI" }), (_langPage, new[] { "Запуск с Windows", "Язык" }),
                    (_aboutPage, new[] { "Hubby", "Версия " + _update.Current, "GitHub", UpdateService.Repository, "Проблемы", "Обсуждения", "Выпуски", "Документы", "Условия использования", "Политика конфиденциальности", "Лицензия", "GPL-3.0", "Hubby не собирает данные", "Стать спонсором", "Сведения для сообщения об ошибке", "Скопировать" }),
                };
                var lost = want.SelectMany(w => { var has = Has(w.Page).Split('|'); return w.Words.Where(x => !has.Contains(x)); }).ToList();
                check("sections: every setting is reached " + string.Join(", ", lost), lost.Count == 0 && _hotkeyRows.Count == HotkeyActions.Length);
                Go(_aboutPage); check("about: no list of what others made", !Of<TextBlock>(_aboutPage).Any(t => t.Text.Contains("тороние") || t.Text.Contains("тзыв")));

                // one setting in two places
                Toggle SwitchOf(FrameworkElement page, string word) => Of<AGrid>(page).Where(g => g.Children.OfType<TextBlock>().Any(b => b.Text == word)).SelectMany(g => g.Children.OfType<Toggle>()).Single();
                Go(_aiPage); Toggle inAi = SwitchOf(_aiPage, "Отображать лимиты"); Go(_buttonsPage); Toggle inPanel = SwitchOf(_buttonsPage, "Лимиты AI");
                bool both = inAi.IsOn && inPanel.IsOn; click(Mid(inPanel)); bool off = !_settings.ShowAi && !inPanel.IsOn && !inAi.IsOn; Go(_aiPage); off &= !inAi.IsOn && Of<TextBlock>(_aiPage).Any(t => t.IsVisible && t.Text == "Claude"); click(Mid(inAi));
                check("sections: the limits of AI are one setting in two places", both && off && _settings.ShowAi && inAi.IsOn && inPanel.IsOn);

                // the languages unroll in place
                Go(_langPage); string still = Shape(); double rowTop = At(_langRow).Top; click(Mid(_langRow));
                var jumps = new List<string>(); for (int i = 0; i < 25; i++) { Frame(1 / 60.0); await Task.Delay(15); UpdateLayout(); if (Shape() != still || At(_langRow).Top != rowTop) jumps.Add(i.ToString()); }
                bool unrolled = _langOpen && Near(_langFold.ActualHeight, LanguagesH, 0.1) && At(_langFold).Top >= At(_langRow).Bottom - 0.1 && LanguageRows.Count == 10 && At(LanguageRows[^1]).Bottom <= At(_pages).Bottom + 0.1;
                click(Mid(LanguageRows[2])); string chosen = Loc.Lang; for (int i = 0; i < 25; i++) { Frame(1 / 60.0); await Task.Delay(15); UpdateLayout(); if (At(_langRow).Top != rowTop || _cardTop.Value != top) jumps.Add("back " + i); }
                check($"language: the list of ten unrolls under its row, the window and the row stay, a choice folds it ({chosen}) " + string.Join(" ", jumps.Take(5)), unrolled && jumps.Count == 0 && chosen == Loc.Languages[2].code && !_langOpen && !_langFold.IsVisible);
                SetLanguage("ru"); run(3);
                click(Mid(_langRow)); await Task.Delay(300); Go(_playerPage); Go(_langPage);
                check("language: the list is folded when the section opens again", !_langOpen && !_langFold.IsVisible);
                OpenLanguages(true, false); OnKey(Key.Escape); await Task.Delay(300); run(3); bool folded = !_langOpen && _big == Big.Settings; EndKeys();
                check("language: Esc folds the list first", folded);

                // where the rows lead, and what is copied
                var links = new List<string>(); OpenWeb = links.Add; Go(_aboutPage);
                List<ABorder> Rows() => Of<ABorder>(_aboutPage).Where(b => b is not TextButton && b.IsVisible && Access.Of(b)?.Press != null).ToList();
                foreach (var b in Rows()) click(Mid(b)); foreach (var b in _links) click(Mid(b));
                SetLanguage("de"); run(3); foreach (var b in Rows().Skip(1).Take(2)) click(Mid(b)); SetLanguage("ru"); run(3); UpdateLayout();
                string hub = "https://github.com/dimasomewhere/hubby";
                var must = new[] { hub, hub + "/blob/main/TERMS.ru.md", hub + "/blob/main/PRIVACY.ru.md", hub + "/blob/main/LICENSE", "https://github.com/sponsors/dimasomewhere", hub + "/issues", hub + "/discussions", hub + "/releases", hub + "/blob/main/TERMS.md", hub + "/blob/main/PRIVACY.md" };
                check("about: every row and button leads to its page " + string.Join(" ", links.Except(must)), links.OrderBy(x => x).SequenceEqual(must.OrderBy(x => x)));
                string copied = null; CopyText = t => copied = t; double wide = _copyButton.ActualWidth; click(Mid(_copyButton)); UpdateLayout();
                var lines = (copied ?? "").Split(Environment.NewLine); bool said = _copyButton.Word == "Скопировано" && _copyButton.ActualWidth == wide;
                check("about: four facts are copied, nothing about the user: " + string.Join(" / ", lines), lines.Length == 4 && lines[0] == "Hubby " + _update.Current && lines[1].StartsWith("Windows 1") && lines[2] == "Тема: Тёмная" && lines[3] == "Язык: Русский"
                    && !new[] { Environment.UserName, Environment.MachineName, "\\", "@" }.Any(x => copied.Contains(x, StringComparison.OrdinalIgnoreCase)));
                await Task.Delay(1700); check($"about: the button says so for a moment, without a change of its size ({said} {_copyButton.Word} {wide} {_copyButton.ActualWidth})", said && _copyButton.Word == "Скопировать" && _copyButton.ActualWidth == wide);
                CopyText = _ => throw new System.Runtime.InteropServices.COMException("busy"); click(Mid(_copyButton));
                check("about: a clipboard that another program holds is no harm", _copyButton.Word == "Скопировать");
                var hubFrame = At((FrameworkElement)_linkRow.Parent); var three = _links.Select(At).ToList(); var pads = _links.Select(b => b.ActualWidth - b.Bare).ToList();
                check($"about: three buttons of 32, 8 between them, from side to side, the same room in each ({string.Join(" ", three.Select(b => b.Width))}; {string.Join(" ", pads.Select(p => p.ToString("0.0")))})", three.All(b => b.Height == 32 && Near(b.Top, three[0].Top, 0.1)) && Near(three[0].Left - hubFrame.Left, 16, 0.1) && Near(hubFrame.Right - three[2].Right, 16, 0.1) && Near(three[2].Right - three[0].Left, 400, 0.1) && Near(three[1].Left - three[0].Right, 8, 0.1) && Near(three[2].Left - three[1].Right, 8, 0.1) && pads.Max() - pads.Min() < 1.6);
                var headFrame = Of<Border>(_aboutPage).First(b => b.Background == Theme.Cell); check($"about: the frame of the program is 80 high, its picture 48 ({headFrame.ActualHeight})", headFrame.ActualHeight == 80 && Of<Image>(headFrame).Single().ActualWidth == 48);

                // every section in every language at both edges, on a screen of 820
                List<string> cut = new List<string>(), wrong = new List<string>(), scrolls = new List<string>(), wrapped = new List<string>(); double least = 999;
                foreach (var (l, atLeft) in from l in Loc.Languages from e in new[] { false, true } select (l.code, e))
                {
                    _settings.LeftEdge = atLeft; Placement(); SetLanguage(l); run(20); UpdateLayout();
                    string where = $"{l} {(atLeft ? "left" : "right")}"; double from = Edge - PanelW;
                    if (_sideView.ScrollableHeight > 0.5 || PanelH != 712 || PanelW != 680) scrolls.Add(where + " column");
                    if (!Near(At(_side).Left - from, 24, 0.1) || !Near(At(_pages).Left - from, 234, 0.1) || !Near(Edge - At(_pages).Right, 14, 0.1) || !Near(At(_pages).Top - _cardTop.Value, 64, 0.1)) wrong.Add($"{where} {At(_side).Left - from:0.0} {At(_pages).Left - from:0.0} {Edge - At(_pages).Right:0.0}");
                    if (At(_gear).IntersectsWith(At(_sections[^1].Row)) || At(_gear).IntersectsWith(At(_pages))) wrong.Add(where + " round button");
                    foreach (var s in _sections)
                    {
                        Go(s.Page);
                        if (s.Page == _langPage) { OpenLanguages(true, false); UpdateLayout(); }
                        if (s.Page != _updatePage && ScrollOf(s.Page).ScrollableHeight > 0.5) scrolls.Add($"{where} {s.En} {ScrollOf(s.Page).ScrollableHeight:0.0}");
                        foreach (var t in Of<TextBlock>(_side).Concat(Of<TextBlock>(s.Page)).Where(t => t.IsVisible && t.Text.Length > 0 && t.TextWrapping == TextWrapping.NoWrap))
                        {
                            double free = t.ActualWidth - Ui.Wanted(new TextBlock { Text = t.Text, FontFamily = t.FontFamily, FontSize = t.FontSize, FontWeight = t.FontWeight, Language = t.Language }).Width;
                            if (_side.IsAncestorOf(t) && !_sideCaptions.Contains(t)) least = Math.Min(least, free);
                            if (free < -0.5) cut.Add($"{l} {s.En} «{t.Text}» {free:0.0}");
                        }
                        foreach (var frame in Of<Border>(s.Page).Where(b => b.IsVisible && b.Background == Theme.Cell))
                        {
                            var box = At(frame); if (!Near(box.Left - from, 234, 0.1) || !Near(Edge - box.Right, 14, 0.1) || frame.CornerRadius.TopLeft != 14) wrong.Add($"{where} {s.En} frame {box.Left - from:0.0}");
                            foreach (var t in Of<TextBlock>(frame).Where(t => t.IsVisible && t.Text.Length > 0)) if (!Rect.Inflate(box, 0.5, 0.5).Contains(At(t))) wrong.Add($"{where} {s.En} «{t.Text}» out of its frame");
                        }
                    }
                    // the hidden apps, a screen of their own
                    _settings.Hidden.Clear(); _settings.Hidden.AddRange(ManyHidden.Concat(ManyHidden.Select(m => m + " 2")).Select(m => new HiddenApp { Key = m, Name = m }));
                    Go(_buttonsPage); OpenHidden(true, false); run(3); UpdateLayout();
                    Rect list = At(_hiddenCell), way = At(_back), head = At(_title), note = At(_hiddenNote);
                    bool turned = Loc.Rtl != atLeft;   // at the left edge everything is measured mirrored
                    double lead = turned ? list.Right - way.Right : way.Left - list.Left, after = turned ? way.Left - head.Right : head.Left - way.Right;
                    if (!Near(list.Left - from, 234, 0.1) || !Near(Edge - list.Right, 14, 0.1) || !Near(lead, 0, 0.1) || !Near(after, 10, 0.1) || note.Bottom > At(_pages).Bottom + 0.1 || !Near((list.Height - CellRowH / 2) % HiddenRowH, 0)) wrong.Add($"{where} hidden {lead:0.0} {after:0.0} {list.Height:0.0}");
                    if (head.Width > SectionW - Dim.Button - Gap + 0.1 || Of<TextBlock>(_hiddenNav).Any(t => t.Text.Length == 0)) cut.Add(l + " hidden");
                    _settings.Hidden.Clear(); OpenHidden(false, false);
                    if (Of<TrackedText>(_sc).Any(t => t.ActualWidth > t.MaxWidth)) wrong.Add(where + " title");
                    Go(_aboutPage); var ends = _links.Select(At).ToList(); if (ends.Max(b => b.Top) > ends.Min(b => b.Top) + 1) wrapped.Add(l); else if (!Near(ends.Max(b => b.Right) - ends.Min(b => b.Left), 400, 0.1)) wrong.Add(where + " buttons");
                    if (_links.Any(b => b.ActualWidth < b.Bare + 15.9)) cut.Add(l + " buttons");
                    bool Upright(FrameworkElement e) { var m = e.TransformToAncestor(this); double way = m.Transform(new Point(10, 0)).X - m.Transform(new Point(0, 0)).X; return way > 0 == (e.FlowDirection == FlowDirection.LeftToRight); }
                    if (!Of<TextBlock>(_sc).Where(t => t.IsVisible).All(Upright)) wrong.Add(where + " mirrored letters");
                }
                check($"sections: every word fits in every language, the names in the column with {least:0.0} to spare " + string.Join(", ", cut.Distinct().Take(12)), cut.Count == 0);
                check("sections: 24 and 14 at the sides, 16 between, frames in line, at both edges in every language " + string.Join(", ", wrong.Take(8)), wrong.Count == 0);
                check($"sections: nothing scrolls on a screen of 820 " + string.Join(", ", scrolls.Take(8)), scrolls.Count == 0);
                log("the buttons of GitHub take two lines in: " + string.Join(", ", wrapped.Distinct()));
                void log(string what) => check("about: " + what, !wrapped.Contains("ru") && !wrapped.Contains("en"));

                // the themes: words can be read on what is under them
                _settings.LeftEdge = false; Placement(); SetLanguage("ru"); var weak = new List<string>();
                foreach (int look in new[] { 0, 2, 3 })
                {
                    SetTheme(look); Go(_aboutPage); run(3);
                    Color ground = look == 3 ? GlassOver(Colors.White, true) : Theme.Bg.Color;
                    Color On(Color under, Color c) => Ui.Mix(under, Color.FromRgb(c.R, c.G, c.B), c.A / 255.0);
                    foreach (var (name, fill, ink, need) in new[] { ("row", Theme.CellHover, Theme.Text, 4.5), ("caption", null, Theme.Caption, 4.5), ("version", Theme.Cell, Theme.Caption, 4.5), ("sign", Theme.Chip, Theme.Ink, 3.0), ("open sign", Theme.Keycap, Theme.Ink, 3.0) })
                    {
                        Color under = fill == null ? ground : On(ground, fill.Color); double c = Theme.Contrast(under, On(under, ink.Color));
                        if (c < need) weak.Add($"{look} {name} {c:0.0}");
                    }
                    if (!Filled(_sections[^1])) weak.Add($"{look} row not filled");
                }
                check("sections: words and signs can be read in every theme " + string.Join(", ", weak), weak.Count == 0);
                SetTheme(0);
                foreach (double screen in new[] { 728.0, 600, 420 })
                {
                    _testH = screen; Placement(); run(200); UpdateLayout(); Go(_aboutPage); bool ok = PanelH <= screen - 19.9 && _cardTop.Value >= 9.9 && _cardBottom.Value <= screen - 9.9;
                    ScrollOf(_aboutPage).ScrollToBottom(); _sideView.ScrollToBottom(); UpdateLayout();
                    ok &= At(_copyButton).Bottom <= At(_pages).Bottom + 0.5 && At(_sections[^1].Row).Bottom <= At(_sideView).Bottom + 0.5 && At(_sections[^1].Row).Top - At(_sections[^2].Row).Bottom > 7.9;
                    foreach (string m in ManyHidden.Concat(ManyHidden.Select(m => m + " 2"))) _settings.Hidden.Add(new HiddenApp { Key = m, Name = m });
                    Go(_buttonsPage); OpenHidden(true, false); run(3); UpdateLayout();
                    ok &= At(_hiddenNote).Bottom <= At(_pages).Bottom + 0.1 && Near((_hiddenCell.ActualHeight - CellRowH / 2) % HiddenRowH, 0) && _hiddenCell.ActualHeight > HiddenRowH;
                    _settings.Hidden.Clear(); OpenHidden(false, false);
                    check($"sections: a screen of {screen}: the window fits, the column and the section scroll to their ends", ok);
                }
            }
            finally
            {
                (OpenWeb, CopyText) = (web, copy); EndKeys(); _settings.ShowAi = true;
                _vpn.Tell(clientsWere, null, DateTime.Now); await BringAi(new List<AiService>());
                _settings.Hidden.Clear(); _settings.Hidden.AddRange(hiddenWere);
                OpenSection(_playerPage, false); OpenPanel(Big.None); Collapse(); _testH = height; _settings.LeftEdge = wasLeft; SetTheme(theme); SetLanguage(tongue); Placement(); run(300);
            }
        }
    }
}
