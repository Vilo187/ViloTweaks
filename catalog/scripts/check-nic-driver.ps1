function Test-Tweak {
    $ads = @(Get-LanAdapters); if (-not $ads) { return $true }
    foreach ($a in $ads) { if ($a.DriverDate -and ([datetime]$a.DriverDate) -lt (Get-Date).AddYears(-2)) { return $false } }
    $true
}
