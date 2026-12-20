namespace MultiPresence;

static class Program
{
    public static string Version => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    /// <summary>
    /// Options (pour les tests) : --config FICHIER, --port N (télémétrie F1 24), --dry-run (rien n'est envoyé à Discord,
    /// les présences sont écrites dans log.txt), --demo (aperçu sans le jeu dès le démarrage).
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        string? Arg(string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        string cfgPath = Path.GetFullPath(Arg("--config") ?? Path.Combine(AppContext.BaseDirectory, "config.json"));
        string logPath = Path.Combine(Path.GetDirectoryName(cfgPath)!, "log.txt");
        bool dryRun = args.Contains("--dry-run");

        using var single = new Mutex(true, dryRun ? $"Local\\MultiPresence-test-{Environment.ProcessId}" : "Local\\MultiPresence", out bool first);
        ApplicationConfiguration.Initialize();
        if (!first)
        {
            MessageBox.Show("Multi Presence tourne déjà : son icône est près de l'horloge (flèche ^ si elle est masquée).",
                "Multi Presence", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        AppLog.Init(logPath);
        AppLog.Write($"Multi Presence {Version} : démarrage" + (dryRun ? " (mode essai, rien n'est envoyé à Discord)" : ""));
        Application.ThreadException += (_, e) => AppLog.Write("Erreur : " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => AppLog.Write("Erreur fatale : " + e.ExceptionObject);

        if (!dryRun)
        {
            bool replaced = OldVersion.Close(() => MessageBox.Show(
                "L'ancienne appli « F1 24 Rich Presence » tourne encore.\n\nLa fermer et utiliser Multi Presence à la place ?",
                "Multi Presence", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
            if (!replaced) return;
            OldVersion.MoveAutoStart(TrayApp.RunKey, TrayApp.RunName, TrayApp.RunCommand);
        }

        // Version précédente mise de côté lors d'une mise à jour
        try { File.Delete(Path.ChangeExtension(Environment.ProcessPath!, ".old.exe")); } catch { /* encore utilisée */ }

        var cfg = Config.Load(cfgPath);
        var svc = new PresenceService(cfg, dryRun, int.TryParse(Arg("--port"), out int port) ? port : null);
        svc.Start();
        if (args.Contains("--demo")) svc.RequestDemo();

        Application.Run(new TrayApp(svc, cfgPath, logPath, needsAppId: !dryRun && string.IsNullOrWhiteSpace(cfg.DiscordAppId)));
    }
}
