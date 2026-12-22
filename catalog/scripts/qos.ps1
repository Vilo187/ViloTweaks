function Test-Tweak { [bool](Get-NetQosPolicy -ErrorAction SilentlyContinue | Where-Object Name -like '*-CS2') }
function Set-Tweak {
    $k = 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\QoS'
    if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }
    Set-ItemProperty $k -Name 'Do not use NLA' -Value '1' -Type String
    New-NetQosPolicy -Name 'Vilo-CS2' -AppPathNameMatchCondition 'cs2.exe' -DSCPAction 46 -NetworkProfile All | Out-Null
}
function Undo-Tweak { Get-NetQosPolicy -ErrorAction SilentlyContinue | Where-Object Name -like '*-CS2' | Remove-NetQosPolicy -Confirm:$false }
