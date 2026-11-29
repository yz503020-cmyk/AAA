using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AAA;

public partial class MainWindow
{
  // ===================== סוגי קבצים =====================
  UIElement PageFileTypes()
  {
    var sp = new StackPanel();

    // כותרת + הסבר מקופל בבועת ⓘ (מראה נקי)
    var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
    head.Children.Add(H1("חסימת קבצים לפי סוג"));
    head.Children.Add(Theme.Info(
      "איך זה עובד:\n\n" +
      "• הזיהוי לפי החתימה הפנימית של הקובץ, לא לפי הסיומת – שינוי ידני של הסיומת לא עוקף.\n\n" +
      "• אין סריקה של המחשב. שירות הרקע מאזין לקבצים חדשים (דרך מנגנון ההתראות של Windows), קורא רק את תחילת הקובץ, ואם הסוג חסום – נועל אותו בהרשאות כך שאף תוכנה לא תוכל לפתוח אותו.\n\n" +
      "• עובד על כל תוכנה (Windows עצמה דוחה את הקריאה), בלי מנהל התקן ובלי חתימה בתשלום.\n\n" +
      "• קבצים שכבר היו במחשב לפני ההפעלה לא נבדקים (אין סריקה). כל קובץ חדש – כן.\n\n" +
      "• קבצים דחוסים (ZIP/RAR) לא נחסמים. הנעילה הפיכה.\n\n" +
      "• דיסק-און-קי בפורמט FAT / exFAT: אין בו הרשאות, ולכן אי אפשר לנעול שם קבצים. לשם כך יש את הגדרות ה-USB בלשונית \"משתמש ו-USB\"."));
    sp.Children.Add(head);
    sp.Children.Add(Para("חוסם פתיחה של קבצים לפי סוגם. החסימה פועלת דרך שירות הרקע (אותו שירות של הרשימה הלבנה) ונכנסת לתוקף ב\"החל שינויים\"."));

    // ----- הפעלה + מצב -----
    var main = Card(H2("הפעלה", ""));
    var msp = (StackPanel)main.Child;
    msp.Children.Add(Toggle("הפעל חסימת קבצים לפי סוג", null, Cfg.FileTypesEnabled, on => Cfg.FileTypesEnabled = on,
      tip: "דולק = שירות הרקע נועל קבצים חדשים מהסוגים שסומנו למטה."));
    msp.Children.Add(Dialogs.Segment(new[] { "מצב בדיקה – רק נרשם ביומן", "מצב חסימה – נועל" }, Cfg.FileTypesLearning ? 0 : 1,
      k => { Cfg.FileTypesLearning = k == 0; MarkDirty(); },
      "מומלץ להתחיל ב\"מצב בדיקה\": הקבצים שהיו נחסמים מופיעים ב\"יומן חסימות\" בלי להינעל, כדי לוודא שלא נחסם משהו רצוי."));
    sp.Children.Add(main);

    // ----- על מי חל -----
    var scope = Card(H2("על מי החסימה חלה", ""),
      Dialogs.Segment(new[] { "חשבונות היעד בלבד", "כל המחשב (כולל מנהל)" }, Cfg.FileTypesAllAccounts ? 1 : 0,
        k => { Cfg.FileTypesAllAccounts = k == 1; MarkDirty(); }));
    var scp = (StackPanel)scope.Child;
    scp.Children.Add(Small("חשבונות היעד בלבד – נקבעים בלשונית \"חשבונות יעד\"."));
    scp.Children.Add(Small("כל המחשב – החסימה חלה על כל החשבונות, גם על חשבון המנהל שאתה מחובר אליו עכשיו."));
    if (Cfg.FileTypesAllAccounts) scp.Children.Add(Small("⚠ נבחר \"כל המחשב\": קבצים חדשים מהסוגים שסומנו יינעלו גם עבורך.", Warn));
    else if (Cfg.TargetSids.Count == 0) scp.Children.Add(Small("⚠ לא נבחר חשבון יעד – החסימה לא תחול על אף אחד.", Warn));
    sp.Children.Add(scope);

    // ----- קבוצות -----
    var g = Card(H2("אילו סוגים לחסום", ""));
    var gsp = (StackPanel)g.Child;
    foreach (var grp in FileTypes.Groups)
    {
      var id = grp.Id;
      gsp.Children.Add(Toggle(grp.Title, grp.Exts, Cfg.BlockedFileGroups.Contains(id),
        on => { if (on) Cfg.BlockedFileGroups.Add(id); else Cfg.BlockedFileGroups.Remove(id); },
        tip: "דולק = קבצים מהסוג הזה ייחסמו, גם אם שונתה להם הסיומת."));
    }
    if (Cfg.BlockedFileGroups.Contains("audio") || Cfg.BlockedFileGroups.Contains("video"))
      gsp.Children.Add(Small("קבצי PDF ומסמכים אינם נחסמים כאן. תמונה שמוטמעת בתוך מסמך Word או PDF לא תיחסם."));
    sp.Children.Add(g);

    // ----- סיומות נוספות -----
    var ex = Card(H2("סיומות נוספות לחסימה", ""),
      Small("סיומות שאינן בקבוצות שלמעלה, מופרדות בפסיק (למשל: exe, iso, torrent). אלה נחסמות לפי שם הסיומת."));
    var exsp = (StackPanel)ex.Child;
    var tb = Theme.Tipped(new TextBox { Text = string.Join(", ", Cfg.BlockedExtra), FlowDirection = FlowDirection.LeftToRight, Margin = new Thickness(0, 4, 0, 4) },
      "כותבים כאן סיומות לחסימה, עם פסיק ביניהן. בלי נקודה.");
    tb.LostFocus += (_, _) =>
    {
      var v = tb.Text.Split(new[] { ',', ' ', '.' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     .Select(x => x.ToLowerInvariant()).Distinct().ToList();
      if (!v.SequenceEqual(Cfg.BlockedExtra)) { Cfg.BlockedExtra = v; MarkDirty(); }
    };
    exsp.Children.Add(tb);
    sp.Children.Add(ex);

    // ----- קבצים שכבר ננעלו -----
    sp.Children.Add(Card(H2("קבצים שננעלו", ""),
      Small("הנעילה הפיכה: \"ביטול הכל\" (או כיבוי החסימה והחלה) משחרר את כל הקבצים שננעלו. אפשר גם לשחרר הכל עכשיו, בלי לשנות הגדרות:"),
      Btn("שחרר עכשיו את כל הקבצים שננעלו", () =>
      {
        if (!Confirm("לשחרר עכשיו את נעילת הקריאה מכל הקבצים שהתוכנה נעלה לפי סוג?")) return;
        Say(FileTypes.UnlockAll());
      }, glyph: "")));

    sp.Children.Add(Card(
      Para("מה שנחסם (או היה נחסם במצב בדיקה) מופיע ב\"יומן חסימות\".", Ink),
      Btn("פתח את יומן החסימות", () => GoTo("יומן חסימות"), glyph: "")));
    return sp;
  }
}
