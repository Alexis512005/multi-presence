namespace MultiPresence;

/// <summary>Détails facultatifs d'un jeu de la section « others ». null = rien à en dire pour l'instant.</summary>
public sealed record GameDetails(string Line1, string? Line2 = null)
{
    /// <summary>Le jeu est dans ses menus : rien n'est affiché si showInMenus est à false.</summary>
    public bool Menu { get; init; }
    /// <summary>Le chrono part de cet instant (UTC) au lieu du lancement du jeu : départ d'une course…</summary>
    public DateTime? Since { get; init; }
}

public interface IGameDetails
{
    GameDetails? Read(DateTime? gameStart, DateTime now);
}

/// <summary>
/// Star Wars Jedi: Fallen Order et Survivor : la sauvegarde (SaveGameNN.sav, format Unreal) donne la planète et le temps de jeu.
/// Son « PercentComplete » n'est pas utilisé : il change d'une planète à l'autre, ce n'est pas la progression de la partie.
/// Seules les sauvegardes écrites depuis le lancement du jeu comptent : avant, on ne sait pas quelle partie est jouée.
/// </summary>
public sealed class JediSaves : IGameDetails
{
    readonly string _dir;
    GameDetails? _details;
    DateTime? _session;
    DateTime _next, _readTime;
    static string? _unknownPlanet;

    public JediSaves(string folder, string? root = null) => _dir = Path.Combine(root
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "Respawn"), folder);

    public GameDetails? Read(DateTime? gameStart, DateTime now)
    {
        if (gameStart != _session) { _session = gameStart; _details = null; _next = _readTime = DateTime.MinValue; }
        if (gameStart is not { } start || now < _next) return _details;
        _next = now.AddSeconds(5);
        try
        {
            if (!Directory.Exists(_dir)) return _details;
            var latest = new DirectoryInfo(_dir).EnumerateFiles("SaveGame*.sav").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (latest == null || latest.LastWriteTimeUtc < start || latest.LastWriteTimeUtc == _readTime) return _details;
            byte[] data;
            using (var fs = new FileStream(latest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                data = new byte[fs.Length];
                fs.ReadExactly(data);
            }
            if (Parse(data) is not { } d) return _details;   // en cours d'écriture : on réessaie
            _details = d;
            _readTime = latest.LastWriteTimeUtc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return _details;
    }

    public static GameDetails? Parse(byte[] data)
    {
        var save = Gvas.TryRead(data);
        if (save == null) return null;
        // Fallen Order range ces informations telles quelles, Survivor dans un bloc à part
        var meta = Gvas.Get(save, "MetaData") as Dictionary<string, object?>
            ?? (Gvas.Get(save, "MetaDataRecord") is byte[] record ? Gvas.TryReadBlock(record) : null);
        if (meta == null) return null;

        string line1;
        if (Gvas.Get(meta, "PlanetRegion") is string { Length: > 0 } region)
            line1 = "📍 " + region.Replace(": ", " · ");   // déjà dans la langue du jeu : « Ilum: Cavernes de cristal »
        else
        {
            var at = Gvas.Get(save, "PlayerStartRecord") as Dictionary<string, object?>;
            var section = Gvas.Get(meta, "MapSection") as Dictionary<string, object?>;
            var keys = new[] { at == null ? null : Gvas.Get(at, "RootStreamingLevelDefinition") as string, at == null ? null : Gvas.Get(at, "PlanetName") as string,
                               section == null ? null : Gvas.Get(section, "WorldName") as string }.OfType<string>().ToList();
            string? planet = keys.Select(Planet).FirstOrDefault(p => p != null);
            if (planet == null && keys.Count > 0 && _unknownPlanet != keys[0])
                AppLog.Write($"Star Wars Jedi : planète inconnue ({_unknownPlanet = keys[0]})");
            line1 = planet == null ? "En jeu" : planet == Hyperspace ? "🌌 " + planet : "📍 " + planet;
        }

        var line2 = new List<string>();
        if (Gvas.Get(meta, "bMainStoryComplete") is true) line2.Add("Histoire terminée");
        else if (Gvas.Get(meta, "bIsNewGamePlus") is true) line2.Add("Nouvelle partie +");
        if (Gvas.Get(meta, "ElapsedPlayTimeInSeconds") is int s && s > 0)   // Survivor seulement
            line2.Add(s >= 3600 ? $"{s / 3600} h de jeu" : $"{Math.Max(1, s / 60)} min de jeu");
        return new GameDetails(line1, line2.Count == 0 ? null : string.Join(" · ", line2));
    }

    const string Hyperspace = "Dans l'hyperespace";

    /// <summary>Survivor n'enregistre que des noms internes : « CowboyWorld » est Koboh.</summary>
    public static string? Planet(string key)
    {
        bool Has(string x) => key.Contains(x, StringComparison.OrdinalIgnoreCase);
        return Has("Cowboy") || Has("COW_") ? "Koboh"
            : Has("HyperSpace") || Has("HYP_") ? Hyperspace
            : Has("Coruscant") ? "Coruscant" : Has("Jedha") ? "Jedha" : Has("NovaGaron") ? "Nova Garon"
            : Has("Tanalorr") ? "Tanalorr" : Has("Moon") ? "Lune de Koboh" : null;
    }
}
