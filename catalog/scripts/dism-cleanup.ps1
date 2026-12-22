function Set-Tweak {
    Delete-DeliveryOptimizationCache -Force -ErrorAction SilentlyContinue
    & dism.exe /Online /Cleanup-Image /StartComponentCleanup /NoRestart | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "DISM error code $LASTEXITCODE" }
    'Component store cleaned'
}