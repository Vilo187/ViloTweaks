# Larger receive and send buffers, large send offload off.
# More buffers = fewer dropped packets at load peaks. LSO off = the CPU splits large sends itself.
$Want = [ordered]@{ '*ReceiveBuffers' = 2048; '*TransmitBuffers' = 1024; '*LsoV2IPv4' = 0; '*LsoV2IPv6' = 0 }
function Get-Target($p, $want) { if ($p.NumericParameterMaxValue -and $want -gt $p.NumericParameterMaxValue) { $p.NumericParameterMaxValue } else { $want } }
function Test-Tweak {
    $ads = @(Get-LanAdapters); if (-not $ads) { $global:Detail = 'No LAN adapter'; return $null }
    foreach ($ad in $ads) { foreach ($k in $Want.Keys) { $p = Get-NicKey $ad.Name $k; if ($p -and [int]$p.RegistryValue[0] -ne (Get-Target $p $Want[$k])) { return $false } } }
    $true
}
function Set-Tweak {
    $bk = @()
    foreach ($ad in Get-LanAdapters) {
        foreach ($k in $Want.Keys) {
            $p = Get-NicKey $ad.Name $k
            if ($p) {
                $bk += [ordered]@{ adapter = $ad.Name; key = $k; value = "$($p.RegistryValue[0])" }
                Set-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword $k -RegistryValue (Get-Target $p $Want[$k]) -NoRestart
            }
        }
        Restart-NetAdapter -Name $ad.Name
    }
    Save-Backup $bk
}
function Undo-Tweak { Undo-NicKeys @($Want.Keys) }
