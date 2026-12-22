function Set-Tweak {
    $n = 0
    foreach ($d in @($env:TEMP, "$env:windir\Temp", "$env:LOCALAPPDATA\CrashDumps")) {
        if (Test-Path $d) {
            Get-ChildItem $d -Force -ErrorAction SilentlyContinue | ForEach-Object {
                try { Remove-Item $_.FullName -Recurse -Force -ErrorAction Stop; $n++ } catch { }
            }
        }
    }
    "$n entries deleted (files in use stay)"
}
