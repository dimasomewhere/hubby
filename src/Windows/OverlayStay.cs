using System;
using System.Windows;

namespace EdgeMixer
{
    /// <summary>
    /// "Отображать всегда": the column stays at the edge. Cards and windows open and close as usual, only the last step, folding into the handle, is left out.
    /// While nobody is at it the column rests: nothing in it moves by itself, and it is drawn again only when something has changed.
    /// A game or a film on the whole screen folds it; it comes back afterwards.
    /// </summary>
    public sealed partial class OverlayWindow
    {
        bool _taken;   // something covers the whole screen of the panel
        bool _rest;    // open, and nobody is at it
        bool Stays => _settings.AlwaysShown && !_taken;

        /// <summary>The user is done with the panel.</summary>
        void Fold() => Collapse(Stays);

        /// <summary>Someone is at the resting column.</summary>
        void Rouse()
        {
            _rest = false;
            _audio.Microphones.Open();
            StartHints();
            WatchAi(true);
            Wake();
        }

        /// <summary>Called again and again. It never takes the focus and gives no hints: nobody has asked for it.</summary>
        void KeepShown(Func<bool> taken)
        {
            if (!_settings.AlwaysShown) { _taken = false; return; }
            _taken = taken();
            if (_taken || _expanded) return;   // PollAt folds it once the pointer is away
            Expand(quiet: true);
        }

        void SwitchShown(bool on)
        {
            _settings.AlwaysShown = on;
            if (!on) _taken = false;   // it folds as soon as the pointer is away
        }
    }
}
