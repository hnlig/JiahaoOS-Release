using System.Runtime.InteropServices;

namespace JiaohaoOS.Services;

/// <summary>
/// Windows 系统主音量控制（Core Audio IAudioEndpointVolume）。
/// 直接读写默认输出设备的系统音量与静音状态，无需任何第三方库；
/// 无音频设备时返回 false，由调用方自动降级。
/// </summary>
public static class SystemVolume
{
    private static readonly object Gate = new();
    private static IAudioEndpointVolume? _endpoint;
    private static bool _initTried;
    private static bool _failedRead;

    private static bool EnsureEndpoint()
    {
        if (_initTried) return _endpoint is not null;
        lock (Gate)
        {
            if (_initTried) return _endpoint is not null;
            _initTried = true;
            try
            {
                var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                int hr = enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out IMMDevice device);
                if (hr != 0 || device is null) return false;
                var iid = typeof(IAudioEndpointVolume).GUID;
                hr = device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object ep);
                if (hr != 0 || ep is null) return false;
                _endpoint = (IAudioEndpointVolume)ep;
                return true;
            }
            catch
            {
                _endpoint = null;
                return false;
            }
        }
    }

    /// <summary>读取系统主音量（0..1）与静音状态。</summary>
    public static bool TryGet(out double volume, out bool muted)
    {
        volume = 0;
        muted = false;
        if (!EnsureEndpoint()) return false;
        try
        {
            int hr = _endpoint!.GetMasterVolumeLevelScalar(out float v);
            if (hr != 0) { _failedRead = true; return false; }
            hr = _endpoint.GetMute(out bool m);
            if (hr != 0) { _failedRead = true; return false; }
            volume = Math.Max(0, Math.Min(1, v));
            muted = m;
            _failedRead = false;
            return true;
        }
        catch { _failedRead = true; return false; }
    }

    /// <summary>设置系统主音量（0..1）。</summary>
    public static bool TrySet(double volume)
    {
        if (!EnsureEndpoint()) return false;
        try
        {
            float v = (float)Math.Max(0, Math.Min(1, volume));
            return _endpoint!.SetMasterVolumeLevelScalar(v, IntPtr.Zero) == 0;
        }
        catch { return false; }
    }

    /// <summary>设置系统静音。</summary>
    public static bool TrySetMute(bool muted)
    {
        if (!EnsureEndpoint()) return false;
        try { return _endpoint!.SetMute(muted, IntPtr.Zero) == 0; }
        catch { return false; }
    }

    public static bool HadReadFailure => _failedRead;

    // ---------- Core Audio COM 互操作定义 ----------
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        [PreserveSig] int GetVolumeStepInfo(out uint step, out uint stepCount);
        [PreserveSig] int VolumeStepUp(IntPtr context);
        [PreserveSig] int VolumeStepDown(IntPtr context);
        [PreserveSig] int QueryHardwareSupport(out uint mask);
        [PreserveSig] int GetVolumeRange(out float min, out float max, out float inc);
    }
}
