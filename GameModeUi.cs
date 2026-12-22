using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ViloTweaks;

// Game mode switch at the top right, plus the two-column card panel
public partial class MainWindow
{
    GameMode _game;
    bool _gmSync;
    bool _closeOk;

    void InitGameMode()
    {
        _game = new GameMode(_engine.DataDir, _engine.Write);
        ShowGameMode();
        Closing += async (_, e) =>
        {
            // Without Explorer there is no taskbar, so do not leave the user alone with that by accident
            if (_closeOk || !_game.Current.Shell || GameMode.ShellRunning()) return;
            e.Cancel = true;
            int a = await Ask("\uE7FC", "Extreme game mode is still on",
                "The desktop and taskbar are closed. If you keep it on, press Ctrl+Shift+Esc for Task Manager and run explorer, or restart the PC, to get them back.",
                null, "Cancel", "Keep on", "Turn off and close");
            if (a == 0) return;
            if (a == 2) await SetGameMode("off");
            _closeOk = true; Close();
        };
    }

    void ShowGameMode()
    {
        _gmSync = true;
        string m = _game.Current.Mode;
        GmOff.IsChecked = m == "off"; GmOn.IsChecked = m == "on"; GmServices.IsChecked = m == "services"; GmExtreme.IsChecked = m == "extreme";
        GmIcon.Foreground = m switch { "on" => Palette.Green, "services" => Palette.Orange, "extreme" => Palette.Red, _ => (Brush)FindResource("Text3") };
        GmBox.BorderBrush = m switch { "on" => Palette.Tint(Palette.Green, 0x90), "services" => Palette.Tint(Palette.Orange, 0x90), "extreme" => Palette.Tint(Palette.Red, 0xB0), _ => (Brush)FindResource("Hairline") };
        _gmSync = false;
        if (IsDashboard) BuildDashboard();
    }

    async void GameMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_gmSync || _game == null || sender is not RadioButton { Tag: string mode } || mode == _game.Current.Mode) return;
        if (_busy) { ShowGameMode(); return; }
        await SetGameMode(mode);
    }

    async Task<bool> AskExtreme(GameMode.Spec spec)
    {
        var plan = await Task.Run(() => GameMode.Plan(spec));
        var list = new TextBlock
        {
            Text = $"Closes: {string.Join(", ", plan.Close)}\n\nStops {plan.Services.Count} services: {string.Join(", ", plan.Services)}",
            FontSize = 12.5, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text1")
        };
        int a = await Ask("\uE7FC", "Turn on Extreme?",
            "Save open work first: browsers and the whole desktop with taskbar are closed. Start games from your launcher and switch windows with Alt+Tab. Off or a restart brings the desktop and all services back. Closed programs have to be opened again by hand.",
            new ScrollViewer { Content = list, MaxHeight = 220, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Cancel", "Turn on");
        return a == 1;
    }

    async Task SetGameMode(string mode)
    {
        if (!Engine.IsAdmin)
        {
            int a = await Ask("\uE7FC", "Game mode needs admin rights", "Services can only be stopped with admin rights. The tool restarts and continues with your choice.", null, "Cancel", "Restart as admin");
            ShowGameMode();
            if (a != 1) return;
            var pending = _all.Where(v => v.IsPending).ToList();
            if (pending.Count > 0) File.WriteAllText(PendingFile, JsonSerializer.Serialize(pending.ToDictionary(v => v.Def.Id, v => v.Desired)));
            if (Relaunch("--gamemode=" + mode + (pending.Count > 0 ? " --pending" : ""))) { _closeOk = true; Close(); }
            return;
        }

        var spec = mode == "off" ? null : GameMode.For(mode);
        if (mode == "extreme" && !await AskExtreme(spec)) { ShowGameMode(); return; }

        SetBusy(true, mode == "off" ? "Restoring services …" : "Starting game mode …", "Nothing is changed permanently.");
        string sum; bool failed = false;
        try
        {
            sum = await Task.Run(() =>
            {
                // Going up adds to the current mode, going down starts clean
                if (_game.Current.Mode != "off" && Array.IndexOf(GameMode.Modes, mode) < Array.IndexOf(GameMode.Modes, _game.Current.Mode))
                {
                    var s = _game.Leave();
                    if (mode == "off") return s;
                }
                return mode == "off" ? "Game mode was not active" : _game.Enter(mode, spec);
            });
        }
        catch (Exception ex) { sum = ex.Message; failed = true; _engine.Write("ERROR   game mode: " + ex.Message); }
        SetBusy(false);
        ShowGameMode();
        UpdateBar();
        ShowMessage(!failed, failed ? "Game mode failed" : mode switch { "on" => "Game mode on", "services" => "Game mode on: Services", "extreme" => "Extreme game mode on", _ => "Game mode off" }, sum);
    }
}

/// <summary>Cards side by side. Every row is only as tall as its tallest card, wide windows get a third column.</summary>
public class CardPanel : Panel
{
    static int Cols(double w) => w >= 1300 ? 3 : 2;

    protected override Size MeasureOverride(Size avail)
    {
        double width = double.IsInfinity(avail.Width) ? 900 : avail.Width;
        int cols = Cols(width); double cw = width / cols, h = 0;
        for (int i = 0; i < InternalChildren.Count; i += cols)
        {
            double row = 0;
            for (int j = i; j < Math.Min(i + cols, InternalChildren.Count); j++)
            {
                InternalChildren[j].Measure(new Size(cw, double.PositiveInfinity));
                row = Math.Max(row, InternalChildren[j].DesiredSize.Height);
            }
            h += row;
        }
        return new Size(width, h);
    }

    protected override Size ArrangeOverride(Size size)
    {
        int cols = Cols(size.Width); double cw = size.Width / cols, y = 0;
        for (int i = 0; i < InternalChildren.Count; i += cols)
        {
            double row = 0; int end = Math.Min(i + cols, InternalChildren.Count);
            for (int j = i; j < end; j++) row = Math.Max(row, InternalChildren[j].DesiredSize.Height);
            for (int j = i; j < end; j++) InternalChildren[j].Arrange(new Rect((j - i) * cw, y, cw, row));
            y += row;
        }
        return size;
    }
}
