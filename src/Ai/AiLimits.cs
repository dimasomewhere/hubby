using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeMixer
{
    /// <summary>One limit of a service: how much of it is spent and when it starts anew.</summary>
    public sealed class AiLimit
    {
        /// <summary>The length of its window; 0 when it is not known.</summary>
        public int Minutes;
        /// <summary>The model it is for, or null when it counts everything.</summary>
        public string Model;
        /// <summary>As the service told it, 0…100.</summary>
        public double Told;
        /// <summary>UTC; null when the window has not begun.</summary>
        public DateTime? Resets;

        /// <summary>The time of the reset has come, and the service has not been heard since.</summary>
        public bool Over(DateTime utc) => Resets is DateTime at && utc >= at;
        public int Spent(DateTime utc) => Over(utc) ? 0 : (int)Math.Round(Math.Clamp(Told, 0, 100), MidpointRounding.AwayFromZero);
        /// <summary>20 % or less is left.</summary>
        public bool Low(DateTime utc) => Spent(utc) >= 80;
    }

    public enum AiState { Asking, Ready, SignedOut, NoData }

    /// <summary>What a service has answered.</summary>
    public sealed class AiAnswer
    {
        public AiState State;
        public string Plan;
        public List<AiLimit> Limits = new List<AiLimit>();

        public static AiAnswer Of(AiState state, string plan = null) => new AiAnswer { State = state, Plan = plan };
    }

    /// <summary>A program on this computer that knows the limits of its service.</summary>
    public sealed class AiService
    {
        public string Id, Name, Program;
        /// <summary>Where the program is, or null. Looks at the disk.</summary>
        public Func<string> Find;
        /// <summary>Asks the program at this path. Not on the UI thread.</summary>
        public Func<string, CancellationToken, Task<AiAnswer>> Ask;
        /// <summary>Opens the program for the user, who signs in there; the task ends when its window is closed.</summary>
        public Func<string, Task> Open = AiPrograms.Open;
        /// <summary>It could not be opened the last time.</summary>
        public bool Shut { get; internal set; }
        internal int Windows;   // opened from here and not closed yet

        public string Path { get; internal set; }
        public bool Installed => Path != null;
        public AiState State { get; internal set; } = AiState.Asking;
        public string Plan { get; internal set; }
        public List<AiLimit> Limits { get; internal set; } = new List<AiLimit>();
        /// <summary>UTC: when the numbers came, and when they were asked for last.</summary>
        public DateTime? At { get; internal set; }
        internal DateTime Asked;
        internal bool Busy;

        /// <summary>The numbers are not of now: the time they are from is told.</summary>
        public bool Old(DateTime utc) => State == AiState.Ready && At is DateTime at && utc - at > AiLimitsService.Fresh;
    }

    /// <summary>
    /// The limits of Claude and Codex. Hubby signs in nowhere and reads no sign-in data: it asks the programs of the services that the user
    /// has installed, and they answer with what their account allows. Codex: "codex app-server", account/rateLimits/read. Claude Code: its
    /// command /usage, which calls no model. Nothing is kept on the disk or written to the log but that a program did not answer.
    /// It asks only while the button is shown: with the panel open, and for the notice of a reset around the time of that reset (AiResets.cs).
    /// </summary>
    public sealed partial class AiLimitsService
    {
        /// <summary>Not asked again before this, asked again by itself after this, and old after this.</summary>
        public static readonly TimeSpan Rest = TimeSpan.FromMinutes(1), Again = TimeSpan.FromMinutes(4), Fresh = TimeSpan.FromMinutes(10);
        /// <summary>How often it is asked while the user signs in.</summary>
        public static readonly TimeSpan Signing = TimeSpan.FromSeconds(10);
        static readonly TimeSpan Patience = TimeSpan.FromSeconds(25);

        bool _looking;
        public List<AiService> All;
        /// <summary>UTC. The checks have a clock of their own.</summary>
        public Func<DateTime> Now = () => DateTime.UtcNow;
        /// <summary>The user wants this service; nothing is asked of another one.</summary>
        public Func<AiService, bool> Wanted = _ => true;
        public event Action Changed;

        public AiLimitsService(List<AiService> all = null)
        {
            All = all ?? new List<AiService>
            {
                new AiService { Id = "claude", Name = "Claude", Program = "Claude Code", Find = AiPrograms.Claude, Ask = AiPrograms.AskClaude },
                new AiService { Id = "codex", Name = "Codex", Program = "Codex", Find = AiPrograms.Codex, Ask = AiPrograms.AskCodex },
            };
        }

        /// <summary>Those in the card.</summary>
        public List<AiService> Shown => All.Where(s => s.Installed && Wanted(s)).ToList();

        /// <summary>Looks which programs there are, also while the button is off, or its switch could not be offered. Then asks those wanted whose
        /// turn it is; without a time it asks nothing.</summary>
        public async Task Look(TimeSpan? than = null)
        {
            if (_looking) return;
            _looking = true;
            try
            {
                var found = await Task.Run(() => All.Select(s => { try { return s.Find(); } catch (Exception ex) { Log.Error("limits find " + s.Id, ex); return null; } }).ToList());
                bool changed = false;
                for (int i = 0; i < All.Count; i++)
                {
                    changed |= All[i].Installed != (found[i] != null);
                    if (found[i] == null) (All[i].State, All[i].Limits, All[i].At, All[i].Asked) = (AiState.Asking, new List<AiLimit>(), null, default);
                    All[i].Path = found[i];
                }
                if (changed) Changed?.Invoke();
            }
            finally { _looking = false; }
            if (than is TimeSpan t) await AskDue(t);
        }

        /// <summary>Asks the services that were not asked for so long, and those whose limit has started anew since.</summary>
        public Task AskDue(TimeSpan than)
        {
            var now = Now();
            bool Due(AiService s)
            {
                var since = now - s.Asked;
                if (since < TimeSpan.Zero) return true;   // the clock was set back
                if (s.Windows > 0 && s.State == AiState.SignedOut && since >= Signing) return true;   // the user is signing in now
                return since >= than || since >= Rest && s.Limits.Any(l => l.Over(now));
            }
            return Task.WhenAll(Shown.Where(s => !s.Busy && Due(s)).Select(AskOne).ToList());
        }

        /// <summary>Opens the program in a window of its own. The sign-in is all between it and the user; once the window is closed the program is asked again.</summary>
        public async Task Open(AiService s)
        {
            string path = s.Path;
            if (path == null) return;
            s.Windows++;
            try
            {
                if (s.Shut) { s.Shut = false; Changed?.Invoke(); }
                await s.Open(path);
            }
            catch (Exception ex)
            {
                Log.Error("limits open " + s.Id, new IOException(ex.GetType().Name));
                s.Shut = true;
                Changed?.Invoke();
                return;
            }
            finally { s.Windows--; }
            while (s.Busy) await Task.Delay(100);   // that question was asked before the end
            if (s.Installed && Wanted(s)) await AskOne(s);
        }

        async Task AskOne(AiService s)
        {
            s.Busy = true;
            s.Asked = Now();
            try
            {
                AiAnswer answer;
                string path = s.Path;
                using var stop = new CancellationTokenSource(Patience);
                try { answer = await Task.Run(() => s.Ask(path, stop.Token)); }
                catch (Exception ex)
                {
                    Log.Error("limits " + s.Id, new IOException(ex.GetType().Name));   // without its text: it could name the account
                    answer = AiAnswer.Of(AiState.NoData);
                }
                Take(s, answer);
            }
            finally { s.Busy = false; }
            Changed?.Invoke();
        }

        void Take(AiService s, AiAnswer answer)
        {
            if (answer.State == AiState.Ready && answer.Limits.Count > 0) Compare(s, s.Limits, answer.Limits);
            if (answer.State == AiState.Ready && answer.Limits.Count > 0) (s.State, s.Plan, s.Limits, s.At) = (AiState.Ready, answer.Plan, answer.Limits, Now());
            else if (answer.State == AiState.SignedOut) (s.State, s.Plan, s.Limits, s.At) = (AiState.SignedOut, null, new List<AiLimit>(), null);
            else if (s.At == null) (s.State, s.Plan) = (AiState.NoData, answer.Plan);
            // else no answer this time: the numbers from before stay, with their time
        }
    }

    /// <summary>Where the programs are, how they are asked, and how their answers are read.</summary>
    static class AiPrograms
    {
        static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        static string Local => Folder(Environment.SpecialFolder.LocalApplicationData);
        static string Roaming => Folder(Environment.SpecialFolder.ApplicationData);
        static string Home => Folder(Environment.SpecialFolder.UserProfile);

        public static string Claude() => FindClaude(Home, Local, Roaming, Environment.GetEnvironmentVariable("PATH"));
        public static string Codex() => FindCodex(Home, Local, Roaming, Environment.GetEnvironmentVariable("PATH"));

        /// <summary>The one the user installed, else the one the Claude app brings along, its newest version.</summary>
        internal static string FindClaude(string home, string local, string roaming, string path) =>
            OnPath("claude", path) ?? First(Path.Combine(home, @".local\bin\claude.exe"), Path.Combine(local, @"Microsoft\WinGet\Links\claude.exe"), Path.Combine(roaming, @"npm\claude.cmd"))
            ?? Newest(new[] { Path.Combine(local, "Claude-Data"), Path.Combine(roaming, "Claude") }
                .Concat(Under(Path.Combine(local, "Packages"), "Claude_*").SelectMany(p => Under(Path.Combine(p, @"LocalCache\Local\Claude-Data"), "*").Append(Path.Combine(p, @"LocalCache\Roaming\Claude"))))
                .SelectMany(root => Under(root, "*").Append(root))
                .SelectMany(root => Under(Path.Combine(root, "claude-code"), "*"))
                .SelectMany(version => Under(version, "*").Append(version).Select(d => (Path.Combine(d, "claude.exe"), Path.GetFileName(version)))));

        internal static string FindCodex(string home, string local, string roaming, string path) =>
            OnPath("codex", path) ?? First(Path.Combine(local, @"Programs\OpenAI\Codex\bin\codex.exe"), Path.Combine(local, @"Microsoft\WinGet\Links\codex.exe"), Path.Combine(roaming, @"npm\codex.cmd"))
            ?? Under(Path.Combine(local, @"OpenAI\Codex\bin"), "*").Select(d => Path.Combine(d, "codex.exe")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

        static string First(params string[] files) => files.FirstOrDefault(File.Exists);

        static IEnumerable<string> Under(string folder, string like)
        {
            try { return Directory.Exists(folder) ? Directory.GetDirectories(folder, like) : Array.Empty<string>(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
        }

        static string Newest(IEnumerable<(string File, string Version)> all) =>
            all.Where(f => File.Exists(f.File)).OrderByDescending(f => Version.TryParse(f.Version, out var v) ? v : new Version(0, 0)).Select(f => f.File).FirstOrDefault();

        static string OnPath(string name, string path)
        {
            foreach (string part in (path ?? "").Split(';'))
            {
                string folder = part.Trim().Trim('"');
                // not from the current folder; the entries of the Store only open its page or cannot be started from outside
                if (!Path.IsPathFullyQualified(folder) || folder.Contains(@"\WindowsApps", StringComparison.OrdinalIgnoreCase)) continue;
                if (First(Path.Combine(folder, name + ".exe"), Path.Combine(folder, name + ".cmd")) is string found) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------ asking

        /// <summary>A folder without a project in it.</summary>
        static string Empty() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Hubby-limits")).FullName;

        /// <summary>The program as it is, without arguments, in a window of the terminal.</summary>
        internal static ProcessStartInfo Window(string program)
        {
            bool script = program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
            return new ProcessStartInfo
            {
                FileName = script ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : program, Arguments = script ? "/d /s /c \"\"" + program + "\"\"" : "",
                WorkingDirectory = Empty(), UseShellExecute = true,
            };
        }

        public static Task Open(string program) => Task.Run(async () =>
        {
            using var p = Process.Start(Window(program));
            if (p != null) await p.WaitForExitAsync();
        });

        static ProcessStartInfo Start(string program, params string[] args)
        {
            string empty = Empty();
            var info = new ProcessStartInfo
            {
                WorkingDirectory = empty, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false),
            };
            if (program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))   // from npm; the arguments are all our own
            {
                info.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                info.Arguments = "/d /s /c \"\"" + program + "\" " + string.Join(" ", args.Select(a => a == "" ? "\"\"" : a)) + "\"";
            }
            else
            {
                info.FileName = program;
                foreach (string a in args) info.ArgumentList.Add(a);
            }
            return info;
        }

        static void End(Process p)
        {
            try { if (!p.HasExited) p.Kill(true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }   // it has just ended
        }

        static async Task<string> Output(string program, CancellationToken stop, params string[] args)
        {
            using var p = Process.Start(Start(program, args));
            try
            {
                p.StandardInput.Close();
                var errors = p.StandardError.ReadToEndAsync(stop);   // read, or a full pipe would stop the program
                string all = await p.StandardOutput.ReadToEndAsync(stop);
                await errors;
                await p.WaitForExitAsync(stop);
                return all;
            }
            finally { End(p); }
        }

        /// <summary>First whether it is signed in, then its own report. No settings, hooks, tools or servers of the user are loaded, no session is kept.</summary>
        public static async Task<AiAnswer> AskClaude(string program, CancellationToken stop)
        {
            var (signed, plan) = ReadClaudeStatus(await Output(program, stop, "auth", "status"));
            if (!signed) return AiAnswer.Of(AiState.SignedOut);
            return ReadClaude(await Output(program, stop, "-p", "/usage", "--output-format", "stream-json", "--verbose", "--setting-sources", "", "--strict-mcp-config", "--tools", "", "--no-session-persistence"), plan);
        }

        public static async Task<AiAnswer> AskCodex(string program, CancellationToken stop)
        {
            using var p = Process.Start(Start(program, "app-server"));
            try
            {
                _ = p.StandardError.ReadToEndAsync(stop).ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                async Task Say(string line) { await p.StandardInput.WriteAsync((line + "\n").AsMemory(), stop); await p.StandardInput.FlushAsync(stop); }
                async Task<string> Answer(int id)
                {
                    while (await p.StandardOutput.ReadLineAsync(stop) is string line)
                        if (IsAnswer(line, id)) return line;
                    throw new EndOfStreamException();
                }
                await Say("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"hubby\",\"title\":\"Hubby\",\"version\":\"1\"}}}");
                await Answer(1);
                await Say("{\"method\":\"initialized\"}");
                await Say("{\"id\":2,\"method\":\"account/read\",\"params\":{\"refreshToken\":false}}");
                if (!CodexSigned(await Answer(2))) return AiAnswer.Of(AiState.SignedOut);
                await Say("{\"id\":3,\"method\":\"account/rateLimits/read\"}");
                var answer = ReadCodex(await Answer(3));
                p.StandardInput.Close();   // it ends by itself then
                try { await p.WaitForExitAsync(stop).WaitAsync(TimeSpan.FromSeconds(3), stop); } catch (TimeoutException) { }
                return answer;
            }
            finally { End(p); }
        }

        // ------------------------------------------------------------------ reading

        static JsonElement? Get(this JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;
        static string Str(this JsonElement? e) => e is { ValueKind: JsonValueKind.String } s ? s.GetString() : null;
        static double? Num(this JsonElement? e) => e is { ValueKind: JsonValueKind.Number } n && n.TryGetDouble(out double d) ? d : null;

        static JsonElement? Json(string text)
        {
            try { using var doc = JsonDocument.Parse(text); return doc.RootElement.Clone(); }
            catch (JsonException) { return null; }
        }

        static bool IsAnswer(string line, int id) => Json(line) is JsonElement e && e.Get("id").Num() == id && (e.Get("result") != null || e.Get("error") != null);

        /// <summary>"plus" → "Plus"; anything that does not look like the name of a plan stays out of the card.</summary>
        internal static string PlanName(string plan) => plan == null || plan.Length is 0 or > 12 || !plan.All(char.IsLetterOrDigit) ? null : char.ToUpperInvariant(plan[0]) + plan[1..].ToLowerInvariant();

        internal static bool CodexSigned(string line) => Json(line) is not JsonElement e || e.Get("result") is not JsonElement r || r.Get("account") != null || r.Get("requiresOpenaiAuth") is not { ValueKind: JsonValueKind.True };

        internal static AiAnswer ReadCodex(string line)
        {
            if (Json(line) is not JsonElement e) return AiAnswer.Of(AiState.NoData);
            if (e.Get("error")?.Get("message").Str() is string wrong)
                return AiAnswer.Of(wrong.Contains("authentication required", StringComparison.OrdinalIgnoreCase) || wrong.Contains("401") ? AiState.SignedOut : AiState.NoData);
            if (e.Get("result")?.Get("rateLimits") is not JsonElement all) return AiAnswer.Of(AiState.NoData);
            var answer = AiAnswer.Of(AiState.Ready, PlanName(all.Get("planType").Str()));
            foreach (string window in new[] { "primary", "secondary" })
                if (all.Get(window) is JsonElement w && w.Get("usedPercent").Num() is double spent)
                    answer.Limits.Add(new AiLimit { Told = spent, Minutes = (int)Math.Clamp(w.Get("windowDurationMins").Num() ?? 0, 0, 1e6), Resets = Unix(w.Get("resetsAt").Num()) });
            if (answer.Limits.Count == 0) answer.State = AiState.NoData;
            return answer;
        }

        static DateTime? Unix(double? seconds) => seconds is > 0 and < 253402300799 ? DateTime.UnixEpoch.AddSeconds(seconds.Value) : null;

        internal static (bool Signed, string Plan) ReadClaudeStatus(string text) =>
            Json(text) is JsonElement e ? (e.Get("loggedIn") is { ValueKind: JsonValueKind.True }, PlanName(e.Get("subscriptionType").Str())) : throw new InvalidDataException();

        /// <summary>The lines of the report: one of them has the numbers.</summary>
        internal static AiAnswer ReadClaude(string text, string plan)
        {
            foreach (string line in text.Split('\n'))
            {
                if (Json(line) is not JsonElement e || e.Get("type").Str() != "assistant") continue;
                if (e.Get("error").Str() == "authentication_failed") return AiAnswer.Of(AiState.SignedOut);
                if (e.Get("usage_report")?.Get("rate_limits")?.Get("limits") is not { ValueKind: JsonValueKind.Array } rows) continue;
                var answer = AiAnswer.Of(AiState.Ready, plan);
                foreach (var row in rows.EnumerateArray())
                {
                    if (row.Get("percent").Num() is not double spent) continue;
                    string group = row.Get("group").Str(), model = row.Get("scope")?.Get("model")?.Get("display_name").Str() ?? row.Get("scope")?.Get("surface")?.Get("display_name").Str();
                    answer.Limits.Add(new AiLimit
                    {
                        Told = spent, Model = model, Minutes = group == "session" ? 300 : group == "weekly" ? 10080 : 0,
                        Resets = DateTimeOffset.TryParse(row.Get("resets_at").Str(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at.UtcDateTime : null,
                    });
                }
                // the card has room for three: those that count everything, then the model closest to its end
                answer.Limits = answer.Limits.Where(l => l.Model == null).Take(2).Concat(answer.Limits.Where(l => l.Model != null).OrderByDescending(l => l.Told).Take(1)).ToList();
                if (answer.Limits.Count == 0) answer.State = AiState.NoData;
                return answer;
            }
            return AiAnswer.Of(AiState.NoData, plan);
        }
    }
}
