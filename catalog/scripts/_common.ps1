# Shared helpers for all script blocks. The app loads this file before every block.
# Available: $AppDir (folder of the app), $DataDir (C:\ProgramData\ViloTweaks), $TweakId, $ToolsDir (C:\Tools\ViloTweaks)
#
# A block defines:
#   function Test-Tweak { $true / $false }   # is the tweak active?
#   function Set-Tweak  { ... }              # apply (back up first with Save-Backup)
#   function Undo-Tweak { ... }              # undo (with Get-Backup)
# Blocks of type "check" only need Test-Tweak. $null means "cannot be checked".
# Blocks of type "action" only need Set-Tweak. Returned text goes to the log.
# Optional: $global:Detail = '...' shows a measured value on the card (e.g. memory speed).

$ToolsDir = 'C:\Tools\ViloTweaks'

function Save-Backup($Object) {
    $f = Join-Path $DataDir "$TweakId.json"
    if (-not (Test-Path $f)) { $Object | ConvertTo-Json -Depth 6 | Set-Content $f -Encoding UTF8 }
}
function Get-Backup {
    $f = Join-Path $DataDir "$TweakId.json"
    if (Test-Path $f) { Get-Content $f -Raw | ConvertFrom-Json } else { $null }
}
function Remove-Backup { Remove-Item (Join-Path $DataDir "$TweakId.json") -ErrorAction SilentlyContinue }

function Get-LanAdapters {
    Get-NetAdapter -Physical | Where-Object { $_.MediaType -eq '802.3' -and $_.Status -ne 'Disabled' }
}

function Get-NicKey($Adapter, $Keyword) {
    Get-NetAdapterAdvancedProperty -Name $Adapter -AllProperties | Where-Object { $_.RegistryKeyword -eq $Keyword }
}

# Sets network adapter properties to 0 and backs up the old value.
function Set-NicKeysOff([string[]]$Keys) {
    $bk = @()
    foreach ($ad in Get-LanAdapters) {
        foreach ($k in $Keys) {
            $p = Get-NicKey $ad.Name $k
            if ($p) {
                $bk += [ordered]@{ adapter = $ad.Name; key = $k; value = "$($p.RegistryValue[0])" }
                Set-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword $k -RegistryValue 0 -NoRestart
            }
        }
        Restart-NetAdapter -Name $ad.Name
    }
    Save-Backup $bk
}
function Test-NicKeysOff([string[]]$Keys) {
    $found = $false
    foreach ($ad in Get-LanAdapters) {
        foreach ($k in $Keys) {
            $p = Get-NicKey $ad.Name $k
            if ($p) { $found = $true; if ("$($p.RegistryValue[0])" -ne '0') { return $false } }
        }
    }
    return $found
}
function Undo-NicKeys([string[]]$Keys) {
    $bk = Get-Backup
    $ads = @()
    if ($bk) {
        foreach ($b in @($bk)) { Set-NetAdapterAdvancedProperty -Name $b.adapter -RegistryKeyword $b.key -RegistryValue $b.value -NoRestart; $ads += $b.adapter }
    } else {
        # No backup: restore the driver default
        foreach ($ad in Get-LanAdapters) { foreach ($k in $Keys) { if (Get-NicKey $ad.Name $k) { Reset-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword $k -NoRestart; $ads += $ad.Name } } }
    }
    $ads | Select-Object -Unique | ForEach-Object { Restart-NetAdapter -Name $_ }
    Remove-Backup
}

function Get-Cs2Path {
    $steam = (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
    if (-not $steam) { return $null }
    $libs = @($steam)
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path $vdf) { $libs += [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value -replace '\\\\','\' } }
    foreach ($l in ($libs | Select-Object -Unique)) {
        $c = Join-Path $l 'steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe'
        if (Test-Path $c) { return $c }
    }
    return $null
}

function Get-PowerValue($Sub, $Setting) {
    # language independent: the last two hex lines are AC and DC
    $o = @(powercfg /qh SCHEME_CURRENT $Sub $Setting | Select-String ':\s*(0x[0-9a-fA-F]+)\s*$')
    if ($o.Count -ge 2) { [Convert]::ToInt32($o[-2].Matches[0].Groups[1].Value, 16) } else { $null }
}

# ---------------------------------------------------------------- Debloat (preinstalled Store apps)
function Test-IsAdmin { ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) }

function Get-BloatPackages([string[]]$Patterns) {
    $all = if (Test-IsAdmin) { Get-AppxPackage -AllUsers } else { Get-AppxPackage }
    $all | Where-Object { $n = $_.Name; @($Patterns | Where-Object { $n -like $_ }).Count -gt 0 }
}

# true = none of the apps is installed any more. Shows the remaining ones as detail.
function Test-AppsRemoved([string[]]$Patterns) {
    $p = @(Get-BloatPackages $Patterns)
    if ($p) { $global:Detail = 'Installed: ' + (($p | ForEach-Object Name | Select-Object -Unique) -join ', ') }
    -not $p
}

# Removes the apps for all users and from the Windows image, so that new users do not get them again.
function Remove-Apps([string[]]$Patterns) {
    $removed = @(); $failed = @()
    foreach ($pk in @(Get-BloatPackages $Patterns)) {
        try { Remove-AppxPackage -Package $pk.PackageFullName -AllUsers -ErrorAction Stop; $removed += $pk.Name }
        catch {
            try { Remove-AppxPackage -Package $pk.PackageFullName -ErrorAction Stop; $removed += $pk.Name } catch { $failed += $pk.Name }
        }
    }
    Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue |
        Where-Object { $n = $_.DisplayName; @($Patterns | Where-Object { $n -like $_ }).Count -gt 0 } |
        ForEach-Object { Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName -ErrorAction SilentlyContinue | Out-Null }
    $msg = if ($removed) { 'Removed: ' + (($removed | Select-Object -Unique) -join ', ') } else { 'Nothing to remove' }
    if ($failed) { $msg += '. Could not remove: ' + (($failed | Select-Object -Unique) -join ', ') }
    $msg
}

function Undo-Apps { throw 'Removed apps cannot be restored automatically. Reinstall them from the Microsoft Store if needed.' }

# Copies a tool file. An identical file is left alone (it may be running), a file that is just being closed is tried again.
function Copy-Tool($From, $To) {
    if (Test-Path -LiteralPath $To -PathType Container) { $To = Join-Path $To (Split-Path $From -Leaf) }
    if ((Test-Path -LiteralPath $To) -and (Get-FileHash -LiteralPath $To).Hash -eq (Get-FileHash -LiteralPath $From).Hash) { return }
    for ($try = 1; ; $try++) {
        try { Copy-Item -LiteralPath $From -Destination $To -Force -ErrorAction Stop; return }
        catch { if ($try -ge 15) { throw }; Start-Sleep -Milliseconds 300 }
    }
}
