using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;

namespace MultiPresence;

/// <summary>
/// Elite Dangerous : lit le journal que le jeu écrit en permanence (Journal.*.log), Status.json et NavRoute.json.
/// Rien à installer. Le journal donne les noms (système, station, vaisseau), Status.json la situation du moment.
/// </summary>
public sealed class EliteGame : IGame
{
    readonly ProcessWatcher _process = new("Elite Dangerous");
    Config _cfg = new();
    string _dir = "";
    EliteState _s = new();
    string? _journal;
    long _offset;
    DateTime _nextScan;
    bool _dirWarned;

    public void Configure(Config cfg)
    {
        _cfg = cfg;
        _process.SetName(cfg.Elite.Process);
        string dir = string.IsNullOrWhiteSpace(cfg.Elite.JournalDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "Frontier Developments", "Elite Dangerous")
            : cfg.Elite.JournalDir.Trim();
        if (dir == _dir) return;
        _dir = dir;
        _journal = null;
        _dirWarned = false;
        _nextScan = DateTime.MinValue;
        _s = new EliteState();
    }

    public GameView Tick(DateTime now)
    {
        _process.Check(now);
        if (!_process.Running)
        {
            _journal = null;   // prochaine partie : on repart d'un état vide
            return new GameView(false, null, null, "Elite Dangerous : jeu fermé");
        }

        if (!Directory.Exists(_dir))
        {
            if (!_dirWarned) AppLog.Write($"⚠️ Elite Dangerous : dossier du journal introuvable ({_dir})");
            _dirWarned = true;
            return new GameView(true, _process.Started, Menus(), "⚠️ Elite Dangerous : journal introuvable (elite.journalDir)");
        }

        if (now >= _nextScan) { _nextScan = now.AddSeconds(2); FindJournal(); }
        if (_journal != null) ReadJournal();
        ReadStatus();

        bool inGame = _journal != null && !_s.Menu;
        var presence = inGame ? ElitePresence.Build(_s, _cfg, now, _process.Started) : Menus();
        return new GameView(true, _process.Started, presence, inGame ? "Elite Dangerous : en jeu" : "Elite Dangerous : dans les menus");
    }

    Presence? Menus() => _cfg.ShowInMenus ? Presence.Menus(_cfg, _cfg.Elite, _process.Started) : null;

    void FindJournal()
    {
        string? best = null;
        DateTime bestTime = DateTime.MinValue;
        foreach (var f in new DirectoryInfo(_dir).EnumerateFiles("Journal.*.log"))
        {
            var t = f.LastWriteTimeUtc > f.CreationTimeUtc ? f.LastWriteTimeUtc : f.CreationTimeUtc;
            if (t > bestTime) { bestTime = t; best = f.FullName; }
        }
        // Un journal plus vieux que le lancement du jeu est celui de la partie précédente
        if (best == null || (_process.Started is { } start && bestTime < start)) return;
        if (best == _journal) return;
        _journal = best;
        _offset = 0;
        AppLog.Write($"Elite Dangerous : lecture de {Path.GetFileName(best)}");
    }

    void ReadJournal()
    {
        byte[] data;
        try
        {
            using var fs = new FileStream(_journal!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < _offset) _offset = 0;
            if (fs.Length == _offset) return;
            fs.Seek(_offset, SeekOrigin.Begin);
            data = new byte[fs.Length - _offset];
            fs.ReadExactly(data);
        }
        catch (IOException) { return; }

        int end = Array.LastIndexOf(data, (byte)'\n');   // lignes complètes seulement
        if (end < 0) return;
        _offset += end + 1;
        foreach (var line in Encoding.UTF8.GetString(data, 0, end + 1).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                using var doc = JsonDocument.Parse(line);
                _s.Apply(doc.RootElement);
                if (_s.RouteChanged) { _s.RouteChanged = false; ReadRoute(); }
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException) { /* ligne inattendue : ignorée */ }
        }
    }

    void ReadStatus()
    {
        if (ReadShared("Status.json") is { } doc)
            using (doc) _s.ApplyStatus(doc.RootElement);
    }

    void ReadRoute()
    {
        _s.Route.Clear();
        if (ReadShared("NavRoute.json") is not { } doc) return;
        using (doc)
            if (doc.RootElement.TryGetProperty("Route", out var route) && route.ValueKind == JsonValueKind.Array)
                foreach (var step in route.EnumerateArray())
                    _s.Route.Add(EliteState.Text(step, "StarSystem"));
    }

    // Le jeu réécrit ces fichiers sans arrêt : illisible maintenant = on réessaie à la prochaine seconde
    JsonDocument? ReadShared(string file)
    {
        try
        {
            using var fs = new FileStream(Path.Combine(_dir, file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonDocument.Parse(fs);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public void Dispose() { }
}

/// <summary>État reconstruit à partir du journal et de Status.json.</summary>
public sealed class EliteState
{
    public bool Menu = true;
    public string Commander = "", GameMode = "", Ship = "", ShipName = "";
    public string System = "", Body = "", Station = "", StationType = "", Near = "", Settlement = "", JumpTarget = "", Vehicle = "", Music = "";
    public List<string> Route { get; } = new();
    public int JumpsLeft;
    public string CarrierCallsign = "", CarrierName = "";
    public DateTime LastMined, LastOrganic;
    public long Flags, Flags2;
    public string StatusBody = "";
    public bool RouteChanged;
    /// <summary>Missions en cours : nom (vide si elle date d'une partie précédente) et destination.</summary>
    public Dictionary<long, (string Name, string Where)> Missions { get; } = new();
    /// <summary>Dernier chantier de colonisation visité pendant la partie, s'il n'est pas fini.</summary>
    public string SiteName = "";
    public double SiteProgress;
    long _site, _dockedMarket;
    public bool HasSite => _site != 0;

    // Noms internes que le journal ne traduit pas toujours
    static readonly Dictionary<string, string> Ships = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sidewinder"] = "Sidewinder", ["eagle"] = "Eagle", ["hauler"] = "Hauler", ["adder"] = "Adder", ["viper"] = "Viper Mk III",
        ["cobramkiii"] = "Cobra Mk III", ["type6"] = "Type-6 Transporter", ["dolphin"] = "Dolphin", ["type7"] = "Type-7 Transporter",
        ["asp"] = "Asp Explorer", ["vulture"] = "Vulture", ["empire_trader"] = "Imperial Clipper", ["federation_dropship"] = "Federal Dropship",
        ["orca"] = "Orca", ["type9"] = "Type-9 Heavy", ["python"] = "Python", ["belugaliner"] = "Beluga Liner", ["ferdelance"] = "Fer-de-Lance",
        ["anaconda"] = "Anaconda", ["federation_corvette"] = "Federal Corvette", ["cutter"] = "Imperial Cutter", ["diamondback"] = "Diamondback Scout",
        ["empire_courier"] = "Imperial Courier", ["diamondbackxl"] = "Diamondback Explorer", ["empire_eagle"] = "Imperial Eagle",
        ["federation_dropship_mkii"] = "Federal Assault Ship", ["federation_gunship"] = "Federal Gunship", ["viper_mkiv"] = "Viper Mk IV",
        ["cobramkiv"] = "Cobra Mk IV", ["independant_trader"] = "Keelback", ["asp_scout"] = "Asp Scout", ["type9_military"] = "Type-10 Defender",
        ["krait_mkii"] = "Krait Mk II", ["typex"] = "Alliance Chieftain", ["typex_2"] = "Alliance Crusader", ["typex_3"] = "Alliance Challenger",
        ["krait_light"] = "Krait Phantom", ["mamba"] = "Mamba", ["python_nx"] = "Python Mk II", ["type8"] = "Type-8 Transporter",
        ["mandalay"] = "Mandalay", ["cobramkv"] = "Cobra Mk V", ["corsair"] = "Corsair", ["panthermkii"] = "Panther Clipper Mk II",
        ["lakonminer"] = "Type-11 Prospector", ["explorer_nx"] = "Caspian Explorer", ["smallcombat01_nx"] = "Kestrel Mk II",
        ["mediumtransport01"] = "Lynx Highliner", ["lander01"] = "Nomad",
    };

    public static string Text(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

    /// <summary>Version traduite si elle existe. Les identifiants internes ($…;) ne sont jamais affichés.</summary>
    static string Name(JsonElement e, string key)
    {
        string localised = Text(e, key + "_Localised");
        if (localised.Length > 0 && localised[0] != '$') return localised;
        string raw = Text(e, key);
        return raw.StartsWith('$') ? "" : raw;
    }

    // « Zearla$MISSIONUTIL_MULTIPLE_FINAL_SEPARATOR;Adenets », « 1&nbsp;000&nbsp;000 »
    static string Clean(string text)
    {
        text = Regex.Replace(text, @"\$MISSIONUTIL_MULTIPLE_\w+;", ", ");
        return text.StartsWith('$') ? "" : Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
    }

    static bool Flag(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;
    static long Number(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : 0;

    static DateTime Time(JsonElement e) =>
        e.TryGetProperty("timestamp", out var v) && v.TryGetDateTime(out var t) ? t.ToUniversalTime() : DateTime.MinValue;

    void SetShip(JsonElement e, string key)
    {
        string id = Text(e, key);
        // À pied, LoadGame donne la combinaison à la place du vaisseau
        if (id.Length == 0 || id.Contains("suit", StringComparison.OrdinalIgnoreCase)) return;
        string localised = Text(e, key + "_Localised");
        Ship = localised.Length > 0 && localised[0] != '$' ? localised : Ships.GetValueOrDefault(id, id.Replace('_', ' '));
        ShipName = Text(e, "ShipName");
    }

    void SetPlace(JsonElement e)
    {
        System = Text(e, "StarSystem");
        string type = Text(e, "BodyType");
        Body = type is "Planet" or "PlanetaryRing" or "AsteroidCluster" ? Text(e, "Body") : "";
        Station = Name(e, "StationName");
        StationType = Text(e, "StationType");
        Near = Settlement = JumpTarget = "";
    }

    public void Apply(JsonElement e)
    {
        switch (Text(e, "event"))
        {
            case "Fileheader":
                if (Number(e, "part") <= 1) Reset();   // part > 1 : suite de la même partie
                break;
            case "Commander": Commander = Text(e, "Name"); break;
            case "LoadGame":
                Commander = Text(e, "Commander");
                GameMode = Text(e, "GameMode");
                SetShip(e, "Ship");
                System = Body = Station = StationType = Near = Settlement = JumpTarget = Vehicle = "";
                Menu = false;
                break;
            case "Loadout": SetShip(e, "Ship"); break;
            case "ShipyardSwap": SetShip(e, "ShipType"); break;
            case "SetUserShipName": ShipName = Text(e, "UserShipName"); break;

            case "Location": case "FSDJump": case "CarrierJump": SetPlace(e); break;
            case "StartJump":
                if (Text(e, "JumpType") == "Hyperspace") JumpTarget = Text(e, "StarSystem");
                break;
            case "SupercruiseEntry": Station = Near = Body = Settlement = ""; break;
            case "SupercruiseExit":
                if (Text(e, "BodyType") == "Station") Near = Name(e, "Body");
                else if (Text(e, "BodyType") != "Star") Body = Name(e, "Body");
                break;
            case "Docked":
                Station = Name(e, "StationName");
                StationType = Text(e, "StationType");
                _dockedMarket = Number(e, "MarketID");
                break;

            case "ColonisationConstructionDepot":   // réécrit régulièrement tant qu'on est amarré au chantier
                bool open = !Flag(e, "ConstructionComplete") && !Flag(e, "ConstructionFailed");
                long market = Number(e, "MarketID");
                if (open)
                {
                    if (market == _dockedMarket) SiteName = Station.Contains(": ") ? Station[(Station.IndexOf(": ") + 2)..] : Station;
                    else if (market != _site) SiteName = "";
                    _site = market;
                    SiteProgress = e.TryGetProperty("ConstructionProgress", out var cp) && cp.TryGetDouble(out double progress) ? progress : 0;
                }
                else if (market == _site) _site = 0;
                break;
            case "Missions":
                if (e.TryGetProperty("Active", out var active) && active.ValueKind == JsonValueKind.Array)
                {
                    var ids = active.EnumerateArray().Select(m => Number(m, "MissionID")).ToList();
                    foreach (var gone in Missions.Keys.Except(ids).ToList()) Missions.Remove(gone);
                    foreach (var id in ids) Missions.TryAdd(id, ("", ""));   // acceptée dans une partie précédente : nom inconnu
                }
                break;
            case "MissionAccepted": case "MissionRedirected":
            {
                long id = Number(e, "MissionID");
                bool moved = Text(e, "event") == "MissionRedirected";
                string station = Text(e, moved ? "NewDestinationStation" : "DestinationStation"), system = Text(e, moved ? "NewDestinationSystem" : "DestinationSystem");
                string name = Clean(Text(e, "LocalisedName"));
                Missions.Remove(id);   // la dernière touchée passe en fin de liste
                Missions[id] = (name, string.Join(" · ", new[] { Clean(station), Clean(system) }.Where(x => x.Length > 0)));
                break;
            }
            case "MissionCompleted": case "MissionAbandoned": case "MissionFailed": Missions.Remove(Number(e, "MissionID")); break;

            case "Undocked":
                Near = Station;
                Station = StationType = "";
                break;
            case "ApproachBody": Body = Text(e, "Body"); break;
            case "LeaveBody": Body = Settlement = ""; break;
            case "ApproachSettlement": Settlement = Name(e, "Name"); break;
            case "Touchdown": if (Text(e, "Body") is { Length: > 0 } body) Body = body; break;
            case "Disembark": case "Embark":
                if (Flag(e, "OnStation")) { Station = Name(e, "StationName"); StationType = Text(e, "StationType"); }
                else if (Flag(e, "OnPlanet")) Body = Text(e, "Body");
                break;
            case "LaunchSRV": Vehicle = Name(e, "SRVType"); break;

            case "NavRoute": RouteChanged = true; break;
            case "NavRouteClear": Route.Clear(); JumpsLeft = 0; break;
            case "FSDTarget": JumpsLeft = (int)Number(e, "RemainingJumpsInRoute"); break;

            case "CarrierStats":
                if (Text(e, "CarrierType") != "SquadronCarrier") { CarrierCallsign = Text(e, "Callsign"); CarrierName = Text(e, "Name"); }
                break;
            case "MiningRefined": LastMined = Time(e); break;
            case "ScanOrganic": LastOrganic = Time(e); break;
            case "Music":
                Music = Text(e, "MusicTrack");
                if (Music == "MainMenu") Menu = true;
                break;
            case "Shutdown": Menu = true; break;
        }
    }

    void Reset()
    {
        Menu = true;
        Commander = GameMode = Ship = ShipName = System = Body = Station = StationType = Near = Settlement = JumpTarget = Vehicle = Music = "";
        Route.Clear();
        JumpsLeft = 0;
        LastMined = LastOrganic = DateTime.MinValue;
        Missions.Clear();
        _site = _dockedMarket = 0;
        SiteName = "";
    }

    public void ApplyStatus(JsonElement e)
    {
        Flags = Number(e, "Flags");
        Flags2 = Number(e, "Flags2");
        StatusBody = Text(e, "BodyName");
    }

    public bool Has(int bit) => (Flags >> bit & 1) == 1;
    public bool Has2(int bit) => (Flags2 >> bit & 1) == 1;
}

/// <summary>Transforme l'état d'Elite en présence Discord.</summary>
public static class ElitePresence
{
    public static Presence Build(EliteState s, Config cfg, DateTime now, DateTime? gameStart)
    {
        var c = cfg.Elite;
        var p = Presence.For(cfg, c);
        bool where = c.ShowLocation;
        string body = s.StatusBody.Length > 0 ? s.StatusBody : s.Body;

        string At(string action, string place) => where && place.Length > 0 ? $"{action} · {place}" : action;

        // Status.json vide (chargement) : le journal suffit pour savoir si on est amarré
        bool known = s.Flags != 0 || s.Flags2 != 0;
        bool docked = known ? s.Has(0) : s.Station.Length > 0;
        bool hyperspace = s.Has(30);

        if (s.Has2(0))   // à pied
        {
            // Tant que le vaisseau n'a pas décollé, on est dans la station (ou le porte-vaisseaux) où il est amarré
            bool inStation = s.Station.Length > 0;
            string place = inStation ? StationLabel(s) : s.Settlement.Length > 0 ? s.Settlement : body;
            p.Details = At((now - s.LastOrganic).TotalMinutes < 5 && !inStation ? "🧬 Exobiologie" : "🚶 À pied", place);
        }
        else if (s.Has(26)) p.Details = At("🚙 En " + (s.Vehicle.Length > 0 ? s.Vehicle : "VRS"), body);
        else if (hyperspace) p.Details = where && s.JumpTarget.Length > 0 ? $"🌌 Saut vers {s.JumpTarget}" : "🌌 En hyperespace";
        else if (s.Has2(1)) p.Details = "🚕 En navette";
        else if (docked) p.Details = At("⚓ Amarré", StationLabel(s));
        else if (s.Has(4)) p.Details = "🚀 En super-navigation";
        else if (s.Has(1)) p.Details = At("🪐 Posé", s.Settlement.Length > 0 ? s.Settlement : body);
        else if (s.Music.StartsWith("Combat_", StringComparison.Ordinal)) p.Details = At("⚔️ En combat", s.Near.Length > 0 ? s.Near : body);
        else if ((now - s.LastMined).TotalMinutes < 3) p.Details = At("⛏️ Minage", body);
        else if (s.Has(25)) p.Details = At("🛩️ Dans un chasseur", body);
        else if (s.Has(21)) p.Details = At("🪐 Survol", body);
        else p.Details = At("🚀 En vol", s.Near.Length > 0 ? s.Near : body);

        var st = new List<string>();
        if (where && s.System.Length > 0) st.Add(s.System);
        if (c.ShowShip && s.Ship.Length > 0 && !s.Has2(1)) st.Add(s.Ship);
        if (where && c.ShowRoute && RouteLabel(s) is { } route) st.Add(route);
        p.State = st.Count > 0 ? string.Join(" · ", st) : null;

        var lt = new List<string>();
        if (c.ShowCommander && s.Commander.Length > 0) lt.Add("CMDR " + s.Commander);
        if (c.ShowShip && s.ShipName.Length > 0) lt.Add($"« {s.ShipName} »");
        if (s.GameMode is "Open" or "Solo" or "Group")
            lt.Add(s.GameMode switch { "Open" => "Jeu ouvert", "Solo" => "Solo", _ => "Groupe privé" });
        if (s.Has(7)) lt.Add("En escadrille");
        p.LargeText = lt.Count > 0 ? string.Join(" · ", lt) : null;

        if (c.ShowMissions)
        {
            if (s.HasSite)
                p.Pages.Add((where && s.SiteName.Length > 0 ? "🏗️ Chantier : " + s.SiteName : "🏗️ Chantier de colonisation", $"Avancement {Math.Floor(s.SiteProgress * 100)} %"));
            if (s.Missions.Count > 0)
            {
                var (name, to) = s.Missions.Values.LastOrDefault(m => m.Name.Length > 0);
                string count = s.Missions.Count == 1 ? "📋 1 mission en cours" : $"📋 {s.Missions.Count} missions en cours";
                if (s.Missions.Count == 1 && name != null) p.Pages.Add(("📋 " + name, where && to.Length > 0 ? "→ " + to : null));
                else p.Pages.Add((count, name));
            }
        }
        if (c.ShowCommander && s.Commander.Length > 0)
            p.Pages.Add(("👨‍🚀 CMDR " + s.Commander, lt.Count > 1 ? string.Join(" · ", lt.Skip(1)) : null));

        if (cfg.ShowTimer && gameStart.HasValue) p.Start = Presence.Unix(gameStart.Value);
        return p;
    }

    static string StationLabel(EliteState s)
    {
        if (s.StationType != "FleetCarrier") return s.Station;
        // Le nom d'un porte-vaisseaux n'est connu que pour le sien ; pour les autres, seulement l'immatriculation
        bool own = s.CarrierName.Length > 0 && s.Station == s.CarrierCallsign;
        return "porte-vaisseaux " + (own ? s.CarrierName : s.Station);
    }

    static string? RouteLabel(EliteState s)
    {
        if (s.Route.Count < 2) return null;
        string dest = s.Route[^1];
        if (dest == s.System) return null;
        int here = s.Route.IndexOf(s.System);
        int left = here >= 0 ? s.Route.Count - 1 - here : s.JumpsLeft;
        return left > 0 ? $"{left} saut{(left > 1 ? "s" : "")} → {dest}" : null;
    }
}

/// <summary>Voyage factice pour « Aperçu sans le jeu ».</summary>
static class EliteDemo
{
    public static EliteState Travel()
    {
        var s = new EliteState
        {
            Menu = false, Commander = "Jameson", GameMode = "Open", Ship = "Krait Phantom", System = "Sol",
            Flags = 1L << 24 | 1L << 4 | 1L << 3,
        };
        s.Route.AddRange(new[] { "Sol", "Alpha Centauri", "Barnard's Star", "Shinrarta Dezhra" });
        return s;
    }
}
