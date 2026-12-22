. (Join-Path $AppDir 'catalog\scripts\_timer.ps1')
function Test-Tweak { Test-TimerRes 10000 }
function Set-Tweak  { Set-TimerRes 10000 }
function Undo-Tweak { Undo-TimerRes }
