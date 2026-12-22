function Test-Tweak {
    $m = @(Get-CimInstance Win32_PhysicalMemory)
    $gb = [math]::Round((($m | Measure-Object Capacity -Sum).Sum)/1GB)
    $slots = ($m | ForEach-Object { $_.DeviceLocator }) -join ', '
    $global:Detail = "$($m.Count) modules, $gb GB ($slots)"
    $m.Count -ge 2 -and ($m.Count % 2 -eq 0)
}