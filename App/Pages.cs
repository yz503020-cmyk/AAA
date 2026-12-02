using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AAA;

public partial class MainWindow
{
  // ===================== 1. חשבונות יעד =====================
  UIElement PageUsers()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("חשבונות יעד"));
    sp.Children.Add(Para("בחר את החשבונות שעליהם חלות החסימות. אפשר לבחור גם חשבון מנהל – כולל החשבון שאתה מחובר אליו עכשיו."));
    sp.Children.Add(Card(
      Para("⚠ חשבון מנהל: החסימות יחולו עליו, אבל מנהל תמיד יכול לבטל אותן (לכבות שירותים, למחוק כללים, לערוך את הרישום). זה מקשה מאוד – לא בלתי אפשרי.", Warn),
      Small($"התוכנה עצמה תמיד נשארת פתוחה גם לחשבון חסום: היא מותקנת ב-{Install.Dir} – תיקייה שמותרת תמיד – ופעולות הרקע שלה רצות דרך המערכת (SYSTEM), כך שחסימת PowerShell לא פוגעת בה.")));
    var card = Card(H2("חשבונות במחשב", "\uE716"));
    var inner = (StackPanel)card.Child;
    var me = Users.CurrentSid();
    if (UsersList.Count == 0) inner.Children.Add(Para("לא נמצאו חשבונות מקומיים.", Warn));
    foreach (var u in UsersList)
    {
      string desc = (u.IsAdmin ? "מנהל" : "חשבון רגיל") + (u.Sid == me ? " · החשבון שאתה מחובר אליו עכשיו" : "") +
                    (!u.HasProfile ? " · עוד לא התחבר: יש להתחבר אליו פעם אחת לפני החלת חסימות המשתמש" : "");
      var sid = u.Sid;
      inner.Children.Add(Toggle(u.Name, desc, Cfg.TargetSids.Contains(sid), on =>
      {
        Cfg.TargetSids.Remove(sid);
        if (on) Cfg.TargetSids.Add(sid);
      }, tip: Tips.UserAccount));
    }
    inner.Children.Add(Btn("רענן רשימה", () => { UsersList = Users.List(); Refresh(); }));
    sp.Children.Add(card);
    var hide = PolicyCatalog.All.First(p => p.Id == "hide_admins");
    sp.Children.Add(Card(H2("מסך הכניסה", "\uE77B"),
      Toggle(hide.Title, null, Cfg.Policies.Contains(hide.Id), on => { if (on) Cfg.Policies.Add(hide.Id); else Cfg.Policies.Remove(hide.Id); }, warn: hide.Warning, tip: Tips.Policy(hide.Id)),
      Small("אותו מתג נמצא גם בלשונית \"מדיניות\" (חשבונות והרשאות). נכנס לתוקף ב\"החל שינויים\".")));
    sp.Children.Add(Card(H2("אין חשבון רגיל?", "\uE8FA"),
      Para("צור חשבון מקומי רגיל דרך הגדרות ← חשבונות ← משתמשים אחרים, או בשורת פקודה של מנהל:"),
      Code("net user תלמיד /add"),
      Small("אחרי היצירה – להתחבר אליו פעם אחת (כדי שייווצר לו פרופיל), לחזור לחשבון המנהל ולרענן כאן.")));
    return sp;
  }

  // ===================== 2. מדיניות =====================
  UIElement PagePolicies()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("מדיניות (GPO ורישום)"));
    sp.Children.Add(Para("הגדרות מתוך עורך המדיניות (ועוד כמה ערכי רישום שאינם בו) שסוגרות את הדרכים לבטל או לעקוף חסימה. כיבוי מתג מחזיר את הערך המקורי שהיה במחשב לפני שהתוכנה שינתה אותו."));
    sp.Children.Add(Card(
      Para("לכל הגדרה מצוין על מי היא חלה:"),
      Small("• [חשבון היעד בלבד] – רק על החשבונות שנבחרו בלשונית \"חשבונות יעד\". המנהל לא מושפע."),
      Small("• [כל המחשב] – Windows שומר את ההגדרה ברמת המחשב, ולכן היא חלה על כל החשבונות, גם עליך כמנהל (מסומן באדום). למשל: הסתרת \"החלף משתמש\", חסימת התקנות MSI למשתמש."),
      Small("חסימות של חשבון היעד נכנסות לתוקף אחרי שהוא מתנתק ומתחבר מחדש.")));
    sp.Children.Add(Row(
      Btn("סמן את המומלצים", () => { foreach (var p in PolicyCatalog.All.Where(p => p.Recommended)) Cfg.Policies.Add(p.Id); MarkDirty(); Refresh(); }, true, "\uE73E", "מדליק את כל ההגדרות המומלצות."),
      Btn("כבה הכל", () => { Cfg.Policies.Clear(); MarkDirty(); Refresh(); }, glyph: "\uE711", tip: "מכבה את כל ההגדרות בדף הזה.")));
    var glyphs = new Dictionary<string, string> { ["כלי מערכת"] = "\uE90F", ["התקנות"] = "\uE896", ["חשבונות והרשאות"] = "\uE77B", ["רשת"] = "\uE774", ["התקנים"] = "\uE88E", ["עדכונים"] = "\uE895" };
    foreach (var g in PolicyCatalog.Groups)
    {
      var card = Card(H2(g, glyphs.GetValueOrDefault(g, "\uE713")));
      var inner = (StackPanel)card.Child;
      foreach (var p in PolicyCatalog.All.Where(p => p.Group == g))
      {
        var id = p.Id;
        var scope = p.UserScoped && p.MachineScoped ? "חשבון היעד + כל המחשב" : p.UserScoped ? "חשבון היעד בלבד" : "כל המחשב";
        var warn = p.Warning ?? (p.MachineScoped ? "חל על כל המחשב – גם עליך כמנהל" : null);
        inner.Children.Add(Toggle(p.Title, $"חל על: {scope}." + (p.Recommended ? "" : " לא מומלץ להדליק בלי צורך."), Cfg.Policies.Contains(id),
          on => { if (on) Cfg.Policies.Add(id); else Cfg.Policies.Remove(id); }, warn: warn, tip: Tips.Policy(id)));
      }
      sp.Children.Add(card);
    }
    sp.Children.Add(Card(H2("לא כאן – ובכל זאת מכוסה", "\uE946"),
      Small("PowerShell, הסקריפטים, WSL ועוד – נחסמים לחשבון היעד בלשונית \"רשימה לבנה\" (כלים חסומים), כי אין להם הגדרת GPO אמינה."),
      Small("סייר הקבצים נשאר פתוח. הקלדת פקודות בשורת הכתובת שלו נחסמת ב\"הסרת חלון הפעלה\" וב\"חסימת הרצת פקודות מתוך הסייר\", והרחבת החיפוש – ב\"הגבלת החיפוש\". וגם אם הוקלדה תוכנה – AppLocker והוואצ'דוג לא יתנו לה לרוץ אם אינה ברשימה הלבנה."),
      Small("החנות: ב-Windows Pro ההגדרה \"חסימת החנות\" לא עובדת (מיקרוסופט מגבילה אותה ל-Enterprise/Education). החנות נחסמת בפועל ב\"הגבל גם אפליקציות חנות\" בלשונית \"רשימה לבנה\", או בהסרה בלשונית \"ניקוי\"."),
      Small("שינוי שעה ותאריך – משתמש רגיל ב-Windows לא מורשה לשנות שעה ממילא.")));
    return sp;
  }

  // ===================== 3. ביוס ו-WinRE =====================
  UIElement PageRecovery()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("ביוס וסביבת השחזור"));
    sp.Children.Add(Para("את הביוס התוכנה לא יכולה לנעול – זה נעשה ידנית במסך הגדרות הקושחה. התוכנה משביתה את סביבת השחזור של Windows (WinRE), שממנה אפשר לאפס את המחשב, לפתוח שורת פקודה לפני Windows ולעקוף כל חסימה."));

    var re = Recovery.WinReState();
    var reText = re switch { Recovery.ReState.Disabled => "מושבתת ✓", Recovery.ReState.Enabled => "פעילה – יש להשבית", _ => "לא ידוע" };
    var info = Card(H2("מצב נוכחי", "\uE7F4"),
      Para($"קושחה: {Recovery.FirmwareType()}"),
      Para($"Secure Boot: {Recovery.SecureBoot()}"),
      Para($"סביבת השחזור (WinRE): {reText}", re == Recovery.ReState.Disabled ? Good : Warn));
    var infoSp = (StackPanel)info.Child;
    var row = Row();
    if (re != Recovery.ReState.Disabled)
      row.Children.Add(Btn("השבת את WinRE עכשיו", async () =>
      {
        if (!Confirm("להשבית את סביבת השחזור?\n\nאחרי זה לא תהיה אפשרות \"איפוס המחשב\" או \"התחלה מתקדמת\" מתוך Windows. במקרה של תקלה תצטרך דיסק התקנה / שחזור חיצוני.\n\nזו פעולה מיידית (לא מחכה ל\"החל שינויים\").")) return;
        (bool ok, string msg) res = default;
        var copy = Cfg;
        bool ran = await Busy("משבית את WinRE…", () => Task.Run(() => res = Recovery.DisableWinRe(copy)));
        SaveImmediateFlags(c => { c.WinReDisabledByUs = copy.WinReDisabledByUs; c.BcdRecoveryDisabledByUs = copy.BcdRecoveryDisabledByUs; });
        if (ran && res.msg != null) Say(res.msg);
        Refresh();
      }, true, "\uE72E"));
    else
      row.Children.Add(Btn("הפעל מחדש את WinRE", async () =>
      {
        (bool ok, string msg) res = default;
        var copy = Cfg;
        bool ran = await Busy("מפעיל את WinRE…", () => Task.Run(() => res = Recovery.EnableWinRe(copy)));
        SaveImmediateFlags(c => { c.WinReDisabledByUs = copy.WinReDisabledByUs; c.BcdRecoveryDisabledByUs = copy.BcdRecoveryDisabledByUs; });
        if (ran && res.msg != null) Say(res.msg);
        Refresh();
      }, glyph: "\uE785"));
    if (Recovery.IsUefi())
      row.Children.Add(Btn("הפעל מחדש לתוך הביוס", () =>
      {
        if (Confirm("המחשב יופעל מחדש בעוד 5 שניות ישירות למסך הגדרות הקושחה (UEFI). לשמור עבודה פתוחה קודם. להמשיך?")) Recovery.RebootToFirmware();
      }, glyph: "\uE777"));
    infoSp.Children.Add(row);
    sp.Children.Add(info);

    var list = Card(H2("רשימת חובה – נעילת הביוס (לסמן אחרי ביצוע)", "\uE73A"));
    var lsp = (StackPanel)list.Child;
    foreach (var it in Recovery.BiosChecklist)
    {
      var id = it.Id;
      bool auto = id == "winre";
      bool val = auto ? re == Recovery.ReState.Disabled : Cfg.BiosChecklist.GetValueOrDefault(id);
      lsp.Children.Add(Toggle(it.Title, null, val, on => SaveImmediateFlags(c => c.BiosChecklist[id] = on), !auto, dirty: false, tip: Tips.Bios(id)));
    }
    lsp.Children.Add(Small("הסימונים כאן הם רשימת תיוג בשבילך בלבד ונשמרים מיד."));
    sp.Children.Add(list);
    return sp;
  }

  // ===================== 4. ניקוי =====================
  HashSet<string>? _installed;
  readonly HashSet<string> _toRemove = new();
  List<InstalledApp>? _programs;
  readonly HashSet<string> _progToRemove = new();
  volatile bool _stopRequested;

  static Brush LevelBrush(int level) => level switch { 2 => Warn, 1 => Rgb(180, 83, 9), 0 => Muted, _ => Muted };

  UIElement PageDebloat()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("ניקוי Windows"));
    sp.Children.Add(Para("הסרת כלים מיותרים ומסכני חסימה: דפדפנים, נגני מדיה, שליטה מרחוק, מכונות וירטואליות ועוד. ההסרה מיידית ולכל המשתמשים. גם מה שלא יוסר ייחסם ממילא ברשימה הלבנה – אבל עדיף שלא יהיה במחשב בכלל."));
    sp.Children.Add(Card(
      Para("איך זה עובד: מתג דולק = מסומן להסרה. סימון לא מסיר כלום – ההסרה מתבצעת רק בלחיצה על הכפתור האדום \"הסר התקנה של כל המסומנים\", אחרי אישור.", Ink),
      Small("רכיבי Windows מוסרים בשקט ב-PowerShell (Remove-AppxPackage, DISM) – בלי חלונות. תוכנות רגילות מוסרות במסיר השקט שלהן אם יש (MSI: msiexec /x /qn). תוכנה שאין לה מסיר שקט תפתח את אשף ההסרה שלה – צריך להשלים אותו."),
      Small("באמצע הסרה אפשר ללחוץ \"עצור\" בסרגל העליון: הפריט הנוכחי יסתיים, והשאר לא יוסרו.")));

    sp.Children.Add(Row(
      Btn(_installed == null ? "סרוק מה מותקן" : "סרוק שוב", async () =>
      {
        HashSet<string>? r = null; List<InstalledApp>? progs = null;
        // הסריקה לא רצה / נכשלה – לא מוחקים את תוצאות הסריקה הקודמת
        if (!await Busy("סורק רכיבים ותוכנות מותקנים (עד דקה)…", () => Task.Run(() => { r = Debloat.Scan(); progs = InstalledPrograms.Scan(UsersList); }))) return;
        _installed = r; _programs = progs; _toRemove.Clear(); _progToRemove.Clear();
        foreach (var it in Debloat.Items.Where(i => i.Recommended && (_installed?.Contains(i.Id) ?? false))) _toRemove.Add(it.Id);
        foreach (var a in (_programs ?? new()).Where(a => a.Risk == 2)) _progToRemove.Add(a.Key);
        Refresh();
      }, true, tip: "בודק אילו רכיבים ותוכנות מותקנים במחשב."),
      Btn("סמן את המומלצים", () =>
      {
        if (_installed == null) { Say("סרוק קודם."); return; }
        foreach (var it in Debloat.Items.Where(i => i.Level >= 1 && _installed.Contains(i.Id))) _toRemove.Add(it.Id);
        foreach (var a in (_programs ?? new()).Where(a => a.Risk >= 1)) _progToRemove.Add(a.Key);
        Refresh();
      }, glyph: "\uE73E", tip: "מסמן להסרה את מה שמומלץ להסיר. לא מוסר כלום."),
      Btn("נקה את כל הסימונים", () => { _toRemove.Clear(); _progToRemove.Clear(); Refresh(); }, glyph: "\uE894")));

    int marked = _toRemove.Count + _progToRemove.Count;
    var danger = Btn($"הסר התקנה של כל המסומנים ({marked})", async () => await RemoveMarked(), true, "\uE74D");
    danger.Background = Warn;
    danger.IsEnabled = marked > 0;
    sp.Children.Add(Row(danger));

    foreach (var cat in Debloat.Categories)
    {
      var items = Debloat.Items.Where(i => i.Category == cat).OrderByDescending(i => i.Level).ToList();
      if (items.Count == 0) continue;
      var card = Card(H2(cat, cat == "תוכנות מובנות" ? "\uE7B8" : cat == "אפליקציות של Windows" ? "\uE74C" : "\uE90F"));
      var inner = (StackPanel)card.Child;
      if (_installed == null) inner.Children.Add(Small("לחץ \"סרוק מה מותקן\" כדי לראות מה קיים במחשב."));
      foreach (var it in items)
      {
        var id = it.Id;
        bool? inst = _installed == null ? null : _installed.Contains(id);
        if (inst == false) continue;
        var row = (StackPanel)Toggle(it.Title, null, _toRemove.Contains(id),
          on => { if (on) _toRemove.Add(id); else _toRemove.Remove(id); Refresh(); }, inst == true, dirty: false, warn: it.Warning, tip: Tips.Debloat(id, it.Title));
        var tag = Small("● " + it.LevelText, LevelBrush(it.Level)); tag.Margin = new Thickness(52, 0, 0, 2); tag.FontWeight = FontWeights.SemiBold;
        row.Children.Insert(1, tag);
        inner.Children.Add(row);
      }
      if (_installed != null)
      {
        var gone = items.Where(i => !_installed.Contains(i.Id)).Select(i => i.Title).ToList();
        if (gone.Count > 0) inner.Children.Add(Small("לא קיימים במחשב ✓: " + string.Join(", ", gone), Good));
      }
      sp.Children.Add(card);
    }

    // ----- תוכנות רגילות -----
    var pc = Card(H2("תוכנות שהותקנו במחשב", "\uE71D"),
      Small("כאן מוצגות גם תוכנות שהותקנו במחשב ולא רק רכיבי Windows. אם הותקנה תוכנה שעלולה להיות בעייתית (למשל מי שהתקין לעצמו כרום, AnyDesk או VLC) – מומלץ להסיר אותה. גם אם לא תוסר, במצב מחמיר היא לא ברשימה הלבנה ולא תרוץ בחשבון היעד."),
      Row(Btn("הורדת Revo Uninstaller (הסרה יסודית, כולל שאריות)", () => OpenUrl("https://www.revouninstaller.com/revo-uninstaller-free-download/"), glyph: "\uE896")));
    var psp = (StackPanel)pc.Child;
    if (_programs == null) psp.Children.Add(Small("לחץ \"סרוק מה מותקן\" כדי לראות את התוכנות."));
    else
    {
      foreach (var grp in _programs.GroupBy(a => a.Risk).OrderByDescending(g => g.Key))
      {
        var head = grp.Key switch { 2 => "חובה להסיר – פרצה בחסימה", 1 => "מומלץ להסיר", _ => "שאר התוכנות (לבחירתך)" };
        var h = Para(head + $" ({grp.Count()})", LevelBrush(grp.Key == 0 ? -1 : grp.Key), 14); h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(0, 10, 0, 2);
        psp.Children.Add(h);
        foreach (var a in grp)
        {
          var key = a.Key;
          var desc = string.Join(" · ", new[] { a.Publisher, a.Version, a.Owner.Length > 0 ? "מותקנת רק לחשבון " + a.Owner : "", a.RiskWhy, a.Quiet.Length == 0 && !a.Uninstall.Contains("msiexec", StringComparison.OrdinalIgnoreCase) ? "תיפתח אשף הסרה" : "" }.Where(x => x.Length > 0));
          psp.Children.Add(Toggle(a.Name, desc, _progToRemove.Contains(key), on => { if (on) _progToRemove.Add(key); else _progToRemove.Remove(key); Refresh(); }, dirty: false, tip: Tips.ProgramRemove));
        }
      }
    }
    sp.Children.Add(pc);
    return sp;
  }

  async Task RemoveMarked()
  {
    if (_installed == null || (_toRemove.Count == 0 && _progToRemove.Count == 0)) { Say("סרוק קודם וסמן מה להסיר."); return; }
    var items = Debloat.Items.Where(i => _toRemove.Contains(i.Id)).ToList();
    var progs = (_programs ?? new()).Where(a => _progToRemove.Contains(a.Key)).ToList();
    // תוכנה שמותקנת רק בחשבון אחר: אשף ההסרה ירוץ בחשבון הנוכחי (המנהל) ולכן עלול לא לעבוד
    var me = Users.CurrentSid();
    var foreign = progs.Where(a => a.Owner.Length > 0 && !a.Key.StartsWith(me + "|", StringComparison.OrdinalIgnoreCase)).ToList();
    if (foreign.Count > 0)
    {
      int c = Dialogs.Choose("התוכנות הבאות מותקנות רק בחשבון אחר:\n\n" + string.Join("\n", foreign.Select(a => $"• {a.Name} (בחשבון {a.Owner})")) +
        "\n\nהסרה מחשבון המנהל עלולה לא לעבוד, כי אשף ההסרה רץ בחשבון שלך ולא בחשבון שבו התוכנה מותקנת. מומלץ להסיר אותן מתוך החשבון שבו הן מותקנות.",
        "דלג על התוכנות האלה (מומלץ)", "נסה להסיר בכל זאת");
      if (c < 0) return;
      if (c == 0)
      {
        progs = progs.Except(foreign).ToList();
        foreach (var a in foreign) _progToRemove.Remove(a.Key);
        if (items.Count == 0 && progs.Count == 0) { Refresh(); return; }
      }
    }
    if (!Confirm("להסיר עכשיו את ההתקנה של:\n\n" + string.Join("\n", items.Select(i => "• " + i.Title).Concat(progs.Select(a => "• " + a.Name))) +
      "\n\nזו הסרה אמיתית מהמחשב. חלק מההסרות דורשות הפעלה מחדש.")) return;
    var errs = new List<string>();
    var done = new List<string>();
    _stopRequested = false;
    bool ran = await Busy("מסיר…", () => Task.Run(() =>
    {
      int n = 0, total = items.Count + progs.Count;
      foreach (var it in items)
      {
        if (_stopRequested) break;
        n++;
        Dispatcher.Invoke(() => SetStatus($"⏳ מסיר ({n}/{total}): {it.Title}"));
        var r = Debloat.Remove(it);
        done.Add(it.Title);
        if (!string.IsNullOrWhiteSpace(r.Output) && r.Output.Contains("Exception", StringComparison.OrdinalIgnoreCase)) errs.Add(it.Title + ": " + Shell.Trunc(r.Output.Trim(), 200));
      }
      foreach (var a in progs)
      {
        if (_stopRequested) break;
        n++;
        Dispatcher.Invoke(() => SetStatus($"⏳ מסיר ({n}/{total}): {a.Name}"));
        var r = InstalledPrograms.Remove(a);
        done.Add(a.Name);
        if (r.Exit != 0 && r.Exit != 3010 && r.Exit != 1605)
          errs.Add($"{a.Name}: קוד יציאה {r.Exit}" + (r.Output.StartsWith("ההסרה נכשלה") ? " – " + r.Output : ""));
      }
      Dispatcher.Invoke(() => SetStatus("⏳ בודק מה נשאר…"));
      _installed = Debloat.Scan();
      _programs = InstalledPrograms.Scan(UsersList);
    }), () => _stopRequested = true);
    // לא רץ / נכשל באמצע (השגיאה כבר הוצגה) – לא מנקים את הסימונים ולא מסכמים על סמך תוצאות חלקיות
    if (!ran) { Refresh(); return; }
    _toRemove.Clear(); _progToRemove.Clear();

    // סנכרון עם הרשימה הלבנה: תוכנה שהוסרה – ההיתר שלה כבר לא נחוץ
    var removedDirs = progs.Where(a => !(_programs ?? new()).Any(x => x.Name == a.Name && x.Owner == a.Owner)).Select(a => a.Dir).Where(d => d.Length > 3).ToList();
    var stale = Cfg.Allowed.Where(e => !e.IsPublisher && removedDirs.Any(d => e.Path.TrimEnd('\\').Equals(d.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || e.Path.StartsWith(d.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))).ToList();
    foreach (var e in stale) Cfg.Allowed.Remove(e);
    if (stale.Count > 0) MarkDirty();

    Refresh();
    var leftW = items.Where(i => _installed?.Contains(i.Id) ?? false).Select(i => i.Title);
    var leftP = progs.Where(a => (_programs ?? new()).Any(x => x.Name == a.Name && x.Owner == a.Owner)).Select(a => a.Name);
    var left = leftW.Concat(leftP).ToList();
    var skipped = items.Select(i => i.Title).Concat(progs.Select(a => a.Name)).Except(done).ToList();
    Say((_stopRequested ? "ההסרה נעצרה." : "ההסרה הסתיימה.") +
      (skipped.Count > 0 ? "\n\nלא הוסרו (נעצר לפני שהגיע אליהם):\n" + string.Join("\n", skipped) : "") +
      (left.Count > 0 ? "\n\nעדיין מותקנים (ייתכן שצריך הפעלה מחדש, שאשף ההסרה בוטל, או שהמערכת מונעת הסרה):\n" + string.Join("\n", left) : "") +
      (stale.Count > 0 ? $"\n\nהוסרו גם {stale.Count} היתרים מלשונית \"תוכנות מורשות\" של תוכנות שהוסרו (לחץ \"החל שינויים\")." : "") +
      (errs.Count > 0 ? "\n\nהודעות:\n" + string.Join("\n", errs) : ""));
  }

  internal static void OpenUrl(string url)
  {
    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
    catch (Exception ex) { Say("לא הצלחתי לפתוח את הקישור: " + ex.Message + "\n\n" + url); }
  }

  // ===================== 5. תוכנות מורשות =====================
  readonly Dictionary<string, List<string>> _found = new();

  static bool InUserProfile(string p) =>
    p.StartsWith(Path.Combine(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!, "Users") + "\\", StringComparison.OrdinalIgnoreCase);

  /// <summary>
  /// אם הנתיב לא קיים, אבל אותו נתיב בתיקיית ה-32 ביט (Program Files (x86) / SysWOW64) קיים – מחזיר אותו. אחרת null.
  /// </summary>
  static string? X86Fix(string path, bool isFolder)
  {
    try
    {
      if (isFolder ? Directory.Exists(path) : File.Exists(path)) return null;
      var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
      var pairs = new[]
      {
        (Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
        (Path.Combine(win, "System32"), Path.Combine(win, "SysWOW64")),
      };
      foreach (var (from, to) in pairs)
      {
        if (to.Length == 0 || from.Equals(to, StringComparison.OrdinalIgnoreCase)) continue;
        var prefix = from.TrimEnd('\\') + "\\";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
        var alt = to.TrimEnd('\\') + "\\" + path[prefix.Length..];
        if (isFolder ? Directory.Exists(alt) : File.Exists(alt)) return alt;
      }
    }
    catch { }
    return null;
  }

  List<InstalledApp>? _allProgs;
  readonly HashSet<string> _progPick = new();
  List<(string name, string pub)>? _storeApps;
  readonly HashSet<string> _storePick = new(StringComparer.OrdinalIgnoreCase);

  /// <summary>שורה בטבלה: מסגרת עם קו מפריד, תוכן מימין וכפתורים משמאל – כך ברור לאיזו שורה כל כפתור שייך</summary>
  static Border TableRow(UIElement main, params UIElement[] actions)
  {
    var g = new Grid();
    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
    g.Children.Add(main);
    var act = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 420 };
    foreach (var a in actions) act.Children.Add(a);
    Grid.SetColumn(act, 1);
    g.Children.Add(act);
    return new Border { Child = g, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 8, 4, 8) };
  }

  UIElement PageApps()
  {
    var sp = new StackPanel();
    sp.Children.Add(H1("תוכנות מורשות"));
    sp.Children.Add(Para(Cfg.AllowProgramFiles
      ? "מצב רגיל פעיל (לשונית \"רשימה לבנה\"): כל מה שמותקן ב-Program Files מותר ממילא. כאן מוסיפים רק תוכנות שמותקנות במקום אחר."
      : "מצב מחמיר: רק מה שמופיע כאן (וחלקי Windows עצמו) ירוץ בחשבון היעד."));
    sp.Children.Add(Card(
      Para("שלוש דרכים להוסיף תוכנה:", Ink),
      Small("1. \"סרוק את כל התוכנות במחשב\" – רשימה של כל מה שמותקן (למשל AnyDesk, אוצריא). מסמנים ולוחצים \"הוסף את המסומנים\". בלי לחפש נתיבים."),
      Small("2. תוכנה מוכרת מהרשימה למטה – \"חפש במחשב\" מוצא את כל התיקיות שהיא צריכה, כולל רכיבים נלווים. אחרי החיפוש צריך ללחוץ \"הוסף\" ליד כל תיקייה (או \"הוסף את כולן\") – החיפוש לבד לא מוסיף כלום."),
      Small("3. ידנית – \"הוסף תיקייה…\" / \"הוסף קובץ…\" בטבלה \"מה מותר כעת\".")));

    // ----- סריקת כל התוכנות -----
    var all = Card(H2("כל התוכנות שמותקנות במחשב", "\uE71D"));
    var asp = (StackPanel)all.Child;
    asp.Children.Add(Row(
      Btn(_allProgs == null ? "סרוק את כל התוכנות במחשב" : "סרוק שוב", async () =>
      {
        List<InstalledApp>? r = null;
        if (!await Busy("סורק תוכנות מותקנות…", () => Task.Run(() => r = InstalledPrograms.Scan(UsersList)))) return;
        _allProgs = r; _progPick.Clear(); Refresh();
      }, true, tip: "מציג את כל התוכנות שמותקנות במחשב, כדי לבחור אילו להתיר."),
      Btn("הוסף את המסומנים", () =>
      {
        if (_allProgs == null || _progPick.Count == 0) { Say("סמן קודם תוכנות ברשימה."); return; }
        var noDir = new List<string>(); int added = 0;
        foreach (var a in _allProgs.Where(a => _progPick.Contains(a.Key)))
        {
          var d = a.Dir;
          if (d.Length <= 3 || AppProfiles.IsTooBroad(d)) { noDir.Add(a.Name); continue; }
          AddAllowed(d, true, a.Name, refresh: false); added++;
        }
        _progPick.Clear(); Refresh();
        Say($"נוספו {added} תוכנות לרשימה (לחץ \"החל שינויים\")." + (noDir.Count > 0 ? "\n\nלא נמצאה תיקיית התקנה – הוסף ידנית:\n" + string.Join("\n", noDir) : ""));
      }, glyph: "\uE710")));
    if (_allProgs != null)
    {
      asp.Children.Add(Small($"נמצאו {_allProgs.Count} תוכנות. תוכנה שמסומנת באדום מסוכנת ברשימה לבנה – עדיף להסיר אותה (לשונית \"ניקוי\")."));
      foreach (var a in _allProgs)
      {
        var key = a.Key; var dir = a.Dir;
        bool inList = dir.Length > 0 && Cfg.Allowed.Any(e => !e.IsPublisher && e.Path.Equals(dir, StringComparison.OrdinalIgnoreCase));
        var tags = new List<string>();
        if (dir.Length == 0) tags.Add("לא נמצאה תיקייה");
        else if (InUserProfile(dir)) tags.Add("⚠ מותקנת ב-AppData");
        if (a.Risk > 0) tags.Add("⚠ " + a.RiskWhy);
        if (_progToRemove.Contains(key)) tags.Add("מסומנת להסרה בלשונית ניקוי");
        if (inList) tags.Add("✓ כבר ברשימה");
        var desc = (dir.Length > 0 ? dir : "") + (tags.Count > 0 ? "   [" + string.Join(" · ", tags) + "]" : "");
        asp.Children.Add(Toggle(a.Name, desc, _progPick.Contains(key), on => { if (on) _progPick.Add(key); else _progPick.Remove(key); }, enabled: !inList && dir.Length > 0, dirty: false,
          warn: a.Risk == 2 ? "תוכנה זו פותחת פרצה (" + a.RiskWhy + ")" : null, tip: Tips.ProgramPick));
      }
    }
    sp.Children.Add(all);

    // ----- פרופילים מוכרים -----
    foreach (var prof in AppProfiles.All)
    {
      var card = Card(H2(prof.Name, "\uE71D"), Small(prof.Notes));
      var inner = (StackPanel)card.Child;
      if (prof.Candidates.Length > 0 || prof.Keywords.Length > 0)
      {
        var pr = prof;
        inner.Children.Add(Btn("חפש במחשב", async () =>
        {
          List<string>? res = null;
          if (!await Busy("מחפש את " + pr.Name + "…", () => Task.Run(() => res = AppProfiles.Discover(pr, UsersList)))) return;
          _found[pr.Id] = res ?? new();
          Refresh();
        }));
      }
      if (_found.TryGetValue(prof.Id, out var dirs))
      {
        if (dirs.Count == 0) inner.Children.Add(Para("לא נמצא. אם התוכנה מותקנת – \"סרוק את כל התוכנות במחשב\" למעלה, או הוסף את התיקייה שלה ידנית.", Warn));
        else if (dirs.Any(d => !Cfg.Allowed.Any(a => a.Path.Equals(d, StringComparison.OrdinalIgnoreCase))))
          inner.Children.Add(Small($"נמצאו {dirs.Count} תיקיות. הן עוד לא ברשימה – לחץ \"הוסף\" ליד כל אחת, או \"הוסף את כולן\".", Warn));
        foreach (var d in dirs)
        {
          bool exists = Cfg.Allowed.Any(a => a.Path.Equals(d, StringComparison.OrdinalIgnoreCase));
          var dd = d; var pname = prof.Name;
          var main = new StackPanel();
          main.Children.Add(PathText(d));
          var acts = new List<UIElement>();
          if (exists) acts.Add(Small("✓ ברשימה", Good));
          else acts.Add(Btn("הוסף", () => AddAllowed(dd, true, pname)));
          if (InUserProfile(d))
          {
            main.Children.Add(Small("⚠ מותקנת בתוך פרופיל משתמש (AppData) – המשתמש יכול לכתוב לשם. מומלץ להעביר ל-Program Files.", Warn));
            acts.Add(Btn("לחץ להסבר: איך להעביר ל-Program Files", () => Say(AppDataGuide(dd)), glyph: "\uE946"));
          }
          inner.Children.Add(TableRow(main, acts.ToArray()));
        }
        if (dirs.Count > 1)
          inner.Children.Add(Btn("הוסף את כולן", () => { foreach (var d in dirs) AddAllowed(d, true, prof.Name, refresh: false); Refresh(); }, true));
      }
      sp.Children.Add(card);
    }

    // ----- הרשימה עצמה -----
    var list = Card(H2($"מה מותר כעת ({Cfg.Allowed.Count})", "\uE73E"));
    var lsp = (StackPanel)list.Child;
    var writableList = Cfg.Allowed.Where(a => !a.IsPublisher && ((Cfg.TargetSids.Count > 0 && FolderAcl.UserCanWrite(a.Path, Cfg.TargetSids)) || (InUserProfile(a.Path) && !FolderAcl.IsLocked(a.Path, Cfg.TargetSids)))).ToList();
    var top = Row(
      Btn("הוסף תיקייה…", () =>
      {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "בחר תיקיית תוכנה להתרה" };
        if (dlg.ShowDialog(this) == true) AddAllowed(dlg.FolderName, true, "ידני");
      }, true),
      Btn("הוסף קובץ…", async () =>
      {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "בחר קובץ EXE להתרה", Filter = "תוכנות (*.exe)|*.exe|הכל|*.*" };
        if (dlg.ShowDialog(this) == true) await AddFile(dlg.FileName);
      }));
    if (writableList.Count > 0)
      top.Children.Add(Btn($"נעל כתיבה לכולן ({writableList.Count})", () =>
      {
        if (Cfg.TargetSids.Count == 0) { Say("בחר קודם חשבון יעד."); return; }
        if (!Confirm(LockWriteExplain + "\n\nלנעול עכשיו את כל " + writableList.Count + " התיקיות?")) return;
        var res = writableList.Select(a => Path.GetFileName(a.Path.TrimEnd('\\')) + ": " + LockFolder(a.Path)).ToList();
        Say(string.Join("\n", res)); Refresh();
      }, glyph: "\uE72E"));
    lsp.Children.Add(top);
    if (writableList.Count > 0)
      lsp.Children.Add(Theme.Info("⚠ " + writableList.Count + " תיקיות מותרות פתוחות לכתיבה. זו פרצה: המשתמש יכול להעתיק לשם תוכנה, והיא תרוץ.\n\n" +
        "הפתרון: \"נעל כתיבה\", או להעביר את התוכנה ל-Program Files."));
    if (Cfg.Allowed.Count == 0) lsp.Children.Add(Para(Cfg.AllowProgramFiles ? "הרשימה ריקה – מותר רק Program Files ו-Windows." : "הרשימה ריקה – רק Windows עצמו ירוץ בחשבון היעד.", Warn));
    foreach (var a in Cfg.Allowed.ToList())
    {
      var entry = a;
      var icon = a.IsPublisher ? "\uE8D7" : a.IsFolder ? "\uE8B7" : "\uE7C3";
      var kind = a.IsPublisher ? $"היתר לפי חתימה: {a.Product}" : a.IsFolder ? "תיקייה (כל מה שבתוכה)" : "קובץ בודד";
      var g = Theme.Glyph(icon, 15, Theme.Accent); g.Margin = new Thickness(0, 0, 8, 0); g.VerticalAlignment = VerticalAlignment.Top;
      var text = new StackPanel();
      text.Children.Add(PathText(a.Path));
      text.Children.Add(Small($"{kind} · מקור: {a.Source}"));
      var acts = new List<UIElement> { Btn("חזור בי – הסר מהרשימה", () => { Cfg.Allowed.Remove(entry); MarkDirty(); Refresh(); }) };
      if (!a.IsPublisher)
      {
        bool locked = Cfg.TargetSids.Count > 0 && FolderAcl.IsLocked(a.Path, Cfg.TargetSids);
        bool writable = writableList.Contains(a);
        // היתר שנוסף מהיומן לנתיב לא נכון (Program Files במקום Program Files (x86)) – מציעים תיקון בלחיצה
        var fixedPath = X86Fix(a.Path, a.IsFolder);
        if (fixedPath != null)
        {
          text.Children.Add(Small("⚠ הנתיב הזה לא קיים במחשב. התוכנה נמצאת כנראה ב: " + fixedPath, Warn));
          acts.Add(Btn("תקן לנתיב הנכון", () =>
          {
            if (Cfg.Allowed.Any(x => !x.IsPublisher && x.Path.Equals(fixedPath, StringComparison.OrdinalIgnoreCase))) Cfg.Allowed.Remove(entry);
            else entry.Path = fixedPath;
            MarkDirty(); Refresh();
          }, glyph: "\uE90F"));
        }
        if (writable)
        {
          text.Children.Add(Small("⚠ חשבון היעד יכול לכתוב לכאן – פרצה (ראה הסבר למעלה).", Warn));
          acts.Add(Btn("נעל כתיבה", () => { if (Confirm(LockWriteExplain + "\n\nלנעול?")) { Say(LockFolder(entry.Path)); Refresh(); } }, glyph: "\uE72E"));
          acts.Add(Btn("לחץ להסבר: איך להעביר ל-Program Files", () => Say(AppDataGuide(entry.Path)), glyph: "\uE946"));
        }
        else if (locked)
        {
          text.Children.Add(Small("✓ נעול לכתיבה לחשבון היעד", Good));
          acts.Add(Btn("בטל נעילה", () => { Say(UnlockFolder(entry.Path)); Refresh(); }, glyph: "\uE785"));
        }
      }
      var main = new DockPanel();
      DockPanel.SetDock(g, Dock.Left);
      main.Children.Add(g); main.Children.Add(text);
      lsp.Children.Add(TableRow(main, acts.ToArray()));
    }
    sp.Children.Add(list);

    // ----- אפליקציות חנות -----
    var pk = Card(H2("אפליקציות חנות מותרות", "\uE719"),
      Small("רלוונטי רק אם בלשונית \"רשימה לבנה\" הופעל \"הגבל גם אפליקציות חנות\" – רק אז AppLocker והוואצ'דוג חוסמים אפליקציות חנות (APPX/MSIX), ומותר רק מה שמסומן כאן. ברירת מחדל: תמונות, פנקס רשימות ומחשבון."),
      Btn(_storeApps == null ? "סרוק את אפליקציות החנות שבמחשב" : "סרוק שוב", async () =>
      {
        List<(string, string)>? r = null;
        if (!await Busy("סורק אפליקציות חנות…", () => Task.Run(() => r = StoreApps()))) return;
        _storeApps = r; Refresh();
      }, true, tip: "מציג את אפליקציות החנות שבמחשב, כדי לבחור אילו להתיר."));
    var pksp = (StackPanel)pk.Child;
    if (_storeApps != null)
    {
      foreach (var (name, pub) in _storeApps)
      {
        var n = name; var pb = pub;
        bool on0 = Cfg.AllowedPackages.Any(x => x.TrimEnd('_').Equals(n, StringComparison.OrdinalIgnoreCase));
        pksp.Children.Add(Check(n + "   (" + Shell.Trunc(pb, 60) + ")", on0, on =>
        {
          Cfg.AllowedPackages.RemoveAll(x => x.TrimEnd('_').Equals(n, StringComparison.OrdinalIgnoreCase));
          if (on) { Cfg.AllowedPackages.Add(n + "_"); Cfg.PackagePublishers[n] = pb; }
        }, tip: "דולק = מותר להפעיל את האפליקציה הזו בחשבון היעד."));
      }
    }
    pksp.Children.Add(Small("או ידנית – קידומות של שמות חבילות, מופרדות בפסיק:"));
    var tb = Theme.Tipped(new TextBox { Text = string.Join(", ", Cfg.AllowedPackages), FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 4, 0, 4) },
      "אפשר להקליד כאן שמות של אפליקציות להתרה, עם פסיק ביניהן.");
    tb.LostFocus += (_, _) =>
    {
      var v = tb.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
      if (!v.SequenceEqual(Cfg.AllowedPackages)) { Cfg.AllowedPackages = v; MarkDirty(); }
    };
    pksp.Children.Add(tb);
    sp.Children.Add(pk);
    return sp;
  }

  /// <summary>"נעל כתיבה" + רישום התיקייה, כדי ש"ביטול הכל" ישחרר אותה</summary>
  string LockFolder(string path)
  {
    var msg = FolderAcl.LockWrite(path, Cfg.TargetSids);
    if (FolderAcl.IsLocked(path, Cfg.TargetSids))
      SaveImmediateFlags(c => { if (!c.LockedFolders.Contains(path, StringComparer.OrdinalIgnoreCase)) c.LockedFolders.Add(path); });
    return msg;
  }

  string UnlockFolder(string path)
  {
    var msg = FolderAcl.UnlockWrite(path, Cfg.TargetSids);
    if (!FolderAcl.IsLocked(path, Cfg.TargetSids))
      SaveImmediateFlags(c => c.LockedFolders.RemoveAll(x => x.Equals(path, StringComparison.OrdinalIgnoreCase)));
    return msg;
  }

  const string LockWriteExplain =
    "\"נעל כתיבה\" מוסיף לתיקייה הרשאת \"דחה כתיבה ומחיקה\" לחשבונות היעד בלבד.\n\n" +
    "מה זה פותר: חשבון היעד לא יוכל להעתיק לתיקייה תוכנה אחרת או להחליף קובץ – ולכן ההיתר לא הופך לפרצה.\n\n" +
    "ההשלכות: התוכנה ממשיכה לרוץ ולקרוא את הקבצים שלה. היא לא תוכל לעדכן את עצמה מחשבון היעד, ותוכנה ששומרת הגדרות בתוך תיקיית ההתקנה שלה (נדיר) לא תשמור אותן. עדכון – מחשבון המנהל, או \"בטל נעילה\" זמנית.";

  /// <summary>אפליקציות חנות במחשב (בלי ספריות ורכיבי מערכת): שם + מפרסם</summary>
  static List<(string, string)> StoreApps()
  {
    var r = Shell.PowerShell("Get-AppxPackage -AllUsers | Where-Object { -not $_.IsFramework -and -not $_.IsResourcePackage -and $_.SignatureKind -ne 'System' } | Sort-Object Name -Unique | ForEach-Object { $_.Name + '|' + $_.Publisher }");
    return r.Output.Split('\n').Select(l => l.Trim()).Where(l => l.Contains('|')).Select(l => { var i = l.IndexOf('|'); return (l[..i], l[(i + 1)..]); })
      .Where(x => x.Item1.Length > 0).ToList();
  }

  static TextBlock PathText(string p) => new() { Text = p, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 520 };

  internal static string AppDataGuide(string path) =>
    $"\"{path}\"\nנמצא במקום שהמשתמש יכול לכתוב אליו (כמו AppData). היתר לפי נתיב שם = פרצה: אפשר להחליף את הקובץ בכל תוכנה אחרת עם אותו שם.\n\n" +
    "הפתרונות (מהנקי ביותר):\n\n" +
    "1. התקנה לכל המשתמשים: לרוב התוכנות שמותקנות ב-AppData (Zoom, Chrome, Discord וכו') יש קובץ התקנה רשמי \"לכל המשתמשים\" (System / Enterprise / MSI). מתקינים אותו פעם אחת מחשבון המנהל – והוא נכנס ל-Program Files.\n\n" +
    "2. העברה ידנית: מחשבון המנהל, להעתיק את כל התיקייה מ-AppData ל-C:\\Program Files, וליצור קיצור דרך חדש בשולחן העבודה. רוב התוכנות יעבדו משם; הן רק לא יתעדכנו לבד עד שתעדכן כמנהל.\n\n" +
    "3. winget: בשורת פקודה של מנהל, למשל:\n   winget install Zoom.Zoom --scope machine\n   מוריד את גרסת המחשב ומתקין ב-Program Files.\n\n" +
    "אם אי אפשר להעביר: להתיר לפי חתימה דיגיטלית (\"הוסף קובץ…\" מציע זאת אוטומטית לקבצים חתומים), או \"נעל כתיבה\" על התיקייה.";

  /// <summary>הוספת קובץ: בתיקייה שהמשתמש יכול לכתוב אליה – מציע היתר לפי חתימה במקום לפי נתיב</summary>
  async Task AddFile(string file)
  {
    var dir = Path.GetDirectoryName(file)!;
    bool risky = InUserProfile(file) || (Cfg.TargetSids.Count > 0 && FolderAcl.UserCanWrite(dir, Cfg.TargetSids));
    if (!risky)
    {
      int c = Dialogs.Choose($"מה להתיר?\n\n{file}", "את כל התיקייה (מומלץ – תוכנות רבות מפעילות כמה קבצים ואחרת קורסות)", "רק את הקובץ הזה");
      if (c == 0) AddAllowed(dir, true, "ידני");
      else if (c == 1) AddAllowed(file, false, "ידני");
      return;
    }
    // בדיקת החתימה מריצה PowerShell – ברקע, כדי שהחלון לא יקפא
    if (_busy) { Say("פעולה אחרת עדיין רצה. המתן שתסתיים ואז נסה שוב."); return; }
    Signing.Info? info = null;
    // הבדיקה לא רצה / נכשלה – לא מציגים "לא חתום" בטעות
    if (!await Busy("בודק חתימה דיגיטלית…", () => Task.Run(() => info = Signing.Read(file)))) return;
    if (info != null)
    {
      int c = Dialogs.Choose($"הקובץ נמצא בתיקייה שהמשתמש יכול לכתוב אליה.\n\n{file}\n\nהוא חתום דיגיטלית:\nמפרסם: {info.Publisher}\nמוצר: {info.Product}\n\nהיתר לפי חתימה מאשר רק קבצים שהמפרסם הזה חתם עליהם – גם אם יחליפו את הקובץ, תוכנה אחרת לא תרוץ.",
        "התר לפי חתימה (מומלץ)", "התר לפי נתיב בכל זאת (פחות בטוח)", "הצג איך להעביר ל-Program Files");
      if (c == 0)
      {
        if (Cfg.Allowed.Any(a => a.IsPublisher && a.Publisher == info.Publisher && a.Product == info.Product)) { Say("ההיתר הזה כבר קיים."); return; }
        Cfg.Allowed.Add(new AllowedEntry { Path = file, IsFolder = false, Source = "חתימה", Publisher = info.Publisher, Product = info.Product, Signer = info.Signer });
        MarkDirty(); Refresh();
      }
      else if (c == 1) AddAllowed(file, false, "ידני");
      else if (c == 2) Say(AppDataGuide(file));
    }
    else
    {
      int c = Dialogs.Choose($"הקובץ נמצא בתיקייה שהמשתמש יכול לכתוב אליה, והוא לא חתום דיגיטלית – אי אפשר להתיר אותו לפי חתימה.\n\n{file}",
        "הצג איך להעביר ל-Program Files (מומלץ)", "התר לפי נתיב בכל זאת (פרצה)");
      if (c == 0) Say(AppDataGuide(file));
      else if (c == 1) AddAllowed(file, false, "ידני");
    }
  }

  internal void AddAllowed(string path, bool folder, string source, bool refresh = true)
  {
    path = path.TrimEnd('\\');
    if (folder && AppProfiles.IsTooBroad(path))
    {
      Dialogs.Say($"התיקייה \"{path}\" רחבה מדי (כונן שלם / Program Files / תיקיית משתמש). בחר את התיקייה של התוכנה עצמה.", warn: true);
      return;
    }
    if (Cfg.Allowed.Any(a => !a.IsPublisher && a.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
    // היתר שלא יעבוד (חסימה אחרת גוברת) – לא מוסיפים, ומסבירים למה
    var why = Whitelist.NotAllowable(Cfg, path, folder);
    if (why != null) { Dialogs.Say($"אי אפשר להתיר את \"{path}\":\n\n{why}", warn: true); return; }
    Cfg.Allowed.Add(new AllowedEntry { Path = path, IsFolder = folder, Source = source });
    MarkDirty();
    if (refresh) Refresh();
  }
}
