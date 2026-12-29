using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace EdgeMixer
{
    /// <summary>The first time the panel opens, a card beside a ring tells what the mouse can do with it, one thing after
    /// another. It goes on by its button, or once the thing told about is done on any ring.</summary>
    public sealed partial class OverlayWindow
    {
        const int HintWheel = 0, HintClick = 1, HintRight = 2, HintMiddle = 3;
        const double HintTop = Dim.CardEdge - 13;   // the letters are 13 below the top of their line
        const double HintH = HintTop + 92 + Dim.CardEdge;

        static readonly (string ru, string en, string whatRu, string whatEn)[] Hints =
        {
            ("Колесо", "Wheel", "Громкость", "Volume"),
            ("Клик", "Click", "Без звука", "No sound"),
            ("Правый клик", "Right click", "Действия", "Actions"),
            ("Средний клик", "Middle click", "Только это", "Only this one"),
        };

        int _hint = -1;         // the one shown now; -1 for none
        RingItem _hintRing;     // the ring it stands beside
        DateTime? _hintSince;   // when they came up
        bool _testHints;
        readonly Grid _hintCard = new Grid { Width = CardW, Height = HintH, Background = System.Windows.Media.Brushes.Transparent, Opacity = 0, Visibility = Visibility.Collapsed };
        readonly List<Ellipse> _hintDots = new List<Ellipse>();
        TextBlock _hintTitle, _hintWhat, _hintNext;
        Border _hintButton;
        readonly DispatcherTimer _hintTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };   // what was done is seen first

        /// <summary>They are about the mouse, so the keyboard does not get them.</summary>
        bool HintOpen => _hint >= 0 && _hintRing != null && _expanded && !_keys && !PanelOpen;

        /// <summary>In the dark theme Chip and CellHover are one colour, and the button would not light up.</summary>
        static System.Windows.Media.SolidColorBrush HintRest => Theme.Current == 0 ? Theme.Cell : Theme.Chip;

        void BuildHints()
        {
            _hintTitle = Ui.Styled("", Ui.Style.Heading, Theme.Text);
            _hintWhat = Ui.Styled("", Ui.Style.Body, Theme.Text2);
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Children = { _hintTitle, _hintWhat } };
            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Height = Dim.Button };
            foreach (var _ in Hints)
            {
                var dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                _hintDots.Add(dot);
                dots.Children.Add(dot);
            }
            _hintNext = Ui.Styled("", Ui.Style.Body, Theme.Text);
            _hintNext.VerticalAlignment = VerticalAlignment.Center;
            _hintButton = new ABorder
            {
                Height = Dim.Button, CornerRadius = new CornerRadius(Dim.Button / 2), Padding = new Thickness(14, 0, 14, 0), Background = HintRest,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Cursor = Cursors.Hand, Child = _hintNext,
            };
            var now = Lighting.Rest;
            void Paint(Lighting l)
            {
                now = l;
                _hintButton.Background = l == Lighting.Rest ? HintRest : l == Lighting.Hover ? Theme.CellHover : Theme.Pressed(Theme.CellHover);
            }
            Theme.Changed += () => Paint(now);
            Ui.Click(_hintButton, NextHint, Ui.Lights(_hintButton, Paint));
            Access.Of(_hintButton).Radius = Dim.Button / 2;
            Access.Of(_hintButton).Name = () => _hintNext.Text;
            var inner = new Grid { Margin = new Thickness(CardPadL, HintTop, CardPadR, Dim.CardEdge), Children = { lines, dots, _hintButton } };
            Loc.Mirror(inner);
            _hintCard.Children.Add(inner);
            _root.Children.Add(_hintCard);
            Loc.Changed += WriteHint;
            _hintTimer.Tick += (_, __) => NextHint();
        }

        void WriteHint()
        {
            if (_hint < 0) return;
            var h = Hints[_hint];
            _hintTitle.Text = Loc.S(h.ru, h.en);
            _hintWhat.Text = Loc.S(h.whatRu, h.whatEn);
            _hintNext.Text = _hint == Hints.Length - 1 ? Loc.S("Готово", "Done") : Loc.S("Дальше", "Continue");
            for (int i = 0; i < _hintDots.Count; i++) _hintDots[i].Fill = i == _hint ? Theme.Ink : Theme.Track;
        }

        /// <summary>The panel opens: the first time, with the first hint.</summary>
        void StartHints()
        {
            if (_settings.HintsShown || _hint >= 0 || _test && !_testHints) return;
            _hint = 0;
            _hintSince = null;
            WriteHint();
        }

        /// <summary>Each frame: the ring may have gone. All four work on the ring of an app only.</summary>
        void PlaceHint()
        {
            if (_hint < 0) return;
            if (_hintRing == null || _hintRing.Removing || !_items.Contains(_hintRing))
                _hintRing = _items.Where(i => !i.Removing && IsApp(i.App)).OrderBy(i => i.App == _merged).ThenBy(i => i.Offset.Target).FirstOrDefault();
            if (!HintOpen || _hintSince != null) return;
            _hintSince = DateTime.Now;
            Tell(_hintTitle.Text + ": " + _hintWhat.Text);
        }

        /// <summary>One of the things was done on a ring.</summary>
        void HintDone(int which)
        {
            if (which != _hint || !HintOpen) return;
            _hintTimer.Stop();
            _hintTimer.Start();
        }

        void NextHint()
        {
            _hintTimer.Stop();
            if (_hint < 0) return;
            if (_hint == Hints.Length - 1) { EndHints(); return; }
            _hint++;
            WriteHint();
            if (!Spring.Reduced)
                foreach (var t in new[] { _hintTitle, _hintWhat }) t.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            Tell(_hintTitle.Text + ": " + _hintWhat.Text);
            Wake();
        }

        void EndHints()
        {
            _hintTimer.Stop();
            _hint = -1;
            _menuOpen = false;   // a right click made on the way does not open the actions now
            _settings.HintsShown = true;
            Persist();
            Wake();
        }

        /// <summary>The panel folds: hints that were read do not come back, a panel that only flashed by does not count.</summary>
        void LeaveHints()
        {
            if (_hint < 0) return;
            if (_hint > 0 || _hintSince != null && DateTime.Now - _hintSince.Value > TimeSpan.FromSeconds(3)) { EndHints(); return; }
            _hintTimer.Stop();
            _hint = -1;
        }
    }
}
