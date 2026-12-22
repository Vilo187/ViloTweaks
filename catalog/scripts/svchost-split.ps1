# Groups services in fewer svchost processes. Windows gives every service its own process
# if the RAM is larger than SvcHostSplitThresholdInKB (default 3.5 GB). With threshold = RAM they stay grouped.
$Key = 'HKLM:\SYSTEM\CurrentControlSet\Control'
function Get-RamKB { [uint64]((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1KB) }
function Test-Tweak {
    $v = (Get-Item $Key).GetValue('SvcHostSplitThresholdInKB')
    $n = @(Get-Process svchost -ErrorAction SilentlyContinue).Count
    $global:Detail = "$n svchost processes"
    [uint64]$v -ge (Get-RamKB)
}
function Set-Tweak {
    Save-Backup ([ordered]@{ value = (Get-Item $Key).GetValue('SvcHostSplitThresholdInKB') })
    New-ItemProperty $Key -Name SvcHostSplitThresholdInKB -Value ([int][Math]::Min((Get-RamKB), [int]::MaxValue)) -PropertyType DWord -Force | Out-Null
}
function Undo-Tweak {
    $b = Get-Backup
    if ($b -and $null -ne $b.value -and [uint64]$b.value -lt (Get-RamKB)) { New-ItemProperty $Key -Name SvcHostSplitThresholdInKB -Value ([int]$b.value) -PropertyType DWord -Force | Out-Null }
    else { New-ItemProperty $Key -Name SvcHostSplitThresholdInKB -Value 3670016 -PropertyType DWord -Force | Out-Null }
    Remove-Backup
}
