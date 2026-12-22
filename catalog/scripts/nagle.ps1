# Nagle off per network interface. CS2 and most shooters use UDP, where this has no effect.
$Base = 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces'
function Get-ActiveIfKeys {
    $ids = Get-LanAdapters | ForEach-Object { $_.InterfaceGuid }
    $ids | ForEach-Object { Join-Path $Base $_ } | Where-Object { Test-Path $_ }
}
function Test-Tweak {
    $k = @(Get-ActiveIfKeys); if (-not $k) { return $false }
    foreach ($p in $k) { $v = Get-ItemProperty $p; if ($v.TcpAckFrequency -ne 1 -or $v.TCPNoDelay -ne 1) { return $false } }
    $true
}
function Set-Tweak {
    foreach ($p in Get-ActiveIfKeys) {
        New-ItemProperty $p -Name TcpAckFrequency -Value 1 -PropertyType DWord -Force | Out-Null
        New-ItemProperty $p -Name TCPNoDelay -Value 1 -PropertyType DWord -Force | Out-Null
    }
}
function Undo-Tweak {
    foreach ($p in Get-ActiveIfKeys) { Remove-ItemProperty $p -Name TcpAckFrequency, TCPNoDelay -ErrorAction SilentlyContinue }
}
