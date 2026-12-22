using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace ViloTweaks;

public record ScriptResult(string Status, string Detail);   // Status: TRUE | FALSE | NULL | OK | ERR

public class Engine
{
    public string AppDir { get; }
    public string CatalogDir => Path.Combine(AppDir, "catalog");
    public string DataDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ViloTweaks");
    string BackupFile => Path.Combine(DataDir, "backup.json");
    public string LogFile => Path.Combine(DataDir, "log.txt");

    public static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public event Action<string> Log;

    public Engine(string appDir)
    {
        AppDir = appDir;
        try { Directory.CreateDirectory(DataDir); } catch { }
    }

    public void Write(string line)
    {
        var l = $"{DateTime.Now:dd.MM. HH:mm:ss}  {line}";
        try { File.AppendAllText(LogFile, l + Environment.NewLine); } catch { }
        Log?.Invoke(l);
    }

    // ================================================================ Registry

    static (RegistryKey Root, string Sub) Split(string path)
    {
        int i = path.IndexOf('\\');
        string hive = (i < 0 ? path : path[..i]).ToUpperInvariant();
        string sub = i < 0 ? "" : path[(i + 1)..];
        var h = hive switch
        {
            "HKLM" or "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
            "HKCU" or "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
            "HKCR" or "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot,
            "HKU" or "HKEY_USERS" => RegistryHive.Users,
            _ => throw new ArgumentException("Unknown registry hive: " + hive)
        };
        return (RegistryKey.OpenBaseKey(h, RegistryView.Registry64), sub);
    }

    static object ReadValue(string path, string name, out RegistryValueKind kind)
    {
        kind = RegistryValueKind.Unknown;
        var (root, sub) = Split(path);
        using (root)
        using (var k = root.OpenSubKey(sub, false))
        {
            if (k == null) return null;
            var v = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (v != null) kind = k.GetValueKind(name);
            return v;
        }
    }

    static bool KeyExists(string path)
    {
        var (root, sub) = Split(path);
        using (root) using (var k = root.OpenSubKey(sub, false)) return k != null;
    }

    static string JsonText(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString() : e.ToString();

    static bool Same(object actual, string kind, JsonElement expected)
    {
        if (actual == null) return false;
        if (kind is "DWord" or "QWord")
        {
            long want = expected.ValueKind == JsonValueKind.Number ? expected.GetInt64() : long.Parse(JsonText(expected));
            long have = actual switch
            {
                int i => kind == "DWord" ? (long)(uint)i : i,
                long l => l,
                string s when long.TryParse(s, out var p) => p,
                _ => long.MinValue
            };
            if (kind == "DWord") want = (long)(uint)want;
            return have == want;
        }
        return string.Equals(actual.ToString(), JsonText(expected), StringComparison.Ordinal);
    }

    static void SetValue(string path, string name, string kind, JsonElement v)
    {
        var (root, sub) = Split(path);
        using (root)
        using (var k = root.CreateSubKey(sub, true))
        {
            switch (kind)
            {
                case "DWord":
                    long d = v.ValueKind == JsonValueKind.Number ? v.GetInt64() : long.Parse(JsonText(v));
                    k.SetValue(name, unchecked((int)(uint)d), RegistryValueKind.DWord); break;
                case "QWord":
                    k.SetValue(name, v.ValueKind == JsonValueKind.Number ? v.GetInt64() : long.Parse(JsonText(v)), RegistryValueKind.QWord); break;
                case "ExpandString":
                    k.SetValue(name, JsonText(v), RegistryValueKind.ExpandString); break;
                default:
                    k.SetValue(name, JsonText(v), RegistryValueKind.String); break;
            }
        }
    }

    static void DeleteValue(string path, string name)
    {
        var (root, sub) = Split(path);
        using (root) using (var k = root.OpenSubKey(sub, true)) k?.DeleteValue(name, false);
    }

    static void DeleteKey(string path)
    {
        var (root, sub) = Split(path);
        using (root) root.DeleteSubKeyTree(sub, false);
    }

    public bool TestRegistry(TweakDef t)
    {
        foreach (var e in t.Entries)
        {
            var v = ReadValue(e.Path, e.Name, out _);
            if (e.Delete) { if (v != null) return false; continue; }
            if (v == null && (e.AbsentOk || (e.Default is JsonElement d && e.Value is JsonElement w && JsonText(d) == JsonText(w)))) continue;
            if (e.Value is not JsonElement want || !Same(v, e.Kind, want)) return false;
        }
        return true;
    }

    public void ApplyRegistry(TweakDef t)
    {
        var store = LoadBackup();
        // Switching inside a dropdown: keep the very first backup instead of saving the previous option as "old value"
        var from = t.Siblings.FirstOrDefault(store.Registry.ContainsKey);
        if (from != null)
        {
            if (!store.Registry.ContainsKey(t.Id)) store.Registry[t.Id] = store.Registry[from];
            foreach (var s in t.Siblings) store.Registry.Remove(s);
            SaveBackup(store);
        }
        if (!store.Registry.ContainsKey(t.Id))
        {
            var list = new List<RegBackup>();
            foreach (var e in t.Entries)
            {
                var v = ReadValue(e.Path, e.Name, out var kind);
                list.Add(new RegBackup
                {
                    Path = e.Path, Name = e.Name, Existed = v != null, Kind = kind.ToString(),
                    Value = v == null ? null : JsonSerializer.SerializeToElement(v),
                    KeyExisted = e.RemoveKeyOnUndo == null || KeyExists(e.RemoveKeyOnUndo)
                });
            }
            store.Registry[t.Id] = list;
            SaveBackup(store);
        }
        foreach (var e in t.Entries)
        {
            if (e.Delete) DeleteValue(e.Path, e.Name);
            else if (e.Value is JsonElement v) SetValue(e.Path, e.Name, e.Kind, v);
        }
    }

    public void RevertRegistry(TweakDef t, bool toDefault = false)
    {
        var store = LoadBackup();
        if (toDefault && store.Registry.Remove(t.Id)) SaveBackup(store);
        if (store.Registry.TryGetValue(t.Id, out var list))
        {
            foreach (var b in list)
            {
                var e = t.Entries.FirstOrDefault(x => x.Path == b.Path && x.Name == b.Name);
                if (e?.RemoveKeyOnUndo != null && !b.KeyExisted) { DeleteKey(e.RemoveKeyOnUndo); continue; }
                if (!b.Existed) { DeleteValue(b.Path, b.Name); continue; }
                RestoreValue(b);
            }
            store.Registry.Remove(t.Id);
            SaveBackup(store);
            return;
        }
        // No backup (e.g. set by hand before): Windows default from the catalog
        foreach (var e in t.Entries)
        {
            if (e.RemoveKeyOnUndo != null) { DeleteKey(e.RemoveKeyOnUndo); continue; }
            if (e.Default is JsonElement d) SetValue(e.Path, e.Name, e.Kind, d);
            else if (!e.Delete) DeleteValue(e.Path, e.Name);
        }
    }

    static void RestoreValue(RegBackup b)
    {
        var (root, sub) = Split(b.Path);
        using (root)
        using (var k = root.CreateSubKey(sub, true))
        {
            var v = b.Value.Value;
            Enum.TryParse<RegistryValueKind>(b.Kind, out var kind);
            switch (kind)
            {
                case RegistryValueKind.DWord: k.SetValue(b.Name, v.ValueKind == JsonValueKind.Number ? v.GetInt32() : int.Parse(JsonText(v)), kind); break;
                case RegistryValueKind.QWord: k.SetValue(b.Name, v.GetInt64(), kind); break;
                case RegistryValueKind.MultiString: k.SetValue(b.Name, v.EnumerateArray().Select(x => x.GetString()).ToArray(), kind); break;
                case RegistryValueKind.Binary: k.SetValue(b.Name, v.GetBytesFromBase64(), kind); break;
                case RegistryValueKind.ExpandString: k.SetValue(b.Name, JsonText(v), kind); break;
                default: k.SetValue(b.Name, JsonText(v), RegistryValueKind.String); break;
            }
        }
    }

    // ================================================================ Services

    const string SvcRoot = @"HKLM\SYSTEM\CurrentControlSet\Services\";

    /// <summary>true = every installed service of the list is disabled. Services that are not installed count as done.</summary>
    public bool TestServices(TweakDef t, out int present)
    {
        present = 0;
        bool all = true;
        foreach (var s in t.Services)
        {
            var v = ReadValue(SvcRoot + s.Name, "Start", out _);
            if (v == null) continue;
            present++;
            if (v is int i && i != 4) all = false;
        }
        return all;
    }

    public void ApplyServices(TweakDef t)
    {
        var store = LoadBackup();
        if (!store.Services.ContainsKey(t.Id))
        {
            store.Services[t.Id] = t.Services.Select(s => new SvcBackup
            {
                Name = s.Name,
                Start = ReadValue(SvcRoot + s.Name, "Start", out _) as int?,
                Delayed = ReadValue(SvcRoot + s.Name, "DelayedAutostart", out _) as int?
            }).Where(b => b.Start != null).ToList();
            SaveBackup(store);
        }
        var errors = new List<string>();
        foreach (var s in t.Services)
        {
            if (ReadValue(SvcRoot + s.Name, "Start", out _) == null) continue;
            if (!SetStart(s.Name, 4, null)) errors.Add(s.Name);
            try { using var sc = new ServiceController(s.Name); if (sc.Status != ServiceControllerStatus.Stopped && sc.CanStop) sc.Stop(); }
            catch { /* will not run at the next start */ }
        }
        if (errors.Count > 0) throw new Exception("Cannot change (protected): " + string.Join(", ", errors));
    }

    public void RevertServices(TweakDef t)
    {
        var store = LoadBackup();
        var backup = store.Services.TryGetValue(t.Id, out var b) ? b : null;
        foreach (var s in t.Services)
        {
            if (ReadValue(SvcRoot + s.Name, "Start", out _) == null) continue;
            var old = backup?.FirstOrDefault(x => x.Name == s.Name);
            int start; int? delayed;
            if (old?.Start != null) { start = old.Start.Value; delayed = old.Delayed; }
            else
            {
                (start, delayed) = s.Default switch
                {
                    "Automatic" => (2, (int?)0),
                    "AutomaticDelayed" => (2, 1),
                    "Disabled" => (4, null),
                    "Boot" => (0, null),
                    "System" => (1, null),
                    _ => (3, null)
                };
            }
            SetStart(s.Name, start, delayed);
            if (start == 2)
                try { using var sc = new ServiceController(s.Name); if (sc.Status == ServiceControllerStatus.Stopped) sc.Start(); } catch { }
        }
        if (backup != null) { store.Services.Remove(t.Id); SaveBackup(store); }
    }

    bool SetStart(string name, int start, int? delayed)
    {
        try
        {
            var (root, sub) = Split(SvcRoot + name);
            using (root)
            using (var k = root.OpenSubKey(sub, true))
            {
                k.SetValue("Start", start, RegistryValueKind.DWord);
                if (delayed != null) k.SetValue("DelayedAutostart", delayed.Value, RegistryValueKind.DWord);
            }
            return true;
        }
        catch
        {
            // Some services are protected by ACLs, sc.exe goes through the service manager
            string mode = start switch { 2 => delayed == 1 ? "delayed-auto" : "auto", 3 => "demand", 4 => "disabled", _ => "demand" };
            var r = Run("sc.exe", $"config \"{name}\" start= {mode}", 15000);
            return r.Code == 0;
        }
    }

    // ================================================================ PowerShell-Bausteine

    /// <summary>Runs several script blocks in ONE PowerShell process. verb: Test | Set | Undo.</summary>
    public async Task<Dictionary<string, ScriptResult>> RunScripts(IEnumerable<(TweakDef T, string Verb)> jobs, int timeoutMs = 600_000)
    {
        var list = jobs.ToList();
        var result = new Dictionary<string, ScriptResult>();
        if (list.Count == 0) return result;

        var sb = new StringBuilder();
        sb.AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8");
        sb.AppendLine("$ProgressPreference = 'SilentlyContinue'");
        sb.AppendLine("$ErrorActionPreference = 'Continue'");
        sb.AppendLine("[Threading.Thread]::CurrentThread.CurrentCulture = [Globalization.CultureInfo]::InvariantCulture");
        sb.AppendLine($"$AppDir = '{Esc(AppDir)}'");
        sb.AppendLine($"$DataDir = '{Esc(DataDir)}'");
        sb.AppendLine("New-Item -ItemType Directory -Force $DataDir | Out-Null");
        foreach (var (t, verb) in list)
        {
            string script = Path.Combine(CatalogDir, t.Script.Replace('/', '\\'));
            sb.AppendLine($"$TweakId = '{Esc(t.Id)}'; $global:Detail = $null");
            sb.AppendLine("try {");
            sb.AppendLine("  $r = & {");
            sb.AppendLine("    $ErrorActionPreference = 'Stop'");
            sb.AppendLine("    . (Join-Path $AppDir 'catalog\\scripts\\_common.ps1')");
            sb.AppendLine($"    . '{Esc(script)}'");
            sb.AppendLine($"    {verb}-Tweak");
            sb.AppendLine("  }");
            if (verb == "Test")
            {
                sb.AppendLine("  $v = @($r); $last = if ($v.Count) { $v[-1] } else { $null }");
                sb.AppendLine("  $s = if ($null -eq $last) { 'NULL' } elseif ([bool]$last) { 'TRUE' } else { 'FALSE' }");
                sb.AppendLine("  $d = \"$global:Detail\"");
            }
            else
            {
                sb.AppendLine("  $s = 'OK'; $d = (@($r) | Where-Object { $_ -is [string] }) -join ' '");
            }
            sb.AppendLine($"  Write-Output (\"__RES__|{t.Id}|$s|\" + ($d -replace '[\\r\\n|]+',' '))");
            sb.AppendLine("} catch {");
            sb.AppendLine($"  Write-Output (\"__RES__|{t.Id}|ERR|\" + ($_.Exception.Message -replace '[\\r\\n|]+',' '))");
            sb.AppendLine("}");
        }

        string tmpDir = Path.Combine(Path.GetTempPath(), "ViloTweaks");
        Directory.CreateDirectory(tmpDir);
        string file = Path.Combine(tmpDir, $"run-{Guid.NewGuid():N}.ps1");
        await File.WriteAllTextAsync(file, sb.ToString(), new UTF8Encoding(true));
        try
        {
            var r = await Task.Run(() => Run("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{file}\"", timeoutMs));
            foreach (var line in r.Out.Split('\n'))
            {
                var l = line.Trim().TrimStart('\uFEFF');
                if (!l.StartsWith("__RES__|")) continue;
                var p = l.Split('|', 4);
                if (p.Length >= 3) result[p[1]] = new ScriptResult(p[2], p.Length > 3 ? p[3].Trim() : "");
            }
            foreach (var (t, _) in list)
                if (!result.ContainsKey(t.Id))
                    result[t.Id] = new ScriptResult("ERR", r.Code == -1 ? "Timed out" : FirstLine(r.Err));
        }
        finally { try { File.Delete(file); } catch { } }
        return result;
    }

    /// <summary>Runs any PowerShell text, for example to create a restore point.</summary>
    public async Task<(int Code, string Out, string Err)> RunPowerShell(string script, int timeoutMs = 300_000)
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), "ViloTweaks");
        Directory.CreateDirectory(tmpDir);
        string file = Path.Combine(tmpDir, $"ps-{Guid.NewGuid():N}.ps1");
        await File.WriteAllTextAsync(file, "[Console]::OutputEncoding = [Text.Encoding]::UTF8\r\n" + script, new UTF8Encoding(true));
        try { return await Task.Run(() => Run("powershell.exe", $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{file}\"", timeoutMs)); }
        finally { try { File.Delete(file); } catch { } }
    }

    static string Esc(string s) => s.Replace("'", "''");
    static string FirstLine(string s) => (s ?? "").Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? "No output";

    public static (int Code, string Out, string Err) Run(string exe, string args, int timeoutMs)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        using var p = Process.Start(psi);
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { }
            return (-1, o.IsCompleted ? o.Result : "", "Timed out");
        }
        p.WaitForExit();
        return (p.ExitCode, o.Result, e.Result);
    }

    public void RestartExplorer()
    {
        foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch { } }
        Thread.Sleep(1500);
        if (Process.GetProcessesByName("explorer").Length == 0)
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
    }

    // ================================================================ Backup file

    public class RegBackup
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public bool Existed { get; set; }
        public bool KeyExisted { get; set; } = true;
        public string Kind { get; set; }
        public JsonElement? Value { get; set; }
    }
    public class SvcBackup
    {
        public string Name { get; set; }
        public int? Start { get; set; }
        public int? Delayed { get; set; }
    }
    public class BackupStore
    {
        public Dictionary<string, List<RegBackup>> Registry { get; set; } = new();
        public Dictionary<string, List<SvcBackup>> Services { get; set; } = new();
    }

    const string OldDriversId = "svc-quaked";   // name of "svc-drivers" in backups of early versions

    readonly object _lock = new();
    /// <summary>Ids of all tweaks the tool has a backup for, i.e. the ones it applied itself.</summary>
    public HashSet<string> BackupSummary()
    {
        var s = LoadBackup();
        var ids = new HashSet<string>(s.Registry.Keys.Concat(s.Services.Keys));
        try
        {
            foreach (var f in Directory.GetFiles(DataDir, "*.json"))
            {
                var n = Path.GetFileNameWithoutExtension(f);
                if (n is not ("backup" or "pending" or "settings")) ids.Add(n);
            }
        }
        catch { }
        // Scripts without a backup file that the tool can still undo cleanly
        try
        {
            foreach (var l in File.ReadLines(LogFile))
                if (l.Contains("OK      on  ") && l.LastIndexOf(" [") is int i and > 0 && l.EndsWith("]")) ids.Add(l[(i + 2)..^1]);
        }
        catch { }
        return ids;
    }

    BackupStore LoadBackup()
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(BackupFile))
                {
                    var s = JsonSerializer.Deserialize<BackupStore>(File.ReadAllText(BackupFile)) ?? new();
                    if (s.Services.Remove(OldDriversId, out var old)) s.Services.TryAdd("svc-drivers", old);
                    return s;
                }
            }
            catch { }
            return new BackupStore();
        }
    }
    void SaveBackup(BackupStore s)
    {
        lock (_lock)
            File.WriteAllText(BackupFile, JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
    }
}


