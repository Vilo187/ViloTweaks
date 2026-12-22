# Audio enhancements (driver APOs: equalizer, bass boost, spatial effects) off for all active output devices.
# Same switch as Sound > Device > Properties > "Audio enhancements: Off".
$Root = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render'
$Val  = '{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5'
function Get-ActiveFx {
    Get-ChildItem $Root | Where-Object { (Get-ItemProperty $_.PSPath).DeviceState -eq 1 -and (Test-Path "$($_.PSPath)\FxProperties") } |
        ForEach-Object { [pscustomobject]@{ Key = "$($_.PSPath)\FxProperties"; Name = (Get-ItemProperty "$($_.PSPath)\Properties" -ErrorAction SilentlyContinue).'{a45c254e-df1c-4efd-8020-67d146a850e0},2' } }
}
function Test-Tweak {
    $d = @(Get-ActiveFx); if (-not $d) { $global:Detail = 'No active output device with effects'; return $true }
    $on = @($d | Where-Object { (Get-ItemProperty $_.Key).$Val -ne 1 })
    if ($on) { $global:Detail = 'Effects active on: ' + (($on.Name | Select-Object -Unique) -join ', ') }
    -not $on
}
function Set-Tweak {
    $bk = @()
    foreach ($d in Get-ActiveFx) {
        $old = (Get-ItemProperty $d.Key).$Val
        $bk += [ordered]@{ key = $d.Key; value = $old }
        New-ItemProperty $d.Key -Name $Val -Value 1 -PropertyType DWord -Force | Out-Null
    }
    Save-Backup $bk
    Restart-Service Audiosrv -Force
    'Audio effects off, audio service restarted'
}
function Undo-Tweak {
    $bk = Get-Backup
    foreach ($b in @($bk)) {
        if ($null -eq $b.value) { Remove-ItemProperty $b.key -Name $Val -ErrorAction SilentlyContinue }
        else { New-ItemProperty $b.key -Name $Val -Value $b.value -PropertyType DWord -Force | Out-Null }
    }
    if (-not $bk) { foreach ($d in Get-ActiveFx) { Remove-ItemProperty $d.Key -Name $Val -ErrorAction SilentlyContinue } }
    Remove-Backup
    Restart-Service Audiosrv -Force
}
