using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>
    /// The player of an app that is hidden from the panel has a button and a card of its own, without the menu of the app. Here are the "⋯" of
    /// that card and the right click on that button: a menu of one row that brings the app back, and with it its usual menu.
    /// </summary>
    public sealed partial class OverlayWindow
    {
        Grid _own;
        Border _ownMore, _ownMenu;
        readonly SolidColorBrush _ownInk = new SolidColorBrush();
        Color? _ownInkTo;
        bool _ownOpen, _ownLit;
        readonly Tween _ownT = new Tween(0);
        DateTime? _broughtAt;   // the second half of a double click must not press what has come in the place of the row

        /// <summary>The hidden app whose player stands alone; null: there is nothing to bring back.</summary>
        AudioApp HiddenPlayer => _merged == null && _playerShown && _mainTrack != null && IsApp(_mainApp) && _settings.IsHidden(_mainApp.PinKey) && _audio.AllApps.Contains(_mainApp) ? _mainApp : null;

        const double OwnMenuH = MenuTop + MenuRowH + MenuEnd - CardPadV;

        void BuildPlayerMenu()
        {
            _ownMore = new ABorder
            {
                Width = Dim.Button, Height = Dim.Button, Background = Brushes.Transparent, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Child = new VectorIcon(IconKind.Dots, 16, _ownInk) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, -1, 0) },
            };
            Loc.Name(_ownMore, "Действия", "Actions");
            Ui.Click(_ownMore, () => OpenPlayerMenu(!_ownOpen));
            _ownMore.MouseEnter += (_, __) => Wake();
            _ownMore.MouseLeave += (_, __) => Wake();

            var text = Loc.Bind(RowTitle(""), "Вернуть в панель", "Show in panel again");
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(MenuPadX, 0, MenuPadX, 0);
            // lit, the row is a pill a little wider than its words; it still answers over the whole width
            var row = new AGrid { Height = MenuRowH, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(-MenuLit, 0, -MenuLit, 0), Children = { text } };
            var cell = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(MenuRadius), Margin = new Thickness(MenuLit, 0, MenuLit, 0), Child = row };
            Loc.Name(row, "Вернуть в панель", "Show in panel again");
            Ui.Click(row, BringBack, LightRow(row, cell));
            _ownMenu = new Border { Background = Brushes.Transparent, Height = MenuRowH, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, Child = cell };
            Loc.Mirror(_ownMenu);

            // like the card of an app: mirrored at the left edge, the dots stay at the right
            var head = new Grid { FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(CardPadL, 0, CardPadR, 0), Children = { _ownMore } };
            _own = new Grid { Width = CardW, Visibility = Visibility.Collapsed, Children = { head, _ownMenu } };
            _own.MouseWheel += _playerCard.Wheel;
            Panel.SetZIndex(_own, 2);   // over the player
            _root.Children.Add(_own);

            // right click on the button: the card with the menu already open, like on a ring
            bool right = false;
            var button = _playerCard.Button;
            button.MouseRightButtonDown += (_, e) => { e.Handled = true; right = true; };
            button.MouseLeave += (_, __) => right = false;
            button.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                if (!right || HiddenPlayer == null) return;
                right = false;
                TogglePlayerMenu();
                HintDone(HintRight);
            };
        }

        void TogglePlayerMenu()
        {
            bool open = _extra != Extra.Player || !_ownOpen;
            SetExtra(Extra.Player);
            OpenPlayerMenu(open);
        }

        void OpenPlayerMenu(bool open)
        {
            _ownOpen = open && _extra == Extra.Player && HiddenPlayer != null;
            Wake();
        }

        /// <summary>The app leaves the hidden ones as in the settings. Its ring takes the place of the player at once, under the open card, which now has the usual menu.</summary>
        void BringBack()
        {
            if (HiddenPlayer is not AudioApp app) return;
            Unhide(app.PinKey);
            _ownOpen = false;
            _merged = app;
            _menuKey = null;
            SyncItems();
            SetHovered(_items.FirstOrDefault(i => !i.Removing && i.App == app));
            _menuOpen = _hovered != null;
            _broughtAt = DateTime.Now;
            Wake();
        }

        bool StepPlayerMenu(double dt)
        {
            var app = HiddenPlayer;
            if (app == null || _extra != Extra.Player) _ownOpen = false;
            if (!_playerCard.Merged) _playerCard.Less = app != null ? Dim.Button : 0;
            double to = _ownOpen ? 1 : 0;
            if (_ownT.Target != to) _ownT.Go(to, _ownOpen ? 220 : 120, always: true);
            return _ownT.Step(dt);
        }

        void PlacePlayerMenu(double a, double colW, double cardW, double cardTop, double cardH, double radius)
        {
            PlaceExtra(_own, HiddenPlayer == null ? 0 : a, CardW, colW, cardW, cardTop, cardH, radius);
            if (_own.Visibility != Visibility.Visible) return;
            _own.Height = _playerCard.FullH + OwnMenuH;
            _ownMore.Margin = new Thickness(0, PlayerCard.AtInfo.Y + _playerCard.Tall / 2 - Dim.Button / 2, 0, 0);
            _ownMenu.Margin = new Thickness(MenuShift, _playerCard.FullH - CardPadV + MenuTop, 0, 0);
            _ownMenu.Opacity = _ownT.Value;
            _ownMenu.Visibility = _ownT.Value > 0.005 ? Visibility.Visible : Visibility.Collapsed;
            _ownMenu.IsHitTestVisible = _ownOpen;
            // it always lies on the gradient; a new theme shows at once
            bool lit = _ownOpen || _ownMore.IsMouseOver;
            var ink = (lit ? Theme.Text : Theme.ArtText2).Color;
            if (_ownInkTo == ink) return;
            Ui.FadeInk(_ownInk, ink, _ownInkTo != null && lit != _ownLit);
            (_ownInkTo, _ownLit) = (ink, lit);
        }
    }
}
