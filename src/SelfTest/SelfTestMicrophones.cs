using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace EdgeMixer
{
    /// <summary>Recording devices for the self-test: the real ones are never touched.</summary>
    sealed class FakeMicrophones
    {
        public sealed class Device
        {
            public string Id;
            public bool Mute, Used, Broken, IgnoresMute, IgnoresVolume, Here = true;
            public float Volume = 0.5f, Peak;
            public int Changes;
        }

        sealed class Handle : IMicrophone
        {
            readonly Device _d;
            readonly FakeMicrophones _of;
            public Handle(Device d, FakeMicrophones of) { _d = d; _of = of; }
            Device Now => !_d.Here || _d.Broken ? throw new InvalidOperationException("the device is gone") : _d;
            public string Id => _d.Id;
            public string Name => "Mic " + _d.Id;
            public bool Mute { get => Now.Mute; set { Now.Changes++; if (!_d.IgnoresMute) _d.Mute = value; } }
            public float Volume { get => Now.Volume; set { Now.Changes++; if (!_d.IgnoresVolume) _d.Volume = value; } }
            public float Peak => Now.Peak;
            public bool Used { get { _of.Questions++; return Now.Used; } }
            public void Dispose() => _of.Disposed++;
        }

        public readonly List<Device> All = new List<Device>();
        public readonly List<string> Told = new List<string>();
        public Device Main, Calls;
        public int Questions, Listed, Disposed, Saved;
        public DateTime Time = new DateTime(2026, 1, 1);

        public Device Add(string id, bool muted = false, bool used = false) { var d = new Device { Id = id, Mute = muted, Used = used }; All.Add(d); return d; }

        /// <summary>A second one with the same settings is Hubby after a restart.</summary>
        public Microphones Start(AppSettings s) => new Microphones(s,
            () => All.Where(d => d.Here).Select(d => { Listed++; return new Handle(d, this); }).ToList(),
            () => new[] { Main, Calls }.Where(d => d != null && d.Here).Select(d => new Handle(d, this)))
            { Tell = Told.Add, Now = () => Time, Save = () => Saved++ };
    }

    public sealed partial class OverlayWindow
    {
        /// <summary>The list in the card of the microphone.</summary>
        async Task MicrophoneChoiceChecks(Action<string, bool> check, Action<int> run, Action<Point> click)
        {
            bool wasOut = _expanded;
            Expand(); run(600);
            var micsWere = _audio.TestInputs;
            string outWas = _audio.OutputDevices().First(d => d.IsDefault).Id;
            _audio.TestInputs = SampleInputs();
            SetHovered(ItemOf(_audio.Mic)); run(600); UpdateLayout();
            Point Mid(FrameworkElement el) => el.TransformToAncestor(_root).Transform(new Point(el.ActualWidth / 2, el.ActualHeight / 2));
            check("microphone list: the title is the name of the microphone, with the chevron before the dots", _hcTitle.Text == _audio.TestInputs[0].Name && _hcChevron.IsVisible && _hcMore.IsVisible
                && _hcChevron.TransformToAncestor(_root).Transform(new Point(_hcChevron.ActualWidth, 0)).X <= _hcMore.TransformToAncestor(_root).Transform(new Point(0, 0)).X + 0.5);
            click(Mid(_hcTitleBox)); run(600); UpdateLayout();
            check("microphone list: a click on the title opens it, as with the outputs", _deviceListOpen && _hcDevices.Children.Count == 3 && _outputNames.Count == 3
                && Math.Abs(_cardBottom.Value - _cardTop.Value - HoverCardHeight()) < 0.3);
            check("microphone list: the reader hears which one is chosen", System.Windows.Automation.AutomationProperties.GetName(_outputNames[0].row).EndsWith(Loc.S(", выбрано", ", selected"))
                && Access.Of(_hcTitleBtn).Name() == Loc.S("Микрофон", "Microphone") + ": " + _audio.TestInputs[0].Name);
            click(Mid(_hcMore)); run(600);
            check("microphone list: the dots close it and open the actions", !_deviceListOpen && _menuOpen);
            click(Mid(_hcTitleBox)); run(600); UpdateLayout();
            check("microphone list: and the other way round", _deviceListOpen && !_menuOpen);
            click(Mid(_outputNames[1].row)); run(600);
            check("microphone list: a click chooses the microphone, the outputs stay", !_deviceListOpen && _audio.TestInputs[1].IsDefault && !_audio.TestInputs[0].IsDefault
                && _hcTitle.Text == _audio.TestInputs[1].Name && _audio.OutputDevices().First(d => d.IsDefault).Id == outWas);
            check("microphone list: a long name runs under the pointer only", _hcTitleRun.Runs && _hcTitleRun.Offset == 0);

            ToggleDeviceList(); run(600);
            _audio.TestInputs = _audio.TestInputs.Take(2).ToList(); RefreshDeviceList(); run(600);
            check("microphone list: one that is pulled out leaves the open list", _deviceListOpen && _hcDevices.Children.Count == 2 && Math.Abs(_cardBottom.Value - _cardTop.Value - HoverCardHeight()) < 0.3);
            _audio.TestInputs = new List<AudioService.OutputDevice>(); RefreshDeviceList(); run(600);
            check("microphone list: without any it says so", _deviceListOpen && _hcDevices.Children.Count == 1 && ((TextBlock)_hcDevices.Children[0]).Text == Loc.S("Нет микрофона", "No microphone") && _hcTitle.Text == Loc.S("Микрофон", "Microphone"));
            OnKey(System.Windows.Input.Key.Escape); run(300);
            check("microphone list: Esc closes it, the card stays", !_deviceListOpen && _cardApp == _audio.Mic);
            _audio.TestInputs = SampleInputs(); _audio.TestSwitchFails = true; _osdName.Text = "";
            bool taken = await SwitchInput("m2");
            check("microphone list: a refusal is told", !taken && _osdName.Text == Loc.S("Не удалось переключить микрофон", "Couldn’t switch the microphone"));
            _audio.TestSwitchFails = false;
            _audio.TestInputs = micsWere; SetHovered(null); run(400);
            if (!wasOut) { Collapse(); run(600); }

            // which one the ring stands for, on the fake devices
            var f = new FakeMicrophones();
            f.Main = f.Calls = f.Add("desk"); var talk = f.Add("talk", used: true); talk.Volume = 0.3f;
            var s = new AppSettings(); var m = f.Start(s);
            m.Open(); string before = m.Shown;
            f.Main = f.Calls = f.Add("new"); f.Main.Volume = 0.9f; m.ShowDefault();
            check("microphone list: the slider goes to the chosen one, the one in use still follows", before == "talk" && m.Shown == "new" && m.Volume == 0.9f);
            m.SetVolume(0.6f);
            check("microphone list: both get the volume", f.Main.Volume == 0.6f && talk.Volume == 0.6f);
            var fourth = f.Add("fourth"); m.Mute = true; fourth.Mute = false; m.Look(); bool alone = !fourth.Mute;
            m.Silence("fourth"); f.Main = f.Calls = fourth; m.ShowDefault(); m.Look();
            check("microphone list: chosen during the mute it is muted too, the mute stays", alone && fourth.Mute && m.Mute && s.MicOff);
            m.Mute = false;
            check("microphone list: and comes back with the others", f.All.All(d => !d.Mute));
            m.Close();
        }

        void MicrophoneChecks(Action<string, bool> check)
        {
            (FakeMicrophones f, AppSettings s, Microphones m) Desk()
            {
                var made = new FakeMicrophones();
                made.Main = made.Calls = made.Add("desk");
                made.Add("headset", used: true);
                made.Add("mine", muted: true);
                var kept = new AppSettings();
                return (made, kept, made.Start(kept));
            }
            static bool Near(double a, double b, double by) => Math.Abs(a - b) <= by;
            string Muted(FakeMicrophones f) => string.Join(",", f.All.Where(d => d.Mute).Select(d => d.Id));

            var (f, s, m) = Desk();
            m.Mute = true;
            check("microphone: off mutes every one, also the one only Discord listens to", m.Mute && Muted(f) == "desk,headset,mine" && s.MicOff && f.Saved > 0);
            m.Mute = false;
            check("microphone: on again, the one the user had muted stays muted", !m.Mute && Muted(f) == "mine" && !s.MicOff && s.MicMuted.Count == 0);

            m.Mute = true;
            var again = AppSettings.Parse(s.ToJson(), out string micDamage);
            var after = f.Start(again); after.Look();
            check("microphone: the mute outlives a restart", micDamage == null && after.Mute && again.MicOff && Muted(f) == "desk,headset,mine");
            after.Mute = false;
            check("microphone: after the restart only the own ones come back", Muted(f) == "mine");

            (f, s, m) = Desk(); m.Mute = true;
            var late = f.Add("late"); m.Look(false); bool notYet = !late.Mute; m.Look();
            check("microphone: one connected during the mute is muted too", notYet && late.Mute && s.MicMuted.Contains("late"));
            f.Main = f.Calls = late;
            check("microphone: another default one changes nothing about the mute", m.Mute);
            late.Here = false; f.Main = f.Calls = f.All[0]; m.Mute = false; bool owedStill = s.MicMuted.Contains("late");
            late.Here = true; m.Look();
            check("microphone: one that was away gets its sound when it is back", owedStill && !late.Mute && !m.Busy);

            (f, s, m) = Desk(); m.Mute = true; f.All[0].Mute = false;
            bool seenAtOnce = !m.Mute; m.Look(false);
            check("microphone: a mute lifted in Windows is over, for all", seenAtOnce && !s.MicOff && Muted(f) == "mine");
            m.Mute = true;
            check("microphone: and the next press mutes again", m.Mute && Muted(f) == "desk,headset,mine");

            (f, s, m) = Desk(); f.All[1].Used = false; m.Mute = true; f.All[1].Mute = false; m.Look(); m.Look();
            check("microphone: another one switched on in Windows is left alone", !f.All[1].Mute && m.Mute && s.MicOff);
            var second = f.Start(AppSettings.Parse(s.ToJson(), out _)); second.Look();
            check("microphone: also after a restart", !f.All[1].Mute && second.Mute);
            m.Mute = false; m.Mute = true;
            check("microphone: a new mute takes it again", f.All[1].Mute);

            (f, s, m) = Desk(); f.All[0].Broken = true; m.Mute = true; m.Look(); m.Look();
            check("microphone: a broken one does not hold up the others and is logged once", f.All[1].Mute && f.Told.Count == 1 && f.Told[0].Contains("Mic desk"));
            f.All[0].Broken = false; m.Look();
            check("microphone: it is muted once it answers", f.All[0].Mute && m.Mute);

            (f, s, m) = Desk(); f.All[0].IgnoresMute = true; m.Mute = true; m.Look(); m.Look();
            check("microphone: one that does not obey is not shown as off, the log says so once", !m.Mute && f.All[1].Mute && f.All[0].Changes == 1 && f.Told.Count(x => x.Contains("did not take the mute")) == 1);
            m.Mute = true;
            check("microphone: the second press gives the others back", Muted(f) == "mine" && !s.MicOff);

            // the volume
            (f, s, m) = Desk(); var calls = f.Add("calls"); f.Calls = calls; var idle = f.Add("idle");
            f.All[1].Volume = 0.3f; f.All[1].Peak = 0.7f; m.Open();
            check("microphone: the slider and the level belong to the one in use", Near(m.Volume ?? -1, 0.3, 0.001) && Near(m.Peak, 0.7, 0.001));
            m.SetVolume(0.8f);
            check("microphone: the volume goes to the default ones and the one in use, to no other", new[] { f.Main, calls, f.All[1] }.All(d => Near(d.Volume, 0.8, 0.001)) && idle.Changes == 0 && f.All[2].Changes == 0);
            f.All[1].Volume = 0.4f; f.All[1].Used = false; idle.Used = true; idle.Volume = 0.1f; f.Time = f.Time.AddSeconds(5); m.Look();
            check("microphone: the slider does not jump when a program stops or starts to record", Near(m.Volume ?? -1, 0.4, 0.001));
            m.SetVolume(0.6f);
            check("microphone: but one taken into use meanwhile follows it", Near(idle.Volume, 0.6, 0.001) && Near(f.All[1].Volume, 0.6, 0.001));
            m.Close(); idle.Volume = 0.2f; m.Open();
            check("microphone: the next time the panel opens it shows the new one", Near(m.Volume ?? -1, 0.2, 0.001));
            idle.Here = false; f.Main.Volume = 0.9f;
            check("microphone: pulled out, it gives way to the default one", Near(m.Volume ?? -1, 0.9, 0.001));
            idle.Here = true; f.All[1].Used = true; m.Close(); m.Open();
            check("microphone: with two in use the default one is shown", Near(m.Volume ?? -1, 0.9, 0.001));
            m.Close(); int asked = f.Questions; for (int i = 0; i < 5; i++) { f.Time = f.Time.AddSeconds(4); m.Look(); }
            check("microphone: with the panel closed nobody asks which one is in use", f.Questions == asked);
            check("microphone: no device object is left behind", f.Disposed >= f.Listed);

            (f, s, m) = Desk(); f.All[0].IgnoresVolume = true; m.SetVolume(0.9f); m.SetVolume(0.1f);
            check("microphone: a refused volume is logged once with the old and the new value, the others get it", f.Told.Count == 1 && f.Told[0].Contains("Mic desk") && f.Told[0].Contains((0.5f).ToString("0.00")) && f.Told[0].Contains((0.9f).ToString("0.00")) && Near(f.All[1].Volume, 0.1, 0.001));
            (f, s, m) = Desk(); m.SetVolume(0.9f); f.All[0].Volume = 0.3f; f.Time = f.Time.AddSeconds(2); m.Look(false);
            check("microphone: so is a volume that another program has set back", f.Told.Count == 1 && f.Told[0].Contains("outside Hubby"));

            // the ring, the hotkey and the solo go the same way
            (f, s, m) = Desk(); var micsBefore = _audio.Microphones; _audio.Microphones = m; _audio.Mic.Sample = false;
            f.Main.Mute = true; RunHotkey("mic");
            check("microphone: the key looks at the one in use: a muted default one is not enough", Muted(f) == "desk,headset,mine" && _audio.Mic.Mute);
            RunHotkey("mic");
            check("microphone: the key switches them on again", !_audio.Mic.Mute && !f.All[1].Mute);
            _audio.Mic.SetVolume(0.25, true);
            check("microphone: the ring sets the volume of the same ones", Near(f.Main.Volume, 0.25, 0.001) && Near(f.All[1].Volume, 0.25, 0.001) && Near(_audio.Mic.Volume, 0.25, 0.001));
            var alone = _audio.AllApps.First(a => IsApp(a)); int touched = f.All.Sum(d => d.Changes);
            ToggleSolo(alone); ToggleSolo(alone);
            check("microphone: the solo does not touch any of them", f.All.Sum(d => d.Changes) == touched);
            _audio.Mic.Sample = true; m.Close(); _audio.Microphones = micsBefore;
        }
    }
}
