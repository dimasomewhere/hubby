using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EdgeMixer
{
    /// <summary>
    /// The output device of one app, like "App volume and device preferences" in Windows settings. Windows keeps the
    /// choice for the program itself, so it holds after a restart of the app. The interface is not documented and
    /// was changed in Windows 10 21H2; on older Windows, or if it is missing, nothing is changed and false is returned.
    /// </summary>
    static class AudioRouting
    {
        const string RenderClass = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
        const string Prefix = @"\\?\SWD#MMDEVAPI#";
        static IAudioPolicyConfigFactory _factory;
        static bool _tried;

        static IAudioPolicyConfigFactory Factory()
        {
            if (_tried) return _factory;
            _tried = true;
            if (Environment.OSVersion.Version.Build < 21390) return null;
            try
            {
                const string name = "Windows.Media.Internal.AudioPolicyConfig";
                WindowsCreateString(name, name.Length, out IntPtr hName);
                try
                {
                    var iid = typeof(IAudioPolicyConfigFactory).GUID;
                    int hr = RoGetActivationFactory(hName, ref iid, out object factory);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                    _factory = (IAudioPolicyConfigFactory)factory;
                }
                finally { WindowsDeleteString(hName); }
            }
            catch (Exception ex) { Log.Error("AudioRouting.Factory", ex); }
            return _factory;
        }

        public static bool Available => Factory() != null;

        /// <summary>The device chosen for the process, or null when it follows the Windows default.</summary>
        public static string Get(int pid)
        {
            var f = Factory();
            if (f == null || pid <= 0) return null;
            try
            {
                if (f.GetPersistedDefaultAudioEndpoint((uint)pid, 0, 1, out IntPtr h) < 0 || h == IntPtr.Zero) return null;
                string s;
                try { s = Marshal.PtrToStringUni(WindowsGetStringRawBuffer(h, out _)); }
                finally { WindowsDeleteString(h); }
                if (string.IsNullOrEmpty(s)) return null;
                int a = s.IndexOf("MMDEVAPI#", StringComparison.OrdinalIgnoreCase);
                int b = s.LastIndexOf("#{", StringComparison.Ordinal);
                return a >= 0 && b > a ? s.Substring(a + 9, b - a - 9) : null;
            }
            catch (Exception ex) { Log.Error("AudioRouting.Get " + pid, ex); return null; }
        }

        /// <summary>Sends the processes to the device; null sends them back to the Windows default.</summary>
        public static bool Set(IEnumerable<int> pids, string deviceId)
        {
            var f = Factory();
            if (f == null) return false;
            bool ok = true;
            IntPtr h = IntPtr.Zero;
            try
            {
                if (deviceId != null)
                {
                    string full = Prefix + deviceId + RenderClass;
                    WindowsCreateString(full, full.Length, out h);
                }
                foreach (int pid in pids)
                {
                    if (pid <= 0) continue;
                    // console and multimedia: what players and browsers use; communications stays with Windows
                    for (int role = 0; role < 2; role++)
                    {
                        int hr = f.SetPersistedDefaultAudioEndpoint((uint)pid, 0, role, h);
                        if (hr < 0) { ok = false; Log.Error("AudioRouting.Set " + pid, Marshal.GetExceptionForHR(hr)); }
                    }
                }
            }
            catch (Exception ex) { Log.Error("AudioRouting.Set", ex); ok = false; }
            finally { if (h != IntPtr.Zero) WindowsDeleteString(h); }
            return ok;
        }

        // IInspectable comes first; the methods before the three used here only hold their slots.
        [ComImport, Guid("ab3d4648-e242-459f-b02f-541c70306324"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioPolicyConfigFactory
        {
            void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
            void S1(); void S2(); void S3(); void S4(); void S5(); void S6(); void S7(); void S8(); void S9(); void S10();
            void S11(); void S12(); void S13(); void S14(); void S15(); void S16(); void S17(); void S18(); void S19();
            [PreserveSig] int SetPersistedDefaultAudioEndpoint(uint pid, int flow, int role, IntPtr deviceId);
            [PreserveSig] int GetPersistedDefaultAudioEndpoint(uint pid, int flow, int role, out IntPtr deviceId);
            [PreserveSig] int ClearAllPersistedApplicationDefaultEndpoints();
        }

        [DllImport("combase.dll", PreserveSig = true)]
        static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr h, out uint length);
    }
}
