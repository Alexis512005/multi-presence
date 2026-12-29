using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace MultiPresence;

/// <summary>
/// Jeux de la section « others » : reconnus à leur programme, affichés avec leur nom, leur image, un texte et le chrono.
/// Une seule liste des programmes en cours sert à tous.
/// </summary>
public sealed class OtherGames : IGame
{
    sealed record Entry(string Key, OtherGameConfig Cfg, Regex Pattern);

    readonly HashSet<string> _open = new();
    // Jeux dont les fichiers donnent des détails, par identifiant
    readonly Dictionary<string, IGameDetails> _details = new()
    {
        ["sniperElite4"] = new SniperElite4(),
        ["jediFallenOrder"] = new JediSaves("JediFallenOrder"),
        ["jediSurvivor"] = new JediSaves("JediSurvivor"),
        ["galacticRacer"] = new GalacticRacer(),
        ["x4Foundations"] = new X4Saves(),
    };
    Config _cfg = new();
    List<Entry> _entries = new();
    Entry? _current;
    DateTime? _started;
    DateTime _next;

    public void Configure(Config cfg)
    {
        _cfg = cfg;
        _entries = cfg.Others.Where(o => o.Value is { Enabled: true } && Pattern(o.Value.Process) != null)
            .Select(o => new Entry(o.Key, o.Value, Pattern(o.Value.Process)!)).ToList();
        foreach (var e in _entries)
            if (string.IsNullOrWhiteSpace(e.Cfg.Name)) e.Cfg.Name = e.Key;
        _next = DateTime.MinValue;
    }

    /// <summary>« jeu.exe, jeu_dx* » : plusieurs programmes séparés par des virgules, * remplace n'importe quoi.</summary>
    public static Regex? Pattern(string? process)
    {
        var names = (process ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n)
            .Where(n => n.Trim('*').Length > 0)   // « * » seul reconnaîtrait tous les programmes
            .Select(n => Regex.Escape(n).Replace("\\*", ".*")).ToList();
        return names.Count == 0 ? null : new Regex($"^(?:{string.Join('|', names)})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public GameView Tick(DateTime now)
    {
        if (now >= _next) { _next = now.AddSeconds(3); Scan(); }
        if (_current is not { } g) return new GameView(false, null, null, "");

        var details = _details.GetValueOrDefault(g.Key)?.Read(_started, now);
        if (details is { Menu: true })
            return new GameView(true, _started, _cfg.ShowInMenus ? Build(g.Cfg, _cfg, details, _started) : null, g.Cfg.Name + " : dans les menus");
        return new GameView(true, _started, Build(g.Cfg, _cfg, details, _started), g.Cfg.Name + " : en jeu");
    }

    public static Presence Build(OtherGameConfig game, Config cfg, GameDetails? details, DateTime? started)
    {
        string text = string.IsNullOrWhiteSpace(game.Text) ? "En jeu" : game.Text.Trim();
        var p = Presence.Menus(cfg, game, details?.Since ?? started, details?.Line1 ?? text);
        p.State = details?.Line2;
        return p;
    }

    void Scan()
    {
        var found = new Dictionary<Entry, DateTime?>();
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                var e = _entries.FirstOrDefault(x => x.Pattern.IsMatch(p.ProcessName));
                if (e == null) continue;
                DateTime? start = null;
                try { start = p.StartTime.ToUniversalTime(); } catch { /* accès refusé : pas de chrono */ }
                // Lanceur et jeu ouverts ensemble : le chrono part du premier
                found[e] = found.TryGetValue(e, out var other) && (start == null || other < start) ? other : start;
            }

        foreach (var e in found.Keys.Where(e => _open.Add(e.Key))) AppLog.Write($"{e.Cfg.Name} lancé");
        foreach (var key in _open.Where(k => found.Keys.All(e => e.Key != k)).ToList())
        {
            _open.Remove(key);
            AppLog.Write($"{_entries.FirstOrDefault(e => e.Key == key)?.Cfg.Name ?? key} fermé");
        }

        var latest = found.OrderByDescending(f => f.Value ?? DateTime.MinValue).FirstOrDefault();
        _current = latest.Key;
        _started = latest.Key == null ? null : latest.Value;
    }

    public void Dispose() { }
}

/// <summary>
/// Sniper Elite 4 : chaque sauvegarde de mission (slotN.sav) commence par le nom interne de la carte.
/// Seules les sauvegardes écrites depuis le lancement du jeu comptent.
/// </summary>
public sealed class SniperElite4 : IGameDetails
{
    static readonly string[] Missions =
    {
        "Île de San Celini", "Village de Bitanti", "Viaduc de Regilino", "Chantier naval de Lorino",
        "Monastère d'Abrunza", "Base de Magazzeno", "Manoir de Giovi Fiorini", "Forteresse d'Allagra",
    };

    readonly string _root;
    string? _mission;
    DateTime? _session;
    DateTime _next;

    public SniperElite4(string? root = null) => _root = root
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SniperElite4", "PC_ProfileSaves");

    public GameDetails? Read(DateTime? gameStart, DateTime now) => Mission(gameStart, now) is { } m ? new GameDetails("🎯 " + m) : null;

    public string? Mission(DateTime? gameStart, DateTime now)
    {
        if (gameStart != _session) { _session = gameStart; _mission = null; _next = DateTime.MinValue; }
        if (gameStart is not { } start || now < _next) return _mission;
        _next = now.AddSeconds(10);
        try
        {
            if (!Directory.Exists(_root)) return _mission;
            foreach (var f in new DirectoryInfo(_root).EnumerateFiles("slot*.sav", SearchOption.AllDirectories)
                .Where(f => f.LastWriteTimeUtc >= start).OrderByDescending(f => f.LastWriteTimeUtc))
            {
                var head = new byte[1024];
                using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                int n = fs.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
                if (Name(Encoding.Latin1.GetString(head, 0, n)) is not { } name) continue;   // profil, pas une mission
                _mission = name;
                break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return _mission;
    }

    /// <summary>« M03_Viaduct.pc_entdata_5 » → « Viaduc de Regilino ». null = pas de mission connue.</summary>
    public static string? Name(string head)
    {
        var m = Regex.Match(head, @"(\w+)\.pc_entdata");
        if (!m.Success) return null;
        string map = m.Groups[1].Value;
        if (map.StartsWith("KillHitler", StringComparison.OrdinalIgnoreCase)) return "Target Führer";
        return Regex.Match(map, "^M0([1-8])_") is { Success: true } n ? Missions[n.Groups[1].Value[0] - '1'] : null;
    }
}
