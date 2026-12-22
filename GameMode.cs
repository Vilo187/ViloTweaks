using System.Diagnostics;
using System.ServiceProcess;
using System.Text.Json;

namespace ViloTweaks;

/// <summary>
/// Temporary game mode. Stops services and closes programs a game does not need and never touches start types,
/// files or settings, so a restart always brings everything back. "Off" restores it right away.
/// </summary>
public class GameMode
{
    public class Spec
    {
        public string[] Services { get; init; } = Array.Empty<string>();      // names, * at the end = per-user services
        public string[] CloseHidden { get; init; } = Array.Empty<string>();   // closed only when they show no window
        public string[] Close { get; init; } = Array.Empty<string>();         // closed always
        public string[] Lower { get; init; } = Array.Empty<string>();         // below normal priority
        public bool Shell { get; init; }                                      // close Explorer (desktop and taskbar)
        public bool RaiseGames { get; init; }
    }

    public class Prio { public int Pid { get; set; } public long Start { get; set; } public int Old { get; set; } }
    public class State
    {
        public string Mode { get; set; } = "off";
        public DateTime Boot { get; set; }
        public List<string> Services { get; set; } = new();
        public List<Prio> Priorities { get; set; } = new();
        public bool Shell { get; set; }
    }
    public record PlanInfo(List<string> Services, List<string> Close, List<string> Lower);

    // Windows Update parts are skipped while an update is being installed.
    static readonly string[] UpdateServices = { "UsoSvc", "DoSvc", "BITS", "wuauserv" };

    static readonly string[] OnServices =
    {
        "WSearch", "SysMain", "DiagTrack", "DPS", "WdiServiceHost", "WdiSystemHost", "TrkWks", "PcaSvc", "DusmSvc", "InventorySvc",
        "MapsBroker", "lfsvc", "WerSvc", "wisvc", "whesvc", "WSAIFabricSvc", "UsoSvc", "DoSvc", "BITS", "wuauserv", "WpnService", "CDPSvc",
        "DsSvc", "StorSvc", "edgeupdate", "edgeupdatem", "GoogleUpdater*", "CDPUserSvc_*", "WpnUserService_*", "OneSyncSvc_*",
        "PimIndexMaintenanceSvc_*", "UnistoreSvc_*", "UserDataSvc_*", "MessagingService_*"
    };
    // Used by "services" and "extreme". Store licensing, sign-in, microphone access, controllers, VPN and anything security related is left out on purpose.
    static readonly string[] MoreServices =
    {
        "Spooler", "PrintNotify", "StiSvc", "ShellHWDetection", "LanmanServer", "SSDPSRV", "upnphost", "fdPHost", "FDResPub",
        "TapiSrv", "PhoneSvc", "CertPropSvc", "SCardSvr", "SEMgrSvc", "lmhosts", "InstallService", "GraphicsPerfSvc", "cbdhsvc_*",
        "DevicesFlowUserSvc_*", "PrintWorkflowUserSvc_*", "iphlpsvc", "NcbService", "NPSMSvc_*", "W32Time", "AppReadiness",
        "DisplayEnhancementService", "SensorService", "SensrSvc", "SensorDataService", "WMPNetworkSvc", "WbioSrvc", "PushToInstall", "FrameServerMonitor",
        "TroubleshootingSvc", "diagsvc", "wercplsupport", "svsvc", "SessionEnv", "RasAuto", "workfolderssvc", "CscService", "HvHost", "icssvc"
    };
    static readonly string[] Idlers =
    {
        "Widgets", "WidgetService", "WidgetBoard", "PhoneExperienceHost", "YourPhone", "CrossDeviceService", "CrossDeviceResume", "Copilot",
        "M365Copilot", "ms-teams", "Teams", "olk", "HxTsr", "HxOutlook", "GameBar", "GameBarFTServer", "GameBarPresenceWriter", "OneDrive",
        "Microsoft.Photos", "PhotosService", "backgroundTaskHost", "CompPkgSrv", "msedge", "MicrosoftEdgeUpdate", "GoogleUpdate",
        "GoogleCrashHandler", "GoogleCrashHandler64", "AdobeIPCBroker", "CCXProcess"
    };
    static readonly string[] ExtremeClose =
    {
        "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "wallpaper32", "wallpaper64", "SystemSettings",
        "VBCSCompiler", "SearchHost", "StartMenuExperienceHost", "TextInputHost", "TabTip", "DataExchangeHost"
    };
    // Overlay and recording only. RadeonSoftware itself stays, because it manages the user's GPU tuning.
    static readonly string[] RadeonOverlay = { "AMDRSServ", "AMDRSSrcExt", "amdow" };
    // Launchers (steam, Epic, Battle.net ...) are left alone on purpose: a game started by a low priority process inherits that priority.
    static readonly string[] Background =
    {
        "Discord", "steamwebhelper", "EpicWebHelper", "chrome", "msedge", "msedgewebview2", "firefox", "brave", "opera", "vivaldi", "Spotify",
        "claude", "Code", "WhatsApp", "Telegram", "Signal", "slack", "wallpaper32", "wallpaper64", "iCUE", "lghub"
    };

    /// Modes from light to strong. "services" stops as many services as "extreme" but only closes idle helpers and the Radeon overlay.
    /// SearchHost, TextInputHost and TabTip are left alone there: with the desktop running, Windows restarts them within seconds.
    public static readonly string[] Modes = { "off", "on", "services", "extreme" };

    public static Spec For(string mode)
    {
        var idle = CpuKind.NeedsGameBar ? Idlers.Where(x => !x.StartsWith("GameBar")).ToArray() : Idlers;
        if (mode == "on") return new Spec { Services = OnServices, CloseHidden = idle, Lower = Background, RaiseGames = true };
        var all = OnServices.Concat(MoreServices).Concat(OptionalServices()).ToArray();
        return mode == "services"
            ? new Spec { Services = all, CloseHidden = idle, Close = RadeonOverlay, Lower = Background, RaiseGames = true }
            : new Spec { Services = all, CloseHidden = idle, Close = ExtremeClose.Concat(RadeonOverlay).ToArray(), Lower = Background, Shell = true, RaiseGames = true };
    }

    /// Wi-Fi, Remote Desktop and VPN only when nobody is using them right now.
    static IEnumerable<string> OptionalServices()
    {
        bool wifi = true;
        try
        {
            wifi = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(n =>
                n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211 && n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up);
        }
        catch { }
        if (!wifi) yield return "WlanSvc";
        if (!System.Windows.SystemParameters.IsRemoteSession) { yield return "UmRdpService"; yield return "TermService"; }
        if (MullvadIdle()) yield return "MullvadVPN";
    }

    /// Disconnected and without lockdown mode. Otherwise stopping it could cut the connection or expose the real address.
    static bool MullvadIdle()
    {
        try
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Mullvad VPN\resources\mullvad.exe");
            return File.Exists(exe)
                && Engine.Run(exe, "status", 4000).Out.TrimStart().StartsWith("Disconnected")
                && Engine.Run(exe, "lockdown-mode get", 4000).Out.TrimEnd().EndsWith(": off");
        }
        catch { return false; }
    }

    readonly string _file;
    readonly Action<string> _log;
    public State Current { get; private set; } = new();

    public GameMode(string dataDir, Action<string> log)
    {
        _file = Path.Combine(dataDir, "gamemode.state");
        _log = log;
        try
        {
            if (!File.Exists(_file)) return;
            var s = JsonSerializer.Deserialize<State>(File.ReadAllText(_file));
            if (s != null && Math.Abs((s.Boot - BootTime()).TotalMinutes) < 3) Current = s;   // otherwise the PC was restarted: everything is back
        }
        catch { }
    }

    static DateTime BootTime() => DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);

    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file, JsonSerializer.Serialize(Current));
    }

    static bool Match(string[] list, string name) =>
        list.Any(p => p.EndsWith('*') ? name.StartsWith(p[..^1], StringComparison.OrdinalIgnoreCase) : p.Equals(name, StringComparison.OrdinalIgnoreCase));

    static List<ServiceController> ServicesFor(Spec spec)
    {
        var all = ServiceController.GetServices();
        bool updating = all.Any(s => s.ServiceName == "TrustedInstaller" && s.Status == ServiceControllerStatus.Running);
        return all.Where(s =>
        {
            try { return Match(spec.Services, s.ServiceName) && s.Status == ServiceControllerStatus.Running && s.CanStop && !(updating && UpdateServices.Contains(s.ServiceName)); }
            catch { return false; }
        }).ToList();
    }

    static bool ShouldClose(Spec spec, Process p, HashSet<string> withWindow) =>
        Match(spec.Close, p.ProcessName) || (Match(spec.CloseHidden, p.ProcessName) && !withWindow.Contains(p.ProcessName));

    static HashSet<string> NamesWithWindow(IEnumerable<Process> procs) =>
        procs.Where(p => { try { return p.MainWindowHandle != IntPtr.Zero; } catch { return true; } }).Select(p => p.ProcessName).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// Only processes of the signed-in session. Never services or other users.
    static List<Process> SessionProcesses()
    {
        int me = Process.GetCurrentProcess().SessionId;
        return Process.GetProcesses().Where(p => { try { return p.SessionId == me && p.Id != Environment.ProcessId; } catch { return false; } }).ToList();
    }

    public static PlanInfo Plan(Spec spec)
    {
        var procs = SessionProcesses();
        var win = NamesWithWindow(procs);
        var close = procs.Where(p => ShouldClose(spec, p, win)).ToList();
        if (spec.Shell) close.AddRange(procs.Where(p => p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)));
        var closeNames = close.Select(p => p.ProcessName).Distinct().OrderBy(x => x).ToList();
        return new PlanInfo(
            ServicesFor(spec).Select(s => s.ServiceName).OrderBy(x => x).ToList(), closeNames,
            procs.Where(p => Match(spec.Lower, p.ProcessName) && !closeNames.Contains(p.ProcessName)).Select(p => p.ProcessName).Distinct().OrderBy(x => x).ToList());
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, System.Text.StringBuilder s, ref int size);

    /// Asks Windows for the path only. Unlike Process.MainModule this also works for games with anti-cheat, which block reading their memory.
    public static string PathOf(int pid)
    {
        var h = OpenProcess(0x1000, false, pid);
        if (h == IntPtr.Zero) return "";
        try { int n = 1024; var s = new System.Text.StringBuilder(n); return QueryFullProcessImageNameW(h, 0, s, ref n) ? s.ToString() : ""; }
        finally { CloseHandle(h); }
    }

    public static bool IsGame(Process p)
    {
        try
        {
            if (p.MainWindowHandle == IntPtr.Zero || p.ProcessName.StartsWith("wallpaper", StringComparison.OrdinalIgnoreCase)) return false;
            string f = PathOf(p.Id);
            return f.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase)
                || (f.Contains(@"\Epic Games\", StringComparison.OrdinalIgnoreCase) && !f.Contains(@"\Launcher\", StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    void SetPriority(Process p, ProcessPriorityClass c)
    {
        try
        {
            var old = p.PriorityClass;
            if (old == c) return;
            p.PriorityClass = c;
            if (!Current.Priorities.Any(x => x.Pid == p.Id)) Current.Priorities.Add(new Prio { Pid = p.Id, Start = p.StartTime.Ticks, Old = (int)old });
        }
        catch { }
    }

    /// Returns a short summary for the UI.
    public string Enter(string mode, Spec spec)
    {
        Current.Mode = mode; Current.Boot = BootTime();
        Save();   // written before anything changes, so "Off" works even after a crash

        // 1. services, including running services that depend on them
        var targets = ServicesFor(spec);
        var stopped = new List<ServiceController>();
        foreach (var s in targets)
        {
            try
            {
                foreach (var d in s.DependentServices) if (d.Status == ServiceControllerStatus.Running) Remember(d.ServiceName);
                Remember(s.ServiceName);
                s.Stop(); stopped.Add(s);
            }
            catch { }
        }
        Save();

        // 2. programs
        var procs = SessionProcesses();
        var win = NamesWithWindow(procs);
        var close = procs.Where(p => ShouldClose(spec, p, win)).ToList();
        var names = close.Select(p => p.ProcessName).Distinct().Count();
        bool asked = false;
        foreach (var p in close) try { if (p.MainWindowHandle != IntPtr.Zero) asked |= p.CloseMainWindow(); } catch { }
        if (asked) { var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 4000 && close.Any(Alive)) Thread.Sleep(150); }
        foreach (var p in close) try { if (Alive(p)) p.Kill(); } catch { }

        // 3. priorities
        foreach (var p in SessionProcesses())
        {
            if (spec.RaiseGames && IsGame(p)) SetPriority(p, ProcessPriorityClass.High);
            else if (Match(spec.Lower, p.ProcessName)) SetPriority(p, ProcessPriorityClass.BelowNormal);
        }

        // 4. idle maintenance that is running right now
        if (spec.RaiseGames) try { Process.Start(new ProcessStartInfo("MSchedExe.exe", "Stop") { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit(3000); } catch { }

        // 5. desktop last. Exit code 1 keeps Windows from starting it again on its own
        if (spec.Shell)
        {
            Current.Shell = true; Save();
            Engine.Run("taskkill.exe", "/f /im explorer.exe", 8000);
        }

        int ok = 0;
        foreach (var s in stopped) try { s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromMilliseconds(1500)); ok++; } catch { }
        Save();
        string sum = $"{ok} services stopped, {names} programs closed, {Current.Priorities.Count} priorities set";
        _log($"OK      game mode {mode}: {sum}");
        return sum;
    }

    void Remember(string service) { if (!Current.Services.Contains(service)) Current.Services.Add(service); }
    static bool Alive(Process p) { try { return !p.HasExited; } catch { return false; } }

    public string Leave()
    {
        int ok = 0;
        foreach (var n in Enumerable.Reverse(Current.Services))
        {
            try
            {
                using var s = new ServiceController(n);
                if (s.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
                {
                    if (s.Status == ServiceControllerStatus.StopPending) s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(3));
                    s.Start();
                }
                ok++;
            }
            catch { }   // on-demand services may refuse, Windows starts them itself when needed
        }
        foreach (var x in Current.Priorities)
            try { using var p = Process.GetProcessById(x.Pid); if (p.StartTime.Ticks == x.Start) p.PriorityClass = (ProcessPriorityClass)x.Old; } catch { }
        if (Current.Shell) StartShell();
        Current = new State();
        try { File.Delete(_file); } catch { }
        string sum = $"{ok} services running again";
        _log($"OK      game mode off: {sum}");
        return sum;
    }

    public static bool ShellRunning()
    {
        int me = Process.GetCurrentProcess().SessionId;
        return Process.GetProcessesByName("explorer").Any(p => p.SessionId == me);
    }

    public static void StartShell()
    {
        if (ShellRunning()) return;
        try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = true }); } catch { }
    }
}
