$Layers = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers'
$Gpu    = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
function Test-Tweak {
    $c = Get-Cs2Path; if (-not $c) { return $false }
    $l = (Get-ItemProperty $Layers -ErrorAction SilentlyContinue).$c
    $l -match 'DISABLEDXMAXIMIZEDWINDOWEDMODE'
}
function Set-Tweak {
    $c = Get-Cs2Path; if (-not $c) { throw 'CS2 not found (Steam libraries searched).' }
    foreach ($k in $Layers, $Gpu) { if (-not (Test-Path $k)) { New-Item $k -Force | Out-Null } }
    Save-Backup @{ path = $c; layer = (Get-ItemProperty $Layers).$c; gpu = (Get-ItemProperty $Gpu).$c }
    Set-ItemProperty $Layers -Name $c -Value '~ DISABLEDXMAXIMIZEDWINDOWEDMODE' -Type String
    Set-ItemProperty $Gpu    -Name $c -Value 'GpuPreference=2;' -Type String
}
function Undo-Tweak {
    $b = Get-Backup
    $c = if ($b) { $b.path } else { Get-Cs2Path }
    if (-not $c) { return }
    if ($b -and $b.layer) { Set-ItemProperty $Layers -Name $c -Value $b.layer } else { Remove-ItemProperty $Layers -Name $c -ErrorAction SilentlyContinue }
    if ($b -and $b.gpu)   { Set-ItemProperty $Gpu -Name $c -Value $b.gpu }      else { Remove-ItemProperty $Gpu -Name $c -ErrorAction SilentlyContinue }
    Remove-Backup
}
