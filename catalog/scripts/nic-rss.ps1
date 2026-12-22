# Receive side scaling spreads network interrupts over several cores.
function Test-Tweak {
    $found = $false
    foreach ($ad in Get-LanAdapters) { $p = Get-NicKey $ad.Name '*RSS'; if ($p) { $found = $true; if ("$($p.RegistryValue[0])" -ne '1') { return $false } } }
    $found
}
function Set-Tweak {
    $bk = @()
    foreach ($ad in Get-LanAdapters) {
        $p = Get-NicKey $ad.Name '*RSS'
        if ($p) { $bk += [ordered]@{ adapter = $ad.Name; value = "$($p.RegistryValue[0])" }; Set-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword '*RSS' -RegistryValue 1 }
    }
    Save-Backup $bk
}
function Undo-Tweak {
    $bk = Get-Backup
    if ($bk) { foreach ($b in @($bk)) { Set-NetAdapterAdvancedProperty -Name $b.adapter -RegistryKeyword '*RSS' -RegistryValue $b.value } }
    Remove-Backup
}
