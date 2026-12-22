# Diagnostic and telemetry autologgers off.
# Only loggers that need no special rights and break nothing. Event log, Defender and UBPM stay.
$Root = 'HKLM:\SYSTEM\CurrentControlSet\Control\WMI\Autologger'
$Names = 'AutoLogger-Diagtrack-Listener', 'Diagtrack-Listener', 'SQMLogger', 'Cellcore', 'CloudExperienceHostOobe', 'DiagLog',
         'LwtNetLog', 'Microsoft-Windows-Rdp-Graphics-RdpIdd-Trace', 'NetCore', 'RadioMgr', 'ReadyBoot', 'WdiContextLog',
         'WiFiSession', 'SpoolerLogger', 'Mellanox-Kernel', 'Microsoft-Windows-Setup', 'NtfsLog', 'PEAuthLog', 'TileStore',
         'SetupPlatformTel', 'Circular Kernel Context Logger'
function Get-Present { foreach ($n in $Names) { if (Test-Path "$Root\$n") { $n } } }
function Test-Tweak {
    try { $null = Get-ChildItem $Root -ErrorAction Stop } catch { $global:Detail = 'Needs admin rights to check'; return $null }
    $on = @(Get-Present | Where-Object { (Get-ItemProperty "$Root\$_").Start -ne 0 })
    $global:Detail = if ($on) { "$($on.Count) loggers active" } else { 'All off' }
    -not $on
}
function Set-Tweak {
    $bk = @()
    foreach ($n in Get-Present) {
        $bk += [ordered]@{ name = $n; value = (Get-ItemProperty "$Root\$n").Start }
        try { Set-ItemProperty "$Root\$n" -Name Start -Value 0 -Type DWord -ErrorAction Stop } catch { }
    }
    Save-Backup $bk
}
function Undo-Tweak {
    foreach ($b in @(Get-Backup)) { if ($null -ne $b.value) { try { Set-ItemProperty "$Root\$($b.name)" -Name Start -Value $b.value -Type DWord -ErrorAction Stop } catch { } } }
    Remove-Backup
}
