using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace EdgeMixer
{
    /// <summary>
    /// What the keyboard and a screen reader can do with an element. The controls here are drawn on plain panels, which
    /// have neither focus nor an automation peer: this gives them both. The element has to be an <see cref="AGrid"/>,
    /// <see cref="ABorder"/> or <see cref="ADock"/>, since only a class of one's own can have a peer.
    /// </summary>
    sealed class Access
    {
        static readonly DependencyProperty OfProperty = DependencyProperty.RegisterAttached("Of", typeof(Access), typeof(Access));
        public static Access Of(DependencyObject o) => o?.GetValue(OfProperty) as Access;

        /// <summary>The spoken name; without it the one set with AutomationProperties.</summary>
        public Func<string> Name;
        public Action Press;
        /// <summary>The state of a switch.</summary>
        public Func<bool> On;
        /// <summary>The level of a slider, 0…1.</summary>
        public Func<double> Value;
        public Action<double> SetValue;
        /// <summary>What the top of a slider stands for: 1 is 100 %.</summary>
        public double Max = 1;
        /// <summary>One press of an arrow key, as a part of the whole slider; 0 is 1 %.</summary>
        public double Step;
        public Func<bool> Enabled = () => true;
        /// <summary>Shape of the focus frame: a circle of this size in the middle of the element, else its bounds with rounded corners.</summary>
        public double Round, Radius = 10;
        /// <summary>The circle is at the top of the element, a name can follow below it.</summary>
        /// <summary>How far the frame stands off the bounds of the element.</summary>
        public double PadX = 1, PadY = 1;

        /// <summary>The description of the element, made on the first call.</summary>
        public static Access Add(FrameworkElement el)
        {
            if (Of(el) is Access a) return a;
            el.SetValue(OfProperty, a = new Access());
            el.Focusable = true;
            el.FocusVisualStyle = null;   // the window draws its own frame around what has the focus
            return a;
        }

        public static void Change(FrameworkElement el, double value)
        {
            var a = Of(el);
            if (a?.Value == null || !a.Enabled()) return;
            double old = a.Value();
            a.SetValue(Math.Clamp(value, 0, 1));
            UIElementAutomationPeer.FromElement(el)?.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, Math.Round(old * 100 * a.Max), Math.Round(a.Value() * 100 * a.Max));
        }

        public static void Do(FrameworkElement el)
        {
            var a = Of(el);
            if (a?.Press == null || !a.Enabled()) return;
            var peer = UIElementAutomationPeer.FromElement(el);
            string name = peer?.GetName();
            bool? on = a.On?.Invoke();
            a.Press();
            if (peer == null) return;
            if (on is bool was && a.On() != was) peer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, State(was), State(!was));
            if (peer.GetName() != name) peer.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, name, peer.GetName());
        }

        static ToggleState State(bool on) => on ? ToggleState.On : ToggleState.Off;

        public static AutomationPeer Peer(FrameworkElement el) => Of(el) is Access a ? new AccessPeer(el, a) : null;

        sealed class AccessPeer : FrameworkElementAutomationPeer, IInvokeProvider, IToggleProvider, IRangeValueProvider
        {
            readonly FrameworkElement _el;
            readonly Access _a;
            public AccessPeer(FrameworkElement el, Access a) : base(el) { _el = el; _a = a; }

            protected override string GetNameCore() => _a.Name?.Invoke() ?? base.GetNameCore();
            protected override string GetClassNameCore() => "EdgeMixer";
            protected override bool IsEnabledCore() => _a.Enabled();
            protected override List<AutomationPeer> GetChildrenCore() => null;   // the name says it all
            protected override AutomationControlType GetAutomationControlTypeCore() =>
                _a.Value != null ? AutomationControlType.Slider
                : _a.On != null ? AutomationControlType.CheckBox
                : _a.Press == null ? AutomationControlType.Text
                : AutomationControlType.Button;

            public override object GetPattern(PatternInterface p) => p switch
            {
                PatternInterface.Invoke when _a.Press != null && _a.On == null => this,
                PatternInterface.Toggle when _a.On != null => this,
                PatternInterface.RangeValue when _a.Value != null => this,
                _ => base.GetPattern(p),
            };

            // a screen reader waits for these calls, so the work is done after they return
            void Later(Action act)
            {
                if (!_a.Enabled()) throw new ElementNotEnabledException();
                _el.Dispatcher.BeginInvoke(act);
            }
            public void Invoke() => Later(() => Do(_el));
            public void Toggle() => Later(() => Do(_el));
            public ToggleState ToggleState => State(_a.On());
            public void SetValue(double v) => Later(() => Change(_el, v / 100 / _a.Max));
            public double Value => Math.Round(_a.Value() * 100 * _a.Max);
            public bool IsReadOnly => !_a.Enabled();
            public double Minimum => 0;
            public double Maximum => 100 * _a.Max;
            public double SmallChange => _a.Step > 0 ? _a.Step * 100 : 1;
            public double LargeChange => 10 * SmallChange;
        }
    }

    public class AGrid : Grid { protected override AutomationPeer OnCreateAutomationPeer() => Access.Peer(this); }
    public class ABorder : Border { protected override AutomationPeer OnCreateAutomationPeer() => Access.Peer(this); }
    public class ADock : DockPanel { protected override AutomationPeer OnCreateAutomationPeer() => Access.Peer(this); }
}
