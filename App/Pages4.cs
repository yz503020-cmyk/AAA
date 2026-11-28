using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AAA;

public partial class MainWindow
{
  // ===================== התאמות למשתמש =====================
  int _extrasUser = -1;

  UIElement PageUserExtras()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("התאמות למשתמש"));
    sp.Children.Add(Para("קבצים שתשאיר למשתמש (פרטי הטכנאי, מסמך \"ברוך הבא\", תמונות), נעילת כתיבה לשולחן העבודה, USB, התאמה אישית וסימן מים."));

    var users = UsersList.Where(u => u.HasProfile).ToList();
    LocalUser? u = null;
    if (users.Count > 0)
    {
      if (_extrasUser < 0 || _extrasUser >= users.Count) _extrasUser = Math.Max(0, users.FindIndex(x => Cfg.TargetSids.Contains(x.Sid)));
      u = users[_extrasUser];
    }

    // ----- קבצים למשתמש -----
    var files = Card(H2("קבצים שמושארים למשתמש", ""));
    var fsp = (StackPanel)files.Child;
    if (u == null) fsp.Children.Add(Para("אין חשבון עם פרופיל. צריך להתחבר לחשבון היעד פעם אחת.", Warn));
    else
    {
      var uu = u;
      fsp.Children.Add(Dialogs.Segment(users.Select(x => x.Name).ToArray(), _extrasUser, k => { _extrasUser = k; Refresh(); }, "בוחרים לאיזה חשבון שייכות ההגדרות שבדף."));
      var folder = UserFiles.TechFolder(uu);
      fsp.Children.Add(Small($"הקבצים נשמרים בתיקייה \"{UserFiles.FolderName}\" על שולחן העבודה של {uu.Name}:"));
      fsp.Children.Add(PathText(folder));
      fsp.Children.Add(Para("פרטי הטכנאי (נשמר כמסמך \"פרטי הטכנאי.txt\"):", Ink, 13));
      var tb = Theme.Tipped(new TextBox { Text = Cfg.TechInfo, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 110, Margin = new Thickness(0, 2, 0, 6) },
        "כאן כותבים את פרטי הטכנאי שיישמרו למשתמש.");
      tb.LostFocus += (_, _) => { if (tb.Text != Cfg.TechInfo) SaveImmediateFlags(c => c.TechInfo = tb.Text); };
      fsp.Children.Add(tb);
      fsp.Children.Add(Row(
        Btn("צור / עדכן את \"פרטי הטכנאי\"", () =>
        {
          SaveImmediateFlags(c => c.TechInfo = tb.Text);
          try { UserFiles.WriteTech(uu, tb.Text); Say("המסמך נשמר על שולחן העבודה של " + uu.Name + "."); } catch (Exception ex) { Say("השמירה נכשלה: " + ex.Message); }
          Refresh();
        }, true, ""),
        Btn("הוסף קובץ / תמונה…", () =>
        {
          var dlg = new Microsoft.Win32.OpenFileDialog { Title = "בחר קבצים להשאיר למשתמש", Multiselect = true };
          if (dlg.ShowDialog(this) != true) return;
          var errs = new List<string>();
          foreach (var f in dlg.FileNames) { try { UserFiles.AddFile(uu, f); } catch (Exception ex) { errs.Add(Path.GetFileName(f) + ": " + ex.Message); } }
          if (errs.Count > 0) Say(string.Join("\n", errs));
          Refresh();
        }, glyph: "")));
      if (Directory.Exists(folder))
        foreach (var f in Directory.GetFiles(folder))
        {
          var ff = f;
          fsp.Children.Add(TableRow(PathText(Path.GetFileName(f)), Btn("מחק", () => { if (Confirm("למחוק את " + Path.GetFileName(ff) + "?")) { try { File.Delete(ff); } catch (Exception ex) { Say(ex.Message); } Refresh(); } }, glyph: "")));
        }
      bool prot = UserFiles.IsProtected(uu);
      fsp.Children.Add(Toggle("נעל את הקבצים מפני מחיקה, שינוי והעברה", "המשתמש יוכל לפתוח ולקרוא אותם בלבד. חל מיד (לא מחכה ל\"החל שינויים\"). שאר הקבצים שלו על שולחן העבודה לא מושפעים.", prot,
        on => { Say(UserFiles.Protect(uu, on)); Refresh(); }, dirty: false, tip: "המשתמש יוכל רק לפתוח את הקבצים, לא למחוק או לשנות. פועל מיד."));
    }
    sp.Children.Add(files);

    // ----- כתיבה -----
    var wr = Card(H2("כתיבה לשולחן העבודה ולתיקיות האישיות", ""),
      Small("נועד למנוע העברת קבצים (למשל מדיסק-און-קי לדיסק-און-קי דרך המחשב): המשתמש לא יוכל ליצור קבצים או תיקיות חדשים. קבצים קיימים נשארים פתוחים לעריכה. חל מיד."));
    var wsp = (StackPanel)wr.Child;
    if (u != null)
    {
      var uu = u;
      bool dl = Cfg.DesktopLocked.Contains(uu.Sid), pl = Cfg.ProfileLocked.Contains(uu.Sid);
      wsp.Children.Add(Toggle($"חסום יצירת קבצים על שולחן העבודה של {uu.Name}", null, dl, on =>
      {
        Say(UserFiles.LockCreate(uu, new[] { UserFiles.Desktop(uu) }, on));
        SaveImmediateFlags(c => { c.DesktopLocked.Remove(uu.Sid); if (on) c.DesktopLocked.Add(uu.Sid); });
        Refresh();
      }, dirty: false, tip: "המשתמש לא יוכל ליצור קבצים חדשים על שולחן העבודה. פועל מיד."));
      wsp.Children.Add(Toggle($"חסום יצירת קבצים בכל התיקיות האישיות של {uu.Name}", "שולחן העבודה, מסמכים, הורדות, תמונות, מוזיקה, וידאו. ", pl, on =>
      {
        Say(UserFiles.LockCreate(uu, UserFiles.PersonalFolders(uu), on));
        SaveImmediateFlags(c => { c.ProfileLocked.Remove(uu.Sid); if (on) c.ProfileLocked.Add(uu.Sid); });
        Refresh();
      }, dirty: false, warn: "וורד ותוכנות אחרות לא יוכלו לשמור מסמכים חדשים בתיקיות האלה (עריכת מסמך קיים – כן)",
        tip: "המשתמש לא יוכל ליצור קבצים חדשים בתיקיות האישיות שלו. פועל מיד."));
    }
    sp.Children.Add(wr);

    // ----- USB -----
    int usb = Cfg.Policies.Contains("usb_deny") ? 3 : Cfg.UsbOneAtATime ? 2 : Cfg.Policies.Contains("usb_readonly") ? 1 : 0;
    var uc = Card(H2("התקני USB (דיסק-און-קי, כרטיסי זיכרון, טלפון)", ""),
      Dialogs.Segment(new[] { "ללא הגבלה", "קריאה בלבד", "כונן אחד בכל פעם", "חסום לגמרי" }, usb, k =>
      {
        Cfg.Policies.Remove("usb_deny"); Cfg.Policies.Remove("usb_readonly"); Cfg.UsbOneAtATime = false;
        if (k == 1) Cfg.Policies.Add("usb_readonly");
        if (k == 2) Cfg.UsbOneAtATime = true;
        if (k == 3) Cfg.Policies.Add("usb_deny");
        MarkDirty(); Refresh();
      }),
      Small("קריאה בלבד – אפשר לפתוח קבצים מה-USB, אבל לא להעתיק אליו. חל על חשבון היעד."),
      Small("כונן אחד בכל פעם – רק הכונן הנשלף הראשון שחובר מקבל אות כונן; לכונן נוסף (או מחיצה נוספת) האות מוסרת, כך שאי אפשר להעתיק ישירות מכונן לכונן. ניתוק הראשון וחיבור מחדש מחליפים ביניהם. מופעל על ידי שירות הוואצ'דוג (מותקן אוטומטית) וחל על כל המחשב. דיסקים חיצוניים שמזוהים ככונן קשיח – לא נכללים."),
      Small("חסום לגמרי – אין גישה להתקני אחסון נשלפים בחשבון היעד."),
      Small("נכנס לתוקף ב\"החל שינויים\"."));
    sp.Children.Add(uc);

    // ----- התאמה אישית -----
    var pers = PolicyCatalog.All.First(p => p.Id == "no_personalize");
    sp.Children.Add(Card(H2("התאמה אישית", ""),
      Toggle("אל תאפשר למשתמש לשנות רקע, ערכת נושא, שורת המשימות וסמלים", "כבוי = המשתמש רשאי להתאים לעצמו את המראה (רקע, צבעים, הצמדת תוכנות). " + pers.Desc,
        Cfg.Policies.Contains(pers.Id), on => { if (on) Cfg.Policies.Add(pers.Id); else Cfg.Policies.Remove(pers.Id); }, tip: Tips.Policy(pers.Id))));

    // ----- סימן מים -----
    var wm = Card(H2("סימן מים בפינת המסך", ""),
      Toggle("הצג סימן מים בחשבונות היעד", "טקסט שקוף בפינה הימנית התחתונה (כמו נטפרי). לא חוסם לחיצות. אפשר לכבות כאן בכל עת. נכנס לתוקף ב\"החל שינויים\" ובכניסה הבאה של המשתמש.", Cfg.Watermark, on => Cfg.Watermark = on, tip: "מציג טקסט שקוף בפינת המסך של המשתמש."));
    var wmt = Theme.Tipped(new TextBox { Text = Cfg.WatermarkText, Margin = new Thickness(52, 2, 0, 6), MaxWidth = 400, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 },
      "הטקסט שיופיע בפינת המסך.");
    wmt.LostFocus += (_, _) => { if (wmt.Text != Cfg.WatermarkText) { Cfg.WatermarkText = wmt.Text; MarkDirty(); } };
    ((StackPanel)wm.Child).Children.Add(Small("הטקסט:"));
    ((StackPanel)wm.Child).Children.Add(wmt);
    sp.Children.Add(wm);
    return sp;
  }

  // ===================== אודות והגדרות =====================
  const string RepoUrl = "https://github.com/yz503020-cmyk/AAA";
  const string ForumUrl = "https://mitmachim.top/user/%D7%94%D7%A0%D7%A0%D7%99-%D7%94%D7%A2%D7%A0%D7%99";

  static Version CurrentVersion => typeof(MainWindow).Assembly.GetName().Version ?? new Version(0, 0);

  UIElement PageAbout()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("אודות והגדרות"));
    sp.Children.Add(Card(H2("AAA – נעילת מחשב לפי רשימה לבנה", ""),
      Para($"גרסה {CurrentVersion}"),
      Row(Btn("בדוק עדכונים", async () => await CheckUpdate(), true, ""),
          Btn("דף ההורדות", () => OpenUrl(RepoUrl + "/releases"), glyph: "")),
      Para("תמיכה ויצירת קשר:", Ink, 13),
      Row(Btn("פורום מתמחים טופ – הנני העני", () => OpenUrl(ForumUrl), glyph: ""),
          Btn("דיווח על תקלה / בקשה (GitHub)", () => OpenUrl(RepoUrl + "/issues"), glyph: ""))));

    // ----- AAA בחשבון היעד -----
    var self = Card(H2("AAA בחשבון היעד (אחרי שהחסימה מוחלת)", ""),
      Dialogs.Segment(new[] { "פתוחה", "פתוחה עם סיסמה", "חסומה – מחוץ לרשימה הלבנה" }, Cfg.SelfMode, k => { Cfg.SelfMode = k; MarkDirty(); Refresh(); }),
      Small("פתוחה – כל מי שנכנס לחשבון היעד ויש לו הרשאות מנהל יכול לפתוח את AAA ולבטל חסימות. (משתמש רגיל ממילא לא יכול להפעיל אותה – היא דורשת הרשאות מנהל.)"),
      Small("פתוחה עם סיסמה – בחשבון יעד, AAA מבקשת סיסמה לפני שהיא נפתחת."),
      Small("חסומה – בחשבונות היעד אי אפשר להפעיל את AAA בכלל (AppLocker + וואצ'דוג). ניהול – רק מחשבון מנהל שאינו חשבון יעד, או איפוס המחשב."));
    var ssp = (StackPanel)self.Child;
    if (Cfg.SelfMode == 1)
    {
      ssp.Children.Add(Para(Cfg.SelfPasswordHash.Length > 0 ? "✓ נקבעה סיסמה." : "⚠ עוד לא נקבעה סיסמה.", Cfg.SelfPasswordHash.Length > 0 ? Good : Warn, 13));
      var p1 = Theme.Tipped(new PasswordBox { FlowDirection = FlowDirection.LeftToRight, Width = 220, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) }, "מקלידים כאן את הסיסמה החדשה.");
      var p2 = Theme.Tipped(new PasswordBox { FlowDirection = FlowDirection.LeftToRight, Width = 220, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) }, "מקלידים שוב את אותה סיסמה.");
      ssp.Children.Add(Small("סיסמה חדשה:")); ssp.Children.Add(p1);
      ssp.Children.Add(Small("שוב:")); ssp.Children.Add(p2);
      ssp.Children.Add(Btn("שמור סיסמה", () =>
      {
        if (p1.Password.Length < 4) { Say("סיסמה של 4 תווים לפחות."); return; }
        if (p1.Password != p2.Password) { Say("הסיסמאות לא זהות."); return; }
        Cfg.SelfPasswordHash = SelfLock.Hash(p1.Password); MarkDirty(); Refresh();
        Say("הסיסמה תישמר ב\"החל שינויים\".");
      }, glyph: ""));
    }
    sp.Children.Add(self);

    // ----- ייצוא / ייבוא -----
    sp.Children.Add(Card(H2("ייצוא וייבוא של כל ההגדרות", ""),
      Small("ייצוא שומר בקובץ את כל ההגדרות: חשבונות יעד, מדיניות, תוכנות מורשות, רשימה לבנה, כלים חסומים, USB, סימן מים ועוד – כדי להעביר למחשב אחר או לגבות. גיבויי הרישום של המחשב הזה לא נכללים."),
      Row(Btn("ייצא הגדרות…", () =>
      {
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = "ייצוא הגדרות AAA", FileName = $"AAA-settings-{DateTime.Now:yyyy-MM-dd}.json", Filter = "הגדרות AAA (*.json)|*.json" };
        if (dlg.ShowDialog(this) != true) return;
        try { File.WriteAllText(dlg.FileName, Cfg.ExportJson(), System.Text.Encoding.UTF8); Say("ההגדרות יוצאו."); } catch (Exception ex) { Say("הייצוא נכשל: " + ex.Message); }
      }, true, ""),
      Btn("ייבא הגדרות…", () =>
      {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "ייבוא הגדרות AAA", Filter = "הגדרות AAA (*.json)|*.json|הכל|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        var imp = Config.FromJson(File.ReadAllText(dlg.FileName));
        if (imp == null) { Say("הקובץ אינו קובץ הגדרות תקין של AAA."); return; }
        if (!Confirm("לייבא את ההגדרות מהקובץ? ההגדרות שבמסך יוחלפו (המחשב עצמו לא ישתנה עד \"החל שינויים\").")) return;
        ImportSettings(imp);
      }, glyph: ""))));
    return sp;
  }

  void ImportSettings(Config imp)
  {
    var local = imp.TargetSids.Where(s => UsersList.Any(u => u.Sid == s)).ToList();
    var keep = Cfg;
    imp.Backups = keep.Backups; imp.AppLockerApplied = keep.AppLockerApplied; imp.AppIdSvcOrigStart = keep.AppIdSvcOrigStart;
    imp.WinReDisabledByUs = keep.WinReDisabledByUs; imp.BcdRecoveryDisabledByUs = keep.BcdRecoveryDisabledByUs;
    imp.DesktopLocked = keep.DesktopLocked; imp.ProfileLocked = keep.ProfileLocked; imp.BiosChecklist = keep.BiosChecklist;
    bool sidsMissing = local.Count < imp.TargetSids.Count;
    imp.TargetSids = local.Count > 0 ? local : keep.TargetSids;
    Cfg = imp;
    MarkDirty(); Refresh();
    Say("ההגדרות יובאו. לחץ \"החל שינויים\" כדי להחיל אותן." + (sidsMissing ? "\n\nחשבונות היעד שבקובץ שייכים למחשב אחר – בחר מחדש את חשבונות היעד כאן." : ""));
  }

  async Task CheckUpdate()
  {
    string? tag = null, url = null, err = null;
    await Busy("בודק עדכונים…", () => Task.Run(async () =>
    {
      try
      {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AAA-updater");
        var json = await http.GetStringAsync("https://api.github.com/repos/yz503020-cmyk/AAA/releases/latest");
        using var doc = JsonDocument.Parse(json);
        tag = doc.RootElement.GetProperty("tag_name").GetString();
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
          if (a.GetProperty("name").GetString() == "AAA.exe") url = a.GetProperty("browser_download_url").GetString();
      }
      catch (Exception ex) { err = ex.Message; }
    }));
    if (err != null || tag == null) { Say("לא הצלחתי לבדוק עדכונים (ייתכן שאין חיבור לאינטרנט או שהסינון חוסם את GitHub).\n\n" + err + "\n\nאפשר להוריד ידנית מדף ההורדות."); return; }
    if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest) || latest <= new Version(CurrentVersion.Major, CurrentVersion.Minor, Math.Max(0, CurrentVersion.Build)))
    { Say($"יש לך את הגרסה העדכנית ({CurrentVersion})."); return; }
    if (url == null) { Say($"יש גרסה חדשה ({tag}). הורד אותה מדף ההורדות."); OpenUrl(RepoUrl + "/releases/latest"); return; }
    if (!Confirm($"יש גרסה חדשה: {tag} (מותקנת: {CurrentVersion}).\n\nלהוריד ולהתקין עכשיו? התוכנה תיסגר ותיפתח מחדש.")) return;
    var file = Path.Combine(Path.GetTempPath(), "AAA-update.exe");
    string? derr = null;
    await Busy("מוריד את הגרסה החדשה…", () => Task.Run(async () =>
    {
      try
      {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AAA-updater");
        await File.WriteAllBytesAsync(file, await http.GetByteArrayAsync(url));
      }
      catch (Exception ex) { derr = ex.Message; }
    }));
    if (derr != null) { Say("ההורדה נכשלה: " + derr); return; }
    var e2 = Install.UpdateFrom(file);
    if (e2.Length > 0) { Say(e2); return; }
    _dirty = false;
    Application.Current.Shutdown();
  }
}
