using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace ViloTweaks;

// ------------------------------------------------------------------ Catalog (tweaks.json)

public class Catalog
{
    public List<TabDef> Tabs { get; set; } = new();
    public List<CategoryDef> Categories { get; set; } = new();
    public Dictionary<string, string> Ratings { get; set; } = new();
    public List<TweakDef> Tweaks { get; set; } = new();

    public static Catalog Load(string file)
    {
        var opt = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };
        return JsonSerializer.Deserialize<Catalog>(File.ReadAllText(file), opt);
    }
}

public class TabDef
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Icon { get; set; }
    public string Subtitle { get; set; }
}

public class CategoryDef
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Icon { get; set; }
    public string Tab { get; set; }
}

public class TweakDef
{
    public string Id { get; set; }
    public string Category { get; set; }
    public string Type { get; set; }          // registry | service | script | check | action
    public string Script { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public string Rating { get; set; } = "info";
    public bool Recommended { get; set; }
    public bool Safe { get; set; }            // part of "Apply Safe": reversible, nothing stops working, security untouched
    public bool DesktopOnly { get; set; }     // left out of "Apply Safe" on PCs with a battery
    public bool Reboot { get; set; }
    public string Applies { get; set; }       // without a restart: "signout" | "nextstart" (programs started from then on) | empty = right away
    public bool RestartExplorer { get; set; }
    public bool OneWay { get; set; }
    public bool Elite { get; set; }           // niche tweak few tools have
    public List<string> Options { get; set; } = new();   // type "choice": ids of the member tweaks
    public List<string> Siblings { get; set; } = new();  // filled at start: other options of the same dropdown
    public string OptionLabel { get; set; }              // label of a member inside its dropdown
    public int Impact { get; set; }           // 0 to 4, signal bars on the card
    public List<RegEntry> Entries { get; set; } = new();
    public List<SvcEntry> Services { get; set; } = new();

    public bool IsCheck => Type == "check";
    public bool IsAction => Type == "action";
    public bool IsChoice => Type == "choice";
}

public class RegEntry
{
    public string Path { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "DWord";
    public JsonElement? Value { get; set; }
    public bool Delete { get; set; }
    public JsonElement? Default { get; set; }
    public string RemoveKeyOnUndo { get; set; }
    public bool AbsentOk { get; set; }        // a missing value means the Windows default, which already is the target
}

public class SvcEntry
{
    public string Name { get; set; }
    public string Default { get; set; } = "Manual";   // Automatic | AutomaticDelayed | Manual | Disabled
}

// ------------------------------------------------------------------ ViewModels

public abstract class Notify : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;
    protected void On([CallerMemberName] string n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    protected void On(params string[] names) { foreach (var n in names) On(n); }
}

public static class Palette
{
    public static readonly SolidColorBrush Green  = Make("#30D158");
    public static readonly SolidColorBrush Yellow = Make("#FFD60A");
    public static readonly SolidColorBrush Orange = Make("#FF9F0A");
    public static readonly SolidColorBrush Red    = Make("#FF453A");
    public static readonly SolidColorBrush Teal   = Make("#FF6AD5");
    public static readonly SolidColorBrush Blue   = Make("#C026FF");
    public static readonly SolidColorBrush Gray   = Make("#8E8E93");
    public static readonly SolidColorBrush Dim    = Make("#48484A");

    public static SolidColorBrush Make(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static SolidColorBrush Tint(SolidColorBrush b, byte alpha)
    {
        var c = b.Color; c.A = alpha;
        var t = new SolidColorBrush(c); t.Freeze(); return t;
    }

    public static SolidColorBrush ForRating(string r) => r switch
    {
        "proven" => Green,
        "situational" => Yellow,
        "risky" => Red,
        "placebo" or "untested" => Gray,
        _ => Teal
    };
}

public class TweakVM : Notify
{
    public TweakDef Def { get; }
    public string RatingLabel { get; }
    public event Action Changed;

    public TweakVM(TweakDef def, string ratingLabel)
    {
        Def = def;
        RatingLabel = ratingLabel;
    }

    public string Title => Def.Title;
    public string Description => Def.Description;
    public bool IsCheck => Def.IsCheck;
    public bool IsAction => Def.IsAction;
    public bool ShowToggle => !Def.IsCheck;
    public bool IsChoice => Def.IsChoice;

    // ---- dropdown (type "choice")
    public List<TweakVM> Members { get; } = new();
    public List<string> OptionLabels { get; private set; } = new();
    public string OffLabel { get; set; } = "Windows default";

    public void AttachMembers(IEnumerable<TweakVM> members)
    {
        Members.AddRange(members);
        OptionLabels = new List<string> { OffLabel };
        OptionLabels.AddRange(Members.Select(m => m.Def.OptionLabel ?? m.Title));
        foreach (var m in Members) m.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Current) or nameof(Desired) or nameof(Detail)) SyncFromMembers();
        };
    }

    void SyncFromMembers()
    {
        var act = Members.FirstOrDefault(m => m.Current == true);
        _current = act != null ? true : Members.Any(m => m.Current == null && !m.Def.IsAction) ? null : false;
        _detail = act?.Detail;
        On(nameof(Current), nameof(StatusText), nameof(DotBrush), nameof(SelectedIndex), nameof(ShowPending), nameof(Detail), nameof(HasDetail));
    }

    bool _syncing;
    public int SelectedIndex
    {
        get
        {
            var want = Members.FirstOrDefault(m => m.IsPending && m.Desired);
            if (want != null) return Members.IndexOf(want) + 1;
            if (Members.Any(m => m.IsPending && !m.Desired)) return 0;
            var act = Members.FirstOrDefault(m => m.Current == true);
            return act == null ? 0 : Members.IndexOf(act) + 1;
        }
        set
        {
            if (_syncing || value < 0 || value == SelectedIndex) return;
            _syncing = true;
            try
            {
                for (int i = 0; i < Members.Count; i++)
                {
                    var m = Members[i];
                    if (value == i + 1) { if (m.Current != true) m.Desired = true; else m.ResetToCurrent(); }
                    else if (value == 0) m.Desired = false;
                    else m.ResetToCurrent();   // switching: the new option replaces the old one by itself
                }
            }
            finally { _syncing = false; }
            On(nameof(SelectedIndex), nameof(ShowPending));
            Changed?.Invoke();
        }
    }

    public bool ShowPending => IsChoice ? Members.Any(m => m.IsPending) : IsPending;
    public bool Reboot => IsChoice ? Members.Any(m => m.Def.Reboot) : Def.Reboot;
    public bool SignOut => !Reboot && Def.Applies == "signout";
    public string AppliesLabel => IsAction ? "Runs once" : Reboot ? "↻ Restart needed" : Def.Applies switch { "signout" => "Sign out needed", "nextstart" => "Next program start", _ => "No restart" };
    public string AppliesTip => IsAction ? "Runs once when you press Apply. No restart needed."
        : Reboot ? "Takes effect after the PC has been restarted. The same goes for switching it off."
        : Def.Applies switch
        {
            "signout" => "Takes effect after you sign out of Windows and in again. A restart does the same.",
            "nextstart" => "No restart needed. Games and programs use it from the next time they are started.",
            _ => "Takes effect as soon as you press Apply."
        };
    public SolidColorBrush AppliesBrush => Reboot && !IsAction ? Palette.Orange : Palette.Gray;
    /// Title for lists in dialogs, with a note if it needs more than Apply.
    public string TitleWithNote => Title + (IsAction ? "" : Reboot ? "  (restart)" : SignOut ? "  (sign out)" : "");
    public bool Elite => Def.Elite;
    public SolidColorBrush RatingBrush => Palette.ForRating(Def.Rating);
    public SolidColorBrush RatingBack => Palette.Tint(Palette.ForRating(Def.Rating), 0x2E);

    static readonly SolidColorBrush BarOff = Palette.Make("#2EFFFFFF");
    static readonly SolidColorBrush[] BarOn = { Palette.Make("#C026FF"), Palette.Make("#D62BD0"), Palette.Make("#EA2DA6"), Palette.Make("#FF2E88") };
    SolidColorBrush Bar(int n) => Def.Impact >= n ? BarOn[n - 1] : BarOff;
    public SolidColorBrush Bar1 => Bar(1);
    public SolidColorBrush Bar2 => Bar(2);
    public SolidColorBrush Bar3 => Bar(3);
    public SolidColorBrush Bar4 => Bar(4);
    public string ImpactLabel => Def.Impact switch
    {
        >= 4 => "Very high",
        3 => "High",
        2 => "Medium",
        1 => "Low",
        _ => Def.Rating switch { "placebo" => "No effect", "untested" => "Effect not measured", _ => "No FPS effect" }
    };
    public bool HasImpact => Def.Impact > 0;
    public string RatingTip => Def.Rating switch
    {
        "proven" => "Proven: the effect is documented or measured",
        "situational" => "Situational: helps on some PCs or in some games",
        "risky" => "Risky: turns something off that you may miss",
        "placebo" => "Placebo: no measurable effect",
        "untested" => "Not tested yet: the settings are checked, the effect on this kind of CPU has not been measured",
        _ => "Info: comfort or tidiness, no effect on FPS"
    };
    public string ImpactTip => "Impact on performance and input: " + ImpactLabel;

    bool? _current;
    /// <summary>Is the tweak active right now? null = unknown.</summary>
    public bool? Current
    {
        get => _current;
        set { _current = value; On(nameof(Current), nameof(StatusText), nameof(DotBrush), nameof(IsPending), nameof(ShowPending), nameof(CheckBrush), nameof(CheckBack), nameof(CheckText)); }
    }

    bool _desired;
    public bool Desired
    {
        get => _desired;
        set
        {
            if (_desired == value) return;
            _desired = value; Touched = true;
            On(nameof(Desired), nameof(IsPending), nameof(ShowPending));
            Changed?.Invoke();
        }
    }

    public bool Touched { get; private set; }

    /// <summary>Sets the switch back to the measured state.</summary>
    public void ResetToCurrent()
    {
        _desired = !IsAction && (Current ?? false);
        Touched = false;
        On(nameof(Desired), nameof(IsPending), nameof(ShowPending));
    }

    public void SetDesiredQuiet(bool v)
    {
        _desired = v; Touched = true;
        On(nameof(Desired), nameof(IsPending));
    }

    public bool IsPending
    {
        get
        {
            if (IsCheck || IsChoice) return false;
            if (IsAction) return Desired;
            if (Current == null) return Touched;
            return Desired != Current.Value;
        }
    }

    bool _busy;
    public bool Busy { get => _busy; set { _busy = value; On(); } }

    string _detail;
    public string Detail { get => _detail; set { _detail = value; On(nameof(Detail), nameof(HasDetail)); } }
    public bool HasDetail => !string.IsNullOrWhiteSpace(_detail);

    string _error;
    public string Error { get => _error; set { _error = value; On(nameof(Error), nameof(HasError)); } }
    public bool HasError => !string.IsNullOrWhiteSpace(_error);

    bool _visible = true;
    public bool Visible { get => _visible; set { _visible = value; On(); } }

    public string StatusText
    {
        get
        {
            if (IsAction) return "";
            if (IsCheck) return "";
            return Current switch { true => "Active", false => "Off", _ => "Unknown" };
        }
    }

    public SolidColorBrush DotBrush
    {
        get
        {
            if (IsAction) return Palette.Teal;
            if (IsCheck) return Current switch { true => Palette.Green, false => Palette.Orange, _ => Palette.Gray };
            return Current switch { true => Palette.Green, false => Palette.Dim, _ => Palette.Gray };
        }
    }

    // Status pill for checks
    public string CheckText => Current switch { true => "OK", false => "Check", _ => "Manual" };
    public SolidColorBrush CheckBrush => Current switch { true => Palette.Green, false => Palette.Orange, _ => Palette.Teal };
    public SolidColorBrush CheckBack => Palette.Tint(CheckBrush, 0x2E);
}

public class SectionVM : Notify
{
    public CategoryDef Def { get; }
    public List<TweakVM> Items { get; }
    public SectionVM(CategoryDef def, List<TweakVM> items) { Def = def; Items = items; }
    public List<TweakVM> Shown => Items.Where(i => i.Visible).ToList();   // no gaps while searching
    public void RefreshShown() => On(nameof(Shown));
    public string Name => Def.Name;
    public string Icon => Def.Icon;

    bool _visible = true;
    public bool Visible { get => _visible; set { _visible = value; On(); } }

    public string Count
    {
        get
        {
            var t = Items.Where(i => !i.IsAction).ToList();
            if (t.Count == 0) return $"{Items.Count} actions";
            return $"{t.Count(i => i.Current == true)} / {t.Count}";
        }
    }
    public void Refresh() => On(nameof(Count));
}

public class TabVM : Notify
{
    public TabDef Def { get; }
    public List<SectionVM> Sections { get; }
    public TabVM(TabDef def, List<SectionVM> sections) { Def = def; Sections = sections; }

    public string Name => Def.Name;
    public string Icon => Def.Icon;
    public string Subtitle => Def.Subtitle;

    public IEnumerable<TweakVM> All => Sections.SelectMany(s => s.Items);
    IEnumerable<TweakVM> Countable => All.Where(t => !t.IsAction);

    public int Done => Countable.Count(t => t.Current == true);
    public int Total => Countable.Count();
    public int Pending => All.Count(t => t.IsPending);
    public double Fraction => Total == 0 ? 0 : (double)Done / Total;
    public string Badge => Pending > 0 ? $"{Pending}" : Total == 0 ? "" : $"{Done}/{Total}";
    public bool HasPending => Pending > 0;
    public bool HasBadge => Badge.Length > 0;
    public string Summary => Def.Id == "hardware"
        ? $"{Done} of {Total} checks OK"
        : $"{Done} of {Total} active";

    public void Refresh()
    {
        foreach (var s in Sections) s.Refresh();
        On(nameof(Done), nameof(Total), nameof(Pending), nameof(Fraction), nameof(Badge), nameof(HasBadge), nameof(HasPending), nameof(Summary));
    }
}



