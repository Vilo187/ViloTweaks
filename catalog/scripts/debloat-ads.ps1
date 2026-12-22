$Patterns = @('Microsoft.MicrosoftSolitaireCollection', 'king.com.*', '*CandyCrush*', 'Clipchamp.Clipchamp', 'Microsoft.BingNews', 'Microsoft.BingWeather', 'Microsoft.BingSearch', 'Microsoft.Getstarted', 'Microsoft.GetHelp', 'Microsoft.MicrosoftOfficeHub', 'Microsoft.People', 'Microsoft.WindowsFeedbackHub', 'Microsoft.WindowsMaps', 'Microsoft.Todos', 'Microsoft.PowerAutomateDesktop', 'Microsoft.Windows.DevHome', 'Microsoft.MixedReality.Portal', 'Microsoft.SkypeApp', 'Microsoft.Wallet', 'Microsoft.549981C3F5F10', '*Disney*', '*Spotify*', '*TikTok*', '*Instagram*', '*Facebook*', '*LinkedIn*', '*AmazonVideo*')
function Test-Tweak { Test-AppsRemoved $Patterns }
function Set-Tweak  { Remove-Apps $Patterns }
function Undo-Tweak { Undo-Apps }
