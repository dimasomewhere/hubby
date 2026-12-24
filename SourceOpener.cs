using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Automation;
using Microsoft.Win32;

namespace EdgeMixer
{
    /// <summary>
    /// Brings the app that plays to the front; in a browser, the very tab. The tab is found through UI Automation by
    /// its name: a page puts the title of what it plays there, often with something around it, like
    /// "(2) Title - YouTube". If no tab matches in time, the browser just comes to the front as it is.
    /// </summary>
    static class SourceOpener
    {
        static readonly TimeSpan SearchLimit = TimeSpan.FromSeconds(2);

        /// <param name="track">What it plays, to find the tab of a browser; null brings its last used window.</param>
        public static void Open(Track track, AudioApp app)
        {
            string path = app.Path;
            if (path == null) return;
            // UI Automation may wait for the other program, so never on the UI thread
            Task.Run(() =>
            {
                try
                {
                    var windows = Windows(path);
                    if (windows.Count == 0)
                    {
                        // the window is closed to the tray: starting the program again makes it show itself
                        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
                        return;
                    }
                    IntPtr front = windows[0];
                    if (track?.Title.Length > 0 && IsBrowser(path) && FindTab(windows, track, DateTime.Now + SearchLimit) is (IntPtr w, AutomationElement tab))
                    {
                        front = w;
                        Select(tab);
                    }
                    BringToFront(front);
                }
                catch (Exception ex) { Log.Error("SourceOpener " + app.PinKey, ex); }
            });
        }

        static void BringToFront(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
            SetForegroundWindow(h);
        }

        // ---- the tab ----

        /// <summary>Letters and digits only, lower case, composed ("Й" may arrive as "И" and a breve).</summary>
        static string Clean(string s) => Regex.Replace((s ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();

        static double Score(string name, string title, string artist)
        {
            name = Clean(name); title = Clean(title); artist = Clean(artist);
            if (title.Length == 0 || !(" " + name + " ").Contains(" " + title + " ", StringComparison.Ordinal)) return 0;   // whole words: "Go" is not in "Google"
            return (name == title ? 2 : (double)title.Length / name.Length) + (artist.Length > 0 && name.Contains(artist, StringComparison.Ordinal) ? 1 : 0);
        }

        /// <summary>Index of the name that fits the track best, or -1.</summary>
        public static int Pick(IReadOnlyList<string> names, string title, string artist)
        {
            int best = -1;
            double top = 0;
            for (int i = 0; i < names.Count; i++)
            {
                double s = Score(names[i], title, artist);
                if (s > top) { top = s; best = i; }
            }
            return best;
        }

        static (IntPtr, AutomationElement)? FindTab(List<IntPtr> windows, Track track, DateTime until)
        {
            var tabs = new List<(IntPtr window, AutomationElement tab, string name)>();
            foreach (var w in windows)
            {
                if (DateTime.Now > until) break;
                try { foreach (var (tab, name) in Tabs(w, until)) tabs.Add((w, tab, name)); }
                catch (Exception ex) when (ex is ElementNotAvailableException || ex is COMException || ex is TimeoutException || ex is InvalidOperationException) { Log.Error("SourceOpener.Tabs", ex); }
            }
            int i = Pick(tabs.Select(t => t.name).ToList(), track.Title, track.Artist);
            return i < 0 ? null : (tabs[i].window, tabs[i].tab);
        }

        /// <summary>The tabs of a browser window. The page itself is skipped: it can be huge, and has tabs of its own.</summary>
        static List<(AutomationElement, string)> Tabs(IntPtr window, DateTime until)
        {
            var found = new List<(AutomationElement, string)>();
            var cache = new CacheRequest { TreeScope = TreeScope.Element };
            cache.Add(AutomationElement.ControlTypeProperty);
            cache.Add(AutomationElement.NameProperty);
            var walker = TreeWalker.ControlViewWalker;
            var queue = new Queue<AutomationElement>();
            queue.Enqueue(AutomationElement.FromHandle(window));
            while (queue.Count > 0 && DateTime.Now < until)
            {
                for (var e = walker.GetFirstChild(queue.Dequeue(), cache); e != null && DateTime.Now < until; e = walker.GetNextSibling(e, cache))
                {
                    var type = e.Cached.ControlType;
                    if (type == ControlType.TabItem) found.Add((e, e.Cached.Name));
                    else if (type != ControlType.Document) queue.Enqueue(e);
                }
            }
            return found;
        }

        static void Select(AutomationElement tab)
        {
            if (tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var s)) ((SelectionItemPattern)s).Select();
            else if (tab.TryGetCurrentPattern(InvokePattern.Pattern, out var i)) ((InvokePattern)i).Invoke();
        }

        /// <summary>For --player: how many tabs every browser window shows to UI Automation, and how long that takes.</summary>
        public static List<string> DescribeTabs(IEnumerable<string> paths)
        {
            var lines = new List<string>();
            foreach (var path in paths.Where(IsBrowser))
                foreach (var w in Windows(path))
                {
                    var sw = Stopwatch.StartNew();
                    var tabs = Tabs(w, DateTime.Now + SearchLimit);
                    lines.Add($"{System.IO.Path.GetFileName(path)}: {tabs.Count} tabs, {sw.ElapsedMilliseconds} ms, selectable: " +
                              tabs.Count(t => t.Item1.TryGetCurrentPattern(SelectionItemPattern.Pattern, out _)));
                }
            return lines;
        }

        /// <summary>The web browsers on this computer: the program file in lower case and its name.</summary>
        public static List<(string Exe, string Name)> Browsers()
        {
            var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                try
                {
                    using var list = root.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet");
                    foreach (var name in list?.GetSubKeyNames() ?? Array.Empty<string>())
                    {
                        using var cmd = list.OpenSubKey(name + @"\shell\open\command");
                        string path = Regex.Match(cmd?.GetValue(null) as string ?? "", @"^\s*""?(.+?\.exe)", RegexOptions.IgnoreCase).Groups[1].Value;
                        string exe = System.IO.Path.GetFileName(path).ToLowerInvariant();
                        if (exe is "" or "iexplore.exe" || found.ContainsKey(exe) || !File.Exists(path)) continue;
                        string title = FileVersionInfo.GetVersionInfo(path).FileDescription;
                        found[exe] = string.IsNullOrWhiteSpace(title) ? System.IO.Path.GetFileNameWithoutExtension(path) : title.Trim();
                    }
                }
                catch (Exception ex) { Log.Error("SourceOpener.Browsers", ex); }
            return found.Select(b => (b.Key, b.Value)).ToList();
        }

        /// <summary>Is the program registered with Windows as a web browser?</summary>
        internal static bool IsBrowser(string path)
        {
            string exe = System.IO.Path.GetFileName(path);
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                try
                {
                    using var list = root.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet");
                    foreach (var name in list?.GetSubKeyNames() ?? Array.Empty<string>())
                    {
                        using var cmd = list.OpenSubKey(name + @"\shell\open\command");
                        if ((cmd?.GetValue(null) as string)?.Contains(exe, StringComparison.OrdinalIgnoreCase) == true) return true;
                    }
                }
                catch (Exception ex) { Log.Error("SourceOpener.IsBrowser", ex); }
            return false;
        }

        // ---- windows ----

        /// <summary>Titled top-level windows of the program, the most recently used first.</summary>
        static List<IntPtr> Windows(string path)
        {
            var list = new List<IntPtr>();
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero || GetWindowTextLength(h) == 0) return true;
                GetWindowThreadProcessId(h, out uint pid);
                if (string.Equals(AudioService.ProcessPath((int)pid), path, StringComparison.OrdinalIgnoreCase)) list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}
