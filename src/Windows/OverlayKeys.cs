using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>
    /// The panel without a mouse. Its key (Win+Alt+V unless changed) opens it and gives it the keyboard; the same keys or Esc close
    /// it and give the keyboard back. Tab goes through everything; the arrows change a volume and walk through buttons;
    /// Space or Enter presses; the menu key opens the actions of an app.
    /// </summary>
    public sealed partial class OverlayWindow
    {

        bool _keys;                     // the keyboard leads: the pointer neither opens cards nor folds the panel
        FrameworkElement _focus;
        FrameworkElement _cameFrom;     // the button or row that opened the panel or page now closed
        IntPtr _before;                 // the window that had the keyboard
        POINT _mouseAt;
        readonly Border _focusRing = new Border { BorderThickness = new Thickness(2), BorderBrush = Theme.Focus, IsHitTestVisible = false, Visibility = Visibility.Collapsed };

        void BuildKeys()
        {
            _root.Children.Add(_focusRing);
            Panel.SetZIndex(_focusRing, 3);
            PreviewKeyDown += (_, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (_expanded && OnKey(key, (Keyboard.Modifiers & ModifierKeys.Shift) != 0, e.IsRepeat)) e.Handled = true;
            };
            // a screen reader moves the focus by itself
            GotKeyboardFocus += (_, e) =>
            {
                if (_expanded && e.NewFocus is FrameworkElement el && el != _focus && Access.Of(el) != null) { StartKeys(); FocusOn(el); }
            };
            Deactivated += (_, __) =>
            {
                if (_test) return;   // whichever window is in front, the checks go on
                _before = IntPtr.Zero;   // the user has chosen another window
                if (!_keys) return;
                _keys = false;
                Fold();
            };
            if (_test) return;
            SourceInitialized += (_, __) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hwnd).AddHook(Hook);
                RegisterHotkeys();
            };
        }

        IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0218 && w.ToInt64() == 0x8013) ReadDisplay(l);   // WM_POWERBROADCAST: the display went off or on
            if (msg == 0x0219) LookSoon();   // WM_DEVICECHANGE: something was plugged in or pulled out
            if (msg != 0x0312) return IntPtr.Zero;
            int id = w.ToInt32();
            if (id < 1 || id > HotkeyActions.Length) return IntPtr.Zero;
            handled = true;
            if (id > 1) { RunHotkey(HotkeyActions[id - 1].id); return IntPtr.Zero; }
            if (_expanded && _keys) { Fold(); return IntPtr.Zero; }
            var front = GetForegroundWindow();
            if (front != hwnd) _before = front;
            StartKeys();
            Expand();
            Activate();
            return IntPtr.Zero;
        }

        void StartKeys()
        {
            if (_keys) return;
            _keys = true;
            _focus = null;
            GetCursorPos(out _mouseAt);
        }

        /// <summary>The panel folds: the keyboard goes back to where it was.</summary>
        void EndKeys()
        {
            _keys = false;
            _focus = _cameFrom = null;
            var back = _before;
            _before = IntPtr.Zero;
            if (back != IntPtr.Zero && IsActive) SetForegroundWindow(back);
        }

        /// <summary>The pointer takes over once it moves on the panel.</summary>
        bool KeysLead(POINT p, Point pt)
        {
            if (!_keys) return false;
            bool moved = Math.Abs(p.X - _mouseAt.X) + Math.Abs(p.Y - _mouseAt.Y) > 6;
            bool over = pt.X <= Edge && pt.X >= Edge - _colW.Value - Math.Max(_cardW.Value, _newsW.Value)
                        && pt.Y >= Math.Min(_cardTop.Value, _colCY.Value - _colH.Value / 2)
                        && pt.Y <= Math.Max(_cardBottom.Value, _colCY.Value + _colH.Value / 2);
            if (moved && over) _keys = false;
            return _keys;
        }

        void FocusOn(FrameworkElement el)
        {
            _focus = el;
            el.BringIntoView();
            el.Focus();
            Wake();
            if (PanelOpen) return;
            // like pointing at it
            if (_items.FirstOrDefault(i => i.Root == el) is RingItem ring) SetHovered(ring);
            else if (el == _playerCard.Button) SetExtra(Extra.Player);
            else if (el == _batBtn) SetExtra(Extra.Devices);
            else if (el == _vpnBtn) SetExtra(Extra.Vpn);
            else if (el == _aiBtn) SetExtra(Extra.Ai);
            else if (el == _mixBtn || el == _gear) SetHovered(null);
        }

        /// <summary>Everything that can have the focus now, in the order of Tab: a card comes right after its ring.</summary>
        List<FrameworkElement> Stops()
        {
            var all = new List<FrameworkElement>();
            void Inside(DependencyObject o)
            {
                var found = new List<FrameworkElement>();
                void Walk(DependencyObject d)
                {
                    if (d is UIElement u && (!u.IsVisible || !u.IsHitTestVisible)) return;
                    if (d is FrameworkElement el && Access.Of(el) != null) { found.Add(el); return; }
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i));
                }
                Walk(o);
                (Point At, double Row) Mid(FrameworkElement el)
                {
                    var p = el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), this);   // from left to right as it is seen, at either edge
                    FrameworkElement view = _peopleView.IsAncestorOf(el) ? _peopleView : _deviceScroll.IsAncestorOf(el) ? _deviceScroll : _routeScroll.IsAncestorOf(el) ? _routeScroll : _serverScroll.IsAncestorOf(el) ? _serverScroll : _hiddenView.IsAncestorOf(el) ? _hiddenView : _changesView.IsAncestorOf(el) ? _changesView : _sideView.IsAncestorOf(el) ? _sideView : null;
                    if (view == null) return (p, p.Y);
                    // a person, a server or a hidden app scrolled out of the list still comes before what is under it
                    double top = view.TranslatePoint(new Point(), this).Y;
                    return (new Point(p.X, Math.Clamp(p.Y, top, top + view.ActualHeight)), p.Y);
                }
                all.AddRange(found.Where(e => e != _hcSlider && e != _hcVolIcon)   // the ring already is the slider of this app, and mutes it
                                  .Select(e => (e, p: Mid(e))).OrderBy(x => Math.Round(x.p.At.Y / 8)).ThenBy(x => Math.Round(x.p.Row / 8)).ThenBy(x => x.p.At.X).Select(x => x.e));
            }
            if (PanelOpen)
            {
                if (_big == Big.Settings)
                {
                    Inside(_side);
                    if (_page == _updatePage) Inside(_updateFeet);   // first what the section is for, then the list
                }
                if (_big == Big.Settings && _inHidden) all.Add(_back);
                Inside(_big == Big.Mixer ? _mixer : _big == Big.Devices ? _devicesPanel : _page);
            }
            else
            {
                void Player()
                {
                    if (!_playerShown) return;
                    all.Add(_playerCard.Button);
                    if (_extra != Extra.Player) return;
                    Inside(_playerCard);
                    Inside(_own);
                }
                var rings = _items.Where(i => !i.Removing).OrderBy(i => i.Offset.Target).ToList();
                foreach (var it in rings)
                {
                    if (_merged == null && it.Offset.Target > _playerOff.Target && !all.Contains(_playerCard.Button)) Player();
                    all.Add(it.Root);
                    if (it != _hovered) continue;
                    if (_playerCard.IsVisible && PlaysIn(it.App)) Inside(_playerCard);
                    Inside(_hc);
                }
                if (_merged == null && !all.Contains(_playerCard.Button)) Player();
                if (_vpnShown) all.Add(_vpnBtn);
                if (_extra == Extra.Vpn) Inside(_vpnCard);
                if (_aiShown) all.Add(_aiBtn);
                if (_extra == Extra.Ai) Inside(_aiCard);
                all.Add(_mixBtn);
                all.Add(_batBtn);
            }
            all.Add(_gear);
            return all.Where(e => e.IsVisible && e.IsHitTestVisible && Access.Of(e).Enabled()).ToList();
        }

        /// <summary>Every frame: the focus never stays on something that is gone, and its frame follows it.</summary>
        void StepKeys()
        {
            if (_keys && _expanded)
            {
                var stops = Stops();
                if (_focus == null || !stops.Contains(_focus))
                {
                    _focus = null;
                    FrameworkElement next;
                    if (PanelOpen) next = stops.Contains(_cameFrom) ? _cameFrom : _big == Big.Settings ? _at.Row : stops.FirstOrDefault(e => e != _gear);
                    else if (_hiddenAt != null) next = stops.FirstOrDefault(e => _hc.IsAncestorOf(e));
                    else next = _hovered?.Root ?? _cameFrom ?? _items.Where(i => !i.Removing).OrderBy(i => i.Offset.Target).FirstOrDefault()?.Root ?? _gear;
                    if (next != null && stops.Contains(next)) FocusOn(next);   // else it is still on its way in
                }
            }
            FrameFocus();
        }

        void FrameFocus()
        {
            bool show = _keys && _expanded && _focus != null;
            _focusRing.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            var a = Access.Of(_focus);
            bool round = a.Round > 0;
            var r = new Rect(_focus.RenderSize);
            if (round) r = new Rect(r.Width / 2 - a.Round / 2, r.Height / 2 - a.Round / 2, a.Round, a.Round);
            r = _focus.TransformToAncestor(_root).TransformBounds(r);
            r.Inflate(round ? 4 : a.PadX, round ? 4 : a.PadY);
            if (r.IsEmpty) { _focusRing.Visibility = Visibility.Collapsed; return; }   // it has no size yet: a panel that just opens
            Canvas.SetLeft(_focusRing, r.X);
            Canvas.SetTop(_focusRing, r.Y);
            _focusRing.Width = r.Width;
            _focusRing.Height = r.Height;
            _focusRing.CornerRadius = new CornerRadius(Math.Min(round ? r.Height / 2 : a.Radius, r.Height / 2));
        }

        bool OnKey(Key key, bool shift = false, bool repeat = false)
        {
            if (key is Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LWin or Key.RWin) return false;
            StartKeys();
            if (key == Key.Escape)
            {
                if (_deviceListOpen) ToggleDeviceList();
                else if (_menuOpen && _routeOpen) ToggleRoutes();
                else if (_menuOpen && _hiddenAt == null) { _menuOpen = false; Wake(); }
                else if (_ownOpen) OpenPlayerMenu(false);
                else if (_big == Big.Settings && _langOpen) { _cameFrom = _langRow; OpenLanguages(false); }
                else if (_big == Big.Settings && _inHidden) OpenHidden(false);
                else if (PanelOpen) OpenPanel(Big.None);
                else Fold();
                return true;
            }
            if (_focus == null) return key == Key.Tab;
            var a = Access.Of(_focus);
            void Move(int by)
            {
                var stops = Stops();
                if (_big == Big.Settings && stops.Contains(_at.Row))
                {
                    // the column is one stop for Tab, which goes on into the section; the arrows stay in the column or beside it
                    bool side = _side.IsAncestorOf(_focus);
                    stops.RemoveAll(e => _side.IsAncestorOf(e) != side && !(key == Key.Tab && (side || e == _at.Row)));
                    if (key == Key.Tab) stops.RemoveAll(e => _side.IsAncestorOf(e) && e != (side ? _focus : _at.Row));
                }
                int i = stops.IndexOf(_focus);
                if (i >= 0) FocusOn(stops[(i + by + stops.Count) % stops.Count]);
            }
            double? step = key switch
            {
                Key.Up or Key.Right => 0.01, Key.Down or Key.Left => -0.01,   // held down it repeats
                Key.PageUp => 0.1, Key.PageDown => -0.1, Key.Home => -1, Key.End => 1, _ => null,
            };
            if (a.Value != null && step is double d) { Access.Change(_focus, a.Value() + (Math.Abs(d) == 1 ? d : a.Step > 0 ? d * 100 * a.Step : d / a.Max)); return true; }
            switch (key)
            {
                case Key.Tab: Move(shift ? -1 : 1); return true;
                case Key.Down: case Key.Right: Move(1); return true;
                case Key.Up: case Key.Left: Move(-1); return true;
                case Key.Space: case Key.Enter: if (!repeat) Access.Do(_focus); return true;
                case Key.S:
                    if (!repeat && !PanelOpen && _items.FirstOrDefault(i => i.Root == _focus) is RingItem ring) ToggleSolo(ring.App);
                    return true;
                case Key.Apps:
                case Key.F10 when shift:
                    if (_focus == _playerCard.Button) { if (HiddenPlayer != null) TogglePlayerMenu(); return true; }
                    if (_hovered == null || _hovered.Root != _focus || !HasActions(_hovered.App) || _settings.IsHidden(_hovered.App.PinKey)) return true;
                    if (_menuOpen = !_menuOpen) _deviceListOpen = false;
                    Wake();
                    return true;
            }
            return false;
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    }
}
