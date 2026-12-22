# Interrupt affinity: USB controller -> CPU 6, network -> CPU 8, HD audio bus -> CPU 10
$Map = @(
    @{ Class = 'USB';    Pattern = 'xHCI|eXtensible Host';           Cpu = 6 },
    @{ Class = 'Net';    Pattern = 'Ethernet|GbE|Wi-Fi|Wireless';    Cpu = 8 },
    @{ Class = 'System'; Pattern = 'High Definition Audio';          Cpu = 10 }
)
function Get-Targets {
    $pci = Get-PnpDevice -PresentOnly | Where-Object { $_.InstanceId -like 'PCI\*' }
    foreach ($m in $Map) {
        foreach ($d in ($pci | Where-Object { $_.Class -eq $m.Class -and $_.FriendlyName -match $m.Pattern })) {
            [pscustomobject]@{ Key = "HKLM:\SYSTEM\CurrentControlSet\Enum\$($d.InstanceId)\Device Parameters\Interrupt Management\Affinity Policy"; Cpu = $m.Cpu; Name = $d.FriendlyName }
        }
    }
}
function Test-Tweak {
    if ([Environment]::ProcessorCount -lt 12) { return $false }
    $t = @(Get-Targets); if (-not $t) { return $false }
    foreach ($x in $t) {
        $p = Get-ItemProperty $x.Key -ErrorAction SilentlyContinue
        if (-not $p -or $p.DevicePolicy -ne 4 -or -not $p.AssignmentSetOverride) { return $false }
        $mask = [BitConverter]::ToUInt64(([byte[]]$p.AssignmentSetOverride + [byte[]](0,0,0,0,0,0,0,0))[0..7], 0)
        if ($mask -ne [uint64](1 -shl $x.Cpu)) { return $false }
    }
    $true
}
function Set-Tweak {
    if ([Environment]::ProcessorCount -lt 12) { throw 'Fewer than 12 threads: affinity not set.' }
    $bk = @()
    foreach ($x in Get-Targets) {
        $p = Get-ItemProperty $x.Key -ErrorAction SilentlyContinue
        $bk += [ordered]@{ key = $x.Key; existed = [bool]$p; policy = $p.DevicePolicy; mask = if ($p.AssignmentSetOverride) { [Convert]::ToBase64String([byte[]]$p.AssignmentSetOverride) } else { $null } }
        New-Item -Path $x.Key -Force | Out-Null
        Set-ItemProperty $x.Key -Name DevicePolicy -Value 4 -Type DWord
        Set-ItemProperty $x.Key -Name AssignmentSetOverride -Value ([BitConverter]::GetBytes([uint64](1 -shl $x.Cpu))) -Type Binary
    }
    Save-Backup $bk
}
function Undo-Tweak {
    $bk = Get-Backup
    if ($bk) {
        foreach ($b in @($bk)) {
            if ($null -ne $b.policy) { Set-ItemProperty $b.key -Name DevicePolicy -Value $b.policy -Type DWord } else { Remove-ItemProperty $b.key -Name DevicePolicy -ErrorAction SilentlyContinue }
            if ($b.mask) { Set-ItemProperty $b.key -Name AssignmentSetOverride -Value ([Convert]::FromBase64String($b.mask)) -Type Binary } else { Remove-ItemProperty $b.key -Name AssignmentSetOverride -ErrorAction SilentlyContinue }
        }
    } else {
        foreach ($x in Get-Targets) { Remove-ItemProperty $x.Key -Name DevicePolicy, AssignmentSetOverride -ErrorAction SilentlyContinue }
    }
    Remove-Backup
}
