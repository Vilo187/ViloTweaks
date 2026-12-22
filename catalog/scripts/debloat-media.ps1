$Patterns = @('Microsoft.ZuneVideo', 'Microsoft.WindowsSoundRecorder', 'Microsoft.WindowsAlarms', 'MicrosoftCorporationII.QuickAssist', 'MicrosoftCorporationII.MicrosoftFamily')
function Test-Tweak { Test-AppsRemoved $Patterns }
function Set-Tweak  { Remove-Apps $Patterns }
function Undo-Tweak { Undo-Apps }
