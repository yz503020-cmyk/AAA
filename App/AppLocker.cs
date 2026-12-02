using System.Diagnostics.Eventing.Reader;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace AAA;

/// <summary>בניית מדיניות AppLocker לפי נתיב והחלתה כמדיניות מקומית</summary>
static class AppLocker
{
  const string Everyone = "S-1-1-0";
  const string Admins = "S-1-5-32-544";

  static string X(string s) => SecurityElement.Escape(s) ?? s;

  static string PathRule(string name, string sid, string action, string path, IEnumerable<string>? exceptions = null)
  {
    var sb = new StringBuilder();
    sb.Append($"<FilePathRule Id=\"{Guid.NewGuid()}\" Name=\"{X(name)}\" Description=\"AAA\" UserOrGroupSid=\"{sid}\" Action=\"{action}\">");
    sb.Append($"<Conditions><FilePathCondition Path=\"{X(path)}\" /></Conditions>");
    var ex = exceptions?.ToList();
    if (ex is { Count: > 0 })
    {
      sb.Append("<Exceptions>");
      foreach (var e in ex) sb.Append($"<FilePathCondition Path=\"{X(e)}\" />");
      sb.Append("</Exceptions>");
    }
    sb.Append("</FilePathRule>");
    return sb.ToString();
  }

  static string PublisherRule(string name, string sid, string publisher, string product)
    => $"<FilePublisherRule Id=\"{Guid.NewGuid()}\" Name=\"{X(name)}\" Description=\"AAA\" UserOrGroupSid=\"{sid}\" Action=\"Allow\">" +
       $"<Conditions><FilePublisherCondition PublisherName=\"{X(publisher)}\" ProductName=\"{X(product)}\" BinaryName=\"*\">" +
       "<BinaryVersionRange LowSection=\"0.0.0.0\" HighSection=\"*\" /></FilePublisherCondition></Conditions></FilePublisherRule>";

  static string ExePublisherRule(string name, string sid, string publisher, string product)
    => $"<FilePublisherRule Id=\"{Guid.NewGuid()}\" Name=\"{X(name)}\" Description=\"AAA\" UserOrGroupSid=\"{sid}\" Action=\"Allow\">" +
       $"<Conditions><FilePublisherCondition PublisherName=\"{X(publisher)}\" ProductName=\"{X(product)}\" BinaryName=\"*\">" +
       "<BinaryVersionRange LowSection=\"*\" HighSection=\"*\" /></FilePublisherCondition></Conditions></FilePublisherRule>";

  /// <summary>חריגים מהיתר Program Files: תוכנות לא רצויות + תיקיות שמשתמש רגיל יכול לכתוב אליהן</summary>
  static IEnumerable<string> PfExceptions(Config cfg) =>
    ProgramFilesScan.Unwanted.Concat(cfg.PfWritable.Select(w => w.TrimEnd('\\') + "\\*")).Distinct(StringComparer.OrdinalIgnoreCase);

  /// <summary>
  /// למי ניתן "הכל מותר": כל חשבון מנהל שאינו חשבון יעד – לפי ה-SID האישי שלו (חל גם כשהמנהל עובד בלי "הפעל כמנהל").
  /// קבוצת המנהלים כולה מקבלת היתר רק אם אף מנהל לא נבחר כחשבון יעד.
  /// </summary>
  internal static List<string> AdminRuleSids(Config cfg)
  {
    var targets = new HashSet<string>(cfg.TargetSids, StringComparer.OrdinalIgnoreCase);
    var adminSids = Users.AdminSids();
    var list = adminSids.Where(s => !targets.Contains(s)).ToList();
    if (!targets.Any(adminSids.Contains)) list.Insert(0, Admins);
    return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  }

  public static string BuildXml(Config cfg)
  {
    string mode = cfg.AppLockerAuditOnly ? "AuditOnly" : "Enabled";
    var allowPaths = Whitelist.BaselineAllowed
      // היתר בתוך תיקייה פתוחה לכתיבה של Windows לא נכנס לכללים – כמו בוואצ'דוג, שם החריג גובר
      .Concat(cfg.Allowed.Where(a => !a.IsPublisher && !Whitelist.InWindowsWritable(a.Path, a.IsFolder)).Select(a => a.IsFolder ? a.Path.TrimEnd('\\') + "\\*" : a.Path))
      .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    var targets = cfg.TargetSids.ToList();
    var admins = AdminRuleSids(cfg);
    var deny = Whitelist.DenyTools.Where(t => cfg.DenyTools.Contains(t.Id)).SelectMany(t => t.Paths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    var sb = new StringBuilder();
    sb.Append("<AppLockerPolicy Version=\"1\">");

    // ---- קובצי הפעלה ----
    sb.Append($"<RuleCollection Type=\"Exe\" EnforcementMode=\"{mode}\">");
    foreach (var a in admins) sb.Append(PathRule("AAA: מנהל – הכל", a, "Allow", "*"));
    sb.Append(PathRule("AAA: תיקיית Windows", Everyone, "Allow", "%WINDIR%\\*", Whitelist.WindowsWritableExceptions));
    foreach (var p in allowPaths) sb.Append(PathRule("AAA: " + p, Everyone, "Allow", p));
    if (cfg.AllowProgramFiles) sb.Append(PathRule("AAA: Program Files (מצב רגיל)", Everyone, "Allow", "%PROGRAMFILES%\\*", PfExceptions(cfg)));
    foreach (var a in cfg.Allowed.Where(a => a.IsPublisher))
      sb.Append(ExePublisherRule("AAA: " + a.Product + " (" + Path.GetFileName(a.Path) + ")", Everyone, a.Publisher, a.Product));
    foreach (var sid in targets)
      foreach (var p in deny) sb.Append(PathRule("AAA חסום: " + p, sid, "Deny", p));
    // AAA עצמה מחוץ לרשימה הלבנה של חשבון היעד (הסוכן AAAAgent.exe נשאר מותר)
    if (cfg.SelfMode == 2)
      foreach (var sid in targets) sb.Append(PathRule("AAA חסום: ממשק הניהול", sid, "Deny", Whitelist.SelfExe));
    sb.Append("</RuleCollection>");

    // ---- קובצי התקנה (MSI) – רק מנהלים ----
    sb.Append($"<RuleCollection Type=\"Msi\" EnforcementMode=\"{mode}\">");
    foreach (var a in admins) sb.Append(PathRule("AAA: מנהל – MSI", a, "Allow", "*"));
    sb.Append(PathRule("AAA: Windows Installer", Everyone, "Allow", "%WINDIR%\\Installer\\*"));
    sb.Append("</RuleCollection>");

    // ---- סקריפטים (ps1, bat, cmd, vbs, js) ----
    sb.Append($"<RuleCollection Type=\"Script\" EnforcementMode=\"{mode}\">");
    foreach (var a in admins) sb.Append(PathRule("AAA: מנהל – סקריפטים", a, "Allow", "*"));
    sb.Append(PathRule("AAA: סקריפטים של Windows", Everyone, "Allow", "%WINDIR%\\*", Whitelist.WindowsWritableExceptions));
    foreach (var p in allowPaths) sb.Append(PathRule("AAA: " + p, Everyone, "Allow", p));
    if (cfg.AllowProgramFiles) sb.Append(PathRule("AAA: סקריפטים ב-Program Files", Everyone, "Allow", "%PROGRAMFILES%\\*", PfExceptions(cfg)));
    sb.Append("</RuleCollection>");

    // ---- אפליקציות חנות ----
    sb.Append($"<RuleCollection Type=\"Appx\" EnforcementMode=\"{mode}\">");
    if (!cfg.AppLockerStrictPackaged)
      sb.Append(PublisherRule("AAA: כל האפליקציות החתומות", Everyone, "*", "*"));
    else
    {
      foreach (var a in admins) sb.Append(PublisherRule("AAA: מנהל – כל האפליקציות", a, "*", "*"));
      sb.Append(PublisherRule("AAA: רכיבי Windows", Everyone, "CN=Microsoft Windows, O=Microsoft Corporation, L=Redmond, S=Washington, C=US", "*"));
      foreach (var pkg in cfg.AllowedPackages)
      {
        var name = pkg.TrimEnd('_');
        var pub = cfg.PackagePublishers.GetValueOrDefault(name) ?? "CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US";
        sb.Append(PublisherRule("AAA: " + pkg, Everyone, pub, name));
      }
    }
    sb.Append("</RuleCollection>");

    sb.Append("</AppLockerPolicy>");
    return sb.ToString();
  }

  public static (bool ok, string msg) Apply(Config cfg)
  {
    AppPaths.EnsureRoot();
    BackupPrevious(cfg);
    File.WriteAllText(AppPaths.AppLockerXml, BuildXml(cfg), new UTF8Encoding(false));
    var r = Shell.PowerShell($"Import-Module AppLocker; Set-AppLockerPolicy -XmlPolicy '{AppPaths.AppLockerXml.Replace("'", "''")}' -ErrorAction Stop; 'OK'");
    if (!r.Output.Contains("OK")) return (false, "החלת AppLocker נכשלה:\n" + r.Output.Trim());
    EnsureService(cfg);
    cfg.AppLockerApplied = true;
    return (true, cfg.AppLockerAuditOnly
      ? "AppLocker הוחל במצב בדיקה בלבד: שום דבר לא נחסם, וכל מה שהיה נחסם נרשם ביומן."
      : "AppLocker הוחל במצב אכיפה.");
  }

  public static (bool ok, string msg) Clear(Config cfg)
  {
    AppPaths.EnsureRoot();
    // אם היו במחשב כללי AppLocker לפני AAA – מחזירים אותם; אחרת מדיניות ריקה
    bool restorePrev = cfg.AppLockerPrevXml.Length > 0;
    var empty = Path.Combine(AppPaths.Root, "applocker-empty.xml");
    File.WriteAllText(empty, restorePrev ? cfg.AppLockerPrevXml : "<AppLockerPolicy Version=\"1\" />", new UTF8Encoding(false));
    var r = Shell.PowerShell($"Import-Module AppLocker; Set-AppLockerPolicy -XmlPolicy '{empty.Replace("'", "''")}' -ErrorAction Stop; 'OK'");
    if (!r.Output.Contains("OK")) return (false, "ניקוי AppLocker נכשל:\n" + r.Output.Trim());
    cfg.AppLockerApplied = false;
    cfg.AppLockerPrevSaved = false; cfg.AppLockerPrevXml = "";
    // כשמוחזרים כללים קודמים – השירות נשאר פעיל כדי שהם ימשיכו לחול
    var svc = restorePrev ? "" : RestoreService(cfg);
    return (true, (restorePrev ? "כללי AAA הוסרו, וכללי AppLocker שהיו במחשב לפני AAA הוחזרו." : "כללי AppLocker הוסרו.") + svc);
  }

  /// <summary>
  /// לפני ההחלה הראשונה: שומר את מדיניות AppLocker שהייתה במחשב (Set-AppLockerPolicy מחליף אותה כולה),
  /// כדי ש"ביטול הכל" יחזיר אותה. כללים של AAA עצמה (מגרסה קודמת) לא נחשבים "קודמים".
  /// </summary>
  static void BackupPrevious(Config cfg)
  {
    if (cfg.AppLockerPrevSaved) return;
    if (cfg.AppLockerApplied) { cfg.AppLockerPrevSaved = true; return; } // הכללים הנוכחיים הם של AAA
    try
    {
      var file = Path.Combine(AppPaths.Root, "applocker-before-aaa.xml");
      try { File.Delete(file); } catch { }
      var r = Shell.PowerShell($"Import-Module AppLocker; Get-AppLockerPolicy -Local -Xml -ErrorAction Stop | Set-Content -Path '{file.Replace("'", "''")}' -Encoding UTF8; 'OK'");
      if (!r.Output.Contains("OK") || !File.Exists(file)) { Log.Write("AppLocker backup failed: " + Shell.Trunc(r.Output, 300)); return; }
      var xml = File.ReadAllText(file, Encoding.UTF8).Trim();
      bool hasRules = System.Text.RegularExpressions.Regex.IsMatch(xml, "<File(Path|Publisher|Hash)Rule");
      bool isAaa = xml.Contains("Description=\"AAA\"");
      cfg.AppLockerPrevXml = hasRules && !isAaa ? xml : "";
      cfg.AppLockerPrevSaved = true;
      Log.Write("AppLocker backup: " + (cfg.AppLockerPrevXml.Length > 0 ? "previous rules saved" : "no previous rules"));
    }
    catch (Exception ex) { Log.Write("AppLocker backup: " + ex.Message); }
  }

  /// <summary>שירות זיהוי היישומים (AppIDSvc) חייב לרוץ כדי שהכללים ייאכפו</summary>
  const string SvcKey = @"SYSTEM\CurrentControlSet\Services\AppIDSvc";

  static void EnsureService(Config cfg)
  {
    try
    {
      using var k = RegOps.Hklm().OpenSubKey(SvcKey, true);
      if (k != null && cfg.AppIdSvcOrigStart == null) cfg.AppIdSvcOrigStart = k.GetValue("Start") is int v ? v : 3;
      k?.SetValue("Start", 2, RegistryValueKind.DWord);
    }
    catch (Exception ex) { Log.Write("AppIDSvc start type: " + ex.Message); }
    Shell.Exe("sc.exe", "start AppIDSvc");
    Shell.Exe("appidtel.exe", "start");
  }

  /// <summary>בביטול: מחזיר את שירות AppIDSvc למצב שהיה לפני התוכנה (ברירת המחדל של Windows: ידני, עצור)</summary>
  static string RestoreService(Config cfg)
  {
    if (cfg.AppIdSvcOrigStart is not int orig) return "";
    try
    {
      using var k = RegOps.Hklm().OpenSubKey(SvcKey, true);
      k?.SetValue("Start", orig, RegistryValueKind.DWord);
    }
    catch (Exception ex) { Log.Write("AppIDSvc restore: " + ex.Message); return ""; }
    if (orig != 2) { Shell.Exe("appidtel.exe", "stop"); Shell.Exe("sc.exe", "stop AppIDSvc"); }
    cfg.AppIdSvcOrigStart = null;
    return " שירות AppIDSvc הוחזר למצבו המקורי.";
  }

  public static string ServiceState()
  {
    var r = Shell.Exe("sc.exe", "query AppIDSvc");
    return r.Output.Contains("RUNNING") ? "רץ" : r.Output.Contains("STOPPED") ? "עצור" : "לא ידוע";
  }

  public static string Edition()
  {
    using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
    var name = k?.GetValue("ProductName") as string ?? "";
    var ed = k?.GetValue("EditionID") as string ?? "";
    var build = k?.GetValue("CurrentBuild") as string ?? "";
    if (int.TryParse(build, out int b) && b >= 22000) name = name.Replace("Windows 10", "Windows 11");
    return $"{name} ({ed}, build {build})";
  }

  public static bool IsHome()
  {
    using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
    return (k?.GetValue("EditionID") as string ?? "").StartsWith("Core", StringComparison.OrdinalIgnoreCase);
  }

  public record Hit(DateTime Time, string User, string Path, bool WouldBlock);

  /// <summary>אירועי AppLocker אחרונים: 8003 (היה נחסם – מצב בדיקה), 8004 (נחסם), 8006/8007 (סקריפטים/MSI)</summary>
  public static List<Hit> RecentEvents(int max = 300)
  {
    var list = new List<Hit>();
    foreach (var logName in new[] { "Microsoft-Windows-AppLocker/EXE and DLL", "Microsoft-Windows-AppLocker/MSI and Script" })
    {
      try
      {
        var q = new EventLogQuery(logName, PathType.LogName, "*[System[(EventID=8003 or EventID=8004 or EventID=8006 or EventID=8007)]]") { ReverseDirection = true };
        using var rd = new EventLogReader(q);
        for (int i = 0; i < max; i++)
        {
          using var e = rd.ReadEvent();
          if (e == null) break;
          string path = "";
          try
          {
            // FilePath הוא אחד המאפיינים; מחפשים ערך שנראה כמו נתיב
            foreach (var p in e.Properties)
              if (p.Value is string s && (s.Contains('\\') || s.StartsWith('%')) && s.Length > path.Length) path = s;
          }
          catch { }
          string user = "";
          try { user = e.UserId != null ? (Users.NameOf(e.UserId.Value) ?? e.UserId.Value) : ""; } catch { }
          list.Add(new Hit(e.TimeCreated ?? DateTime.MinValue, user, ExpandAppLockerPath(path), e.Id == 8003 || e.Id == 8006));
        }
      }
      catch (Exception ex) { Log.Write($"AppLocker events {logName}: {ex.Message}"); }
    }
    return list.OrderByDescending(h => h.Time).ToList();
  }

  /// <summary>
  /// מתרגם נתיב מאירוע AppLocker לנתיב אמיתי. ב-AppLocker המשתנה %PROGRAMFILES% מכסה גם את Program Files (x86),
  /// ו-%SYSTEM32% מכסה גם את SysWOW64 – לכן בודקים איפה הקובץ באמת נמצא.
  /// </summary>
  static string ExpandAppLockerPath(string p)
  {
    var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    var s = p.Replace("%OSDRIVE%", Path.GetPathRoot(win)!.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
             .Replace("%WINDIR%", win, StringComparison.OrdinalIgnoreCase);
    s = PickExisting(s, "%SYSTEM32%", Path.Combine(win, "System32"), Path.Combine(win, "SysWOW64"));
    s = PickExisting(s, "%PROGRAMFILES%", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
    return s;
  }

  /// <summary>מחליף את המשתנה בתיקייה הראשונה שבה הקובץ קיים (אם לא נמצא באף אחת – בראשונה)</summary>
  static string PickExisting(string s, string variable, string first, string second)
  {
    if (!s.Contains(variable, StringComparison.OrdinalIgnoreCase)) return s;
    var a = s.Replace(variable, first, StringComparison.OrdinalIgnoreCase);
    if (File.Exists(a) || second.Length == 0 || second.Equals(first, StringComparison.OrdinalIgnoreCase)) return a;
    var b = s.Replace(variable, second, StringComparison.OrdinalIgnoreCase);
    return File.Exists(b) ? b : a;
  }
}
