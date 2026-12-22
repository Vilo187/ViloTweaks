# UCLK:MCLK can only be read from SMU registers. Windows itself does not know the value.
function Test-Tweak {
    $cfg = (Get-CimInstance Win32_PhysicalMemory | Measure-Object ConfiguredClockSpeed -Minimum).Minimum
    $zt = @("$env:ProgramFiles\ZenTimings\ZenTimings.exe", "${env:ProgramFiles(x86)}\ZenTimings\ZenTimings.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    $global:Detail = "MCLK $([int]($cfg/2)) MHz, UCLK should match. " + $(if ($zt) { 'ZenTimings is installed.' } else { 'Check with ZenTimings.' })
    $null
}
