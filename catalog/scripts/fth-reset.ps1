# Clears the list of programs the Fault Tolerant Heap already "repairs". Once listed, a game keeps running
# with the slower heap, even if FTH is turned off later.
function Set-Tweak {
    $n = @((Get-Item 'HKLM:\SOFTWARE\Microsoft\FTH\State' -ErrorAction SilentlyContinue).Property).Count
    rundll32.exe fthsvc.dll,FthSysprepSpecialize
    "FTH list cleared ($n entries)"
}
