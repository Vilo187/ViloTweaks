# Turns off useless Windows tasks (a curated list, nothing is deleted).
$List = @(
 'Application Experience\*','AccountHealth\*','AppListBackup\*','CloudExperienceHost\*','CloudRestore\*','ConsentUX\UnifiedConsent\*',
 'Device Information\*','Diagnosis\*','DiskFootprint\Diagnostics','Flighting\FeatureConfig\*','Flighting\OneSettings\*',
 'input\*Sync*','input\syncpensettings','input\InputSettingsRestoreDataAvailable','International\Synchronize Language Settings',
 'Location\*','Maintenance\WinSAT','Management\Provisioning\Cellular','Maps\*','MemoryDiagnostic\*','PerformanceTrace\*',
 'Power Efficiency Diagnostics\*','Printing\EduPrintProv','Shell\FamilySafety*','Shell\ThemesSyncedImageDownload',
 'Sustainability\*','Sysmain\*','Windows Error Reporting\*','Windows Media Sharing\*','WwanSvc\*','Work Folders\*',
 'DUSM\*','UPnP\*','Feedback\Siuf\*','Customer Experience Improvement Program\*','Autochk\*','Kernel\La57Cleanup',
 'PCRPF\*','Hotpatch\*','Bluetooth\UninstallDeviceTask','USB\Usb-Notifications','WDI\ResolutionHost'
)
function Get-Targets {
    $all = Get-ScheduledTask -TaskPath '\Microsoft\*' -ErrorAction SilentlyContinue
    $all += Get-ScheduledTask -TaskName 'XblGameSaveTask' -ErrorAction SilentlyContinue
    $all | Where-Object { $rel = ($_.TaskPath -replace '^\\Microsoft\\Windows\\', '') + $_.TaskName; foreach ($p in $List) { if ($rel -like $p) { return $true } }; $_.TaskName -eq 'XblGameSaveTask' }
}
function Test-Tweak {
    $on = @(Get-Targets | Where-Object State -ne 'Disabled')
    $global:Detail = if ($on) { "$($on.Count) useless tasks active" } else { 'All useless tasks off' }
    -not $on
}
function Set-Tweak {
    $on = @(Get-Targets | Where-Object State -ne 'Disabled')
    $prev = @(Get-Backup)
    Remove-Backup; Save-Backup @(@($prev | Where-Object { $_ }) + @($on | ForEach-Object { "$($_.TaskPath)|$($_.TaskName)" }) | Select-Object -Unique)
    $n = 0; foreach ($t in $on) { try { Disable-ScheduledTask -TaskPath $t.TaskPath -TaskName $t.TaskName -ErrorAction Stop | Out-Null; $n++ } catch { } }
    "$n of $($on.Count) tasks disabled"
}
function Undo-Tweak {
    foreach ($e in @(Get-Backup)) { if (-not $e) { continue }; $p, $n = $e -split '\|', 2; Enable-ScheduledTask -TaskPath $p -TaskName $n -ErrorAction SilentlyContinue | Out-Null }
    Remove-Backup
}
