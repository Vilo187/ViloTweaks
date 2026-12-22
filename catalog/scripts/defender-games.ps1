# Excludes game folders and game processes from the Defender real-time scan. Defender stays on and protects the rest.
function Get-GamePaths {
    $p = @()
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if ($steam) {
        $vdf = Join-Path ($steam -replace '/', '\') 'steamapps\libraryfolders.vdf'
        $libs = @($steam -replace '/', '\')
        if (Test-Path $vdf) { $libs += [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\', '\' } }
        foreach ($l in $libs | Select-Object -Unique) { $c = Join-Path $l 'steamapps\common'; if (Test-Path $c) { $p += (Resolve-Path $c).Path } }
    }
    $man = 'C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests'
    if (Test-Path $man) { foreach ($f in Get-ChildItem $man -Filter *.item) { try { $i = (Get-Content $f.FullName -Raw | ConvertFrom-Json).InstallLocation; if ($i -and (Test-Path $i)) { $p += $i } } catch { } } }
    $p | Select-Object -Unique
}
$Procs = 'cs2.exe', 'FortniteClient-Win64-Shipping.exe', 'VALORANT-Win64-Shipping.exe'
function Test-Tweak {
    try { $m = Get-MpPreference -ErrorAction Stop } catch { $m = $null }
    if (-not $m -or "$($m.ExclusionPath)" -match 'administrator') { $global:Detail = 'Needs admin rights to check'; return $null }
    $paths = @(Get-GamePaths)
    if (-not $paths) { $global:Detail = 'No Steam or Epic games found'; return $null }
    $miss = @($paths | Where-Object { $_ -notin @($m.ExclusionPath) })
    $global:Detail = "$($paths.Count - $miss.Count) of $($paths.Count) game folders excluded"
    -not $miss
}
function Set-Tweak {
    $m = Get-MpPreference
    $addP = @(Get-GamePaths | Where-Object { $_ -notin @($m.ExclusionPath) })
    $addX = @($Procs | Where-Object { $_ -notin @($m.ExclusionProcess) })
    if ($addP) { Add-MpPreference -ExclusionPath $addP }
    if ($addX) { Add-MpPreference -ExclusionProcess $addX }
    $old = Get-Backup
    Save-Backup @{ paths = @(@($old.paths) + $addP | Where-Object { $_ } | Select-Object -Unique); procs = @(@($old.procs) + $addX | Where-Object { $_ } | Select-Object -Unique) }
    "$($addP.Count) folders and $($addX.Count) processes excluded"
}
function Undo-Tweak {
    $b = Get-Backup
    if ($b.paths) { Remove-MpPreference -ExclusionPath @($b.paths) -ErrorAction SilentlyContinue }
    if ($b.procs) { Remove-MpPreference -ExclusionProcess @($b.procs) -ErrorAction SilentlyContinue }
    Remove-Backup
}
