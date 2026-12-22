# Otherwise NTFS writes the time of the last access on reads.
function Test-Tweak {
    $o = fsutil behavior query disablelastaccess 2>$null | Out-String
    $on = $o -match '=\s*(1|3)\b'
    $global:Detail = if ($on) { 'Timestamps off' } else { 'Timestamps are written on every read' }
    $on
}
function Set-Tweak  { fsutil behavior set disablelastaccess 1 | Out-Null; if ($LASTEXITCODE) { throw 'fsutil failed' } }
function Undo-Tweak { fsutil behavior set disablelastaccess 2 | Out-Null }
