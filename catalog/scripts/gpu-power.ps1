# AMD graphics card at its highest clock state all the time.
# Turns off power and clock gating, deep sleep, ULPS and dynamic P-states in the driver. Works after a restart.
# A driver update or the AMD Cleanup Utility resets everything, just apply again.
$Class = 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}'
$Values = [ordered]@{
    PP_ForceHighDPMLevel = 1; PP_Force3DPerformanceMode = 1; DisableDynamicPstate = 1; PP_SclkDeepSleepDisable = 1
    PP_DisableVoltageIsland = 1; EnableUlps = 0; PP_GPUPowerDownEnabled = 0; DisablePowerGating = 1
    DisableCpPowerGating = 1; DisableAcpPowerGating = 1; DisableDrmdmaPowerGating = 1
    DisableDynamicGfxMGPowerGating = 1; DisableGDSPowerGating = 1; DisableGFXPipelinePowerGating = 1
    DisableQuickGfxMGPowerGating = 1; DisableStaticGfxMGPowerGating = 1; DisableXdmaPowerGating = 1
    DisableSAMUPowerGating = 1; DisableVCEPowerGating = 1; DisableUVDPowerGatingDynamic = 1
    EnableUvdClockGating = 0; EnableVceSwClockGating = 0; EnableGfxClockGatingThruSmu = 0
    EnableSysClockGatingThruSmu = 0; IRQMgrDisableIHClockGating = 1; swGcClockGatingMask = 0
    swGcClockGatingOverride = 1; DisableRomMediumGrainClockGating = 1; DisableRomMGCGClockGating = 1
    DisableSamuClockGating = 1; DisableSysClockGating = 1; DisableVceClockGating = 1
    DisableGfxCoarseGrainClockGating = 1; DisableGfxMediumGrainClockGating = 1
    DisableMcMediumGrainClockGating = 1; DisableNbioMediumGrainClockGating = 1; DisableGfxClockGating = 1
    DalDisableClockGating = 1; DalFineGrainClockGating = 1; DisableGfxCoarseGrainLightSleep = 1
    DisableGfxCpLightSleep = 1; DisableGfxMediumGrainLightSleep = 1; DisableGfxRlcLightSleep = 1
    DisableDrmLightSleep = 1; KMD_RadeonBoostEnabled = 0; DisableGfx3DCGLS = 1; DisableGfxCGTS = 1
    DisableGfxCGTS_LS = 1; DisableGfxMGCGPerfMon = 1; DisableDrmdmaMGCG = 1; DisableDrmMGCG = 1
    DisableGfx3DCGCG = 1; DisableAllClockGating = 1; DisableGfxPGCondClearStateWA = 1; DisableGfxCGPowerGating = 1
    DisableUVDPowerGating = 1; DisableXdmaSclkGating = 1; DalPSRSkipCRTCPowerDown = 0; DisableAspmSWL1 = 1
    DisableAspmL0s = 1; DisableAspmL1 = 1; EnableAspmL0s = 0; EnableAspmL1 = 0; EnableAspmL1SS = 0
    AspmL0sTimeout = 0; AspmL1Timeout = 0; DisableClkReqSupport = 1; DisableFBCSupport = 1
    DisableForceUvdToSclk = 1; PipeTilingDowngrade = 0; GroupSizeDowngrade = 0; RowTilingDowngrade = 0
    SampleSplitDowngrade = 0; EnableSpreadSpectrum = 0
}
# Only the dedicated AMD card, not the graphics unit in the CPU
function Get-GpuKeys {
    Get-ChildItem $Class -ErrorAction SilentlyContinue | Where-Object PSChildName -match '^\d{4}$' | ForEach-Object {
        $prov = $_.GetValue('ProviderName'); $desc = $_.GetValue('DriverDesc')
        if ($prov -match 'AMD|Advanced Micro' -and $desc -match 'Radeon' -and $desc -notmatch 'Radeon\(TM\) Graphics$') {
            [pscustomobject]@{ Path = $_.PSPath; Name = $desc }
        }
    }
}
function Test-Tweak {
    $g = @(Get-GpuKeys); if (-not $g) { $global:Detail = 'No dedicated AMD graphics card found'; return $null }
    $global:Detail = ($g.Name -join ', ')
    foreach ($k in $g) { $r = Get-Item $k.Path; foreach ($n in $Values.Keys) { if ($r.GetValue($n) -ne $Values[$n]) { return $false } } }
    $true
}
function Set-Tweak {
    $g = @(Get-GpuKeys); if (-not $g) { throw 'No dedicated AMD graphics card found' }
    $bk = @()
    foreach ($k in $g) {
        $r = Get-Item $k.Path
        $old = [ordered]@{}; foreach ($n in $Values.Keys) { $old[$n] = $r.GetValue($n) }
        $bk += [ordered]@{ path = $k.Path; values = $old }
        foreach ($n in $Values.Keys) { New-ItemProperty $k.Path -Name $n -Value $Values[$n] -PropertyType DWord -Force | Out-Null }
    }
    Save-Backup $bk
    "Set for: $(($g.Name) -join ', '). Takes effect after restart."
}
function Undo-Tweak {
    $bk = Get-Backup
    if ($bk) {
        foreach ($b in @($bk)) {
            foreach ($prop in $b.values.PSObject.Properties) {
                if ($null -eq $prop.Value) { Remove-ItemProperty $b.path -Name $prop.Name -ErrorAction SilentlyContinue }
                else { New-ItemProperty $b.path -Name $prop.Name -Value $prop.Value -PropertyType DWord -Force | Out-Null }
            }
        }
    } else {
        # No backup (e.g. set by another tool): remove the values, the driver then uses its defaults
        foreach ($k in Get-GpuKeys) { foreach ($n in $Values.Keys) { Remove-ItemProperty $k.Path -Name $n -ErrorAction SilentlyContinue } }
    }
    Remove-Backup
}
