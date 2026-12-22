# Shared timer logic: ViloTimer.exe as a task at logon. $Res in units of 100 ns (5070 = 0.507 ms).
$TimerTask = 'Vilo-TimerResolution'
function Get-TimerArg {
    $t = Get-ScheduledTask -TaskName $TimerTask -ErrorAction SilentlyContinue | Where-Object State -ne 'Disabled' | Select-Object -First 1
    if ($t) { return "$($t.Actions[0].Arguments)" }
    $lnk = Get-ChildItem "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup" -Filter '*SetTimerResolution*' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($lnk) { try { return (New-Object -ComObject WScript.Shell).CreateShortcut($lnk.FullName).Arguments } catch { return '' } }
    $run = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run' -ErrorAction SilentlyContinue).TimerResolution
    if ($run) { return "$run" }
    $null
}
function Test-TimerRes($Res) {
    $a = Get-TimerArg
    if ($null -eq $a) { $global:Detail = 'No timer at logon'; return $false }
    $m = [regex]::Match($a, '--resolution\s+(\d+)')
    $v = if ($m.Success) { [int]$m.Groups[1].Value } else { 0 }
    $global:Detail = if ($v) { 'At logon: {0:0.000} ms' -f ($v / 10000) } else { 'Logon entry without value' }
    $v -eq $Res
}
function Set-TimerRes($Res) {
    New-Item -ItemType Directory -Force $ToolsDir | Out-Null
    # remove other timer tools so that only one runs
    Get-ChildItem "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup" -Filter '*SetTimerResolution*' -ErrorAction SilentlyContinue | Remove-Item -Force
    Get-Process ViloTimer, SetTimerResolution -ErrorAction SilentlyContinue | Stop-Process -Force
    Copy-Tool (Join-Path $AppDir 'catalog\tools\ViloTimer.exe') $ToolsDir   # only after the old timer has ended
    $user = (Get-CimInstance Win32_ComputerSystem).UserName; if (-not $user) { $user = "$env:USERDOMAIN\$env:USERNAME" }
    $act = New-ScheduledTaskAction -Execute "$ToolsDir\ViloTimer.exe" -Argument "--resolution $Res"
    $trg = New-ScheduledTaskTrigger -AtLogOn -User $user
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -Priority 4
    $pri = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName $TimerTask -Action $act -Trigger $trg -Settings $set -Principal $pri -Force | Out-Null
    Start-ScheduledTask -TaskName $TimerTask
    'Timer {0:0.000} ms set up and started' -f ($Res / 10000)
}
function Undo-TimerRes {
    Unregister-ScheduledTask -TaskName $TimerTask -Confirm:$false -ErrorAction SilentlyContinue
    Get-ChildItem "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup" -Filter '*SetTimerResolution*' -ErrorAction SilentlyContinue | Remove-Item
    Get-Process ViloTimer, SetTimerResolution -ErrorAction SilentlyContinue | Stop-Process -Force
}
