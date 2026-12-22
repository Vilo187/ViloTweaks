# Graphics card on all the PCIe lanes it supports? The speed drops at idle on some cards, so only the lanes decide.
function Test-Tweak {
    $best = $null
    foreach ($g in Get-CimInstance Win32_VideoController | Where-Object { $_.PNPDeviceID -like 'PCI\*' -and $_.Status -eq 'OK' }) {
        function V($k) { (Get-PnpDeviceProperty -InstanceId $g.PNPDeviceID -KeyName "DEVPKEY_PciDevice_$k" -ErrorAction SilentlyContinue).Data }
        $x = @{ Name = $g.Name; W = V 'CurrentLinkWidth'; MW = V 'MaxLinkWidth'; S = V 'CurrentLinkSpeed'; MS = V 'MaxLinkSpeed'; Ram = [double]$g.AdapterRAM }
        if ($x.W -and (-not $best -or $x.Ram -gt $best.Ram)) { $best = $x }
    }
    if (-not $best) { return $null }
    $global:Detail = "$($best.Name): PCIe $($best.S).0 x$($best.W) (card supports $($best.MS).0 x$($best.MW))"
    $best.W -ge $best.MW
}