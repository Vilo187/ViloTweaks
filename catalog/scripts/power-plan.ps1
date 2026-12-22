function Test-Tweak {
    $a = powercfg /getactivescheme
    $a -match 'Vilo Performance|Ultimate Performance'
}
function Set-Tweak {
    $old = (powercfg /getactivescheme) -replace '.*GUID: ([0-9a-f-]{36}).*','$1'
    $guid = [guid]::NewGuid().ToString()
    $pow = Join-Path $AppDir 'catalog\power\Vilo-Performance.pow'
    if (Test-Path $pow) {
        powercfg /import $pow $guid | Out-Null
    } else {
        powercfg -duplicatescheme 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c $guid | Out-Null
        foreach ($r in (Import-Csv (Join-Path $AppDir 'catalog\power\plan-settings.csv'))) {
            powercfg /setacvalueindex $guid $r.Subgroup $r.Setting $r.AC 2>$null | Out-Null
            powercfg /setdcvalueindex $guid $r.Subgroup $r.Setting $r.DC 2>$null | Out-Null
        }
    }
    powercfg -changename $guid 'Vilo Performance' 'VILO Tweaks' | Out-Null
    powercfg /setactive $guid | Out-Null
    Save-Backup @{ old = $old; plan = $guid }
}
function Undo-Tweak {
    $b = Get-Backup
    $target = if ($b -and $b.old) { $b.old } else { '381b4222-f694-41f0-9685-ff5bb260df2e' }   # otherwise Balanced
    powercfg /setactive $target | Out-Null
    if ($b -and $b.plan) { powercfg /delete $b.plan | Out-Null }
    Remove-Backup
}
