using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace EdgeMixer
{
    /// <summary>
    /// The menu of the tray icon (right click). A compact list in the app's style, always dark and opaque whatever the
    /// theme of the panel: open the panel, the mixer, the settings; the output device in a sub-menu; exit. Closed as soon as it loses focus.
    /// </summary>
    public sealed partial class OverlayWindow
    {
        const double TrayW = 276, TrayPad = 6, TrayRowH = 36, TrayRadius = 12, TrayRowRadius = 7, TrayShadow = 14, TrayCheckW = 26;
        // the dark theme of the panel, fixed: the menu never follows the theme, only the high contrast of Windows
        static SolidColorBrush TrayBg => Theme.HighContrast ? Theme.Bg : TrayDark[0];
        static SolidColorBrush TrayEdge => Theme.HighContrast ? Theme.Sep : TrayDark[1];
        static SolidColorBrush TrayHover => Theme.HighContrast ? Theme.ChipHover : TrayDark[2];
        static SolidColorBrush TrayPress => Theme.HighContrast ? TrayHover : TrayDark[5];
        static SolidColorBrush TrayText => Theme.HighContrast ? Theme.Text : TrayDark[3];
        static SolidColorBrush TrayText2 => Theme.HighContrast ? Theme.Text2 : TrayDark[4];
        static readonly SolidColorBrush[] TrayDark = { Frozen(0x121212), Frozen(0x343437), Frozen(0x242424), Frozen(0xFFFFFF), Frozen(0xEBEBF5, 153), Frozen(0x292929) };
        Window _tray;
        Popup _traySub;
        ABorder _trayLit;               // the row under the pointer or chosen with the arrows
        Func<Key, bool> _trayKey;       // what a key does in the open menu

        void LightTray(ABorder row)
        {
            if (_trayLit != null) _trayLit.Background = Brushes.Transparent;
            _trayLit = row;
            if (row == null) return;
            row.Background = TrayHover;
            // the keyboard stays with the menu window, so a screen reader is told which row it is
            System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(row)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.AutomationFocusChanged);
        }

        /// <summary>The press of a row for <see cref="Ui.Click"/>; what is lit follows the pointer and the arrows as before.</summary>
        Action<bool> PressTray(ABorder row) => Ui.Lights(row, l =>
        {
            if (l == Lighting.Pressed && _trayLit != row) LightTray(row);
            row.Background = l == Lighting.Rest ? Brushes.Transparent : l == Lighting.Hover ? TrayHover : TrayPress;
        });

        static SolidColorBrush Frozen(uint rgb, byte a = 255)
        {
            var b = new SolidColorBrush(Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            b.Freeze();
            return b;
        }

        /// <summary>Opens the menu above the point of the tray icon (screen pixels); a second call closes it.</summary>
        public void ShowTrayMenu(System.Drawing.Point at, Action exit)
        {
            if (_tray != null) { _tray.Close(); return; }
            _audio.Refresh();
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, ShowActivated = true,
                SizeToContent = SizeToContent.WidthAndHeight,
                FlowDirection = Loc.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            };
            var list = new StackPanel();
            var card = TrayCard(list);
            card.LayoutTransform = new ScaleTransform(_zoom, _zoom);
            w.Content = card;
            Ui.Sharpen(card);

            void CloseSub() { if (_traySub != null) _traySub.IsOpen = false; }
            void Item(string text, string keys, Action act)
            {
                var row = TrayItem(text, keys, null, false);
                row.MouseEnter += (_, __) => { CloseSub(); LightTray(row); };
                Ui.Click(row, () => { w.Close(); act(); }, PressTray(row));
                list.Children.Add(row);
            }
            Item(Loc.S("Показать панель", "Show panel"), PanelHotkey, ShowPanel);
            Item(Loc.S("Микшер", "Mixer"), "", ShowMixer);
            Item(Loc.S("Настройки", "Settings"), "", ShowSettings);
            list.Children.Add(TraySeparator());

            // the output device: a sub-menu beside its row, a check on the Windows default
            var output = TrayItem(Loc.S("Вывод звука", "Sound output"), null, null, true);
            var subList = new StackPanel();
            _traySub = new Popup
            {
                AllowsTransparency = true, PlacementTarget = output, Placement = PlacementMode.Left,
                HorizontalOffset = (TrayShadow - TrayPad) * _zoom, VerticalOffset = -(TrayShadow + TrayPad) * _zoom, StaysOpen = true,
                Child = TrayCard(subList, TrayW + 60),
            };
            var sub = _traySub;
            sub.Child.SetValue(LayoutTransformProperty, new ScaleTransform(_zoom, _zoom));
            Ui.Sharpen(sub.Child);
            void Devices()
            {
                subList.Children.Clear();
                var all = _audio.OutputDevices();
                if (all.Count == 0) subList.Children.Add(TrayItem(Loc.S("Нет устройств вывода", "No output devices"), null, null, false, dim: true));
                foreach (var d in all)
                {
                    var row = TrayItem(d.Name, null, d.IsDefault, false);
                    Ui.Click(row, () =>
                    {
                        w.Close();
                        if (!d.IsDefault) _ = SwitchOutput(d.Id);
                    }, PressTray(row));
                    row.MouseEnter += (_, __) => LightTray(row);
                    subList.Children.Add(row);
                }
            }
            void OpenSub()
            {
                if (sub.IsOpen) return;
                Devices();
                sub.Child.Opacity = 0;
                sub.IsOpen = true;
                sub.Child.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Spring.Reduced ? 0 : 110)));
            }
            output.MouseEnter += (_, __) => { OpenSub(); LightTray(output); };
            Ui.Click(output, OpenSub, PressTray(output));
            list.Children.Add(output);

            list.Children.Add(TraySeparator());
            Item(Loc.S("Выход", "Exit"), "", exit);

            // above the icon, inside the work area of its screen
            var screen = System.Windows.Forms.Screen.FromPoint(at);
            var src = PresentationSource.FromVisual(this);
            double sx = src?.CompositionTarget.TransformFromDevice.M11 ?? 1, sy = src?.CompositionTarget.TransformFromDevice.M22 ?? 1;
            var area = screen.WorkingArea;
            // the window is not shown yet and measures nothing: its card gives the size. The menu always opens upwards,
            // its lower edge at the pointer, and as wide as its longest row
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double cw = card.DesiredSize.Width, h = card.DesiredSize.Height;
            double around = TrayShadow * _zoom;
            w.Left = Math.Clamp(at.X * sx - cw + around, area.Left * sx - around, area.Right * sx - cw + around);
            w.Top = Math.Max(at.Y * sy - h + around - 4, area.Top * sy - around);
            // closing takes the focus away, which raises Deactivated once more: a second Close then would throw
            bool closing = false;
            w.Closing += (_, __) => closing = true;
            _trayKey = key =>
            {
                if (closing) return false;
                // the sub-menu stands on the far side of the chevron
                Key into = Loc.Rtl ? Key.Right : Key.Left, back = Loc.Rtl ? Key.Left : Key.Right;
                bool inSub = sub.IsOpen && _trayLit != null && subList.Children.Contains(_trayLit);
                var rows = (inSub ? subList : list).Children.OfType<ABorder>().Where(r => Access.Of(r) != null).ToList();
                int i = rows.IndexOf(_trayLit);
                void Leave() { CloseSub(); LightTray(output); }
                void Enter() { OpenSub(); if (subList.Children.OfType<ABorder>().FirstOrDefault(r => Access.Of(r) != null) is ABorder first) LightTray(first); }
                switch (key)
                {
                    case Key.Escape: if (inSub) Leave(); else w.Close(); return true;
                    case Key.Down: case Key.Tab: Step(rows[(i + 1) % rows.Count]); return true;
                    case Key.Up: Step(rows[i <= 0 ? rows.Count - 1 : i - 1]); return true;
                    case Key.Home: Step(rows[0]); return true;
                    case Key.End: Step(rows[^1]); return true;
                    case Key.Enter: case Key.Space:
                        if (_trayLit == output) Enter(); else if (_trayLit != null) Access.Do(_trayLit);
                        return true;
                }
                if (key == into && _trayLit == output) { Enter(); return true; }
                if (key == back && inSub) { Leave(); return true; }
                return false;
                void Step(ABorder row) { if (!inSub) CloseSub(); LightTray(row); }
            };
            w.KeyDown += (_, e) => e.Handled = _trayKey(e.Key);
            w.Deactivated += (_, __) => { if (!closing) w.Close(); };
            w.Closed += (_, __) => { sub.IsOpen = false; if (_tray == w) { _tray = null; _traySub = null; _trayLit = null; _trayKey = null; } };
            _tray = w;
            card.Opacity = 0;
            w.Show();
            w.Activate();
            card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Spring.Reduced ? 0 : 120)));
        }

        /// <summary>The rounded dark plate of the menu and of its sub-menu, with room around it for the shadow.</summary>
        static Border TrayCard(UIElement child, double maxWidth = double.PositiveInfinity) => new Border
        {
            Background = TrayBg, BorderBrush = TrayEdge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(TrayRadius),
            Padding = new Thickness(TrayPad), Margin = new Thickness(TrayShadow), MinWidth = TrayW, MaxWidth = maxWidth, Child = child,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = TrayShadow, ShadowDepth = 3, Opacity = 0.45, Color = Colors.Black },
        };

        static Border TraySeparator() => new Border { Height = 1, Background = TrayEdge, Margin = new Thickness(-TrayPad, TrayPad - 1, -TrayPad, TrayPad - 1) };

        /// <summary>A row of the menu: a check column, the text, the keys or a chevron on the far side.</summary>
        ABorder TrayItem(string text, string keys, bool? check, bool chevron, bool dim = false)
        {
            var row = new ABorder { Height = TrayRowH, Background = Brushes.Transparent, CornerRadius = new CornerRadius(TrayRowRadius), Cursor = dim ? null : Cursors.Hand };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TrayCheckW) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (check == true)
                g.Children.Add(new VectorIcon(IconKind.Check, 12, TrayText) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var t = Ui.Styled(text, Ui.Style.Body, dim ? TrayText2 : TrayText);
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            FrameworkElement right = null;
            if (!string.IsNullOrEmpty(keys))
            {
                right = Ui.Styled(keys, Ui.Style.Footnote, TrayText2);
                right.FlowDirection = FlowDirection.LeftToRight;   // "`" at the end of the keys stays there in Arabic too
            }
            else if (chevron)
            {
                right = new VectorIcon(IconKind.ChevronDown, 12, TrayText2) { RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(90) };
                right.ClearValue(FlowDirectionProperty);   // points where the sub-menu opens
            }
            if (right != null)
            {
                right.VerticalAlignment = VerticalAlignment.Center;
                right.Margin = new Thickness(12, 0, 10, 0);
                Grid.SetColumn(right, 2);
                g.Children.Add(right);
            }
            else t.Margin = new Thickness(0, 0, 10, 0);
            row.Child = g;
            if (!dim)
            {
                row.MouseLeave += (_, __) => LightTray(null);
            }
            System.Windows.Automation.AutomationProperties.SetName(row, text + (check == true ? Loc.S(", выбрано", ", selected") : ""));
            return row;
        }
    }
}
