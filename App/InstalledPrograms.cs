using Microsoft.Win32;

namespace AAA;

/// <summary>תוכנה רגילה שמותקנת במחשב (מתוך "הוספה/הסרה של תוכניות")</summary>
public record InstalledApp(string Key, string Name, string Publisher, string Version, string Location, string Icon,
  string Uninstall, string Quiet, string Owner, int Risk, string RiskWhy)
{
  /// <summary>תיקיית ההתקנה (מ-InstallLocation או מהסמל / קובץ ההסרה)</summary>
  public string Dir
  {
    get
    {
      if (!string.IsNullOrWhiteSpace(Location) && Directory.Exists(Location.Trim('"'))) return Location.Trim('"').TrimEnd('\\');
      foreach (var c in new[] { Icon, Uninstall })
      {
        if (string.IsNullOrWhiteSpace(c) || c.Contains("msiexec", StringComparison.OrdinalIgnoreCase)) continue;
        var d = Path.GetDirectoryName(AppProfiles.CleanExePath(c));
        if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) return d.TrimEnd('\\');
      }
      return "";
    }
  }
}

static class InstalledPrograms
{
  /// <summary>תוכנות בעייתיות: 2 = חובה להסיר, 1 = מומלץ להסיר</summary>
  static readonly (string[] words, int risk, string why)[] Risky =
  {
    (new[] { "Google Chrome", "Mozilla Firefox", "Opera", "Brave", "Vivaldi", "Yandex", "Tor Browser", "Chromium", "Waterfox", "Pale Moon", "Maxthon" }, 2, "דפדפן – גישה לאינטרנט בלי סינון של המחשב"),
    (new[] { "AnyDesk", "TeamViewer", "RustDesk", "UltraViewer", "Chrome Remote Desktop", "Splashtop", "RealVNC", "TightVNC", "UltraVNC", "Parsec", "Ammyy" }, 2, "שליטה מרחוק – אדם מבחוץ יכול לבטל את החסימות"),
    (new[] { "VPN", "ProtonVPN", "NordVPN", "ExpressVPN", "Surfshark", "Psiphon", "Hotspot Shield", "Windscribe", "Ultrasurf", "Hola", "TunnelBear", "Cloudflare WARP", "Tor" }, 2, "עוקף סינון אינטרנט"),
    (new[] { "VirtualBox", "VMware", "BlueStacks", "Nox", "LDPlayer", "MEmu" }, 2, "מחשב וירטואלי / אמולטור – מערכת שלמה בלי חסימות"),
    (new[] { "uTorrent", "BitTorrent", "qBittorrent", "Deluge", "Vuze", "eMule", "Transmission" }, 2, "הורדת קבצים מהרשת"),
    (new[] { "WhatsApp", "Telegram", "Discord", "Zoom", "Skype", "Signal", "Viber", "Slack" }, 1, "צ'אט ותוכן מהרשת"),
    (new[] { "VLC", "PotPlayer", "KMPlayer", "GOM Player", "MPC-HC", "Spotify", "iTunes", "Winamp", "MediaMonkey" }, 1, "נגן וידאו / מוזיקה"),
    (new[] { "Steam", "Epic Games", "Battle.net", "Ubisoft Connect", "EA app", "Origin", "Roblox", "Minecraft" }, 1, "משחקים"),
    (new[] { "Internet Download Manager", "JDownloader", "Free Download Manager", "4K Video Downloader", "yt-dlp" }, 1, "הורדת תוכן מהרשת"),
    (new[] { "Python", "Node.js", "PowerShell 7", "Git", "AutoHotkey", "Visual Studio Code" }, 1, "כלי תכנות / סקריפטים – אפשר להריץ דרכם כל דבר"),
  };

  static (int, string) RiskOf(string name)
  {
    foreach (var (words, risk, why) in Risky)
      if (words.Any(w => System.Text.RegularExpressions.Regex.IsMatch(name, @"(?<![\p{L}\d])" + System.Text.RegularExpressions.Regex.Escape(w) + @"(?![\p{L}\d])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase))) return (risk, why);
    return (0, "");
  }

  public static List<InstalledApp> Scan(IEnumerable<LocalUser> users)
  {
    var list = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);
    void Read(RegistryKey root, string tag, string owner)
    {
      try
      {
        using var un = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
        if (un == null) return;
        foreach (var sub in un.GetSubKeyNames())
        {
          try
          {
            using var k = un.OpenSubKey(sub);
            if (k == null) continue;
            var name = (k.GetValue("DisplayName") as string ?? "").Trim();
            if (name.Length == 0) continue;
            if (k.GetValue("SystemComponent") is int sc && sc == 1) continue;
            if (k.GetValue("ParentKeyName") != null || k.GetValue("ReleaseType") is string) continue;
            var unst = k.GetValue("UninstallString") as string ?? "";
            if (unst.Length == 0) continue;
            if (name.StartsWith("AAA", StringComparison.Ordinal)) continue;
            var (risk, why) = RiskOf(name);
            var app = new InstalledApp(tag + "|" + sub, name, k.GetValue("Publisher") as string ?? "", k.GetValue("DisplayVersion") as string ?? "",
              k.GetValue("InstallLocation") as string ?? "", k.GetValue("DisplayIcon") as string ?? "", unst,
              k.GetValue("QuietUninstallString") as string ?? "", owner, risk, why);
            list.TryAdd(name + "|" + owner, app);
          }
          catch { }
        }
      }
      catch { }
    }
    using (var h64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) Read(h64, "HKLM64", "");
    using (var h32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32)) Read(h32, "HKLM32", "");
    foreach (var u in users.Where(u => u.HasProfile))
    {
      try
      {
        using var hive = UserHive.Open(u.Sid, u.ProfilePath);
        if (hive != null) Read(hive.Root, u.Sid, u.Name);
      }
      catch { }
    }
    return list.Values.OrderByDescending(a => a.Risk).ThenBy(a => a.Name).ToList();
  }

  /// <summary>הסרה: מסיר שקט אם יש (MSI: msiexec /x /qn), אחרת אשף ההסרה של התוכנה עצמה</summary>
  public static Shell.Result Remove(InstalledApp a)
  {
    Log.Write("Uninstall program: " + a.Name);
    var guid = System.Text.RegularExpressions.Regex.Match(a.Uninstall, @"\{[0-9A-Fa-f\-]{36}\}");
    bool msi = a.Uninstall.Contains("msiexec", StringComparison.OrdinalIgnoreCase) && guid.Success;
    // החשבון הנוכחי הוא חשבון יעד: cmd / msiexec עלולים להיות חסומים לו – הסרה שקטה של תוכנה שמותקנת לכל המחשב רצה דרך SYSTEM
    bool target = Shell.CurrentIsTarget();
    if (target && a.Owner.Length == 0 && (msi || a.Quiet.Length > 0))
      return RemoveAsSystem(msi ? null : a.Quiet, msi ? guid.Value : null);
    Shell.Result r;
    if (msi) r = Shell.Exe("msiexec.exe", $"/x {guid.Value} /qn /norestart", 1_800_000);
    else
    {
      var cmd = a.Quiet.Length > 0 ? a.Quiet : a.Uninstall;
      r = Shell.Exe("cmd.exe", "/c \"" + cmd + "\"", 1_800_000);
    }
    if (target && r.Exit != 0 && r.Exit != 3010 && r.Exit != 1605)
      return new Shell.Result(r.Exit, "ההסרה נכשלה – ייתכן שהחסימות של החשבון הזה (חשבון יעד) חוסמות את אשף ההסרה. הסר אותה מחשבון מנהל אחר, או אחרי ביטול זמני של החסימה.");
    return r;
  }

  /// <summary>הסרה שקטה כ-SYSTEM (החסימות לא חלות עליו). מחזיר את קוד היציאה של המסיר</summary>
  static Shell.Result RemoveAsSystem(string? quietCmd, string? msiGuid)
  {
    string Q(string s) => s.Replace("'", "''");
    var script = msiGuid != null
      ? $"$p = Start-Process -FilePath \"$env:SystemRoot\\System32\\msiexec.exe\" -ArgumentList '/x {Q(msiGuid)} /qn /norestart' -Wait -PassThru; 'EXIT=' + $p.ExitCode"
      : $"$p = Start-Process -FilePath \"$env:SystemRoot\\System32\\cmd.exe\" -ArgumentList '/c \"{Q(quietCmd!)}\"' -Wait -PassThru -WindowStyle Hidden; 'EXIT=' + $p.ExitCode";
    var r = Shell.PowerShellAsSystem(script, 1_800_000);
    var m = System.Text.RegularExpressions.Regex.Match(r.Output, @"EXIT=(-?\d+)");
    return m.Success ? new Shell.Result(int.Parse(m.Groups[1].Value), r.Output) : new Shell.Result(-1, Shell.Trunc(r.Output.Trim(), 300));
  }

  public static bool StillInstalled(InstalledApp a, IEnumerable<LocalUser> users) =>
    Scan(users).Any(x => x.Name == a.Name && x.Owner == a.Owner);
}
