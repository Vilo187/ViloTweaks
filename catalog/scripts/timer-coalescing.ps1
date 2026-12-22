# Global timer coalescing off (TimerCoalescing = 16 zero bytes) and power event processor off.
$W = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows'
$P = 'HKLM:\SYSTEM\CurrentControlSet\Control\Power'
function Test-Tweak {
    $tc = (Get-Item $W).GetValue('TimerCoalescing'); $ep = (Get-Item $P).GetValue('EventProcessorEnabled')
    ($tc -is [byte[]]) -and -not ($tc | Where-Object { $_ }) -and $ep -eq 0
}
function Set-Tweak {
    Save-Backup @{ tc = (Get-Item $W).GetValue('TimerCoalescing'); ep = (Get-Item $P).GetValue('EventProcessorEnabled') }
    Set-ItemProperty $W -Name TimerCoalescing -Value ([byte[]]::new(16)) -Type Binary
    Set-ItemProperty $P -Name EventProcessorEnabled -Value 0 -Type DWord
}
function Undo-Tweak {
    $b = Get-Backup
    if ($b -and $b.tc) { Set-ItemProperty $W -Name TimerCoalescing -Value ([byte[]]@($b.tc)) -Type Binary } else { Remove-ItemProperty $W -Name TimerCoalescing -ErrorAction SilentlyContinue }
    if ($b -and $null -ne $b.ep) { Set-ItemProperty $P -Name EventProcessorEnabled -Value $b.ep -Type DWord } else { Remove-ItemProperty $P -Name EventProcessorEnabled -ErrorAction SilentlyContinue }
    Remove-Backup
}
