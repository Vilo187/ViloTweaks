$IdleDisable = '5d76a2ca-e8c0-402f-a133-2158492d58ad'
function Test-Tweak { (Get-PowerValue 'SUB_PROCESSOR' $IdleDisable) -eq 1 }
function Set-Tweak  { powercfg /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR $IdleDisable 1 | Out-Null; powercfg /setactive SCHEME_CURRENT | Out-Null }
function Undo-Tweak { powercfg /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR $IdleDisable 0 | Out-Null; powercfg /setactive SCHEME_CURRENT | Out-Null }
