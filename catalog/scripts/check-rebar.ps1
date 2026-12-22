# Resizable BAR: with it on, the graphics card exposes its whole memory to the CPU instead of a 256 MB window.
function Test-Tweak {
    Add-Type -TypeDefinition @"
using System; using System.Runtime.InteropServices;
public static class ViloBar {
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint dn, string id, uint f);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_First_Log_Conf(out IntPtr lc, uint dn, uint f);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Next_Res_Des(out IntPtr rd, IntPtr cur, uint type, out uint rid, uint f);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Res_Des_Data_Size(out uint s, IntPtr rd, uint f);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Res_Des_Data(IntPtr rd, byte[] b, uint l, uint f);
    public static ulong Largest(string id) {
        ulong max = 0; uint dn; if (CM_Locate_DevNodeW(out dn, id, 0) != 0) return 0; IntPtr lc; if (CM_Get_First_Log_Conf(out lc, dn, 2) != 0) return 0;
        foreach (uint t in new uint[] { 1, 7 }) { IntPtr cur = lc; for (int i = 0; i < 40; i++) { IntPtr rd; uint rid; if (CM_Get_Next_Res_Des(out rd, cur, t, out rid, 0) != 0) break;
            uint s; CM_Get_Res_Des_Data_Size(out s, rd, 0); byte[] b = new byte[Math.Max(s, 32)]; if (CM_Get_Res_Des_Data(rd, b, s, 0) == 0) { ulong n = BitConverter.ToUInt64(b, 16) - BitConverter.ToUInt64(b, 8) + 1; if (n > max) max = n; } cur = rd; } }
        return max; }
}
"@ -ErrorAction SilentlyContinue
    $best = $null
    foreach ($g in Get-CimInstance Win32_VideoController | Where-Object { $_.PNPDeviceID -like 'PCI\*' -and $_.Status -eq 'OK' }) {
        $mb = [math]::Round([ViloBar]::Largest($g.PNPDeviceID) / 1MB); if (-not $best -or $mb -gt $best.MB) { $best = @{ Name = $g.Name; MB = $mb } }
    }
    if (-not $best -or $best.MB -eq 0) { return $null }
    $global:Detail = "$($best.Name): $($best.MB) MB visible to the CPU"
    $best.MB -gt 256
}