function Test-Tweak {
    $ads = @(Get-LanAdapters | Where-Object Status -eq 'Up')
    if (-not $ads) { $global:Detail = 'No LAN cable connected'; return $null }
    $global:Detail = ($ads | ForEach-Object { "$($_.Name): $($_.LinkSpeed)" }) -join ', '
    -not ($ads | Where-Object { $_.ReceiveLinkSpeed -lt 1000000000 })
}