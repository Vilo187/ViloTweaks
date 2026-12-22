using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ViloTweaks;

/// Remembers which tweaks were active and notices when something outside the tool, mostly a Windows update, switched them off.
public class Drift
{
    public Dictionary<string, string> Active { get; set; } = new();   // tweak id -> fingerprint of what the tweak does
    public List<string> Reset { get; set; } = new();                  // found switched off, not yet restored or dismissed
    public string Build { get; set; } = "";                           // Windows build at the last check
    public string From { get; set; } = "";                            // builds before and after the update that came with the finding
    public string To { get; set; } = "";
    public DateTime Checked { get; set; }

    /// Compares with the last check. own = the tool itself has just changed something, so nothing counts as reset.
    /// Returns true if Windows was updated since the last check.
    public bool Update(IEnumerable<(string Id, bool? Now, bool Replaced, string Print)> tweaks, string build, bool own)
    {
        bool first = Build == "", updated = !first && Build != build;
        var found = new List<string>();
        foreach (var (id, now, replaced, print) in tweaks)
        {
            if (now == null) continue;                                // could not be read: keep what is known
            if (now == true) { Active[id] = print; Reset.Remove(id); continue; }
            // A changed fingerprint means a new version of the tool defines the tweak differently, nobody switched it off
            if (Active.Remove(id, out var old) && !own && !replaced && old == print && !Reset.Contains(id)) found.Add(id);
            if (replaced) Reset.Remove(id);                           // another option of the same dropdown is in use now
        }
        if (found.Count > 0) { if (Reset.Count == 0 || updated) { From = updated ? Build : ""; To = updated ? build : ""; } Reset.AddRange(found); }
        Build = build; Checked = DateTime.Now;
        return updated;
    }

    public static string WindowsBuild()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        return $"{k?.GetValue("CurrentBuild")}.{k?.GetValue("UBR")}";
    }

    public static string Print(TweakDef t, string catalogDir)
    {
        var s = JsonSerializer.Serialize(new { t.Type, t.Entries, t.Services });
        try { if (t.Script != null) s += File.ReadAllText(Path.Combine(catalogDir, t.Script)); } catch { }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..12];
    }

    public static Drift Load(string file)
    {
        try { if (File.Exists(file)) return JsonSerializer.Deserialize<Drift>(File.ReadAllText(file)) ?? new(); } catch { }
        return new();
    }

    public void Save(string file)
    {
        try { File.WriteAllText(file + ".new", JsonSerializer.Serialize(this)); File.Move(file + ".new", file, true); } catch { }
    }
}

public partial class MainWindow
{
    // Not .json: every .json in this folder counts as the backup of a tweak
    string DriftFile => _args.FirstOrDefault(a => a.StartsWith("--driftfile="))?[12..] ?? Path.Combine(_engine.DataDir, "active.state");
    Drift _drift = new();
    string _driftNote;

    /// Without admin rights some checks answer differently, so only checks as admin are compared.
    void CheckDrift(bool own)
    {
        if (!Engine.IsAdmin && !_args.Any(a => a.StartsWith("--driftfile="))) return;
        _drift = Drift.Load(DriftFile);
        bool updated = _drift.Update(_all.Where(v => !v.IsCheck && !v.IsAction && !v.IsChoice)
            .Select(v => (v.Def.Id, v.Current, _all.Any(o => v.Def.Siblings.Contains(o.Def.Id) && o.Current == true), Drift.Print(v.Def, _engine.CatalogDir))).ToList(), Drift.WindowsBuild(), own);
        _drift.Save(DriftFile);
        int n = DriftList().Count;
        if (own) return;
        _driftNote = n > 0 ? $"{n} {(n == 1 ? "tweak was" : "tweaks were")} switched off" : updated ? "Windows was updated, all your tweaks are still active" : null;
        if (_driftNote == null) return;
        _engine.Write("CHECK   " + _driftNote + (n > 0 ? ": " + string.Join(", ", _drift.Reset) : ""));
        ShowMessage(n == 0, _driftNote, n > 0 ? "See the dashboard to restore them." : "");
    }

    List<TweakVM> DriftList() => _all.Where(v => v.Current == false && _drift.Reset.Contains(v.Def.Id)).ToList();

    void AddDriftCard()
    {
        var list = DriftList();
        if (list.Count == 0) return;
        OverviewPanel.Children.Add(OvHeader("\uE7BA", list.Count == 1 ? "1 tweak was switched off" : $"{list.Count} tweaks were switched off",
            _drift.From != "" ? $"Windows was updated from {_drift.From} to {_drift.To} since the last check" : "They were active at the last check. Another program or you may have changed them."));
        var card = OvCard();
        var names = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (var v in list)
            names.Children.Add(new TextBlock
            {
                Text = "•  " + v.TitleWithNote, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 12, 4), Foreground = (Brush)FindResource("Text1"),
                ToolTip = new TextBlock { Text = v.Description, TextWrapping = TextWrapping.Wrap, MaxWidth = 340 }
            });
        card.Children.Add(names);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 2) };
        var restore = new Button { Style = (Style)FindResource("PillAccent"), Height = 36, Padding = new Thickness(20, 0, 20, 0), IsEnabled = !_busy, Content = list.Count == 1 ? "Restore" : "Restore all", ToolTip = "Turns these tweaks on again" };
        restore.Click += async (_, _) =>
        {
            if (_busy) return;
            var todo = DriftList();
            foreach (var v in todo) v.SetDesiredQuiet(true);
            await Apply(todo);
        };
        var keep = new Button { Style = (Style)FindResource("Pill"), Height = 36, Padding = new Thickness(20, 0, 20, 0), Margin = new Thickness(8, 0, 0, 0), IsEnabled = !_busy, Content = "Leave them off", ToolTip = "Hides this message. You can still turn them on in their tabs." };
        keep.Click += (_, _) => { if (_busy) return; _drift.Reset.Clear(); _drift.Save(DriftFile); BuildDashboard(); };
        row.Children.Add(restore); row.Children.Add(keep);
        card.Children.Add(row);
        OverviewPanel.Children.Add(Wrap(card));
    }
}
