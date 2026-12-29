using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>The button "Лимиты AI" between the VPN and the mixer. Its card tells how much of the limits of Claude and Codex is spent and when they
    /// start anew. Without Claude Code and Codex on the computer there is no button. What is asked and when: <see cref="AiLimitsService"/>.</summary>
    public sealed partial class OverlayWindow
    {
        // from the middle of one line of letters to the next, as in the approved picture
        const double AiFirst = 29.3, AiToLimit = 32, AiLimitStep = 43, AiToBar = 17, AiBarH = 4, AiAfterLine = 21.3, AiHalfCap = 5.3;
        const double AiTextGap = 8, AiW = CardW - CardPadL - CardPadR;
        const int AiPerPage = 2;

        AiLimitsService _ai;
        bool _aiShown;   // what the column has now, like _vpnShown
        readonly RingBase _aiBase = new RingBase();
        AGrid _aiBtn;
        VectorIcon _aiIcon;
        readonly Grid _aiCard = new Grid { Width = CardW, Height = 100, Background = Brushes.Transparent, Opacity = 0, Visibility = Visibility.Collapsed };
        readonly DispatcherTimer _aiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        int _aiFrom;            // the page of the card: which pair of services
        string _aiFor;          // what the card shows, so that it is made anew only when that changes
        List<UIElement> _aiRow;
        /// <summary>For the checks: what the card is made of.</summary>
        readonly List<(AiService Service, TextBlock Name, TextBlock Side, TextBlock Note, TextButton Open)> _aiHeads = new List<(AiService, TextBlock, TextBlock, TextBlock, TextButton)>();
        readonly List<(AiLimit Limit, TextBlock Name, TextBlock Until, TextBlock Percent, Border Rail, Border Fill)> _aiLines = new List<(AiLimit, TextBlock, TextBlock, TextBlock, Border, Border)>();
        AGrid _aiMore;
        TextBlock _aiMoreText, _aiMoreNote;

        /// <summary>A low screen has room for the VPN button first, see <see cref="VpnShown"/>.</summary>
        bool AiShown => _settings.ShowAi && _ai.Shown.Count > 0 && WinH >= LeastH + (VpnShown ? FooterStep : 0);

        void UseAi(List<AiService> own)
        {
            _ai = new AiLimitsService(own)
            {
                Wanted = s => _settings.ShowAi && !_settings.AiHidden.Contains(s.Id),
                Telling = () => _settings.ShowAi && _settings.AiAlerts, Told = _settings.AiResetsTold ??= new Dictionary<string, DateTime>(),
            };
            _ai.TellFromNow();
            _ai.Changed += () => { OfferAi(); ShowAi(); if (_expanded) Renew(); Wake(); TellAi(); };
            _aiNewsTimer.Tick += async (_, __) => { await _ai.Tick(); TellAi(); };
            if (!_test) _aiNewsTimer.Start();
            Closed += (_, __) => _aiNewsTimer.Stop();
            _aiTimer.Tick += (_, __) => { ShowAi(); _ = _ai.AskDue(AiLimitsService.Again); };
        }

        // ------------------------------------------------------------------ the notice of a reset

        readonly DispatcherTimer _aiNewsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };

        sealed record AiNews;

        /// <summary>Not over a game or a film, not while nobody sees the screen and not over another notice: it waits for its turn.</summary>
        void TellAi()
        {
            if (!_ai.HasNews) return;
            if (!_test && (!IsLoaded || _displayOff || _locked || DateTime.Now < _quietUntil)) return;
            if (_told != null || _dropOut || _dropBody || Covered()) return;
            var news = _ai.TakeNews();
            Persist();   // told of once, also after a restart
            if (news.Count == 0) return;
            string name = string.Join(Loc.Rtl ? "، " : ", ", news.Select(n => n.Service.Name).Distinct()), what = AiTidings(news.Select(n => n.Limit).ToList());
            ShowNews(new News(new AiNews(), IconKind.Gauge, name, what, what, false, false, null));
        }

        static string AiTidings(List<AiLimit> anew)
        {
            if (anew.Count > 1) return Loc.S("Лимиты обновились", "The limits have reset");
            var l = anew[0];
            return l.Model != null ? string.Format(Loc.S("Лимит {0} обновился", "The {0} limit has reset"), l.Model)
                : l.Minutes == 300 ? Loc.S("Лимит на 5 часов обновился", "The 5-hour limit has reset")
                : l.Minutes == 10080 ? Loc.S("Недельный лимит обновился", "The weekly limit has reset")
                : Loc.S("Лимит обновился", "The limit has reset");
        }

        /// <summary>One setting with a switch on two pages.</summary>
        void SwitchAiAlerts(bool on)
        {
            _settings.AiAlerts = on;
            _ai.TellFromNow();
            foreach (var r in _resync) r();
        }

        /// <summary>The panel is open: the numbers are asked for now and then, and a limit starts anew by the clock, also after the computer slept.</summary>
        void WatchAi(bool on)
        {
            _aiFrom = 0;
            if (_test) { ShowAi(); return; }
            if (!on) { _aiTimer.Stop(); return; }
            ShowAi();
            _aiTimer.Start();
            _ = _ai.Look(AiLimitsService.Rest);
        }

        /// <summary>Its card opens.</summary>
        void OpenAi()
        {
            _aiFrom = 0;
            ShowAi();
            if (!_test) _ = _ai.AskDue(AiLimitsService.Rest);
        }

        void BuildAi()
        {
            _aiBtn = new AGrid { Width = Ring, Height = Ring, Cursor = Cursors.Hand, Background = Brushes.Transparent, Opacity = 0, Children = { _aiBase, new VectorIcon(IconKind.Gauge, 22, Theme.Ink) { IsHitTestVisible = false, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform() } } };
            _aiIcon = (VectorIcon)_aiBtn.Children[1];
            Ui.Click(_aiBtn, () => { if (!_test) _ = _ai.AskDue(AiLimitsService.Rest); });
            Access.Of(_aiBtn).Round = Ring;
            Access.Of(_aiBtn).Name = AiSpoken;
            _root.Children.Add(_aiBtn);
            _root.Children.Add(_aiCard);
            Loc.Changed += ShowAi;
            ShowAi();
        }

        void StepAi() => _aiBase.Track.Stroke = _aiBtn.IsMouseOver || _extra == Extra.Ai ? Theme.Text3 : Theme.Track;

        // ------------------------------------------------------------------ words

        static string AiName(AiLimit l) => l.Model ?? (l.Minutes == 300 ? Loc.S("5 часов", "5 hours") : l.Minutes == 10080 ? Loc.S("Неделя", "Week")
            : l.Minutes is >= 40000 and <= 45000 ? Loc.S("Месяц", "Month") : Loc.S("Лимит", "Limit"));

        /// <summary>"до 23:00", "до вс, 18:00", "до 5 янв."; the shorter ones are for a line without the room.</summary>
        static string[] AiUntil(AiLimit l, DateTime utc)
        {
            if (l.Over(utc)) return new[] { Loc.S("лимит обновился", "limit reset"), Loc.S("обновился", "reset") };
            if (l.Resets is not DateTime at) return new[] { "" };
            DateTime there = at.ToLocalTime(), here = utc.ToLocalTime();
            int days = (there.Date - here.Date).Days;
            string time = there.ToString("t", Loc.Culture), day = Loc.Culture.DateTimeFormat.GetAbbreviatedDayName(there.DayOfWeek);
            string Until(string when) => string.Format(Loc.S("до {0}", "until {0}"), when);
            if (days <= 0) return new[] { Until(time), time };
            if (days < 7) { string both = day + (Loc.Rtl ? "، " : ", ") + time; return new[] { Until(both), both, Until(day), day }; }
            string date = there.ToString("d MMM", AiDates());
            return new[] { Until(date), date };
        }

        /// <summary>The calendar of Saudi Arabia is another one; the services count by this one.</summary>
        static CultureInfo AiDates()
        {
            if (!Loc.Rtl) return Loc.Culture;
            var c = (CultureInfo)Loc.Culture.Clone();
            c.DateTimeFormat.Calendar = c.OptionalCalendars.OfType<GregorianCalendar>().First();
            return c;
        }

        static string AiNote(AiService s) => s.State switch
        {
            AiState.Ready => null,
            AiState.SignedOut => string.Format(Loc.S("Войти в {0}", "Sign in to {0}"), s.Program),   // on a button
            AiState.Asking => Loc.S("Узнаю лимиты…", "Getting the limits…"),
            _ => Loc.S("Нет данных о лимитах", "No data on the limits"),
        };

        static string AiSide(AiService s, DateTime utc) => s.State == AiState.SignedOut && s.Shut ? Loc.S("не удалось открыть", "could not open") : s.Old(utc) ? string.Format(Loc.S("данные от {0}", "as of {0}"), s.At.Value.ToLocalTime().ToString("t", Loc.Culture)) : s.Plan ?? "";

        string AiSpoken()
        {
            var utc = _ai.Now();
            string comma = Loc.Rtl ? "، " : ", ";
            return Loc.S("Лимиты AI", "AI limits") + string.Concat(_ai.Shown.Select(s => "; " + s.Name + comma + (AiNote(s)
                ?? string.Join(comma, s.Limits.Select(l => AiName(l) + " " + l.Spent(utc) + "%" + (AiUntil(l, utc)[0] is { Length: > 0 } until ? " " + until : ""))) + (s.Old(utc) ? comma + AiSide(s, utc) : ""))));
        }

        // ------------------------------------------------------------------ the card

        /// <summary>From the middle of the name to the end of the service.</summary>
        static double AiServiceH(AiService s) => s.State switch
        {
            AiState.Ready => AiToLimit + (s.Limits.Count - 1) * AiLimitStep + AiToBar + AiBarH / 2,
            AiState.SignedOut => AiHalfCap + Dim.CardInside + Dim.TextButton,
            _ => AiToLimit + AiHalfCap,
        };

        void ShowAi()
        {
            var utc = _ai.Now();
            var all = _ai.Shown;
            var pages = all.Chunk(AiPerPage).ToList();
            if (_aiFrom >= pages.Count) _aiFrom = 0;
            string now = Loc.Lang + _aiFrom + string.Join("|", all.Select(s => s.Id + s.State + s.Shut + AiSide(s, utc) + string.Join(";", s.Limits.Select(l => l.Minutes + l.Model + l.Spent(utc) + AiUntil(l, utc)[0]))));
            if (now == _aiFor) return;
            _aiFor = now;
            _aiCard.Children.Clear();
            _aiHeads.Clear();
            _aiLines.Clear();
            (_aiMore, _aiMoreText, _aiMoreNote) = (null, null, null);
            if (pages.Count == 0) return;

            var inner = new Grid { Margin = new Thickness(CardPadL, 0, CardPadR, 0), FlowDirection = Loc.Direction };
            TextBlock Text(string text, double size, Brush ink, double middle, FontWeight? weight = null, bool end = false, double x = 0, double most = AiW)
            {
                var t = Ui.T(text, size, ink, weight);
                t.VerticalAlignment = VerticalAlignment.Top;
                t.HorizontalAlignment = end ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                t.Margin = new Thickness(x, Ui.CapTop(t, middle), 0, 0);
                t.MaxWidth = Math.Max(0, most);
                inner.Children.Add(t);
                return t;
            }
            Border Bar(double top, double width, Brush paint)
            {
                var b = new Border { Height = AiBarH, Width = width, CornerRadius = new CornerRadius(AiBarH / 2), Background = paint, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, top, 0, 0) };
                inner.Children.Add(b);
                return b;
            }
            void Line(double top)
            {
                var line = Separator();
                line.Margin = new Thickness(0, top, 0, 0);
                line.VerticalAlignment = VerticalAlignment.Top;
                inner.Children.Add(line);
            }
            static double Wide(TextBlock t) => Math.Ceiling(Ui.Wanted(t).Width - t.Margin.Left);

            // what stands under each other: the end of one service, 16, a line, 16, the capitals of the next
            double y = AiFirst;
            foreach (var s in pages[_aiFrom])
            {
                if (_aiHeads.Count > 0) { Line(Math.Round(y + Dim.CardInside)); y += Dim.CardInside + AiAfterLine; }
                var side = Text(AiSide(s, utc), Ui.FsFootnote, Theme.Text2, y, end: true);
                var name = Text(s.Name, Ui.FsBody, Theme.Text, y, Ui.Strong, most: AiW - Wide(side) - AiTextGap);
                TextBlock note = null;
                TextButton open = null;
                if (s.State == AiState.SignedOut)
                {
                    // the name of the service stands over it: where the whole words do not fit, "Войти" is enough
                    string full = AiNote(s);
                    open = new TextButton(false, () => _ = _ai.Open(s)) { Word = full, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Math.Round(y + AiHalfCap + Dim.CardInside), 0, 0) };
                    if (Ui.Wanted(open).Width > AiW) open.Word = Loc.S("Войти", "Sign in");
                    Access.Of(open).Name = () => full;
                    inner.Children.Add(open);
                    y += AiServiceH(s);
                }
                else if (AiNote(s) is string words)
                {
                    y += AiToLimit;
                    note = Text(words, Ui.FsFootnote, Theme.Text2, y);
                    y += AiHalfCap;
                }
                else for (int i = 0; i < s.Limits.Count; i++)
                {
                    var l = s.Limits[i];
                    bool low = l.Low(utc);
                    y += i == 0 ? AiToLimit : AiLimitStep;
                    var percent = Text(l.Spent(utc) + "%", Ui.FsBody, low ? Theme.Warning : Theme.Text, y, Ui.Medium, end: true);
                    percent.FlowDirection = FlowDirection.LeftToRight;
                    var what = Text(AiName(l), Ui.FsBody, Theme.Text, y, most: AiW - Wide(percent) - AiTextGap);
                    double at = Wide(what) + AiTextGap, room = AiW - at - Wide(percent) - AiTextGap;
                    var until = Text("", Ui.FsFootnote, Theme.Text2, y, x: at, most: double.PositiveInfinity);
                    foreach (string t in AiUntil(l, utc)) { until.Text = t; if (Wide(until) <= room) break; }
                    until.MaxWidth = Math.Max(0, room);
                    double top = Math.Round(y + AiToBar - AiBarH / 2);
                    var rail = Bar(top, AiW, Theme.LimitRail);
                    var fill = Bar(top, l.Spent(utc) == 0 ? 0 : Math.Max(AiBarH, AiW * l.Spent(utc) / 100.0), low ? Theme.BatteryLow : Theme.Ink);
                    _aiLines.Add((l, what, until, percent, rail, fill));
                    if (i == s.Limits.Count - 1) y += AiToBar + AiBarH / 2;
                }
                _aiHeads.Add((s, name, side, note, open));
            }
            // every page is as high as the highest one: the card does not move when it is turned
            double most = pages.Max(p => AiFirst + p.Sum(AiServiceH) + (p.Length - 1) * (Dim.CardInside + AiAfterLine));
            if (pages.Count > 1)
            {
                double line = Math.Round(most + Dim.CardInside), middle = line + AiAfterLine;
                Line(line);
                var others = all.Except(pages[_aiFrom]).ToList();
                var worst = others.SelectMany(s => s.Limits.Select(l => (Service: s, Limit: l))).OrderByDescending(x => x.Limit.Told > 0 ? x.Limit.Spent(utc) : 0).FirstOrDefault();
                var row = new Grid { Margin = new Thickness(CardPadL, 0, CardPadR, 0), FlowDirection = Loc.Direction };
                _aiMoreText = RowTitle(string.Format(Loc.S("Ещё {0}", "{0} more"), others.Count));
                _aiMoreText.HorizontalAlignment = HorizontalAlignment.Left;
                _aiMoreNote = Ui.T(worst.Service == null ? "" : worst.Service.Name + " " + worst.Limit.Spent(utc) + "%", Ui.FsFootnote, worst.Limit?.Low(utc) == true ? Theme.Warning : Theme.Text2);
                _aiMoreNote.HorizontalAlignment = HorizontalAlignment.Right;
                _aiMoreNote.FlowDirection = FlowDirection.LeftToRight;
                var chev = new VectorIcon(IconKind.RowChevron, ChevBox, Theme.Text) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-90) };
                chev.ClearValue(FlowDirectionProperty);
                double rowTop = line + 1 + MenuLit, half = middle - rowTop;
                chev.Margin = new Thickness(0, half - ChevBox / 2 + 1, -ChevAside, 0);
                foreach (var (t, right) in new[] { (_aiMoreText, 0.0), (_aiMoreNote, ChevBox - ChevAside + Dim.Tight) })
                {
                    t.VerticalAlignment = VerticalAlignment.Top;
                    t.Margin = new Thickness(0, Ui.CapTop(t, half), right, 0);
                }
                row.Children.Add(_aiMoreText); row.Children.Add(_aiMoreNote); row.Children.Add(chev);
                _aiMore = new AGrid { Height = 2 * half, Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(-MenuLit, 0, -MenuLit, 0), Children = { row } };
                var cell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(MenuRadius), Margin = new Thickness(MenuLit, rowTop, MenuLit, 0), VerticalAlignment = VerticalAlignment.Top, Child = _aiMore };
                string said = _aiMoreText.Text + (_aiMoreNote.Text.Length > 0 ? ", " + _aiMoreNote.Text : "");
                Ui.Click(_aiMore, () => { _aiFrom++; ShowAi(); Ui.FadeIn(_aiCard.Children[0]); Wake(); }, LightRow(_aiMore, cell));
                Access.Of(_aiMore).Name = () => said;
                most = middle + AiHalfCap;
                _aiCard.Children.Add(inner);
                _aiCard.Children.Add(cell);
            }
            else _aiCard.Children.Add(inner);
            _aiCard.Height = Math.Round(most + Dim.CardEdge);
            Wake();
        }

        // ------------------------------------------------------------------ settings

        /// <summary>The row among the buttons: nothing to switch without the programs.</summary>
        void OfferAi()
        {
            if (_aiRow == null) return;
            bool any = _ai.All.Any(s => s.Installed);
            foreach (var el in _aiRow) el.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            foreach (var el in _aiAlertRow ?? new List<UIElement>()) el.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            _aiSync?.Invoke();
        }
        List<UIElement> _aiAlertRow;   // on the page "Уведомления"
        Action _aiSync;   // the values that change with what is installed

        /// <summary>"Лимиты AI": the button, and which services its card shows.</summary>
        FrameworkElement BuildAiPage()
        {
            StackPanel shown = new StackPanel(), host = new StackPanel();
            AddToggle(shown, "Отображать лимиты", "Show limits", () => _settings.ShowAi, SetAiShown);
            var button = Cell(shown);
            void Fill()
            {
                host.Children.Clear();
                foreach (var s in _ai.All)
                    AddToggle(host, s.Name, s.Name, () => !_settings.AiHidden.Contains(s.Id), on =>
                    {
                        _settings.AiHidden.RemoveAll(id => id == s.Id);
                        if (!on) _settings.AiHidden.Add(s.Id);
                        _ai.TellFromNow();
                        foreach (var r in _resync) r();
                        ShowAi();
                        SyncItems();
                        if (on && !_test) _ = _ai.AskDue(AiLimitsService.Rest);
                    }, () => s.Installed ? "" : Loc.S("Не установлен", "Not installed"));
            }
            Fill();
            _aiRefill = Fill;
            _aiSync = () => { foreach (var r in _resync) r(); };
            var alerts = new StackPanel();
            AddToggle(alerts, "Уведомлять об обновлении лимитов", "Notify when limits reset", () => _settings.AiAlerts, SwitchAiAlerts);
            return new Border { Background = Theme.Page, Child = Ui.Scroll(new StackPanel { Background = Brushes.Transparent, Children =
            {
                button,
                Loc.Bind(BlockTitle("", button), "Сервисы", "Services"),
                Cell(host),
                SectionFooter("Показывать в карточке при наведении", "Shown in the card when you point at the button"),
                SectionFooter("Hubby спрашивает лимиты у программ Claude Code и Codex на этом компьютере. Ваши пароли и данные для входа он не читает",
                              "Hubby asks the Claude Code and Codex programs on this computer for the limits. It does not read your passwords or sign-in data"),
                new Border { Height = Dim.CardInside }, Cell(alerts),
            } }) };
        }
        Action _aiRefill;   // the checks bring other services
    }
}
