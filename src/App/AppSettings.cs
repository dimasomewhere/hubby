using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace EdgeMixer
{
    /// <summary>An app hidden from the panel: its pin key (exe name) and the name shown in the settings.</summary>
    public sealed class HiddenApp
    {
        public string Key { get; set; }
        public string Name { get; set; }
        /// <summary>The program file, so its icon can be shown while the app is not running. Missing in files from 0.1.0.</summary>
        public string Path { get; set; }
    }

    public sealed class AppSettings
    {
        /// <summary>"Скрывать неактивные": on hides apps that are silent right now, even if they can play sound.</summary>
        public bool HideInactive { get; set; } = false;
        public bool ShowMaster { get; set; } = true;
        /// <summary>Show the Windows system sounds ring (missing in older settings files, so it defaults to on).</summary>
        public bool ShowSystem { get; set; } = true;
        /// <summary>Show the microphone ring (missing in older settings files: on).</summary>
        public bool ShowMic { get; set; } = true;
        /// <summary>The player in the column and in the cards of the apps that play (missing in older settings files: on).</summary>
        public bool ShowPlayer { get; set; } = true;
        /// <summary>The rings of Discord, all its editions (missing in older settings files: on). It is the only way to hide them:
        /// they are never in <see cref="Hidden"/>.</summary>
        public bool ShowDiscord { get; set; } = true;
        /// <summary>The VPN button, if INCY or Happ is installed (missing in older settings files: on).</summary>
        public bool ShowVpn { get; set; } = true;
        /// <summary>The button "Лимиты AI", if Claude Code or Codex is installed (missing in older settings files: on).</summary>
        public bool ShowAi { get; set; } = true;
        /// <summary>Services that are not wanted in its card: "claude", "codex". A new one is shown.</summary>
        public List<string> AiHidden { get; set; } = new List<string>();
        /// <summary>The program the VPN button connects with: "incy" or "happ"; null until one is chosen.</summary>
        public string VpnClient { get; set; }
        /// <summary>The list of servers shows only those marked as favourites in INCY (missing in older settings files: on).</summary>
        public bool VpnFavorites { get; set; } = true;
        /// <summary>A Windows notification when a device runs low (missing in older settings files: on).</summary>
        public bool BatteryAlerts { get; set; } = true;
        /// <summary>The handle tells about sound devices that come and go (missing in older settings files: on).</summary>
        public bool DeviceAlerts { get; set; } = true;
        /// <summary>Asks GitHub for a newer version at the start, when the settings open, every four hours and after sleep (missing in older settings files: on).</summary>
        public bool CheckUpdates { get; set; } = true;
        /// <summary>The hints about the mouse were seen.</summary>
        public bool HintsShown { get; set; } = false;
        /// <summary>The card of Discord has a volume for everyone in the voice channel. Discord asks for the permission once.</summary>
        public bool DiscordVoices { get; set; } = false;
        /// <summary>The program file of the browser the player stays with ("msedge.exe"); empty: it chooses itself.</summary>
        public string PlayerApp { get; set; } = "";
        /// <summary>The gradient behind the player moves and the bars of what plays dance (missing in older settings files: on).</summary>
        public bool PlayerAnimations { get; set; } = true;
        /// <summary>The gradient behind the player has the colours of the cover (missing in older settings files: on).</summary>
        public bool CoverColors { get; set; } = true;
        /// <summary>A wave of light runs along the folded handle, with music and without (missing in older settings files: on). The name is
        /// from the time it needed music: it stays, or the choice people made would be lost.</summary>
        public bool WaveWithMusic { get; set; } = true;
        /// <summary>The colour of the wave, one of OverlayWindow.WaveColors (missing in older settings files: white).</summary>
        public string WaveColor { get; set; } = "white";
        /// <summary>Action name → keys such as "Win+Alt+V"; an empty value switches the action off. Missing actions get
        /// their default (see OverlayWindow.HotkeyActions).</summary>
        public Dictionary<string, string> Hotkeys { get; set; } = new Dictionary<string, string>();
        /// <summary>What "Соло" muted and still has to give its sound back: "exe|output device" (only the exe in older files).</summary>
        public List<string> SoloMuted { get; set; } = new List<string>();
        /// <summary>The microphone was switched off here, and which recording devices that has muted; see <see cref="Microphones"/>.</summary>
        public bool MicOff { get; set; } = false;
        public List<string> MicMuted { get; set; } = new List<string>();
        /// <summary>"Слышно при Соло": apps that "Соло" does not mute. From the start that is Discord.</summary>
        public List<string> SoloHeard { get; set; } = new List<string>(AudioApp.DiscordKeys);
        /// <summary>The panel is at the left edge of the screen.</summary>
        public bool LeftEdge { get; set; } = false;
        /// <summary>The pointer opens the panel anywhere on its edge of the screen, not only at the handle (missing in older settings files: off).</summary>
        public bool EdgeOpens { get; set; } = false;
        /// <summary>"Обновление лимитов AI": a notice when a limit starts anew, and the resets it has told of: "codex|300" and their time.</summary>
        public bool AiAlerts { get; set; } = true;
        public Dictionary<string, DateTime> AiResetsTold { get; set; } = new Dictionary<string, DateTime>();
        /// <summary>"Отображать всегда": the column does not fold into the handle.</summary>
        public bool AlwaysShown { get; set; } = false;
        /// <summary>The monitor of the panel ("\\.\DISPLAY2"); empty for the main one, which also stands in for one that is not there.</summary>
        public string Monitor { get; set; } = "";
        public bool Autostart { get; set; } = false;
        /// <summary>UI language, a code from Loc.Languages; on the first start the language of Windows.</summary>
        public string Language { get; set; } = Loc.FromWindows();

        /// <summary>0 — dark, 2 — light, 3 — glass, 4 — dark or light like Windows. (1 was the removed graphite theme; it is read as dark.)</summary>
        public int Theme { get; set; } = 0;
        /// <summary>Executable names (lower case) that always stay in the panel.</summary>
        public List<string> Pinned { get; set; } = new List<string>();

        /// <summary>Apps the user hid from the panel (eye button in the card). Name is kept for the settings list,
        /// so an app that is not running can still be shown there and restored.</summary>
        public List<HiddenApp> Hidden { get; set; } = new List<HiddenApp>();

        /// <summary>Settings this version does not know, kept as they are for the version that wrote them.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement> Unknown { get; set; }

        static bool OfDiscord(string key) => Array.IndexOf(AudioApp.DiscordKeys, key) >= 0;

        /// <summary>Hidden from the panel. System sounds, the microphone and Discord have a switch of their own for it.</summary>
        public bool IsHidden(string key) => key switch { "system" => !ShowSystem, "mic" => !ShowMic, _ => OfDiscord(key) ? !ShowDiscord : Hidden.Exists(h => h.Key == key) };

        public void Hide(AudioApp app)
        {
            if (app.IsMic) ShowMic = false;
            else if (app.IsSystem) ShowSystem = false;
            else if (app.IsDiscord) ShowDiscord = false;
            else Hidden.Add(new HiddenApp { Key = app.PinKey, Name = app.Name, Path = app.Path });
        }

        public void Unhide(string key)
        {
            if (key == "mic") ShowMic = true;
            else if (key == "system") ShowSystem = true;
            else if (OfDiscord(key)) ShowDiscord = true;
            else Hidden.RemoveAll(h => h.Key == key);
        }

        internal static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgeMixer");
        static string FilePath => Path.Combine(Dir, "settings.json");
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunValue = "EdgeMixer";

        public static AppSettings Load()
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            try
            {
                var s = Parse(File.ReadAllText(FilePath), out string damaged);
                if (damaged == null) return s;
                Log.Error("Settings.Load", new InvalidDataException(damaged));
                return Rescue(s);
            }
            catch (Exception ex)
            {
                Log.Error("Settings.Load", ex);
                return Rescue(new AppSettings());
            }
        }

        /// <summary>A file that was not read whole: keeps a copy for the user instead of overwriting it on the next save,
        /// and takes the autostart state from the registry so a later save cannot silently remove it.</summary>
        static AppSettings Rescue(AppSettings s)
        {
            try { File.Copy(FilePath, FilePath + ".bad", true); }
            catch (Exception ex) { Log.Error("Settings.Load backup", ex); }
            s.Autostart = AutostartInRegistry() ?? s.Autostart;
            return s;
        }

        /// <summary>Reads the settings one by one: a value of the wrong kind falls back to its default, the others stay.
        /// <paramref name="damaged"/> says what could not be read, or is null. Text that is not a JSON object gives the defaults.</summary>
        internal static AppSettings Parse(string json, out string damaged)
        {
            damaged = null;
            var s = new AppSettings();
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind != JsonValueKind.Object) { damaged = "not a JSON object"; return s; }
                foreach (var field in doc.RootElement.EnumerateObject())
                {
                    var p = typeof(AppSettings).GetProperty(field.Name, BindingFlags.Public | BindingFlags.Instance);
                    if (p == null || p.Name == nameof(Unknown))
                    {
                        (s.Unknown ??= new Dictionary<string, JsonElement>())[field.Name] = field.Value.Clone();
                        continue;
                    }
                    try { p.SetValue(s, field.Value.Deserialize(p.PropertyType)); }
                    catch (JsonException ex) { damaged = $"{field.Name}: {ex.Message}"; }
                }
            }
            catch (JsonException ex) { damaged = ex.Message; }
            s.Normalize();
            return s;
        }

        internal string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

        /// <summary>Writes settings.json (through a temp file, so a crash never leaves it half-written) and then
        /// syncs the Run key. Returns false if the file could not be written; autostart is left alone then.</summary>
        public bool Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, ToJson());
                File.Move(tmp, FilePath, true);
            }
            catch (Exception ex)
            {
                Log.Error("Settings.Save", ex);
                return false;
            }
            return ApplyAutostart();
        }

        void Normalize()
        {
            Unknown?.Remove("ButtonNames");
            Unknown?.Remove("DropInSilence");   // the dot does not fall any more
            Unknown?.Remove("Position");   // there is one place for the panel now
            if (Theme is not (2 or 3 or EdgeMixer.Theme.AsWindows)) Theme = 0;
            if (!Loc.Known(Language)) Language = Loc.FromWindows();
            Pinned ??= new List<string>();
            Hidden ??= new List<HiddenApp>();
            SoloMuted ??= new List<string>();
            MicMuted ??= new List<string>();
            MicMuted.RemoveAll(string.IsNullOrEmpty);
            SoloHeard ??= new List<string>(AudioApp.DiscordKeys);
            Monitor ??= "";
            AiHidden ??= new List<string>();
            AiHidden.RemoveAll(string.IsNullOrEmpty);
            if (Array.TrueForAll(OverlayWindow.WaveColors, c => c.Id != WaveColor)) WaveColor = "white";
            PlayerApp ??= "";
            Hotkeys ??= new Dictionary<string, string>();
            Hidden.RemoveAll(h => h == null || string.IsNullOrEmpty(h.Key) || h.Key == "master" || h.Key == "system");
            if (Hidden.RemoveAll(h => OfDiscord(h.Key)) > 0) ShowDiscord = false;   // hidden before it had a switch
            Pinned.Remove("system");   // system sounds follow ShowSystem now, not a pin
        }

        /// <summary>True/false if the Run entry is present/absent, null if the registry cannot be read.</summary>
        static bool? AutostartInRegistry()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
                return key?.GetValue(RunValue) != null;
            }
            catch (Exception ex)
            {
                Log.Error("Settings.AutostartInRegistry", ex);
                return null;
            }
        }

        /// <summary>Makes the Run entry match <see cref="Autostart"/>, touching the registry only when they differ.</summary>
        internal bool ApplyAutostart()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
                if (key == null) { Log.Error("Settings.ApplyAutostart", new InvalidOperationException("Run key is missing")); return false; }
                if (Autostart && Environment.ProcessPath != null)
                {
                    string want = "\"" + Environment.ProcessPath + "\"";
                    if (key.GetValue(RunValue) as string != want) key.SetValue(RunValue, want);
                }
                else if (!Autostart && key.GetValue(RunValue) != null)
                    key.DeleteValue(RunValue, false);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Settings.ApplyAutostart", ex);
                return false;
            }
        }
    }
}
