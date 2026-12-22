# Windows "Dynamic Lighting" off. Windows otherwise controls RGB devices with LampArray itself and keeps sending
# lighting updates over USB, next to the software of the vendor. Less USB traffic on the keyboard port.
$Key = 'HKCU:\Software\Microsoft\Lighting'
function Test-Tweak {
    $v = (Get-ItemProperty $Key -ErrorAction SilentlyContinue).AmbientLightingEnabled
    $dev = @(Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.FriendlyName -match 'LampArray|Lamp Array' })
    $global:Detail = if ($dev) { "$($dev.Count) lighting devices found" } else { $null }
    $v -eq 0
}
function Set-Tweak  { Save-Backup @{ v = (Get-ItemProperty $Key -ErrorAction SilentlyContinue).AmbientLightingEnabled }; if (-not (Test-Path $Key)) { New-Item $Key -Force | Out-Null }; Set-ItemProperty $Key -Name AmbientLightingEnabled -Value 0 -Type DWord }
function Undo-Tweak { $b = Get-Backup; Set-ItemProperty $Key -Name AmbientLightingEnabled -Value $(if ($null -ne $b.v) { $b.v } else { 1 }) -Type DWord; Remove-Backup }
