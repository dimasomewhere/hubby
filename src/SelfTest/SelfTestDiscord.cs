using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EdgeMixer
{
    /// <summary>A Discord for the self-test: answers on a pipe of its own the way the real one does.</summary>
    sealed class FakeDiscord
    {
        public sealed record Person(string id, string nick, double volume, bool mute = false);
        public readonly List<(string Command, string Event, JsonElement Args)> Heard = new List<(string, string, JsonElement)>();
        public readonly Dictionary<string, List<Person>> Channels = new Dictionary<string, List<Person>>();
        public string In;
        public bool Running = true, Permitted, Refuses, Starting, SendsRubbish;
        public int Tokens, Questions;
        NamedPipeServerStream _pipe;

        public int Count(string command) { lock (Heard) return Heard.Count(h => h.Command == command); }
        public JsonElement Last(string command) { lock (Heard) return Heard.Last(h => h.Command == command).Args; }

        public async Task<Stream> Open(CancellationToken stop)
        {
            if (!Running) return null;
            string name = "edgemixer-test-" + Guid.NewGuid();
            var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            var met = server.WaitForConnectionAsync(stop);
            await client.ConnectAsync(stop);
            await met;
            _pipe = server;
            _ = Serve(server);
            return client;
        }

        public Task<string> Exchange(string code, string verifier, CancellationToken stop)
        {
            string challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            if (code != "code" || Last("AUTHORIZE").GetProperty("code_challenge").GetString() != challenge) throw new InvalidOperationException("wrong code or verifier");
            Tokens++;
            return Task.FromResult("token");
        }

        public void Quit() { Running = false; _pipe.Dispose(); }

        public Task Tell(string what, object data) => Send(_pipe, new { cmd = "DISPATCH", evt = what, data, nonce = (string)null });
        public static object State(Person p) => new { p.nick, p.volume, p.mute, user = new { p.id, username = p.nick } };

        async Task Send(Stream pipe, object frame, int kind = 1)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(frame);
            await pipe.WriteAsync(BitConverter.GetBytes(kind).Concat(BitConverter.GetBytes(body.Length)).Concat(body).ToArray());
        }

        async Task Serve(Stream pipe)
        {
            try
            {
                while (true)
                {
                    var head = new byte[8];
                    await pipe.ReadExactlyAsync(head);
                    var body = new byte[BitConverter.ToInt32(head, 4)];
                    await pipe.ReadExactlyAsync(body);
                    var f = JsonDocument.Parse(body).RootElement;
                    if (BitConverter.ToInt32(head, 0) == 0)
                    {
                        if (SendsRubbish) { await pipe.WriteAsync(new byte[] { 1, 0, 0, 0, 255, 255, 255, 255 }); continue; }
                        await Send(pipe, new { ping = 1 }, 3);   // a ping comes in between at any time
                        await Send(pipe, new { cmd = "DISPATCH", evt = "READY", data = new { v = 1 } });
                        continue;
                    }
                    if (!f.TryGetProperty("cmd", out var c)) continue;   // the pong
                    string cmd = c.GetString(), nonce = f.GetProperty("nonce").GetString();
                    var args = f.GetProperty("args");
                    lock (Heard) Heard.Add((cmd, f.TryGetProperty("evt", out var e) ? e.GetString() : null, args));
                    bool shown = cmd == "AUTHORIZE" && !args.TryGetProperty("prompt", out _) && !Starting;
                    if (shown) { Questions++; await Task.Delay(60); Permitted |= !Refuses; }   // a person reads and clicks
                    if (cmd == "AUTHORIZE" && !Permitted) { await Send(pipe, new { cmd, evt = "ERROR", data = new { code = 5000, message = "denied" }, nonce }); continue; }
                    if (cmd == "SET_USER_VOICE_SETTINGS")
                    {
                        var all = Channels[In];
                        int i = all.FindIndex(p => p.id == args.GetProperty("user_id").GetString());
                        await Task.Delay(8);
                        await Tell("VOICE_STATE_UPDATE", State(all[i] with { volume = 3 }));   // word of an older value
                        all[i] = all[i] with { volume = args.GetProperty("volume").GetDouble(), mute = args.GetProperty("mute").GetBoolean() };
                        await Tell("VOICE_STATE_UPDATE", State(all[i]));
                    }
                    object data = cmd switch
                    {
                        "AUTHORIZE" => new { code = "code" },
                        "AUTHENTICATE" => new { user = new { id = "me" } },
                        "GET_SELECTED_VOICE_CHANNEL" => In == null ? null : new { id = In, voice_states = Channels[In].Select(State).ToArray() },
                        _ => new { },
                    };
                    await Send(pipe, new { cmd, data, nonce });
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { }
        }
    }

    public sealed partial class OverlayWindow
    {
        async Task TestDiscord(Action<string, bool> check)
        {
            static async Task<bool> Until(Func<bool> so) { for (int i = 0; i < 300 && !so(); i++) await Task.Delay(10); return so(); }
            var fake = new FakeDiscord { In = "one", Running = false };
            fake.Channels["one"] = new List<FakeDiscord.Person> { new("me", "Я", 100), new("b", "Борис", 117.2), new("a", "Аня", 17.8, true) };
            fake.Channels["two"] = new List<FakeDiscord.Person> { new("me", "Я", 100), new("c", "Вера", 60) };
            using var voice = new DiscordVoice(fake.Open, fake.Exchange) { Retry = TimeSpan.FromMilliseconds(40), Person = TimeSpan.FromMilliseconds(40) };
            string Names() => string.Join(",", voice.People.Select(p => p.Name));
            voice.Start();
            await Task.Delay(150);
            check("switched on without Discord it waits", fake.Heard.Count == 0 && voice.People.Count == 0);
            fake.Running = fake.Starting = true;
            bool early = await Until(() => fake.Count("AUTHORIZE") >= 4);
            fake.Starting = false;
            check("a Discord that is still starting is tried again, then it asks once", early && await Until(() => voice.People.Count == 2) && fake.Questions == 1);
            check("the people of the channel come by name, without the user", Names() == "Аня,Борис" && voice.People[0] == new VoicePerson("a", "Аня", 17.8, true));
            check("the permission covers the voices and nothing else", string.Join(" ", fake.Last("AUTHORIZE").GetProperty("scopes").EnumerateArray()) == "rpc rpc.voice.read rpc.voice.write" && !fake.Last("AUTHORIZE").TryGetProperty("prompt", out _));

            for (int i = 0; i <= 200; i++) voice.SetVolume("a", i);
            bool atOnce = voice.People[0] is { Volume: 200, Mute: false };
            bool jumped = false;
            bool arrived = await Until(() => { jumped |= voice.People[0].Volume != 200; return fake.Channels["one"][2].volume == 200; });
            await Task.Delay(60);
            check("a drag sends its last value, not every step", atOnce && arrived && fake.Count("SET_USER_VOICE_SETTINGS") < 20 && !fake.Channels["one"][2].mute);
            check("and the slider does not jump back meanwhile", !jumped && voice.People[0].Volume == 200);
            // the sound of one person off and on: the volume goes along, so nothing is lost
            async Task<bool> Rests(double volume, bool mute)
            {
                bool there = await Until(() => fake.Channels["one"][2].volume == volume && fake.Channels["one"][2].mute == mute);
                await Task.Delay(80);
                return there && voice.People[0].Volume == volume && voice.People[0].Mute == mute && fake.Channels["one"][2].volume == volume && fake.Channels["one"][2].mute == mute;
            }
            voice.SetVolume("a", 145); await Rests(145, false);
            voice.SetMute("a", true);
            bool offAtOnce = voice.People[0] is { Volume: 145, Mute: true }, off = await Rests(145, true);
            voice.SetMute("a", false);
            check("one person off and on again, as loud as before", offAtOnce && off && await Rests(145, false));
            for (int i = 0; i <= 60; i++) voice.SetVolume("a", i);
            voice.SetMute("a", true);
            check("a click right after a drag: off, and the drag is not lost", await Rests(60, true));
            voice.SetMute("a", false); voice.SetMute("a", true); voice.SetVolume("a", 90);
            check("a drag right after a click: on, at the new volume", await Rests(90, false));
            voice.SetVolume("a", 30); voice.SetMute("a", true); voice.SetMute("a", false); voice.SetMute("a", true);
            check("many clicks: the last one counts", await Rests(30, true));
            check("nobody else was touched", fake.Channels["one"][1] is { volume: 117.2, mute: false });
            voice.SetVolume("a", 200); await Rests(200, false);
            voice.SetVolume("nobody", 50); voice.SetVolume("b", 900);
            check("only people of the channel, up to 200", await Until(() => fake.Channels["one"][1].volume == 200) && (await Until(() => fake.Last("SET_USER_VOICE_SETTINGS").GetProperty("user_id").GetString() == "b")));

            await fake.Tell("VOICE_STATE_UPDATE", FakeDiscord.State(new("b", "Борис", 40)));
            bool heard = await Until(() => voice.People.Last().Volume == 40);
            await fake.Tell("VOICE_STATE_CREATE", FakeDiscord.State(new("d", "Глеб", 100)));
            bool came = await Until(() => Names() == "Аня,Борис,Глеб");
            await fake.Tell("VOICE_STATE_DELETE", FakeDiscord.State(new("a", "Аня", 200)));
            check("changes in Discord show, people come and go", heard && came && await Until(() => Names() == "Борис,Глеб"));
            // a family, a flag, a skin tone, a keycap, a heart with and without its variation selector
            var plain = new (string Name, string Left)[]
            {
                ("🔥 Аня 🎮", "Аня"), ("Бо\U0001F468\u200D\U0001F469\u200D\U0001F467рис", "Борис"), ("Глеб \U0001F1F7\U0001F1FA pro", "Глеб pro"), ("Ева\U0001F44B\U0001F3FD", "Ева"),
                ("Ян1\uFE0F\u20E3", "Ян"), ("\u2764\uFE0FИра\u2764", "Ира"), ("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007FTom", "Tom"), ("⚡✨", ""), ("", ""), (null, ""),
                ("★ Max_2007™ #1 ♡", "★ Max_2007™ #1 ♡"), ("ليلى", "ليلى"), ("さくら 王", "さくら 王"), ("José-Zoë", "José-Zoë"), ("Йожик", "Йожик"), ("𝓐𝓷𝔂𝓪", "𝓐𝓷𝔂𝓪"),
            };
            check("emoji go from a name, everything else stays: " + string.Join(", ", plain.Where(p => DiscordVoice.WithoutEmoji(p.Name) != p.Left).Select(p => p.Left)), plain.All(p => DiscordVoice.WithoutEmoji(p.Name) == p.Left));
            await fake.Tell("VOICE_STATE_CREATE", new { nick = "🔥", volume = 100, mute = false, user = new { id = "e", global_name = "✨Ева✨", username = "eva" } });
            check("a nickname of emoji alone gives way to the name", await Until(() => Names() == "Борис,Глеб,Ева"));
            fake.In = "two";
            await fake.Tell("VOICE_CHANNEL_SELECT", new { channel_id = "two" });
            check("another channel, other people", await Until(() => Names() == "Вера") && fake.Count("UNSUBSCRIBE") == 3 && fake.Last("SUBSCRIBE").GetProperty("channel_id").GetString() == "two");
            fake.In = null;
            await fake.Tell("VOICE_CHANNEL_SELECT", new { channel_id = (string)null });
            check("nobody outside a channel", await Until(() => voice.People.Count == 0));

            fake.In = "two";
            await fake.Tell("VOICE_CHANNEL_SELECT", new { channel_id = "two" });
            await Until(() => voice.People.Count == 1);
            fake.Quit();
            bool empty = await Until(() => voice.People.Count == 0);
            fake.Running = true;
            check("Discord may be restarted", empty && await Until(() => Names() == "Вера") && fake.Tokens == 1);
            voice.Stop();
            int before = fake.Heard.Count;
            await Task.Delay(120);
            check("off is off", voice.People.Count == 0 && fake.Heard.Count == before);

            using var quiet = new DiscordVoice(fake.Open, fake.Exchange) { Retry = TimeSpan.FromMilliseconds(20) };
            fake.SendsRubbish = true;
            quiet.Start();
            await Task.Delay(100);
            fake.SendsRubbish = false;
            check("with the permission nothing is asked again, and rubbish on the pipe is survived", await Until(() => quiet.People.Count == 1) && fake.Questions == 1 && fake.Last("AUTHORIZE").GetProperty("prompt").GetString() == "none");
            quiet.Stop();

            fake.Permitted = false; fake.Refuses = true;
            using var declined = new DiscordVoice(fake.Open, fake.Exchange) { Retry = TimeSpan.FromMilliseconds(10), Person = TimeSpan.FromMilliseconds(40) };
            declined.Start();
            int heardBefore = fake.Count("AUTHORIZE");
            bool tried = await Until(() => fake.Count("AUTHORIZE") >= heardBefore + 6);
            check("after a refusal there is no second question", tried && fake.Questions == 2);
            fake.Permitted = true;
            check("and it works as soon as it is permitted", await Until(() => declined.People.Count == 1) && fake.Questions == 2);
            declined.Stop();

            // the switch in the settings
            _discord = new DiscordVoice(fake.Open, fake.Exchange) { Retry = TimeSpan.FromMilliseconds(20), Person = TimeSpan.FromMilliseconds(40) };
            OpenPanel(Big.None); OpenPanel(Big.Settings); OpenSection(_discordPage, false); await Task.Delay(700); UpdateLayout();
            static IEnumerable<Toggle> Toggles(System.Windows.DependencyObject d) => Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(d))
                .Select(i => System.Windows.Media.VisualTreeHelper.GetChild(d, i)).SelectMany(c => c is Toggle t ? new[] { t } : Toggles(c));
            var voices = Toggles(_discordPage).Single(t => System.Windows.Automation.AutomationProperties.GetName((System.Windows.DependencyObject)t.Parent) == Loc.S(DiscordRow.Ru, DiscordRow.En));
            async Task Turn() { Toggle(); await Task.Delay(50); }   // a screen reader does it a moment later
            void Toggle() => ((System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement((System.Windows.UIElement)voices.Parent).GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)).Toggle();
            fake.Running = false;
            _osdName.Text = "";
            await Turn();
            await Task.Delay(120);
            check("the switch turns on without Discord, stays on and shows no message", voices.IsOn && _settings.DiscordVoices && _osdName.Text == "");
            fake.Running = true;
            check("the people come once Discord is started", await Until(() => _discord.People.Count == 1) && voices.IsOn);
            fake.Quit(); await Until(() => _discord.People.Count == 0);
            check("Discord closed: the switch stays on", voices.IsOn && _settings.DiscordVoices);
            await Turn();
            check("it turns off without Discord too", !voices.IsOn && !_settings.DiscordVoices);
            Toggle(); Toggle(); Toggle(); await Task.Delay(50); fake.Running = true;
            check("turned quickly, the last position counts", voices.IsOn && await Until(() => _discord.People.Count == 1));
            await Turn();
            check("switched off it forgets the people", !voices.IsOn && _discord.People.Count == 0);
            OpenPanel(Big.None);
            _discord = null;
            _settings.DiscordVoices = false;
        }
    }
}
