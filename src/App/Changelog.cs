using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace EdgeMixer
{
    /// <summary>A block of the list of changes: "Новое" with its items and the words under them. Without a title it is the plain list of an older version.</summary>
    public sealed record ChangePart(string Title, IReadOnlyList<string> Items, string Note);

    /// <summary>What a version brought.</summary>
    public sealed record ChangesOf(Version Version, IReadOnlyList<ChangePart> Parts);

    /// <summary>
    /// Reads CHANGELOG.md and CHANGELOG.ru.md of the public repository. "## 0.1.9" begins a version, "### Новое" a block, "- " an item;
    /// a line without a mark stands under the block. The text comes from the network, so nothing of it is ever more than plain text:
    /// marks and addresses are taken out, and there is a limit to everything.
    /// </summary>
    static class Changelog
    {
        public const int MaxText = 256 << 10;
        const int MaxVersions = 30, MaxItems = 300, MaxLine = 600;

        /// <summary>The versions after <paramref name="from"/> up to <paramref name="to"/>, the newest first.</summary>
        public static List<ChangesOf> Read(string text, Version from, Version to) => Split(text, null)
            .Where(v => v.Version > from && v.Version <= to).GroupBy(v => v.Version).Select(g => g.First())
            .OrderByDescending(v => v.Version).Take(MaxVersions).ToList();

        /// <summary>The words of the release itself, all about one version, whatever headings they have.</summary>
        public static List<ChangesOf> ReadBody(string text, Version version) => Split(text, version).Take(1).ToList();

        static List<ChangesOf> Split(string text, Version only)
        {
            var all = new List<ChangesOf>();
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxText) return all;
            Version version = only;
            var parts = new List<ChangePart>();
            string title = null; var items = new List<string>(); var note = new List<string>();
            int count = 0;
            void EndPart()
            {
                if (items.Count > 0 || note.Count > 0) parts.Add(new ChangePart(title, items.ToList(), note.Count > 0 ? string.Join(" ", note) : null));
                title = null; items.Clear(); note.Clear();
            }
            void EndVersion()
            {
                EndPart();
                if (version != null && parts.Count > 0) all.Add(new ChangesOf(version, parts.ToList()));
                parts.Clear();
            }
            bool code = false, inItem = false;
            foreach (string raw in Regex.Replace(text, "<!--.*?-->", "", RegexOptions.Singleline, TimeSpan.FromSeconds(1)).Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.TrimStart().StartsWith("```")) { code = !code; continue; }
                if (code) continue;
                if (line.Trim().Length == 0) { inItem = false; continue; }
                int marks = line.TakeWhile(c => c == '#').Count();
                if (marks is > 0 and <= 6 && line.Length > marks && line[marks] == ' ')
                {
                    string head = Plain(line[(marks + 1)..].TrimEnd('#'));
                    inItem = false;
                    if (only == null && marks <= 2)
                    {
                        EndVersion();
                        version = marks == 2 ? UpdateService.Parse(head.Split(' ', 2)[0].Trim('[', ']')) : null;
                    }
                    else { EndPart(); title = head.Length > 0 ? head : null; }
                    continue;
                }
                if (version == null || Regex.IsMatch(line.Trim(), @"^([-*_])( ?\1){2,}$")) continue;   // the top of the file, a line across
                var item = Regex.Match(line, @"^\s*(?:[-*+]|\d{1,3}[.)])\s+(.*)$");
                string words = Plain(item.Success ? item.Groups[1].Value : line);
                if (words.Length == 0) continue;
                if (item.Success)
                {
                    if (++count > MaxItems) break;
                    // the list goes on after the words under it: that is a frame of its own
                    if (note.Count > 0) EndPart();
                    items.Add(words);
                    inItem = true;
                }
                else if (inItem && char.IsWhiteSpace(line[0])) items[^1] = Cut(items[^1] + " " + words);   // the item goes on in the next line
                else { inItem = false; if (note.Sum(n => n.Length) < MaxLine) note.Add(words); }
            }
            EndVersion();
            return all;
        }

        /// <summary>The words of a line of Markdown without its marks. An address is not shown, only the words of its link.</summary>
        internal static string Plain(string s)
        {
            if (s.Length > 4 * MaxLine) s = s[..(4 * MaxLine)];
            s = Regex.Replace(s, @"!\[[^\]]*\]\([^)]*\)", "");
            s = Regex.Replace(s, @"\[([^\]]*)\]\([^)]*\)", "$1");
            s = Regex.Replace(s, @"<?https?://\S+", "");
            s = Regex.Replace(s, @"</?[a-zA-Z][^>]*>", "");
            s = s.Replace("**", "").Replace("__", "").Replace("`", "");
            var clean = new StringBuilder(s.Length);
            foreach (var r in s.EnumerateRunes())   // no control signs, and none that turn the direction of the text around
            {
                if (r.Value == '\t') { clean.Append(' '); continue; }
                if (Rune.GetUnicodeCategory(r) is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.PrivateUse || r.Value == 0xFFFD) continue;
                clean.Append(r.ToString());
            }
            return Cut(Regex.Replace(clean.ToString(), @"\s+", " ").Trim());
        }

        static string Cut(string s)
        {
            if (s.Length <= MaxLine) return s;
            int end = char.IsHighSurrogate(s[MaxLine - 1]) ? MaxLine - 1 : MaxLine;
            return s[..end] + "…";
        }
    }
}
