# Mouse and keyboard: connected directly (no hub) and to the USB controllers of the CPU?
# AM5 (Ryzen 7000/9000): CPU controllers are 1022:15B6, 15B7 (USB 3) and 15B8 (USB 2). The rest is on the chipset.
function Get-Parent($id) { (Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_Parent -ErrorAction SilentlyContinue).Data }
function Test-Tweak {
    $hid = Get-PnpDevice -PresentOnly -Class Mouse, Keyboard -ErrorAction SilentlyContinue | Where-Object InstanceId -like 'HID\*'
    # Only AM5 is known well enough to tell CPU ports from chipset ports. Elsewhere "direct" is good enough.
    $am5 = [bool](Get-PnpDevice -PresentOnly -Class USB -ErrorAction SilentlyContinue | Where-Object InstanceId -match 'VEN_1022&DEV_(15B6|15B7|15B8)')
    $seen = @{}; $parts = @(); $ok = $true; $ctrlNames = @{}
    foreach ($d in $hid) {
        $id = $d.InstanceId; $usbDev = $null; $hubs = 0; $ctrl = $null
        for ($i = 0; $i -lt 12 -and $id; $i++) {
            $id = Get-Parent $id; if (-not $id) { break }
            if ($id -like 'USB\VID_*' -and -not $usbDev -and $id -notmatch '&MI_') { $usbDev = $id; continue }
            if ($id -like 'USB\VID_*' -and $usbDev) {
                $n = (Get-PnpDevice -InstanceId $id -ErrorAction SilentlyContinue).FriendlyName
                if ($n -match 'Hub') { $hubs++ }
            }
            if ($id -like 'PCI\*') { $ctrl = $id; break }
        }
        if (-not $usbDev -or $seen.ContainsKey($usbDev)) { continue }
        $seen[$usbDev] = $true
        $name = (Get-PnpDevice -InstanceId $usbDev).FriendlyName
        if (-not $name -or $name -match '^USB[ -](Composite|Input|Verbund|Eingabe)') { $name = (Get-PnpDeviceProperty -InstanceId $usbDev -KeyName DEVPKEY_Device_BusReportedDeviceDesc -ErrorAction SilentlyContinue).Data }
        $cpu = $ctrl -match 'VEN_1022&DEV_(15B6|15B7|15B8)'
        if (-not $ctrlNames.ContainsKey("$ctrl")) { $ctrlNames["$ctrl"] = if ($cpu) { "CPU-USB $([char](65 + @($ctrlNames.Values | Where-Object { $_ -like 'CPU*' }).Count))" } elseif ($am5) { 'Chipset USB' } else { 'USB' } }
        $where = $ctrlNames["$ctrl"] + $(if ($hubs) { ", via $hubs hub" } else { ', direct' })
        if ($hubs -or ($am5 -and -not $cpu)) { $ok = $false }
        $parts += "$name → $where"
    }
    if (-not $parts) { $global:Detail = 'No USB mouse or keyboard found'; return $null }
    $global:Detail = $parts -join ' · '
    $ok
}
