using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace AAA;

/// <summary>קבצים שהטכנאי משאיר בחשבון היעד, ונעילת כתיבה לשולחן העבודה ולתיקיות האישיות</summary>
static class UserFiles
{
  public const string FolderName = "מידע מהטכנאי";
  const string ShellFolders = @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";

  static readonly (string value, string fallback)[] Personal =
  {
    ("Desktop", "Desktop"), ("Personal", "Documents"), ("{374DE290-123F-4565-9164-39C4925E467B}", "Downloads"),
    ("My Pictures", "Pictures"), ("My Music", "Music"), ("My Video", "Videos"),
  };

  static string ShellFolder(LocalUser u, string value, string fallback)
  {
    try
    {
      using var hive = UserHive.Open(u.Sid, u.ProfilePath);
      using var k = hive?.Root.OpenSubKey(ShellFolders);
      if (k?.GetValue(value, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string raw && raw.Length > 0)
      {
        var p = raw.Replace("%USERPROFILE%", u.ProfilePath, StringComparison.OrdinalIgnoreCase);
        p = Environment.ExpandEnvironmentVariables(p);
        if (Directory.Exists(p)) return p;
      }
    }
    catch (Exception ex) { Log.Write("ShellFolder: " + ex.Message); }
    return Path.Combine(u.ProfilePath, fallback);
  }

  public static string Desktop(LocalUser u) => ShellFolder(u, "Desktop", "Desktop");
  public static string TechFolder(LocalUser u) => Path.Combine(Desktop(u), FolderName);
  public static IEnumerable<string> PersonalFolders(LocalUser u) => Personal.Select(p => ShellFolder(u, p.value, p.fallback)).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);

  public static void WriteTech(LocalUser u, string text)
  {
    var dir = TechFolder(u);
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, "פרטי הטכנאי.txt"), text.Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"), new UTF8Encoding(true));
  }

  public static void AddFile(LocalUser u, string src)
  {
    var dir = TechFolder(u);
    Directory.CreateDirectory(dir);
    File.Copy(src, Path.Combine(dir, Path.GetFileName(src)), true);
  }

  static SecurityIdentifier Sid(string s) => new(s);
  static readonly SecurityIdentifier System_ = new(WellKnownSidType.LocalSystemSid, null);
  static readonly SecurityIdentifier Admins = new(WellKnownSidType.BuiltinAdministratorsSid, null);
  static readonly SecurityIdentifier OwnerRights = new("S-1-3-4");
  const InheritanceFlags Inh = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

  public static bool IsProtected(LocalUser u)
  {
    try { var d = new DirectoryInfo(TechFolder(u)); return d.Exists && d.GetAccessControl().AreAccessRulesProtected; } catch { return false; }
  }

  /// <summary>
  /// נעילת "מידע מהטכנאי": המשתמש יכול רק לקרוא. כדי שלא יוכל למחוק / לשנות שם לתיקייה עצמה – על שולחן העבודה נוסף
  /// "דחה מחיקת פריטים" (לתיקייה בלבד, בלי ירושה), כך שקבצים אחרים שלו על שולחן העבודה נשארים ניתנים למחיקה כרגיל.
  /// </summary>
  public static string Protect(LocalUser u, bool on)
  {
    try
    {
      var dir = new DirectoryInfo(TechFolder(u));
      if (!dir.Exists) dir.Create();
      var desk = new DirectoryInfo(Desktop(u));
      var me = Sid(u.Sid);
      if (on)
      {
        var sec = new DirectorySecurity();
        sec.SetOwner(Admins);
        sec.SetAccessRuleProtection(true, false);
        sec.AddAccessRule(new FileSystemAccessRule(System_, FileSystemRights.FullControl, Inh, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(Admins, FileSystemRights.FullControl, Inh, PropagationFlags.None, AccessControlType.Allow));
        sec.AddAccessRule(new FileSystemAccessRule(me, FileSystemRights.ReadAndExecute, Inh, PropagationFlags.None, AccessControlType.Allow));
        Privileges.Enable("SeRestorePrivilege"); Privileges.Enable("SeTakeOwnershipPrivilege");
        dir.SetAccessControl(sec);
        foreach (var f in dir.GetFiles("*", SearchOption.AllDirectories))
        {
          var fs = f.GetAccessControl(); fs.SetAccessRuleProtection(false, false);
          foreach (FileSystemAccessRule r in fs.GetAccessRules(true, false, typeof(SecurityIdentifier))) fs.RemoveAccessRuleSpecific(r);
          f.SetAccessControl(fs);
        }
        var ds = desk.GetAccessControl();
        ds.AddAccessRule(new FileSystemAccessRule(me, FileSystemRights.DeleteSubdirectoriesAndFiles, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny));
        ds.AddAccessRule(new FileSystemAccessRule(OwnerRights, FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny));
        desk.SetAccessControl(ds);
        Log.Write("Protect tech folder for " + u.Name);
        return "התיקייה ננעלה: המשתמש יכול לפתוח ולקרוא, אבל לא למחוק, לשנות או להוסיף.";
      }
      var s2 = dir.GetAccessControl();
      s2.SetAccessRuleProtection(false, false);
      foreach (FileSystemAccessRule r in s2.GetAccessRules(true, false, typeof(SecurityIdentifier))) s2.RemoveAccessRuleSpecific(r);
      s2.AddAccessRule(new FileSystemAccessRule(Admins, FileSystemRights.FullControl, Inh, PropagationFlags.None, AccessControlType.Allow));
      dir.SetAccessControl(s2);
      // כלל ה-OwnerRights על שולחן העבודה משותף גם ל"חסום יצירת קבצים" – אם היא עדיין פעילה, הכלל נשאר
      bool deskCreateLocked = HasCreateDeny(desk, u.Sid);
      RemoveDeny(desk, deskCreateLocked ? new[] { me } : new[] { me, OwnerRights }, FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions);
      return "הנעילה הוסרה.";
    }
    catch (Exception ex) { Log.Write("Protect: " + ex); return "הפעולה נכשלה: " + ex.Message; }
  }

  static void RemoveDeny(DirectoryInfo d, IEnumerable<SecurityIdentifier> who, FileSystemRights any)
  {
    var sec = d.GetAccessControl();
    var set = who.Select(w => w.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
    foreach (FileSystemAccessRule r in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
      if (r.AccessControlType == AccessControlType.Deny && set.Contains(r.IdentityReference.Value) && (r.FileSystemRights & any) != 0)
        sec.RemoveAccessRuleSpecific(r);
    d.SetAccessControl(sec);
  }

  /// <summary>האם על התיקייה יש כלל "דחה יצירת קבצים" למשתמש (כלומר "חסום יצירת קבצים" פעיל)</summary>
  static bool HasCreateDeny(DirectoryInfo d, string sid)
  {
    try
    {
      foreach (FileSystemAccessRule r in d.GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier)))
        if (r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Value.Equals(sid, StringComparison.OrdinalIgnoreCase) && (r.FileSystemRights & FileSystemRights.CreateFiles) != 0)
          return true;
    }
    catch { }
    return false;
  }

  const FileSystemRights NoCreate = FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories;

  /// <summary>
  /// נעילת כתיבה: המשתמש לא יוכל ליצור קבצים / תיקיות חדשים בתיקיות (למשל להעתיק מדיסק-און-קי לשולחן העבודה).
  /// קבצים קיימים נשארים פתוחים לעריכה.
  /// </summary>
  public static string LockCreate(LocalUser u, IEnumerable<string> folders, bool on)
  {
    var errs = new List<string>(); int n = 0;
    foreach (var f in folders)
    {
      try
      {
        var d = new DirectoryInfo(f);
        if (!d.Exists) continue;
        if (on)
        {
          var sec = d.GetAccessControl();
          sec.AddAccessRule(new FileSystemAccessRule(Sid(u.Sid), NoCreate, InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Deny));
          sec.AddAccessRule(new FileSystemAccessRule(OwnerRights, FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny));
          d.SetAccessControl(sec);
        }
        else
        {
          // כלל ה-OwnerRights על שולחן העבודה משותף גם לנעילת "מידע מהטכנאי" – אם היא עדיין פעילה, הכלל נשאר
          bool keepOwner = IsProtected(u) && string.Equals(d.FullName.TrimEnd('\\'), Desktop(u).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
          RemoveDeny(d, keepOwner ? new[] { Sid(u.Sid) } : new[] { Sid(u.Sid), OwnerRights }, NoCreate | FileSystemRights.ChangePermissions);
        }
        n++;
      }
      catch (Exception ex) { errs.Add(Path.GetFileName(f) + ": " + ex.Message); }
    }
    return (on ? $"ננעלו {n} תיקיות ליצירת קבצים חדשים." : $"הנעילה הוסרה מ-{n} תיקיות.") + (errs.Count > 0 ? "\n" + string.Join("\n", errs) : "");
  }
}
