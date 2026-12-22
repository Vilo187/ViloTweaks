# Builds ViloTweaks and packs it as dist\ViloTweaks.zip. Needs the .NET 10 SDK.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-Dotnet { dotnet @args; if ($LASTEXITCODE) { throw "dotnet $($args[0]) failed" } }

# 1. The small timer program, used by the "Timer resolution" tweak
Invoke-Dotnet build timer\ViloTimer.csproj -c Release -o timer\bin\out
Copy-Item timer\bin\out\ViloTimer.exe catalog\tools\ -Force

# 2. The app as a single file that needs no installed .NET
if (Test-Path publish) { Remove-Item publish -Recurse -Force }
Invoke-Dotnet publish ViloTweaks.csproj -c Release -o publish

# 3. The ZIP
New-Item -ItemType Directory dist -Force | Out-Null
Compress-Archive publish\ViloTweaks.exe, publish\catalog, README.md, LICENSE -DestinationPath dist\ViloTweaks.zip -Force
Write-Host "Done: $PSScriptRoot\dist\ViloTweaks.zip"