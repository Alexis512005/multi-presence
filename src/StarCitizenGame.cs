using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MultiPresence;

/// <summary>
/// Star Citizen : le jeu écrit Game.log en direct. On y lit le lieu, le cap quantique et le vaisseau à bord duquel on est.
/// Le lanceur démarre aussi StarCitizen.exe pour compiler les shaders : sans Game.log neuf, ce n'est pas une partie.
/// </summary>
public sealed class StarCitizenGame : IGame
{
    readonly ProcessWatcher _process = new("Star Citizen");
    Config _cfg = new();
    StarCitizenState _s = new();
    string? _log;
    long _offset;
    DateTime _nextScan;

    public void Configure(Config cfg)
    {
        _cfg = cfg;
        _process.SetName(cfg.StarCitizen.Process);
        _nextScan = DateTime.MinValue;
    }

    public GameView Tick(DateTime now)
    {
        _process.Check(now);
        if (!_process.Running)
        {
            _log = null;
            return new GameView(false, null, null, "Star Citizen : jeu fermé");
        }
        if (_log == null && now >= _nextScan)
        {
            _nextScan = now.AddSeconds(5);
            FindLog();
        }
        if (_log == null)
            return new GameView(true, _process.Started, null, "Star Citizen : préparation du jeu (shaders), ou journal introuvable (starCitizen.logFile)");

        ReadLog();
        var c = _cfg.StarCitizen;
        if (_s.Mode == ScMode.Menu)
            return new GameView(true, _process.Started, _cfg.ShowInMenus ? Presence.Menus(_cfg, c, _process.Started) : null, "Star Citizen : dans les menus");
        return new GameView(true, _process.Started, StarCitizenPresence.Build(_s, _cfg, now, _process.Started), "Star Citizen : en jeu");
    }

    void FindLog()
    {
        var c = _cfg.StarCitizen;
        var files = (string.IsNullOrWhiteSpace(c.LogFile) ? Folders().Select(d => Path.Combine(d, "Game.log")) : new[] { c.LogFile.Trim() })
            .Where(File.Exists).Select(f => new FileInfo(f)).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        if (files.Count == 0 || (_process.Started is { } start && files[0].LastWriteTimeUtc < start)) return;   // journal de la partie précédente
        _log = files[0].FullName;
        _offset = 0;
        _s = new StarCitizenState();
        AppLog.Write($"Star Citizen : lecture de {_log}");
    }

    // Le programme est protégé par l'anti-triche : son dossier vient du journal du lanceur, pas du programme
    internal static IEnumerable<string> Folders()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string launcher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rsilauncher", "logs", "log.log");
        try
        {
            using var r = new StreamReader(new FileStream(launcher, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            while (r.ReadLine() is { } line)
                if (line.Contains("StarCitizen", StringComparison.OrdinalIgnoreCase))
                    foreach (Match m in Regex.Matches(line, @"[A-Za-z]:(?:\\\\[^\\"",:*?<>|]+)*?\\\\StarCitizen\\\\[A-Za-z0-9._-]+"))
                        found.Add(m.Value.Replace(@"\\", @"\"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var channel in new[] { "LIVE", "PTU", "EPTU", "HOTFIX" })
            found.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Roberts Space Industries", "StarCitizen", channel));
        return found;
    }

    void ReadLog()
    {
        try
        {
            using var fs = new FileStream(_log!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < _offset) { _offset = 0; _s = new StarCitizenState(); }
            var buffer = new byte[(int)Math.Min(4 << 20, fs.Length - _offset)];   // par tranches : le journal peut dépasser 30 Mo
            while (buffer.Length > 0 && _offset < fs.Length)
            {
                fs.Seek(_offset, SeekOrigin.Begin);
                int n = fs.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
                if (n == 0) return;
                int end = Array.LastIndexOf(buffer, (byte)'\n', n - 1, n);
                if (end < 0) { if (n == 4 << 20) _offset += n; return; }   // ligne en cours d'écriture
                _offset += end + 1;
                foreach (var line in Decode(buffer, end + 1).AsSpan().EnumerateLines()) _s.Apply(line);
            }
        }
        catch (IOException) { }
    }

    static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    // Le journal mélange UTF-8 et Latin-1 d'une ligne à l'autre
    internal static string Decode(byte[] b, int count)
    {
        try { return StrictUtf8.GetString(b, 0, count); }
        catch (DecoderFallbackException) { }
        var text = new StringBuilder(count);
        for (int start = 0; start < count;)
        {
            int end = Array.IndexOf(b, (byte)'\n', start, count - start);
            int length = (end < 0 ? count : end + 1) - start;
            try { text.Append(StrictUtf8.GetString(b, start, length)); }
            catch (DecoderFallbackException) { text.Append(Encoding.Latin1.GetString(b, start, length)); }
            start += length;
        }
        return text.ToString();
    }

    public void Dispose() { }
}

public enum ScMode { Menu, Universe, Arena }

/// <summary>État reconstruit à partir de Game.log.</summary>
public sealed class StarCitizenState
{
    public ScMode Mode = ScMode.Menu;
    /// <summary>Dernier lieu connu, cap quantique choisi, vaisseau utilisé (le jeu le garde même quand on en descend un moment).</summary>
    public string? Place, System, Course, Ship;
    /// <summary>Planète de la juridiction où l'on est : lieu approximatif tant qu'aucun lieu précis n'est connu.</summary>
    public string? Area;
    public DateTime CourseAt;
    /// <summary>On a quitté un vaisseau depuis le début de la partie : « à pied » est alors sûr.</summary>
    public bool OnFoot;
    /// <summary>Contrats acceptés depuis le lancement du jeu et pas encore finis, du plus ancien au plus récent.</summary>
    public List<(string Id, string Title, string? Goal)> Contracts { get; } = new();
    static readonly HashSet<string> Unknown = new();

    // « Contrat accepté :  DÉBUTANT - Direct PLANÉTAIRE PETIT <EM4>[SP]</EM4>: » puis « Nouvel objectif : Livrez 0/9 SCU de… »
    bool Contract(ReadOnlySpan<char> line)
    {
        var m = Regex.Match(line.ToString(), "Added notification \"((?:Contrat accept|Contract Accept|Nouvel objectif|New Objective)[^:]*):([^\"]*)\".*MissionId: \\[([0-9a-fA-F-]{36})\\]");
        if (!m.Success) return false;
        string id = m.Groups[3].Value, text = StarCitizenPlaces.Clean(m.Groups[2].Value);
        int i = Contracts.FindIndex(c => c.Id == id);
        if (m.Groups[1].Value.StartsWith("Cont", StringComparison.Ordinal)) { if (i < 0) Contracts.Add((id, text, null)); }
        else if (i >= 0) Contracts[i] = Contracts[i] with { Goal = Regex.Replace(text, @"\b0/(\d)", "$1") };   // le compteur n'est jamais remis à jour
        return true;
    }

    // Depuis la 5.0, une destination n'est qu'un numéro, le même tant que la partie dure : le lieu noté après l'arrivée donne son nom
    readonly Dictionary<string, string> _learned = new();
    string? _courseId, _arrivedId;
    DateTime _arrivedAt;

    void Learn(string? place, ReadOnlySpan<char> line)
    {
        if (_arrivedId != null && place != null && !StarCitizenPlaces.IsBody(place) && (Time(line) - _arrivedAt).TotalMinutes < 20) _learned[_arrivedId] = place;
        _arrivedId = null;
    }

    static DateTime Time(ReadOnlySpan<char> line)
    {
        int end = line.IndexOf('>');
        return end > 1 && DateTime.TryParse(line[1..end], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var t) ? t : DateTime.UtcNow;
    }

    public void Apply(ReadOnlySpan<char> line)
    {
        if (line.Contains("<Context Establisher Done>", StringComparison.Ordinal))
        {
            var m = Regex.Match(line.ToString(), "gamerules=\"([^\"]*)\"");
            if (!m.Success) return;
            var mode = m.Groups[1].Value switch
            {
                "SC_Default" => ScMode.Universe,
                "SC_Frontend" => ScMode.Menu,
                var g when g.StartsWith("EA_", StringComparison.Ordinal) => ScMode.Arena,
                _ => Mode,
            };
            if (mode != Mode) { Place = Area = System = Course = Ship = _courseId = _arrivedId = null; OnFoot = false; _learned.Clear(); }
            Mode = mode;
        }
        else if (line.Contains("<RequestLocationInventory>", StringComparison.Ordinal))
        {
            var m = Regex.Match(line.ToString(), @"Location\[([^\]]+)\]");
            if (!m.Success) return;
            var (place, system) = StarCitizenPlaces.FromCode(m.Groups[1].Value);
            if (place == null && Unknown.Add(m.Groups[1].Value)) AppLog.Write($"Star Citizen : lieu inconnu ({m.Groups[1].Value})");
            Learn(place, line);
            Place = place;
            System = system ?? System;
            Course = null;
        }
        else if (line.Contains("<Player Selected Quantum Target", StringComparison.Ordinal))
        {
            var m = Regex.Match(line.ToString(), @"selected point (\S+) as");
            if (!m.Success) return;
            _courseId = m.Groups[1].Value;
            Course = _learned.GetValueOrDefault(_courseId) ?? StarCitizenPlaces.Destination(_courseId);
            CourseAt = Time(line);
        }
        else if (line.Contains("Projected Start Location is ", StringComparison.Ordinal))
        {
            // Nom officiel du point de départ, sauf quand c'est tout le système
            var m = Regex.Match(line.ToString(), "Projected Start Location is (.+?) for route");
            if (m.Success && StarCitizenPlaces.Official(m.Groups[1].Value) is { } place)
            {
                Learn(place, line);
                Place = place;
            }
        }
        else if (line.Contains("<Quantum Drive Arrived", StringComparison.Ordinal))
        {
            Place = Course == null ? null : StarCitizenPlaces.Arrival(Course);
            _arrivedId = _courseId?.All(char.IsAsciiDigit) == true ? _courseId : null;   // les anciens codes servaient à plusieurs lieux
            _arrivedAt = Time(line);
            Course = _courseId = null;
        }
        else if (line.Contains("<EndMission>", StringComparison.Ordinal) || line.Contains("<MissionEnded>", StringComparison.Ordinal))
        {
            var m = Regex.Match(line.ToString(), "[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
            if (m.Success) Contracts.RemoveAll(c => c.Id == m.Value);
        }
        else if (line.Contains("Added notification \"", StringComparison.Ordinal) && line.Contains("MissionId: [", StringComparison.Ordinal) && Contract(line)) { }
        // « JURIDICTION : ArcCorp: », annoncé dès l'arrivée en jeu ; UEE ou « Ungoverned » : hors des quatre planètes
        else if (line.Contains("Added notification \"JURIDICTION", StringComparison.OrdinalIgnoreCase)
            || (line.Contains("Added notification \"Entered ", StringComparison.Ordinal) && line.Contains(" Jurisdiction:", StringComparison.Ordinal)))
        {
            Area = StarCitizenPlaces.Jurisdiction(line);
            if (Area != null) System = "Stanton";
        }
        // « CANAL 'Crusader C1 Spirit : Joueur' rejoint. » : on monte à bord ; « Vous avez quitté le CANAL '…' » : on descend
        else if (line.Contains("Added notification \"", StringComparison.Ordinal) && line.Contains(" : ", StringComparison.Ordinal))
        {
            var m = Regex.Match(line.ToString(), "Added notification \"([^\"']*)'(.+?) : [^']*'([^\"]*)");
            if (!m.Success) return;
            string before = m.Groups[1].Value, ship = m.Groups[2].Value.Trim();
            if (!before.Contains("canal", StringComparison.OrdinalIgnoreCase) && !before.Contains("channel", StringComparison.OrdinalIgnoreCase)) return;
            if (before.Contains("quitt", StringComparison.OrdinalIgnoreCase) || before.Contains("left", StringComparison.OrdinalIgnoreCase))
            {
                if (Ship == ship) { Ship = null; OnFoot = true; }
            }
            else { Ship = ship; OnFoot = false; }
        }
    }
}

/// <summary>Noms des lieux : le journal mélange noms officiels et codes internes.</summary>
public static class StarCitizenPlaces
{
    static readonly Dictionary<string, string> Bodies = new()
    {
        ["Stanton1"] = "Hurston", ["Stanton1a"] = "Arial", ["Stanton1b"] = "Aberdeen", ["Stanton1c"] = "Magda", ["Stanton1d"] = "Ita",
        ["Stanton2"] = "Crusader", ["Stanton2a"] = "Cellin", ["Stanton2b"] = "Daymar", ["Stanton2c"] = "Yela",
        ["Stanton3"] = "ArcCorp", ["Stanton3a"] = "Lyria", ["Stanton3b"] = "Wala",
        ["Stanton4"] = "microTech", ["Stanton4a"] = "Calliope", ["Stanton4b"] = "Clio", ["Stanton4c"] = "Euterpe",
        ["Pyro1"] = "Pyro I", ["Pyro2"] = "Monox", ["Pyro3"] = "Bloom", ["Pyro4"] = "Pyro IV", ["Pyro5"] = "Pyro V", ["Pyro6"] = "Terminus",
        ["Pyro5a"] = "Ignis", ["Pyro5b"] = "Vatra", ["Pyro5c"] = "Adir", ["Pyro5d"] = "Fairo", ["Pyro5e"] = "Fuego", ["Pyro5f"] = "Vuur",
    };
    static readonly Dictionary<string, string> Orbital = new() { ["HUR"] = "Everus Harbor", ["CRU"] = "Seraphim Station", ["ARC"] = "Baijini Point", ["MIC"] = "Port Tressler" };
    static readonly (string Key, string Name)[] Cities =
        { ("Area18", "Area18 · ArcCorp"), ("Lorville", "Lorville · Hurston"), ("NewBabbage", "New Babbage · microTech"), ("Orison", "Orison · Crusader"), ("Levski", "Levski") };
    static readonly string[] Systems = { "Stanton", "Pyro", "Nyx" };

    const string Station = "une station spatiale";
    public const string UnknownPoint = "un point de navigation";

    public static bool IsBody(string place) => Bodies.ContainsValue(place);

    static string? City(string s) => Cities.FirstOrDefault(c => s.Replace(" ", "").Contains(c.Key, StringComparison.OrdinalIgnoreCase)).Name;

    /// <summary>« Stanton3_Area18 », « RR_ARC_LEO », « RR_JP_StantonPyro », « Stanton3b_JunkSite_SamsonSonsSalvageCenter »…</summary>
    public static (string? Place, string? System) FromCode(string code)
    {
        string? system = Systems.FirstOrDefault(s => code.StartsWith(s, StringComparison.OrdinalIgnoreCase));
        if (City(code) is { } city) return (city, system ?? (city == "Levski" ? "Nyx" : "Stanton"));
        if (Regex.Match(code, "^RR_(HUR|CRU|ARC|MIC)_(LEO|L[1-5])") is { Success: true } rr)
            return (rr.Groups[2].Value == "LEO" ? Orbital[rr.Groups[1].Value] : $"Station {rr.Groups[1].Value}-{rr.Groups[2].Value}", "Stanton");
        if (Regex.Match(code, "^RR_JP_(Stanton|Pyro|Nyx|Terra|Magnus)(Stanton|Pyro|Nyx|Terra|Magnus)") is { Success: true } jp)
            return ($"{jp.Groups[2].Value} Gateway", jp.Groups[1].Value);
        if (Regex.Match(code, @"^((?:Stanton|Pyro)\d[a-f]?)(?:_(.+))?$") is { Success: true } b && Bodies.TryGetValue(b.Groups[1].Value, out var body))
        {
            string last = b.Groups[2].Value.Split('_')[^1];
            string site = Regex.Replace(last, "(?<=[a-z])(?=[A-Z0-9])", " ");
            return (Regex.IsMatch(last, "^[A-Z][a-z]+[A-Z]") ? $"{site} · {body}" : body, system);   // sinon un code sans intérêt
        }
        return (null, system);
    }

    /// <summary>Titre de contrat lisible : sans balises ni sigle final, et sans mots entiers en majuscules.</summary>
    public static string Clean(string text)
    {
        text = Regex.Replace(text, "<[^>]*>", "");
        text = Regex.Replace(text, @"\s+", " ").Trim(' ', ':');
        text = Regex.Replace(text, @"\s*\[[A-Z]{1,3}\]$", "");
        text = Regex.Replace(text, @"\b\p{Lu}{4,}\b", w => w.Value.ToLowerInvariant());
        return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
    }

    public static string? Jurisdiction(ReadOnlySpan<char> line) =>
        line.Contains("Hurston Dynamics", StringComparison.OrdinalIgnoreCase) ? "Hurston"
        : line.Contains("Crusader Industries", StringComparison.OrdinalIgnoreCase) ? "Crusader"
        : line.Contains("ArcCorp", StringComparison.OrdinalIgnoreCase) ? "ArcCorp"
        : line.Contains("microTech", StringComparison.OrdinalIgnoreCase) ? "microTech" : null;

    /// <summary>Nom déjà officiel (« Baijini Point »). null pour un système entier.</summary>
    public static string? Official(string name) =>
        Systems.Contains(name) || name.EndsWith(" System", StringComparison.OrdinalIgnoreCase) || name.Contains('_') ? null : City(name) ?? name;

    public static string Destination(string code)
    {
        if (City(code) is { } city) return city;
        if (code.Contains("RestStop", StringComparison.OrdinalIgnoreCase)) return Station;
        if (Regex.IsMatch(code, "_jp\\d", RegexOptions.IgnoreCase)) return "un point de saut";
        if (Regex.Match(code, "^OOC_(Stanton|Pyro)_(\\d[a-f]?)_", RegexOptions.IgnoreCase) is { Success: true } o && Bodies.TryGetValue(o.Groups[1].Value + o.Groups[2].Value, out var body)) return body;
        if (Regex.Match(code, "^((?:Stanton|Pyro)\\d[a-f]?)_") is { Success: true } s && Bodies.TryGetValue(s.Groups[1].Value, out body)) return body;
        return UnknownPoint;
    }

    public static string? Arrival(string course) => course == Station ? "Station spatiale" : course.StartsWith("un ", StringComparison.Ordinal) ? null : course;
}

public static class StarCitizenPresence
{
    /// <summary>Un cap peut être annulé sans que le journal le dise : au-delà, il n'est plus affiché.</summary>
    const double CourseMin = 20;

    public static Presence Build(StarCitizenState s, Config cfg, DateTime now, DateTime? gameStart)
    {
        var c = cfg.StarCitizen;
        var p = Presence.For(cfg, c);
        bool course = s.Course != null && (now - s.CourseAt).TotalMinutes < CourseMin;
        p.Details = s.Mode == ScMode.Arena ? "⚔️ Arena Commander"
            : c.ShowLocation && course ? s.Course != StarCitizenPlaces.UnknownPoint ? "🌌 Cap sur " + s.Course
                : "🌌 Voyage quantique" + ((s.Place ?? s.Area) is { } from ? " depuis " + from : "")
            : c.ShowLocation && (s.Place ?? s.Area) is { } place ? "📍 " + place
            : "🚀 Dans l'univers persistant";
        if (c.ShowShip) p.State = s.Ship != null ? "Vaisseau : " + s.Ship : s.OnFoot ? "À pied" : null;
        if (c.ShowLocation && s.System != null) p.LargeText = "Système " + s.System;
        if (c.ShowContracts && s.Mode == ScMode.Universe && s.Contracts.Count > 0)
        {
            var last = s.Contracts[^1];
            string? goal = c.ShowLocation ? s.Contracts.LastOrDefault(x => x.Goal != null).Goal : null;   // l'objectif nomme le lieu de livraison
            if (s.Contracts.Count == 1) p.Pages.Add(("📋 " + last.Title, goal));
            else p.Pages.Add(($"📋 {s.Contracts.Count} contrats en cours", goal ?? last.Title));
        }
        if (cfg.ShowTimer && gameStart.HasValue) p.Start = Presence.Unix(gameStart.Value);
        return p;
    }
}

/// <summary>Partie factice pour « Aperçu sans le jeu ».</summary>
static class StarCitizenDemo
{
    public static StarCitizenState Flight(DateTime now) => new()
    { Mode = ScMode.Universe, Course = "Area18 · ArcCorp", CourseAt = now, System = "Stanton", Ship = "Drake Cutlass Black" };
}
