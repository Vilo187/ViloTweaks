function Test-Tweak {
    -not ((Test-Path "$env:LOCALAPPDATA\Microsoft\OneDrive\OneDrive.exe") -or (Test-Path "$env:ProgramFiles\Microsoft OneDrive\OneDrive.exe"))
}
function Set-Tweak {
    Get-Process OneDrive -ErrorAction SilentlyContinue | Stop-Process -Force
    & winget uninstall --id Microsoft.OneDrive -e --silent --accept-source-agreements 2>$null | Out-Null
    if (-not (Test-Tweak)) {
        $setup = @("$env:SystemRoot\System32\OneDriveSetup.exe", "$env:SystemRoot\SysWOW64\OneDriveSetup.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
        if ($setup) { Start-Process $setup '/uninstall' -Wait }
    }
    if (-not (Test-Tweak)) { throw 'OneDrive could not be uninstalled.' }
    'OneDrive uninstalled. Your files in the OneDrive folder stay.'
}
function Undo-Tweak {
    & winget install --id Microsoft.OneDrive -e --silent --accept-source-agreements --accept-package-agreements | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "winget error code $LASTEXITCODE" }
}