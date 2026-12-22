using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ViloTimer
{
    /// Keeps the Windows timer at a fine resolution for as long as it runs.
    /// Usage: ViloTimer.exe --resolution 5040   (units of 100 ns, 5040 = 0.504 ms)
    static class Program
    {
        [DllImport("ntdll.dll")]
        static extern int NtSetTimerResolution(uint desired, bool set, out uint current);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottling info, int size);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [StructLayout(LayoutKind.Sequential)]
        struct PowerThrottling { public uint Version, ControlMask, StateMask; }

        const int ProcessPowerThrottling = 4;
        const uint IgnoreTimerResolution = 4;

        static int Main(string[] args)
        {
            uint res = 0;
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "--resolution") uint.TryParse(args[i + 1], out res);
            if (res < 5000 || res > 156250) return 1;

            // Windows 11 ignores the request of programs without a visible window unless they opt out
            var p = new PowerThrottling { Version = 1, ControlMask = IgnoreTimerResolution, StateMask = 0 };
            SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref p, Marshal.SizeOf(typeof(PowerThrottling)));

            uint current;
            if (NtSetTimerResolution(res, true, out current) != 0) return 2;
            Thread.Sleep(Timeout.Infinite);
            return 0;
        }
    }
}