using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AAA;

static class Elevation
{
  public static bool IsAdmin()
  {
    try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
    catch { return false; }
  }
}

/// <summary>
/// סוכן קטן שרץ בתוך חשבון היעד (בהרשאות שלו): מציג סימן מים בפינת המסך.
/// קובץ נפרד (AAAAgent.exe) – כך שגם כש-AAA.exe חסומה לחשבון היעד, הסוכן מותר, והוא לא יכול לפתוח את ממשק הניהול.
/// </summary>
static class Agent
{
  public const string ExeName = "AAAAgent.exe";
  const string RunKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
  const string RunValue = "AAAAgent";
  public static string AgentPath => Path.Combine(Install.Dir, ExeName);

  public static bool IsAgentExe() => Path.GetFileName(Environment.ProcessPath ?? "").Equals(ExeName, StringComparison.OrdinalIgnoreCase);

  /// <summary>מתקין / מסיר את הסוכן לפי ההגדרות (הפעלה אוטומטית בכניסה של כל משתמש; הסוכן עצמו יוצא מיד אצל מי שאינו חשבון יעד)</summary>
  public static string Sync(Config cfg)
  {
    try
    {
      using var hklm = RegOps.Hklm();
      using var run = hklm.CreateSubKey(RunKey, true);
      if (cfg.Watermark)
      {
        Install.CopySelfTo(AgentPath, Install.IsRunningInstalled() ? Install.Exe : Environment.ProcessPath);
        run.SetValue(RunValue, $"\"{AgentPath}\" --agent", RegistryValueKind.String);
        return "סימן המים יופיע בחשבונות היעד בכניסה הבאה שלהם.";
      }
      if (run.GetValue(RunValue) != null)
      {
        run.DeleteValue(RunValue, false);
        return "סימן המים בוטל (ייעלם בכניסה הבאה).";
      }
    }
    catch (Exception ex) { Log.Write("Agent sync: " + ex.Message); return "הגדרת סימן המים נכשלה: " + ex.Message; }
    return "";
  }

  [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
  const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000;

  public static int Run()
  {
    using var mutex = new Mutex(true, @"Local\AAAAgent", out bool first);
    if (!first) return 0;
    var me = WindowsIdentity.GetCurrent().User?.Value ?? "";
    var cfg = Config.Load();
    if (!cfg.Watermark || !cfg.TargetSids.Contains(me, StringComparer.OrdinalIgnoreCase)) return 0;

    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
    var text = new TextBlock
    {
      Text = cfg.WatermarkText, FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI"),
      Foreground = new SolidColorBrush(Color.FromArgb(150, 90, 100, 120)), FlowDirection = FlowDirection.RightToLeft,
    };
    var w = new Window
    {
      WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false,
      SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, ShowActivated = false, Focusable = false, IsHitTestVisible = false,
      Content = new Border { Child = text, Padding = new Thickness(10, 4, 10, 4) },
    };
    void Place()
    {
      var wa = SystemParameters.WorkArea;
      w.Left = wa.Right - w.ActualWidth - 12;
      w.Top = wa.Bottom - w.ActualHeight - 8;
    }
    w.SourceInitialized += (_, _) =>
    {
      var h = new WindowInteropHelper(w).Handle;
      SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED);
    };
    w.ContentRendered += (_, _) => Place();
    w.SizeChanged += (_, _) => Place();
    // כל חצי דקה: בודק אם ההגדרות השתנו, ומחזיר את החלון לראש הערימה
    var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
    timer.Tick += (_, _) =>
    {
      var c = Config.Load();
      if (!c.Watermark || !c.TargetSids.Contains(me, StringComparer.OrdinalIgnoreCase)) { w.Close(); return; }
      text.Text = c.WatermarkText;
      w.Topmost = false; w.Topmost = true; Place();
    };
    timer.Start();
    return app.Run(w);
  }
}

/// <summary>סיסמה ל-AAA ומצב AAA בחשבון היעד</summary>
static class SelfLock
{
  public static string Hash(string password)
  {
    var salt = RandomNumberGenerator.GetBytes(16);
    var h = Rfc2898DeriveBytes.Pbkdf2(password, salt, 200_000, HashAlgorithmName.SHA256, 32);
    return Convert.ToBase64String(salt) + "|" + Convert.ToBase64String(h);
  }

  public static bool Verify(string password, string stored)
  {
    try
    {
      var parts = stored.Split('|');
      var salt = Convert.FromBase64String(parts[0]);
      var h = Rfc2898DeriveBytes.Pbkdf2(password, salt, 200_000, HashAlgorithmName.SHA256, 32);
      return CryptographicOperations.FixedTimeEquals(h, Convert.FromBase64String(parts[1]));
    }
    catch { return false; }
  }

  /// <summary>בפתיחה: אם החשבון הנוכחי הוא חשבון יעד ונקבעה סיסמה – מבקש אותה</summary>
  public static bool CheckOnStart()
  {
    var cfg = Config.Load();
    var me = Users.CurrentSid();
    if (cfg.SelfMode != 1 || cfg.SelfPasswordHash.Length == 0 || !cfg.TargetSids.Contains(me, StringComparer.OrdinalIgnoreCase)) return true;
    for (int i = 0; i < 3; i++)
    {
      var pw = Dialogs.AskPassword(i == 0 ? "AAA נעולה בסיסמה. הקלד את הסיסמה:" : "סיסמה שגויה. נסה שוב:");
      if (pw == null) return false;
      if (Verify(pw, cfg.SelfPasswordHash)) return true;
    }
    Log.Write("AAA password: 3 failed attempts");
    return false;
  }
}
