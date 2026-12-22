# Audio buffer at the driver minimum: a background helper uses
# IAudioClient3 to open a shared mode stream with the smallest period. While it runs, the whole audio engine uses
# that period, usually 3 ms instead of 10 ms. The helper is ViloTweaks.exe --helper and starts at logon.
$Task = 'Vilo-Helper'
$Cfg = Join-Path $DataDir 'helper.cfg'
function Get-Cfg { $h = @{ audio = '0' }; if (Test-Path $Cfg) { foreach ($l in Get-Content $Cfg) { $i = $l.IndexOf('='); if ($i -gt 0) { $h[$l.Substring(0, $i)] = $l.Substring($i + 1) } } }; $h }
function Test-Tweak {
    $st = Join-Path $env:LOCALAPPDATA 'ViloTweaks\helper-status.txt'
    if (Test-Path $st) { $global:Detail = (Get-Content $st -Raw).Trim() }
    (Get-Cfg).audio -eq '1' -and [bool](Get-ScheduledTask -TaskName 'Vilo-Hel*' -ErrorAction SilentlyContinue)
}
function Set-Tweak {
    New-Item -ItemType Directory -Force $ToolsDir | Out-Null
    Get-Process ViloTweaks -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$ToolsDir*" } | Stop-Process -Force
    Copy-Tool (Join-Path $AppDir 'ViloTweaks.exe') (Join-Path $ToolsDir 'ViloTweaks.exe')
    "run=1`r`naudio=1" | Set-Content $Cfg -Encoding ASCII
    $user = (Get-CimInstance Win32_ComputerSystem).UserName; if (-not $user) { $user = "$env:USERDOMAIN\$env:USERNAME" }
    $act = New-ScheduledTaskAction -Execute (Join-Path $ToolsDir 'ViloTweaks.exe') -Argument '--helper'
    $trg = New-ScheduledTaskTrigger -AtLogOn -User $user
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -Priority 4
    $pri = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    Get-ScheduledTask -TaskName 'Vilo-Hel*' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false   # also the name used by early versions
    Register-ScheduledTask -TaskName $Task -Action $act -Trigger $trg -Settings $set -Principal $pri -Force | Out-Null
    Start-ScheduledTask -TaskName $Task
    'Audio helper running'
}
function Undo-Tweak {
    "run=0`r`naudio=0" | Set-Content $Cfg -Encoding ASCII
    Start-Sleep -Seconds 3
    Get-Process ViloTweaks -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$ToolsDir*" } | Stop-Process -Force
    Get-ScheduledTask -TaskName 'Vilo-Hel*' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false
}
