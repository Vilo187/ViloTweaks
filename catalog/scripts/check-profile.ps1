# Compares key latency settings with a fully tuned reference.
function Test-Tweak {
    $ok = @(); $bad = @()
    function C($name, $cond) { if ($cond) { $script:ok += $name } else { $script:bad += $name } }
    $script:ok = @(); $script:bad = @()
    C 'Power plan' ((powercfg /getactivescheme) -match 'Vilo Performance|Ultimate Performance')
    $k = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\kernel' -ErrorAction SilentlyContinue
    C 'Global timer' ($k.GlobalTimerResolutionRequests -eq 1)
    Add-Type -Namespace ViloQ -Name T -MemberDefinition '[DllImport("ntdll.dll")] public static extern int NtQueryTimerResolution(out uint a, out uint b, out uint c);' -ErrorAction SilentlyContinue
    $a = 0; $b = 0; $c = 0; [void][ViloQ.T]::NtQueryTimerResolution([ref]$a, [ref]$b, [ref]$c)
    C ('Timer {0:0.000} ms' -f ($c / 10000)) ($c -le 5100)
    $ps = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl').Win32PrioritySeparation
    C ('Time slices 0x{0:X2}' -f $ps) ($ps -in 0x24, 0x26, 0x2A)
    C 'SystemResponsiveness 10' ((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile').SystemResponsiveness -eq 10)
    C 'Chat and browsers on low priority' ((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\Discord.exe\PerfOptions' -ErrorAction SilentlyContinue).CpuPriorityClass -eq 5)
    C 'Game DVR off' ((Get-ItemProperty 'HKCU:\System\GameConfigStore' -ErrorAction SilentlyContinue).GameDVR_Enabled -eq 0)
    C 'Fast Startup off' ((Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' -ErrorAction SilentlyContinue).HiberbootEnabled -eq 0)
    $svc = 'Ndu', 'NdisCap', 'bam', 'DiagTrack', 'SysMain'
    $on = @($svc | Where-Object { (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$_" -ErrorAction SilentlyContinue).Start -lt 4 -and (Test-Path "HKLM:\SYSTEM\CurrentControlSet\Services\$_") })
    C 'Unneeded drivers off' (-not $on)
    $run = @(Get-Service | Where-Object Status -eq 'Running').Count
    C ("$run services running (target ~40)") ($run -le 50)
    $tk = @(Get-ScheduledTask -TaskPath '\Microsoft\*' -ErrorAction SilentlyContinue | Where-Object State -ne 'Disabled').Count
    C ("$tk Windows tasks active (target <80)") ($tk -le 80)
    $tc = (Get-Item 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows').GetValue('TimerCoalescing')
    C 'Timer coalescing off' ($tc -is [byte[]] -and -not ($tc | Where-Object { $_ }))
    $kt = (Get-Item 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\kernel').GetValue('SerializeTimerExpiration')
    C 'Kernel timers' ($kt -eq 2)
    try { $m = Get-MpComputerStatus -ErrorAction Stop; if ($m.RealTimeProtectionEnabled) { C 'Games excluded from Defender' (Test-Path (Join-Path $DataDir 'defender-games.json')) } } catch { }
    $global:Detail = "$($script:ok.Count) of $($script:ok.Count + $script:bad.Count) match" + $(if ($script:bad) { '. Still open: ' + ($script:bad -join ', ') } else { '' })
    -not $script:bad
}