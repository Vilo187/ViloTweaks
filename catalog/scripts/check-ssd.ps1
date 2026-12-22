# TRIM on and enough free space on the Windows drive.
function Test-Tweak {
    $trim = "$(fsutil behavior query DisableDeleteNotify)" -match 'NTFS DisableDeleteNotify\s*=\s*0'
    $d = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$env:SystemDrive'"
    $free = [math]::Round(100 * $d.FreeSpace / $d.Size)
    $global:Detail = "$env:SystemDrive $free % free, TRIM $(if ($trim) { 'on' } else { 'off' })"
    $trim -and $free -ge 10
}