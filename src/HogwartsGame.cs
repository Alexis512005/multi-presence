using System.Text.RegularExpressions;

namespace MultiPresence;

/// <summary>
/// Hogwarts Legacy : le jeu n'a pas de télémétrie. À chaque sauvegarde (les automatiques ont lieu toutes les
/// quelques minutes), il réécrit SaveGameList.sav, qui donne le personnage, le lieu et la quête suivie.
/// </summary>
public sealed class HogwartsGame : IGame
{
    readonly ProcessWatcher _process = new("Hogwarts Legacy");
    Config _cfg = new();
    string _root = "";
    string? _file;
    DateTime _fileTime, _nextScan;
    HogwartsState? _state;
    bool _dirWarned;

    public void Configure(Config cfg)
    {
        _cfg = cfg;
        _process.SetName(cfg.Hogwarts.Process);
        string root = string.IsNullOrWhiteSpace(cfg.Hogwarts.SaveDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hogwarts Legacy", "Saved", "SaveGames")
            : cfg.Hogwarts.SaveDir.Trim();
        if (root == _root) return;
        _root = root;
        _file = null;
        _state = null;
        _dirWarned = false;
        _nextScan = DateTime.MinValue;
    }

    public GameView Tick(DateTime now)
    {
        _process.Check(now);
        if (!_process.Running) return new GameView(false, null, null, "Hogwarts Legacy : jeu fermé");

        if (now >= _nextScan)
        {
            _nextScan = now.AddSeconds(3);
            Scan();
        }

        var c = _cfg.Hogwarts;
        if (_state == null)
        {
            var menus = Presence.Menus(_cfg, c, _process.Started, "En jeu");
            return new GameView(true, _process.Started, menus, _file == null ? "Hogwarts Legacy : sauvegardes introuvables (hogwarts.saveDir)" : "Hogwarts Legacy : en jeu");
        }
        // Une sauvegarde antérieure au lancement décrit la partie précédente : seul le personnage est sûr
        bool fresh = _process.Started is not { } start || _state.SaveTime >= start.AddMinutes(-1);
        var presence = HogwartsPresence.Build(_state, _cfg, fresh, _process.Started);
        return new GameView(true, _process.Started, presence, fresh ? "Hogwarts Legacy : en jeu" : "Hogwarts Legacy : en attente de la première sauvegarde");
    }

    void Scan()
    {
        // Un dossier par compte (Steam ou Epic) : on prend la liste la plus récente
        string? best = null;
        DateTime bestTime = DateTime.MinValue;
        try
        {
            foreach (var f in Directory.EnumerateFiles(_root, "SaveGameList.sav", SearchOption.AllDirectories))
            {
                var t = File.GetLastWriteTimeUtc(f);
                if (t > bestTime) { bestTime = t; best = f; }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_dirWarned) AppLog.Write($"⚠️ Hogwarts Legacy : dossier des sauvegardes introuvable ({_root})");
            _dirWarned = true;
            return;
        }
        if (best == null || (best == _file && bestTime == _fileTime)) return;

        try
        {
            byte[] data;
            using (var fs = new FileStream(best, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                data = new byte[fs.Length];
                fs.ReadExactly(data);
            }
            var state = HogwartsState.Read(data);
            if (state == null) return;   // fichier en cours d'écriture : on réessaie dans 3 s
            if (_file != best) AppLog.Write($"Hogwarts Legacy : lecture de {best}");
            _state = state;
            _file = best;
            _fileTime = bestTime;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose() { }
}

public sealed class HogwartsState
{
    public string Character = "", House = "", Place = "", Action = "";
    public int Level;
    public DateTime SaveTime;

    /// <summary>null = fichier illisible (en cours d'écriture ou format inattendu).</summary>
    public static HogwartsState? Read(byte[] data)
    {
        var root = Gvas.TryRead(data);
        if (root == null) return null;

        if (Gvas.Get(root, "Info") is not Dictionary<string, object?> info) return null;
        var who = Gvas.Get(info, "LastLoadedCharacter") as Dictionary<string, object?> ?? Gvas.Get(info, "CurrentCharacter") as Dictionary<string, object?>;
        if (who == null) return null;

        var s = new HogwartsState
        {
            Character = Gvas.Get(who, "CharacterName") as string ?? "",
            House = Gvas.Get(who, "CharacterHouse") as string ?? "",
            Level = Gvas.Get(who, "CharacterLevel") is int l ? l : 0,
        };
        int id = Gvas.Get(who, "CharacterID") is int i ? i : -1;

        // Dernière sauvegarde de ce personnage (manuelle ou automatique)
        if (Gvas.Get(info, "SaveFileList") is List<object?> saves)
            foreach (var entry in saves.OfType<Dictionary<string, object?>>())
            {
                if (Gvas.Get(entry, "bIsUsed") is not true) continue;
                if (id >= 0 && Gvas.Get(entry, "CharacterID") is int cid && cid != id) continue;
                if (Gvas.Get(entry, "SaveTime") is not DateTime t || t <= s.SaveTime) continue;
                s.SaveTime = t;
                s.Place = Gvas.Get(entry, "CurrentMap") as string ?? "";
                s.Action = Gvas.Get(entry, "CurrentAction") as string ?? "";
            }
        return s;
    }
}

public static class HogwartsPresence
{
    static readonly Dictionary<string, string> Houses = new()
    {
        ["Gryffindor"] = "Gryffondor", ["Hufflepuff"] = "Poufsouffle", ["Ravenclaw"] = "Serdaigle", ["Slytherin"] = "Serpentard",
    };

    // Noms internes du jeu (pas ceux affichés) : seuls les lieux dont le nom français est sûr sont traduits
    static readonly Dictionary<string, string> Places = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hogwarts"] = "Poudlard", ["HogwartsGrounds"] = "Parc de Poudlard", ["Sanctuary"] = "Salle sur Demande",
        ["HogsmeadeGrounds"] = "Pré-au-Lard", ["Hogsmeade"] = "Pré-au-Lard",
        ["RegionNameForbiddenForest"] = "Forêt interdite", ["RegionNameHogwartsValley"] = "Vallée de Poudlard",
        ["RegionNameHogsmeadeValley"] = "Vallée de Pré-au-Lard",
    };

    static readonly Dictionary<string, string> CastleRooms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["GreatHall"] = "Grande Salle", ["Library"] = "bibliothèque", ["AstronomyTower"] = "tour d'astronomie",
        ["Kitchen"] = "cuisines", ["Kitchens"] = "cuisines", ["Greenhouses"] = "serres",
        ["RavenclawTower"] = "tour de Serdaigle", ["GryffindorTower"] = "tour de Gryffondor", ["SlytherinDungeon"] = "cachots de Serpentard",
    };

    public static Presence Build(HogwartsState s, Config cfg, bool fresh, DateTime? gameStart)
    {
        var c = cfg.Hogwarts;
        var p = Presence.For(cfg, c);
        string house = Houses.GetValueOrDefault(s.House, s.House);
        string who = string.Join(" · ", new[] { s.Character, house, s.Level > 0 ? $"niveau {s.Level}" : "" }.Where(x => x.Length > 0));

        if (fresh)
        {
            p.Details = c.ShowPlace && Place(s.Place) is { } place ? "📍 " + place : "🧹 Dans les Highlands";
            p.State = c.ShowQuest ? Quest(s.Action) : null;
            p.LargeText = c.ShowCharacter && who.Length > 0 ? who : null;
            if (c.ShowCharacter && s.Character.Length > 0)
                p.Pages.Add(("🪄 " + s.Character, string.Join(" · ", new[] { house, s.Level > 0 ? $"niveau {s.Level}" : "" }.Where(x => x.Length > 0))));
        }
        else if (c.ShowCharacter && s.Character.Length > 0)
        {
            p.Details = "🪄 " + s.Character;
            p.State = string.Join(" · ", new[] { house, s.Level > 0 ? $"niveau {s.Level}" : "" }.Where(x => x.Length > 0));
        }
        else p.Details = "En jeu";

        if (cfg.ShowTimer && gameStart.HasValue) p.Start = Presence.Unix(gameStart.Value);
        return p;
    }

    public static string? Place(string key)
    {
        if (key.Length == 0 || key == "UNKNOWN") return null;
        if (Places.TryGetValue(key, out var known)) return known;
        if (key.StartsWith("HOG_", StringComparison.OrdinalIgnoreCase))
        {
            string room = key[4..];
            if (Regex.Match(room, "^(Gryffindor|Hufflepuff|Ravenclaw|Slytherin)_?CommonRoom$") is { Success: true } m)
                return $"Poudlard · salle commune de {Houses[m.Groups[1].Value]}";
            return CastleRooms.TryGetValue(room, out var r) ? $"Poudlard · {r}" : "Poudlard";
        }
        if (key.StartsWith("HM_", StringComparison.OrdinalIgnoreCase)) return "Pré-au-Lard";
        if (key.StartsWith("Hamlet_", StringComparison.OrdinalIgnoreCase)) return "Un village des Highlands";
        if (key.StartsWith("Cav_", StringComparison.OrdinalIgnoreCase)) return "Une grotte des Highlands";
        if (key.StartsWith("Castle_", StringComparison.OrdinalIgnoreCase)) return "Un château des Highlands";
        if (key.Contains("Dungeon", StringComparison.OrdinalIgnoreCase)) return "Un donjon des Highlands";
        return null;   // région au nom interne différent du nom affiché : rien plutôt qu'un nom faux
    }

    /// <summary>« DMS_01_TheManBehindtheMoons_QuestTitle » → « 📜 The Man Behind the Moons » (titre anglais d'origine).</summary>
    public static string? Quest(string key)
    {
        if (key.Length == 0 || key == "UNKNOWN") return null;
        if (key.StartsWith("CurrentMission_Exploring", StringComparison.OrdinalIgnoreCase)) return "🧭 Exploration libre";
        var parts = key.Split('_').ToList();
        while (parts.Count > 0 && (parts[0].All(char.IsUpper) || parts[0].All(char.IsDigit) || Regex.IsMatch(parts[0], "^[A-Z]+[0-9]+$"))) parts.RemoveAt(0);
        parts.RemoveAll(x => x is "QuestTitle" or "MissionTitle" or "Title");
        string title = string.Join(" ", parts.Select(Words)).Trim();
        return title.Length > 0 ? "📜 " + title : "📜 Quête en cours";
    }

    static readonly HashSet<string> Small = new() { "and", "of", "in", "by", "to", "on", "for", "at" };

    // Les petits mots sont collés au mot précédent dans les noms internes : « Sackandthe » → « Sack and the »
    static string Words(string camel)
    {
        var words = new List<string>();
        foreach (Match m in Regex.Matches(camel, "[A-Z][a-z']*|[a-z']+|[0-9]+"))
        {
            string w = m.Value;
            var tail = new Stack<string>();
            if (w.Length > 3 && w.EndsWith("the"))
            {
                w = w[..^3];
                tail.Push("the");
                foreach (var s in Small)
                    if (w.Length > s.Length + 2 && w.EndsWith(s)) { w = w[..^s.Length]; tail.Push(s); break; }
            }
            words.Add(w);
            words.AddRange(tail);
        }
        return string.Join(" ", words);
    }
}

/// <summary>Partie factice pour « Aperçu sans le jeu ».</summary>
static class HogwartsDemo
{
    public static HogwartsState Castle() => new()
    {
        Character = "Elinor Blackwood", House = "Hufflepuff", Level = 34,
        Place = "HOG_Hufflepuff_CommonRoom", Action = "DMS_01_TheManBehindtheMoons_QuestTitle", SaveTime = DateTime.UtcNow,
    };
}
