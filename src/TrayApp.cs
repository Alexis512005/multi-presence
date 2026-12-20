using System.Diagnostics;
using Microsoft.Win32;

namespace MultiPresence;

/// <summary>Icône dans la zone de notification, avec l'état et le menu.</summary>
sealed class TrayApp : ApplicationContext
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunName = "Multi Presence";

    readonly PresenceService _svc;
    readonly string _cfgPath, _logPath;
    readonly NotifyIcon _tray;
    readonly ToolStripMenuItem _discord, _game, _presence, _autostart;
    readonly System.Windows.Forms.Timer _ui;
    readonly FileSystemWatcher? _watcher;
    long _reloadAtTicks;
    string? _lastWarning;
    bool _closed;

    public TrayApp(PresenceService svc, string cfgPath, string logPath, bool needsAppId)
    {
        _svc = svc;
        _cfgPath = cfgPath;
        _logPath = logPath;

        _discord = Info();
        _game = Info();
        _presence = Info();
        _autostart = Item("Lancer avec Windows", (_, _) => ToggleAutoStart());
        _autostart.Checked = AutoStartEnabled();

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(new ToolStripItem[]
        {
            _discord, _game, _presence,
            new ToolStripSeparator(),
            Item("Aperçu sans le jeu (1 min)", (_, _) => _svc.RequestDemo()),
            Item("Ouvrir les réglages (config.json)", (_, _) => OpenInNotepad(_cfgPath)),
            Item("Ouvrir le journal", (_, _) => OpenInNotepad(_logPath)),
            Item("Ouvrir le dossier", (_, _) => Shell(Path.GetDirectoryName(_cfgPath)!)),
            new ToolStripSeparator(),
            _autostart,
            Item("Quitter", (_, _) => Quit()),
        });

        _tray = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "Multi Presence",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => OpenInNotepad(_cfgPath);

        // Les réglages s'appliquent dès que config.json est enregistré
        try
        {
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(_cfgPath)!, Path.GetFileName(_cfgPath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true,
            };
            FileSystemEventHandler onChange = (_, _) => Interlocked.Exchange(ref _reloadAtTicks, DateTime.UtcNow.AddMilliseconds(600).Ticks);
            _watcher.Changed += onChange;
            _watcher.Created += onChange;
            _watcher.Renamed += (s, e) => onChange(s, e);
        }
        catch (Exception e) { AppLog.Write("Surveillance de config.json impossible : " + e.Message); }

        _ui = new System.Windows.Forms.Timer { Interval = 500 };
        _ui.Tick += (_, _) => RefreshUi();
        _ui.Start();
        RefreshUi();

        if (needsAppId)
            _tray.ShowBalloonTip(15000, "Multi Presence",
                "Colle l'Application ID de ton appli Discord dans config.json (double-clic sur cette icône). Tout est expliqué dans le README.",
                ToolTipIcon.Info);

        Application.ApplicationExit += (_, _) => Shutdown();
    }

    void RefreshUi()
    {
        long reloadAt = Interlocked.Read(ref _reloadAtTicks);
        if (reloadAt != 0 && DateTime.UtcNow.Ticks >= reloadAt)
        {
            Interlocked.Exchange(ref _reloadAtTicks, 0);
            var cfg = Config.TryRead(_cfgPath, out var error);
            if (cfg != null) _svc.RequestConfig(cfg);
            else
            {
                AppLog.Write($"⚠️ config.json contient une erreur, réglages précédents conservés : {error}");
                _tray.ShowBalloonTip(10000, "config.json contient une erreur", (error ?? "") + "\nLes réglages précédents restent actifs.", ToolTipIcon.Warning);
            }
        }

        _discord.Text = _svc.DiscordStatus;
        _game.Text = _svc.GameStatus;
        _presence.Text = "Présence : " + Short(_svc.PresenceText, 90);

        var tip = $"Multi Presence\n{_svc.DiscordStatus}\n{_svc.GameStatus}";
        tip = Short(tip, 127);
        if (_tray.Text != tip) _tray.Text = tip;

        var warning = _svc.Warning;
        if (warning != null && warning != _lastWarning)
            _tray.ShowBalloonTip(10000, "Multi Presence", warning, ToolTipIcon.Warning);
        _lastWarning = warning;
    }

    static string Short(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    static ToolStripMenuItem Info() => new("…") { Enabled = false };

    static ToolStripMenuItem Item(string text, EventHandler onClick)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += onClick;
        return item;
    }

    static Icon LoadIcon()
    {
        try
        {
            using var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("tray.png");
            if (stream != null)
            {
                using var bmp = new Bitmap(stream);
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
        catch { }
        return (Icon)SystemIcons.Application.Clone();
    }

    static void OpenInNotepad(string path)
    {
        try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true }); }
        catch (Exception e) { AppLog.Write($"Ouverture de {path} impossible : {e.Message}"); }
    }

    static void Shell(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) { AppLog.Write($"Ouverture de {path} impossible : {e.Message}"); }
    }

    public static string RunCommand => $"\"{Environment.ProcessPath}\"";

    static bool AutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunName) is string v && v.Equals(RunCommand, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    void ToggleAutoStart()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (AutoStartEnabled()) key.DeleteValue(RunName, false);
            else key.SetValue(RunName, RunCommand);
        }
        catch (Exception e) { AppLog.Write("Lancement avec Windows : " + e.Message); }
        _autostart.Checked = AutoStartEnabled();
        AppLog.Write(_autostart.Checked ? "Lancement avec Windows activé" : "Lancement avec Windows désactivé");
    }

    void Quit()
    {
        Shutdown();
        ExitThread();
    }

    void Shutdown()
    {
        if (_closed) return;
        _closed = true;
        _ui.Stop();
        _watcher?.Dispose();
        _tray.Visible = false;
        _svc.Dispose();
        AppLog.Write("Arrêt");
    }
}
