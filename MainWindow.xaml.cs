using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ViloTweaks;

public partial class MainWindow : Window
{
    readonly Engine _engine;
    readonly Catalog _catalog;
    readonly List<TabVM> _tabs = new();
    readonly List<TweakVM> _all = new();
    readonly List<string> _log = new();
    readonly string[] _args;
    TabVM _tab;
    bool _busy;
    bool _rebootNeeded, _signOutNeeded;

    string PendingFile => Path.Combine(_engine.DataDir, "pending.json");

    public MainWindow(string[] args)
    {
        _args = args;
        ScrollFade.Register();
        InitializeComponent();
        if (args.FirstOrDefault(a => a.StartsWith("--benchfile=")) is string bf) { Benchmark.TestStore = bf[12..]; _bench = Benchmark.Load(); }
        _engine = new Engine(AppContext.BaseDirectory);
        _engine.Log += l => Dispatcher.Invoke(() => _log.Add(l));

        try
        {
            _catalog = Catalog.Load(Path.Combine(_engine.CatalogDir, "tweaks.json"));
            if (args.FirstOrDefault(a => a.StartsWith("--cpu=")) is string cpu) CpuKind.Name = cpu[6..];   // preview images only
            CpuKind.Fit(_catalog);
        }
        catch (Exception ex)
        {
            MessageBox.Show("The catalog folder next to ViloTweaks.exe is missing or damaged.\n\nUnzip the complete ZIP file first, then start ViloTweaks.exe from the unzipped folder.\n\n" + ex.Message, "VILO Tweaks", MessageBoxButton.OK, MessageBoxImage.Error);
            Application.Current.Shutdown(1);
            return;
        }
        BuildModel();
        LoadSettings();
        InitGameMode();

        VersionText.Text = $"Version {GetType().Assembly.GetName().Version?.ToString(2)}\n{_tabs.Sum(t => t.All.Count())} entries";
        SourceInitialized += (_, _) => { if (!Glass.Apply(this)) Tint.Background = new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1A)); };
        StateChanged += (_, _) =>
        {
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            MaxBtn.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };
        Closed += (_, _) => Benchmark.StopNow();
        Loaded += async (_, _) => await StartUp();
        // Hidden: --shot=path renders the window as PNG after the scan and exits (for preview images)
        var shot = args.FirstOrDefault(a => a.StartsWith("--shot="))?.Substring(7);
        if (shot != null)
            ContentRendered += async (_, _) =>
            {
                await Task.Delay(1500);
                for (int i = 0; i < 180 && _busy; i++) await Task.Delay(500);
                SearchBox.Text = args.FirstOrDefault(a => a.StartsWith("--find="))?.Substring(7) ?? "";
                if (args.Contains("--scroll")) { Scroller.ScrollToVerticalOffset(520); }
                if (args.Contains("--run")) _ = RunBenchmark();
                if (args.Contains("--rec")) Recommended_Click(null, null);
                if (args.Contains("--ask")) _ = AskExtreme(GameMode.For("extreme"));
                FrameworkElement what = Root;
                if (args.Contains("--tip"))
                {
                    var tip = (ToolTip)GmBox.ToolTip;
                    tip.PlacementTarget = GmBox; tip.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; tip.IsOpen = true; what = tip;
                }
                await Task.Delay(1500);
                var dpi = VisualTreeHelper.GetDpi(this);
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(what.ActualWidth * dpi.DpiScaleX), (int)(what.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                var bg = new DrawingVisual();
                using (var dc = bg.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(8, 6, 12)), null, new Rect(0, 0, what.ActualWidth, what.ActualHeight));
                rtb.Render(bg); rtb.Render(what);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                using (var fs = File.Create(shot)) enc.Save(fs);
                Application.Current.Shutdown();
            };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Overlay.Visibility == Visibility.Visible) { CloseDialog(0); e.Handled = true; }
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { SearchBox.Focus(); e.Handled = true; }
        };
    }

    // ================================================================ Aufbau

    void BuildModel()
    {
        var memberIds = _catalog.Tweaks.Where(t => t.IsChoice).SelectMany(t => t.Options).ToHashSet();
        var byId = new Dictionary<string, TweakVM>();
        foreach (var t in _catalog.Tweaks.Where(t => memberIds.Contains(t.Id)))
        {
            var label = _catalog.Ratings.TryGetValue(t.Rating ?? "info", out var l) ? l : t.Rating;
            var vm = new TweakVM(t, label);
            vm.Changed += UpdateBar;
            _all.Add(vm); byId[t.Id] = vm;
        }
        foreach (var tab in _catalog.Tabs)
        {
            var sections = new List<SectionVM>();
            foreach (var cat in _catalog.Categories.Where(c => c.Tab == tab.Id))
            {
                var items = _catalog.Tweaks.Where(t => t.Category == cat.Id && !memberIds.Contains(t.Id)).Select(t =>
                {
                    var label = _catalog.Ratings.TryGetValue(t.Rating ?? "info", out var l) ? l : t.Rating;
                    var vm = new TweakVM(t, label);
                    vm.Changed += UpdateBar;
                    if (t.IsChoice)
                    {
                        vm.AttachMembers(t.Options.Where(byId.ContainsKey).Select(id => byId[id]));
                        foreach (var m in vm.Members) m.Def.Siblings = t.Options.Where(o => o != m.Def.Id).ToList();
                    }
                    _all.Add(vm);
                    return vm;
                }).ToList();
                if (items.Count > 0) sections.Add(new SectionVM(cat, items));
            }
            _tabs.Add(new TabVM(tab, sections));
        }
    }

    async Task StartUp()
    {
        UpdateAdminChip();
        StartLive();
        RefreshNav();
        var tabArg = _args.FirstOrDefault(a => a.StartsWith("--tab="))?.Substring(6);
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (tabArg != null) foreach (var rb in FindVisualChildren<RadioButton>(Nav)) if (rb.Tag is TabVM tv && tv.Def.Id == tabArg) rb.IsChecked = true;
            var sortArg = _args.FirstOrDefault(a => a.StartsWith("--sort="))?.Substring(7);
            if (sortArg != null)
                foreach (var rb in FindVisualChildren<RadioButton>(this)) if (rb.GroupName == "Sort" && (string)rb.Tag == sortArg) rb.IsChecked = true;
        }, System.Windows.Threading.DispatcherPriority.Loaded);

        _ = LoadPcInfo();
        var scan = Scan();
        if (Engine.IsAdmin && !_args.Any(a => a is "--pending" or "--apply-safe" || a.StartsWith("--gamemode="))) await AskRestorePoint();
        await scan;

        if (_args.Contains("--pending") && File.Exists(PendingFile))
        {
            try
            {
                var p = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(PendingFile));
                foreach (var vm in _all) if (p.TryGetValue(vm.Def.Id, out var d)) vm.SetDesiredQuiet(d);
                File.Delete(PendingFile);
            }
            catch { }
            UpdateBar();
            await AskRestorePoint();
        }
        if (_args.Contains("--apply-safe") && Engine.IsAdmin) await ApplySafe();
        var gm = _args.FirstOrDefault(a => a.StartsWith("--gamemode="))?.Substring(11);
        if (gm is "off" or "on" or "services" or "extreme" && Engine.IsAdmin) await SetGameMode(gm);
    }

    // ================================================================ Scan

    async Task Scan(bool own = false)
    {
        SetBusy(true, "Checking settings …", "Reading registry, services and scripts.");
        foreach (var vm in _all) { vm.Error = null; }

        foreach (var vm in _all)
        {
            try
            {
                switch (vm.Def.Type)
                {
                    case "registry":
                        vm.Current = _engine.TestRegistry(vm.Def);
                        break;
                    case "service":
                        vm.Current = _engine.TestServices(vm.Def, out int present);
                        vm.Detail = present == 0 ? "Not installed on this PC." : null;
                        break;
                    case "action":
                    case "choice":
                        break;
                }
            }
            catch (Exception ex) { vm.Current = null; vm.Error = ex.Message; }
            if (!vm.Touched) vm.ResetToCurrent();
        }

        var scripted = _all.Where(v => v.Def.Type is "script" or "check").ToList();
        foreach (var vm in scripted) vm.Busy = true;
        var res = await _engine.RunScripts(scripted.Select(v => (v.Def, "Test")), 180_000);
        foreach (var vm in scripted)
        {
            vm.Busy = false;
            if (!res.TryGetValue(vm.Def.Id, out var r)) continue;
            vm.Current = r.Status switch { "TRUE" => true, "FALSE" => false, _ => null };
            vm.Detail = string.IsNullOrWhiteSpace(r.Detail) ? null : r.Detail;
            if (r.Status == "ERR")
            {
                vm.Detail = null;
                if (Engine.IsAdmin) vm.Error = "Check failed: " + r.Detail;
                else vm.Detail = "Needs admin rights to check.";
            }
        }

        foreach (var vm in _all) if (!vm.Touched || vm.IsAction) vm.ResetToCurrent();
        foreach (var t in _tabs) t.Refresh();
        SetBusy(false);
        _dashScanned = true;
        UpdateHeader();
        UpdateBar();
        CheckDrift(own);
        if (IsDashboard) BuildDashboard();
        if (IsBench) BuildBench();
    }

    // ================================================================ Anwenden

    /// Applies everything that is pending, or only the given tweaks that were already confirmed.
    async Task Apply(List<TweakVM> confirmed = null)
    {
        var pending = confirmed ?? _all.Where(v => v.IsPending).ToList();
        if (pending.Count == 0) return;

        if (!Engine.IsAdmin)
        {
            int a = await Ask("\uE7EF", "Admin rights needed",
                "Changing registry, services and driver settings needs admin rights. Your selection is kept when the tool restarts.",
                null, "Cancel", "Restart as admin");
            if (a == 1)
            {
                File.WriteAllText(PendingFile, JsonSerializer.Serialize(pending.ToDictionary(v => v.Def.Id, v => v.Desired)));
                if (Relaunch("--pending")) { _closeOk = true; Close(); }
            }
            return;
        }

        var on = pending.Where(v => !v.IsAction && v.Desired).Select(v => v.TitleWithNote).ToList();
        var off = pending.Where(v => !v.IsAction && !v.Desired).Select(v => v.TitleWithNote).ToList();
        var run = pending.Where(v => v.IsAction).Select(v => v.Title).ToList();
        var summary = new List<string>();
        if (on.Count > 0) summary.Add("Turn on:\n  • " + string.Join("\n  • ", on));
        if (off.Count > 0) summary.Add("Revert:\n  • " + string.Join("\n  • ", off));
        if (run.Count > 0) summary.Add("Run:\n  • " + string.Join("\n  • ", run));

        var list = new TextBlock
        {
            Text = string.Join("\n\n", summary), FontSize = 12.5, LineHeight = 19, TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("Text1")
        };
        var scroll = new ScrollViewer { Content = list, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        int ok = confirmed != null ? 1 : await Ask("\uE8FB", pending.Count == 1 ? "Apply 1 change?" : $"Apply {pending.Count} changes?",
            "Settings can be reverted later with the same switch, only removed apps and cleanups cannot. A backup of the old values is kept in C:\\ProgramData\\ViloTweaks.",
            scroll, "Cancel", "Apply");
        if (ok != 1) return;

        SetBusy(true, "Applying changes …", $"{pending.Count} entries");
        int good = 0, bad = 0;
        bool explorer = false, reboot = false;

        // Registry and services directly
        foreach (var vm in pending.Where(v => v.Def.Type is "registry" or "service"))
        {
            vm.Busy = true; vm.Error = null;
            bool want = vm.Desired;
            try
            {
                await Task.Run(() =>
                {
                    if (vm.Def.Type == "registry") { if (want) _engine.ApplyRegistry(vm.Def); else _engine.RevertRegistry(vm.Def, vm.Def.Siblings.Count > 0 && !_revertAll); }
                    else { if (want) _engine.ApplyServices(vm.Def); else _engine.RevertServices(vm.Def); }
                });
                good++; reboot |= vm.Def.Reboot; explorer |= vm.Def.RestartExplorer;
                _engine.Write($"OK      {(want ? "on  " : "off ")} {vm.Title} [{vm.Def.Id}]");
            }
            catch (Exception ex)
            {
                bad++; vm.Error = ex.Message;
                _engine.Write($"ERROR   {vm.Title}: {ex.Message}");
            }
            vm.Busy = false;
        }

        // Scripts in one go
        var scripted = pending.Where(v => v.Def.Type is "script" or "action").ToList();
        foreach (var vm in scripted) { vm.Busy = true; vm.Error = null; }
        var res = await _engine.RunScripts(scripted.Select(v => (v.Def, v.IsAction || v.Desired ? "Set" : "Undo")));
        foreach (var vm in scripted)
        {
            vm.Busy = false;
            if (res.TryGetValue(vm.Def.Id, out var r) && r.Status == "OK")
            {
                good++; reboot |= vm.Def.Reboot; explorer |= vm.Def.RestartExplorer;
                _engine.Write($"OK      {(vm.IsAction ? "ran " : vm.Desired ? "on  " : "off ")} {vm.Title}{(string.IsNullOrEmpty(r.Detail) ? "" : " – " + r.Detail)} [{vm.Def.Id}]");
                if (vm.IsAction && !string.IsNullOrEmpty(r.Detail)) vm.Detail = r.Detail;
            }
            else
            {
                bad++; vm.Error = r?.Detail ?? "No response";
                _engine.Write($"ERROR   {vm.Title}: {vm.Error}");
            }
        }

        if (explorer) { _engine.Write("Restarting Explorer"); await Task.Run(_engine.RestartExplorer); }
        _rebootNeeded |= reboot;
        _signOutNeeded |= pending.Any(v => v.SignOut && !v.HasError);

        foreach (var vm in pending) if (!vm.HasError) vm.ResetToCurrent();
        var errors = pending.Where(v => v.HasError).ToDictionary(v => v.Def.Id, v => v.Error);
        var details = pending.Where(v => v.IsAction && v.HasDetail).ToDictionary(v => v.Def.Id, v => v.Detail);
        await Scan(true);
        foreach (var vm in pending)
        {
            if (errors.TryGetValue(vm.Def.Id, out var e)) vm.Error = e;
            if (details.TryGetValue(vm.Def.Id, out var d)) vm.Detail = d;
        }

        ShowMessage(bad == 0, bad > 0 ? $"{good} applied, {bad} failed" : good == 1 ? "1 change applied" : $"{good} changes applied",
            bad > 0 ? "Details are shown in red on the cards and in the log." : _rebootNeeded ? "Some changes take effect after a restart." : _signOutNeeded ? "Some changes take effect after you sign out and in again." : "All done, no restart needed.");
        RebootBtn.Visibility = _rebootNeeded ? Visibility.Visible : Visibility.Collapsed;
    }

    // ================================================================ Restore point

    async Task AskRestorePoint()
    {
        string last = "";
        var q = await _engine.RunPowerShell(
            "$p = Get-ComputerRestorePoint -ErrorAction SilentlyContinue | Select-Object -Last 1\n" +
            "if ($p) { $p.ConvertToDateTime($p.CreationTime).ToString('yyyy-MM-dd HH:mm') + ' (' + $p.Description + ')' }", 20_000);
        if (!string.IsNullOrWhiteSpace(q.Out)) last = "\n\nLast restore point: " + q.Out.Trim().TrimStart('\uFEFF');
        else last = "\n\nThere is no restore point yet.";

        int a = await Ask("\uE777", "Create a restore point?",
            "Recommended before applying changes. If you already created one today, you can skip this." + last,
            null, "Skip", "Create");
        if (a == 1) await CreateRestorePoint();
    }

    async Task<bool> CreateRestorePoint()
    {
        if (!Engine.IsAdmin)
        {
            await Ask("\uE7EF", "Admin rights needed", "Creating a restore point needs admin rights. Click Read only at the bottom left to restart.", null, "OK");
            return false;
        }
        SetBusy(true, "Creating restore point …", "This usually takes 10 to 60 seconds.");
        var r = await _engine.RunPowerShell(
            "$ErrorActionPreference = 'Stop'\n" +
            "try {\n" +
            "  Enable-ComputerRestore -Drive \"$env:SystemDrive\\\"\n" +
            "  New-ItemProperty 'HKLM:\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore' -Name SystemRestorePointCreationFrequency -Value 0 -PropertyType DWord -Force | Out-Null\n" +
            "  Checkpoint-Computer -Description 'VILO Tweaks' -RestorePointType MODIFY_SETTINGS\n" +
            "  'OK'\n" +
            "} catch { 'ERR ' + $_.Exception.Message }", 300_000);
        SetBusy(false);
        string o = r.Out.Trim().TrimStart('\uFEFF');
        if (o.EndsWith("OK"))
        {
            _engine.Write("OK      restore point VILO Tweaks created");
            ShowMessage(true, "Restore point created", DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " · VILO Tweaks");
            _restorePointMade = true;
            return true;
        }
        else
        {
            var msg = o.Length > 0 ? o.Replace("ERR ", "") : r.Err;
            _engine.Write("ERROR   restore point: " + msg);
            await Ask("\uE7BA", "Restore point failed", msg, null, "OK");
            UpdateBar();
            return false;
        }
    }

    // ================================================================ User interface

    void ShowTab(TabVM tab)
    {
        _tab = tab;
        if (SearchBox.Text.Length > 0) SearchBox.Text = "";
        PageTitle.Text = tab.Name;
        Sections.Visibility = IsPage ? Visibility.Collapsed : Visibility.Visible;
        OverviewPanel.Visibility = IsPage ? Visibility.Visible : Visibility.Collapsed;
        FilterRow.Visibility = IsPage ? Visibility.Collapsed : Visibility.Visible;
        if (IsOverview) _ = BuildOverview();
        if (IsDashboard) BuildDashboard();
        if (IsBench) BuildBench();
        BuildShown();
        UpdateHeader();
        Scroller.ScrollToTop();

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        Sections.BeginAnimation(OpacityProperty, fade);
    }

    string _sort = "category";
    List<SectionVM> _shown = new();

    void BuildShown()
    {
        if (_tab == null) return;
        bool search = SearchBox.Text.Trim().Length > 0;
        var tabs = search ? _tabs.Where(t => ShowAdvanced || t.Def.Id != "advanced").ToList() : new List<TabVM> { _tab };
        if (_sort == "category") _shown = tabs.SelectMany(t => t.Sections).ToList();
        else if (_sort == "restart")
        {
            var groups = new (string Name, string Icon, Func<TweakVM, bool> In)[]
            {
                ("Restart needed", "\uE777", t => t.Reboot && !t.IsAction),
                ("Sign out needed", "\uE7E8", t => t.SignOut && !t.IsAction),
                ("No restart, from the next program start", "\uE768", t => !t.Reboot && t.Def.Applies == "nextstart"),
                ("No restart, works right away", "\uE73E", t => t.IsAction || !t.Reboot && string.IsNullOrEmpty(t.Def.Applies))
            };
            var all = tabs.SelectMany(t => t.All).Where(t => !t.IsCheck).ToList();
            _shown = groups.Select(g => new SectionVM(new CategoryDef { Name = g.Name, Icon = g.Icon }, all.Where(g.In).OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList())).Where(s => s.Items.Count > 0).ToList();
            var checks = tabs.SelectMany(t => t.All).Where(t => t.IsCheck).ToList();
            if (checks.Count > 0) _shown.Add(new SectionVM(new CategoryDef { Name = "Checks", Icon = "\uE9D9" }, checks));
        }
        else
        {
            var items = tabs.SelectMany(t => t.All).ToList();
            items = _sort == "impact"
                ? items.OrderByDescending(t => t.Def.Impact).ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList()
                : items.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
            var def = new CategoryDef { Name = _sort == "impact" ? "Sorted by impact" : "A to Z", Icon = _sort == "impact" ? "\uE8CB" : "\uE8D2" };
            _shown = new List<SectionVM> { new SectionVM(def, items) };
        }
        Sections.ItemsSource = _shown;
        ApplyFilter();
    }

    void UpdateHeader()
    {
        if (_tab == null) return;
        _tab.Refresh();
        PageSub.Text = SearchBox.Text.Trim().Length > 0 ? "Matches from all tabs" : IsPage ? _tab.Subtitle : $"{_tab.Subtitle}  ·  {_tab.Summary}";
    }

    void UpdateBar()
    {
        foreach (var t in _tabs) t.Refresh();
        UpdateHeader();
        if (_busy) return;
        var pending = _all.Where(v => v.IsPending).ToList();
        ApplyBtn.Visibility = DiscardBtn.Visibility = pending.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _barTimer.Stop();
        Bar.Visibility = pending.Count > 0 || _rebootNeeded ? Visibility.Visible : Visibility.Collapsed;   // only there when there is something to do
        if (pending.Count > 0)
        {
            BarIcon.Text = "\uE8FB"; BarIcon.Foreground = (Brush)FindResource("Accent");
            BarText.Text = pending.Count == 1 ? "1 change pending" : $"{pending.Count} changes pending";
            BarSub.Text = string.Join(" · ", _tabs.Where(t => t.Pending > 0).Select(t => $"{t.Name} {t.Pending}"));
        }
        else if (!_rebootNeeded)
        {
            BarIcon.Text = "\uE73E"; BarIcon.Foreground = Palette.Green;
            BarText.Text = "No changes pending";
            BarSub.Text = Engine.IsAdmin ? "Flip switches, then apply here." : "Read-only mode: applying restarts the tool as admin.";
        }
    }

    readonly System.Windows.Threading.DispatcherTimer _barTimer = new() { Interval = TimeSpan.FromSeconds(8) };

    /// Shows a result in the bar. It disappears by itself unless changes or a restart are pending.
    void ShowMessage(bool good, string text, string sub = "")
    {
        BarIcon.Text = good ? "\uE73E" : "\uE7BA"; BarIcon.Foreground = good ? Palette.Green : Palette.Orange;
        BarText.Text = text; BarSub.Text = sub;
        Bar.Visibility = Visibility.Visible;
        _barTimer.Stop(); _barTimer.Tick -= BarTimer_Tick; _barTimer.Tick += BarTimer_Tick; _barTimer.Start();
    }

    void BarTimer_Tick(object sender, EventArgs e)
    {
        _barTimer.Stop();
        if (!_busy) UpdateBar();
    }

    void SetBusy(bool busy, string text = null, string sub = null)
    {
        _busy = busy;
        BarSpinner.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        BarIcon.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        ScanBtn.IsEnabled = !busy;
        RecBtn.IsEnabled = !busy;
        if (busy)
        {
            _barTimer.Stop(); Bar.Visibility = Visibility.Visible;
            ApplyBtn.Visibility = DiscardBtn.Visibility = Visibility.Collapsed;
            BarText.Text = text; BarSub.Text = sub ?? "";
        }
    }

    void ApplyFilter()
    {
        if (_tab == null) return;
        string q = SearchBox.Text.Trim();
        bool any = false;
        foreach (var s in _shown)
        {
            bool sv = false;
            foreach (var t in s.Items)
            {
                t.Visible = q.Length == 0
                    || t.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                    || (t.Description ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                    || s.Name.Contains(q, StringComparison.OrdinalIgnoreCase);
                sv |= t.Visible;
            }
            s.Visible = sv; any |= sv;
            s.RefreshShown();
        }
        NoHits.Visibility = IsPage ? Visibility.Collapsed : (any || IsOverview ? Visibility.Collapsed : Visibility.Visible);
    }

    void UpdateAdminChip()
    {
        if (Engine.IsAdmin) return;
        AdminChip.Background = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0x9F, 0x0A));
        AdminChip.BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0x9F, 0x0A));
        AdminDot.Fill = Palette.Orange;
        AdminText.Text = "Read only";
        AdminSub.Text = "Click to restart as admin";
    }


    // ================================================================ Dialog

    TaskCompletionSource<int> _dlg;

    Task<int> Ask(string icon, string title, string text, UIElement content, params string[] buttons)
    {
        _dlg?.TrySetResult(0);
        _dlg = new TaskCompletionSource<int>();
        DlgIcon.Text = icon;
        DlgTitle.Text = title;
        DlgText.Text = text;
        DlgText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        DlgContent.Content = content;
        DlgContent.Visibility = content == null ? Visibility.Collapsed : Visibility.Visible;
        DlgButtons.Children.Clear();
        for (int i = 0; i < buttons.Length; i++)
        {
            int idx = i;
            bool primary = i == buttons.Length - 1 && buttons.Length > 1;
            var b = new Button
            {
                Content = new TextBlock { Text = buttons[i] },
                Style = (Style)FindResource(primary ? "PillAccent" : "Pill"),
                Margin = new Thickness(10, 0, 0, 0),
                Height = 40, MinWidth = 110
            };
            b.Click += (_, _) => CloseDialog(idx);
            DlgButtons.Children.Add(b);
        }
        Overlay.Visibility = Visibility.Visible;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Overlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        DlgScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        DlgScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        return _dlg.Task;
    }

    void CloseDialog(int result)
    {
        Overlay.Visibility = Visibility.Collapsed;
        DlgContent.Content = null;
        var d = _dlg; _dlg = null;
        d?.TrySetResult(result);
    }

    // ================================================================ Events

    void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: TabVM t }) ShowTab(t);
    }

    async void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { DataContext: TweakVM vm }) return;
        if (vm.Desired && vm.Def.OneWay && vm.Current != true)
        {
            int a = await Ask("\uE74D", vm.Title, vm.Description + "\n\nRemoved apps cannot be brought back with the switch, only through the Microsoft Store. Select anyway?", null, "Cancel", "Select");
            if (a != 1) { vm.Desired = false; return; }
        }
        if (!vm.Desired && vm.Def.OneWay && vm.Current == true)
        {
            await Ask("\uE946", vm.Title, "This tool cannot reinstall removed apps. Get them back from the Microsoft Store if needed.", null, "OK");
            vm.Desired = true; return;
        }
        if (vm.Desired && vm.Def.Rating == "risky" && vm.Current != true)
        {
            int a = await Ask("\uE7BA", vm.Title, vm.Description + "\n\nThis change is rated risky. Select anyway?", null, "Cancel", "Select");
            if (a != 1) vm.Desired = false;
        }
    }

    /// A focused, closed dropdown would change its value on scroll. Scroll the page instead.
    void Combo_Wheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ComboBox { IsDropDownOpen: false }) return;
        e.Handled = true;
        Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - e.Delta);
    }

    void Search_Changed(object sender, TextChangedEventArgs e)
    {
        BuildShown();   // searching covers every tab
        if (_tab != null) { PageTitle.Text = SearchBox.Text.Trim().Length > 0 ? "Search results" : _tab.Name; UpdateHeader(); }
    }

    void Sort_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: string s }) { _sort = s; if (IsLoaded) { BuildShown(); Scroller.ScrollToTop(); } }
    }

    async void Scan_Click(object sender, RoutedEventArgs e) => await Scan();

    void Recommended_Click(object sender, RoutedEventArgs e)
    {
        int n = 0;
        var hidden = ShowAdvanced ? new HashSet<TweakVM>() : _tabs.Where(t => t.Def.Id == "advanced").SelectMany(t => t.All).ToHashSet();
        foreach (var vm in _all.Where(v => !hidden.Contains(v) && v.Def.Recommended && !v.IsCheck && !v.IsAction && !v.IsChoice && v.Current != true && !v.Desired
            && !_all.Any(o => v.Def.Siblings.Contains(o.Def.Id) && (o.Current == true || o.Desired))))
        {
            vm.Desired = true; n++;
        }
        if (n == 0)
        {
            ShowMessage(true, "All recommendations are already active");
        }
    }

    void Discard_Click(object sender, RoutedEventArgs e)
    {
        foreach (var vm in _all) vm.ResetToCurrent();
        UpdateBar();
    }

    async void Apply_Click(object sender, RoutedEventArgs e) => await Apply();

    async void RestorePoint_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        await CreateRestorePoint();
    }

    async void Log_Click(object sender, RoutedEventArgs e)
    {
        var lines = _log.Count > 0 ? _log : new List<string>();
        string text;
        try { text = File.Exists(_engine.LogFile) ? string.Join("\n", File.ReadLines(_engine.LogFile).TakeLast(300)) : ""; }
        catch { text = string.Join("\n", lines); }
        var box = new TextBox
        {
            Text = text.Length > 0 ? text : "No entries yet.",
            IsReadOnly = true, Height = 320, TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11.5,
            Foreground = (Brush)FindResource("Text1"), Background = new SolidColorBrush(Color.FromArgb(0x18, 255, 255, 255)),
            BorderThickness = new Thickness(0), Padding = new Thickness(12, 10, 12, 10),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        box.Loaded += (_, _) => box.ScrollToEnd();
        var wrap = new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = box };
        await Ask("\uE9D9", "Log", _engine.LogFile, wrap, "Open folder", "Close") .ContinueWith(t =>
        {
            if (t.Result == 0) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_engine.DataDir}\"") { UseShellExecute = true });
        });
    }

    async void AdminChip_Click(object sender, MouseButtonEventArgs e)
    {
        if (Engine.IsAdmin) return;
        int a = await Ask("\uE7EF", "Restart as admin?", "Then you can apply changes.", null, "Cancel", "Restart");
        if (a == 1)
        {
            var pending = _all.Where(v => v.IsPending).ToList();
            if (pending.Count > 0) File.WriteAllText(PendingFile, JsonSerializer.Serialize(pending.ToDictionary(v => v.Def.Id, v => v.Desired)));
            if (Relaunch(pending.Count > 0 ? "--pending" : null)) Close();
        }
    }

    async void Reboot_Click(object sender, RoutedEventArgs e)
    {
        int a = await Ask("\uE777", "Restart the PC now?", "Save open work first. The restart begins after 5 seconds.", null, "Later", "Restart");
        if (a == 1) Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5") { CreateNoWindow = true, UseShellExecute = false });
    }

    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ================================================================ Helpers

    public static bool Relaunch(string extraArg)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, extraArg ?? "") { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch { return false; }   // UAC declined
    }

    static IEnumerable<T> FindVisualChildren<T>(DependencyObject d) where T : DependencyObject
    {
        if (d == null) yield break;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if (c is T t) yield return t;
            foreach (var x in FindVisualChildren<T>(c)) yield return x;
        }
    }
}




