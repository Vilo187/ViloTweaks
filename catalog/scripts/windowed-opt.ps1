$Key = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
function Get-Cur { (Get-ItemProperty $Key -ErrorAction SilentlyContinue).DirectXUserGlobalSettings }
function Test-Tweak { (Get-Cur) -match 'SwapEffectUpgradeEnable=1' }
function Set-Tweak {
    if (-not (Test-Path $Key)) { New-Item $Key -Force | Out-Null }
    $new = (((Get-Cur) -replace 'SwapEffectUpgradeEnable=\d;','') + 'SwapEffectUpgradeEnable=1;')
    Set-ItemProperty $Key -Name DirectXUserGlobalSettings -Value $new -Type String
}
function Undo-Tweak {
    $new = (Get-Cur) -replace 'SwapEffectUpgradeEnable=\d;',''
    Set-ItemProperty $Key -Name DirectXUserGlobalSettings -Value $new -Type String
}
