using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AAA;

public partial class MainWindow
{
  // ===================== 6. רשימה לבנה =====================
  UIElement PageWhitelist()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("רשימה לבנה – מה מותר לרוץ"));
    sp.Children.Add(Para("ברירת המחדל: הכל חסום. מותר רק מה שמוגדר כאן. שתי שיטות שעובדות יחד: AppLocker (כלי מובנה של Windows – חוסם לפני שהתוכנה עולה) ו-Watchdog (שירות שסוגר מיד כל תהליך שאינו ברשימה). המנהל לא מושפע – הוא מתקין ומעדכן כרגיל."));
    sp.Children.Add(Card(H2("איך עובדים: מצב בדיקה ← אכיפה", "\uE946"),
      Para("מצב בדיקה (AppLocker) ומצב למידה (וואצ'דוג) לא חוסמים כלום – רק רושמים ביומן מה היה נחסם. כך בודקים בלי לשבור את המחשב.", Ink),
      Small("1. כאן: להפעיל AppLocker ב\"מצב בדיקה\" ואת הוואצ'דוג עם \"מצב למידה\", וללחוץ \"החל שינויים\"."),
      Small("2. להתחבר לחשבון היעד ולפתוח כל תוכנה שהוא צריך (אוצריא, וורד וכו'), לעבוד בה קצת – כולל פתיחה ושמירה של קבצים."),
      Small("3. לחזור לחשבון המנהל ← \"יומן חסימות\" ← \"רענן\". כל מה שהיה נחסם מופיע שם מקובץ לפי תוכנה. תוכנה שאתה רוצה – \"אשר את כולם\". מה שלא מוכר לך או לא רצוי – להשאיר חסום."),
      Small("4. לחזור על 2–3 עד שהיומן לא מציג יותר דברים שאתה צריך."),
      Small("5. ההכרעה הסופית: כאן ← AppLocker ל\"מצב אכיפה\" ולכבות את \"מצב למידה\" בוואצ'דוג ← \"החל שינויים\". מעכשיו מה שלא ברשימה – לא ירוץ."),
      Small("תוכנה שהתגלתה מאוחר יותר כחסרה: היא תופיע ביומן כ\"נחסם\" – מתירים אותה משם, \"החל שינויים\", וזהו. לבדיקה בצד: לשונית \"מצב ואבטחה\" מראה מה חל בפועל על כל חשבון."),
      Small("שתי השיטות עמידות בפני משתמש רגיל בלבד. מנהל יכול לבטל אותן.", Warn)));

    // ----- מצב -----
    var mode = Card(H2("מה מותר", ""),
      Dialogs.Segment(new[] { "מחמיר – רק תוכנות מאושרות", "רגיל – כל Program Files" }, Cfg.AllowProgramFiles ? 1 : 0,
        k => { Cfg.AllowProgramFiles = k == 1; MarkDirty(); Refresh(); }));
    var msp = (StackPanel)mode.Child;
    msp.Children.Add(Small("תמיד מותר: תיקיית Windows – חוץ מתתי-התיקיות שמשתמש רגיל יכול לכתוב אליהן (Temp, Tasks, Tracing, System32\\Tasks, spool\\drivers\\color ועוד 14), שמוחרגות כדי שלא יעתיק לשם EXE ויריץ."));
    if (!Cfg.AllowProgramFiles)
      msp.Children.Add(Small("מחמיר: מותרות רק התיקיות והחתימות שבלשונית \"תוכנות מורשות\". כל תוכנה שתותקן בעתיד – חסומה עד שתתיר אותה."));
    else
    {
      msp.Children.Add(Small("רגיל: כל Program Files ו-Program Files (x86) מותרים, כי משתמש רגיל לא יכול לכתוב לשם. כל תוכנה שהמנהל מתקין – תרוץ."));
      msp.Children.Add(Small("חריגים אוטומטיים: Edge, נגן המדיה הישן, Internet Explorer, PowerShell 7, Git ועוד – וגם כל תיקייה ב-Program Files שמשתמש רגיל יכול לכתוב אליה (נסרקת בכל \"החל שינויים\")."));
      if (Cfg.PfWritable.Count > 0)
      {
        msp.Children.Add(Para($"תיקיות פתוחות לכתיבה שנמצאו בסריקה האחרונה ({Cfg.PfWritable.Count}) – מוחרגות:", Warn, 13));
        foreach (var w in Cfg.PfWritable.Take(30)) msp.Children.Add(PathText(w));
        if (Cfg.PfWritable.Count > 30) msp.Children.Add(Small($"ועוד {Cfg.PfWritable.Count - 30}…"));
      }
      msp.Children.Add(Btn("סרוק עכשיו תיקיות פתוחות לכתיבה", async () =>
      {
        List<string>? r = null;
        // הסריקה לא רצה / נכשלה – לא מוחקים את רשימת התיקיות שכבר נמצאה
        if (!await Busy("סורק את Program Files…", () => Task.Run(() => r = ProgramFilesScan.FindWritable(Cfg.TargetSids))) || r == null) return;
        Cfg.PfWritable = r; MarkDirty(); Refresh();
        Say(Cfg.PfWritable.Count == 0 ? "לא נמצאו תיקיות פתוחות לכתיבה ב-Program Files." : $"נמצאו {Cfg.PfWritable.Count} תיקיות. הן יוחרגו בהחלה הבאה.");
      }));
    }
    // אפליקציות חנות – משפיע גם על AppLocker וגם על הוואצ'דוג, ולכן כאן ולא בכרטיס של AppLocker
    msp.Children.Add(Toggle("הגבל גם אפליקציות חנות (APPX / MSIX)", null, Cfg.AppLockerStrictPackaged, on => { Cfg.AppLockerStrictPackaged = on; Refresh(); },
      warn: Cfg.AppLockerStrictPackaged ? null : "כבוי: המשתמש יכול להתקין לעצמו מהחנות דפדפן (Firefox, Brave ועוד) – והוא ירוץ",
      tip: Tips.StrictPackaged + "\n\nחל גם על AppLocker וגם על הוואצ'דוג. אפליקציות מותרות – בלשונית \"תוכנות מורשות\" (אפליקציות חנות מותרות)."));
    sp.Children.Add(mode);

    // ----- AppLocker -----
    bool home = AppLocker.IsHome();
    var al = Card(H2("AppLocker", ""),
      Small($"מערכת: {AppLocker.Edition()}.  שירות AppIDSvc: {AppLocker.ServiceState()}.  כללים פעילים מהתוכנה: {(Cfg.AppLockerApplied ? "כן" : "לא")}"));
    var alsp = (StackPanel)al.Child;
    if (home) alsp.Children.Add(Para("זו גרסת Home. לפי Microsoft הוסרה בדיקת המהדורה, אבל ב-Home אין ממשק ניהול ל-AppLocker – חובה לבדוק במצב בדיקה שהאירועים נרשמים. אם לא – להסתמך על הוואצ'דוג.", Warn));
    alsp.Children.Add(Toggle("הפעל AppLocker", null, Cfg.AppLockerEnabled, on => Cfg.AppLockerEnabled = on, tip: Tips.AppLocker));
    alsp.Children.Add(Dialogs.Segment(new[] { "מצב בדיקה בלבד (רק נרשם ביומן)", "מצב אכיפה (חוסם)" }, Cfg.AppLockerAuditOnly ? 0 : 1,
      k => { Cfg.AppLockerAuditOnly = k == 0; MarkDirty(); }));
    alsp.Children.Add(Small("הכללים: מנהלים שאינם חשבון יעד – הכל (לפי החשבון האישי, גם בלי \"הפעל כמנהל\"). כולם – תיקיית Windows (בלי התיקיות הפתוחות לכתיבה), תיקיות מאושרות, היתרים לפי חתימה" + (Cfg.AllowProgramFiles ? ", Program Files (עם חריגים)" : "") + ". קובצי התקנה (MSI) – רק מנהלים. סקריפטים (bat, ps1, vbs, js) – רק מתוך המקומות המותרים. DLL – לא נבדקים."));
    alsp.Children.Add(Btn("הצג את קובץ הכללים שייווצר", () =>
    {
      var w = new Window { Title = "AppLocker XML", Width = 900, Height = 600, Owner = this, FlowDirection = FlowDirection.LeftToRight };
      var xml = AppLocker.BuildXml(Cfg).Replace("><", ">\n<");
      w.Content = new TextBox { Text = xml, IsReadOnly = true, FontFamily = new FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Style = null };
      w.ShowDialog();
    }, glyph: ""));
    sp.Children.Add(al);

    // ----- Watchdog -----
    var wd = Card(H2("Watchdog (שירות שמירה)", ""),
      Small($"מצב השירות: {Watchdog.Status()}. השירות רץ כ-SYSTEM, עולה עם המחשב ומופעל מחדש אוטומטית אם נסגר. בודק כל רבע שנייה את התהליכים של חשבונות היעד."));
    var wdsp = (StackPanel)wd.Child;
    wdsp.Children.Add(Toggle("הפעל את הוואצ'דוג", null, Cfg.WatchdogEnabled, on => Cfg.WatchdogEnabled = on, tip: Tips.Watchdog));
    wdsp.Children.Add(Toggle("מצב למידה – לא לסגור, רק לרשום ביומן", null, Cfg.WatchdogLearning, on => Cfg.WatchdogLearning = on, tip: Tips.Learning));
    sp.Children.Add(wd);

    // ----- כלים חסומים -----
    var dt = Card(H2("כלים חסומים בתוך Windows (לחשבון היעד בלבד)", ""),
      Small("תיקיית Windows מותרת כולה – אבל אלה כלים שבהם אפשר לבטל חסימות. נחסמים גם ב-AppLocker (כלל דחייה לחשבון היעד) וגם בוואצ'דוג."));
    var dtsp = (StackPanel)dt.Child;
    dtsp.Children.Add(Row(
      Btn("סמן מומלצים", () => { foreach (var t in Whitelist.DenyTools.Where(t => t.Recommended)) Cfg.DenyTools.Add(t.Id); MarkDirty(); Refresh(); }, true, ""),
      Btn("כבה הכל", () => { Cfg.DenyTools.Clear(); MarkDirty(); Refresh(); }, glyph: "", tip: "מבטל את החסימה של כל הכלים.")));
    foreach (var t in Whitelist.DenyTools)
    {
      var id = t.Id;
      dtsp.Children.Add(Toggle(t.Title, t.Recommended ? null : "לא מומלץ להדליק בלי צורך.", Cfg.DenyTools.Contains(id), on => { if (on) Cfg.DenyTools.Add(id); else Cfg.DenyTools.Remove(id); }, tip: Tips.Tool(id, t.Title)));
    }
    sp.Children.Add(dt);
    return sp;
  }

  // ===================== 7. יומן =====================
  List<AppLocker.Hit>? _alHits;
  readonly HashSet<string> _logExpanded = new(StringComparer.OrdinalIgnoreCase);
  DateTime _logStamp = DateTime.Now;

  record LogHit(DateTime Time, string User, string Path, bool Blocked, string Source, string Reason);

  /// <summary>שם קריא לקובץ שנחסם: שם המוצר מתוך הקובץ, שם אפליקציית החנות, או שם הקובץ</summary>
  static string FriendlyName(string path)
  {
    var wa = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + "\\";
    if (path.StartsWith(wa, StringComparison.OrdinalIgnoreCase))
    {
      var pkg = path[wa.Length..].Split('\\')[0].Split('_')[0];
      return KnownPackages.GetValueOrDefault(pkg) ?? pkg;
    }
    try
    {
      if (File.Exists(path))
      {
        var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
        var n = !string.IsNullOrWhiteSpace(vi.ProductName) ? vi.ProductName! : vi.FileDescription;
        if (!string.IsNullOrWhiteSpace(n) && !n.Contains("Operating System", StringComparison.OrdinalIgnoreCase)) return n.Trim();
        if (!string.IsNullOrWhiteSpace(vi.FileDescription)) return vi.FileDescription!.Trim();
      }
    }
    catch { }
    return Path.GetFileNameWithoutExtension(path);
  }

  static readonly Dictionary<string, string> KnownPackages = new(StringComparer.OrdinalIgnoreCase)
  {
    ["Microsoft.WindowsStore"] = "חנות Microsoft", ["Microsoft.Windows.Photos"] = "תמונות", ["Microsoft.WindowsCalculator"] = "מחשבון",
    ["Microsoft.WindowsNotepad"] = "פנקס רשימות", ["Microsoft.Paint"] = "צייר", ["Microsoft.ScreenSketch"] = "כלי החיתוך",
    ["Microsoft.WindowsTerminal"] = "Windows Terminal", ["Microsoft.ZuneMusic"] = "נגן המדיה", ["Microsoft.Copilot"] = "Copilot",
    ["Microsoft.DesktopAppInstaller"] = "מתקין האפליקציות (winget)", ["MicrosoftWindows.Client.WebExperience"] = "ווידג'טים",
  };

  /// <summary>מפתח קיבוץ: התוכנה שאליה הקובץ שייך (תיקייה ראשית ב-Program Files / AppData, חבילת חנות, או שם המוצר)</summary>
  static string GroupKey(string path)
  {
    var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles).TrimEnd('\\') + "\\";
    var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86).TrimEnd('\\') + "\\";
    foreach (var root in new[] { pf + "WindowsApps\\", pf, pf86 })
      if (path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
      {
        var first = path[root.Length..].Split('\\')[0];
        return root.EndsWith("WindowsApps\\") ? "pkg:" + first.Split('_')[0] : root + first;
      }
    var m = System.Text.RegularExpressions.Regex.Match(path, @"^(.:\\Users\\[^\\]+\\AppData\\(Local|Roaming)\\(Programs\\)?[^\\]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    if (m.Success) return m.Groups[1].Value;
    return Path.GetDirectoryName(path) ?? path;
  }

  /// <summary>הכללים שבודקים מולם ביומן – אותם כללים בדיוק של הוואצ'דוג (נתיב, חתימה דיגיטלית, מצב רגיל, אפליקציות חנות). נבנים מחדש בכל הצגה של היומן</summary>
  Whitelist.Compiled? _logRules;

  bool IsAllowedNow(string path) => (_logRules ??= Whitelist.Compile(Cfg)).Check(path) == null;

  UIElement PageLog()
  {
    _logRules = Whitelist.Compile(Cfg);
    var sp = new StackPanel();
    sp.Children.Add(H1("יומן חסימות"));
    sp.Children.Add(Para("כאן רואים מה נחסם (או היה נחסם במצב בדיקה / למידה) בחשבונות היעד, מקובץ לפי תוכנה. כך מגלים מה עוד צריך להתיר – ומתירים בלחיצה."));
    sp.Children.Add(Card(H2("מה ההבדל בין האפשרויות?", "\uE946"),
      Small("• \"אשר את כולם\" – מתיר את כל מה שזוהה לאותה תוכנה בפעם אחת (לרוב: את תיקיית התוכנה). זו האפשרות הפשוטה – מתאימה כשמזהים את התוכנה ורוצים שתעבוד."),
      Small("• \"התר תיקייה\" – כל הקבצים בתיקייה ובתתי-התיקיות שלה יותרו. מתאים לתוכנה שמפעילה כמה קבצים (רוב התוכנות). הסיכון: אם המשתמש יכול לכתוב לתיקייה – כל קובץ שיעתיק לשם ירוץ (התוכנה מזהירה על כך ומציעה \"נעל כתיבה\")."),
      Small("• \"התר קובץ\" – רק הקובץ המדויק. בטוח יותר, אבל אם התוכנה מפעילה קבצים נוספים הם ייחסמו ותצטרך להתיר גם אותם."),
      Small("• \"בטל היתר\" – מחזיר את החסימה (נכנס לתוקף ב\"החל שינויים\").")));
    sp.Children.Add(Row(
      Btn("רענן", async () =>
      {
        List<AppLocker.Hit>? r = null;
        if (!await Busy("קורא את היומנים…", () => Task.Run(() => r = AppLocker.RecentEvents()))) return;
        _alHits = r; _logStamp = DateTime.Now; Refresh();
      }, true, "\uE72C"),
      Small($"עודכן: {_logStamp:HH:mm:ss}" + (_alHits == null ? " · אירועי AppLocker עוד לא נטענו – לחץ \"רענן\"" : ""))));

    var hits = new List<LogHit>();
    foreach (var e in Watchdog.ReadBlocked(500)) hits.Add(new LogHit(e.Time, e.User, e.Path, e.Killed, "וואצ'דוג", e.Reason));
    foreach (var h in _alHits ?? new())
      if (!string.IsNullOrEmpty(h.Path)) hits.Add(new LogHit(h.Time, h.User, h.Path, !h.WouldBlock, "AppLocker", ""));
    if (hits.Count == 0)
    {
      sp.Children.Add(Card(Small("אין רשומות. היומן מתמלא כשחשבון יעד מפעיל משהו שלא ברשימה (במצב בדיקה / למידה – רק נרשם).")));
      return sp;
    }

    var groups = hits.GroupBy(h => GroupKey(h.Path), StringComparer.OrdinalIgnoreCase)
      .Select(g => (key: g.Key, items: g.ToList(), last: g.Max(x => x.Time)))
      .OrderBy(g => g.items.All(x => IsAllowedNow(x.Path)) ? 1 : 0).ThenByDescending(g => g.last).Take(120).ToList();
    foreach (var (key, items, last) in groups)
    {
      var files = items.GroupBy(h => h.Path, StringComparer.OrdinalIgnoreCase).Select(f => f.OrderByDescending(x => x.Time).First()).ToList();
      var name = FriendlyName(files[0].Path);
      bool anyBlocked = items.Any(x => x.Blocked);
      bool allAllowed = files.All(f => IsAllowedNow(f.Path));
      var users = string.Join(", ", items.Select(x => x.User).Where(u => u.Length > 0).Distinct());
      var head = allAllowed ? $"✓ {name} – מותר כעת"
        : anyBlocked ? $"התוכנה חסמה את הפעלת {name}" : $"{name} הייתה נחסמת (מצב בדיקה / למידה – לא נחסמה בפועל)";
      var card = Card(H2(head, allAllowed ? "\uE73E" : anyBlocked ? "\uE8F8" : "\uE7BA"));
      var inner = (StackPanel)card.Child;
      inner.Children.Add(Small($"זוהו {files.Count} קבצים / תהליכים של {name} · {items.Count} פעמים · אחרון: {last:dd/MM HH:mm}" + (users.Length > 0 ? " · " + users : "") +
        " · " + string.Join(" + ", items.Select(x => x.Source).Distinct())));

      // קבצים שחסימה אחרת גוברת עליהם (כלי חסום / תיקייה פתוחה לכתיבה בתוך Windows) – אין להם כפתור "אשר"
      var allowable = files.Where(f => Whitelist.NotAllowable(Cfg, f.Path) == null).ToList();
      if (!allAllowed && allowable.Count < files.Count)
      {
        var why = Whitelist.NotAllowable(Cfg, files.First(f => !allowable.Contains(f)).Path)!;
        inner.Children.Add(Small((allowable.Count == 0 ? "אי אפשר להתיר מכאן: " : $"{files.Count - allowable.Count} מהקבצים לא ניתנים להתרה מכאן: ") + why, Warn));
      }
      if (!allAllowed && allowable.Count > 0)
      {
        var acts = Row();
        var k = key;
        if (key.StartsWith("pkg:"))
        {
          var pkg = key[4..];
          acts.Children.Add(Btn("התר את האפליקציה", async () => await AllowPackage(pkg), true, "\uE73E"));
        }
        else
        {
          acts.Children.Add(Btn(allowable.Count > 1 ? $"אשר את כל {allowable.Count}" : "אשר", () => ApproveGroup(allowable.Select(f => f.Path).ToList()), true, "\uE73E"));
          if (files.Count > 1)
            acts.Children.Add(Btn(_logExpanded.Contains(k) ? "הסתר את הפירוט" : "בחר ידנית", () => { if (!_logExpanded.Remove(k)) _logExpanded.Add(k); Refresh(); }, glyph: "\uE8FD"));
        }
        inner.Children.Add(acts);
      }
      if (files.Count == 1 || _logExpanded.Contains(key) || allAllowed)
        foreach (var f in files.Take(60)) inner.Children.Add(LogRow($"{f.Time:dd/MM HH:mm} · {f.User} · {(f.Blocked ? "נחסם" : "היה נחסם")}{(f.Reason.Length > 0 ? " · " + f.Reason : "")}", f.Path));
      sp.Children.Add(card);
    }
    return sp;
  }

  /// <summary>"אשר את כולם": התיקייה המשותפת לכל הקבצים (אם אינה רחבה מדי), אחרת כל קובץ בנפרד</summary>
  void ApproveGroup(List<string> paths)
  {
    var dirs = paths.Select(p => Path.GetDirectoryName(p) ?? "").ToList();
    var common = dirs[0];
    foreach (var d in dirs.Skip(1))
      while (common.Length > 3 && !(d + "\\").StartsWith(common.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) common = Path.GetDirectoryName(common) ?? "";
    bool risky = InUserProfile(common) || (Cfg.TargetSids.Count > 0 && FolderAcl.UserCanWrite(common, Cfg.TargetSids));
    if (common.Length > 3 && !AppProfiles.IsTooBroad(common) && !common.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase))
    {
      if (risky && !Confirm($"התיקייה\n{common}\nפתוחה לכתיבה לחשבון היעד. היתר לתיקייה כזו = פרצה (אפשר להעתיק לשם כל תוכנה).\n\nלהתיר בכל זאת? אחר כך מומלץ \"נעל כתיבה\" בלשונית \"תוכנות מורשות\".")) return;
      AddAllowed(common, true, "מהיומן");
      return;
    }
    foreach (var p in paths) AddAllowed(p, false, "מהיומן", refresh: false);
    Refresh();
  }

  async Task AllowPackage(string pkg)
  {
    string pub = "";
    if (!await Busy("בודק את האפליקציה…", () => Task.Run(() =>
      pub = Shell.PowerShell($"(Get-AppxPackage -AllUsers -Name '{pkg.Replace("'", "''")}' | Select-Object -First 1).Publisher").Output.Trim()))) return;
    if (!Cfg.AllowedPackages.Any(x => x.TrimEnd('_').Equals(pkg, StringComparison.OrdinalIgnoreCase))) Cfg.AllowedPackages.Add(pkg + "_");
    if (pub.StartsWith("CN=")) Cfg.PackagePublishers[pkg] = pub;
    MarkDirty(); Refresh();
  }

  UIElement LogRow(string head, string path)
  {
    var main = new StackPanel();
    main.Children.Add(Small(head));
    main.Children.Add(PathText(path));
    var dir = Path.GetDirectoryName(path) ?? "";
    var acts = new List<UIElement>();
    var exact = Cfg.Allowed.FirstOrDefault(a => !a.IsPublisher && (a.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || (a.IsFolder && a.Path.TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase))));
    if (IsAllowedNow(path))
    {
      acts.Add(Small("✓ מותר כעת", Good));
      if (exact != null) acts.Add(Btn("בטל היתר", () => { Cfg.Allowed.Remove(exact); MarkDirty(); Refresh(); }, glyph: "\uE711"));
    }
    else
    {
      var why = Whitelist.NotAllowable(Cfg, path);
      bool risky = InUserProfile(path) || (Cfg.TargetSids.Count > 0 && FolderAcl.UserCanWrite(dir, Cfg.TargetSids));
      if (why != null)
      {
        main.Children.Add(Small("אי אפשר להתיר מכאן: " + why, Warn));
        // היתר ישן שלא עובד – אפשר לפחות להסיר אותו מהרשימה
        if (exact != null) acts.Add(Btn("הסר היתר שלא עובד", () => { Cfg.Allowed.Remove(exact); MarkDirty(); Refresh(); }, glyph: ""));
      }
      else if (risky) acts.Add(Btn("התר (בדיקת חתימה)", async () => await AddFile(path)));
      else
      {
        if (dir.Length > 3 && !AppProfiles.IsTooBroad(dir)) acts.Add(Btn("התר תיקייה", () => AddAllowed(dir, true, "מהיומן")));
        acts.Add(Btn("התר קובץ", () => AddAllowed(path, false, "מהיומן")));
      }
    }
    return TableRow(main, acts.ToArray());
  }

  // ===================== ביטול הכל =====================
  UIElement PageRemoveAll()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("ביטול כל החסימות"));
    sp.Children.Add(Card(
      Para("מחזיר את המחשב למצב שלפני התוכנה: כל ערכי המדיניות חוזרים לערכם המקורי, כללי AppLocker נמחקים ושירות AppIDSvc חוזר למצבו, שירות הוואצ'דוג מוסר, סימן המים ונעילות שולחן העבודה מוסרים. רשימת התוכנות המורשות נשמרת (לשימוש חוזר)."),
      Small("רכיבים שהוסרו בלשונית \"ניקוי\" לא חוזרים אוטומטית."),
      Btn("בטל את כל החסימות עכשיו", async () =>
      {
        if (_busy) { Say("פעולה אחרת עדיין רצה. המתן שתסתיים ואז נסה שוב."); return; }
        // כל הבדיקות והשאלות – לפני שמשנים משהו. תשובת "לא" = שום דבר לא משתנה
        if (!Install.IsRunningInstalled() && Cfg.TargetSids.Contains(Users.CurrentSid()))
        { Say($"החשבון שלך מסומן כחשבון יעד, אבל התוכנה לא רצה מתיקיית ההתקנה ({Install.Exe}). סגור ופתח אותה משם, ואז נסה שוב."); return; }
        if (!Confirm("לבטל את כל החסימות עכשיו?")) return;
        // WinRE: מציעים להפעיל מחדש רק אם AAA היא שכיבתה אותה
        bool enableRe = Cfg.WinReDisabledByUs && Recovery.WinReState() == Recovery.ReState.Disabled &&
                        Confirm("להפעיל מחדש גם את סביבת השחזור (WinRE)?");

        Cfg.Policies.Clear(); Cfg.AppLockerEnabled = false; Cfg.WatchdogEnabled = false;
        Cfg.UsbOneAtATime = false; Cfg.Watermark = false; Cfg.SelfMode = 0;
        foreach (var u in UsersList.Where(u => u.HasProfile))
        {
          if (Cfg.DesktopLocked.Contains(u.Sid)) UserFiles.LockCreate(u, new[] { UserFiles.Desktop(u) }, false);
          if (Cfg.ProfileLocked.Contains(u.Sid)) UserFiles.LockCreate(u, UserFiles.PersonalFolders(u), false);
          if (UserFiles.IsProtected(u)) UserFiles.Protect(u, false);
        }
        Cfg.DesktopLocked.Clear(); Cfg.ProfileLocked.Clear();
        // שחרור תיקיות שננעלו ב"נעל כתיבה" (לכל החשבונות – גם אם חשבון היעד הוחלף מאז הנעילה)
        var lockSids = Cfg.TargetSids.Concat(UsersList.Select(u => u.Sid)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var stillLocked = new List<string>();
        foreach (var f in Cfg.LockedFolders)
        {
          if (!Directory.Exists(f)) continue;
          FolderAcl.UnlockWrite(f, lockSids);
          if (FolderAcl.IsLocked(f, lockSids)) stillLocked.Add(f);
        }
        Cfg.LockedFolders = stillLocked;
        Cfg.Save();
        await ApplyAll(silent: true);
        if (enableRe)
        {
          (bool ok, string msg) res = default;
          var copy = Cfg;
          bool ran = await Busy("מפעיל את WinRE…", () => Task.Run(() => res = Recovery.EnableWinRe(copy)));
          SaveImmediateFlags(c => { c.WinReDisabledByUs = copy.WinReDisabledByUs; c.BcdRecoveryDisabledByUs = copy.BcdRecoveryDisabledByUs; });
          if (ran && res.msg != null) Say(res.msg);
        }
        if (stillLocked.Count > 0) Say("לא הצלחתי לשחרר את הנעילה של התיקיות:\n" + string.Join("\n", stillLocked));
      }, true, "")));
    sp.Children.Add(Card(H2("עדכון גרסה", "\uE895"),
      Small($"התוכנה מותקנת ב-{Install.Dir} ותמיד מותרת שם. כשחשבון מנהל חסום, קובץ חדש שהורדת לא ירוץ מ\"הורדות\" – לכן מעדכנים מכאן: בחר את AAA.exe החדש, והוא יחליף את המותקן ויופעל מחדש."),
      Btn("עדכן מקובץ…", async () =>
      {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "בחר את AAA.exe החדש", Filter = "AAA.exe|AAA.exe|תוכנות (*.exe)|*.exe" };
        if (dlg.ShowDialog(this) != true) return;
        if (!Confirm("להחליף את התוכנה בגרסה שנבחרה ולהפעיל אותה מחדש?")) return;
        var file = dlg.FileName;
        string err = "";
        // ברקע: מחליף גם את שירות הוואצ'דוג ואת הסוכן (עד כמה שניות)
        if (!await Busy("מעדכן…", () => Task.Run(() => err = Install.UpdateFrom(file)))) return;
        if (err.Length > 0) { Say(err); return; }
        _dirty = false;
        Application.Current.Shutdown();
      }, glyph: "\uE896")));
    sp.Children.Add(Card(H2("קבצים", ""),
      Small("ההגדרות, היומנים וקובץ הכללים נמצאים ב:"),
      Code(AppPaths.Root)));
    return sp;
  }
}
