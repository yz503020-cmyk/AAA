using System.ServiceProcess;
using System.Windows;

namespace AAA;

static class Program
{
  [STAThread]
  static int Main(string[] args)
  {
    if (args.Any(a => a.Equals("--service", StringComparison.OrdinalIgnoreCase)))
    {
      ServiceBase.Run(new WatchdogService());
      return 0;
    }
    // הרצת הוואצ'דוג בחלון קונסול (לבדיקות בלבד)
    if (args.Any(a => a.Equals("--watch-console", StringComparison.OrdinalIgnoreCase)))
    {
      using var cts = new CancellationTokenSource();
      Watchdog.Loop(cts.Token);
      return 0;
    }

    // הסוכן של חשבון היעד (סימן מים) – רץ בהרשאות המשתמש הרגיל, ולעולם לא פותח את ממשק הניהול
    if (Agent.IsAgentExe() || args.Any(a => a.Equals("--agent", StringComparison.OrdinalIgnoreCase)))
      return Agent.Run();

    // ממשק הניהול דורש הרשאות מנהל (הקובץ עצמו לא דורש – כדי שהסוכן ירוץ גם אצל משתמש רגיל)
    if (!Elevation.IsAdmin())
    {
      try
      {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
          { UseShellExecute = true, Verb = "runas", Arguments = string.Join(" ", args.Select(a => "\"" + a + "\"")) });
      }
      catch (Exception ex) { Log.Write("Elevation declined: " + ex.Message); }
      return 0;
    }

    // התקנה עצמית ל-Program Files\AAA (תמיד מותרת) והפעלה משם
    if (Install.EnsureInstalledAndRelaunch(args)) return 0;
    if (Install.IsRunningInstalled()) Install.CleanupOld();

    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
    app.DispatcherUnhandledException += (s, e) =>
    {
      Log.Write("UI exception: " + e.Exception);
      Dialogs.Say("שגיאה: " + e.Exception.Message, warn: true);
      e.Handled = true;
    };
    Theme.Apply(app);
    AppPaths.EnsureRoot();
    app.ShutdownMode = ShutdownMode.OnExplicitShutdown; // חלון הסיסמה לא ייחשב לחלון הראשי
    if (!SelfLock.CheckOnStart()) return 0;
    app.ShutdownMode = ShutdownMode.OnMainWindowClose;
    var main = new MainWindow();
    app.MainWindow = main;
    return app.Run(main);
  }
}
