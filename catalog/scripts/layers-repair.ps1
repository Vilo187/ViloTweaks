# Removes compatibility flags from games. The compatibility assistant sets them silently, or they come from old
# guides (Windows 7 mode, 640x480, color mode). The CS2 switch of this tool (fullscreen optimizations off) stays.
$Keys = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers', 'HKLM:\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers'
$Rx = '(?i)\\steamapps\\|\\Epic Games\\|\\Riot Games\\|\\Battle\.net\\|\\EA Games\\|\\Ubisoft\\'
function Get-Found {
    foreach ($k in $Keys) {
        $p = Get-ItemProperty $k -ErrorAction SilentlyContinue; if (-not $p) { continue }
        foreach ($x in $p.PSObject.Properties) {
            if ($x.Name -like 'PS*' -or $x.Name -notmatch $Rx) { continue }
            if ("$($x.Value)".Trim() -eq '~ DISABLEDXMAXIMIZEDWINDOWEDMODE') { continue }
            [pscustomobject]@{ Key = $k; Name = $x.Name; Value = "$($x.Value)" }
        }
    }
}
function Test-Tweak {
    $f = @(Get-Found)
    $global:Detail = if ($f) { ($f | ForEach-Object { "$(Split-Path $_.Name -Leaf): $($_.Value.Trim())" }) -join ' · ' } else { 'No flags on games' }
    -not $f
}
function Set-Tweak {
    $f = @(Get-Found)
    Save-Backup @($f | ForEach-Object { [ordered]@{ key = $_.Key; name = $_.Name; value = $_.Value } })
    foreach ($x in $f) { Remove-ItemProperty $x.Key -Name $x.Name -Force }
    "$($f.Count) removed"
}
function Undo-Tweak {
    foreach ($b in @(Get-Backup)) { if (-not (Test-Path $b.key)) { New-Item $b.key -Force | Out-Null }; New-ItemProperty $b.key -Name $b.name -Value $b.value -PropertyType String -Force | Out-Null }
    Remove-Backup
}
