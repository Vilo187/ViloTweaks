$Servers = '9.9.9.9','149.112.112.112'
function Test-Tweak {
    $ads = @(Get-LanAdapters | Where-Object Status -eq 'Up'); if (-not $ads) { return $false }
    foreach ($a in $ads) { if (((Get-DnsClientServerAddress -InterfaceAlias $a.Name -AddressFamily IPv4).ServerAddresses -join ',') -ne ($Servers -join ',')) { return $false } }
    $true
}
function Set-Tweak {
    $bk = @()
    foreach ($a in (Get-LanAdapters | Where-Object Status -eq 'Up')) {
        $bk += [ordered]@{ adapter = $a.Name; dns = ((Get-DnsClientServerAddress -InterfaceAlias $a.Name -AddressFamily IPv4).ServerAddresses -join ',') }
        Set-DnsClientServerAddress -InterfaceAlias $a.Name -ServerAddresses $Servers
    }
    Save-Backup $bk
}
function Undo-Tweak {
    $bk = Get-Backup
    foreach ($a in (Get-LanAdapters)) {
        $b = @($bk) | Where-Object adapter -eq $a.Name
        if ($b -and $b.dns -and $b.dns -ne ($Servers -join ',')) { Set-DnsClientServerAddress -InterfaceAlias $a.Name -ServerAddresses ($b.dns -split ',') }
        else { Set-DnsClientServerAddress -InterfaceAlias $a.Name -ResetServerAddresses }
    }
    Remove-Backup
}
