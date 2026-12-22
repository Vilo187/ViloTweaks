using System.Globalization;
using System.Runtime.InteropServices;

namespace ViloTweaks;

/// <summary>
/// Background helper (ViloTweaks.exe --helper): keeps the buffer of the Windows audio engine at the minimum
/// the driver allows (same principle as spddl/LowAudioLatency, IAudioClient3). Runs without a window in the user session.
/// Controlled by C:\ProgramData\ViloTweaks\helper.cfg (run=0 ends it), status in %LOCALAPPDATA%\ViloTweaks.
/// </summary>
public static class Helper
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr props);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient3
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defPeriod, out long minPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr h);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object svc);
        [PreserveSig] int IsOffloadCapable(int category, out int capable);
        [PreserveSig] int SetClientProperties(IntPtr props);
        [PreserveSig] int GetBufferSizeLimits(IntPtr format, int eventDriven, out long min, out long max);
        [PreserveSig] int GetSharedModeEnginePeriod(IntPtr format, out uint def, out uint fund, out uint min, out uint max);
        [PreserveSig] int GetCurrentSharedModeEnginePeriod(out IntPtr format, out uint period);
        [PreserveSig] int InitializeSharedAudioStream(int streamFlags, uint periodFrames, IntPtr format, IntPtr sessionGuid);
    }

    static readonly Guid IID_AC3 = new("7ED4EE07-8E67-4CD4-8C1A-2B7A5987AD42");
    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    static IMMDevice DefaultDevice()
    {
        var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
        Check(en.GetDefaultAudioEndpoint(0, 0, out var dev));
        return dev;
    }

    static IAudioClient3 Client(IMMDevice dev)
    {
        var g = IID_AC3;
        Check(dev.Activate(ref g, 23, IntPtr.Zero, out var o));
        return (IAudioClient3)o;
    }

    static IAudioClient3 _active;
    static IntPtr _fmt = IntPtr.Zero;
    static string _id;
    static string _status = "";

    static void StartAudio()
    {
        if (_active != null) return;
        var dev = DefaultDevice();
        Check(dev.GetId(out var id));
        var c = Client(dev);
        Check(c.GetMixFormat(out var f));
        int rate = Marshal.ReadInt32(f, 4);
        Check(c.GetSharedModeEnginePeriod(f, out uint def, out _, out uint min, out _));
        Check(c.InitializeSharedAudioStream(0, min, f, IntPtr.Zero));
        Check(c.Start());
        _active = c; _fmt = f; _id = id;
        _status = min >= def
            ? string.Format(CultureInfo.GetCultureInfo("en-US"), "Audio: driver only allows {0:0.0} ms (no smaller buffer)", def * 1000.0 / rate)
            : string.Format(CultureInfo.GetCultureInfo("en-US"), "Audio buffer {0:0.0} ms instead of {1:0.0} ms", min * 1000.0 / rate, def * 1000.0 / rate);
    }

    static void StopAudio()
    {
        if (_active == null) return;
        try { _active.Stop(); } catch { }
        try { Marshal.ReleaseComObject(_active); } catch { }
        if (_fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(_fmt);
        _active = null; _fmt = IntPtr.Zero; _id = null;
    }

    static bool DeviceChanged()
    {
        if (_active == null) return false;
        try { Check(DefaultDevice().GetId(out var id)); return id != _id; } catch { return true; }
    }

    static Dictionary<string, string> ReadCfg(string path)
    {
        var h = new Dictionary<string, string>();
        foreach (var l in File.ReadAllLines(path))
        {
            int i = l.IndexOf('=');
            if (i > 0) h[l[..i].Trim()] = l[(i + 1)..].Trim();
        }
        return h;
    }

    public static void Run()
    {
        using var mutex = new Mutex(true, "Local\\ViloTweaksHelper", out bool first);
        if (!first) return;
        string cfg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ViloTweaks", "helper.cfg");
        string stDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViloTweaks");
        Directory.CreateDirectory(stDir);
        string stFile = Path.Combine(stDir, "helper-status.txt");
        string last = null;

        while (true)
        {
            Dictionary<string, string> c;
            try { if (!File.Exists(cfg)) break; c = ReadCfg(cfg); }
            catch { Thread.Sleep(2000); continue; }
            if (c.GetValueOrDefault("run") == "0") break;

            try
            {
                if (c.GetValueOrDefault("audio") == "1")
                {
                    if (DeviceChanged()) StopAudio();
                    if (_active == null) StartAudio();
                }
                else { StopAudio(); _status = "Audio buffer default"; }
            }
            catch (Exception ex) { StopAudio(); _status = "Audio buffer: " + ex.Message; }

            if (_status != last) { try { File.WriteAllText(stFile, _status); last = _status; } catch { } }
            Thread.Sleep(2000);
        }
        StopAudio();
        try { File.WriteAllText(stFile, "Helper stopped"); } catch { }
    }
}
