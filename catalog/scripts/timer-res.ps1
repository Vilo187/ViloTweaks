. (Join-Path $AppDir 'catalog\scripts\_timer.ps1')
function Test-Tweak { Test-TimerRes 5070 }
function Set-Tweak  { Set-TimerRes 5070 }
function Undo-Tweak { Undo-TimerRes }