function Test-Tweak {
    $cs = Get-CimInstance Win32_ComputerSystem
    $u  = Get-CimInstance Win32_PageFileUsage -ErrorAction SilentlyContinue | Select-Object -First 1
    $global:Detail = if ($u) { "$($u.Name), $([math]::Round($u.AllocatedBaseSize/1024,1)) GB" } else { 'No page file' }
    [bool]$cs.AutomaticManagedPagefile
}