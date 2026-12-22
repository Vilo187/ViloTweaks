using System.Text;
using System.Text.Json;

namespace ViloTweaks;

/// <summary>Checks the registry logic on a test key in HKCU. Usage: ViloTweaks.exe --selftest</summary>
public static class SelfTest
{
    /// Records a running process for some seconds and writes the numbers to a text file. With a name instead of a pid the game detection is used too.
    public static async Task Bench(string who, int seconds, int stop = 0, string exe = null)
    {
        string o, notes = ""; int.TryParse(who, out int pid);
        try
        {
            var r = await Benchmark.Record(exe ?? Path.Combine(AppContext.BaseDirectory, "catalog", "tools", "PresentMon", "PresentMon.exe"), _ => { }, new CancellationTokenSource(50_000).Token, pid, seconds, pid == 0 ? who : null, n => notes += n + "\n", stop > 0 ? new CancellationTokenSource(stop * 1000).Token : default);
            o = $"frames {r.Frames}, {r.Seconds:0.0} s\n" + string.Join("\n", r.Values.Select(v => $"{v.Key} {v.Value.Value:0.00} +- {v.Value.Error:0.00}"));
        }
        catch (Exception ex) { o = "ERR " + ex; }
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "ViloTweaks-bench.txt"), notes + o);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr CreateCursor(IntPtr inst, int x, int y, int w, int h, byte[] and, byte[] xor);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr LoadCursorW(IntPtr inst, IntPtr name);

    public static void Run()
    {
        var sb = new StringBuilder();
        var e = new Engine(AppContext.BaseDirectory);
        JsonElement J(string s) => JsonDocument.Parse(s).RootElement.Clone();
        const string key = @"HKCU\Software\ViloTweaksSelfTest";
        var t = new TweakDef
        {
            Id = "selftest", Type = "registry",
            Entries = new()
            {
                new RegEntry { Path = key, Name = "Dw", Kind = "DWord", Value = J("4294967295"), Default = J("10") },
                new RegEntry { Path = key, Name = "Str", Kind = "String", Value = J("\"0\""), Default = J("\"400\"") },
                new RegEntry { Path = key, Name = "Gone", Kind = "DWord", Delete = true, Default = J("20") },
                new RegEntry { Path = key + @"\Sub", Name = "", Kind = "String", Value = J("\"\""), RemoveKeyOnUndo = key + @"\Sub" }
            }
        };
        try
        {
            var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\ViloTweaksSelfTest");
            root.SetValue("Str", "400"); root.SetValue("Gone", 20);
            root.Close();
            sb.AppendLine($"before active: {e.TestRegistry(t)} (expected False)");
            e.ApplyRegistry(t);
            sb.AppendLine($"after apply active: {e.TestRegistry(t)} (expected True)");
            e.RevertRegistry(t);
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\ViloTweaksSelfTest"))
                sb.AppendLine($"after undo: Dw={k.GetValue("Dw") ?? "(gone)"} Str={k.GetValue("Str")} Gone={k.GetValue("Gone")} Sub={(k.OpenSubKey("Sub") == null ? "(gone)" : "there")} (expected Dw gone, Str 400, Gone 20, Sub gone)");
            sb.AppendLine($"after undo active: {e.TestRegistry(t)} (expected False)");

            // Dropdown: original 38, switch 36 -> 42, then revert to original / to default
            TweakDef Opt(string id, string v, string other) => new()
            {
                Id = id, Type = "registry", Title = id, OptionLabel = v, Siblings = new() { other },
                Entries = new() { new RegEntry { Path = key, Name = "Opt", Value = J(v), Default = J("2") } }
            };
            object Read() { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\ViloTweaksSelfTest"); return k.GetValue("Opt"); }
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\ViloTweaksSelfTest")) k.SetValue("Opt", 38);
            TweakDef a = Opt("selftest-a", "36", "selftest-b"), b = Opt("selftest-b", "42", "selftest-a");
            e.ApplyRegistry(a); e.ApplyRegistry(b);
            sb.AppendLine($"dropdown switched: {Read()} (expected 42)");
            e.RevertRegistry(b);
            sb.AppendLine($"dropdown revert all: {Read()} (expected 38)");
            e.ApplyRegistry(a); e.RevertRegistry(a, true);
            sb.AppendLine($"dropdown Windows default: {Read()} (expected 2)");

            TweakVM va = new(a, ""), vb = new(b, ""), box = new(new TweakDef { Id = "box", Type = "choice" }, "");
            box.AttachMembers(new[] { va, vb });
            va.Current = true; vb.Current = false; va.ResetToCurrent(); vb.ResetToCurrent();
            string S() => $"{box.SelectedIndex}/{(va.IsPending ? "a" : "")}{(vb.IsPending ? "b" : "")}";
            var log = new List<string> { S() };
            foreach (var i in new[] { 2, 1, 0, 2, 0, 1 }) { box.SelectedIndex = i; log.Add(S()); }
            sb.AppendLine($"dropdown selection: {string.Join(" ", log)} (expected 1/ 2/b 1/ 0/a 2/b 0/a 1/)");
        }
        catch (Exception ex) { sb.AppendLine("ERROR " + ex); }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\ViloTweaksSelfTest", false); }

        GameModeTest(sb);
        {
            var and = Enumerable.Repeat((byte)0xFF, 128).ToArray(); var none = new byte[128]; var dot = new byte[128]; dot[40] = 0xFF;
            IntPtr empty = CreateCursor(IntPtr.Zero, 0, 0, 32, 32, and, none), small = CreateCursor(IntPtr.Zero, 0, 0, 32, 32, and, dot);
            sb.AppendLine($"empty mouse pointer: {Benchmark.IsBlank(empty)} small {Benchmark.IsBlank(small)} arrow {Benchmark.IsBlank(LoadCursorW(IntPtr.Zero, 32512))} text {Benchmark.IsBlank(LoadCursorW(IntPtr.Zero, 32513))} (expected True small False arrow False text False)");
            sb.AppendLine($"programs to pick: {Benchmark.Programs().Count} found, own path readable: {GameMode.PathOf(Environment.ProcessId).EndsWith("ViloTweaks.exe", StringComparison.OrdinalIgnoreCase)} (expected True)");
        }
        var cpus = new[] { "AMD Ryzen 7 9850X3D 8-Core Processor", "AMD Ryzen 5 7600X3D", "AMD Ryzen 7 9700X", "AMD Ryzen 9 5900X", "AMD Ryzen 9 7950X", "AMD Ryzen 9 7950X3D", "AMD Ryzen 9 9900X", "AMD Ryzen 9 9950X3D2", "AMD Ryzen 9 9955HX3D", "AMD Ryzen AI 9 HX 370", "AMD Ryzen Threadripper 9980X", "Intel(R) Core(TM) i9-14900K" };
        sb.AppendLine($"power plan by cpu: {string.Join(" ", cpus.Select(c => CpuKind.PlanFor(c)?.Replace("power-plan", "p") ?? "none"))} (expected p p p-ryzen p-ryzen p-ryzen p-dual p-dual p-dual p-dual none none p-intel)");
        {
            var d = new Drift(); var o = new List<string>();
            void Step(string build, bool own, params (string, bool?, bool, string)[] x) { bool u = d.Update(x, build, own); o.Add((u ? "u" : "") + string.Join("", d.Reset)); }
            Step("1", false, ("a", true, false, "x"), ("b", true, false, "x"), ("c", false, false, "x"));    // first check
            Step("2", false, ("a", false, false, "x"), ("b", null, false, "x"), ("c", false, false, "x"));   // update resets a, b unreadable
            Step("2", false, ("a", false, false, "x"), ("b", false, false, "x"), ("c", false, false, "x"));  // now b is seen as off
            Step("2", true, ("a", true, false, "x"), ("b", false, false, "x"), ("c", true, false, "x"));     // tool restores a, turns on c
            Step("2", true, ("a", true, false, "x"), ("b", false, true, "x"), ("c", false, false, "x"));     // other option for b, user turns c off
            Step("3", false, ("a", false, false, "y"), ("b", false, true, "x"), ("c", false, false, "x"));   // new tool version defines a differently
            sb.AppendLine($"reset check: {string.Join(" ", o.Select(s => s == "" ? "-" : s))} (expected - ua ab b - u)");
        }
        string[] Fake(double ft, double slow) => new[] { "SwapChainAddress,MsBetweenPresents,CPUStartQPCTimeInMs,MsCPUBusy,MsUntilDisplayed,MsAllInputToPhotonLatency" }
            .Concat(Enumerable.Range(1, 20000).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"0x1,{(i % 100 == 0 ? slow : ft)},{i * ft},3,5,{(i % 50 == 0 ? "12" : "NA")}"))).ToArray();
        var all = new List<(double, double)> { (0, 1e9) };
        BenchRun r1 = Benchmark.Analyse(Fake(4, 20), Fake(4, 20), all), r2 = Benchmark.Analyse(Fake(4, 10), Fake(4, 10), all), r3 = Benchmark.Analyse(Fake(4, 20), Fake(4, 20), new() { (1000, 21000) });
        var r4 = Benchmark.Analyse(Fake(4, 20), Fake(4, 20).Take(500), all); var r5 = Benchmark.Analyse(Array.Empty<string>(), Fake(4, 20), all);
        sb.AppendLine($"benchmark incomplete latency hidden: {!r4.Values.ContainsKey("screen")}, second trace only: {r5.Values["fps"].Value:0.0} (expected True 240.4)");
        sb.AppendLine($"benchmark: fps {r1.Values["fps"].Value:0.0} low1 {r1.Values["low1"].Value:0.0} screen {r1.Values["screen"].Value:0.0} input {r1.Values["input"].Value:0.0} (expected 240.4 50.0 8.0 12.0)");
        sb.AppendLine($"benchmark tiny jitter: {Benchmark.Better("jitter", new(0.049, 0.0001), new(0.052, 0.0001), true)?.ToString() ?? "no change"} (expected no change)");
        var hist = Benchmark.Load(); sb.AppendLine($"benchmark history: {hist.Runs.Count} runs [{string.Join("; ", hist.Runs.Select(r => r.Name + " v" + r.Scene))}]");
        sb.AppendLine($"benchmark parts: {r3.Frames} frames (expected about 5000)");
        sb.AppendLine($"benchmark compare: same={Benchmark.Better("low1", r1.Values["low1"], r1.Values["low1"])?.ToString() ?? "no change"} better={Benchmark.Better("low1", r1.Values["low1"], r2.Values["low1"])} worse={Benchmark.Better("low1", r2.Values["low1"], r1.Values["low1"])} (expected no change True False)");
        var safe = Catalog.Load(Path.Combine(AppContext.BaseDirectory, "catalog", "tweaks.json")).Tweaks.Where(t => t.Safe).ToList();
        string[] never = { "defender-games", "vbs", "power-plan", "power-plan-ryzen", "power-plan-dual", "power-plan-intel", "wu-drivers", "background-apps", "svc-aggro", "svc-drivers" };
        var wrong = safe.Where(t => t.OneWay || t.IsAction || t.IsCheck || t.IsChoice || t.Rating is "risky" or "placebo" || never.Contains(t.Id)).Select(t => t.Id);
        sb.AppendLine($"apply safe: {safe.Count} tweaks, not allowed: [{string.Join(" ", wrong)}] (expected empty)");

        var cat = Catalog.Load(Path.Combine(e.CatalogDir, "tweaks.json"));
        foreach (var s in cat.Tweaks.Where(x => x.Type == "service"))
            sb.AppendLine($"Service {s.Id}: off={e.TestServices(s, out int n)} present={n}");
        var res = e.RunScripts(cat.Tweaks.Where(x => x.Type is "script" or "check").Select(x => (x, "Test")), 180_000).GetAwaiter().GetResult();
        foreach (var kv in res) sb.AppendLine($"Script {kv.Key}: {kv.Value.Status} {kv.Value.Detail}");
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "ViloTweaks-selftest.txt"), sb.ToString());
    }

    /// Runs the real game mode code against two dummy programs, plus a dry run of both real modes.
    static void GameModeTest(StringBuilder sb)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ViloGmTest"); var procs = new List<System.Diagnostics.Process>();
        try
        {
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process Dummy(string n)
            {
                string f = Path.Combine(dir, n + ".exe");
                File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), f, true);
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f, "-n 60 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false });
                p.PriorityClass = System.Diagnostics.ProcessPriorityClass.Normal;   // would inherit ours
                procs.Add(p); return p;
            }
            var close = Dummy("vilodummya"); var lower = Dummy("vilodummyb"); var other = Dummy("vilodummyc");
            Thread.Sleep(400);
            var gm = new GameMode(dir, _ => { });
            gm.Enter("on", new GameMode.Spec { CloseHidden = new[] { "vilodummya" }, Lower = new[] { "vilodummyb" } });
            Thread.Sleep(300); lower.Refresh(); other.Refresh();
            sb.AppendLine($"game mode on: closed={close.HasExited} lowered={lower.PriorityClass} other={other.PriorityClass} (expected True BelowNormal Normal)");
            var again = new GameMode(dir, _ => { });
            sb.AppendLine($"game mode after tool restart: {again.Current.Mode} (expected on)");
            again.Leave(); lower.Refresh();
            sb.AppendLine($"game mode off: priority={lower.PriorityClass} mode={new GameMode(dir, _ => { }).Current.Mode} (expected Normal off)");
            File.WriteAllText(Path.Combine(dir, "gamemode.state"), JsonSerializer.Serialize(new GameMode.State { Mode = "extreme", Boot = DateTime.UtcNow.AddDays(-9) }));
            sb.AppendLine($"game mode after PC restart: {new GameMode(dir, _ => { }).Current.Mode} (expected off)");
            foreach (var m in new[] { "on", "services", "extreme" })
            {
                var plan = GameMode.Plan(GameMode.For(m));
                sb.AppendLine($"PLAN {m}: stop {plan.Services.Count} [{string.Join(" ", plan.Services)}] close [{string.Join(" ", plan.Close)}] lower [{string.Join(" ", plan.Lower)}]");
            }
        }
        catch (Exception ex) { sb.AppendLine("ERROR game mode " + ex); }
        finally
        {
            foreach (var p in procs) try { if (!p.HasExited) { p.Kill(); p.WaitForExit(2000); } } catch { }
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
