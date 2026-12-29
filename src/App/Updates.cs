using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeMixer
{
    /// <summary>A published version of the program: its installer, how long it is and its SHA-256 as GitHub tells it.</summary>
    public sealed record Release(Version Version, Uri Url, long Size, string Sha256)
    {
        /// <summary>As GitHub calls it, "v0.1.7"; nothing but a version gets here.</summary>
        public string Tag { get; init; }
        /// <summary>The words of the release: what is shown if there is no list of changes.</summary>
        public string Body { get; init; }
        /// <summary>Its page. The address is put together here and never taken from an answer.</summary>
        public string Page => "https://github.com/" + UpdateService.Repository + "/releases/tag/" + Tag;
        /// <summary>"0.1.7", "0.1.7.2": the fourth number only if there is one.</summary>
        public string Name => UpdateService.Short(Version);
        public int Megabytes => UpdateService.Mb(Size);
    }

    public enum UpdateStep { None, Offered, Loading, Installing, NotLoaded, NotInstalled }

    /// <summary>
    /// Asks the public repository of Hubby for a newer version, when the program starts, every four hours, after sleep and when the settings open. Nothing is
    /// downloaded before the user presses "Обновить". The file must have the size and the SHA-256 GitHub gave with the release, or it is
    /// deleted and never started. What was asked and told is kept in update.json beside the settings, not in them.
    /// The list of changes comes from the same repository at the tag of the release. Without it the update works all the same.
    /// Everything here runs on the UI thread, except the download itself.
    /// </summary>
    public sealed class UpdateService
    {
        /// <summary>The public repository whose releases hold the installers. A build of your own needs its own address here, see BUILD.md.</summary>
        public const string Repository = "dimasomewhere/hubby";
        static readonly Uri Latest = new Uri("https://api.github.com/repos/" + Repository + "/releases/latest");
        const long MaxSize = 1L << 30;
        static readonly TimeSpan Patience = TimeSpan.FromSeconds(30), Minute = TimeSpan.FromMinutes(1), Often = TimeSpan.FromHours(4), Fresh = TimeSpan.FromMinutes(5);

        sealed class Kept
        {
            public DateTime? Checked { get; set; }
            /// <summary>The version the drop at the edge has told about.</summary>
            public string Told { get; set; }
            /// <summary>The version whose installer was started.</summary>
            public string Installing { get; set; }
            /// <summary>The version "Позже" was pressed for: the settings do not open on it.</summary>
            public string Later { get; set; }
            /// <summary>The version the settings have opened on by themselves.</summary>
            public string Opened { get; set; }
        }

        readonly HttpClient _http;
        readonly string _file, _folder;
        readonly Version _current;
        Kept _kept = new Kept();
        bool _checking, _on = true;
        bool _byHand;       // the question that is on its way was asked with the button
        bool _foundByHand;  // so was the one that found the version
        DateTime? _handAt;
        CancellationTokenSource _stop;

        /// <summary>Starts the installer; false if it did not start. The checks put their own here.</summary>
        internal Func<string, bool> Launch = Start;
        internal Func<DateTime> Now = () => DateTime.Now;
        /// <summary>How long "Устанавливаю" is seen before the program closes.</summary>
        internal TimeSpan Pause = TimeSpan.FromSeconds(1.5);
        /// <summary>How long "Проверяю" is seen at least after the button, and how long the button rests then: GitHub answers sixty times an hour.</summary>
        internal TimeSpan Seen = TimeSpan.FromSeconds(0.6), Rest = TimeSpan.FromSeconds(10);

        public UpdateStep Step { get; private set; }
        /// <summary>The newer version, or null.</summary>
        public Release Release { get; private set; }
        /// <summary>How many bytes have come.</summary>
        public long Loaded { get; private set; }
        public DateTime? Checked => _kept.Checked;
        public bool Asking => _checking;
        /// <summary>The last question had no answer.</summary>
        public bool Failed { get; private set; }
        /// <summary>The last answer, of this run, knew nothing newer.</summary>
        public bool UpToDate { get; private set; }
        public string Current => Short(_current);
        /// <summary>This start is the first one after an update.</summary>
        public bool JustUpdated { get; private set; }
        public event Action Changed;
        /// <summary>The installer runs and waits for the program to close.</summary>
        public event Action Quit;

        /// <param name="folder">for update.json</param>
        /// <param name="downloads">a folder of its own for the installer</param>
        public UpdateService(string folder, string downloads, HttpMessageHandler network = null, Version current = null)
        {
            _file = Path.Combine(folder, "update.json");
            _folder = downloads;
            _current = Four(current ?? typeof(UpdateService).Assembly.GetName().Version);
            _http = new HttpClient(network ?? new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = Patience, MaxResponseContentBufferSize = 4 << 20 };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Hubby");   // GitHub refuses a request without one
            try { if (File.Exists(_file)) _kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(_file)) ?? new Kept(); }
            catch (Exception ex) { Log.Error("Updates.Load", ex); }
            if (Parse(_kept.Installing) is Version started)
            {
                JustUpdated = started == _current;
                if (!JustUpdated) Forget();   // the installer failed: the version is offered again
            }
            Clean();
        }

        /// <summary>The switch in the settings. Off: nothing is asked and nothing is offered but what the button finds.</summary>
        public bool On
        {
            get => _on;
            set
            {
                if (_on == value) return;
                _on = value;
                if (!value && !_foundByHand && Step is not (UpdateStep.Loading or UpdateStep.Installing)) { Release = null; Go(UpdateStep.None); }
            }
        }

        // of this run: the first question is always asked, whatever the last run knew
        DateTime? _asked, _answered;   // when a question ended, and when one ended with an answer
        int _missed;                   // questions without an answer since then

        bool Free => _on && !_checking && Step is not (UpdateStep.Loading or UpdateStep.Installing);
        /// <summary>That long ago, or never, or later than now: the clock was set back.</summary>
        bool Past(DateTime? at, TimeSpan wait) => at is not DateTime t || Now() - t >= wait || Now() < t;
        TimeSpan Pace => _missed switch { 0 => Often, 1 => Minute, 2 => TimeSpan.FromMinutes(5), _ => TimeSpan.FromHours(1) };

        /// <summary>At the start and every four hours; without an answer after a minute, after five, then every hour.</summary>
        public bool Due => Free && Past(_asked, Pace);
        /// <summary>Somebody opens the settings: the answer may be five minutes old, and without one it is asked once a minute at most.</summary>
        public bool DueInSettings => Free && Past(_answered, Fresh) && Past(_asked, Minute);
        /// <summary>When to look at <see cref="Due"/> again: a minute at most, the clock may be changed meanwhile.</summary>
        public TimeSpan Wait
        {
            get
            {
                if (!Free) return Minute;
                if (Due) return TimeSpan.FromSeconds(1);
                var left = _asked.Value + Pace - Now();
                return left > Minute ? Minute : left < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : left;
            }
        }

        /// <summary>The computer slept: what was known is old. Windows may say so more than once.</summary>
        public void Woke()
        {
            if (!Past(_answered, Minute)) return;
            _asked = null;
            _missed = 0;
        }

        /// <summary>The button can be pressed: not twice in a row, but also while the switch is off.</summary>
        public bool CanAsk => !_checking && Step is not (UpdateStep.Loading or UpdateStep.Installing) && Past(_handAt, Rest);

        /// <summary>Asks for the latest version. Without a network nothing is offered and nothing changes.</summary>
        /// <param name="byHand">Somebody pressed the button.</param>
        public async Task Check(bool byHand = false)
        {
            if (_checking) { _byHand |= byHand; return; }   // the answer on its way is the one that is wanted
            if (byHand ? !CanAsk : !Free) return;
            _byHand = byHand;
            _checking = true;
            var since = Stopwatch.StartNew();
            bool answered = false, broken = false;
            Changed?.Invoke();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, Latest);
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var answer = await _http.SendAsync(request);
                string text = null;
                if (answer.StatusCode != HttpStatusCode.NotFound)   // that is: nothing is published yet
                {
                    answer.EnsureSuccessStatusCode();
                    text = await answer.Content.ReadAsStringAsync();
                }
                answered = true;
                if (!_on && !_byHand || Step is UpdateStep.Loading or UpdateStep.Installing) return;   // meanwhile
                var found = text == null ? null : Read(text);
                _kept.Checked = Now();
                Save();
                if (found != null && found.Version <= _current) found = null;
                UpToDate = found == null;
                _foundByHand = found != null && (_byHand || _foundByHand && found.Version == Release?.Version);
                if (found != null && found.Version == Release?.Version && Step != UpdateStep.None) { Release = found; return; }   // what went wrong with it stays on show
                Release = found;
                Go(found != null ? UpdateStep.Offered : UpdateStep.None);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { }   // no network, no answer: later
            catch (Exception ex) { broken = true; Log.Error("Updates.Check", ex); }
            finally
            {
                if (_byHand && since.Elapsed < Seen) await Task.Delay(Seen - since.Elapsed);
                _checking = false;
                _asked = Now();
                if (_byHand) _handAt = _asked;
                _byHand = false;
                Failed = !answered || broken;
                if (answered) { _answered = _asked; _missed = 0; } else _missed++;
                Changed?.Invoke();
            }
        }

        // ---- what is new ----

        /// <summary>The newer versions and what they brought, or without a newer one this version alone; null until that is known, empty if it cannot be found out.</summary>
        public IReadOnlyList<ChangesOf> Changes { get; private set; }
        (string Tag, bool Russian) _changesFor;
        bool _changesAsked, _changesOwed;   // the question is on its way; there was no network for it
        DateTime? _changesAt;

        /// <summary>What this version brought is asked for only if the user lets Hubby ask GitHub, or has just asked by hand.</summary>
        public bool MayLookUp => Release != null || _on || _handAt != null;
        /// <summary>Where the list of changes is on GitHub. A version that was never published has no page of its own.</summary>
        public string ChangesPage => Release?.Page ?? "https://github.com/" + Repository + "/releases" + (_ownMissing ? "" : "/tag/v" + Current);
        bool _ownMissing;

        /// <summary>Asks for the list of changes in the language of the interface, once for each version; without a network again after a minute.</summary>
        public async Task LookUpChanges(bool russian)
        {
            if (!MayLookUp) return;
            var r = Release;
            var want = (r?.Tag ?? "v" + Current, russian);
            if (want != _changesFor) Changes = null;
            else if (_changesAsked || !_changesOwed || !Past(_changesAt, Minute)) return;
            _changesFor = want;
            _changesAsked = true;
            List<ChangesOf> list = null;
            bool owed = false;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/contents/{(russian ? "CHANGELOG.ru.md" : "CHANGELOG.md")}?ref={want.Item1}");
                request.Headers.Accept.ParseAdd("application/vnd.github.raw+json");
                using var answer = await _http.SendAsync(request);
                if (answer.StatusCode != HttpStatusCode.NotFound)
                {
                    answer.EnsureSuccessStatusCode();
                    if (answer.RequestMessage?.RequestUri is Uri end && (end.Scheme != Uri.UriSchemeHttps || end.Host != "api.github.com")) throw new InvalidDataException("another host");
                    string text = await answer.Content.ReadAsStringAsync();
                    list = r != null ? Changelog.Read(text, _current, r.Version) : Changelog.Read(text, new Version(0, 0, 0, 0), _current).Where(v => v.Version == _current).ToList();
                }
                else if (r == null) _ownMissing = true;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { owed = true; }
            catch (Exception ex) { Log.Error("Updates.Changes", ex); }
            if (want != _changesFor) return;   // meanwhile another version or language was asked for
            if (r == null) list ??= new List<ChangesOf>();
            else if (list == null || list.Count == 0)
            {
                try { list = Changelog.ReadBody(r.Body, r.Version); }
                catch (Exception ex) { list = new List<ChangesOf>(); Log.Error("Updates.Body", ex); }
            }
            _changesAsked = false;
            _changesOwed = owed;
            _changesAt = Now();
            Changes = list;
            Changed?.Invoke();
        }

        /// <summary>A newer version is there that the settings have not opened on yet. They do so once.</summary>
        public bool OpensSettings => Release != null && !Postponed && _kept.Opened != Release.Name;
        public void SettingsOpened() { if (Release == null) return; _kept.Opened = Release.Name; Save(); }

        /// <summary>"Позже": the settings open where the user was last again, until the next version.</summary>
        public void Postpone() { if (Release == null) return; _kept.Later = Release.Name; Save(); Changed?.Invoke(); }
        public bool Postponed => Release != null && _kept.Later == Release.Name;

        /// <summary>The version has not been told about yet. Saying so counts once for each version.</summary>
        public bool Untold => Release != null && _kept.Told != Release.Name;
        public void Tell() { if (Release == null) return; _kept.Told = Release.Name; Save(); }

        /// <summary>"Обновлено" was shown.</summary>
        public void Greeted() { JustUpdated = false; Forget(); }

        void Forget() { _kept.Installing = null; Save(); }

        /// <summary>"Обновить", "Повторить": downloads the installer, compares it and starts it.</summary>
        public async Task Install()
        {
            if (Release is not Release r || Step is UpdateStep.Loading or UpdateStep.Installing) return;
            Loaded = 0;
            using var stop = _stop = new CancellationTokenSource();
            Go(UpdateStep.Loading);
            string file = Path.Combine(_folder, $"Hubby-{r.Name}-x64-setup.exe");
            try
            {
                var progress = new Progress<long>(n => { if (_stop == stop && Step == UpdateStep.Loading && n > Loaded) { Loaded = n; Changed?.Invoke(); } });
                await Task.Run(() => Download(r, file, progress, stop.Token));
                stop.Token.ThrowIfCancellationRequested();
            }
            catch (Exception ex)
            {
                bool stopped = stop.IsCancellationRequested;
                if (!stopped && ex is not (HttpRequestException or OperationCanceledException)) Log.Error("Updates.Download", ex);
                _stop = null;
                Loaded = 0;
                Remove(file);
                Go(stopped ? UpdateStep.Offered : UpdateStep.NotLoaded);
                return;
            }
            _stop = null;
            _kept.Installing = r.Name;
            Save();
            Go(UpdateStep.Installing);
            await Task.Delay(Pause);
            bool started = false, same = false;
            try
            {
                // nobody can change the file between the comparison and the start: it is held open meanwhile
                using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
                same = await Task.Run(() => Same(held, r));
                started = same && Launch(file);
            }
            catch (Exception ex) { Log.Error("Updates.Launch", ex); }
            if (started) { Quit?.Invoke(); return; }
            Forget();
            Remove(file);
            Go(same ? UpdateStep.NotInstalled : UpdateStep.NotLoaded);
        }

        /// <summary>"Отменить": what has come is deleted and the version is offered as before.</summary>
        public void Cancel() { if (Step == UpdateStep.Loading) _stop?.Cancel(); }

        void Go(UpdateStep step) { Step = step; Changed?.Invoke(); }

        // ------------------------------------------------------------------ the parts

        async Task Download(Release r, string file, IProgress<long> progress, CancellationToken stop)
        {
            Directory.CreateDirectory(_folder);
            Remove(file);
            using var answer = await _http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead, stop);
            answer.EnsureSuccessStatusCode();
            if (answer.RequestMessage?.RequestUri is Uri end && end.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException("not HTTPS");   // after the redirects
            await using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await using (var from = await answer.Content.ReadAsStreamAsync())
            {
                var part = new byte[1 << 16];
                long all = 0, told = 0;
                while (true)
                {
                    using var silence = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    silence.CancelAfter(Patience);   // a connection that has gone quiet
                    int n = await from.ReadAsync(part, silence.Token);
                    if (n == 0) break;
                    if ((all += n) > r.Size) throw new InvalidDataException("longer than announced");
                    await to.WriteAsync(part.AsMemory(0, n));
                    if (all - told >= r.Size / 120 || all == r.Size) progress.Report(told = all);   // a step of the bar
                }
            }
            using var whole = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!Same(whole, r)) throw new InvalidDataException("the SHA-256 is another one");
        }

        static bool Same(FileStream file, Release r) =>
            file.Length == r.Size && string.Equals(Convert.ToHexString(SHA256.HashData(file)), r.Sha256, StringComparison.OrdinalIgnoreCase);

        /// <summary>The installer works without a window, waits until this program has closed and starts it again, the new one or, if
        /// something went wrong, this one (see installer/hubby.iss).</summary>
        static bool Start(string file)
        {
            var start = new ProcessStartInfo(file) { UseShellExecute = false };
            foreach (var a in Arguments(Environment.ProcessPath)) start.ArgumentList.Add(a);
            using var p = Process.Start(start);
            return p != null;
        }

        internal static string[] Arguments(string program) => new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/HUBBYUPDATE=" + program };

        /// <summary>The release in the answer of GitHub, or null: a draft, a trial version, no installer, no SHA-256, or an
        /// address outside of the repository.</summary>
        internal static Release Read(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            bool Flag(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
            static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (Flag("draft") || Flag("prerelease") || Parse(Text(root, "tag_name")) is not Version version) return null;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
            foreach (var a in assets.EnumerateArray())
            {
                var named = Regex.Match(Text(a, "name") ?? "", @"^Hubby-([\d.]+)-x64-setup\.exe$", RegexOptions.IgnoreCase);
                if (!named.Success || Parse(named.Groups[1].Value) != version) continue;
                var sum = Regex.Match(Text(a, "digest") ?? "", @"^sha256:([0-9a-f]{64})$", RegexOptions.IgnoreCase);
                if (!sum.Success || !a.TryGetProperty("size", out var s) || !s.TryGetInt64(out long size) || size <= 0 || size > MaxSize) continue;
                if (!Uri.TryCreate(Text(a, "browser_download_url"), UriKind.Absolute, out var url) || !Ours(url)) continue;
                return new Release(version, url, size, sum.Groups[1].Value) { Tag = Text(root, "tag_name"), Body = Text(root, "body") };
            }
            return null;
        }

        static bool Ours(Uri url) => url.Scheme == Uri.UriSchemeHttps && url.IsDefaultPort && url.Host == "github.com" && url.UserInfo == ""
            && url.AbsolutePath.StartsWith("/" + Repository + "/releases/download/", StringComparison.OrdinalIgnoreCase);

        /// <summary>"0.1.7", "v0.1.6.5"; anything but three or four numbers is null.</summary>
        internal static Version Parse(string s) =>
            s != null && Regex.IsMatch(s, @"^v?\d{1,6}(\.\d{1,6}){2,3}$") ? Four(Version.Parse(s.TrimStart('v'))) : null;

        static Version Four(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        internal static string Short(Version v) => v.ToString(v.Revision > 0 ? 4 : 3);
        internal static int Mb(long bytes) => (int)Math.Round(bytes / 1048576.0);

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file));
                File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(_kept));
                File.Move(_file + ".tmp", _file, true);
            }
            catch (Exception ex) { Log.Error("Updates.Save", ex); }
        }

        /// <summary>The installers of earlier updates, nothing else in the folder.</summary>
        void Clean()
        {
            try { if (Directory.Exists(_folder)) foreach (var f in Directory.GetFiles(_folder, "Hubby-*-x64-setup.exe")) Remove(f); }
            catch (Exception ex) { Log.Error("Updates.Clean", ex); }
        }

        static void Remove(string file)
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // still open: the next start takes it away
        }
    }
}
