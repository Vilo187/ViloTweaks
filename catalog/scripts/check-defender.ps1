function Test-Tweak { [bool](Get-MpComputerStatus -ErrorAction SilentlyContinue).RealTimeProtectionEnabled }
