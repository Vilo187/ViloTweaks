namespace ViloTweaks;

/// Which power plan fits the processor. Works from the name, because Windows does not say which half of the chip has the large cache.
public static class CpuKind
{
    public static string Name = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "";

    /// Id of the matching option, null for Threadripper, laptop chips of the AI series and other makers.
    public static string PlanFor(string cpu)
    {
        if (cpu.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "power-plan-intel";
        if (!cpu.Contains("Ryzen", StringComparison.OrdinalIgnoreCase) || cpu.Contains("Threadripper", StringComparison.OrdinalIgnoreCase) || cpu.Contains("Ryzen AI", StringComparison.OrdinalIgnoreCase)) return null;
        bool nine = cpu.Contains("Ryzen 9", StringComparison.OrdinalIgnoreCase), x3d = cpu.Contains("X3D", StringComparison.OrdinalIgnoreCase);
        if (nine && (x3d || System.Text.RegularExpressions.Regex.IsMatch(cpu, @"Ryzen 9 (PRO )?99\d\d", System.Text.RegularExpressions.RegexOptions.IgnoreCase))) return "power-plan-dual";
        return x3d ? "power-plan" : "power-plan-ryzen";
    }

    /// These chips move games to the right cores with the help of the Game Bar, so it has to keep running.
    public static bool NeedsGameBar => PlanFor(Name) == "power-plan-dual";

    /// Marks the fitting plan and takes back recommendations that would harm this processor.
    public static void Fit(Catalog c)
    {
        var id = PlanFor(Name);
        var fit = c.Tweaks.FirstOrDefault(t => t.Id == id)?.OptionLabel;
        foreach (var t in c.Tweaks)
        {
            if (t.Id == "power-choice") t.Description += fit != null ? $" For your CPU, pick \"{fit}\"." : " There is no plan for your CPU yet, keep the Windows default.";
            // Only the X3D plan has run on a matching CPU so far. The others are not promised to help, and the ones that could cost FPS are never preselected.
            if (t.Id == "power-choice" && id != "power-plan") { t.Rating = "untested"; t.Impact = 0; }
            if (t.Id == id) { t.Recommended = id is "power-plan" or "power-plan-ryzen"; t.OptionLabel += "  (your CPU)"; }
            if (NeedsGameBar && t.Id is "presence-writer" or "debloat-xbox") { t.Recommended = t.Safe = false; t.Description += " Keep it on this PC: your CPU needs the Game Bar to run games on the right cores."; }
        }
    }
}