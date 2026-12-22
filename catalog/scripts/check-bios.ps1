function Test-Tweak {
    $b = Get-CimInstance Win32_BIOS
    $bb = Get-CimInstance Win32_BaseBoard
    $global:Detail = "$($bb.Product), BIOS $($b.SMBIOSBIOSVersion) from $($b.ReleaseDate.ToString('yyyy-MM-dd'))"
    $b.ReleaseDate -gt (Get-Date).AddMonths(-12)
}