# Shared logic of the power plans. All of them keep one backup, so switching between them never loses the original plan.
$PlanFile = Join-Path $DataDir 'power-plan.json'

# Processor values that depend on the chip. Everything else comes from plan-settings.csv.
$Cpu = '54533251-82be-4824-96c1-47b60b740d00'
$PlanKinds = @{
    # X3D with one chiplet: cores never park, the chip picks its clock by itself
    'x3d'  = @{ Name = 'Vilo Performance'; Base = '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c'; Skip = @(); Extra = @{} }
    # other Ryzen: also asks for the full clock all the time
    'ryzen' = @{ Name = 'Vilo Performance Ryzen'; Base = '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c'; Skip = @(); Extra = @{
        '36687f9e-e3a5-4dbf-b1dc-15eb381c6863' = 0      # energy preference: performance only
        '893dee8e-2bef-41e0-89c6-b55d0929964c' = 100 } } # minimum processor state
    # two chiplets with core parking: processor, interrupt steering, plan type and overlay stay as in Balanced, the AMD driver relies on them
    'dual' = @{ Name = 'Vilo Performance Dual CCD'; Base = '381b4222-f694-41f0-9685-ff5bb260df2e'; Extra = @{}
        Skip = @($Cpu, '48672f38-7a9a-4bb2-8bf8-3d85be19de4e', '245d8541-3943-4422-b025-13a784f679b7', 'c763b4ec-0e50-4b6b-9bed-2b92a6ee884e') }
    # Intel: like High performance, thread scheduling stays with Windows. Parking, energy preference and minimum state are set for both
    # core types (the second value is for the P-cores), because High performance alone does not always keep them awake.
    'intel' = @{ Name = 'Vilo Performance Intel'; Base = '8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c'; Skip = @($Cpu, '48672f38-7a9a-4bb2-8bf8-3d85be19de4e'); Extra = @{
        '0cc5b647-c1df-4637-891a-dec35c318583' = 100
        '0cc5b647-c1df-4637-891a-dec35c318584' = 100
        '36687f9e-e3a5-4dbf-b1dc-15eb381c6863' = 0
        '36687f9e-e3a5-4dbf-b1dc-15eb381c6864' = 0
        '893dee8e-2bef-41e0-89c6-b55d0929964c' = 100
        '893dee8e-2bef-41e0-89c6-b55d0929964d' = 100 } }
}

function Get-ActivePlan {
    $l = "$(powercfg /getactivescheme)"
    [pscustomobject]@{ Guid = [regex]::Match($l, '[0-9a-f]{8}-[0-9a-f-]{27}').Value; Name = [regex]::Match($l, '\((.*)\)').Groups[1].Value }
}
function Test-Plan($Kind) {
    $n = (Get-ActivePlan).Name
    if ($n) { $global:Detail = "Active: $n" }
    if ($Kind -eq 'dual' -and $n -eq $PlanKinds[$Kind].Name) { $global:Detail += '. To check it, start a game and open Resource Monitor: half of the cores should be parked.' }
    $n -eq $PlanKinds[$Kind].Name -or ($Kind -eq 'x3d' -and $n -match 'Ultimate Performance')
}
# The Windows plan may have been changed by other tools. Puts its processor values in the copy back to what Windows and the chipset driver intend.
function Reset-CpuValues($Guid, $bal) {
    $power = 'HKLM:\SYSTEM\CurrentControlSet\Control\Power'
    foreach ($c in @(Get-ChildItem "$power\User\PowerSchemes\$bal\$Cpu" -ErrorAction SilentlyContinue)) {
        $d = Get-ItemProperty "$power\PowerSettings\$Cpu\$($c.PSChildName)\DefaultPowerSchemeValues\$bal" -ErrorAction SilentlyContinue
        if (-not $d) { continue }
        $ac = if ($null -ne $d.ProvAcSettingIndex) { $d.ProvAcSettingIndex } else { $d.ACSettingIndex }
        if ($null -ne $ac) { powercfg /setacvalueindex $Guid $Cpu $c.PSChildName $ac 2>$null | Out-Null }
    }
}
function Set-Plan($Kind) {
    $k = $PlanKinds[$Kind]
    $b = if (Test-Path $PlanFile) { Get-Content $PlanFile -Raw | ConvertFrom-Json } else { $null }
    $active = Get-ActivePlan
    $guid = [guid]::NewGuid().ToString()
    powercfg /duplicatescheme $k.Base $guid | Out-Null
    if ($LASTEXITCODE) { throw 'Windows could not create the power plan. The Balanced or High performance plan it is based on is missing.' }
    foreach ($r in (Import-Csv (Join-Path $AppDir 'catalog\power\plan-settings.csv'))) {
        if ($k.Skip -contains $r.Subgroup -or $k.Skip -contains $r.Setting) { continue }
        powercfg /setacvalueindex $guid $r.Subgroup $r.Setting $r.AC 2>$null | Out-Null
        powercfg /setdcvalueindex $guid $r.Subgroup $r.Setting $r.DC 2>$null | Out-Null
    }
    if ($k.Skip -contains $Cpu) { Reset-CpuValues $guid $k.Base }
    foreach ($s in $k.Extra.Keys) { powercfg /setacvalueindex $guid $Cpu $s $k.Extra[$s] 2>$null | Out-Null }
    powercfg /changename $guid $k.Name 'VILO Tweaks' | Out-Null
    powercfg /setactive $guid | Out-Null
    if ((Get-ActivePlan).Guid -ne $guid) { powercfg /delete $guid | Out-Null; throw 'Windows did not switch to the new power plan.' }
    # keep the plan from before the first change, remove the one this replaces
    $old = if ($b -and $b.old) { $b.old } else { $active.Guid }
    if ($b -and $b.plan -and $b.plan -ne $guid) { powercfg /delete $b.plan 2>$null | Out-Null }
    @{ old = $old; plan = $guid } | ConvertTo-Json | Set-Content $PlanFile -Encoding UTF8
}
function Undo-Plan {
    $b = if (Test-Path $PlanFile) { Get-Content $PlanFile -Raw | ConvertFrom-Json } else { $null }
    if ($b -and $b.old) { powercfg /setactive $b.old 2>$null | Out-Null }
    if (-not $b -or -not $b.old -or (Get-ActivePlan).Guid -ne $b.old) { powercfg /setactive 381b4222-f694-41f0-9685-ff5bb260df2e | Out-Null }   # Balanced
    if ($b -and $b.plan) { powercfg /delete $b.plan 2>$null | Out-Null }
    Remove-Item $PlanFile -ErrorAction SilentlyContinue
}