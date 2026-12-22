using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ViloTweaks;

/// One value with its uncertainty (standard error over ten parts of the recording).
public record BenchValue(double Value, double Error);

public class BenchRun
{
    public string Game { get; set; }
    public DateTime When { get; set; }
    public string Setup { get; set; }          // tweaks and game mode at that moment (short text)
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; }
    public bool Auto { get; set; }
    public int Scene { get; set; }             // version of the automatic test
    public string Mode { get; set; }           // game mode
    public Dictionary<string, string> Tweaks { get; set; }   // id and title of everything that was on; null = not recorded
    public Dictionary<string, string> Pc { get; set; } = new();
    public double Seconds { get; set; }
    public int Frames { get; set; }
    public Dictionary<string, BenchValue> Values { get; set; } = new();
}

public class BenchStore
{
    public List<BenchRun> Runs { get; set; } = new();
    public string BaselineAuto { get; set; }     // ids of the runs the others are compared with
    public string BaselineGame { get; set; }
    public string Game { get; set; }             // process picked by the user for "In my game", null = find it automatically
}

/// Records frame times of the running game with PresentMon (Intel, MIT licence): Windows tracing only, nothing is injected into the game.
public class Benchmark
{
    public const int TargetSeconds = 120;
    public const int MinSeconds = 10;            // shorter recordings say nothing
    const int MaxMinutes = 10;
    const string Session = "ViloBench";

    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViloTweaks");
    public static string TestStore;   // preview images only
    static string StoreFile => TestStore ?? Path.Combine(Dir, "benchmark-history.json");

    public static BenchStore Load()
    {
        if (File.Exists(StoreFile))
        {
            try { return JsonSerializer.Deserialize<BenchStore>(File.ReadAllText(StoreFile)) ?? new(); }
            catch { try { File.Copy(StoreFile, StoreFile + ".damaged", true); } catch { } return new(); }
        }
        var s = new BenchStore();
        if (TestStore != null) return s;
        foreach (var (file, auto) in new[] { ("benchmark-auto.json", true), ("benchmark.json", false) })   // before/after pairs of the first version
            try
            {
                var f = Path.Combine(Dir, file);
                if (!File.Exists(f)) continue;
                using var d = JsonDocument.Parse(File.ReadAllText(f));
                foreach (var n in new[] { "Before", "After" })
                    if (d.RootElement.TryGetProperty(n, out var e) && e.ValueKind == JsonValueKind.Object)
                    {
                        var r = e.Deserialize<BenchRun>();
                        r.Auto = auto; r.Scene = auto ? 1 : 0; r.Name = $"{n}, {r.When:MMM d, HH:mm}";
                        s.Runs.Add(r);
                    }
            }
            catch { }
        return s;
    }

    public static void Save(BenchStore s)
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(StoreFile + ".new", JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(StoreFile + ".new", StoreFile, true);   // never leaves a half written history
    }

    // ---------------------------------------------------------------- find the game

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int f);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO c);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Mon, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int Size, Flags; public IntPtr Cursor; public int X, Y; }

    static readonly string[] NoGames =
    {
        "explorer", "ViloTweaks", "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "steam", "steamwebhelper", "EpicGamesLauncher", "Battle.net", "RiotClientUx",
        "Discord", "Spotify", "vlc", "mpc-hc64", "obs64", "claude", "Code", "WindowsTerminal", "powershell", "pwsh", "cmd", "Taskmgr", "LockApp", "LogonUI", "SearchHost",
        "StartMenuExperienceHost", "ShellExperienceHost", "ApplicationFrameHost", "SystemSettings", "RadeonSoftware", "POWERPNT", "mstsc", "ScreenClippingHost", "SnippingTool"
    };

    [DllImport("user32.dll")] static extern bool GetClipCursor(out RECT r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO i, int use, out IntPtr bits, IntPtr section, int offset);
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Colors; }

    static string _pointer = "";   // for the log

    /// Games hide the pointer in different ways: switched off, no picture, an empty picture (SDL, used by CS2), or locked to one spot.
    static bool CursorHidden()
    {
        var c = new CURSORINFO { Size = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref c)) return false;
        bool locked = GetClipCursor(out var r) && r.R - r.L <= 100 && r.B - r.T <= 100;
        bool blank = c.Cursor != IntPtr.Zero && IsBlank(c.Cursor);
        _pointer = c.Flags == 0 ? "off" : c.Cursor == IntPtr.Zero ? "none" : blank ? "empty" : locked ? "locked" : "visible";
        return _pointer != "visible";
    }

    static (IntPtr Cursor, bool Blank) _blank;

    /// Draws the pointer on a gray picture. If nothing changes, it is invisible.
    public static bool IsBlank(IntPtr cursor)
    {
        if (_blank.Cursor == cursor) return _blank.Blank;
        const int n = 64, gray = 0x808080;
        bool same = false;
        IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen);
        var bi = new BITMAPINFO { Size = 40, Width = n, Height = -n, Planes = 1, Bits = 32 };
        IntPtr bmp = CreateDIBSection(dc, ref bi, 0, out var bits, IntPtr.Zero, 0);
        if (bmp != IntPtr.Zero)
        {
            var old = SelectObject(dc, bmp);
            var px = Enumerable.Repeat(gray, n * n).ToArray();
            Marshal.Copy(px, 0, bits, px.Length);
            if (DrawIconEx(dc, 0, 0, cursor, n, n, 0, IntPtr.Zero, 3))
            {
                Marshal.Copy(bits, px, 0, px.Length);
                same = px.All(p => (p & 0xFFFFFF) == gray);
            }
            SelectObject(dc, old); DeleteObject(bmp);
        }
        DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen);
        _blank = (cursor, same);
        return same;
    }

    /// Running programs with a window, games first. For choosing one by hand.
    public static List<(string Name, bool Game)> Programs()
    {
        var found = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        int me = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcesses())
            using (p)
                try
                {
                    if (p.SessionId != me || p.ProcessName is "ViloTweaks" or "explorer" or "TextInputHost" or "ApplicationFrameHost" || p.MainWindowHandle == IntPtr.Zero || !IsWindowVisible(p.MainWindowHandle)) continue;
                    found[p.ProcessName] = found.GetValueOrDefault(p.ProcessName) || (GameMode.IsGame(p) && !NoGames.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase));
                }
                catch { }
        return found.OrderByDescending(f => f.Value).ThenBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(f => (f.Key, f.Value)).ToList();
    }

    /// Game in front: started from a game library, or any other program that fills the whole monitor.
    /// If the user has picked a program, only that one counts.
    static (int Pid, string Name) ForegroundGame(string picked)
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return default;
        GetWindowThreadProcessId(h, out int pid);
        try
        {
            using var p = Process.GetProcessById(pid);
            if (picked != null) return p.ProcessName.Equals(picked, StringComparison.OrdinalIgnoreCase) ? (pid, p.ProcessName) : default;
            if (NoGames.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase)) return default;
            if (GameMode.IsGame(p)) return (pid, p.ProcessName);
            var mi = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (!GetWindowRect(h, out var r) || !GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return default;
            bool full = r.L <= mi.Mon.L && r.T <= mi.Mon.T && r.R >= mi.Mon.R && r.B >= mi.Mon.B;
            return full ? (pid, p.ProcessName) : default;
        }
        catch { return default; }
    }

    // ---------------------------------------------------------------- automatic test

    /// Runs the built-in scene full screen in its own process.
    public static async Task<BenchRun> RunScene(Action<string> status, CancellationToken ct)
    {
        Directory.CreateDirectory(Dir);
        while (Environment.TickCount64 < 180_000)   // right after a start Windows is still busy, the result would be worse than it is
        {
            status($"The PC was started less than 3 minutes ago and may still be loading programs. The test begins in {(180_000 - Environment.TickCount64) / 1000} seconds.");
            await Task.Delay(1000, ct);
        }
        for (int i = 3; i > 0; i--) { status($"The test starts in {i}. Please do not touch mouse and keyboard, Esc cancels."); await Task.Delay(1000, ct); }
        string file = Path.Combine(Dir, "scene-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        Process p = null;
        try
        {
            p = Start(Environment.ProcessPath, $"\"--scene={file}\"");
            _scene = p;
            try { p.PriorityClass = ProcessPriorityClass.Normal; } catch { }
            status("The test is running.");
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(BenchScene.WarmUp + BenchScene.Measure + 40));
            try { await p.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new InvalidOperationException("The test did not finish."); }
            string r = File.Exists(file) ? File.ReadAllText(file) : "ERR The test ended without a result.";
            if (r == "CANCEL") throw new OperationCanceledException();
            if (r.StartsWith("ERR ")) throw new InvalidOperationException(r[4..]);
            return JsonSerializer.Deserialize<BenchRun>(r);
        }
        finally
        {
            try { if (p is { HasExited: false }) p.Kill(); } catch { }
            _scene = null;
            try { File.Delete(file); } catch { }
        }
    }
    static Process _scene;

    // ---------------------------------------------------------------- record

    static double NowMs => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;   // same clock as PresentMon --qpc_time_ms

    /// Waits for a game, records until enough seconds of real play are there and returns the result. testPid skips the detection.
    public static async Task<BenchRun> Record(string presentMon, Action<string> status, CancellationToken ct, int testPid = 0, double seconds = TargetSeconds, string picked = null, Action<string> note = null, CancellationToken stop = default)
    {
        Directory.CreateDirectory(Dir);
        string csv = Path.Combine(Dir, "bench-" + Guid.NewGuid().ToString("N")[..8] + ".csv");
        string csvScreen = csv.Replace(".csv", "-screen.csv");
        Process pm = null, pmScreen = null;
        int pid = 0; string name = null;
        double hidden = 0, front = 0, active = 0, began = 0, last = NowMs;
        bool play = false;                 // this moment counts as playing
        double from = 0;
        var parts = new List<(double From, double To)>();
        try
        {
            string wait = picked == null ? "Waiting for a game. Start it and play as usual." : $"Waiting for {picked}. Switch to it and play as usual.";
            status(wait);
            while (true)
            {
                await Task.Delay(250, ct);
                double now = NowMs, dt = Math.Min(1, (now - last) / 1000); last = now;
                var g = testPid > 0 ? (testPid, "test") : ForegroundGame(picked);
                if (pm != null && pm.HasExited)
                {
                    if (play) { parts.Add((from, now)); play = false; }
                    if (active < Math.Min(MinSeconds, seconds)) throw new InvalidOperationException(pm.ExitCode != 0 && active < 3
                        ? "Windows did not allow the recording. Start the tool as admin and try again."
                        : $"The game was closed after {active:0} seconds of play. At least {MinSeconds} are needed.");
                    break;
                }

                bool mine = g.Item1 != 0 && (pid == 0 || g.Item1 == pid);
                if (pm == null && g.Item1 != pid) { pid = g.Item1; name = g.Item2; hidden = front = 0; mine = pid != 0; if (mine) note?.Invoke($"found {name}"); }
                bool cursorHidden = testPid > 0 || CursorHidden();
                hidden = mine && cursorHidden ? hidden + dt : 0;
                if (mine) front += dt;

                // Shooters hide the mouse pointer during play. Games that never do count after some time in front.
                bool nowPlay = mine && (hidden >= 5 || (testPid > 0 && hidden > 0.5) || (front >= FrontSeconds && active == 0) || (_byFront && front >= FrontSeconds));
                if (nowPlay && active == 0 && !play) { _byFront = hidden < 5 && testPid == 0; note?.Invoke($"recording {name}, mouse pointer {_pointer}{(_byFront ? ", started by time" : "")}"); }
                if (_byFront && hidden >= 10)      // what was recorded so far was the menu: start over with the real play
                {
                    _byFront = false; parts.Clear(); active = 0; from = now; play = true;
                    note?.Invoke($"play begins now, mouse pointer {_pointer}");
                }
                if (pm == null) status(!mine ? pid != 0 ? $"Found {name}. Switch back to it to go on." : wait : $"Found {name}. Recording starts when you play, at the latest in {Math.Max(0, FrontSeconds - front):0} seconds.");

                if (nowPlay && pm == null)
                {
                    // Two traces: the first only counts frames and is always complete. The second follows frames and input to the screen,
                    // which Windows does not report completely in every window mode.
                    string Args(string file, string session) => $"--process_id {pid} --output_file \"{file}\" --qpc_time_ms --no_console_stats --session_name {session} --stop_existing_session --terminate_on_proc_exit --timed {MaxMinutes * 60 + 60} --terminate_after_timed";
                    pm = Start(presentMon, Args(csv, Session) + " --no_track_display --no_track_gpu --no_track_input");
                    pmScreen = Start(presentMon, Args(csvScreen, Session + "Screen"));
                    _running = (presentMon, pm, pmScreen);
                    began = now;
                    await Task.Delay(1000, ct); last = NowMs; from = last; play = true;
                    continue;
                }
                if (nowPlay != play)
                {
                    if (play) parts.Add((from, now - 300)); else from = now;
                    play = nowPlay;
                }
                if (play) active += dt;
                CanStop = pm != null && active >= MinSeconds;
                if (pm != null)
                {
                    if (stop.IsCancellationRequested && CanStop) { if (play) parts.Add((from, now)); note?.Invoke($"stopped by hand after {active:0} seconds"); break; }
                    status(play ? $"Recording {name}: {Math.Min(active, seconds):0} of {seconds:0} seconds" : $"Paused at {active:0} of {seconds:0} seconds. Continues when you play.");
                    bool late = now - began > MaxMinutes * 60_000;
                    if (active >= seconds || (late && active >= MinSeconds)) { if (play) parts.Add((from, now)); break; }
                    if (late) throw new InvalidOperationException($"Only {active:0} seconds of play in {MaxMinutes} minutes. At least {MinSeconds} are needed.");
                }
            }
            CanStop = false;
            status("Calculating the result …");
            Stop(presentMon, pm, pmScreen);
            if (!File.Exists(csv) && !File.Exists(csvScreen)) throw new InvalidOperationException("No frames were recorded. The game may use a protection that blocks this.");
            var run = await Task.Run(() => Analyse(Lines(csv), Lines(csvScreen), parts), ct);
            run.Game = name; run.When = DateTime.Now;
            return run;
        }
        finally
        {
            Stop(presentMon, pm, pmScreen);
            _byFront = CanStop = false;
            foreach (var f in new[] { csv, csvScreen }) try { File.Delete(f); } catch { }
        }
    }

    public static bool CanStop { get; private set; }   // enough was recorded for a result
    const int FrontSeconds = 40;
    static bool _byFront;
    static (string Exe, Process Pm, Process Screen) _running;
    static IEnumerable<string> Lines(string file) => File.Exists(file) ? File.ReadLines(file) : Array.Empty<string>();

    /// Called when the window closes, so no recording stays behind.
    public static void StopNow()
    {
        try { if (_scene is { HasExited: false } s) s.Kill(); } catch { }
        Stop(_running.Exe, _running.Pm, _running.Screen);
    }

    static Process Start(string exe, string args) => Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true });

    /// Ends the tracing session properly, otherwise Windows would keep it open.
    static void Stop(string exe, Process pm, Process screen)
    {
        End(exe, pm, Session);
        End(exe, screen, Session + "Screen");
    }

    static void End(string exe, Process pm, string session)
    {
        if (pm == null) return;
        try
        {
            if (pm.HasExited) return;
            using var s = Start(exe, $"--session_name {session} --terminate_existing_session");
            s.WaitForExit(5000);
            if (!pm.WaitForExit(8000)) pm.Kill();
        }
        catch { }
    }

    // ---------------------------------------------------------------- calculate

    struct Frame { public double T, Ft, Screen, Input, Delay, Main, Render, Cpu, Gpu; }

    public static BenchRun Analyse(IEnumerable<string> frames, IEnumerable<string> screen, List<(double From, double To)> parts)
    {
        var f = Read(frames, parts); var s = Read(screen, parts);
        if (f.Count < s.Count * 0.9) f = s;                    // Vulkan and OpenGL games only show up in the second trace
        if (f.Count < 200) throw new InvalidOperationException("Too few frames were recorded.");
        bool latency = s.Count >= f.Count * 0.8;               // otherwise the few frames that were followed would give a wrong picture

        var run = new BenchRun { Frames = f.Count, Seconds = f.Sum(x => x.Ft) / 1000 };
        Fill(run, f, latency ? s : new());
        return run;
    }

    /// Result of the automatic test: times per frame, and the input delay for frames that used an input event.
    public static BenchRun FromScene(List<double> ft, List<double> lat, List<double> main, List<double> render, List<double> gpu)
    {
        if (ft.Count < 200) throw new InvalidOperationException("Too few frames were recorded.");
        var f = ft.Select((x, i) => new Frame { T = i, Ft = x, Screen = double.NaN, Input = double.NaN, Delay = lat[i], Main = main[i], Render = render[i], Cpu = double.NaN, Gpu = gpu[i] }).ToList();
        var run = new BenchRun { Frames = f.Count, Seconds = ft.Sum() / 1000 };
        Fill(run, f, f, 9);   // one part per cycle of the scene
        return run;
    }

    static void Fill(BenchRun run, List<Frame> f, List<Frame> s, int blocks = 10)
    {
        List<Frame> Part(List<Frame> l, int b) => l.GetRange(l.Count * b / blocks, l.Count * (b + 1) / blocks - l.Count * b / blocks);
        var all = Metrics(f, s);
        var split = Enumerable.Range(0, blocks).Select(b => Metrics(Part(f, b), Part(s, b))).ToList();
        foreach (var (k, v) in all)
        {
            var b = split.Where(x => x.ContainsKey(k)).Select(x => x[k]).ToList();
            double err = 0;
            if (b.Count > 1) { double m = b.Average(); err = Math.Sqrt(b.Sum(x => (x - m) * (x - m)) / (b.Count - 1) / b.Count); }
            run.Values[k] = new BenchValue(v, err);
        }
    }

    static List<Frame> Read(IEnumerable<string> lines, List<(double From, double To)> parts)
    {
        var chains = new Dictionary<string, List<Frame>>();
        Dictionary<string, int> col = null;
        foreach (var line in lines)
        {
            var c = line.Split(',');
            if (col == null) { col = c.Select((n, i) => (n.Trim(), i)).ToDictionary(x => x.Item1, x => x.i); continue; }
            if (c.Length < col.Count) continue;   // last line may be cut off
            double N(string n) => col.TryGetValue(n, out int i) && double.TryParse(c[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
            double t = N("CPUStartQPCTimeInMs"), ft = N("MsBetweenPresents");
            if (double.IsNaN(t) || double.IsNaN(ft) || ft <= 0) continue;
            if (!parts.Any(p => t - ft >= p.From && t <= p.To)) continue;
            string key = c[col["SwapChainAddress"]];
            if (!chains.TryGetValue(key, out var l)) chains[key] = l = new();
            l.Add(new Frame { T = t, Ft = ft, Screen = N("MsCPUBusy") + N("MsUntilDisplayed"), Input = N("MsAllInputToPhotonLatency"), Delay = double.NaN, Main = double.NaN, Render = double.NaN, Cpu = N("MsCPUBusy"), Gpu = N("MsGPUBusy") });
        }
        var best = chains.Values.OrderByDescending(l => l.Count).FirstOrDefault() ?? new();
        best.Sort((a, b) => a.T.CompareTo(b.T));
        return best;
    }

    static Dictionary<string, double> Metrics(List<Frame> f, List<Frame> s)
    {
        var ft = f.Select(x => x.Ft).OrderByDescending(x => x).ToList();
        double Low(double share) => 1000 / ft.Take(Math.Max(1, (int)(ft.Count * share))).Average();
        var d = new Dictionary<string, double>
        {
            ["fps"] = 1000 / ft.Average(), ["low1"] = Low(0.01), ["low01"] = Low(0.001),
            ["ft"] = ft.Average(), ["ft99"] = ft[(int)(ft.Count * 0.01)],
            ["jitter"] = f.Zip(f.Skip(1), (x, y) => Math.Abs(x.Ft - y.Ft)).Average()
        };
        void Median(string k, IEnumerable<double> v, int min)
        {
            var o = v.Where(x => !double.IsNaN(x) && x > 0 && x < 1000).OrderBy(x => x).ToList();
            if (o.Count >= min) d[k] = o[o.Count / 2];
        }
        Median("screen", s.Select(x => x.Screen), 20);
        Median("input", s.Select(x => x.Input), 20);
        void Mean(string k, IEnumerable<double> v)
        {
            var o = v.Where(x => !double.IsNaN(x) && x >= 0 && x < 1000).ToList();
            if (o.Count >= 20) d[k] = o.Average();
        }
        Mean("main", s.Select(x => x.Main)); Mean("render", s.Select(x => x.Render)); Mean("cpu", f.Select(x => x.Cpu)); Mean("gpu", s.Select(x => x.Gpu));
        var delay = s.Select(x => x.Delay).Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList();
        if (delay.Count >= 20) { d["delay"] = delay[delay.Count / 2]; d["delay99"] = delay[(int)(delay.Count * 0.99)]; }
        return d;
    }

    public static readonly (string Key, string Name, string Unit, bool HigherIsBetter, double Floor, double Least, string Tip)[] Rows =
    {
        ("fps", "Average FPS", "", true, 0.03, 0, "Frames per second over the whole recording."),
        ("low1", "1% low FPS", "", true, 0.04, 0, "Average of the slowest 1% of all frames. Low values are felt as stutter."),
        ("low01", "0.1% low FPS", "", true, 0.10, 0, "Average of the slowest 0.1%. Varies a lot from run to run."),
        ("ft", "Average frametime", "ms", false, 0.03, 0.02, "Time per frame."),
        ("main", "Game thread per frame", "ms", false, 0.03, 0.03, "Processor time for input and simulation, including the worker threads."),
        ("render", "Render thread per frame", "ms", false, 0.10, 0.03, "Processor time for sending the draw calls and handing over the finished frame. If the graphics card is the limit, waiting for it counts here too."),
        ("cpu", "CPU per frame", "ms", false, 0.03, 0.03, "Time the game needs on the processor until a frame is handed over. An FPS limit inside the game counts here too."),
        ("gpu", "GPU per frame", "ms", false, 0.05, 0.03, "Time the graphics card works on a frame. With little to do the card lowers its clock, so it can look slower than it is."),
        ("ft99", "Slow frames (99th percentile)", "ms", false, 0.04, 0.05, "99% of all frames are faster than this."),
        ("jitter", "Frame to frame jitter", "ms", false, 0.12, 0.05, "How much the time changes from one frame to the next. Lower feels smoother. Differences below 0.05 ms are never counted, nobody can feel them."),
        ("delay", "Input latency", "ms", false, 0.04, 0.1, "From an input event in Windows until the frame using it is handed to the graphics card. Mouse, USB, graphics card and monitor are not included, so USB tweaks do not show up here."),
        ("delay99", "Input latency, slowest 1%", "ms", false, 0.06, 0.3, "1% of all input events take longer than this."),
        ("screen", "Frame to screen", "ms", false, 0.04, 0.2, "From the moment the CPU starts a frame until it is shown. Monitor response is not included."),
        ("input", "Input to screen", "ms", false, 0.04, 0.3, "From a mouse or key event arriving in Windows until the frame using it is shown. Mouse and monitor delay are not included.")
    };

    /// Smallest change that counts in the automatic test, from the spread of repeated full screen runs with the same settings.
    /// FPS and input latency repeat within about 1%, the 1% low within 5%. The slowest frames and events vary much more.
    static readonly Dictionary<string, double> AutoFloor = new() { ["fps"] = 0.01, ["low1"] = 0.05, ["low01"] = 0.03, ["ft"] = 0.01, ["main"] = 0.01, ["render"] = 0.10, ["gpu"] = 0.05, ["ft99"] = 0.30, ["jitter"] = 0.03, ["delay"] = 0.035, ["delay99"] = 0.12 };

    /// Shown as bars under "What limits the FPS" and not again in the table.
    public static readonly string[] TimeKeys = { "main", "render", "cpu", "gpu" };

    /// What sets the pace. CPU and graphics card work at the same time on different frames, so the slower one decides.
    /// 0 = processor, 1 = processor, but the graphics card is close, 2 = graphics card; null = not measured.
    public static int? Limit(BenchRun r)
    {
        if (!r.Values.TryGetValue("gpu", out var g) || !r.Values.TryGetValue("ft", out var ft) || ft.Value <= 0) return null;
        double share = g.Value / ft.Value;
        return share >= 0.9 ? 2 : share >= 0.7 ? 1 : 0;
    }

    /// null: the difference is not larger than the normal variation.
    public static bool? Better(string key, BenchValue a, BenchValue b, bool auto = false)
    {
        var r = Rows.First(x => x.Key == key);
        double diff = b.Value - a.Value;
        if (Math.Abs(diff) < Math.Max(Math.Max(r.Least, (auto && AutoFloor.TryGetValue(key, out var af) ? af : r.Floor) * a.Value), 2 * Math.Sqrt(a.Error * a.Error + b.Error * b.Error))) return null;
        return diff > 0 == r.HigherIsBetter;
    }
}