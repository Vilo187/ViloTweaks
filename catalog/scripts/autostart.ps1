$Names    = 'EpicGamesLauncher','RiotClient','OneDriveSetup','OneDrive','AMDNoiseSuppression'
$RunKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$Approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
function Get-Present { $r = Get-ItemProperty $RunKey -ErrorAction SilentlyContinue; $Names | Where-Object { $r.PSObject.Properties.Name -contains $_ } }
function Test-Tweak {
    foreach ($n in Get-Present) {
        $v = (Get-ItemProperty $Approved -Name $n -ErrorAction SilentlyContinue).$n
        if (-not $v -or $v[0] -ne 3) { return $false }
    }
    $true
}
function Set-Tweak {
    if (-not (Test-Path $Approved)) { New-Item $Approved -Force | Out-Null }
    $bk = @()
    foreach ($n in Get-Present) {
        $old = (Get-ItemProperty $Approved -Name $n -ErrorAction SilentlyContinue).$n
        $bk += [ordered]@{ name = $n; old = if ($old) { [Convert]::ToBase64String($old) } else { $null } }
        Set-ItemProperty $Approved -Name $n -Value ([byte[]](3,0,0,0,0,0,0,0,0,0,0,0)) -Type Binary
    }
    Save-Backup $bk
}
function Undo-Tweak {
    $bk = Get-Backup
    foreach ($n in Get-Present) {
        $b = @($bk) | Where-Object name -eq $n
        if ($b -and $b.old) { Set-ItemProperty $Approved -Name $n -Value ([Convert]::FromBase64String($b.old)) -Type Binary }
        else { Set-ItemProperty $Approved -Name $n -Value ([byte[]](2,0,0,0,0,0,0,0,0,0,0,0)) -Type Binary }
    }
    Remove-Backup
}
