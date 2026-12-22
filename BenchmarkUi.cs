using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ViloTweaks;

// Benchmark tab: run a test, history of all runs, comparison with a chosen baseline
public partial class MainWindow
{
    BenchStore _bench;
    BenchStore Bench => _bench ??= Benchmark.Load();
    bool IsBench => _tab?.Def.Id == "benchmark";
    bool BenchAuto => !_settings.GetValueOrDefault("benchInGame") && !_args.Contains("--ingame");   // --ingame: preview images only
    CancellationTokenSource _benchCts, _benchStop;   // cancel and forget, stop and keep the result
    Button _benchStopBtn;
    string _benchStatus, _benchPick;   // text while running or after an error; id of the run that is compared
    TextBlock _benchText;
    string PresentMonExe => System.IO.Path.Combine(_engine.CatalogDir, "tools", "PresentMon", "PresentMon.exe");

    void BenchStatus(string s)
    {
        _benchStatus = s;
        if (_benchText != null) _benchText.Text = s;
        if (_benchStopBtn != null) _benchStopBtn.IsEnabled = Benchmark.CanStop && _benchStop?.IsCancellationRequested == false;
    }

    static string ModeName(string m) => m switch { "on" => "On", "services" => "Services", "extreme" => "Extreme", _ => "Off" };
    List<BenchRun> BenchRuns(bool auto) => Bench.Runs.Where(r => r.Auto == auto).OrderByDescending(r => r.When).ToList();

    BenchRun Baseline(bool auto)
    {
        var id = auto ? Bench.BaselineAuto : Bench.BaselineGame;
        return Bench.Runs.FirstOrDefault(r => r.Id == id && r.Auto == auto);
    }

    static bool Comparable(BenchRun a, BenchRun b) => a.Auto == b.Auto && a.Scene == b.Scene && string.Equals(a.Game, b.Game, StringComparison.OrdinalIgnoreCase);

    TextBlock BText(string text, string brush = "Text1", double size = 13, bool bold = false, Thickness margin = default) =>
        new() { Text = text, FontSize = size, Foreground = (Brush)FindResource(brush), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = margin };

    Button BButton(string text, bool accent, Action click)
    {
        var x = new Button { Style = (Style)FindResource(accent ? "PillAccent" : "Pill"), Margin = new Thickness(8, 0, 0, 0), Content = new TextBlock { Text = text } };
        x.Click += (_, _) => click();
        return x;
    }

    Button BIcon(string glyph, string tip, Brush brush, Action click)
    {
        var x = new Button { Style = (Style)FindResource("Pill"), Width = 32, Height = 30, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), ToolTip = tip, Content = new TextBlock { Text = glyph, Style = (Style)FindResource("Icon"), FontSize = 13, Foreground = brush } };
        x.Click += (_, e) => { e.Handled = true; click(); };
        return x;
    }

    void OpenTab(string id)
    {
        foreach (var rb in FindVisualChildren<RadioButton>(Nav)) if (rb.Tag is TabVM t && t.Def.Id == id) rb.IsChecked = true;
    }

    /// Short card on the dashboard.
    UIElement BenchTeaser()
    {
        var last = Bench.Runs.OrderByDescending(r => r.When).FirstOrDefault();
        var d = new DockPanel { Margin = new Thickness(18, 14, 16, 14) };
        var b = BButton(last == null ? "Run a benchmark" : "Open benchmarks", false, () => OpenTab("benchmark"));
        DockPanel.SetDock(b, Dock.Right); b.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(b);
        string text = "Run the test once before and once after your changes. It takes about 45 seconds and runs by itself.";
        if (last != null)
        {
            text = $"Last run: {last.Name}.  {last.Values["fps"].Value:0} FPS, 1% low {last.Values["low1"].Value:0}";
            var bl = Baseline(last.Auto);
            if (bl != null && bl != last && Comparable(bl, last)) text += $"  ({(last.Values["low1"].Value / bl.Values["low1"].Value - 1) * 100:+0.0;-0.0;0.0} % 1% low compared with \"{bl.Name}\")";
        }
        var t = BText(text, "Text2", 12.5); t.VerticalAlignment = VerticalAlignment.Center; d.Children.Add(t);
        return Wrap(d);
    }

    /// "Find automatically" or one of the running programs. The list is read again each time it is opened.
    UIElement GamePicker(bool running)
    {
        const string Auto = "Find automatically";
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        var label = BText("Game", "Text2", 12.5, false, new Thickness(0, 0, 12, 0)); label.VerticalAlignment = VerticalAlignment.Center;
        var box = new ComboBox { Style = (Style)FindResource("DarkCombo"), MinWidth = 240, IsEnabled = !running, ToolTip = "Pick the game here if it is not found by itself. It has to be running to be in the list." };
        var names = new List<string>();
        bool filling = false;
        void Fill()
        {
            filling = true;
            names.Clear(); box.Items.Clear();
            names.Add(null); box.Items.Add(Auto);
            var list = Benchmark.Programs();
            foreach (var (n, game) in list) { names.Add(n); box.Items.Add(game ? n + "  (game)" : n); }
            if (Bench.Game != null && !list.Any(l => l.Name.Equals(Bench.Game, StringComparison.OrdinalIgnoreCase))) { names.Insert(1, Bench.Game); box.Items.Insert(1, Bench.Game + "  (not running)"); }
            box.SelectedIndex = Math.Max(0, names.FindIndex(n => string.Equals(n, Bench.Game, StringComparison.OrdinalIgnoreCase)));
            filling = false;
        }
        Fill();
        box.PreviewMouseLeftButtonDown += (_, _) => { if (!box.IsDropDownOpen) Fill(); };
        box.SelectionChanged += (_, _) => { if (filling || box.SelectedIndex < 0) return; Bench.Game = names[box.SelectedIndex]; BenchSave(); };
        row.Children.Add(label); row.Children.Add(box);
        return row;
    }

    void BuildBench()
    {
        OverviewPanel.Children.Clear();
        bool running = _benchCts != null, auto = BenchAuto;
        var runs = BenchRuns(auto);
        var basis = Baseline(auto);
        var pick = runs.FirstOrDefault(r => r.Id == _benchPick) ?? runs.FirstOrDefault();

        // ---------------- run
        var sp = new StackPanel { Margin = new Thickness(18, 14, 16, 14) };
        var mode = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-4, 0, 0, 10), IsEnabled = !running };
        void Mode(string text, bool isAuto, string tip)
        {
            var r = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "BenchMode", Content = text, IsChecked = auto == isAuto, ToolTip = new TextBlock { Text = tip, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 } };
            r.Click += (_, _) => { if (BenchAuto == isAuto) return; _settings["benchInGame"] = !isAuto; SaveSettings(); _benchStatus = null; _benchPick = null; BuildBench(); };
            mode.Children.Add(r);
        }
        Mode("Automatic test", true, "A built-in scene that loads the PC like CS2: 64 game ticks per second, a separate render thread, firefights and smokes. Nothing to do, the same every time.");
        Mode("In my game", false, "Measures two minutes of your own game while you play.");
        sp.Children.Add(mode);
        if (!auto) sp.Children.Add(GamePicker(running));
        var top = new DockPanel();
        var btn = running ? BButton("Cancel", false, () => _benchCts?.Cancel()) : BButton("Run benchmark", true, () => _ = RunBenchmark());
        btn.IsEnabled = running || (_dashScanned && !_busy); btn.VerticalAlignment = VerticalAlignment.Center; btn.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(btn, Dock.Right); top.Children.Add(btn);
        _benchStopBtn = null;
        if (running && !auto)
        {
            btn.ToolTip = "Ends the recording without a result"; btn.Margin = new Thickness(8, 0, 0, 0);
            _benchStopBtn = BButton("Stop and save", true, () => { _benchStop?.Cancel(); _benchStopBtn.IsEnabled = false; });
            _benchStopBtn.ToolTip = $"Ends the recording now and keeps the result. Possible after {Benchmark.MinSeconds} seconds of play.";
            ToolTipService.SetShowOnDisabled(_benchStopBtn, true);
            _benchStopBtn.IsEnabled = Benchmark.CanStop; _benchStopBtn.VerticalAlignment = VerticalAlignment.Center; _benchStopBtn.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(_benchStopBtn, Dock.Right); top.Children.Add(_benchStopBtn);
        }
        _benchText = BText(_benchStatus ?? (auto
            ? "Runs full screen for about 45 seconds. Do not touch mouse and keyboard meanwhile. Settings for single games, such as CPU priority, only show up under In my game."
            : "Press Run benchmark, then switch to your game and play. The tool records two minutes of play, or less if you stop it earlier. Menus do not count if the game hides the mouse pointer during play. Use the same map every time."), running ? "Text1" : "Text2", 12.5);
        _benchText.LineHeight = 18; _benchText.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(_benchText); sp.Children.Add(top);
        OverviewPanel.Children.Add(Wrap(sp));
        if (runs.Count == 0) return;

        // ---------------- history
        OverviewPanel.Children.Add(OvHeader("\uE81C", "History", "Click a run to compare it. The star marks the baseline all others are compared with."));
        var list = new StackPanel { Margin = new Thickness(8, 8, 8, 8) };
        list.Children.Add(BenchRow(null, "Run", "FPS", "1% low", "Latency", "Active", null, null, "Text3", null));
        foreach (var r in runs)
        {
            var run = r;
            bool isBase = run == basis, sel = run == pick;
            string lat = run.Values.TryGetValue("delay", out var l) || run.Values.TryGetValue("input", out l) ? $"{l.Value:0.0} ms" : "–";
            string low = $"{run.Values["low1"].Value:0}";
            Brush lowBrush = null;
            if (basis != null && !isBase && Comparable(basis, run))
            {
                low += $"  {(run.Values["low1"].Value / basis.Values["low1"].Value - 1) * 100:+0.0;-0.0;0.0} %";
                lowBrush = Benchmark.Better("low1", basis.Values["low1"], run.Values["low1"], auto) switch { true => Palette.Green, false => Palette.Orange, _ => null };
            }
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            tools.Children.Add(BIcon(isBase ? "\uE735" : "\uE734", isBase ? "This is the baseline" : "Use as baseline", isBase ? Palette.Yellow : Palette.Gray, () => { SetBaseline(run); BenchSave(); BuildBench(); }));
            tools.Children.Add(BIcon("\uE8AC", "Rename", Palette.Gray, () => _ = RenameRun(run)));
            tools.Children.Add(BIcon("\uE74D", "Delete", Palette.Gray, () => _ = DeleteRun(run)));
            string sub = (auto ? "" : $"{run.Game}  ·  {run.Seconds:0} s  ·  ") + $"{run.When:ddd, MMM d, HH:mm}" + (auto && run.Scene != BenchScene.Version ? "  ·  older test version" : "");
            var row = BenchRow(sub, run.Name, $"{run.Values["fps"].Value:0}", low, lat, run.Tweaks == null ? run.Setup : $"{run.Tweaks.Count} tweaks\nGame mode {ModeName(run.Mode)}", tools, lowBrush, "Text1", sel ? Palette.Make("#24C026FF") : Brushes.Transparent);
            row.Cursor = Cursors.Hand;
            row.MouseLeftButtonUp += (_, _) => { _benchPick = run.Id; BuildBench(); };
            list.Children.Add(row);
        }
        OverviewPanel.Children.Add(Wrap(list));

        // ---------------- comparison
        var other = pick == basis ? null : pick;
        var first = basis ?? pick; if (first == other) other = null;
        bool ok = other == null || Comparable(first, other);
        OverviewPanel.Children.Add(OvHeader("\uE9D2", other == null ? "Result" : "Comparison", other == null ? first.Name : $"{other.Name} against {first.Name}"));
        var cmp = new StackPanel { Margin = new Thickness(18, 12, 16, 12) };
        if (!ok)
        {
            var warn = BText(auto ? "The older run was made with a previous version of the test scene, so the numbers cannot be compared. Make a new baseline." : $"These are two different games ({first.Game} and {other.Game}), so the numbers cannot be compared.", "Text1", 12.5, false, new Thickness(0, 0, 0, 8));
            warn.Foreground = Palette.Orange; cmp.Children.Add(warn);
        }
        cmp.Children.Add(BenchTable(first, other, ok, auto));
        if (!auto && (!first.Values.ContainsKey("screen") || (other != null && !other.Values.ContainsKey("screen"))))
            cmp.Children.Add(BText("Latency could not be measured in every recording. Fullscreen works best.", "Text3", 12, false, new Thickness(0, 6, 0, 0)));
        OverviewPanel.Children.Add(Wrap(cmp));

        // ---------------- who needs how long
        BenchLimit(other ?? first, other == null ? null : first, ok, auto);

        // ---------------- tweaks
        OverviewPanel.Children.Add(OvHeader("\uE9D5", "Active tweaks", other == null ? "What was on during this run" : "What was different between the two runs"));
        var tw = new StackPanel { Margin = new Thickness(18, 12, 16, 14) };
        if (other != null)
        {
            var diff = BenchDiff(first, other);
            if (diff == null) tw.Children.Add(BText("One of the runs is from an older version that did not save the active tweaks.", "Text2", 12.5));
            else if (diff.Count == 0) tw.Children.Add(BText("Nothing. The same tweaks, game mode, driver and Windows version, so any difference is normal variation.", "Text2", 12.5));
            else foreach (var (text, good) in diff)
            {
                var t = BText(text, "Text1", 13, false, new Thickness(0, 2, 0, 2));
                t.Foreground = good switch { true => Palette.Green, false => Palette.Orange, _ => (Brush)FindResource("Text2") };
                tw.Children.Add(t);
            }
        }
        var show = new WrapPanel { Margin = new Thickness(-8, other == null ? 0 : 10, 0, 0) };
        foreach (var r in new[] { first, other }.Where(r => r?.Tweaks != null))
        {
            var run = r;
            show.Children.Add(BButton($"Show all {run.Tweaks.Count} of {run.Name}", false, () => _ = ShowTweaks(run)));
        }
        if (show.Children.Count > 0) tw.Children.Add(show);
        else if (other == null) tw.Children.Add(BText("Not saved, this run is from an older version.", "Text2", 12.5));
        OverviewPanel.Children.Add(Wrap(tw));
    }

    /// Bars for processor and graphics card against the time of a whole frame, and a sentence about what sets the pace.
    /// With a baseline, its times are shown as a thin bar below, together with the change.
    void BenchLimit(BenchRun run, BenchRun basis, bool comparable, bool auto)
    {
        int? limit = Benchmark.Limit(run);
        bool old = basis != null && comparable && Benchmark.Limit(basis) == null;
        if (!comparable || old) basis = null;
        OverviewPanel.Children.Add(OvHeader("\uE9F5", "What limits the FPS", "Time per frame, " + (basis == null || limit == null ? run.Name : $"{run.Name} against {basis.Name}")));
        var sp = new StackPanel { Margin = new Thickness(18, 12, 16, 14) };
        double ft = run.Values["ft"].Value;
        if (limit == null)
        {
            sp.Children.Add(BText(run.Values.ContainsKey("cpu") ? "Windows did not report the time of the graphics card for this recording. Fullscreen works best." : "Not measured in this run. Run the benchmark again to see it.", "Text2", 12.5));
            OverviewPanel.Children.Add(Wrap(sp)); return;
        }
        double gpu = run.Values["gpu"].Value;
        string pace = limit switch
        {
            2 => $"The graphics card sets the pace. It works {gpu:0.00} of {ft:0.00} ms per frame. Lower resolution or graphics settings bring more FPS, CPU tweaks hardly do.",
            1 => $"The CPU sets the pace, but the graphics card is close behind with {gpu:0.00} of {ft:0.00} ms per frame.",
            _ => $"The CPU sets the pace. The graphics card only works {gpu:0.00} of {ft:0.00} ms per frame and waits the rest of the time. This is where CPU and Windows tweaks help."
        };
        sp.Children.Add(BText(pace, "Text1", 13, true, new Thickness(0, 0, 0, 10)));
        var rows = new[] { ("main", "Game thread (CPU)"), ("render", "Render thread (CPU)"), ("cpu", "CPU"), ("gpu", "Graphics card (GPU)"), ("ft", "Whole frame") }.Where(r => run.Values.ContainsKey(r.Item1)).ToList();
        double max = rows.Max(r => Math.Max(run.Values[r.Item1].Value, basis != null && basis.Values.TryGetValue(r.Item1, out var o) ? o.Value : 0));
        Grid Bar(double v, double height, Brush fill)
        {
            double part = Math.Clamp(v / max, 0.004, 1);
            var track = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Center };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) }); track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - part, GridUnitType.Star) });
            var back = new Border { Background = Palette.Make("#18FFFFFF"), CornerRadius = new CornerRadius(height / 2) }; Grid.SetColumnSpan(back, 2);
            track.Children.Add(back); track.Children.Add(new Border { CornerRadius = new CornerRadius(height / 2), Background = fill });
            return track;
        }
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foreach (var (key, name) in rows)
        {
            int row = g.RowDefinitions.Count; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            void Add(int c, FrameworkElement e) { e.VerticalAlignment = VerticalAlignment.Center; Grid.SetRow(e, row); Grid.SetColumn(e, c); g.Children.Add(e); }
            var now = run.Values[key]; BenchValue was = null; basis?.Values.TryGetValue(key, out was);
            var label = BText(name, "Text2", 12.5, false, new Thickness(0, was == null ? 3 : 6, 0, was == null ? 3 : 6));
            label.ToolTip = new TextBlock { Text = Benchmark.Rows.First(r => r.Key == key).Tip, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
            Add(0, label);
            var bars = new StackPanel();
            bars.Children.Add(Bar(now.Value, 8, key == "ft" ? Palette.Gray : key == "gpu" ? Palette.Make("#FF3D9A") : Palette.Make("#C026FF")));
            if (was != null) { var o = Bar(was.Value, 4, Palette.Make("#70FFFFFF")); o.Margin = new Thickness(0, 3, 0, 0); o.ToolTip = $"{basis.Name}: {was.Value:0.00} ms"; bars.Children.Add(o); }
            Add(1, bars);
            var val = BText(was == null ? $"{now.Value:0.00} ms" : $"{was.Value:0.00} → {now.Value:0.00} ms", "Text1", 13, true, new Thickness(16, 0, 0, 0)); val.HorizontalAlignment = HorizontalAlignment.Right; Add(2, val);
            if (was == null) continue;
            bool? better = Benchmark.Better(key, was, now, auto); double pct = was.Value > 0 ? (now.Value / was.Value - 1) * 100 : 0;
            var ch = BText(better == null ? $"{pct:+0.0;-0.0;0.0} %, no clear change" : $"{pct:+0.0;-0.0} %, {(better == true ? "faster" : "slower")}", "Text3", 12.5, better != null, new Thickness(16, 0, 0, 0));
            if (better != null) ch.Foreground = better == true ? Palette.Green : Palette.Orange;
            Add(3, ch);
        }
        sp.Children.Add(g);
        sp.Children.Add(BText((basis != null ? $"The thin gray bars are {basis.Name}. " : "") + "CPU and graphics card work at the same time on different frames, so the times do not add up. The longest one decides." + (auto ? "" : " An FPS limit or V-Sync makes the frame longer without being a real limit of the PC."), "Text3", 12, false, new Thickness(0, 8, 0, 0)));
        if (old) sp.Children.Add(BText("The baseline has no such times yet. Mark a new run with the star to compare them.", "Text2", 12, false, new Thickness(0, 6, 0, 0)));
        OverviewPanel.Children.Add(Wrap(sp));
    }
    Border BenchRow(string sub, string name, string fps, string low, string lat, string active, UIElement tools, Brush lowBrush, string brush, Brush back)
    {
        var g = new Grid();
        foreach (var w in new[] { 2.6, 0.7, 1.3, 0.9, 1.4 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        bool head = back == null;
        void Add(int c, UIElement e) { Grid.SetColumn(e, c); g.Children.Add(e); }
        var n = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        n.Children.Add(BText(name, brush, head ? 12 : 13, !head));
        if (sub != null) n.Children.Add(BText(sub, "Text3", 11.5));
        Add(0, n);
        int i = 1;
        foreach (var s in new[] { fps, low, lat, active })
        {
            var t = BText(s ?? "", i == 4 && !head ? "Text2" : brush, head || i == 4 ? 12 : 13, !head && i < 4, new Thickness(8, 0, 0, 0));
            t.VerticalAlignment = VerticalAlignment.Center;
            if (i == 2 && lowBrush != null) t.Foreground = lowBrush;
            Add(i++, t);
        }
        if (tools != null) Add(5, tools);
        return new Border { Child = g, Background = back ?? Brushes.Transparent, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, head ? 2 : 7, 8, head ? 4 : 7) };
    }

    Grid BenchTable(BenchRun a, BenchRun b, bool comparable, bool auto)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
        for (int i = 0; i < 3; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
        void Cell(int row, int c, string text, string brush, bool bold = false, string tip = null, Brush color = null)
        {
            while (g.RowDefinitions.Count <= row) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var t = BText(text, brush, 13, bold, new Thickness(0, 4, 8, 4));
            if (color != null) t.Foreground = color;
            if (tip != null) t.ToolTip = new TextBlock { Text = tip, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 };
            Grid.SetRow(t, row); Grid.SetColumn(t, c); g.Children.Add(t);
        }
        Cell(0, 1, a.Name, "Text3");
        if (b != null) { Cell(0, 2, b.Name, "Text3"); Cell(0, 3, comparable ? "Change" : "", "Text3"); }
        int n = 1;
        foreach (var r in Benchmark.Rows.Where(x => !Benchmark.TimeKeys.Contains(x.Key)))
        {
            a.Values.TryGetValue(r.Key, out var va);
            BenchValue vb = null; b?.Values.TryGetValue(r.Key, out vb);
            if (va == null && vb == null) continue;
            string F(BenchValue v) => v == null ? "–" : r.Unit == "ms" ? $"{v.Value:0.00} ms" : $"{v.Value:0}";
            Cell(n, 0, r.Name, "Text2", false, r.Tip);
            Cell(n, 1, F(va), "Text1", true);
            if (b != null) Cell(n, 2, F(vb), "Text1", true);
            if (comparable && va != null && vb != null)
            {
                bool? better = Benchmark.Better(r.Key, va, vb, auto);
                double pct = (vb.Value / va.Value - 1) * 100;
                Cell(n, 3, better == null ? $"{pct:+0.0;-0.0;0.0} %, no clear change" : $"{pct:+0.0;-0.0} %, {(better == true ? "better" : "worse")}", "Text3", better != null, null, better switch { true => Palette.Green, false => Palette.Orange, _ => null });
            }
            n++;
        }
        return g;
    }

    /// null: one of the runs has no list. good: true = switched on, false = switched off, null = something else.
    static List<(string Text, bool? Good)> BenchDiff(BenchRun a, BenchRun b)
    {
        if (a.Tweaks == null || b.Tweaks == null) return null;
        var d = new List<(string, bool?)>();
        d.AddRange(b.Tweaks.Where(t => !a.Tweaks.ContainsKey(t.Key)).OrderBy(t => t.Value).Select(t => ("+  " + t.Value, (bool?)true)));
        d.AddRange(a.Tweaks.Where(t => !b.Tweaks.ContainsKey(t.Key)).OrderBy(t => t.Value).Select(t => ("–  " + t.Value, (bool?)false)));
        if (a.Mode != b.Mode) d.Add(($"Game mode: {ModeName(a.Mode)} → {ModeName(b.Mode)}", null));
        foreach (var (k, v) in b.Pc) if (a.Pc.TryGetValue(k, out var old) && old != v) d.Add(($"{k}: {old} → {v}", null));
        return d;
    }

    async Task ShowTweaks(BenchRun r)
    {
        var t = BText("• " + string.Join("\n• ", r.Tweaks.Values.OrderBy(x => x)), "Text1", 12.5); t.LineHeight = 19;
        await Ask("\uE9D5", $"{r.Tweaks.Count} active tweaks", $"{r.Name}  ·  Game mode {ModeName(r.Mode)}", new ScrollViewer { Content = t, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Close");
    }

    void SetBaseline(BenchRun r) { if (r.Auto) Bench.BaselineAuto = r.Id; else Bench.BaselineGame = r.Id; }

    void BenchSave()
    {
        try { Benchmark.Save(Bench); }
        catch (Exception ex) { _benchStatus = "The history could not be saved: " + ex.Message; _engine.Write("ERROR   benchmark history: " + ex.Message); }
    }

    async Task RenameRun(BenchRun r)
    {
        var box = new TextBox { Style = (Style)FindResource("Search"), Text = r.Name, MaxLength = 60 };
        box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        if (await Ask("\uE8AC", "Rename run", "For example what you changed before this run.", box, "Cancel", "Save") != 1 || box.Text.Trim().Length == 0) return;
        r.Name = box.Text.Trim(); BenchSave();
        if (IsBench) BuildBench();
    }

    async Task DeleteRun(BenchRun r)
    {
        if (await Ask("\uE74D", "Delete this run?", $"{r.Name} is removed from the history. This cannot be undone.", null, "Cancel", "Delete") != 1) return;
        Bench.Runs.Remove(r); BenchSave();
        if (IsBench) BuildBench();
    }

    async Task RunBenchmark()
    {
        if (_benchCts != null) return;
        bool auto = BenchAuto;
        if (!auto && !File.Exists(PresentMonExe)) { await Ask("\uE7BA", "Benchmark", "PresentMon.exe is missing in the catalog folder. Unzip the complete ZIP file again.", null, "OK"); return; }
        _benchCts = new CancellationTokenSource(); _benchStop = new CancellationTokenSource();
        BenchStatus(auto ? "The test starts in a moment." : "Looking for the game …");
        if (IsBench) BuildBench();
        try
        {
            var run = auto ? await Benchmark.RunScene(BenchStatus, _benchCts.Token) : await Benchmark.Record(PresentMonExe, BenchStatus, _benchCts.Token, picked: Bench.Game, note: n => _engine.Write("CHECK   benchmark: " + n), stop: _benchStop.Token);
            run.Auto = auto;
            run.Name = run.When.ToString("dddd, HH:mm");
            run.Tweaks = _all.Where(v => !v.IsCheck && !v.IsAction && !v.IsChoice && v.Current == true).GroupBy(v => v.Def.Id).ToDictionary(g => g.Key, g => g.First().Title);
            run.Mode = _game.Current.Mode;
            foreach (var (label, key) in new[] { ("Graphics driver", "gpu2"), ("Windows", "win2"), ("Power plan", "plan"), ("BIOS", "bios") })
                if (_pc != null && _pc.TryGetValue(key, out var v) && v.Length > 0) run.Pc[label] = v;
            Bench.Runs.Add(run);
            var basis = Baseline(auto);
            if (basis == null || (auto && basis.Scene != run.Scene)) SetBaseline(run);   // first run, or the test itself has changed
            _benchPick = run.Id; _benchStatus = null;
            BenchSave();
            _engine.Write($"OK      benchmark: {run.Game}, {run.Frames} frames, {run.Values["fps"].Value:0} fps, 1% low {run.Values["low1"].Value:0}");
        }
        catch (OperationCanceledException) { _benchStatus = null; }
        catch (Exception ex) { _benchStatus = ex.Message; _engine.Write("ERROR   benchmark: " + ex.Message); }
        finally { _benchCts = null; }
        if (IsBench) BuildBench(); else if (IsDashboard) BuildDashboard();
    }
}