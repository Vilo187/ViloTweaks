# Does the main monitor run at the highest refresh rate it offers at this resolution?
function Test-Tweak {
    Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class ViloDisp {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct DM {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dev; public ushort sv, dv, size, extra; public uint fields; public int x, y; public uint o, fo;
        public short color, duplex, yres, tt, collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string form;
        public ushort log; public uint bpp, w, h, flags, hz, i1, i2, i3, i4, r1, r2, pw, ph; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string d, int n, ref DM m);
    public static uint[] Read() {
        DM c = new DM(); c.size = (ushort)Marshal.SizeOf(typeof(DM)); if (!EnumDisplaySettingsW(null, -1, ref c)) return null;
        uint max = c.hz; for (int i = 0; ; i++) { DM m = new DM(); m.size = c.size; if (!EnumDisplaySettingsW(null, i, ref m)) break; if (m.w == c.w && m.h == c.h && m.hz > max) max = m.hz; }
        return new uint[] { c.w, c.h, c.hz, max }; }
}
"@ -ErrorAction SilentlyContinue
    $r = [ViloDisp]::Read(); if (-not $r) { return $null }
    $global:Detail = "$($r[0]) x $($r[1]) at $($r[2]) Hz, up to $($r[3]) Hz possible"
    $r[2] -ge ($r[3] - 1)
}