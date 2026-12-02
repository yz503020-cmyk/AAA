using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AAA;

/// <summary>החלון הראשי – באותו מבנה ועיצוב כמו HGEC: סרגל עליון, תפריט צד עם סמלים, כרטיסים מעוגלים, מתגים.</summary>
public partial class MainWindow : Window
{
  internal Config Cfg;
  internal List<LocalUser> UsersList = new();
  readonly ContentControl _host = new();
  readonly TextBlock _status = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center };
  readonly Button _apply;
  readonly Button _stop;
  readonly Button _undo;
  readonly Border _side;
  /// <summary>הודעת השגיאה של הפעולה הארוכה האחרונה שנכשלה (ריק = לא הייתה שגיאה)</summary>
  string _lastError = "";
  Action? _cancel;
  bool _dirty;
  bool _busy;
  bool _adminWarned;
  bool _machineWarned;
  int _sel;
  string _glyph = "";

  static readonly Brush Ink = Rgb(30, 41, 59);
  static readonly Brush Muted = Rgb(100, 116, 139);
  static readonly Brush Warn = Rgb(185, 28, 28);
  static readonly Brush Good = Rgb(21, 128, 61);
  static readonly Brush Line = Rgb(229, 231, 235);

  static Brush Rgb(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

  record PageDef(string Title, string Glyph, Func<UIElement> Build);
  record Group(string Title, string Glyph, PageDef[] Subs);
  readonly List<Group> _groups;
  int _sub;
  readonly List<Action> _paints = new();

  public MainWindow()
  {
    Title = "AAA – נעילת מחשב לפי רשימה לבנה";
    Width = 1100; Height = 760; MinWidth = 880; MinHeight = 560;
    FlowDirection = FlowDirection.RightToLeft;
    FontSize = 14;
    Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
    FontFamily = new FontFamily("Segoe UI");
    Foreground = Ink;
    WindowStartupLocation = WindowStartupLocation.CenterScreen;

    Cfg = Config.Load();
    try { UsersList = Users.List(); } catch (Exception ex) { Log.Write("Users.List: " + ex.Message); }

    _groups = new()
    {
      new("בית", "\uE80F", new PageDef[] { new("מצב ואבטחה", "\uE83D", PageStatus) }),
      new("חשבונות יעד", "\uE77B", new PageDef[] { new("חשבונות יעד", "\uE77B", PageUsers) }),
      new("תוכנות", "\uE71D", new PageDef[]
      {
        new("תוכנות מורשות", "\uE71D", PageApps),
        new("רשימה לבנה", "\uE72E", PageWhitelist),
        new("יומן חסימות", "\uE81C", PageLog),
      }),
      new("חסימות מערכת", "\uE72E", new PageDef[]
      {
        new("מדיניות GPO", "\uE713", PagePolicies),
        new("ביוס ו-WinRE", "\uE90F", PageRecovery),
        new("ניקוי Windows", "\uE74D", PageDebloat),
      }),
      new("משתמש ו-USB", "\uE88E", new PageDef[] { new("התאמות למשתמש", "\uE77B", PageUserExtras) }),
      new("הגדרות", "\uE713", new PageDef[]
      {
        new("אודות והגדרות", "\uE946", PageAbout),
        new("ביטול הכל", "\uE7A7", PageRemoveAll),
      }),
    };

    // ----- סרגל עליון -----
    _apply = Soft("החל שינויים", "", async () => await ApplyAll());
    Theme.Tipped(_apply, "מבצע במחשב את כל מה שבחרת. לוחצים אחרי כל שינוי.");
    _stop = Soft("עצור", "\uE71A", () => { _cancel?.Invoke(); _stop!.IsEnabled = false; SetStatus("⏳ עוצר אחרי הפריט הנוכחי…"); });
    _stop.Visibility = Visibility.Collapsed;
    Theme.Tipped(_stop, "עוצר את הפעולה. מה שכבר התחיל יסתיים, והשאר לא יבוצע.");
    var top = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.White };
    _undo = Soft("בטל שינויים שלא הוחלו", "\uE7A7", UndoDialog);
    _undo.Visibility = Visibility.Collapsed;
    Theme.Tipped(_undo, "מחזיר שינויים שעוד לא בוצעו במחשב – הכל או רק מה שתבחר.");
    top.Children.Add(_apply);
    top.Children.Add(_undo);
    top.Children.Add(_stop);
    top.Children.Add(_status);
    foreach (FrameworkElement ch in top.Children) { ch.Margin = new Thickness(8, 10, 0, 10); ch.VerticalAlignment = VerticalAlignment.Center; }
    var topBar = new Border { Child = top, Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1) };

    // ----- תפריט צד -----
    var side = new Border { Width = 92, Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 1, 0) };
    var sideSp = new StackPanel();
    side.Child = new ScrollViewer { Content = sideSp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    _side = side;
    var logoImg = new Image { Source = Logo.Src, Width = 54, Height = 54, Margin = new Thickness(0, 18, 0, 16), HorizontalAlignment = HorizontalAlignment.Center };
    RenderOptions.SetBitmapScalingMode(logoImg, BitmapScalingMode.HighQuality);
    sideSp.Children.Add(logoImg);
    var mute = Rgb(107, 114, 128);
    var selBg = Rgb(239, 246, 255);
    var hoverBg = Rgb(243, 244, 246);
    for (int i = 0; i < _groups.Count; i++)
    {
      int k = i;
      var p = _groups[i];
      var ic = Theme.Glyph(p.Glyph, 20, mute);
      var tx = new TextBlock { Text = p.Title, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = mute, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
      var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
      col.Children.Add(ic); col.Children.Add(tx);
      var item = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(4, 10, 4, 10), Margin = new Thickness(8, 2, 8, 2), Background = Brushes.Transparent, Child = col };
      var bar = new Border { Width = 3, CornerRadius = new CornerRadius(2), Background = Theme.SideAccent, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 14), Visibility = Visibility.Collapsed };
      var cell = new Grid { Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.Hand };
      cell.Children.Add(item); cell.Children.Add(bar);
      void Paint()
      {
        bool sel = _sel == k;
        item.Background = sel ? selBg : Brushes.Transparent;
        ic.Foreground = tx.Foreground = sel ? Theme.SideAccent : mute;
        bar.Visibility = sel ? Visibility.Visible : Visibility.Collapsed;
      }
      _paints.Add(Paint);
      cell.MouseEnter += (_, _) => { if (_sel != k) item.Background = hoverBg; };
      cell.MouseLeave += (_, _) => Paint();
      cell.MouseLeftButtonUp += (_, _) => Select(k);
      var tabTip = Tips.Tab(p.Title);
      if (tabTip != null) Theme.Tipped(cell, tabTip);
      sideSp.Children.Add(cell);
    }

    var foot = new TextBlock
    {
      Text = "האחריות על המשתמש בלבד, בעז\"ה שישמש לדברים חיוביים.", FontSize = 12, Foreground = Rgb(148, 163, 184),
      HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 7, 0, 9),
    };

    var root = new DockPanel();
    DockPanel.SetDock(foot, Dock.Bottom);
    DockPanel.SetDock(topBar, Dock.Top);
    DockPanel.SetDock(side, Dock.Left); // ב-RTL: מופיע מימין
    root.Children.Add(foot);
    root.Children.Add(topBar);
    root.Children.Add(side);
    root.Children.Add(_host);
    Content = root;

    Select(Cfg.TargetSids.Count == 0 ? 1 : 0);
    SetStatus(null);
    Closing += (_, e) =>
    {
      if (_busy) { e.Cancel = true; Dialogs.Say("פעולה עדיין מתבצעת. המתן שתסתיים ואז סגור את החלון."); return; }
      if (_dirty && !Dialogs.Say("יש שינויים שלא הוחלו. לצאת בלי להחיל?", yesNo: true, warn: true)) e.Cancel = true;
    };
  }

  void Select(int k)
  {
    _sel = k;
    _sub = 0;
    foreach (var p in _paints) p();
    Refresh();
  }

  internal void Refresh()
  {
    var grp = _groups[_sel];
    if (_sub < 0 || _sub >= grp.Subs.Length) _sub = 0;
    var p = grp.Subs[_sub];
    _glyph = p.Glyph;
    UIElement body;
    try { body = p.Build(); }
    catch (Exception ex) { body = Para("שגיאה בטעינת הדף: " + ex.Message, Warn); Log.Write("Page: " + ex); }

    UIElement content = body;
    if (grp.Subs.Length > 1)
    {
      var stack = new StackPanel();
      stack.Children.Add(Dialogs.Segment(grp.Subs.Select(s => s.Title).ToArray(), _sub, k => { _sub = k; Refresh(); }));
      if (body is FrameworkElement fb) fb.Margin = new Thickness(0, 12, 0, 0);
      stack.Children.Add(body);
      content = stack;
    }
    double off = (_host.Content as ScrollViewer)?.VerticalOffset ?? 0;
    var sv = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    if (content is FrameworkElement fe) fe.Margin = new Thickness(28, 22, 28, 22);
    _host.Content = sv;
    if (off > 0) sv.Loaded += (_, _) => sv.ScrollToVerticalOffset(off);
  }

  internal void MarkDirty() { _dirty = true; SetStatus(null); }

  internal void SetStatus(string? text)
  {
    if (_undo != null) _undo.Visibility = _dirty && !_busy ? Visibility.Visible : Visibility.Collapsed;
    if (text != null) { _status.Text = text; _status.Foreground = Muted; return; }
    var targets = Cfg.TargetSids.Select(s => UsersList.FirstOrDefault(u => u.Sid == s)?.Name ?? s);
    _status.Text = (_dirty ? "● יש שינויים שלא הוחלו – לחץ \"החל שינויים\".   " : "") +
      (Cfg.TargetSids.Count == 0 ? "לא נבחר חשבון יעד" : "חשבונות יעד: " + string.Join(", ", targets));
    _status.Foreground = _dirty ? Warn : Muted;
  }

  // ===================== עזרי ממשק (כמו ב-HGEC) =====================

  /// <summary>כותרת הדף עם סמל בתוך ריבוע מעוגל</summary>
  internal UIElement H1(string t)
  {
    var h = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
    h.Children.Add(Theme.Badge(_glyph));
    h.Children.Add(new TextBlock { Text = t, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center });
    return h;
  }

  internal static UIElement H2(string t, string? glyph = null)
  {
    var tb = new TextBlock { Text = t, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center };
    if (glyph == null) { tb.Margin = new Thickness(0, 0, 0, 8); return tb; }
    var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
    var g = Theme.Glyph(glyph, 16, Theme.Accent); g.Margin = new Thickness(0, 0, 8, 0);
    sp.Children.Add(g); sp.Children.Add(tb);
    return sp;
  }

  internal static TextBlock Para(string t, Brush? color = null, double size = 14) =>
    new() { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = color ?? Ink, FontSize = size, Margin = new Thickness(0, 0, 0, 8), LineHeight = size * 1.45 };
  internal static TextBlock Small(string t, Brush? color = null) => Para(t, color ?? Muted, 12.5);

  internal static Border Card(params UIElement[] children)
  {
    var sp = new StackPanel();
    foreach (var c in children) sp.Children.Add(c);
    return new Border
    {
      Child = sp, Background = Brushes.White, CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12, 16, 12),
      Margin = new Thickness(0, 0, 0, 12), BorderBrush = new SolidColorBrush(Color.FromRgb(230, 235, 242)), BorderThickness = new Thickness(1),
      Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.05, Color = Color.FromRgb(30, 41, 59) },
    };
  }

  /// <summary>כפתור: primary = כחול מלא; אחרת – הסגנון העדין של HGEC (רקע תכלת, מסגרת דקה)</summary>
  internal static Button Btn(string text, Action onClick, bool primary = false, string? glyph = null, string? tip = null)
  {
    glyph ??= text.Contains("הוסף") || text.Contains("התר") ? "" : text.Contains("הסר") ? "" : text.Contains("סרוק") || text.Contains("חפש") ? "" : text.Contains("רענן") ? "" : null;
    Button b;
    if (primary)
    {
      b = new Button { Content = glyph == null ? text : Theme.IconText(glyph, text), HorizontalAlignment = HorizontalAlignment.Left };
      b.Click += (_, _) => onClick();
    }
    else b = Soft(text, glyph, onClick);
    b.Margin = new Thickness(0, 4, 8, 4);
    tip ??= Tips.Button(text);
    if (tip != null) Theme.Tipped(b, tip);
    return b;
  }

  internal static Button Soft(string text, string? glyph, Action onClick)
  {
    var fg = Color.FromRgb(52, 90, 158);
    var b = new Button { Style = Theme.Soft(typeof(Button)), HorizontalAlignment = HorizontalAlignment.Left };
    Theme.Tint(b, Color.FromRgb(238, 243, 252), fg, Color.FromRgb(206, 220, 242));
    b.Content = glyph == null ? new TextBlock { Text = text, Foreground = new SolidColorBrush(fg) } : Theme.IconText(glyph, text, new SolidColorBrush(fg));
    b.Click += (_, _) => onClick();
    return b;
  }

  internal static StackPanel Row(params UIElement[] items)
  {
    var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
    foreach (var i in items) sp.Children.Add(i);
    return sp;
  }

  /// <summary>מתג הפעלה/כיבוי (CheckBox בסגנון מתג של HGEC)</summary>
  internal CheckBox Check(string text, bool isChecked, Action<bool> onChange, bool enabled = true, bool dirty = true, string? tip = null)
  {
    var cb = new CheckBox
    {
      Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 700 },
      IsChecked = isChecked, IsEnabled = enabled, Margin = new Thickness(0, 6, 0, 2), Opacity = enabled ? 1 : 0.55,
    };
    cb.Checked += (_, _) => { onChange(true); if (dirty) MarkDirty(); };
    cb.Unchecked += (_, _) => { onChange(false); if (dirty) MarkDirty(); };
    if (tip != null) Theme.Tipped(cb, tip);
    return cb;
  }

  /// <summary>מתג. ההסבר מופיע בבועה (tip + desc), ומתחתיו רק אזהרה אם יש</summary>
  internal UIElement Toggle(string text, string? desc, bool isChecked, Action<bool> onChange, bool enabled = true, bool dirty = true, string? warn = null, string? tip = null)
  {
    var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
    var bubble = string.Join("\n\n", new[] { tip, desc }.Where(x => !string.IsNullOrWhiteSpace(x)));
    sp.Children.Add(Check(text, isChecked, onChange, enabled, dirty, bubble.Length > 0 ? bubble : null));
    if (warn != null) { var w = Small("⚠ " + warn, Warn); w.Margin = new Thickness(52, 0, 0, 2); sp.Children.Add(w); }
    return sp;
  }

  internal static TextBox Code(string text) => new()
  {
    Text = text, IsReadOnly = true, FlowDirection = FlowDirection.LeftToRight, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 2, 0, 8),
  };

  /// <summary>
  /// מריץ פעולה ארוכה ברקע ומציג סטטוס. בזמן הפעולה כל החלון נעול (חוץ מ"עצור"), כדי שלא ישנו הגדרות באמצע.
  /// מחזיר true רק אם הפעולה רצה עד הסוף בלי שגיאה. false = לא רצה (פעולה אחרת כבר רצה) או נכשלה.
  /// showError = false: השגיאה לא מוצגת כאן (הקורא מציג הודעה משלו לפי _lastError).
  /// </summary>
  internal async Task<bool> Busy(string what, Func<Task> work, Action? cancel = null, bool showError = true)
  {
    if (_busy) { Dialogs.Say("פעולה אחרת עדיין רצה."); return false; }
    _busy = true; _apply.IsEnabled = false;
    _lastError = "";
    _host.IsEnabled = false; _side.IsEnabled = false; _undo.IsEnabled = false;
    _cancel = cancel;
    if (cancel != null) { _stop.IsEnabled = true; _stop.Visibility = Visibility.Visible; }
    SetStatus("⏳ " + what);
    System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
    bool ok = false;
    try { await work(); ok = true; }
    catch (Exception ex)
    {
      Log.Write(what + ": " + ex);
      _lastError = ex.Message;
      if (showError) Dialogs.Say("שגיאה: " + ex.Message, warn: true);
    }
    finally
    {
      System.Windows.Input.Mouse.OverrideCursor = null; _busy = false; _apply.IsEnabled = true; _cancel = null; _stop.Visibility = Visibility.Collapsed;
      _host.IsEnabled = true; _side.IsEnabled = true; _undo.IsEnabled = true;
      SetStatus(null);
    }
    return ok;
  }

  internal static bool Confirm(string text) => Dialogs.Say(text, yesNo: true, warn: true);
  internal static void Say(string text) => Dialogs.Say(text);

  /// <summary>שומר מיד דגלים של פעולות מיידיות, בלי להחיל את שאר השינויים שבהמתנה</summary>
  internal void SaveImmediateFlags(Action<Config> set)
  {
    var saved = Config.Load();
    set(saved);
    set(Cfg);
    saved.Save();
  }

  // ===================== החלה =====================

  /// <summary>מחיל את כל ההגדרות. silent = בלי שאלות אישור (בשביל "ביטול הכל", שכבר שאל הכל מראש)</summary>
  async Task ApplyAll(bool silent = false)
  {
    if (_busy) { Say("פעולה אחרת עדיין רצה. המתן שתסתיים ואז נסה שוב."); return; }
    if (!silent && Cfg.TargetSids.Count == 0 && (Cfg.Policies.Any(id => PolicyCatalog.All.FirstOrDefault(p => p.Id == id)?.UserScoped == true) || Cfg.WatchdogEnabled || Cfg.DenyTools.Count > 0))
      if (!Confirm("לא נבחר חשבון יעד: חסימות המשתמש, הוואצ'דוג והכלים החסומים לא יחולו על אף אחד. להמשיך?")) return;
    var adminTargets = UsersList.Where(u => u.IsAdmin && Cfg.TargetSids.Contains(u.Sid)).Select(u => u.Name).ToList();
    if (!silent && adminTargets.Count > 0 && !_adminWarned)
    {
      bool meToo = Cfg.TargetSids.Contains(Users.CurrentSid());
      if (!Confirm($"חשבונות מנהל מסומנים כחשבון יעד: {string.Join(", ", adminTargets)}" + (meToo ? "\n(כולל החשבון שאתה מחובר אליו עכשיו)" : "") +
        $"\n\nהחסימות יחולו עליהם. התוכנה עצמה תישאר פתוחה תמיד מ-{Install.Dir} (קיצור דרך בתפריט התחל ובשולחן העבודה), כך שתמיד אפשר לחזור ול\"ביטול הכל\".\n\nלהמשיך?")) return;
      _adminWarned = true;
    }
    var machineWide = PolicyCatalog.All.Where(p => p.MachineScoped && Cfg.Policies.Contains(p.Id)).Select(p => p.Title).ToList();
    if (!silent && machineWide.Count > 0 && !_machineWarned)
    {
      if (!Confirm("שים לב: ההגדרות הבאות חלות על כל המחשב – גם על החשבון שלך כמנהל ועל כל חשבון אחר:\n\n" +
        string.Join("\n", machineWide.Select(t => "• " + t)) + "\n\nלהמשיך?")) return;
      _machineWarned = true;
    }
    if (!Install.IsRunningInstalled() && Cfg.TargetSids.Contains(Users.CurrentSid()))
    { Say($"החשבון שלך מסומן כחשבון יעד, אבל התוכנה לא רצה מתיקיית ההתקנה ({Install.Exe}). סגור ופתח אותה משם, ואז החל שוב."); return; }
    if (!silent && Cfg.SelfMode == 2 && Config.Load().SelfMode != 2)
    {
      bool meTarget = Cfg.TargetSids.Contains(Users.CurrentSid());
      bool otherAdmin = UsersList.Any(u => u.IsAdmin && !Cfg.TargetSids.Contains(u.Sid));
      if (!Confirm("בחרת ש-AAA תהיה מחוץ לרשימה הלבנה של חשבונות היעד: בחשבונות האלה אי אפשר יהיה לפתוח אותה." +
        (meTarget ? "\n\n⚠ זה כולל את החשבון שאתה מחובר אליו עכשיו – אחרי ההחלה לא תוכל לפתוח את AAA מכאן." : "") +
        (otherAdmin ? "\n\nניהול – רק מחשבון מנהל שאינו חשבון יעד." : "\n\n⚠ אין במחשב חשבון מנהל אחר שאינו חשבון יעד. הדרך היחידה לבטל אחר כך תהיה איפוס המחשב.") +
        "\n\nלהמשיך?")) return;
      if ((meTarget || !otherAdmin) && !Confirm("בטוח? זו נעילה שקשה מאוד לבטל.")) return;
    }
    if (!silent && Cfg.AppLockerEnabled && !Cfg.AppLockerAuditOnly && !Cfg.AllowProgramFiles && Cfg.Allowed.Count == 0)
      if (!Confirm("AppLocker במצב אכיפה בלי שום תוכנה מורשית: משתמש היעד יוכל להריץ רק את Windows עצמו. להמשיך?")) return;

    var msgs = new List<string>();
    // AppLocker יכול להיכשל בלי לזרוק שגיאה – זוכרים את זה כדי לא להציג "הוחלו" בטעות
    bool appLockerFailed = false;
    bool ok = await Busy("מחיל שינויים…", () => Task.Run(() =>
    {
      msgs.AddRange(PolicyEngine.Apply(Cfg, UsersList));
      if (Cfg.AllowProgramFiles && (Cfg.AppLockerEnabled || Cfg.WatchdogEnabled))
      {
        Dispatcher.Invoke(() => SetStatus("⏳ סורק תיקיות ב-Program Files שמשתמש רגיל יכול לכתוב אליהן…"));
        Cfg.PfWritable = ProgramFilesScan.FindWritable(Cfg.TargetSids);
        if (Cfg.PfWritable.Count > 0) msgs.Add($"נמצאו {Cfg.PfWritable.Count} תיקיות פתוחות לכתיבה ב-Program Files – הן הוחרגו מההיתר.");
      }
      if (Cfg.AppLockerEnabled) { var al = AppLocker.Apply(Cfg); msgs.Add(al.msg); if (!al.ok) appLockerFailed = true; }
      else if (Cfg.AppLockerApplied) { var al = AppLocker.Clear(Cfg); msgs.Add(al.msg); if (!al.ok) appLockerFailed = true; }
      Cfg.Save();
      if (Cfg.WatchdogEnabled || Cfg.UsbOneAtATime) msgs.Add(Watchdog.Install());
      else if (Watchdog.IsInstalled()) msgs.Add(Watchdog.Uninstall());
      msgs.Add(Agent.Sync(Cfg));
      Cfg.Save();
    }), showError: false);
    var details = string.Join("\n", msgs.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => "• " + m));
    if (!ok)
    {
      // נכשל באמצע: לא מסמנים "הוחל" – השינויים נשארים מסומנים כ"לא הוחלו" כדי שאפשר יהיה ללחוץ שוב
      try { Cfg.Save(); } catch (Exception ex) { Log.Write("Save after failed apply: " + ex.Message); }
      _dirty = true;
      SetStatus(null);
      Refresh();
      Dialogs.Say("ההחלה נכשלה באמצע – חלק מהשינויים לא בוצעו. לחץ שוב \"החל שינויים\"." +
        (_lastError.Length > 0 ? "\n\nהשגיאה: " + _lastError : "") +
        (details.Length > 0 ? "\n\nמה שכבר בוצע:\n" + details : ""), warn: true);
      return;
    }
    if (appLockerFailed)
    {
      // השאר הוחל, אבל AppLocker לא – הכפתור "החל שינויים" נשאר מסומן כדי שאפשר יהיה לנסות שוב
      _dirty = true;
      SetStatus(null);
      Refresh();
      Dialogs.Say("חלק מהשינויים לא הוחלו: AppLocker נכשל. לחץ שוב \"החל שינויים\".\n\n" + details, warn: true);
      return;
    }
    _dirty = false;
    SetStatus(null);
    Refresh();
    Say("השינויים הוחלו.\n\n" + details);
  }
}
