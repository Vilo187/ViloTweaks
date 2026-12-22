function Test-Tweak {
    $opt = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control').SystemStartOptions
    $global:Detail = if ($opt -match 'USEPLATFORMCLOCK') { 'useplatformclock is set' } else { 'useplatformclock is not set' }
    -not ($opt -match 'USEPLATFORMCLOCK')
}