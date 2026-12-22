# Removes fixed CPU and IO priorities from Windows processes (leftovers of tweak packs).
# csrss at realtime or svchost at low upset Windows. cs2.exe is left alone.
$Root = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options'
$Keep = 'cs2.exe', 'cod.exe', 'FortniteClient-Win64-Shipping.exe', 'VALORANT-Win64-Shipping.exe', 'r5apex.exe', 'r5apex_dx12.exe', 'Discovery.exe', 'RocketLeague.exe', 'RainbowSix.exe', 'DayZ_x64.exe', 'helldivers2.exe', 'Overwatch.exe',
         'Discord.exe', 'steamwebhelper.exe', 'EpicWebHelper.exe', 'Spotify.exe', 'chrome.exe', 'msedge.exe', 'brave.exe', 'firefox.exe', 'opera.exe'
function Get-Leftovers {
    Get-ChildItem $Root -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -notin $Keep -and (Test-Path "$($_.PSPath)\PerfOptions") } | ForEach-Object {
        $v = Get-ItemProperty "$($_.PSPath)\PerfOptions"
        if ($null -ne $v.CpuPriorityClass -or $null -ne $v.IoPriority -or $null -ne $v.PagePriority) { [pscustomobject]@{ Exe = $_.PSChildName; Cpu = $v.CpuPriorityClass; Io = $v.IoPriority; Page = $v.PagePriority } }
    }
}
function Test-Tweak {
    $l = @(Get-Leftovers)
    $global:Detail = if ($l) { 'Found: ' + ($l.Exe -join ', ') } else { 'No leftovers' }
    -not $l
}
function Set-Tweak {
    $l = @(Get-Leftovers)
    Save-Backup @($l | ForEach-Object { [ordered]@{ exe = $_.Exe; cpu = $_.Cpu; io = $_.Io; page = $_.Page } })
    foreach ($x in $l) { Remove-Item "$Root\$($x.Exe)\PerfOptions" -Recurse -Force }
    "$($l.Count) removed"
}
function Undo-Tweak {
    foreach ($b in @(Get-Backup)) {
        $k = "$Root\$($b.exe)\PerfOptions"; New-Item $k -Force | Out-Null
        foreach ($n in 'cpu', 'io', 'page') { if ($null -ne $b.$n) { New-ItemProperty $k -Name @{ cpu = 'CpuPriorityClass'; io = 'IoPriority'; page = 'PagePriority' }[$n] -Value $b.$n -PropertyType DWord -Force | Out-Null } }
    }
    Remove-Backup
}
