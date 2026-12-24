using System;
using System.Collections.Generic;
using System.Linq;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace EdgeMixer
{
    public enum SoundKind { Speakers, Headphones, Mic }

    /// <summary>An output or a microphone that is connected.</summary>
    public sealed record SoundDevice(string Id, string Name, SoundKind Kind)
    {
        public bool IsMic => Kind == SoundKind.Mic;
    }

    public enum DeviceChange { Connected, Gone, Output, Mic }

    /// <summary>One thing to tell about the sound devices.</summary>
    /// <param name="Now">The output that took over from the one that is gone, if the sound went through it.</param>
    public sealed record DeviceNews(DeviceChange What, SoundDevice Device, string Now = null);

    /// <summary>The connected sound devices and the ones Windows uses by default.</summary>
    public sealed record SoundState(IReadOnlyList<SoundDevice> All, string Output, string Mic)
    {
        /// <summary>
        /// What is new since the earlier state, or null. Windows reports one pair of headphones as an output and a
        /// microphone and often makes them the default at once: that is one piece of news, about the output.
        /// </summary>
        public static DeviceNews Compare(SoundState old, SoundState now)
        {
            if (old == null || now == null) return null;
            var came = now.All.Where(d => old.All.All(o => o.Id != d.Id)).OrderByDescending(d => d.Id == now.Output).ThenBy(d => d.IsMic).FirstOrDefault();
            if (came != null) return new DeviceNews(DeviceChange.Connected, came);
            string Name(string id) => now.All.FirstOrDefault(d => d.Id == id)?.Name;
            var gone = old.All.Where(d => now.All.All(n => n.Id != d.Id)).OrderByDescending(d => d.Id == old.Output).ThenBy(d => d.IsMic).FirstOrDefault();
            if (gone != null) return new DeviceNews(DeviceChange.Gone, gone, gone.Id == old.Output ? Name(now.Output) : null);
            if (now.Output != old.Output && now.All.FirstOrDefault(d => d.Id == now.Output) is SoundDevice output) return new DeviceNews(DeviceChange.Output, output);
            if (now.Mic != old.Mic && now.All.FirstOrDefault(d => d.Id == now.Mic) is SoundDevice mic) return new DeviceNews(DeviceChange.Mic, mic);
            return null;
        }

        /// <summary>Asks Windows; slow (about 45 ms for the name of a device not seen before), so not for the UI
        /// thread. Null if Windows failed on the way: half a list would look like devices that are gone.</summary>
        public static SoundState Read(SoundState before)
        {
            try
            {
                using var all = new MMDeviceEnumerator();
                var list = new List<SoundDevice>();
                foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
                    foreach (var d in all.EnumerateAudioEndPoints(flow, DeviceState.Active))
                        using (d) list.Add(before?.All.FirstOrDefault(x => x.Id == d.ID) ?? new SoundDevice(d.ID, d.FriendlyName, KindOf(d, flow)));
                string Default(DataFlow flow, Role role)
                {
                    if (!all.HasDefaultAudioEndpoint(flow, role)) return null;
                    using var d = all.GetDefaultAudioEndpoint(flow, role);
                    return d.ID;
                }
                return new SoundState(list, Default(DataFlow.Render, Role.Multimedia), Default(DataFlow.Capture, Role.Console));
            }
            catch (Exception ex) { Log.Error("Devices.Read", ex); return null; }
        }

        static SoundKind KindOf(MMDevice d, DataFlow flow)
        {
            if (flow == DataFlow.Capture) return SoundKind.Mic;
            try { return Convert.ToInt32(d.Properties[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value) is 3 or 5 ? SoundKind.Headphones : SoundKind.Speakers; }   // headphones, headset
            catch (Exception ex) { Log.Error("Devices.KindOf", ex); return SoundKind.Speakers; }
        }

        /// <summary>The charge of the device by its name in the battery list. Of two earbuds, the lower one; their case does not count.</summary>
        public static int? ChargeOf(SoundDevice d, IEnumerable<BatteryDevice> batteries)
        {
            static string Product(string name) { int i = name.IndexOf(" ("); return i > 0 ? name.Substring(0, i) : name; }
            var own = batteries.Where(b => b.Kind != DeviceKind.AirPodsCase && Product(b.Name).Length > 2 && d.Name.Contains(Product(b.Name), StringComparison.OrdinalIgnoreCase)).ToList();
            return own.Count > 0 ? own.Min(b => b.Percent) : null;
        }
    }

    /// <summary>Hears from Windows that a sound device came, went or became the default one.</summary>
    public sealed class DeviceWatch : IMMNotificationClient, IDisposable
    {
        readonly MMDeviceEnumerator _all = new MMDeviceEnumerator();

        /// <summary>Raised on a thread of Windows, several times for one device.</summary>
        public event Action Changed;

        public void Start() => System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(_all.RegisterEndpointNotificationCallback(this));

        public void Dispose()
        {
            _all.UnregisterEndpointNotificationCallback(this);
            _all.Dispose();
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => Changed?.Invoke();
        public void OnDeviceAdded(string deviceId) => Changed?.Invoke();
        public void OnDeviceRemoved(string deviceId) => Changed?.Invoke();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => Changed?.Invoke();
        public void OnPropertyValueChanged(string deviceId, PropertyKey key) { }
    }
}
