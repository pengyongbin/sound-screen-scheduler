using System;
using System.Runtime.InteropServices;

namespace SoundScreenScheduler.Native
{
    /// <summary>系统默认播放设备的静音开关（WASAPI）。</summary>
    internal static class AudioEndpoint
    {
        public static bool IsMuted()
        {
            IAudioEndpointVolume volume = Open();
            try
            {
                bool muted;
                int hr = volume.GetMute(out muted);
                if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }
                return muted;
            }
            finally
            {
                Marshal.ReleaseComObject(volume);
            }
        }

        public static void SetMuted(bool muted)
        {
            IAudioEndpointVolume volume = Open();
            try
            {
                Guid ctx = Guid.Empty;
                int hr = volume.SetMute(muted, ref ctx);
                if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }
            }
            finally
            {
                Marshal.ReleaseComObject(volume);
            }
        }

        static IAudioEndpointVolume Open()
        {
            IMMDeviceEnumerator enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDevice device;
            int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out device);
            if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }
            try
            {
                Guid iid = typeof(IAudioEndpointVolume).GUID;
                IntPtr raw;
                hr = device.Activate(ref iid, 23, IntPtr.Zero, out raw);
                if (hr != 0) { Marshal.ThrowExceptionForHR(hr); }
                try
                {
                    return (IAudioEndpointVolume)Marshal.GetTypedObjectForIUnknown(raw, typeof(IAudioEndpointVolume));
                }
                finally
                {
                    Marshal.Release(raw);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorComObject
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, out IntPtr iface);

        [PreserveSig]
        int OpenPropertyStore(int access, out IntPtr store);

        [PreserveSig]
        int GetId(out IntPtr id);

        [PreserveSig]
        int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(IntPtr notify);

        [PreserveSig]
        int UnregisterControlChangeNotify(IntPtr notify);

        [PreserveSig]
        int GetChannelCount(out int count);

        [PreserveSig]
        int SetMasterVolumeLevel(float levelDb, ref Guid ctx);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float level, ref Guid ctx);

        [PreserveSig]
        int GetMasterVolumeLevel(out float levelDb);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float level);

        [PreserveSig]
        int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid ctx);

        [PreserveSig]
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid ctx);

        [PreserveSig]
        int GetChannelVolumeLevel(uint channel, out float levelDb);

        [PreserveSig]
        int GetChannelVolumeLevelScalar(uint channel, out float level);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid ctx);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
