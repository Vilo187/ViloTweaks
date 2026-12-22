function Test-Tweak { [bool]((netsh interface teredo show state) -match ':\s*(disabled|deaktiviert)') }
function Set-Tweak  { netsh interface teredo set state disabled | Out-Null }
function Undo-Tweak { netsh interface teredo set state default | Out-Null }