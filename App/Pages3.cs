using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace AAA;

public partial class MainWindow
{
  // ===================== מצב נוכחי וסטטוס אבטחה =====================
  int _statusUser = -1;

  void GoTo(string title)
  {
    for (int g = 0; g < _groups.Count; g++)
    {
      int s = Array.FindIndex(_groups[g].Subs, p => p.Title == title);
      if (s >= 0) { _sel = g; foreach (var pt in _paints) pt(); _sub = s; Refresh(); return; }
    }
  }

  static bool OpsActive(IEnumerable<RegOp> ops, RegistryKey? root)
  {
    if (root == null) return false;
    foreach (var o in ops)
    {
      var v = RegOps.Get(root, o.Key, o.Name);
      if (v == null || !string.Equals(v.ToString(), o.Value.ToString(), StringComparison.OrdinalIgnoreCase)) return false;
    }
    return true;
  }

  UIElement PageStatus()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("מצב נוכחי וסטטוס אבטחה"));
    sp.Children.Add(Para("כאן רואים מה חל בפועל עכשיו (מה שכבר הוחל – לא מה שמסומן להחלה), ואת כל הפרצות והבחירות המסוכנות שטעונות טיפול."));

    // ----- מה חל על חשבון -----
    var saved = Config.Load();
    var card = Card(H2("מה חל עכשיו על חשבון", ""));
    var inner = (StackPanel)card.Child;
    if (UsersList.Count == 0) inner.Children.Add(Small("לא נמצאו חשבונות."));
    else
    {
      if (_statusUser < 0 || _statusUser >= UsersList.Count)
        _statusUser = Math.Max(0, UsersList.FindIndex(u => saved.TargetSids.Contains(u.Sid)));
      inner.Children.Add(Dialogs.Segment(UsersList.Select(u => u.Name).ToArray(), _statusUser, k => { _statusUser = k; Refresh(); }));
      var u = UsersList[_statusUser];
      bool target = saved.TargetSids.Contains(u.Sid, StringComparer.OrdinalIgnoreCase);
      inner.Children.Add(Para((u.IsAdmin ? "מנהל" : "חשבון רגיל") + " · " + (target ? "חשבון יעד – החסימות חלות עליו" : "לא חשבון יעד"), target ? Warn : Muted));
      if (_dirty) inner.Children.Add(Small("● יש שינויים שעוד לא הוחלו – הם לא מוצגים כאן עד \"החל שינויים\".", Warn));

      var active = new List<string>(); var notYet = new List<string>();
      using (var hklm = RegOps.Hklm())
      using (var hive = u.HasProfile || Registry.Users.OpenSubKey(u.Sid) != null ? UserHive.Open(u.Sid, u.ProfilePath) : null)
      {
        foreach (var p in PolicyCatalog.All)
        {
          var ops = p.OpsFor(saved, UsersList);
          var m = ops.Where(o => o.Scope == Scope.Machine).ToList();
          var us = ops.Where(o => o.Scope == Scope.User).ToList();
          bool mOk = m.Count == 0 || OpsActive(m, hklm);
          bool uOk = us.Count == 0 || OpsActive(us, hive?.Root);
          bool applies = (m.Count > 0 && mOk && (us.Count == 0 || uOk)) || (m.Count == 0 && uOk && us.Count > 0);
          if (applies) active.Add(p.Title + (p.MachineScoped ? "  [כל המחשב]" : ""));
          else if (saved.Policies.Contains(p.Id) && (target || p.MachineScoped)) notYet.Add(p.Title);
        }
        if (hive == null && target) notYet.Add("(לחשבון עוד אין פרופיל – חסימות המשתמש יחולו אחרי שיתחבר פעם אחת ותלחץ שוב \"החל שינויים\")");
      }
      inner.Children.Add(Para($"מדיניות פעילה על החשבון ({active.Count}):", Ink, 13));
      if (active.Count == 0) inner.Children.Add(Small("אין."));
      foreach (var a in active) inner.Children.Add(Small("✓ " + a, Good));
      if (notYet.Count > 0)
      {
        inner.Children.Add(Para("מסומן אבל עוד לא חל בפועל (צריך \"החל שינויים\", או התנתקות והתחברות של החשבון):", Warn, 13));
        foreach (var n in notYet) inner.Children.Add(Small("⚠ " + n, Warn));
      }
      bool adminFree = u.IsAdmin && !target;
      inner.Children.Add(Para("AppLocker: " + (!saved.AppLockerApplied ? "כבוי"
        : adminFree ? "פעיל במחשב, אבל חשבון מנהל שאינו יעד – מותר לו הכל"
        : (saved.AppLockerAuditOnly ? "מצב בדיקה – רק נרשם ביומן, לא חוסם" : "אכיפה – חוסם כל מה שאינו ברשימה") + (target ? "" : " (חל על כל החשבונות הרגילים במחשב, גם שלא נבחרו)")) +
        $" · שירות AppIDSvc: {AppLocker.ServiceState()}", Ink, 13));
      var wdState = Watchdog.Status();
      inner.Children.Add(Para("וואצ'דוג: " + (!saved.WatchdogEnabled ? "כבוי" : !target ? $"פעיל ({wdState}) – אבל לא על החשבון הזה" :
        $"{wdState} · " + (saved.WatchdogLearning ? "מצב למידה – רק רושם" : "חוסם")), Ink, 13));
      if (target && saved.DenyTools.Count > 0)
        inner.Children.Add(Small("כלים חסומים: " + string.Join(", ", Whitelist.DenyTools.Where(t => saved.DenyTools.Contains(t.Id)).Select(t => t.Title))));
    }
    sp.Children.Add(card);

    // ----- סטטוס אבטחה -----
    var sec = Card(H2("סטטוס אבטחה – מה טעון טיפול", ""));
    var ssp = (StackPanel)sec.Child;
    var issues = SecurityIssues();
    if (issues.Count == 0) ssp.Children.Add(Para("✓ לא נמצאו פרצות ידועות בהגדרות.", Good));
    foreach (var (level, text, page) in issues.OrderByDescending(i => i.level))
    {
      var main = new StackPanel { Orientation = Orientation.Horizontal };
      var dot = new TextBlock { Text = "● ", Foreground = level == 2 ? Warn : level == 1 ? Rgb(180, 83, 9) : Muted, VerticalAlignment = VerticalAlignment.Top, FontSize = 14 };
      main.Children.Add(dot);
      main.Children.Add(new TextBlock { Text = (level == 2 ? "קריטי: " : level == 1 ? "טעון טיפול: " : "") + text, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 });
      var pg = page;
      ssp.Children.Add(TableRow(main, Btn("עבור ל" + page, () => GoTo(pg), glyph: "")));
    }
    sp.Children.Add(sec);
    return sp;
  }

  /// <summary>כל הבחירות המסוכנות / הפרצות בהגדרות הנוכחיות. level: 2 קריטי, 1 טעון טיפול, 0 לידיעה</summary>
  List<(int level, string text, string page)> SecurityIssues()
  {
    var l = new List<(int, string, string)>();
    if (Cfg.TargetSids.Count == 0) l.Add((2, "לא נבחר חשבון יעד – חסימות המשתמש לא חלות על אף אחד.", "חשבונות יעד"));
    if (!Cfg.AppLockerEnabled && !Cfg.WatchdogEnabled) l.Add((2, "גם AppLocker וגם הוואצ'דוג כבויים – כל תוכנה תרוץ.", "רשימה לבנה"));
    if (Cfg.AppLockerEnabled && Cfg.AppLockerAuditOnly) l.Add((1, "AppLocker במצב בדיקה – לא חוסם כלום עד שתעבור לאכיפה.", "רשימה לבנה"));
    if (Cfg.WatchdogEnabled && Cfg.WatchdogLearning) l.Add((1, "הוואצ'דוג במצב למידה – לא סוגר כלום עד שתכבה את מצב הלמידה.", "רשימה לבנה"));
    if ((Cfg.AppLockerEnabled || Cfg.WatchdogEnabled) && !Cfg.AppLockerStrictPackaged)
      l.Add((2, "אפליקציות חנות (APPX/MSIX) לא מוגבלות – המשתמש יכול להתקין לעצמו מהחנות דפדפן (Firefox, Brave ועוד) והוא ירוץ. להדליק \"הגבל גם אפליקציות חנות\".", "רשימה לבנה"));
    // במצב מחמיר WebView2 (רכיב התצוגה של Edge) חסום אם לא הותר – חלק מ-Windows ומתוכנות משתמשים בו
    if ((Cfg.AppLockerEnabled || Cfg.WatchdogEnabled) && !Cfg.AllowProgramFiles &&
        !Cfg.Allowed.Any(a => !a.IsPublisher && a.Path.Contains("EdgeWebView", StringComparison.OrdinalIgnoreCase)))
      l.Add((0, "במצב מחמיר רכיב WebView2 חסום. אם חלקים ב-Windows או בתוכנות לא נפתחים – להוסיף את הפרופיל של וורד או את התיקייה EdgeWebView (ב-Program Files (x86)\\Microsoft).", "תוכנות מורשות"));
    // הוואצ'דוג בודק כל רבע שנייה – תוכנה קצרה מאוד יכולה להספיק לרוץ. AppLocker באכיפה חוסם לפני שהיא עולה
    if (Cfg.WatchdogEnabled && !(Cfg.AppLockerEnabled && !Cfg.AppLockerAuditOnly))
      l.Add((0, "הוואצ'דוג לבד לא תופס תוכנות שרצות לזמן קצר מאוד (הוא בודק כל רבע שנייה). לנעילה מלאה – AppLocker במצב אכיפה.", "רשימה לבנה"));
    if (Recovery.WinReState() != Recovery.ReState.Disabled) l.Add((2, "סביבת השחזור (WinRE) פעילה – אפשר לאפס את המחשב או לפתוח שורת פקודה לפני Windows.", "ביוס ו-WinRE"));
    int bios = Recovery.BiosChecklist.Count(i => i.Id != "winre" && !Cfg.BiosChecklist.GetValueOrDefault(i.Id));
    if (bios > 0) l.Add((2, $"{bios} פריטים ברשימת נעילת הביוס לא סומנו כבוצעו – בלי נעילת ביוס אפשר לעלות מ-USB ולעקוף הכל.", "ביוס ו-WinRE"));
    foreach (var a in UsersList.Where(u => u.IsAdmin && Cfg.TargetSids.Contains(u.Sid)))
      l.Add((1, $"החשבון \"{a.Name}\" הוא מנהל – הוא יכול לבטל כל חסימה. נעילה מלאה = חשבון רגיל.", "חשבונות יעד"));
    foreach (var a in Cfg.Allowed.Where(a => !a.IsPublisher))
    {
      bool writable = (Cfg.TargetSids.Count > 0 && FolderAcl.UserCanWrite(a.Path, Cfg.TargetSids)) || (InUserProfile(a.Path) && !FolderAcl.IsLocked(a.Path, Cfg.TargetSids));
      if (writable) l.Add((2, $"היתר פתוח לכתיבה: {a.Path} – אפשר להעתיק לשם כל תוכנה ולהריץ.", "תוכנות מורשות"));
    }
    foreach (var a in Cfg.Allowed.Where(a => a.IsPublisher && a.Product == "*"))
      l.Add((1, $"היתר לפי חתימה לכל המוצרים של {a.Publisher} – רחב.", "תוכנות מורשות"));
    var recP = PolicyCatalog.All.Where(p => p.Recommended && !Cfg.Policies.Contains(p.Id)).Select(p => p.Title).ToList();
    if (recP.Count > 0) l.Add((1, $"{recP.Count} הגדרות מדיניות מומלצות כבויות: " + string.Join(", ", recP.Take(5)) + (recP.Count > 5 ? "…" : ""), "מדיניות GPO"));
    var recT = Whitelist.DenyTools.Where(t => t.Recommended && !Cfg.DenyTools.Contains(t.Id)).Select(t => t.Title).ToList();
    if (recT.Count > 0) l.Add((1, $"{recT.Count} כלים מסוכנים מומלצים לא חסומים: " + string.Join(", ", recT), "רשימה לבנה"));
    if (!Cfg.Policies.Contains("usb_deny") && !Cfg.Policies.Contains("usb_readonly") && !Cfg.UsbOneAtATime) l.Add((0, "התקני USB פתוחים לקריאה ולכתיבה (העברת קבצים מהמחשב ואליו).", "מדיניות GPO"));
    if (Cfg.Policies.Contains("restrict_run") && !Cfg.AppLockerEnabled && !Cfg.WatchdogEnabled) l.Add((2, "רק \"הרץ רק תוכנות מורשות\" (RestrictRun) פעיל – חסימה חלשה שקל לעקוף.", "רשימה לבנה"));
    if (Cfg.AllowProgramFiles) l.Add((0, "מצב רגיל: כל תוכנה שתותקן ב-Program Files תרוץ (גם כרום, אם יותקן).", "רשימה לבנה"));
    if (Cfg.SelfMode == 0 && UsersList.Any(u => u.IsAdmin && Cfg.TargetSids.Contains(u.Sid))) l.Add((1, "AAA פתוחה בחשבון היעד בלי סיסמה.", "אודות והגדרות"));
    if (_dirty) l.Add((1, "יש שינויים שעוד לא הוחלו.", "רשימה לבנה"));
    return l;
  }

  // ===================== ביטול שינויים שלא הוחלו =====================

  /// <summary>ההבדלים בין ההגדרות שבמסך לבין מה שהוחל לאחרונה, כל אחד עם פעולת החזרה</summary>
  List<(string text, Action<Config> revert)> PendingChanges(Config saved)
  {
    var l = new List<(string, Action<Config>)>();
    string Uname(string sid) => UsersList.FirstOrDefault(u => u.Sid == sid)?.Name ?? sid;
    foreach (var s in Cfg.TargetSids.Except(saved.TargetSids)) { var x = s; l.Add(($"חשבון יעד נוסף: {Uname(x)}", c => c.TargetSids.Remove(x))); }
    foreach (var s in saved.TargetSids.Except(Cfg.TargetSids)) { var x = s; l.Add(($"חשבון יעד הוסר: {Uname(x)}", c => c.TargetSids.Add(x))); }
    string Pt(string id) => PolicyCatalog.All.FirstOrDefault(p => p.Id == id)?.Title ?? id;
    foreach (var id in Cfg.Policies.Except(saved.Policies)) { var x = id; l.Add(($"מדיניות הופעלה: {Pt(x)}", c => c.Policies.Remove(x))); }
    foreach (var id in saved.Policies.Except(Cfg.Policies)) { var x = id; l.Add(($"מדיניות כובתה: {Pt(x)}", c => c.Policies.Add(x))); }
    string Tt(string id) => Whitelist.DenyTools.FirstOrDefault(t => t.Id == id)?.Title ?? id;
    foreach (var id in Cfg.DenyTools.Except(saved.DenyTools)) { var x = id; l.Add(($"כלי נחסם: {Tt(x)}", c => c.DenyTools.Remove(x))); }
    foreach (var id in saved.DenyTools.Except(Cfg.DenyTools)) { var x = id; l.Add(($"כלי שוחרר: {Tt(x)}", c => c.DenyTools.Add(x))); }
    string K(AllowedEntry a) => a.Path + "|" + a.Publisher + "|" + a.Product;
    foreach (var a in Cfg.Allowed.Where(a => !saved.Allowed.Any(b => K(b) == K(a))).ToList()) { var x = a; l.Add(($"היתר נוסף: {x.Path}", c => c.Allowed.RemoveAll(b => K(b) == K(x)))); }
    foreach (var a in saved.Allowed.Where(a => !Cfg.Allowed.Any(b => K(b) == K(a))).ToList()) { var x = a; l.Add(($"היתר הוסר: {x.Path}", c => c.Allowed.Add(x))); }
    foreach (var p in Cfg.AllowedPackages.Except(saved.AllowedPackages, StringComparer.OrdinalIgnoreCase).ToList()) { var x = p; l.Add(($"אפליקציית חנות הותרה: {x}", c => c.AllowedPackages.Remove(x))); }
    foreach (var p in saved.AllowedPackages.Except(Cfg.AllowedPackages, StringComparer.OrdinalIgnoreCase).ToList()) { var x = p; l.Add(($"אפליקציית חנות הוסרה: {x}", c => c.AllowedPackages.Add(x))); }
    if (Cfg.SelfPasswordHash != saved.SelfPasswordHash) { var old = saved.SelfPasswordHash; l.Add(("סיסמת AAA שונתה", c => c.SelfPasswordHash = old)); }
    var simple = new (string name, string label)[]
    {
      ("AllowProgramFiles", "מצב הרשימה (מחמיר/רגיל)"), ("AppLockerEnabled", "הפעלת AppLocker"), ("AppLockerAuditOnly", "מצב AppLocker (בדיקה/אכיפה)"),
      ("AppLockerStrictPackaged", "הגבלת אפליקציות חנות"), ("WatchdogEnabled", "הפעלת הוואצ'דוג"), ("WatchdogLearning", "מצב למידה של הוואצ'דוג"),
      ("SelfMode", "מצב AAA בחשבון היעד"), ("UsbOneAtATime", "USB אחד בכל פעם"), ("Watermark", "סימן מים"), ("WatermarkText", "טקסט סימן המים"),
    };
    foreach (var (name, label) in simple)
    {
      var prop = typeof(Config).GetProperty(name);
      if (prop == null) continue;
      var a = prop.GetValue(Cfg); var b = prop.GetValue(saved);
      if (!Equals(a, b)) { var pr = prop; var old = b; l.Add(($"{label}: {a} (היה: {b})", c => pr.SetValue(c, old))); }
    }
    return l;
  }

  void UndoDialog()
  {
    var saved = Config.Load();
    var changes = PendingChanges(saved);
    if (changes.Count == 0) { _dirty = false; SetStatus(null); Say("אין שינויים שלא הוחלו."); return; }
    var w = new Window
    {
      Title = "ביטול שינויים שלא הוחלו", Owner = this, Width = 640, SizeToContent = SizeToContent.Height, MaxHeight = 640,
      FlowDirection = FlowDirection.RightToLeft, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = FontFamily, FontSize = 14,
      Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
    };
    var sp = new StackPanel { Margin = new Thickness(16) };
    sp.Children.Add(Para("השינויים הבאים עוד לא הוחלו על המחשב. סמן את מה שברצונך לבטל (להחזיר למצב שהוחל לאחרונה):"));
    var boxes = new List<(CheckBox cb, Action<Config> rev)>();
    var list = new StackPanel();
    foreach (var (text, rev) in changes)
    {
      var cb = new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 540 }, IsChecked = true, Margin = new Thickness(0, 3, 0, 3) };
      Theme.Tipped(cb, "מסומן = השינוי הזה יבוטל.");
      boxes.Add((cb, rev)); list.Children.Add(cb);
    }
    sp.Children.Add(new ScrollViewer { Content = list, MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    void Done(IEnumerable<Action<Config>> revs)
    {
      foreach (var r in revs) r(Cfg);
      w.Close();
      _dirty = PendingChanges(Config.Load()).Count > 0;
      SetStatus(null); Refresh();
    }
    sp.Children.Add(Row(
      Btn("בטל את המסומנים", () => Done(boxes.Where(b => b.cb.IsChecked == true).Select(b => b.rev)), true, ""),
      Btn("בטל הכל", () => Done(boxes.Select(b => b.rev)), glyph: ""),
      Btn("סגור", () => w.Close(), glyph: "")));
    w.Content = sp;
    w.ShowDialog();
  }
}
