using System.Collections.Concurrent;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace AAA;

/// <summary>
/// חסימת קבצים לפי סוג – לפי החתימה הפנימית (ה-magic bytes), לא לפי הסיומת,
/// כך ששינוי ידני של הסיומת לא עוקף את החסימה.
///
/// השיטה (בלי סריקה של כל המחשב):
///  • שירות הוואצ'דוג (SYSTEM) מאזין לכל כונן קבוע/נשלף דרך FileSystemWatcher (מנגנון
///    ההתראות המובנה של Windows – מונחה-אירועים, לא סריקה). על כל קובץ חדש / ששמו שונה
///    הוא קורא רק את ההתחלה שלו, מזהה את הסוג, ואם הסוג חסום – נועל אותו בהרשאות
///    (דחיית קריאה לחשבונות היעד). מרגע זה כל תוכנה שתנסה לפתוח אותו תקבל "הגישה נדחתה".
///  • החסימה חלה גם על תוכנות שהשירות לא מכיר (כי Windows עצמה דוחה את הקריאה),
///    ובלי מנהל התקן / חתימה דיגיטלית בתשלום.
///  • קבצים שכבר היו במחשב לפני ההפעלה לא נבדקים (אין סריקה). כל קובץ חדש – כן.
///  • קבצים דחוסים (ZIP/RAR) לא נחסמים, לפי בחירת המשתמש. (מסמכי Office בנויים כ-ZIP ולכן
///    ממילא אינם מזוהים כתמונה/וידאו/שמע.)
///
/// הנעילה הפיכה: כל קובץ שננעל נרשם, וביטול מסיר את הדחייה.
/// </summary>
static class FileTypes
{
  // ---------- קטלוג הסוגים ----------

  public sealed record Group(string Id, string Title, string Exts);

  /// <summary>הקבוצות המובנות (מזוהות לפי חתימה פנימית)</summary>
  public static readonly Group[] Groups =
  {
    new("images", "תמונות", "JPG, PNG, GIF, BMP, WEBP, HEIC, TIFF"),
    new("video",  "וידאו",  "MP4, MKV, AVI, MOV, WEBM, WMV, FLV"),
    new("audio",  "שמע",    "MP3, WAV, M4A, OGG, FLAC, WMA"),
  };

  public static string GroupTitle(string id) => Groups.FirstOrDefault(g => g.Id == id)?.Title ?? id;

  /// <summary>מזהה את קבוצת הסוג לפי תחילת הקובץ. null = לא סוג מזוהה (או סוג שאינו חסום).</summary>
  public static string? DetectGroup(byte[] h)
  {
    bool M(int off, params byte[] b)
    {
      if (h.Length < off + b.Length) return false;
      for (int i = 0; i < b.Length; i++) if (h[off + i] != b[i]) return false;
      return true;
    }

    // מיכל RIFF: WEBP (תמונה) / AVI (וידאו) / WAVE (שמע)
    if (M(0, 0x52, 0x49, 0x46, 0x46))
    {
      if (M(8, 0x57, 0x45, 0x42, 0x50)) return "images"; // WEBP
      if (M(8, 0x41, 0x56, 0x49, 0x20)) return "video";  // AVI
      if (M(8, 0x57, 0x41, 0x56, 0x45)) return "audio";  // WAVE
      return null;
    }

    // מיכל ISO-BMFF (…ftyp): לפי המותג (brand) בבתים 8..11
    if (M(4, 0x66, 0x74, 0x79, 0x70) && h.Length >= 12)
    {
      var brand = Encoding.ASCII.GetString(h, 8, 4).Trim().ToLowerInvariant();
      if (brand is "heic" or "heix" or "heis" or "hevc" or "hevx" or "mif1" or "msf1" or "avif" or "avis") return "images";
      if (brand is "m4a" or "m4b" or "m4p" or "f4a" or "f4b" or "aax") return "audio";
      return "video"; // mp4, mov/qt, m4v, 3gp וכו'
    }

    // תמונות
    if (M(0, 0xFF, 0xD8, 0xFF)) return "images";                       // JPG
    if (M(0, 0x89, 0x50, 0x4E, 0x47)) return "images";                // PNG
    if (M(0, 0x47, 0x49, 0x46, 0x38)) return "images";                // GIF8
    if (M(0, 0x42, 0x4D)) return "images";                            // BMP
    if (M(0, 0x49, 0x49, 0x2A, 0x00) || M(0, 0x4D, 0x4D, 0x00, 0x2A)) return "images"; // TIFF

    // וידאו
    if (M(0, 0x1A, 0x45, 0xDF, 0xA3)) return "video";                 // MKV / WEBM
    if (M(0, 0x46, 0x4C, 0x56, 0x01)) return "video";                 // FLV
    if (M(0, 0x30, 0x26, 0xB2, 0x75)) return "video";                 // ASF (WMV/WMA – ממופה לוידאו)

    // שמע
    if (M(0, 0x49, 0x44, 0x33)) return "audio";                       // MP3 (ID3)
    if (M(0, 0xFF, 0xFB) || M(0, 0xFF, 0xF3) || M(0, 0xFF, 0xF2)) return "audio"; // MP3 (frame)
    if (M(0, 0x4F, 0x67, 0x67, 0x53)) return "audio";                // OGG
    if (M(0, 0x66, 0x4C, 0x61, 0x43)) return "audio";                // FLAC

    return null;
  }

  // ---------- בדיקה אם קובץ חסום ----------

  /// <summary>null = מותר; אחרת סיבת החסימה (שם הקבוצה / "סיומת X")</summary>
  public static string? Reason(string path, HashSet<string> groups, HashSet<string> extraExts)
  {
    // סיומות שהמשתמש הוסיף ידנית – לפי שם הסיומת
    var ext = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
    if (ext.Length > 0 && extraExts.Contains(ext)) return "סיומת ." + ext;

    if (groups.Count == 0) return null;
    byte[] head;
    try
    {
      using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
      head = new byte[16];
      int n = fs.Read(head, 0, 16);
      if (n < 16) Array.Resize(ref head, n);
    }
    catch { return null; } // עדיין בכתיבה / לא נגיש – יטופל בניסיון הבא
    var g = DetectGroup(head);
    return g != null && groups.Contains(g) ? "סוג קובץ: " + GroupTitle(g) : null;
  }

  // ---------- נעילת/שחרור קובץ בהרשאות ----------

  const FileSystemRights ReadMask = FileSystemRights.Read | FileSystemRights.ExecuteFile;
  static string RecordFile => Path.Combine(AppPaths.Root, "ft_locked.tsv");
  static readonly object RecGate = new();

  /// <summary>מוסיף "דחה קריאה" לקובץ עבור חשבונות היעד, ורושם כדי שאפשר יהיה לבטל</summary>
  public static bool Lock(string path, IEnumerable<string> sids)
  {
    try
    {
      var fi = new FileInfo(path);
      var sec = fi.GetAccessControl();
      var added = false;
      foreach (var sid in sids)
      {
        sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), ReadMask, AccessControlType.Deny));
        lock (RecGate) File.AppendAllText(RecordFile, sid + "\t" + path + Environment.NewLine, Encoding.UTF8);
        added = true;
      }
      if (added) fi.SetAccessControl(sec);
      return added;
    }
    catch (Exception ex) { Log.Write("FileTypes.Lock " + path + ": " + ex.Message); return false; }
  }

  /// <summary>מסיר את כל נעילות הקריאה שהוספנו (לכל הקבצים שנרשמו). מוחק את הרישום.</summary>
  public static string UnlockAll()
  {
    if (!File.Exists(RecordFile)) return "אין קבצים נעולים לפי סוג.";
    int ok = 0, fail = 0;
    List<string> lines;
    lock (RecGate) lines = File.ReadAllLines(RecordFile, Encoding.UTF8).ToList();
    foreach (var l in lines.Distinct())
    {
      var t = l.Split('\t');
      if (t.Length < 2) continue;
      try
      {
        var fi = new FileInfo(t[1]);
        if (!fi.Exists) { ok++; continue; }
        var sec = fi.GetAccessControl();
        foreach (FileSystemAccessRule r in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
          if (r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Value == t[0] && (r.FileSystemRights & FileSystemRights.ReadData) != 0)
            sec.RemoveAccessRuleSpecific(r);
        fi.SetAccessControl(sec);
        ok++;
      }
      catch (Exception ex) { fail++; Log.Write("FileTypes.UnlockAll " + t[1] + ": " + ex.Message); }
    }
    try { lock (RecGate) File.Delete(RecordFile); } catch { }
    return $"שוחררו {ok} קבצים" + (fail > 0 ? $" ({fail} נכשלו)" : "") + ".";
  }

  // ---------- המאזין (רץ בתוך שירות הוואצ'דוג, כ-SYSTEM) ----------

  static readonly List<FileSystemWatcher> _watchers = new();
  static readonly BlockingCollection<string> _queue = new(new ConcurrentQueue<string>());
  static Thread? _worker;
  static volatile bool _running;

  static volatile string[] _sids = Array.Empty<string>();
  static HashSet<string> _groups = new();
  static HashSet<string> _extra = new();
  static volatile bool _learning;

  static readonly string[] SkipRoots =
  {
    Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\",
    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + "\\",
    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) + "\\",
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft") + "\\", // תמונות חשבון וכו'
    AppPaths.Root + "\\",
  };

  /// <summary>חלקי נתיב שלא נוגעים בהם: תמונות ש-Windows עצמה צריכה (רקע, מטמון סמלים/תמונות ממוזערות, אריחים),
  /// ותיקיית "מידע מהטכנאי" – הקבצים שהמנהל משאיר למשתמש בלשונית "משתמש ו-USB"</summary>
  static readonly string[] SkipParts =
  {
    @"\AppData\Local\Microsoft\Windows\",        // Explorer: thumbcache, iconcache, WebCache, INetCache של המערכת
    @"\AppData\Roaming\Microsoft\Windows\Themes\", // תמונת הרקע (TranscodedWallpaper)
    @"\AppData\Local\Microsoft\Windows\Themes\",
    @"\AppData\Roaming\Microsoft\Windows\AccountPictures\",
    @"\AppData\Local\ConnectedDevicesPlatform\",
    @"\AppData\Local\Packages\Microsoft.Windows.ContentDeliveryManager_", // Spotlight
    @"\AppData\Local\Packages\MicrosoftWindows.Client.", // תפריט התחל / שורת המשימות
    @"\AppData\Local\Packages\Microsoft.Windows.StartMenuExperienceHost_",
    @"\AppData\Local\Packages\Microsoft.Windows.ShellExperienceHost_",
    @"\Users\Public\AccountPictures\",
    @"\Users\Default\",
    @"\System Volume Information\",
    @"\$Recycle.Bin\",
    "\\" + UserFiles.FolderName + "\\",
  };

  static bool Skip(string path)
  {
    foreach (var r in SkipRoots) if (path.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return true;
    foreach (var p in SkipParts) if (path.Contains(p, StringComparison.OrdinalIgnoreCase)) return true;
    return false;
  }

  /// <summary>האם הרשומה ביומן החסימות שייכת לחסימת סוגי קבצים (ולא לחסימת תוכנה)</summary>
  public static bool IsFileTypeReason(string reason) =>
    reason.StartsWith("סוג קובץ", StringComparison.Ordinal) || reason.StartsWith("סיומת", StringComparison.Ordinal);

  /// <summary>משחרר קובץ אחד (מסיר את דחיית הקריאה שהוספנו לכל החשבונות)</summary>
  public static string UnlockOne(string path)
  {
    try
    {
      var fi = new FileInfo(path);
      if (!fi.Exists) return "הקובץ כבר לא קיים.";
      var sec = fi.GetAccessControl();
      int n = 0;
      foreach (FileSystemAccessRule r in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
        if (r.AccessControlType == AccessControlType.Deny && (r.FileSystemRights & FileSystemRights.ReadData) != 0 && r.IdentityReference.Value.StartsWith("S-1-5-21"))
        { sec.RemoveAccessRuleSpecific(r); n++; }
      fi.SetAccessControl(sec);
      return n > 0 ? "הקובץ שוחרר." : "הקובץ לא היה נעול.";
    }
    catch (Exception ex) { return "השחרור נכשל: " + ex.Message; }
  }

  /// <summary>האם הקובץ נעול כרגע לקריאה (על ידינו)</summary>
  public static bool IsLocked(string path)
  {
    try
    {
      foreach (FileSystemAccessRule r in new FileInfo(path).GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier)))
        if (r.AccessControlType == AccessControlType.Deny && (r.FileSystemRights & FileSystemRights.ReadData) != 0) return true;
    }
    catch { }
    return false;
  }

  /// <summary>(מחדש) מפעיל את המאזין לפי ההגדרות. נקרא מתוך הוואצ'דוג כשההגדרות משתנות.</summary>
  public static void Apply(Config cfg, IEnumerable<string> targetSids, IEnumerable<LocalUser> users)
  {
    Stop();
    if (!cfg.FileTypesEnabled) return;
    _groups = new HashSet<string>(cfg.BlockedFileGroups);
    _extra = new HashSet<string>(cfg.BlockedExtra.Select(e => e.TrimStart('.').ToLowerInvariant()), StringComparer.OrdinalIgnoreCase);
    _learning = cfg.FileTypesLearning;
    _sids = (cfg.FileTypesAllAccounts
        ? users.Where(u => u.Sid.StartsWith("S-1-5-21")).Select(u => u.Sid)
        : targetSids).Distinct().ToArray();
    if (_sids.Length == 0 || (_groups.Count == 0 && _extra.Count == 0)) { Log.Write("FileTypes: nothing to enforce"); return; }

    _running = true;
    _worker = new Thread(Worker) { IsBackground = true, Name = "filetypes" };
    _worker.Start();
    RefreshDrives();
    Log.Write($"FileTypes started: drives={_watchers.Count} sids={_sids.Length} groups={_groups.Count} extra={_extra.Count} learning={_learning}");
  }

  /// <summary>
  /// מוסיף מאזין לכל כונן שחובר (גם דיסק-און-קי שחובר אחרי ההפעלה) ומסיר מאזינים של כוננים שנותקו.
  /// רק NTFS / ReFS – בכוננים בלי הרשאות (FAT / exFAT) אי אפשר לנעול קובץ.
  /// נקרא מהוואצ'דוג כל כמה שניות.
  /// </summary>
  public static void RefreshDrives()
  {
    if (!_running) return;
    lock (_watchers)
    {
      var ready = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      foreach (var d in DriveInfo.GetDrives())
      {
        try
        {
          if (!d.IsReady) continue;
          if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
          if (d.DriveFormat != "NTFS" && d.DriveFormat != "ReFS") continue;
          ready.Add(d.RootDirectory.FullName);
        }
        catch { }
      }
      foreach (var w in _watchers.Where(w => !ready.Contains(w.Path)).ToList())
      {
        try { w.EnableRaisingEvents = false; w.Dispose(); } catch { }
        _watchers.Remove(w);
      }
      foreach (var root in ready.Where(r => !_watchers.Any(w => w.Path.Equals(r, StringComparison.OrdinalIgnoreCase))))
      {
        try
        {
          var w = new FileSystemWatcher(root)
          {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName,
            InternalBufferSize = 64 * 1024,
          };
          w.Created += (_, e) => _queue.TryAdd(e.FullPath);
          w.Renamed += (_, e) => _queue.TryAdd(e.FullPath);
          w.Error += (_, e) => Log.Write("FileTypes watcher error: " + e.GetException().Message);
          w.EnableRaisingEvents = true;
          _watchers.Add(w);
        }
        catch (Exception ex) { Log.Write("FileTypes watch " + root + ": " + ex.Message); }
      }
    }
  }

  public static void Stop()
  {
    _running = false;
    lock (_watchers)
    {
      foreach (var w in _watchers) { try { w.EnableRaisingEvents = false; w.Dispose(); } catch { } }
      _watchers.Clear();
    }
    try { _worker?.Join(1500); } catch { }
    _worker = null;
    while (_queue.TryTake(out _)) { }
  }

  static void Worker()
  {
    while (_running)
    {
      string path = "";
      try { if (!_queue.TryTake(out path!, 500)) continue; }
      catch { break; }
      try
      {
        if (Skip(path)) continue;
        // הקובץ אולי עדיין בכתיבה – ננסה כמה פעמים
        string? reason = null;
        for (int i = 0; i < 6; i++)
        {
          if (!File.Exists(path)) break;
          reason = Reason(path, _groups, _extra);
          if (reason != null || CanRead(path)) break;
          Thread.Sleep(400);
        }
        if (reason == null) continue;
        bool locked = false;
        if (!_learning) locked = Lock(path, _sids);
        WriteLog(path, reason, locked);
      }
      catch (Exception ex) { Log.Write("FileTypes worker: " + ex.Message); }
    }
  }

  static bool CanRead(string path)
  {
    try { using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return true; }
    catch { return false; }
  }

  /// <summary>כותב ליומן החסימות המשותף (אותו פורמט של הוואצ'דוג, כדי שיופיע ב"יומן חסימות")</summary>
  static void WriteLog(string path, string reason, bool locked)
  {
    try
    {
      var fi = new FileInfo(AppPaths.BlockedLog);
      if (fi.Exists && fi.Length > 1_000_000) { File.Delete(AppPaths.BlockedLog + ".old"); fi.MoveTo(AppPaths.BlockedLog + ".old"); }
      var sid = _sids.Length > 0 ? _sids[0] : "";
      try
      {
        var owner = new FileInfo(path).GetAccessControl().GetOwner(typeof(SecurityIdentifier))?.Value;
        if (owner != null && _sids.Contains(owner)) sid = owner;
      }
      catch { }
      File.AppendAllText(AppPaths.BlockedLog,
        $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{sid}\t{(locked ? "נסגר" : "למידה")}\t{reason}\t{path}{Environment.NewLine}", Encoding.UTF8);
    }
    catch { }
  }
}
