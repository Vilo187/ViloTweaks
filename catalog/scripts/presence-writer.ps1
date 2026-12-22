$Sub = 'SOFTWARE\Microsoft\WindowsRuntime\ActivatableClassId\Windows.Gaming.GameBar.PresenceServer.Internal.PresenceWriter'
function Test-Tweak { (Get-ItemProperty "HKLM:\$Sub" -ErrorAction SilentlyContinue).ActivationType -eq 0 }
function Grant-AdminOwnership {
    # The key belongs to TrustedInstaller: hand it to the administrators and grant full access
    Add-Type @'
using System; using System.Runtime.InteropServices;
public class JtPriv {
  [DllImport("advapi32.dll", SetLastError=true)] static extern bool OpenProcessToken(IntPtr h, int a, out IntPtr t);
  [DllImport("advapi32.dll", SetLastError=true)] static extern bool LookupPrivilegeValue(string s, string n, out long l);
  [DllImport("advapi32.dll", SetLastError=true)] static extern bool AdjustTokenPrivileges(IntPtr t, bool d, ref TP n, int l, IntPtr p, IntPtr r);
  [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
  [StructLayout(LayoutKind.Sequential, Pack=1)] struct TP { public int C; public long L; public int A; }
  public static void On(string n) { IntPtr t; OpenProcessToken(GetCurrentProcess(), 0x28, out t); TP p; p.C = 1; p.A = 2; LookupPrivilegeValue(null, n, out p.L); AdjustTokenPrivileges(t, false, ref p, 0, IntPtr.Zero, IntPtr.Zero); }
}
'@ -ErrorAction SilentlyContinue
    [JtPriv]::On('SeTakeOwnershipPrivilege'); [JtPriv]::On('SeRestorePrivilege')
    $admins = New-Object System.Security.Principal.SecurityIdentifier('S-1-5-32-544')
    $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($Sub, 'ReadWriteSubTree', 'TakeOwnership')
    $acl = $k.GetAccessControl('None'); $acl.SetOwner($admins); $k.SetAccessControl($acl); $k.Close()
    $k = [Microsoft.Win32.Registry]::LocalMachine.OpenSubKey($Sub, 'ReadWriteSubTree', 'ChangePermissions')
    $acl = $k.GetAccessControl(); $acl.SetAccessRule((New-Object System.Security.AccessControl.RegistryAccessRule($admins, 'FullControl', 'Allow'))); $k.SetAccessControl($acl); $k.Close()
}
function Set-Tweak {
    Grant-AdminOwnership
    Set-ItemProperty "HKLM:\$Sub" -Name ActivationType -Value 0 -Type DWord
    Get-Process GameBarPresenceWriter -ErrorAction SilentlyContinue | Stop-Process -Force
}
function Undo-Tweak {
    Grant-AdminOwnership
    Set-ItemProperty "HKLM:\$Sub" -Name ActivationType -Value 1 -Type DWord
}
