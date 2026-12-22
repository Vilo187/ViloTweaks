# Keep the HD audio codec awake. Otherwise it enters D3 after 10 s of silence and needs a moment for the next sound
# (crackling, first footstep slightly late). Only affects onboard and GPU HDMI audio, not USB headsets.
$Class = 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e96c-e325-11ce-bfc1-08002be10318}'
$Names = 'ConservationIdleTime', 'PerformanceIdleTime', 'IdlePowerState'
function Get-PsKeys { Get-ChildItem $Class -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -match '^\d{4}$' -and (Test-Path "$($_.PSPath)\PowerSettings") } | ForEach-Object { "$($_.PSPath)\PowerSettings" } }
function Test-Tweak {
    $k = @(Get-PsKeys); if (-not $k) { $global:Detail = 'No HD Audio device'; return $true }
    foreach ($p in $k) { $v = Get-ItemProperty $p; foreach ($n in $Names) { if ($v.$n -and ([BitConverter]::ToInt32([byte[]]$v.$n, 0) -ne 0)) { return $false } } }
    $true
}
function Set-Tweak {
    $bk = @()
    foreach ($p in Get-PsKeys) {
        $v = Get-ItemProperty $p
        $e = [ordered]@{ key = $p }; foreach ($n in $Names) { $e[$n] = if ($v.$n) { [Convert]::ToBase64String([byte[]]$v.$n) } else { $null } }
        $bk += $e
        foreach ($n in $Names) { New-ItemProperty $p -Name $n -Value ([byte[]](0,0,0,0)) -PropertyType Binary -Force | Out-Null }
    }
    Save-Backup $bk
}
function Undo-Tweak {
    foreach ($b in @(Get-Backup)) {
        foreach ($n in $Names) {
            if ($b.$n) { New-ItemProperty $b.key -Name $n -Value ([Convert]::FromBase64String($b.$n)) -PropertyType Binary -Force | Out-Null }
            else { Remove-ItemProperty $b.key -Name $n -ErrorAction SilentlyContinue }
        }
    }
    Remove-Backup
}
