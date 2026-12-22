$Patterns = @('Microsoft.Copilot', 'Microsoft.Windows.Ai.Copilot.Provider', 'MicrosoftWindows.Client.WebExperience')
function Test-Tweak { Test-AppsRemoved $Patterns }
function Set-Tweak  { Remove-Apps $Patterns }
function Undo-Tweak { Undo-Apps }
