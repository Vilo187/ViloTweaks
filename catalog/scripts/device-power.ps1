function Get-OnDevices { Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable | Where-Object Enable }
function Test-Tweak { -not (Get-OnDevices) }
function Set-Tweak {
    $on = @(Get-OnDevices)
    $prev = Get-Backup
    $ids = @($on | ForEach-Object InstanceName)
    if ($prev) { $ids = @($prev) + $ids | Select-Object -Unique; Remove-Backup }
    Save-Backup $ids
    foreach ($d in $on) { Set-CimInstance -InputObject $d -Property @{ Enable = $false } }
}
function Undo-Tweak {
    $ids = @(Get-Backup)
    if (-not $ids) { throw 'No backup: unknown which devices had power saving before.' }
    Get-CimInstance -Namespace root\wmi -ClassName MSPower_DeviceEnable | Where-Object { $ids -contains $_.InstanceName } |
        ForEach-Object { Set-CimInstance -InputObject $_ -Property @{ Enable = $true } }
    Remove-Backup
}
