$Patterns = @('MSTeams', 'MicrosoftTeams', 'Microsoft.OutlookForWindows')
function Test-Tweak { Test-AppsRemoved $Patterns }
function Set-Tweak  { Remove-Apps $Patterns }
function Undo-Tweak { Undo-Apps }
