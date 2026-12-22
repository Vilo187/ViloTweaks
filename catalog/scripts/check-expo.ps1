# EXPO/XMP: does the memory run faster than JEDEC (DDR5 4800/5600, DDR4 2133-3200)?
function Test-Tweak {
    $m = @(Get-CimInstance Win32_PhysicalMemory)
    if (-not $m) { return $null }
    $cfg  = ($m | Measure-Object ConfiguredClockSpeed -Minimum).Minimum
    $type = ($m | Select-Object -First 1).SMBIOSMemoryType   # 34 = DDR5, 26 = DDR4
    $rated = $null
    $pn = ($m | Select-Object -First 1).PartNumber
    if ($pn -match '(\d{4})[A-Z]') { $r = [int]$Matches[1]; if ($r -ge 2400 -and $r -le 9600) { $rated = $r } }
    $global:Detail = "$cfg MT/s" + $(if ($rated) { " (Kit: $rated)" } else { '' })
    $jedecMax = if ($type -eq 26) { 3200 } else { 5600 }
    $cfg -gt $jedecMax
}
