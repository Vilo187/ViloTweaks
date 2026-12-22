function Test-Tweak {
    $out = & bcdedit /enum '{current}' 2>$null
    if ($LASTEXITCODE -eq 0 -and $out) { return [bool]($out | Select-String -Pattern 'disabledynamictick\s+Yes') }
    # without admin: state of the running system
    (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control').SystemStartOptions -match 'DISABLEDYNAMICTICK'
}
function Set-Tweak  { & bcdedit /set disabledynamictick yes | Out-Null; if ($LASTEXITCODE) { throw 'bcdedit failed' } }
function Undo-Tweak { & bcdedit /deletevalue disabledynamictick | Out-Null }
