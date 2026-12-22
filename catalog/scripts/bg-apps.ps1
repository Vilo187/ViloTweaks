# Chat, browser and launcher web views: below normal CPU priority and, if there is one, the integrated GPU.
# Launchers themselves (steam.exe, EpicGamesLauncher.exe ...) stay untouched: games would inherit the low priority.
$Ifeo = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options'
$Gpu  = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
$Exe  = 'Discord.exe', 'steamwebhelper.exe', 'EpicWebHelper.exe', 'Spotify.exe', 'chrome.exe', 'msedge.exe', 'brave.exe', 'firefox.exe', 'opera.exe'
function Get-AppPaths {
    $pf = ${env:ProgramFiles}; $x86 = ${env:ProgramFiles(x86)}
    $steam = (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction SilentlyContinue).InstallPath
    $c = @(
        Get-ChildItem "$env:LOCALAPPDATA\Discord\app-*\Discord.exe" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime | Select-Object -Last 1 -ExpandProperty FullName
        if ($steam) { Get-ChildItem "$steam\bin\cef\*\steamwebhelper.exe" -ErrorAction SilentlyContinue | ForEach-Object FullName }
        Get-ChildItem "$pf\Epic Games\Launcher\Engine\Binaries\Win64\EpicWebHelper.exe", "$x86\Epic Games\Launcher\Engine\Binaries\Win64\EpicWebHelper.exe" -ErrorAction SilentlyContinue | ForEach-Object FullName
        "$env:APPDATA\Spotify\Spotify.exe", "$pf\Google\Chrome\Application\chrome.exe", "$x86\Microsoft\Edge\Application\msedge.exe",
        "$pf\BraveSoftware\Brave-Browser\Application\brave.exe", "$pf\Mozilla Firefox\firefox.exe", "$env:LOCALAPPDATA\Programs\Opera GX\opera.exe"
    )
    @($c | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | ForEach-Object { $_ -replace '\\\\', '\' } | Select-Object -Unique)
}
function Test-TwoGpus {
    @(Get-CimInstance Win32_VideoController | Where-Object { $_.PNPDeviceID -like 'PCI\*' -and $_.Status -eq 'OK' }).Count -ge 2
}
function Get-Val($Key, $Name) { $k = Get-Item -LiteralPath $Key -ErrorAction SilentlyContinue; if ($k) { $k.GetValue($Name) } else { $null } }   # a real $null, otherwise the backup stores an empty object
function Test-Tweak {
    $two = Test-TwoGpus; $paths = Get-AppPaths
    $global:Detail = "$($paths.Count) apps found" + $(if ($two) { ', integrated GPU available' } else { ', no integrated GPU: priority only' })
    foreach ($e in $Exe) { if ((Get-Val "$Ifeo\$e\PerfOptions" 'CpuPriorityClass') -ne 5) { return $false } }
    if ($two) { foreach ($p in $paths) { if ("$(Get-Val $Gpu $p)" -notmatch 'GpuPreference=1') { return $false } } }
    $true
}
function Set-Tweak {
    $two = Test-TwoGpus; $paths = Get-AppPaths; $b = Get-Backup
    $cpu = @($b.cpu | Where-Object { $_ }); $gp = @($b.gpu | Where-Object { $_ })
    foreach ($e in $Exe) { if ($cpu.exe -notcontains $e) { $cpu += [pscustomobject]@{ exe = $e; old = Get-Val "$Ifeo\$e\PerfOptions" 'CpuPriorityClass' } } }
    if ($two) { foreach ($p in $paths) { if ($gp.path -notcontains $p) { $gp += [pscustomobject]@{ path = $p; old = Get-Val $Gpu $p } } } }
    Remove-Backup; Save-Backup @{ cpu = $cpu; gpu = $gp }
    foreach ($e in $Exe) {
        $k = "$Ifeo\$e\PerfOptions"; if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null }
        New-ItemProperty $k -Name CpuPriorityClass -Value 5 -PropertyType DWord -Force | Out-Null
    }
    if ($two) {
        if (-not (Test-Path $Gpu)) { New-Item $Gpu -Force | Out-Null }
        foreach ($p in $paths) { New-ItemProperty $Gpu -Name $p -Value 'GpuPreference=1;' -PropertyType String -Force | Out-Null }
    }
    'Restart the apps once'
}
function Undo-Tweak {
    $b = Get-Backup
    foreach ($e in $Exe) {
        $k = "$Ifeo\$e\PerfOptions"; $o = ($b.cpu | Where-Object exe -eq $e).old
        if (-not (Test-Path $k)) { continue }
        if ($null -ne $o) { Set-ItemProperty $k -Name CpuPriorityClass -Value ([int]$o) } else { Remove-ItemProperty $k -Name CpuPriorityClass -ErrorAction SilentlyContinue }
    }
    foreach ($g in @($b.gpu | Where-Object { $_ })) {
        if ($null -ne $g.old) { New-ItemProperty $Gpu -Name $g.path -Value $g.old -PropertyType String -Force | Out-Null } else { Remove-ItemProperty $Gpu -Name $g.path -ErrorAction SilentlyContinue }
    }
    Remove-Backup
}