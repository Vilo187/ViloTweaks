$Patterns = @('Microsoft.YourPhone')
function Test-Tweak { Test-AppsRemoved $Patterns }
function Set-Tweak  { Remove-Apps $Patterns }
function Undo-Tweak { Undo-Apps }
