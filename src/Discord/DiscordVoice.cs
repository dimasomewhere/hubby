using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeMixer
{
    /// <summary>Someone in the user's voice channel.</summary>
    /// <param name="Volume">How loud the user hears them, 0…200 %.</param>
    public sealed record VoicePerson(string Id, string Name, double Volume, bool Mute);

    /// <summary>
    /// The voice channel the user is in, from the Discord on this computer: who is there, and how loud the user hears
    /// each of them. Windows only has all the voices mixed together, so this goes through Discord's own local interface
    /// (RPC over a named pipe). The user permits it once, in a window of Discord. After that Discord gives access without
    /// asking, so no key is ever written to disk. The volumes are Discord's: it keeps them when EdgeMixer is closed.
    /// </summary>
    public sealed class DiscordVoice : IDisposable
    {
        const string ClientId = "1585044182890713261";   // public: it names the application, it opens nothing
        const string Redirect = "http://localhost";      // as entered on Discord's developer page
        static readonly string[] Scopes = { "rpc", "rpc.voice.read", "rpc.voice.write" };
        static readonly string[] PersonEvents = { "VOICE_STATE_CREATE", "VOICE_STATE_UPDATE", "VOICE_STATE_DELETE" };
        static readonly TimeSpan Soon = TimeSpan.FromSeconds(10), Click = TimeSpan.FromMinutes(2);
        const int MaxFailed = 5;   // after that it tries less often and no longer fills the log

        sealed class RefusedException : Exception { public RefusedException(string what) : base(what) { } }

        readonly Func<CancellationToken, Task<Stream>> _open;
        readonly Func<string, string, CancellationToken, Task<string>> _exchange;
        internal TimeSpan Retry = TimeSpan.FromSeconds(10);
        /// <summary>A refusal that comes sooner than this is not from a person: Discord is still starting and showed nothing.</summary>
        internal TimeSpan Person = TimeSpan.FromSeconds(1);

        readonly object _gate = new object();
        readonly Dictionary<string, (double Volume, bool Mute)> _wanted = new Dictionary<string, (double, bool)>();   // what Discord has not confirmed yet
        bool _sending;
        IReadOnlyList<VoicePerson> _people = Array.Empty<VoicePerson>();
        CancellationTokenSource _stop;
        Link _link;
        string _token, _me, _channel;
        bool _asked;   // the user has seen the question of the Discord that runs now

        /// <summary>The people in the channel besides the user, by name. Empty outside a channel and without Discord.</summary>
        public IReadOnlyList<VoicePerson> People { get { lock (_gate) return _people; } }

        /// <summary>The people or their volumes changed. Raised on any thread.</summary>
        public event Action Changed;

        public DiscordVoice() : this(OpenPipe, Exchange) { }

        /// <param name="open">Connects to Discord; null when it is not running.</param>
        /// <param name="exchange">Turns the code Discord gave and its verifier into an access token.</param>
        internal DiscordVoice(Func<CancellationToken, Task<Stream>> open, Func<string, string, CancellationToken, Task<string>> exchange)
        {
            _open = open;
            _exchange = exchange;
        }

        /// <summary>Connects and stays connected until <see cref="Stop"/>: waits for Discord while it is closed, also over its
        /// restarts. If the permission is missing, Discord asks the user, once each time it is started.</summary>
        public void Start()
        {
            Stop();
            var stop = _stop = new CancellationTokenSource();
            _ = Task.Run(() => Run(stop.Token));
        }

        public void Stop()
        {
            _stop?.Cancel();
            _stop = null;
            lock (_gate) { _people = Array.Empty<VoicePerson>(); _wanted.Clear(); }
            Changed?.Invoke();
        }

        public void Dispose() => Stop();

        /// <summary>Sets how loud the user hears someone, and turns their sound on if it was off. May be called for every pixel of a drag: only the latest value is sent.</summary>
        public void SetVolume(string id, double volume)
        {
            Want(id, p => p with { Volume = Math.Clamp(volume, 0, 200), Mute = false });
        }

        /// <summary>Turns someone's sound off for the user alone, or on again as loud as it was. Discord keeps the volume apart
        /// from it, and both always go out together, so a drag and a click cannot undo one another.</summary>
        public void SetMute(string id, bool mute) => Want(id, p => p with { Mute = mute });

        void Want(string id, Func<VoicePerson, VoicePerson> change)
        {
            lock (_gate)
            {
                if (_people.FirstOrDefault(p => p.Id == id) is not VoicePerson was) return;
                var now = change(was);
                _wanted[id] = (now.Volume, now.Mute);
                _people = _people.Select(p => p.Id == id ? now : p).ToList();
                if (_sending) return;
                _sending = true;
            }
            _ = Task.Run(SendWanted);
        }

        async Task SendWanted()
        {
            while (true)
            {
                KeyValuePair<string, (double Volume, bool Mute)> next;
                Link link;
                lock (_gate)
                {
                    link = _link;
                    if (link == null) _wanted.Clear();
                    if (_wanted.Count == 0) { _sending = false; return; }
                    next = _wanted.First();
                }
                try { await link.Ask("SET_USER_VOICE_SETTINGS", new { user_id = next.Key, volume = next.Value.Volume, mute = next.Value.Mute }, Soon).ConfigureAwait(false); }
                catch (Exception ex) { Log.Error("Discord.SetVolume", ex); }
                lock (_gate) if (_wanted.TryGetValue(next.Key, out var now) && now == next.Value) _wanted.Remove(next.Key);
            }
        }

        async Task Run(CancellationToken stop)
        {
            _asked = false;
            for (int failed = 0; !stop.IsCancellationRequested;)
            {
                try
                {
                    using var pipe = await _open(stop).ConfigureAwait(false);
                    if (pipe != null) await Talk(pipe, () => failed = 0, stop).ConfigureAwait(false);
                    else { _asked = false; failed = 0; }
                }
                catch (Exception) when (stop.IsCancellationRequested) { return; }
                catch (IOException) { }   // Discord was closed
                catch (Exception ex) { if (++failed <= MaxFailed) Log.Error("Discord", ex); }
                Publish(Array.Empty<VoicePerson>(), stop);
                try { await Task.Delay(failed > MaxFailed ? Retry * 6 : Retry, stop).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
            }
        }

        /// <summary>One connection, from the greeting until Discord closes it.</summary>
        async Task Talk(Stream pipe, Action ready, CancellationToken stop)
        {
            using var over = CancellationTokenSource.CreateLinkedTokenSource(stop);
            var link = new Link(pipe, over.Token);
            await link.Greet(ClientId, Soon).ConfigureAwait(false);
            var turn = new SemaphoreSlim(1, 1);
            link.Told += (what, data) =>
            {
                if (what == "VOICE_CHANNEL_SELECT") _ = EnterLater();
                else if (PersonEvents.Contains(what)) Heard(what, data, stop);
            };
            async Task Enter()
            {
                await turn.WaitAsync(over.Token).ConfigureAwait(false);   // quick changes of the channel, one after another
                try { await EnterChannel(link, stop).ConfigureAwait(false); }
                finally { turn.Release(); }
            }
            async Task EnterLater()
            {
                try { await Enter().ConfigureAwait(false); }
                catch (Exception ex) { if (!over.IsCancellationRequested && ex is not IOException) Log.Error("Discord.Channel", ex); }
            }
            var listening = link.Listen();
            try
            {
                await SignIn(link, over.Token).ConfigureAwait(false);
                _channel = null;
                await link.Ask("SUBSCRIBE", new { }, Soon, "VOICE_CHANNEL_SELECT").ConfigureAwait(false);
                lock (_gate) _link = link;
                await Enter().ConfigureAwait(false);
                ready();
                await listening.ConfigureAwait(false);
            }
            finally
            {
                lock (_gate) if (_link == link) _link = null;
                over.Cancel();
            }
        }

        async Task SignIn(Link link, CancellationToken stop)
        {
            async Task<string> Enter() => Text((await link.Ask("AUTHENTICATE", new { access_token = _token }, Soon).ConfigureAwait(false)).GetProperty("user"), "id");
            if (_token != null)
            {
                try { _me = await Enter().ConfigureAwait(false); return; }
                catch (RefusedException) { _token = null; }   // it lives for a week
            }
            static string Url64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            string verifier = Url64(RandomNumberGenerator.GetBytes(48));
            var args = new Dictionary<string, object>
            {
                ["client_id"] = ClientId, ["scopes"] = Scopes,
                ["code_challenge"] = Url64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), ["code_challenge_method"] = "S256",
            };
            args["prompt"] = "none";
            JsonElement answer;
            try { answer = await link.Ask("AUTHORIZE", args, Soon).ConfigureAwait(false); }
            catch (Exception ex) when (!_asked && ex is (RefusedException or TimeoutException))
            {
                args.Remove("prompt");
                var since = Stopwatch.StartNew();
                try { answer = await link.Ask("AUTHORIZE", args, Click).ConfigureAwait(false); }
                finally { _asked = since.Elapsed > Person; }
            }
            string code = Text(answer, "code");
            _token = await _exchange(code, verifier, stop).ConfigureAwait(false);
            _me = await Enter().ConfigureAwait(false);
        }

        async Task EnterChannel(Link link, CancellationToken stop)
        {
            Task<JsonElement> Selected() => link.Ask("GET_SELECTED_VOICE_CHANNEL", new { }, Soon);
            var channel = await Selected().ConfigureAwait(false);
            string id = Text(channel, "id");
            if (id != _channel)
            {
                string left = _channel;
                _channel = null;
                foreach (var e in PersonEvents)
                {
                    if (left != null) try { await link.Ask("UNSUBSCRIBE", new { channel_id = left }, Soon, e).ConfigureAwait(false); } catch (RefusedException) { }   // the channel may be gone
                    if (id != null) await link.Ask("SUBSCRIBE", new { channel_id = id }, Soon, e).ConfigureAwait(false);
                }
                _channel = id;
                channel = await Selected().ConfigureAwait(false);   // whoever came before the subscription
            }
            var all = new List<VoicePerson>();
            if (channel.ValueKind == JsonValueKind.Object && channel.TryGetProperty("voice_states", out var states) && states.ValueKind == JsonValueKind.Array)
                foreach (var s in states.EnumerateArray())
                    if (PersonOf(s) is VoicePerson p) all.Add(p);
            Publish(all, stop);
        }

        void Heard(string what, JsonElement data, CancellationToken stop)
        {
            if (PersonOf(data) is not VoicePerson p) return;
            var rest = People.Where(o => o.Id != p.Id);
            Publish((what == "VOICE_STATE_DELETE" ? rest : rest.Append(p)).ToList(), stop);
        }

        /// <summary>Null for the user, and for what is not a person.</summary>
        VoicePerson PersonOf(JsonElement state)
        {
            if (state.ValueKind != JsonValueKind.Object || !state.TryGetProperty("user", out var user) || Text(user, "id") is not string id || id == _me) return null;
            string name = new[] { Text(state, "nick"), Text(user, "global_name"), Text(user, "username") }.Select(WithoutEmoji).FirstOrDefault(n => n.Length > 0) ?? "?";
            double volume = state.TryGetProperty("volume", out var v) && v.ValueKind == JsonValueKind.Number ? Math.Clamp(v.GetDouble(), 0, 200) : 100;
            return new VoicePerson(id, name, volume, state.TryGetProperty("mute", out var m) && m.ValueKind == JsonValueKind.True);
        }

        /// <summary>What Discord draws as an emoji, by Unicode's emoji-data. Digits, © and ™ are missing: they are emoji only
        /// with U+FE0F after them. Stars and hearts that are plain text (★ ♡) stay in a name.</summary>
        static readonly (int From, int To)[] Emoji =
        {
            (0x203C, 0x203C), (0x2049, 0x2049), (0x2139, 0x2139), (0x2194, 0x2199), (0x21A9, 0x21AA), (0x231A, 0x231B), (0x2328, 0x2328),
            (0x23CF, 0x23CF), (0x23E9, 0x23F3), (0x23F8, 0x23FA), (0x24C2, 0x24C2), (0x25AA, 0x25AB), (0x25B6, 0x25B6), (0x25C0, 0x25C0),
            (0x25FB, 0x25FE), (0x2600, 0x2604), (0x260E, 0x260E), (0x2611, 0x2611), (0x2614, 0x2615), (0x2618, 0x2618), (0x261D, 0x261D),
            (0x2620, 0x2620), (0x2622, 0x2623), (0x2626, 0x2626), (0x262A, 0x262A), (0x262E, 0x262F), (0x2638, 0x263A), (0x2640, 0x2640),
            (0x2642, 0x2642), (0x2648, 0x2653), (0x265F, 0x2660), (0x2663, 0x2663), (0x2665, 0x2666), (0x2668, 0x2668), (0x267B, 0x267B),
            (0x267E, 0x267F), (0x2692, 0x2697), (0x2699, 0x2699), (0x269B, 0x269C), (0x26A0, 0x26A1), (0x26A7, 0x26A7), (0x26AA, 0x26AB),
            (0x26B0, 0x26B1), (0x26BD, 0x26BE), (0x26C4, 0x26C5), (0x26C8, 0x26C8), (0x26CE, 0x26CF), (0x26D1, 0x26D1), (0x26D3, 0x26D4),
            (0x26E9, 0x26EA), (0x26F0, 0x26F5), (0x26F7, 0x26FA), (0x26FD, 0x26FD), (0x2702, 0x2702), (0x2705, 0x2705), (0x2708, 0x270D),
            (0x270F, 0x270F), (0x2712, 0x2712), (0x2714, 0x2714), (0x2716, 0x2716), (0x271D, 0x271D), (0x2721, 0x2721), (0x2728, 0x2728),
            (0x2733, 0x2734), (0x2744, 0x2744), (0x2747, 0x2747), (0x274C, 0x274C), (0x274E, 0x274E), (0x2753, 0x2755), (0x2757, 0x2757),
            (0x2763, 0x2764), (0x2795, 0x2797), (0x27A1, 0x27A1), (0x27B0, 0x27B0), (0x27BF, 0x27BF), (0x2934, 0x2935), (0x2B05, 0x2B07),
            (0x2B1B, 0x2B1C), (0x2B50, 0x2B50), (0x2B55, 0x2B55), (0x3030, 0x3030), (0x303D, 0x303D), (0x3297, 0x3297), (0x3299, 0x3299),
            (0x1F004, 0x1F004), (0x1F0CF, 0x1F0CF), (0x1F170, 0x1F171), (0x1F17E, 0x1F17F), (0x1F18E, 0x1F18E), (0x1F191, 0x1F19A),
            (0x1F1E6, 0x1F1FF), (0x1F201, 0x1F202), (0x1F21A, 0x1F21A), (0x1F22F, 0x1F22F), (0x1F232, 0x1F23A), (0x1F250, 0x1F251),
            (0x1F300, 0x1F6FF), (0x1F7E0, 0x1F7EB), (0x1F7F0, 0x1F7F0), (0x1F900, 0x1FAFF),
        };

        /// <summary>A name without its emoji and without the gaps they leave. Empty when there was nothing else.</summary>
        internal static string WithoutEmoji(string name)
        {
            var kept = new StringBuilder();
            // by what is seen as one sign: a family or a flag is several characters
            for (var signs = StringInfo.GetTextElementEnumerator(name ?? ""); signs.MoveNext();)
            {
                string sign = signs.GetTextElement();
                bool emoji = sign.Contains('\uFE0F') || sign.Contains('\u20E3') || sign.EnumerateRunes().Any(r => Emoji.Any(e => r.Value >= e.From && r.Value <= e.To));
                if (!emoji) kept.Append(sign);
            }
            return string.Join(' ', kept.ToString().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        void Publish(IReadOnlyList<VoicePerson> people, CancellationToken stop)
        {
            lock (_gate)
            {
                if (stop.IsCancellationRequested) return;
                // while the user drags, Discord still reports the volumes from a moment ago
                _people = people.Select(p => _wanted.TryGetValue(p.Id, out var v) ? p with { Volume = v.Volume, Mute = v.Mute } : p)
                    .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();
            }
            Changed?.Invoke();
        }

        static string Text(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        static async Task<Stream> OpenPipe(CancellationToken stop)
        {
            // the list, and not File.Exists: that one would open the pipe
            foreach (var path in Directory.EnumerateFiles(@"\\.\pipe\", "discord-ipc-?").OrderBy(p => p, StringComparer.Ordinal))
            {
                var pipe = new NamedPipeClientStream(".", Path.GetFileName(path), PipeDirection.InOut, PipeOptions.Asynchronous);
                try { await pipe.ConnectAsync(1000, stop).ConfigureAwait(false); return pipe; }
                catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { pipe.Dispose(); }
            }
            return null;
        }

        static async Task<string> Exchange(string code, string verifier, CancellationToken stop)
        {
            using var http = new HttpClient { Timeout = Soon };
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = ClientId, ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = Redirect, ["code_verifier"] = verifier,
            });
            using var answer = await http.PostAsync("https://discord.com/api/oauth2/token", form, stop).ConfigureAwait(false);
            if (!answer.IsSuccessStatusCode) throw new RefusedException("token: " + (int)answer.StatusCode);
            using var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(stop).ConfigureAwait(false));
            return Text(body.RootElement, "access_token") ?? throw new RefusedException("token: none in the answer");
        }

        /// <summary>The frames on the pipe: [kind][length][JSON], both numbers of 4 bytes.</summary>
        sealed class Link
        {
            const int Greeting = 0, Frame = 1, Close = 2, Ping = 3, Pong = 4, MaxFrame = 16 * 1024 * 1024;
            readonly Stream _pipe;
            readonly CancellationToken _over;
            readonly SemaphoreSlim _writing = new SemaphoreSlim(1, 1);
            readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement>> _asked = new ConcurrentDictionary<string, TaskCompletionSource<JsonElement>>();
            volatile bool _closed;

            public event Action<string, JsonElement> Told;

            public Link(Stream pipe, CancellationToken over) { _pipe = pipe; _over = over; }

            async Task Send(int kind, string json)
            {
                int n = Encoding.UTF8.GetByteCount(json);
                var frame = new byte[8 + n];
                BitConverter.TryWriteBytes(frame.AsSpan(0), kind);
                BitConverter.TryWriteBytes(frame.AsSpan(4), n);
                Encoding.UTF8.GetBytes(json, 0, json.Length, frame, 8);
                await _writing.WaitAsync(_over).ConfigureAwait(false);
                try { await _pipe.WriteAsync(frame, _over).ConfigureAwait(false); }
                finally { _writing.Release(); }
            }

            async Task<(int Kind, JsonElement Data)> Read()
            {
                var head = new byte[8];
                await _pipe.ReadExactlyAsync(head, _over).ConfigureAwait(false);
                int n = BitConverter.ToInt32(head, 4);
                if (n < 0 || n > MaxFrame) throw new InvalidDataException("frame of " + n + " bytes");
                var body = new byte[n];
                await _pipe.ReadExactlyAsync(body, _over).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(body);
                return (BitConverter.ToInt32(head, 0), doc.RootElement.Clone());
            }

            /// <summary>Not waited for: reading goes on, or both sides could wait for the other to read.</summary>
            async Task Answer(JsonElement ping)
            {
                try { await Send(Pong, ping.GetRawText()).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { }   // Listen hears of it
            }

            public async Task Greet(string client, TimeSpan wait)
            {
                await Send(Greeting, JsonSerializer.Serialize(new { v = 1, client_id = client })).WaitAsync(wait, _over).ConfigureAwait(false);
                while (true)
                {
                    var (kind, data) = await Read().WaitAsync(wait, _over).ConfigureAwait(false);
                    if (kind == Frame) return;
                    if (kind == Close) throw new RefusedException("greeting: " + Why(data));
                    if (kind == Ping) _ = Answer(data);
                }
            }

            /// <summary>Hands out answers and events until the connection ends, which is always an exception.</summary>
            public async Task Listen()
            {
                Exception end = null;
                try
                {
                    while (true)
                    {
                        var (kind, data) = await Read().ConfigureAwait(false);
                        if (kind == Ping) { _ = Answer(data); continue; }
                        if (kind == Close) throw new RefusedException("closed: " + Why(data));
                        if (kind != Frame) continue;
                        if (Text(data, "nonce") is string nonce && _asked.TryRemove(nonce, out var asked)) asked.TrySetResult(data);
                        else if (Text(data, "evt") is string what && data.TryGetProperty("data", out var told)) Told?.Invoke(what, told);
                    }
                }
                catch (Exception ex) { end = ex; throw; }
                finally
                {
                    _closed = true;
                    foreach (var id in _asked.Keys) if (_asked.TryRemove(id, out var asked)) asked.TrySetException(end ?? new IOException("closed"));
                }
            }

            public async Task<JsonElement> Ask(string command, object args, TimeSpan wait, string what = null)
            {
                string nonce = Guid.NewGuid().ToString();
                var asked = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
                _asked[nonce] = asked;
                try
                {
                    if (_closed) throw new IOException("closed");
                    var frame = new Dictionary<string, object> { ["cmd"] = command, ["args"] = args, ["nonce"] = nonce };
                    if (what != null) frame["evt"] = what;
                    await Send(Frame, JsonSerializer.Serialize(frame)).WaitAsync(wait, _over).ConfigureAwait(false);
                    var answer = await asked.Task.WaitAsync(wait, _over).ConfigureAwait(false);
                    answer.TryGetProperty("data", out var data);
                    if (Text(answer, "evt") == "ERROR") throw new RefusedException(command + ": " + Why(data));
                    return data;
                }
                finally { _asked.TryRemove(nonce, out _); }
            }

            static string Why(JsonElement data) => data.ValueKind == JsonValueKind.Object && data.TryGetProperty("code", out var code) ? code + " " + Text(data, "message") : "no reason given";
        }
    }
}
