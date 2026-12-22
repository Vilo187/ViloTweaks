using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace ViloTweaks;

// Start page: overall status, "Apply Safe" and the most important facts about the PC
public partial class MainWindow
{
    bool IsDashboard => _tab?.Def.Id == "dashboard";
    bool IsPage => IsOverview || IsDashboard || IsBench;   // built in code, no tweak cards

    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus { public byte Ac, BatteryFlag, Percent, Saver; public int Life, FullLife; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);

    /// A battery means laptop: tweaks that keep the PC awake are left out there.
    static readonly bool HasBattery = !GetSystemPowerStatus(out var ps) || (ps.BatteryFlag & 128) == 0;

    /// Current state per safe tweak. A dropdown counts as done when any of its options is set, so a user's own choice is never replaced.
    List<(TweakVM Vm, bool Done)> SafeTweaks() => _all
        .Where(v => v.Def.Safe && !(v.Def.DesktopOnly && HasBattery) && v.Current != null)
        .Select(v => (v, v.Current == true || _all.Any(o => v.Def.Siblings.Contains(o.Def.Id) && o.Current == true)))
        .ToList();

    Dictionary<string, string> _pc;

    async Task LoadPcInfo()
    {
        var d = new Dictionary<string, string>();
        try
        {
            var r = await _engine.RunPowerShell(await File.ReadAllTextAsync(Path.Combine(_engine.CatalogDir, "scripts", "pc-info.ps1")), 40_000);
            foreach (var line in r.Out.Split('\n'))
            {
                int i = line.IndexOf('=');
                if (i > 0) d[line[..i].Trim().TrimStart('\uFEFF')] = line[(i + 1)..].Trim();
            }
        }
        catch (Exception ex) { _engine.Write("ERROR   PC info: " + ex.Message); }
        _pc = d;
        if (IsDashboard) BuildDashboard();
    }

    bool _dashScanned;   // false until the first check is finished

    void BuildDashboard()
    {
        OverviewPanel.Children.Clear();
        var safe = SafeTweaks();
        int done = safe.Count(s => s.Done), open = safe.Count - done;
        bool ready = _dashScanned && !_busy;

        // ---------------- status and button
        var hero = new Grid { Margin = new Thickness(22, 18, 22, 18) };
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hero.ColumnDefinitions.Add(new ColumnDefinition());
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hero.Children.Add(DashRing(ready && safe.Count > 0 ? (double)done / safe.Count : 0, ready ? $"{done}/{safe.Count}" : "…"));

        var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 20, 0) };
        txt.Children.Add(new TextBlock
        {
            Text = !ready ? "Checking your PC …" : open == 0 ? "All safe tweaks are active" : open == 1 ? "1 safe tweak is still off" : $"{open} safe tweaks are still off",
            FontSize = 19, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap
        });
        txt.Children.Add(new TextBlock
        {
            Text = "Apply Safe turns on settings that suit almost every gaming PC. All of them can be switched off again. Security, installed apps and your network connection are not touched."
                + (HasBattery ? " This PC has a battery, so tweaks that keep it awake are left out." : ""),
            FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text2"), Margin = new Thickness(0, 5, 0, 0)
        });
        Grid.SetColumn(txt, 1); hero.Children.Add(txt);

        var btn = new Button
        {
            Style = (Style)FindResource("PillAccent"), Height = 46, Padding = new Thickness(26, 0, 26, 0), VerticalAlignment = VerticalAlignment.Center, IsEnabled = ready && open > 0,
            Content = new TextBlock { Text = "Apply Safe", FontSize = 15, VerticalAlignment = VerticalAlignment.Center }
        };
        btn.Click += async (_, _) => await ApplySafe();
        Grid.SetColumn(btn, 2); hero.Children.Add(btn);
        OverviewPanel.Children.Add(Wrap(hero));

        if (ready) AddDriftCard();

        // ---------------- totals
        var rec = _all.Where(v => v.Def.Recommended && !v.IsCheck && !v.IsAction && !v.IsChoice && v.Current != null).ToList();
        var checks = _all.Where(v => v.IsCheck && _catalog.Categories.Any(c => c.Id == v.Def.Category && c.Tab == "hardware")).ToList();
        int recOn = rec.Count(v => v.Current == true || _all.Any(o => v.Def.Siblings.Contains(o.Def.Id) && o.Current == true));
        var totals = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 4, -4, 0) };
        totals.Children.Add(DashTile("Recommended tweaks", ready ? $"{recOn} of {rec.Count} active" : "…", "Safe ones plus those you should read first", null));
        totals.Children.Add(DashTile("Hardware checks", ready ? $"{checks.Count(c => c.Current == true)} of {checks.Count} OK" : "…",
            ready && checks.Any(c => c.Current == null) ? $"{checks.Count(c => c.Current == null)} cannot be read automatically" : "", null));
        totals.Children.Add(DashTile("Game mode", _game.Current.Mode switch { "on" => "On", "services" => "Services", "extreme" => "Extreme", _ => "Off" }, "Switch at the top right", null));
        OverviewPanel.Children.Add(totals);

        // ---------------- benchmark
        OverviewPanel.Children.Add(OvHeader("\uE9D9", "Benchmark", "Compare frametimes and latency before and after the tweaks"));
        OverviewPanel.Children.Add(BenchTeaser());

        // ---------------- hints
        var bad = checks.Where(c => c.Current == false).OrderByDescending(c => c.Def.Impact).ToList();
        if (ready && bad.Count > 0)
        {
            OverviewPanel.Children.Add(OvHeader("\uE7BA", "Worth a look", "Found by the hardware checks. The tool cannot change these for you."));
            var card = OvCard();
            foreach (var c in bad)
            {
                var sp = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
                sp.Children.Add(new TextBlock { Text = c.Title + (c.HasDetail ? ":  " + c.Detail : ""), FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Foreground = Palette.Orange });
                sp.Children.Add(new TextBlock { Text = c.Description, FontSize = 12.5, LineHeight = 18, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text2"), Margin = new Thickness(0, 2, 0, 0) });
                card.Children.Add(sp);
            }
            OverviewPanel.Children.Add(Wrap(card));
        }

        // ---------------- PC
        OverviewPanel.Children.Add(OvHeader("\uE950", "Your PC", "Green is fine, orange is worth a look, no dot means information only"));
        string P(string k) => _pc == null ? "…" : _pc.TryGetValue(k, out var v) && v.Length > 0 ? v : "Unknown";
        string D(string id, string none = "Unknown") => !ready ? "…" : _all.FirstOrDefault(v => v.Def.Id == id)?.Detail ?? none;
        bool? Ok(params string[] ids)
        {
            if (!ready) return null;
            var st = ids.Select(id => _all.FirstOrDefault(v => v.Def.Id == id)?.Current).Where(c => c != null).ToList();
            return st.Count == 0 ? null : st.All(c => c == true);
        }
        var g = new UniformGrid { Columns = 3, Margin = new Thickness(-4, 0, -4, 0) };
        g.Children.Add(DashTile("Processor", P("cpu"), P("cpu2"), null));
        g.Children.Add(DashTile("Graphics card", P("gpu"), P("gpu2"), null));
        g.Children.Add(DashTile("Resizable BAR and PCIe", !ready ? "…" : Ok("check-rebar") switch { true => "Resizable BAR on", false => "Resizable BAR off", _ => "Unknown" }, D("check-pcie", ""), Ok("check-rebar", "check-pcie")));
        g.Children.Add(DashTile("Memory", D("check-expo"), D("check-dualchannel", ""), Ok("check-expo", "check-dualchannel")));
        g.Children.Add(DashTile("Mainboard and BIOS", P("board"), P("bios"), Ok("check-bios")));
        g.Children.Add(DashTile("Monitor", D("check-refresh"), "Main monitor", Ok("check-refresh")));
        g.Children.Add(DashTile("Mouse and keyboard", D("check-usb").Replace(" · ", "\n"), "", Ok("check-usb")));
        g.Children.Add(DashTile("Windows drive", D("check-ssd"), "", Ok("check-ssd")));
        g.Children.Add(DashTile("Network cable", D("check-link-speed", "No cable connected"), "", Ok("check-link-speed")));
        g.Children.Add(DashTile("Windows", P("win"), P("win2"), null));
        g.Children.Add(DashTile("Security", P("secureboot"), P("vbs"), null));
        g.Children.Add(DashTile("Power plan", P("plan"), HasBattery ? "Laptop or battery backup" : "Desktop PC", null));
        OverviewPanel.Children.Add(g);

        // ---------------- list
        OverviewPanel.Children.Add(OvHeader("\uE73E", "What Apply Safe turns on", "Point at an entry to see what it does"));
        var lc = new UniformGrid { Columns = 2, Margin = new Thickness(18, 12, 16, 12) };
        foreach (var (vm, isDone) in safe.OrderBy(s => s.Done).ThenBy(s => s.Vm.Title))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4), Background = Brushes.Transparent, ToolTip = new TextBlock { Text = vm.Description, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 } };
            row.Children.Add(new TextBlock { Text = isDone ? "\uE73E" : "\uEA3A", Style = (Style)FindResource("Icon"), FontSize = 12, Foreground = isDone ? Palette.Green : Palette.Gray, Margin = new Thickness(0, 0, 10, 0) });
            row.Children.Add(new TextBlock { Text = (_all.FirstOrDefault(o => o.Current == true && vm.Def.Siblings.Contains(o.Def.Id)) ?? vm).Title, FontSize = 13, Foreground = (Brush)FindResource(isDone ? "Text2" : "Text1") });
            lc.Children.Add(row);
        }
        OverviewPanel.Children.Add(Wrap(lc));
    }

    UIElement DashTile(string label, string value, string sub, bool? ok)
    {
        var sp = new StackPanel { Margin = new Thickness(16, 12, 14, 12) };
        var h = new StackPanel { Orientation = Orientation.Horizontal };
        if (ok != null) h.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = ok == true ? Palette.Green : Palette.Orange, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center });
        h.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Foreground = (Brush)FindResource("Text3") });
        sp.Children.Add(h);
        sp.Children.Add(new TextBlock { Text = value, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        if (!string.IsNullOrWhiteSpace(sub)) sp.Children.Add(new TextBlock { Text = sub, FontSize = 12, Foreground = (Brush)FindResource("Text2"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        return new Border { Style = (Style)FindResource("Card"), Child = sp, Margin = new Thickness(4) };
    }

    UIElement DashRing(double f, string text)
    {
        const double size = 104, r = 46, c = size / 2;
        var g = new Grid { Width = size, Height = size };
        g.Children.Add(new Ellipse { Width = 2 * r, Height = 2 * r, Stroke = Palette.Make("#22FFFFFF"), StrokeThickness = 8 });
        var brush = new LinearGradientBrush(Color.FromRgb(0xC0, 0x26, 0xFF), Color.FromRgb(0xFF, 0x2E, 0x88), 45);
        if (f >= 0.999) g.Children.Add(new Ellipse { Width = 2 * r, Height = 2 * r, Stroke = brush, StrokeThickness = 8 });
        else if (f > 0)
        {
            double rr = r - 4, a = f * 2 * Math.PI;
            var fig = new PathFigure { StartPoint = new Point(c, c - rr) };
            fig.Segments.Add(new ArcSegment(new Point(c + rr * Math.Sin(a), c - rr * Math.Cos(a)), new Size(rr, rr), 0, f > 0.5, SweepDirection.Clockwise, true));
            g.Children.Add(new System.Windows.Shapes.Path { Data = new PathGeometry(new[] { fig }), Stroke = brush, StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        }
        g.Children.Add(new TextBlock { Text = text, FontSize = 21, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        return g;
    }

    async Task ApplySafe()
    {
        if (_busy) return;
        var todo = SafeTweaks().Where(s => !s.Done).Select(s => s.Vm).ToList();
        if (todo.Count == 0) { ShowMessage(true, "All safe tweaks are already active"); return; }

        if (!Engine.IsAdmin)
        {
            int r = await Ask("\uE7EF", "Admin rights needed", "Changing Windows settings needs admin rights. The tool restarts and then continues here.", null, "Cancel", "Restart as admin");
            if (r == 1 && Relaunch("--apply-safe")) { _closeOk = true; Close(); }
            return;
        }

        var list = new TextBlock
        {
            Text = "• " + string.Join("\n• ", todo.Select(t => t.TitleWithNote)), FontSize = 12.5, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text1")
        };
        int a = await Ask("\uE73E", todo.Count == 1 ? "Turn on 1 safe tweak?" : $"Turn on {todo.Count} safe tweaks?",
            "A Windows restore point is created first. Afterwards you can undo everything with Revert all at the bottom left.",
            new ScrollViewer { Content = list, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Cancel", "Apply Safe");
        if (a != 1) return;

        if (!_restorePointMade && !await CreateRestorePoint())
        {
            int c = await Ask("\uE7BA", "Continue without a restore point?", "Windows could not create one. The tool still saves every old value, so Revert all keeps working.", null, "Cancel", "Continue");
            if (c != 1) return;
        }
        foreach (var t in todo) t.SetDesiredQuiet(true);
        await Apply(todo);
    }

    bool _restorePointMade;   // in this session
}
