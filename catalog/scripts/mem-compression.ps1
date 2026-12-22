# Memory compression off. With plenty of RAM this saves CPU work in the background. Works after a restart.
function Test-Tweak {
    try { $m = Get-MMAgent -ErrorAction Stop } catch { $global:Detail = 'Needs admin rights to check'; return $null }
    -not $m.MemoryCompression
}
function Set-Tweak  { Disable-MMAgent -MemoryCompression }
function Undo-Tweak { Enable-MMAgent -MemoryCompression }
