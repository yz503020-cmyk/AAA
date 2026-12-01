using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AAA;

/// <summary>נתיבים קבועים של התוכנה</summary>
static class AppPaths
{
  public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AAA");
  public static string ConfigFile => Path.Combine(Root, "config.json");
  public static string LogFile => Path.Combine(Root, "aaa.log");
  public static string BlockedLog => Path.Combine(Root, "blocked.log");
  public static string AppLockerXml => Path.Combine(Root, "applocker.xml");
  public static string ServiceExe => Path.Combine(Root, "AAAWatch.exe");
  public const string ServiceName = "AAAWatchdog";

  /// <summary>יוצר את תיקיית הנתונים ונועל אותה: מנהלים ו-SYSTEM מלא, משתמשים קריאה בלבד</summary>
  public static void EnsureRoot()
  {
    Directory.CreateDirectory(Root);
    try
    {
      var di = new DirectoryInfo(Root);
      var sec = new DirectorySecurity();
      sec.SetAccessRuleProtection(true, false);
      var inh = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
      sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
      sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
      sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, inh, PropagationFlags.None, AccessControlType.Allow));
      di.SetAccessControl(sec);
    }
    catch (Exception ex) { Log.Write("EnsureRoot ACL: " + ex.Message); }
  }
}

static class Log
{
  static readonly object Gate = new();
  public static void Write(string msg)
  {
    try
    {
      lock (Gate)
      {
        Directory.CreateDirectory(AppPaths.Root);
        var fi = new FileInfo(AppPaths.LogFile);
        if (fi.Exists && fi.Length > 2_000_000) { File.Delete(AppPaths.LogFile + ".old"); fi.MoveTo(AppPaths.LogFile + ".old"); }
        File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}{Environment.NewLine}", Encoding.UTF8);
      }
    }
    catch { }
  }
}

static class Shell
{
  public record Result(int Exit, string Output);

  public static Result Run(string file, string args, int timeoutMs = 120_000)
  {
    try
    {
      var psi = new ProcessStartInfo(file, args)
      {
        UseShellExecute = false, CreateNoWindow = true,
        RedirectStandardOutput = true, RedirectStandardError = true,
        StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
      };
      using var p = Process.Start(psi)!;
      var so = p.StandardOutput.ReadToEndAsync();
      var se = p.StandardError.ReadToEndAsync();
      if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } return new Result(-1, "timeout"); }
      var outp = so.Result + se.Result;
      Log.Write($"RUN {Path.GetFileName(file)} {Trunc(args, 300)} => {p.ExitCode}");
      return new Result(p.ExitCode, outp);
    }
    catch (Exception ex) { Log.Write($"RUN {file} failed: {ex.Message}"); return new Result(-1, ex.Message); }
  }

  static string Sys32(string exe) => Path.Combine(Environment.SystemDirectory, exe);

  /// <summary>מריץ פקודת PowerShell (של המנהל – לא מושפע מחסימות משתמש היעד)</summary>
  public static Result PowerShell(string script, int timeoutMs = 300_000)
  {
    // פלט ב-UTF8 כדי ששמות בעברית יגיעו תקינים
    var full = "[Console]::OutputEncoding=[Text.Encoding]::UTF8;$ProgressPreference='SilentlyContinue';" + script;
    // אם החשבון הנוכחי הוא חשבון יעד (מנהל שנחסם) – PowerShell עלול להיות חסום לו. מריצים דרך SYSTEM, שהחסימות לא חלות עליו.
    if (CurrentIsTarget()) return PowerShellAsSystem(full, timeoutMs);
    var enc = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
    return Run(Sys32(@"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + enc, timeoutMs);
  }

  internal static bool CurrentIsTarget()
  {
    try
    {
      var me = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? "";
      return Config.Load().TargetSids.Contains(me, StringComparer.OrdinalIgnoreCase);
    }
    catch { return false; }
  }

  /// <summary>
  /// מריץ סקריפט PowerShell כ-SYSTEM דרך משימה מתוזמנת זמנית (schtasks).
  /// AppLocker לא חל על תהליכי מערכת, והוואצ'דוג לא בודק את סשן 0 – לכן זה עובד גם כשהמנהל עצמו חסום.
  /// </summary>
  public static Result PowerShellAsSystem(string script, int timeoutMs = 300_000)
  {
    AppPaths.EnsureRoot();
    var dir = Path.Combine(AppPaths.Root, "run");
    Directory.CreateDirectory(dir);
    var id = Guid.NewGuid().ToString("N")[..12];
    var ps1 = Path.Combine(dir, id + ".ps1");
    var outf = Path.Combine(dir, id + ".out");
    var done = Path.Combine(dir, id + ".done");
    var wrapped = "try { & {\r\n" + script + "\r\n} *>&1 | Out-File -FilePath '" + outf.Replace("'", "''") + "' -Encoding utf8 -Width 4096 } " +
                  "catch { $_ | Out-File -FilePath '" + outf.Replace("'", "''") + "' -Append -Encoding utf8 } " +
                  "finally { Set-Content -Path '" + done.Replace("'", "''") + "' -Value 1 }";
    File.WriteAllText(ps1, wrapped, new UTF8Encoding(true));
    var task = "AAA_run_" + id;
    var tr = $"\"{Sys32(@"WindowsPowerShell\v1.0\powershell.exe")}\" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{ps1}\"";
    try
    {
      var c = Exe("schtasks.exe", $"/Create /TN \"{task}\" /SC ONCE /ST 00:00 /RU SYSTEM /RL HIGHEST /F /TR \"{tr.Replace("\"", "\\\"")}\"");
      if (c.Exit != 0) return new Result(-1, "יצירת משימת מערכת נכשלה: " + c.Output);
      Exe("schtasks.exe", $"/Run /TN \"{task}\"");
      var sw = Stopwatch.StartNew();
      while (!File.Exists(done) && sw.ElapsedMilliseconds < timeoutMs) Thread.Sleep(300);
      if (!File.Exists(done)) return new Result(-1, "timeout");
      Thread.Sleep(200);
      var text = File.Exists(outf) ? File.ReadAllText(outf, Encoding.UTF8) : "";
      return new Result(0, text);
    }
    finally
    {
      Exe("schtasks.exe", $"/Delete /TN \"{task}\" /F");
      foreach (var f in new[] { ps1, outf, done }) { try { File.Delete(f); } catch { } }
    }
  }

  public static Result Exe(string sys32Exe, string args, int timeoutMs = 120_000) => Run(Sys32(sys32Exe), args, timeoutMs);

  public static string Trunc(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}

// ---------------- הגדרות ----------------

public class BackupEntry
{
  public bool Existed { get; set; }
  public string Kind { get; set; } = "";
  public string Data { get; set; } = "";
}

public class AllowedEntry
{
  public string Path { get; set; } = "";
  public bool IsFolder { get; set; }
  /// <summary>מאיזה פרופיל תוכנה הגיע (או "ידני")</summary>
  public string Source { get; set; } = "ידני";
  /// <summary>היתר לפי חתימה דיגיטלית (לקבצים בתיקיות שהמשתמש יכול לכתוב אליהן). ריק = היתר לפי נתיב</summary>
  public string Publisher { get; set; } = "";
  public string Product { get; set; } = "";
  /// <summary>נושא התעודה (לבדיקת הוואצ'דוג)</summary>
  public string Signer { get; set; } = "";
  [JsonIgnore] public bool IsPublisher => Publisher.Length > 0;
}

public class Config
{
  /// <summary>חשבונות היעד (SID) – עליהם חלות החסימות</summary>
  public List<string> TargetSids { get; set; } = new();
  /// <summary>מזהי המדיניות המסומנים</summary>
  public HashSet<string> Policies { get; set; } = new();
  /// <summary>גיבוי ערכי הרישום שלפני השינוי, כדי שביטול יחזיר בדיוק את המצב הקודם</summary>
  public Dictionary<string, BackupEntry> Backups { get; set; } = new();
  public List<AllowedEntry> Allowed { get; set; } = new();

  /// <summary>מצב "רגיל": כל Program Files מותר (חוץ מתיקיות פתוחות לכתיבה ותוכנות לא רצויות). ברירת מחדל: מחמיר</summary>
  public bool AllowProgramFiles { get; set; }
  /// <summary>תוצאת הסריקה האחרונה: תיקיות ב-Program Files שמשתמש רגיל יכול לכתוב אליהן</summary>
  public List<string> PfWritable { get; set; } = new();

  public bool AppLockerEnabled { get; set; }
  public bool AppLockerAuditOnly { get; set; } = true;
  /// <summary>הגבלת אפליקציות חנות (AppLocker + וואצ'דוג). ברירת מחדל בהתקנה חדשה: דלוק. הגדרה שכבר נשמרה – לא משתנה</summary>
  public bool AppLockerStrictPackaged { get; set; } = true;
  public bool AppLockerApplied { get; set; }
  /// <summary>מצב ההפעלה המקורי של שירות AppIDSvc לפני שהתוכנה שינתה אותו (לשחזור בביטול)</summary>
  public int? AppIdSvcOrigStart { get; set; }

  public bool WatchdogEnabled { get; set; }
  public bool WatchdogLearning { get; set; } = true;

  /// <summary>חסימות "כלים מסוכנים" בתוך תיקיית Windows (לפי מזהה)</summary>
  public HashSet<string> DenyTools { get; set; } = new();
  /// <summary>קידומות שמות חבילות (WindowsApps) שמותרות במצב מחמיר</summary>
  public List<string> AllowedPackages { get; set; } = new() { "Microsoft.Windows.Photos_", "Microsoft.WindowsNotepad_", "Microsoft.WindowsCalculator_" };
  /// <summary>מפרסם (חתימה) של כל חבילה מותרת, לפי שם החבילה – לכלל ה-AppLocker. חסר = Microsoft</summary>
  public Dictionary<string, string> PackagePublishers { get; set; } = new();

  public Dictionary<string, bool> BiosChecklist { get; set; } = new();

  /// <summary>AAA בחשבון היעד: 0 = פתוחה, 1 = פתוחה עם סיסמה, 2 = חסומה (מחוץ לרשימה הלבנה)</summary>
  public int SelfMode { get; set; }
  /// <summary>גיבוב PBKDF2 של סיסמת AAA (base64: salt|hash)</summary>
  public string SelfPasswordHash { get; set; } = "";
  /// <summary>USB: רק כונן נשלף אחד בכל פעם (השאר מנותקים מאות הכונן)</summary>
  public bool UsbOneAtATime { get; set; }
  /// <summary>סימן מים בפינת המסך בחשבונות היעד</summary>
  public bool Watermark { get; set; }
  public string WatermarkText { get; set; } = "מחשב מוגן";
  /// <summary>חשבונות שבהם שולחן העבודה נעול לכתיבה</summary>
  public List<string> DesktopLocked { get; set; } = new();
  /// <summary>חשבונות שבהם כל התיקיות האישיות נעולות ליצירת קבצים חדשים</summary>
  public List<string> ProfileLocked { get; set; } = new();
  /// <summary>תוכן המסמך "פרטי הטכנאי" שמושאר בחשבון היעד</summary>
  public string TechInfo { get; set; } = "שם הטכנאי: \nטלפון: \nמייל: \nשעות זמינות: \n\nהמחשב הזה נעול כך שירוצו בו רק התוכנות שאושרו. לבקשת תוכנה נוספת או לתקלה – פנו אליי.";
  public bool WinReDisabledByUs { get; set; }
  public bool BcdRecoveryDisabledByUs { get; set; }
  /// <summary>תיקיות שננעלו לכתיבה ("נעל כתיבה") – כדי ש"ביטול הכל" ישחרר אותן</summary>
  public List<string> LockedFolders { get; set; } = new();
  /// <summary>האם כבר נשמר גיבוי של מדיניות AppLocker שהייתה במחשב לפני AAA</summary>
  public bool AppLockerPrevSaved { get; set; }
  /// <summary>מדיניות AppLocker שהייתה במחשב לפני AAA (XML). ריק = לא היו כללים</summary>
  public string AppLockerPrevXml { get; set; } = "";

  static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.Never };

  public static Config Load() => TryLoad() ?? new Config();

  /// <summary>
  /// קורא את ההגדרות. מחזיר null אם הקובץ קיים אבל הקריאה נכשלה (למשל באמצע שמירה) – כדי שהוואצ'דוג לא יעבור בטעות ל"הכל כבוי".
  /// קובץ שלא קיים = הגדרות ברירת מחדל.
  /// </summary>
  public static Config? TryLoad()
  {
    for (int i = 0; i < 3; i++)
    {
      try
      {
        if (!File.Exists(AppPaths.ConfigFile)) return new Config();
        string text;
        // קריאה שלא חוסמת שמירה מקבילה (החלפת הקובץ)
        using (var fs = new FileStream(AppPaths.ConfigFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var sr = new StreamReader(fs, Encoding.UTF8))
          text = sr.ReadToEnd();
        var c = JsonSerializer.Deserialize<Config>(text, Opts);
        if (c != null) return c;
      }
      catch (Exception ex) { if (i == 2) Log.Write("Config load failed: " + ex.Message); }
      Thread.Sleep(150);
    }
    return null;
  }

  public void Save()
  {
    AppPaths.EnsureRoot();
    var tmp = AppPaths.ConfigFile + ".tmp";
    File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opts), Encoding.UTF8);
    // ייתכן שתהליך אחר (הסוכן / הוואצ'דוג) קורא את הקובץ ברגע זה – מנסים שוב כמה פעמים
    for (int i = 0; ; i++)
    {
      try { File.Move(tmp, AppPaths.ConfigFile, true); return; }
      catch (IOException) when (i < 10) { Thread.Sleep(200); }
      catch (UnauthorizedAccessException) when (i < 10) { Thread.Sleep(200); }
    }
  }

  /// <summary>ייצוא: ההגדרות בלבד, בלי גיבויי הרישום ובלי מצב ההחלה במחשב הזה</summary>
  public string ExportJson()
  {
    var c = Clone();
    c.Backups = new(); c.AppLockerApplied = false; c.AppIdSvcOrigStart = null; c.WinReDisabledByUs = false; c.BcdRecoveryDisabledByUs = false;
    c.DesktopLocked = new(); c.ProfileLocked = new();
    c.LockedFolders = new(); c.AppLockerPrevSaved = false; c.AppLockerPrevXml = "";
    return JsonSerializer.Serialize(c, Opts);
  }

  public static Config? FromJson(string json)
  {
    try { return JsonSerializer.Deserialize<Config>(json, Opts); } catch { return null; }
  }

  public Config Clone() => JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(this, Opts), Opts)!;
}
