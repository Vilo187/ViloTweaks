. (Join-Path $AppDir 'catalog\scripts\_timer.ps1')
function Test-Tweak { Test-TimerRes 5040 }
function Set-Tweak  { Set-TimerRes 5040 }
function Undo-Tweak { Undo-TimerRes }
