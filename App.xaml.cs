using System.Windows;

namespace ViloTweaks;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var en = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = en;
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = en;
        Thread.CurrentThread.CurrentCulture = en;
        Thread.CurrentThread.CurrentUICulture = en;
        var args = e.Args;

        if (args.Contains("--selftest")) { Task.Run(SelfTest.Run).Wait(); Shutdown(); return; }
        var scene = args.FirstOrDefault(a => a.StartsWith("--scene="));
        if (scene != null)   // --scene=<result file> [--small] [--seconds=n]
        {
            int sec = int.TryParse(args.FirstOrDefault(a => a.StartsWith("--seconds="))?[10..], out var s) ? s : BenchScene.Measure;
            var th = new Thread(() => BenchScene.Start(scene[8..], args.Contains("--small"), sec < 10 ? 2 : BenchScene.WarmUp, sec));
            th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
            Shutdown(); return;
        }
        var bt = args.FirstOrDefault(a => a.StartsWith("--benchtest="));
        if (bt != null) { var v = bt[12..].Split(','); Task.Run(() => SelfTest.Bench(v[0], int.Parse(v[1]), v.Length > 2 ? int.Parse(v[2]) : 0, v.Length > 3 ? v[3] : null)).Wait(); Shutdown(); return; }
        if (args.Contains("--helper"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var t = new Thread(() => { try { Helper.Run(); } catch { } Dispatcher.Invoke(() => Shutdown()); }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            return;
        }

        // Without admin rights: restart once through UAC. If the prompt is declined, the tool runs read only.
        if (!Engine.IsAdmin && !args.Contains("--no-elevate") && !args.Contains("--elevated"))
        {
            if (ViloTweaks.MainWindow.Relaunch(string.Join(" ", args.Append("--elevated"))))
            {
                Shutdown();
                return;
            }
        }

        var w = new MainWindow(args);
        MainWindow = w;
        w.Show();
    }
}


