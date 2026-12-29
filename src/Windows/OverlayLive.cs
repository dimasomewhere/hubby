using System;
using System.Linq;
using System.Windows;

namespace EdgeMixer
{
    /// <summary>
    /// The open panel follows what happens outside: apps, the player, devices. Everything goes through <see cref="Renew"/>. What is under the pointer
    /// stays there, and while a button is held or a menu is open the change waits and comes right after it.
    /// </summary>
    public sealed partial class OverlayWindow
    {
        bool _owed, _listsOwed;

        /// <summary>Something is pressed or dragged, or a menu is open: nothing may change places now.</summary>
        bool Held => Dragging || _menuOpen || _ownOpen;

        /// <summary>The rings, the player and the open window as things are now.</summary>
        void Renew()
        {
            if (Held)
            {
                _owed = true;
                SyncPlayer();   // the next song of the same app is shown all the same
                return;
            }
            _owed = false;
            SyncPlayer();   // first: an app that comes back has the place of the player at once
            SyncItems();
            RenewPage();
        }

        void PayOwed()
        {
            if (_listsOwed && !Dragging) { _listsOwed = false; RefreshDeviceList(); }
            if (_owed && !Held && _expanded) Renew();
        }

        DateTime _browsersAt;

        /// <summary>The pages of the settings with a list of what is connected or installed.</summary>
        void RenewPage()
        {
            if (_big != Big.Settings) return;
            if (_subPage == _placePage) FillMonitors();
            else if (_subPage == _playerPage && DateTime.Now - _browsersAt > TimeSpan.FromSeconds(3))
            {
                _browsersAt = DateTime.Now;
                FillBrowsers();
            }
            if (_focus != null && !_root.IsAncestorOf(_focus)) FocusOn(_navBack);   // its row was made anew
        }

        // ---- what is under the pointer stays there ----

        /// <summary>How far the column is moved from its usual place, so that the ring with the open card does not move. It goes back once the pointer is away.</summary>
        double _shift;
        bool _inColumn;   // the pointer is on the column

        /// <summary>The centre of a column this high, on the screen.</summary>
        double ColumnCentre(double h)
        {
            double cy = Math.Min(ColumnBottom() + _shift, WinH - 10) - h / 2;
            return Math.Clamp(cy, 10 + h / 2, Math.Max(10 + h / 2, WinH - 10 - h / 2));
        }

        /// <summary>Where the ring or the player with the open card stands in the column; null: there is none.</summary>
        double? InColumn() => !_expanded || PanelOpen ? null : _hovered is { Removing: false } it ? it.Offset.Target : _extra == Extra.Player ? _playerOff.Target : null;

        double? Standing() => InColumn() is double at ? ColumnCentre(ColumnNow) - ColumnNow / 2 + at : null;

        void KeepStanding(double? stood)
        {
            if (stood is not double y || InColumn() is not double at) return;
            _shift = y - at + ColumnNow - ColumnBottom();
            // the screen ends: the ring goes from under the pointer, its card stays until the pointer moves
            if (Math.Abs(Standing().Value - y) > 1) _restAt = _pointer;
        }

        Point _pointer;
        Point? _restAt;

        /// <summary>The rings have moved under a pointer that rests: it has chosen nothing.</summary>
        bool Resting(Point pt)
        {
            _pointer = pt;
            if (_restAt is Point at && (pt - at).Length > 4) _restAt = null;
            return _restAt != null;
        }
    }
}
