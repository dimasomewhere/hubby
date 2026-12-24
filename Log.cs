using System;
using System.Collections.Generic;
using System.IO;

namespace EdgeMixer
{
    /// <summary>
    /// Small error log in %APPDATA%\EdgeMixer\edgemixer.log. Failures that the UI cannot show (audio COM errors,
    /// settings IO) land here instead of vanishing. The same message is written at most once a minute, and the file
    /// is restarted once it passes 256 KB, so a looping failure cannot grow it without bound.
    /// </summary>
    public static class Log
    {
        static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgeMixer", "edgemixer.log");
        static readonly Dictionary<string, DateTime> LastWritten = new Dictionary<string, DateTime>();
        const long MaxBytes = 256 * 1024;

        /// <summary>A failure nobody caught, with its full stack: the last line of a run that crashed.</summary>
        public static void Crash(string where, Exception ex) => Write($"CRASH {where}: {ex}");

        /// <summary>Start and normal exit. A start without an exit means the program was killed or died in native code.</summary>
        public static void Note(string text) => Write(text);

        public static void Error(string where, Exception ex)
        {
            string key = where + "|" + ex.GetType().Name + "|" + ex.Message;
            var now = DateTime.Now;
            lock (LastWritten)
            {
                if (LastWritten.TryGetValue(key, out var at) && now - at < TimeSpan.FromMinutes(1)) return;
                LastWritten[key] = now;
            }
            Write($"{where}: {ex.GetType().Name}: {ex.Message}");
        }

        /// <summary>The self-test provokes failures on purpose: they do not belong in the user's log.</summary>
        internal static bool Off;

        static void Write(string text) { if (!Off) Append(FilePath, text); }

        static readonly object Gate = new object();   // two writers at once: the file would refuse the second one

        internal static void Append(string path, string text)
        {
            lock (Gate)
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes) info.Delete();
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
            }
            catch
            {
                // logging must never take the app down; there is nowhere left to report this
            }
        }
    }
}
