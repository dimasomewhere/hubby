using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace EdgeMixer
{
    /// <summary>
    /// The keys of a shortcut as people read them. In the settings file they stay as WPF names them ("Win+Alt+Oem3");
    /// a name is looked up by the value of the key, not by that word, since many keys have two of them (Oem3 and
    /// OemTilde, Next and PageDown) and either may be in the file.
    /// </summary>
    static class KeyNames
    {
        /// <summary>"Win+Alt+Oem3" → "Win", "Alt", "`"; nothing for a shortcut that is switched off.</summary>
        public static string[] Of(string keys) =>
            string.IsNullOrEmpty(keys) ? Array.Empty<string>() : keys.Split('+').Select(k => Enum.TryParse(k, out Key key) ? Of(key) : k).ToArray();

        /// <summary>A mark such as ` or = : small in its line, so a keycap draws it larger than letters.</summary>
        public static bool IsMark(string name) => name.Length == 1 && !char.IsLetterOrDigit(name[0]);

        public static string Of(Key key)
        {
            if (key is >= Key.D0 and <= Key.D9) return ((char)('0' + (key - Key.D0))).ToString();
            if (key is >= Key.NumPad0 and <= Key.NumPad9) return "Num " + (key - Key.NumPad0);
            if (key is >= Key.A and <= Key.Z or >= Key.F1 and <= Key.F24) return key.ToString();
            return Named.TryGetValue(key, out var name) ? name : key == Key.Space ? Loc.S("Пробел", "Space") : key.ToString();
        }

        static readonly Dictionary<Key, string> Named = new Dictionary<Key, string>
        {
            // punctuation, as it is printed on a US keyboard
            [Key.Oem3] = "`", [Key.OemMinus] = "-", [Key.OemPlus] = "=", [Key.Oem4] = "[", [Key.Oem6] = "]", [Key.Oem5] = "\\", [Key.Oem102] = "\\",
            [Key.Oem1] = ";", [Key.OemQuotes] = "'", [Key.OemComma] = ",", [Key.OemPeriod] = ".", [Key.OemQuestion] = "/",
            [Key.Oem8] = "`", [Key.AbntC1] = "/",   // the British and the Brazilian keyboard

            [Key.Return] = "Enter", [Key.Back] = "Backspace", [Key.Tab] = "Tab", [Key.Escape] = "Esc", [Key.Capital] = "Caps",
            [Key.Snapshot] = "PrtSc", [Key.Scroll] = "ScrLk", [Key.Pause] = "Pause", [Key.Cancel] = "Break", [Key.Apps] = "Menu", [Key.Sleep] = "Sleep",
            [Key.Prior] = "PgUp", [Key.Next] = "PgDn", [Key.Home] = "Home", [Key.End] = "End", [Key.Insert] = "Ins", [Key.Delete] = "Del",
            [Key.Up] = "↑", [Key.Down] = "↓", [Key.Left] = "←", [Key.Right] = "→",

            [Key.NumLock] = "NumLk", [Key.Multiply] = "Num *", [Key.Add] = "Num +", [Key.Subtract] = "Num -", [Key.Divide] = "Num /",
            [Key.Decimal] = "Num .", [Key.AbntC2] = "Num .", [Key.Separator] = "Num ,", [Key.Clear] = "Clear",

            [Key.MediaPlayPause] = "Play", [Key.MediaNextTrack] = "Next", [Key.MediaPreviousTrack] = "Prev", [Key.MediaStop] = "Stop",
            [Key.VolumeUp] = "Vol +", [Key.VolumeDown] = "Vol -", [Key.VolumeMute] = "Mute",
            [Key.BrowserBack] = "Web Back", [Key.BrowserForward] = "Web Next", [Key.BrowserRefresh] = "Web Refresh", [Key.BrowserStop] = "Web Stop",
            [Key.BrowserSearch] = "Web Search", [Key.BrowserFavorites] = "Web Fav", [Key.BrowserHome] = "Web Home",
            [Key.LaunchMail] = "Mail", [Key.SelectMedia] = "Media", [Key.LaunchApplication1] = "App 1", [Key.LaunchApplication2] = "App 2",

            // Japanese and Korean keyboards; WPF gives several of these the names of old terminals
            [Key.KanaMode] = "Kana", [Key.JunjaMode] = "Junja", [Key.FinalMode] = "Final", [Key.HanjaMode] = "Hanja",
            [Key.ImeConvert] = "Convert", [Key.ImeNonConvert] = "NonConv", [Key.ImeAccept] = "Accept", [Key.ImeModeChange] = "Mode", [Key.ImeProcessed] = "IME",
            [Key.OemAttn] = "Alnum", [Key.OemFinish] = "Katakana", [Key.OemCopy] = "Hiragana", [Key.OemAuto] = "Half", [Key.OemEnlw] = "Full", [Key.OemBackTab] = "Romaji",
            [Key.Attn] = "Attn", [Key.CrSel] = "CrSel", [Key.ExSel] = "ExSel", [Key.EraseEof] = "ErEOF", [Key.Play] = "Play", [Key.Zoom] = "Zoom",
            [Key.NoName] = "NoName", [Key.Pa1] = "PA1", [Key.OemClear] = "Clear",
            [Key.LineFeed] = "LF", [Key.Select] = "Select", [Key.Print] = "Print", [Key.Execute] = "Exec", [Key.Help] = "Help",
        };
    }
}
