using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

namespace ViloTweaks;

// Overview (services, startup, background programs), settings, live timer and emergency brake
public partial class MainWindow
{
    // ================================================================ Settings

    string SettingsFile => Path.Combine(_engine.DataDir, "settings.json");
    Dictionary<string, bool> _settings = new();

    void LoadSettings()
    {
        try { if (File.Exists(SettingsFile)) _settings = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(SettingsFile)) ?? new(); } catch { }
    }

    void SaveSettings()
    {
        try { Directory.CreateDirectory(_engine.DataDir); File.WriteAllText(SettingsFile, JsonSerializer.Serialize(_settings)); } catch { }
    }

    bool ShowAdvanced => _settings.GetValueOrDefault("showAdvanced");

    void RefreshNav()
    {
        var visible = _tabs.Where(t => ShowAdvanced || t.Def.Id != "advanced").ToList();
        Nav.ItemsSource = visible;
        AdvToggle.IsChecked = ShowAdvanced;
        var target = _tab != null && visible.Contains(_tab) ? _tab : visible.First();
        Dispatcher.BeginInvoke(() =>
        {
            foreach (var rb in FindVisualChildren<RadioButton>(Nav))
                if (rb.Tag == target) rb.IsChecked = true;
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    void AdvToggle_Click(object sender, RoutedEventArgs e)
    {
        _settings["showAdvanced"] = AdvToggle.IsChecked == true;
        SaveSettings();
        RefreshNav();
    }

    // ================================================================ Live timer

    [DllImport("ntdll.dll")] static extern int NtQueryTimerResolution(out uint coarsest, out uint finest, out uint current);
    System.Windows.Threading.DispatcherTimer _live;

    void StartLive()
    {
        _live = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _live.Tick += (_, _) => { if (IsActive) UpdateLive(); };   // nothing to do while a game is in front
        _live.Start();
        UpdateLive();
    }

    void UpdateLive()
    {
        try
        {
            NtQueryTimerResolution(out _, out _, out uint cur);
            TimerLive.Text = $"{cur / 10000.0:0.000} ms";
            TimerLive.Foreground = cur <= 5100 ? (Brush)new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0xC4)) : Palette.Orange;
        }
        catch { TimerLive.Text = "?"; }
        try
        {
            string st = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViloTweaks", "helper-status.txt");
            bool running = Process.GetProcessesByName("ViloTweaks").Any(p => { try { return p.Id != Environment.ProcessId && p.MainWindowHandle == IntPtr.Zero; } catch { return false; } });
            string audio = running && File.Exists(st) ? File.ReadAllText(st).Trim() : "";
            TimerBox.ToolTip = "Timer resolution Windows uses right now. Change it under Gaming." + (audio.Length > 0 ? "\n" + audio : "");
        }
        catch { }
    }

    // ================================================================ Emergency brake

    async void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var store = _engine.BackupSummary();
        var targets = _all.Where(v => !v.IsCheck && !v.IsAction && !v.Def.OneWay && v.Current == true && store.Contains(v.Def.Id)).ToList();
        if (targets.Count == 0)
        {
            await Ask("\uE7A7", "Revert all", "This tool has not changed anything that could be reverted. Settings that were already like this before are left alone.", null, "OK");
            return;
        }
        var list = new TextBlock { Text = "• " + string.Join("\n• ", targets.Select(t => t.TitleWithNote)), FontSize = 12.5, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text1") };
        int a = await Ask("\uE7A7", $"Revert all {targets.Count} changes?",
            "Restores the previous value of everything this tool set. Restart afterwards.",
            new ScrollViewer { Content = list, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Cancel", "Revert");
        if (a != 1) return;
        foreach (var t in targets) t.SetDesiredQuiet(false);
        UpdateBar();
        _revertAll = true;
        try { await Apply(); } finally { _revertAll = false; }
    }

    bool _revertAll;   // "Revert all" restores the original value, a dropdown set to "Windows default" the Windows value

    // ================================================================ Overview

    bool IsOverview => _tab?.Def.Id == "overview";

    async Task BuildOverview()
    {
        OverviewPanel.Children.Clear();
        OverviewPanel.Children.Add(OvNote("Loading startup apps, background programs and services …"));
        var data = await Task.Run(() => (Autostart: GetAutostart(), Procs: GetProcesses(), Svcs: GetServices()));
        if (!IsOverview) return;   // the user has moved on
        OverviewPanel.Children.Clear();

        // Startup
        OverviewPanel.Children.Add(OvHeader("\uE7B5", "Startup apps", $"{data.Autostart.Count(x => x.Enabled)} of {data.Autostart.Count} enabled · works like Task Manager"));
        var ac = OvCard();
        foreach (var it in data.Autostart.OrderByDescending(x => x.Enabled).ThenBy(x => x.Name))
        {
            var tg = new ToggleButton { Style = (Style)FindResource("IosToggle"), IsChecked = it.Enabled, VerticalAlignment = VerticalAlignment.Center };
            var item = it;
            tg.Click += (_, _) =>
            {
                try { SetAutostart(item, tg.IsChecked == true); _engine.Write($"OK      startup {(tg.IsChecked == true ? "on " : "off")} {item.Name}"); }
                catch (Exception ex) { tg.IsChecked = !tg.IsChecked; _ = Ask("\uE7BA", "Startup", (Engine.IsAdmin ? "" : "Entries for all users need admin rights.\n\n") + ex.Message, null, "OK"); }
            };
            ac.Children.Add(OvRow(item.Name, item.Command, item.Scope, tg));
        }
        if (data.Autostart.Count == 0) ac.Children.Add(OvNote("No startup entries."));
        OverviewPanel.Children.Add(Wrap(ac));

        // Background programs
        var third = data.Procs.Where(p => !p.Windows).ToList();
        OverviewPanel.Children.Add(OvHeader("\uE9D9", "Background programs", $"{data.Procs.Count} programs · {third.Count} not from Windows · sorted by CPU"));
        var pc = OvCard();
        foreach (var p in data.Procs.OrderBy(p => p.Windows).ThenByDescending(p => p.Cpu).ThenByDescending(p => p.Ram).Take(40))
            pc.Children.Add(OvRow(p.Name, p.Company, $"{p.Cpu:0.0} % CPU · {p.Ram:0} MB", null, p.Windows));
        OverviewPanel.Children.Add(Wrap(pc));

        // Services
        var run = data.Svcs.Where(s => s.Running).ToList();
        OverviewPanel.Children.Add(OvHeader("\uE912", "Running services", $"{run.Count} running · {run.Count(s => !s.Windows)} third-party · turn off under Debloat"));
        var sc = OvCard();
        foreach (var s in run.OrderBy(s => s.Windows).ThenBy(s => s.Display))
            sc.Children.Add(OvRow(s.Display, s.Name + (s.Windows ? "" : " · " + s.Company), s.Start, null, s.Windows));
        var open = new Button { Style = (Style)FindResource("Pill"), Content = new TextBlock { Text = "Open Services" }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
        open.Click += (_, _) => Process.Start(new ProcessStartInfo("services.msc") { UseShellExecute = true });
        sc.Children.Add(open);
        OverviewPanel.Children.Add(Wrap(sc));
    }

    UIElement OvHeader(string icon, string title, string sub)
    {
        var sp = new StackPanel { Margin = new Thickness(4, 14, 0, 8) };
        var h = new StackPanel { Orientation = Orientation.Horizontal };
        h.Children.Add(new TextBlock { Text = icon, Style = (Style)FindResource("Icon"), FontSize = 15, Margin = new Thickness(0, 0, 10, 0), Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0xC4)) });
        h.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.Bold });
        sp.Children.Add(h);
        sp.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = (Brush)FindResource("Text3"), Margin = new Thickness(25, 2, 0, 0) });
        return sp;
    }

    static StackPanel OvCard() => new() { Margin = new Thickness(18, 10, 16, 12) };
    Border Wrap(UIElement c) => new() { Style = (Style)FindResource("Card"), Child = c, Margin = new Thickness(0, 0, 0, 6) };
    TextBlock OvNote(string t) => new() { Text = t, Foreground = (Brush)FindResource("Text3"), FontSize = 12.5, Margin = new Thickness(6, 6, 6, 6) };

    UIElement OvRow(string title, string sub, string right, UIElement action, bool dim = false)
    {
        var g = new Grid { Margin = new Thickness(0, 5, 0, 5), Opacity = dim ? 0.6 : 1 };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var l = new StackPanel();
        l.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrWhiteSpace(sub)) l.Children.Add(new TextBlock { Text = sub, FontSize = 11.5, Foreground = (Brush)FindResource("Text3"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = sub });
        g.Children.Add(l);
        var r = new TextBlock { Text = right ?? "", FontSize = 12, Foreground = (Brush)FindResource("Text2"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, action == null ? 0 : 14, 0) };
        Grid.SetColumn(r, 1); g.Children.Add(r);
        if (action != null) { Grid.SetColumn(action, 2); g.Children.Add(action); }
        return g;
    }

    // ---------------------------------------------------------------- Data

    record AutoItem(string Name, string Command, string Scope, bool Enabled, RegistryKey Root, string ApprovedPath, string ValueName);
    record ProcItem(string Name, string Company, double Cpu, double Ram, bool Windows);
    record SvcItem(string Name, string Display, string Start, bool Running, bool Windows, string Company);

    static bool IsWindowsPath(string p) =>
        !string.IsNullOrEmpty(p) && (p.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase) || p.Contains(@"\Windows Defender", StringComparison.OrdinalIgnoreCase) || p.Contains(@"\WindowsApps\Microsoft", StringComparison.OrdinalIgnoreCase));

    static List<AutoItem> GetAutostart()
    {
        var list = new List<AutoItem>();
        void FromRun(RegistryKey root, string scope, string runPath, string approved)
        {
            using var k = root.OpenSubKey(runPath);
            if (k == null) return;
            using var a = root.OpenSubKey(approved);
            foreach (var n in k.GetValueNames())
            {
                bool en = !(a?.GetValue(n) is byte[] b && b.Length > 0 && (b[0] & 1) == 1);
                list.Add(new AutoItem(n, k.GetValue(n)?.ToString(), scope, en, root, approved, n));
            }
        }
        FromRun(Registry.CurrentUser, "User", @"Software\Microsoft\Windows\CurrentVersion\Run", @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        FromRun(Registry.LocalMachine, "All users", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        void FromFolder(string dir, RegistryKey root, string scope)
        {
            if (!Directory.Exists(dir)) return;
            const string ap = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
            using var a = root.OpenSubKey(ap);
            foreach (var f in Directory.GetFiles(dir).Where(f => !f.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)))
            {
                var n = Path.GetFileName(f);
                bool en = !(a?.GetValue(n) is byte[] b && b.Length > 0 && (b[0] & 1) == 1);
                list.Add(new AutoItem(Path.GetFileNameWithoutExtension(f), f, scope + " · folder", en, root, ap, n));
            }
        }
        FromFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser, "User");
        FromFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Registry.LocalMachine, "All users");
        return list;
    }

    static void SetAutostart(AutoItem it, bool enable)
    {
        using var k = it.Root.CreateSubKey(it.ApprovedPath, true);
        var v = new byte[12];
        v[0] = (byte)(enable ? 2 : 3);
        if (!enable) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(v, 4);
        k.SetValue(it.ValueName, v, RegistryValueKind.Binary);
    }

    static List<ProcItem> GetProcesses()
    {
        var first = new Dictionary<int, TimeSpan>();
        var procs = Process.GetProcesses();
        foreach (var p in procs) try { first[p.Id] = p.TotalProcessorTime; } catch { }
        var sw = Stopwatch.StartNew();
        Thread.Sleep(1000);
        double ms = sw.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
        var res = new Dictionary<string, ProcItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in procs)
        {
            try
            {
                if (p.Id == 0 || p.Id == 4) continue;
                double cpu = first.TryGetValue(p.Id, out var t0) ? (p.TotalProcessorTime - t0).TotalMilliseconds / ms * 100 : 0;
                double ram = p.WorkingSet64 / 1048576.0;
                string path = null, comp = null;
                try { path = p.MainModule?.FileName; comp = path != null ? FileVersionInfo.GetVersionInfo(path).CompanyName : null; } catch { }
                bool win = path == null ? true : IsWindowsPath(path) || (comp ?? "").StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) && IsWindowsPath(path);
                string key = p.ProcessName;
                if (res.TryGetValue(key, out var ex)) res[key] = ex with { Cpu = ex.Cpu + cpu, Ram = ex.Ram + ram };
                else res[key] = new ProcItem(p.ProcessName, comp ?? (path ?? "System process"), cpu, ram, win);
            }
            catch { }
        }
        return res.Values.ToList();
    }

    static List<SvcItem> GetServices()
    {
        var list = new List<SvcItem>();
        foreach (var s in System.ServiceProcess.ServiceController.GetServices())
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{s.ServiceName}");
                string img = Environment.ExpandEnvironmentVariables(k?.GetValue("ImagePath")?.ToString() ?? "").Trim('"');
                int start = k?.GetValue("Start") is int i ? i : 3;
                bool delayed = k?.GetValue("DelayedAutostart") is int d && d == 1;
                string exe = img.Split(".exe", 2)[0].Trim('"') + ".exe";
                string comp = null;
                try { if (File.Exists(exe)) comp = FileVersionInfo.GetVersionInfo(exe).CompanyName; } catch { }
                bool win = IsWindowsPath(img) || img.StartsWith(@"\SystemRoot", StringComparison.OrdinalIgnoreCase) || img.StartsWith("system32", StringComparison.OrdinalIgnoreCase);
                string st = start switch { 2 => delayed ? "Automatic (delayed)" : "Automatic", 3 => "Manual", 4 => "Disabled", _ => "System" };
                list.Add(new SvcItem(s.ServiceName, s.DisplayName, st, s.Status == System.ServiceProcess.ServiceControllerStatus.Running, win, comp ?? "unknown"));
            }
            catch { }
        }
        return list;
    }
}
