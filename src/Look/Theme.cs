using System;
using System.Windows;
using System.Windows.Media;

namespace EdgeMixer
{
    /// <summary>
    /// Layout tokens. One spacing scale for the whole app:
    ///   G      — padding between an element and the border of its container;
    ///   Gap    — spacing between items inside one group;
    ///   Group  — spacing between different groups;
    /// and nested radii follow R(outer) = R(inner) + G, so curves stay concentric.
    /// </summary>
    public static class Dim
    {
        public const double G = 14;
        public const double Gap = 10;
        public const double Group = 18;
        public const double Tight = 5;          // label and its own control
        // Every card: the same room at the rounded, the upper and the lower edge, and less of it between the parts inside, or a
        // part belongs to the edge more than to its neighbour. Measured to what the eye sees: letters, a picture, a line.
        public const double CardEdge = 24, CardInside = 16;
        // The big panels alike: CardEdge above the letters of the title and from them to the list, CardInside down to the button
        public const double PanelTop = 18, PanelBody = PanelTop + Button + 18, PanelFooter = CardInside + Ring + G;
        // a frame stands in line with the title, CardEdge from the rounded side and G from the other; CardInside to its text
        public const double FramePad = CardInside;
        // between two frames where one follows the other directly, and their corners; a caption keeps CardInside to the next frame
        public const double FrameGap = 8, FrameRadius = 14;

        public const double Ring = 46;          // every round control: app rings, master ring, gear
        public const double RingStroke = 3.5;
        public const double RingIcon = 23;
        public const double RingLabel = 17;     // height of the "73%" line
        public const double ItemH = Ring;                    // rings carry no label

        public const double ColW = G + Ring + G;            // 74
        public const double ColRadius = Ring / 2 + G;       // 37 — concentric with the rings

        public const double Button = 28;                    // small icon buttons (pin, close, mute)
        public const double TextButton = 32, TextButtonPad = 18;   // a button with a word on it, a capsule
        public const double CardRadius = Button / 2 + 14;   // 28 — concentric with the pin button (card padding 14)
        public const double PanelRadius = Ring / 2 + G;     // 37 — concentric with the save pill / gear

        public const double Seg = 32, SegPad = 3, SegPillRadius = 9;
        public const double SegRadius = SegPillRadius + SegPad;  // 12

        public const double JointFillet = 18;
        public const double EdgeFillet = 20;
    }

    /// <summary>Colour themes. Brushes are shared and mutable, so switching re-colours everything live.</summary>
    public static class Theme
    {
        public static readonly SolidColorBrush Bg = new SolidColorBrush();
        // Text colours follow Apple's semantic label colours (light: #3C3C43, dark: #EBEBF5 at reduced opacity):
        /// <summary>Primary Label: titles, section titles, body text.</summary>
        public static readonly SolidColorBrush Text = new SolidColorBrush();
        /// <summary>Secondary Label: explanations and secondary values. 60 % in dark mode; 78 % in light mode, where Apple's
        /// 60 % gives small text a contrast of only 3.3 instead of 4.5.</summary>
        public static readonly SolidColorBrush Text2 = new SolidColorBrush();
        /// <summary>The value at the end of a row: solid #ACACAC in the dark theme, a little more contrast than <see cref="Text2"/>, which it is everywhere else.</summary>
        public static readonly SolidColorBrush Value = new SolidColorBrush();
        /// <summary>The names of the groups in the settings and other small words that name something: solid #9A9A9A in the dark theme, <see cref="Text2"/> elsewhere.</summary>
        public static readonly SolidColorBrush Caption = new SolidColorBrush();
        /// <summary>Tertiary Label (30%): less important text and idle glyphs.</summary>
        public static readonly SolidColorBrush Text3 = new SolidColorBrush();
        /// <summary>Quaternary Label (18%): barely visible text.</summary>
        public static readonly SolidColorBrush Text4 = new SolidColorBrush();
        /// <summary>Strong graphics — icons, ring arcs and slider fill of single-colour apps, check marks. White in
        /// dark mode; in light mode a soft graphite #4A4A50 instead of pure black, which is reserved for text.
        /// Still clearly darker than the greys (track #E4E4E9, Secondary Label ≈ #8A8A8E).</summary>
        public static readonly SolidColorBrush Ink = new SolidColorBrush();
        /// <summary>Placeholder Text (30%).</summary>
        /// <summary>Text on a fill of <see cref="Ink"/>.</summary>
        public static readonly SolidColorBrush OnInk = new SolidColorBrush();
        public static readonly SolidColorBrush Placeholder = new SolidColorBrush();
        public static readonly SolidColorBrush Track = new SolidColorBrush();
        public static readonly SolidColorBrush Disc = new SolidColorBrush();
        public static readonly SolidColorBrush Chip = new SolidColorBrush();
        public static readonly SolidColorBrush ChipHover = new SolidColorBrush();
        public static readonly SolidColorBrush Seg = new SolidColorBrush();
        public static readonly SolidColorBrush SegPill = new SolidColorBrush();
        public static readonly SolidColorBrush Line = new SolidColorBrush();
        /// <summary>The two kinds of buttons with a word on them. The main one, for what the owner of the computer came for ("Обновить"), is light grey
        /// in the dark theme; the second one, for everything else ("Позже"), is dark with the usual text.</summary>
        public static readonly SolidColorBrush BtnBg = new SolidColorBrush(), BtnHover = new SolidColorBrush(), BtnPress = new SolidColorBrush(), BtnFg = new SolidColorBrush();
        public static readonly SolidColorBrush SideBg = new SolidColorBrush(), SideHover = new SolidColorBrush(), SidePress = new SolidColorBrush();
        public static readonly SolidColorBrush Knob = new SolidColorBrush();
        public static readonly SolidColorBrush Dot = new SolidColorBrush();
        /// <summary>Other (not default) output devices in the card: Secondary Label.</summary>
        public static readonly SolidColorBrush TabIdle = new SolidColorBrush();
        /// <summary>iOS-style grouped list: the rounded cell background and the hairline between rows.</summary>
        public static readonly SolidColorBrush Cell = new SolidColorBrush();
        /// <summary>The frame of a device and the ring in it: in the dark theme the frame of every group, on glass a lighter one, where a dark one would not be seen.</summary>
        public static readonly SolidColorBrush DeviceCell = new SolidColorBrush(), DeviceTrack = new SolidColorBrush();
        public static readonly SolidColorBrush CellHover = new SolidColorBrush();
        /// <summary>A row while it is pressed. Only the dark theme has a colour of its own for it, elsewhere it stays as under the pointer.</summary>
        public static readonly SolidColorBrush CellPress = new SolidColorBrush();
        /// <summary>What a background that is <paramref name="lit"/> under the pointer becomes while it is pressed.</summary>
        public static Brush Pressed(Brush lit) => lit == Veil ? VeilPress : Current == 0 ? CellPress : lit;
        /// <summary>A row under the pointer that lies on the card itself or on the gradient of the player, not in a frame: what is under it shows through.
        /// White at 5 % keeps white text on the brightest gradient at 4.5 : 1.</summary>
        public static readonly SolidColorBrush Veil = new SolidColorBrush(), VeilPress = new SolidColorBrush();
        /// <summary>A key of a shortcut: seen on a row at rest, under the pointer and pressed.</summary>
        public static readonly SolidColorBrush Keycap = new SolidColorBrush();
        public static readonly SolidColorBrush Sep = new SolidColorBrush();

        /// <summary>The blue of the logo: the ring of a VPN that is on, the dot of a new version.</summary>
        public static readonly SolidColorBrush Accent = new SolidColorBrush();
        /// <summary>A switch that is on or off: solid greys. The knob is white, in the dark theme grey while it is off. On a light ground the darker one is on, so that it stands out there too.</summary>
        public static readonly SolidColorBrush ToggleOn = new SolidColorBrush();
        /// <summary>The charge of a device that is not low.</summary>
        public static readonly SolidColorBrush Charge = new SolidColorBrush();
        public static readonly SolidColorBrush ToggleOff = new SolidColorBrush();
        public static readonly SolidColorBrush BatteryLow = new SolidColorBrush();
        /// <summary>The same red for text.</summary>
        public static readonly SolidColorBrush Warning = new SolidColorBrush();
        /// <summary>The line of a slider. In the light theme darker than the rings, or it is lost on white.</summary>
        public static readonly SolidColorBrush Rail = new SolidColorBrush();
        /// <summary>The whole of a limit in "Лимиты AI", under the part that is spent.</summary>
        public static readonly SolidColorBrush LimitRail = new SolidColorBrush();
        /// <summary>The same two over the gradient of the player: a second line of text, with the symbols at rest, and the line of a slider.</summary>
        public static readonly SolidColorBrush ArtText2 = new SolidColorBrush(), ArtRail = new SolidColorBrush();
        /// <summary>The name of an app without sound: as grey as its knob, darker on white so that it stays readable.</summary>
        public static Color MutedName => HighContrast ? Text3.Color : Current == 2 ? C(0x6E6E73) : C(0x8E8E93);
        /// <summary>The filled part of a muted slider: it must stay darker than <see cref="Rail"/> in the light theme.</summary>
        public static Color MutedFill(Color usual) => Current == 2 ? C(0x8A8A90) : HighContrast ? Text3.Color : usual;
        /// <summary>Text and symbols on a fill of <see cref="Knob"/>.</summary>
        public static Color OnKnob => HighContrast ? Bg.Color : Current == 2 ? Colors.White : Colors.Black;
        /// <summary>Ring of an app with a colourless icon: apart from the system volume (Ink) and from a muted app (Text3).</summary>
        public static Color Neutral => Current == 2 ? C(0x7C808A) : C(0xAEB2BA);   // both pass through Visible

        public static int Current { get; private set; } = -1;
        public static event Action Changed;

        /// <summary>The dot of the folded handle.</summary>
        public static Color HandleDot => HighContrast ? Text.Color : Current == 2 ? C(0x3A3A3A) : Colors.White;
        /// <summary>A strip of glass as thin as the folded handle cannot be seen, so it is painted: 3 : 1 to black and to white behind it, and to the white dot on it.</summary>
        public static readonly Color HandleGlass = C(0x6A6A6A);
        public const double HandleGlassTint = 0.85;

        /// <summary>"Стекло": a see-through dark panel.</summary>
        public static bool Glass => Current == 3;
        /// <summary>Fill of the panel's body.</summary>
        public static readonly SolidColorBrush Body = new SolidColorBrush();
        /// <summary>Background of a section of the settings.</summary>
        public static readonly SolidColorBrush Page = new SolidColorBrush();

        /// <summary>The frame around what has the keyboard focus.</summary>
        public static readonly SolidColorBrush Focus = new SolidColorBrush();

        static readonly System.Collections.Generic.Dictionary<(Color, double), Color> Darker = new System.Collections.Generic.Dictionary<(Color, double), Color>();

        /// <summary>The colour of an app for text on a cell, with a contrast of at least 4.5: darker in the light theme,
        /// lighter in the dark ones.</summary>
        public static Color VisibleText(Color c)
        {
            if (HighContrast) return Text.Color;
            if (Current == 2) return Visible(c, 4.5);
            var d = c;
            for (double k = 0; k < 1 && Contrast(d, C(0x1A1A1A)) < 4.5; k += 0.02) d = Ui.Mix(c, Colors.White, k);
            return d;
        }

        /// <summary>The colour of an app on the current theme. The bright ones (yellow, green, cyan) nearly vanish on
        /// white, so the light theme darkens them, keeping the hue, until they reach the contrast: 3 for graphics, 4.5 for text.</summary>
        public static Color Visible(Color c, double contrast = 3)
        {
            if (HighContrast) return Focus.Color;   // the one accent of the scheme
            if (Current != 2) return c;
            if (Darker.TryGetValue((c, contrast), out var d)) return d;
            d = c;
            for (double k = 1; k > 0 && Contrast(d, C(0xF2F2F5)) < contrast; k -= 0.01)   // the cell is the darker background
                d = Color.FromRgb((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k));
            return Darker[(c, contrast)] = d;
        }

        /// <summary>WCAG contrast of two opaque colours, 1…21.</summary>
        public static double Contrast(Color a, Color b)
        {
            static double P(byte v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            static double L(Color c) => 0.2126 * P(c.R) + 0.7152 * P(c.G) + 0.0722 * P(c.B);
            double x = L(a), y = L(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        /// <summary>The setting that follows Windows. It is never <see cref="Current"/>: that is the theme it stands for now.</summary>
        public const int AsWindows = 4;

        /// <summary>Windows draws its own parts, the taskbar and the flyouts beside this panel, light.</summary>
        internal static Func<bool> WindowsLight = () =>
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false);
                return key?.GetValue("SystemUsesLightTheme") is int v && v != 0;
            }
            catch (Exception ex) { Log.Error("Theme.WindowsLight", ex); return false; }
        };

        /// <summary>The high contrast of Windows is on: its colours go before the theme the user chose here.</summary>
        public static bool HighContrast => Current == Contrasty;
        public const int Contrasty = 5;
        internal static Func<bool> WindowsContrast = () => SystemParameters.HighContrast;
        /// <summary>Background, text, accent, text on the accent and disabled text of the scheme.</summary>
        internal static Func<(Color Bg, Color Text, Color High, Color OnHigh, Color Grey)> Scheme = () =>
            (SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor, SystemColors.GrayTextColor);

        /// <summary>The theme to draw for a value of the setting.</summary>
        public static int Resolve(int setting) => WindowsContrast() ? Contrasty : setting != AsWindows ? setting : WindowsLight() ? 2 : 0;

        static Color A(uint rgb, double a) { var c = C(rgb); c.A = (byte)Math.Round(255 * a); return c; }

        static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

        /// <summary>0 — dark (base #121212), 2 — light (white), 3 — glass, 5 — the high contrast of Windows. Any other value is dark.</summary>
        public static void Apply(int theme)
        {
            Current = theme;
            switch (theme)
            {
                case Contrasty: break;   // below
                case 2: // white (light mode): text is the iOS light labels — #000000 and #3C3C43 at 78 / 30 / 18 %
                    Set(bg: 0xFFFFFF, track: 0xE4E4E9, disc: 0xF3F3F6,
                        chip: 0xF0F0F3, chipHover: 0xE5E5EA, seg: 0xEEEEF1, segPill: 0xFFFFFF, line: 0xEBEBEF,
                        btnBg: 0x3A3A40, btnHover: 0x4C4C52, btnPress: 0x2C2C30, btnFg: 0xFFFFFF, knob: 0x3A3A40, dot: 0xC9C9CF);
                    SetCells(cell: 0xF2F2F5, cellHover: 0xE9E9EE, sep: 0xE0E0E6);
                    SetSide(C(0xE4E4E9), C(0xDDDDDD), C(0xC9C9CF));   // the chip is as light as the frame the button stands in
                    break;
                case 3: // glass: white and black with transparency, so the blurred background shows through
                    Set(bg: 0x000000, track: 0, disc: 0, chip: 0, chipHover: 0, seg: 0, segPill: 0, line: 0,
                        btnBg: 0x9A9A9A, btnHover: 0xACACAC, btnPress: 0x8A8A8A, btnFg: 0x121212, knob: 0xFFFFFF, dot: 0);
                    Track.Color = A(0xFFFFFF, 0.2); Disc.Color = A(0x000000, 0.2); Dot.Color = A(0xFFFFFF, 0.5);
                    Chip.Color = Seg.Color = Line.Color = A(0xFFFFFF, 0.16); ChipHover.Color = SegPill.Color = A(0xFFFFFF, 0.24);
                    Cell.Color = A(0x000000, 0.2); CellHover.Color = A(0xFFFFFF, 0.1); Sep.Color = A(0xFFFFFF, 0.14);
                    SetSide(A(0xFFFFFF, 0.16), A(0xFFFFFF, 0.2), A(0xFFFFFF, 0.24));
                    break;
                default: // black
                    Current = 0;
                    Set(bg: 0x121212, track: 0x2C2C30, disc: 0x1B1B1D,
                        chip: 0x242424, chipHover: 0x323235, seg: 0x1A1A1C, segPill: 0x323235, line: 0x2A2A2D,
                        btnBg: 0x9A9A9A, btnHover: 0xACACAC, btnPress: 0x8A8A8A, btnFg: 0x121212, knob: 0xFFFFFF, dot: 0x3A3A40);
                    SetCells(cell: 0x1A1A1A, cellHover: 0x242424, sep: 0x343437);
                    SetSide(C(0x242424), C(0x292929), C(0x303030));
                    break;
            }
            SetLabels(dark: Current != 2);   // dark theme is dark mode, white is light mode
            Rail.Color = Current == 2 ? C(0xBEBEC6) : Track.Color;
            ToggleKnob = ToggleKnobOn = Colors.White;
            if (Current == 0)   // calmer ones, for the dark theme alone
            {
                ToggleOn.Color = C(0x6A6A6A); ToggleOff.Color = C(0x303030);
                ToggleKnob = C(0x9A9A9A);
            }
            if (HighContrast) SetScheme();
            Warning.Color = VisibleText(BatteryLow.Color);
            Body.Color = Bg.Color;
            Page.Color = Glass ? Colors.Transparent : Bg.Color;
            if (Glass)
            {
                Text2.Color = TabIdle.Color = A(0xFFFFFF, 0.9);   // 4.5 : 1 even over a white window
                Text3.Color = A(0xFFFFFF, 0.5);
                ToggleOff.Color = C(0x5A5A5A);   // over a white window the glass is about #3B3B3B: the grey of the dark theme would be lost in it
            }
            bool plain = HighContrast || Current == 2;
            ArtText2.Color = HighContrast ? Text2.Color : plain ? C(0x3C3C43) : A(0xFFFFFF, 0.94);
            LimitRail.Color = Current == 0 ? C(0x3A3A3A) : Rail.Color;
            ArtRail.Color = plain ? Rail.Color : A(0xFFFFFF, 0.28);
            DeviceCell.Color = plain ? Cell.Color : Glass ? A(0xFFFFFF, 0.09) : C(0x1A1A1A);
            DeviceTrack.Color = plain ? Track.Color : A(0xFFFFFF, 0.2);
            Value.Color = Current == 0 ? C(0xACACAC) : Text2.Color;
            Caption.Color = Current == 0 ? C(0x9A9A9A) : Text2.Color;
            Keycap.Color = HighContrast ? ChipHover.Color : Glass ? Chip.Color : C(Current == 2 ? 0xDDDDDDu : 0x303030u);
            CellPress.Color = Current == 0 ? C(0x292929) : CellHover.Color;
            Veil.Color = HighContrast ? CellHover.Color : Current == 2 ? A(0x000000, 0.04) : A(0xFFFFFF, 0.05);
            VeilPress.Color = Current == 0 ? A(0xFFFFFF, 0.08) : Veil.Color;
            Changed?.Invoke();
        }

        /// <summary>The round part of a switch, off and on.</summary>
        public static Color ToggleKnob { get; private set; } = Colors.White;
        public static Color ToggleKnobOn { get; private set; } = Colors.White;

        /// <summary>Only the colours of the scheme and, for surfaces, steps between its background and its text.</summary>
        static void SetScheme()
        {
            var (bg, text, high, onHigh, grey) = Scheme();
            Color Step(double t) => Ui.Mix(bg, text, t);
            if (Contrast(high, bg) < 3) (high, onHigh) = (text, bg);   // some schemes mark with a colour close to the background
            Bg.Color = Disc.Color = bg;
            Text.Color = Text2.Color = TabIdle.Color = Ink.Color = Knob.Color = Dot.Color = BtnBg.Color = text;
            Text3.Color = Text4.Color = Placeholder.Color = grey;
            OnInk.Color = BtnFg.Color = bg;
            Focus.Color = Accent.Color = ToggleOn.Color = Charge.Color = BatteryLow.Color = high;
            Cell.Color = Step(0.08); Seg.Color = Step(0.1); Chip.Color = Step(0.15); CellHover.Color = Step(0.18);
            ChipHover.Color = SegPill.Color = Step(0.28);
            double line = 0.3;
            while (line < 1 && Contrast(Step(line), Cell.Color) < 3) line += 0.02;
            Track.Color = Rail.Color = ToggleOff.Color = Step(line);
            Line.Color = Sep.Color = Step(line); BtnHover.Color = Step(0.85); BtnPress.Color = Step(0.75);
            SetSide(Step(0.15), Step(0.22), Step(0.28));
            ToggleKnob = text; ToggleKnobOn = onHigh;
        }

        static void SetLabels(bool dark)
        {
            byte r = dark ? (byte)0xEB : (byte)0x3C, g = dark ? (byte)0xEB : (byte)0x3C, b = dark ? (byte)0xF5 : (byte)0x43;
            Text.Color = dark ? Colors.White : Colors.Black;
            Text2.Color = Color.FromArgb(dark ? (byte)153 : (byte)199, r, g, b);   // 60 % / 78 %
            Text3.Color = Color.FromArgb(77, r, g, b);         // 30 %
            Text4.Color = Color.FromArgb(46, r, g, b);         // 18 %
            Placeholder.Color = Color.FromArgb(77, r, g, b);   // 30 %
            TabIdle.Color = Text2.Color;
            OnInk.Color = dark ? Color.FromRgb(0x14, 0x14, 0x16) : Colors.White;
            Ink.Color = dark ? Colors.White : Color.FromRgb(0x4A, 0x4A, 0x50);
            Focus.Color = C(dark ? 0x4DA3FFu : 0x0066CCu);
            Accent.Color = C(0x4259FF);
            ToggleOn.Color = C(dark ? 0x9A9A9Au : 0x3A3A3Au);
            Charge.Color = C(dark ? 0x30D158u : 0x34C759u);
            ToggleOff.Color = C(dark ? 0x3A3A3Au : 0x8A8A8Au);   // 3 : 1 on a light cell
            BatteryLow.Color = C(dark ? 0xFF453Au : 0xFF3B30u);
        }

        static void SetSide(Color rest, Color hover, Color press) { SideBg.Color = rest; SideHover.Color = hover; SidePress.Color = press; }

        static void SetCells(uint cell, uint cellHover, uint sep)
        {
            Cell.Color = C(cell); CellHover.Color = C(cellHover); Sep.Color = C(sep);
        }

        static void Set(uint bg, uint track, uint disc, uint chip, uint chipHover,
                        uint seg, uint segPill, uint line, uint btnBg, uint btnHover, uint btnPress, uint btnFg, uint knob, uint dot)
        {
            Bg.Color = C(bg);   // text colours come only from the semantic labels in SetLabels
            Track.Color = C(track); Disc.Color = C(disc); Chip.Color = C(chip); ChipHover.Color = C(chipHover);
            Seg.Color = C(seg); SegPill.Color = C(segPill); Line.Color = C(line);
            BtnBg.Color = C(btnBg); BtnHover.Color = C(btnHover); BtnPress.Color = C(btnPress); BtnFg.Color = C(btnFg);
            Knob.Color = C(knob); Dot.Color = C(dot);
        }
    }
}
