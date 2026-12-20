using System.Diagnostics;

namespace MultiPresence;

/// <summary>Ce qu'un jeu veut afficher à un instant donné.</summary>
/// <param name="Open">Le jeu tourne.</param>
/// <param name="Started">Heure de lancement (UTC) : si plusieurs jeux tournent, le dernier lancé est affiché.</param>
/// <param name="Presence">null = rien à afficher.</param>
/// <param name="Status">État pour le menu de l'icône.</param>
/// <param name="Warning">Problème à signaler par une bulle.</param>
public sealed record GameView(bool Open, DateTime? Started, Presence? Presence, string Status, string? Warning = null);

public interface IGame : IDisposable
{
    /// <summary>Appelé au démarrage et à chaque modification de config.json.</summary>
    void Configure(Config cfg);
    GameView Tick(DateTime now);
}

/// <summary>Surveille le processus d'un jeu (toutes les 3 s).</summary>
public sealed class ProcessWatcher
{
    readonly string _label;
    string _name = "";
    DateTime _next;

    public bool Running { get; private set; }
    public DateTime? Started { get; private set; }

    public ProcessWatcher(string label) => _label = label;

    public void SetName(string? name)
    {
        name = (name ?? "").Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (name == _name) return;
        _name = name;
        _next = DateTime.MinValue;
    }

    public void Check(DateTime now)
    {
        if (now < _next) return;
        _next = now.AddSeconds(3);

        bool running = false;
        DateTime? start = null;
        if (_name.Length > 0)
        {
            var procs = Process.GetProcessesByName(_name);
            running = procs.Length > 0;
            if (running)
            {
                try { start = procs[0].StartTime.ToUniversalTime(); } catch { /* accès refusé : pas de chrono */ }
            }
            foreach (var p in procs) p.Dispose();
        }
        if (running != Running) AppLog.Write(running ? $"{_label} lancé" : $"{_label} fermé");
        Running = running;
        Started = start;
    }
}
