using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace EdgeMixer
{
    /// <summary>
    /// The UI language, switched live by the "Язык / Language" setting. Every visible string is written as a
    /// Russian/English pair at its call site; the other languages are looked up in <see cref="Translations"/> by the
    /// English text. <see cref="S"/> picks one now, <see cref="Bind"/> and <see cref="Name"/> also re-pick it when the
    /// language changes.
    /// </summary>
    public static class Loc
    {
        /// <summary>The code kept in the settings, the language's own name and its Windows culture. (The mark after "(Brasil)"
        /// keeps the bracket in its place among Arabic.)</summary>
        public static readonly (string code, string name, string culture)[] Languages =
        {
            ("ru", "Русский", "ru-RU"), ("en", "English", "en-US"),
            ("de", "Deutsch", "de-DE"), ("es", "Español", "es-ES"), ("fr", "Français", "fr-FR"), ("it", "Italiano", "it-IT"),
            ("pt", "Português (Brasil)\u200E", "pt-BR"), ("ar", "العربية", "ar-SA"), ("zh", "简体中文", "zh-CN"), ("ja", "日本語", "ja-JP"),
        };

        /// <summary>The languages kept in <see cref="Translations"/>, in the order of its columns.</summary>
        public static readonly string[] Extra = Languages.Skip(2).Select(l => l.code).ToArray();

        static int _index;

        public static string Lang => Languages[_index].code;
        public static string NativeName => Languages[_index].name;
        public static CultureInfo Culture => CultureInfo.GetCultureInfo(Languages[_index].culture);
        /// <summary>Arabic is written from right to left.</summary>
        public static bool Rtl => Lang == "ar";
        public static FlowDirection Direction => Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        public static event Action Changed;

        public static bool Known(string code) => Languages.Any(l => l.code == code);

        /// <summary>The language Windows shows its own interface in, if the app has it; English otherwise.</summary>
        public static string FromWindows() => FromCulture(CultureInfo.CurrentUICulture);

        public static string FromCulture(CultureInfo c)
        {
            string code = c.TwoLetterISOLanguageName;
            return Known(code) ? code : "en";
        }

        public static void Set(string code)
        {
            int i = Array.FindIndex(Languages, l => l.code == code);
            if (i < 0 || i == _index) return;
            _index = i;
            Changed?.Invoke();
        }

        public static string S(string ru, string en) =>
            _index == 0 ? ru : _index > 1 && Translations.All.TryGetValue(en, out var t) ? t[_index - 2] : en;

        /// <summary>Sets the text now and again on every language change.</summary>
        public static T Bind<T>(T tb, string ru, string en) where T : TextBlock
        {
            tb.Text = S(ru, en);
            Changed += () => tb.Text = S(ru, en);
            return tb;
        }

        /// <summary>Spoken name for screen readers, kept in the current language.</summary>
        public static void Name(DependencyObject o, string ru, string en)
        {
            AutomationProperties.SetName(o, S(ru, en));
            Changed += () => AutomationProperties.SetName(o, S(ru, en));
        }

        /// <summary>Mirrors a part of the interface while the language is written from right to left.</summary>
        public static void Mirror(FrameworkElement el)
        {
            el.FlowDirection = Direction;
            Changed += () => el.FlowDirection = Direction;
        }
    }
}
