# Message signaled interrupts for graphics card, network and USB controllers (like MSI Utility v3).
# Current drivers mostly do this already. The switch makes sure it stays that way. Works after a restart.
function Get-MsiKeys {
    Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.Class -in 'Display', 'Net', 'USB' -and $_.InstanceId -like 'PCI\*' } | ForEach-Object {
        [pscustomobject]@{ Name = $_.FriendlyName; Key = "HKLM:\SYSTEM\CurrentControlSet\Enum\$($_.InstanceId)\Device Parameters\Interrupt Management\MessageSignaledInterruptProperties" }
    }
}
function Test-Tweak {
    $d = @(Get-MsiKeys); if (-not $d) { return $null }
    $off = @($d | Where-Object { (Get-ItemProperty $_.Key -ErrorAction SilentlyContinue).MSISupported -ne 1 })
    $global:Detail = if ($off) { 'Without MSI: ' + ($off.Name -join ', ') } else { "$($d.Count) devices with MSI" }
    -not $off
}
function Set-Tweak {
    $bk = @()
    foreach ($d in Get-MsiKeys) {
        $old = (Get-ItemProperty $d.Key -ErrorAction SilentlyContinue).MSISupported
        $bk += [ordered]@{ key = $d.Key; value = $old; existed = (Test-Path $d.Key) }
        if (-not (Test-Path $d.Key)) { New-Item $d.Key -Force | Out-Null }
        New-ItemProperty $d.Key -Name MSISupported -Value 1 -PropertyType DWord -Force | Out-Null
    }
    Save-Backup $bk
}
function Undo-Tweak {
    foreach ($b in @(Get-Backup)) {
        if (-not $b.existed) { Remove-Item $b.key -Force -ErrorAction SilentlyContinue }
        elseif ($null -eq $b.value) { Remove-ItemProperty $b.key -Name MSISupported -ErrorAction SilentlyContinue }
        else { New-ItemProperty $b.key -Name MSISupported -Value $b.value -PropertyType DWord -Force | Out-Null }
    }
    Remove-Backup
}
