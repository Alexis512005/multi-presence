using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MultiPresence;

public sealed class ButtonConfig
{
    public string Label { get; set; } = "";
    public string Url { get; set; } = "";
}

/// <summary>Réglages communs à tous les jeux.</summary>
public abstract class GameConfig
{
    [JsonPropertyOrder(-4)]
    public bool Enabled { get; set; } = true;
    /// <summary>Nom affiché après « Joue à ». Vide = nom de l'application sur le portail Discord.</summary>
    [JsonPropertyOrder(-3)]
    public string Name { get; set; } = "";
    /// <summary>Image du portail Discord (Art Assets) ou adresse https://…</summary>
    [JsonPropertyOrder(-2)]
    public string Image { get; set; } = "";
    [JsonPropertyOrder(-1)]
    public string Process { get; set; } = "";
}

public sealed class F1Config : GameConfig
{
    public int UdpPort { get; set; } = 20777;
    public List<string> ForwardTo { get; set; } = new();
    public bool ShowFlags { get; set; } = true;
    public bool ShowPosition { get; set; } = true;
    public bool ShowLapTimes { get; set; } = true;
    public bool ShowTyres { get; set; } = true;
    public bool ShowTeam { get; set; } = true;
    public bool ShowWeather { get; set; } = true;
    /// <summary>Vitesse de pointe de la session, dans le carrousel.</summary>
    public bool ShowSpeed { get; set; } = true;

    public F1Config() { Name = "F1 24"; Image = "https://cdn.cloudflare.steamstatic.com/steam/apps/2488620/library_600x900.jpg"; Process = "F1_24"; }
}

/// <summary>F1 25. Le port, le renvoi et les « show… » sont ceux de la section f1 : les deux jeux partagent la télémétrie.</summary>
public sealed class F125Config : GameConfig
{
    public F125Config()
    {
        Name = "F1 25";
        Image = "https://cdn.discordapp.com/app-icons/1376968272905371698/472b9ba9862745a7d0fc65596fdb6e47.png?size=512";
        Process = "F1_25";
    }
}

public sealed class EliteConfig : GameConfig
{
    /// <summary>Dossier du journal, si ce n'est pas celui par défaut (Parties enregistrées).</summary>
    public string JournalDir { get; set; } = "";
    /// <summary>false : ni système, ni planète, ni station, ni destination.</summary>
    public bool ShowLocation { get; set; } = true;
    public bool ShowRoute { get; set; } = true;
    public bool ShowShip { get; set; } = true;
    public bool ShowCommander { get; set; } = true;
    /// <summary>Pages « mission » et « chantier » du carrousel.</summary>
    public bool ShowMissions { get; set; } = true;

    public EliteConfig()
    {
        Name = "Elite Dangerous";
        Image = "https://cdn.cloudflare.steamstatic.com/steam/apps/359320/library_600x900.jpg";
        Process = "EliteDangerous64";
    }
}

public sealed class TruckConfig : GameConfig
{
    /// <summary>Adresse d'un service JSON de télémétrie. Vide = plugin lu directement, sinon :6969 puis :25555.</summary>
    public string TelemetryUrl { get; set; } = "";
    public bool ShowJob { get; set; } = true;
    public bool ShowTruck { get; set; } = true;
    public bool ShowSpeed { get; set; } = true;
}

public sealed class HogwartsConfig : GameConfig
{
    /// <summary>Dossier SaveGames, s'il n'est pas dans %LOCALAPPDATA%\Hogwarts Legacy\Saved.</summary>
    public string SaveDir { get; set; } = "";
    public bool ShowPlace { get; set; } = true;
    public bool ShowQuest { get; set; } = true;
    public bool ShowCharacter { get; set; } = true;

    public HogwartsConfig()
    {
        Name = "Hogwarts Legacy";
        Image = "https://cdn.cloudflare.steamstatic.com/steam/apps/990080/library_600x900.jpg";
        Process = "HogwartsLegacy";
    }
}

public sealed class BladeConfig : GameConfig
{
    /// <summary>Journal Unity du jeu, s'il n'est pas dans AppData\LocalLow\Warpfrog\BladeAndSorcery.</summary>
    public string LogFile { get; set; } = "";
    /// <summary>Dossier des personnages (*.chr), s'il n'est pas dans Documents\My Games\BladeAndSorcery\Saves\Default.</summary>
    public string SaveDir { get; set; } = "";
    public bool ShowLevel { get; set; } = true;
    public bool ShowMode { get; set; } = true;
    public bool ShowStats { get; set; } = true;

    public BladeConfig()
    {
        Name = "Blade & Sorcery";
        Image = "https://cdn.cloudflare.steamstatic.com/steam/apps/629730/library_600x900.jpg";
        Process = "BladeAndSorcery";
    }
}

public sealed class StarCitizenConfig : GameConfig
{
    /// <summary>Game.log du jeu, si l'appli ne le trouve pas par le journal du lanceur RSI.</summary>
    public string LogFile { get; set; } = "";
    /// <summary>false : ni lieu, ni cap, ni système.</summary>
    public bool ShowLocation { get; set; } = true;
    public bool ShowShip { get; set; } = true;
    /// <summary>Page « contrat » du carrousel.</summary>
    public bool ShowContracts { get; set; } = true;

    public StarCitizenConfig()
    {
        Name = "Star Citizen";
        Image = "https://cdn.discordapp.com/app-icons/452295596917784577/51c6fafaf59d927a239fdddce13c5f78.png?size=512";
        Process = "StarCitizen";
    }
}

/// <summary>Jeu reconnu à son programme, sans détail particulier. Process accepte plusieurs noms (virgules) et *.</summary>
public sealed class OtherGameConfig : GameConfig
{
    public string Text { get; set; } = "";
}

/// <summary>Réglages lus dans config.json (créé au premier lancement). Explications : README.md.</summary>
public sealed class Config
{
    [JsonPropertyName("_aide")]
    public string Aide { get; set; } = HelpText;

    public string DiscordAppId { get; set; } = "";
    public bool ShowTimer { get; set; } = true;
    public bool ShowInMenus { get; set; } = true;
    /// <summary>Durée de chaque page du carrousel (infos de base, mission…). 0 = pas de carrousel.</summary>
    public int CarouselSeconds { get; set; } = 30;
    public List<ButtonConfig> Buttons { get; set; } = new() { new ButtonConfig { Label = "Regarder le live", Url = "" } };

    public F1Config F1 { get; set; } = new();
    public F125Config F125 { get; set; } = new();
    public EliteConfig Elite { get; set; } = new();
    public TruckConfig Ets2 { get; set; } = new()
    {
        Name = "Euro Truck Simulator 2",
        Image = "https://cdn.cloudflare.steamstatic.com/steam/apps/227300/library_600x900.jpg",
        Process = "eurotrucks2",
    };
    public TruckConfig Ats { get; set; } = new()
    {
        Name = "American Truck Simulator",
        Image = "https://cdn.cloudflare.steamstatic.com/steam/apps/270880/library_600x900.jpg",
        Process = "amtrucks",
    };
    public HogwartsConfig Hogwarts { get; set; } = new();
    public BladeConfig Blade { get; set; } = new();
    public StarCitizenConfig StarCitizen { get; set; } = new();
    /// <summary>Autres jeux, par identifiant. On peut en ajouter dans config.json.</summary>
    public Dictionary<string, OtherGameConfig> Others { get; set; } = new()
    {
        ["jediFallenOrder"] = Steam("Star Wars Jedi: Fallen Order", 1172380, "starwarsjedifallenorder"),
        ["jediSurvivor"] = Steam("Star Wars Jedi: Survivor", 1774580, "JediSurvivor"),
        ["galacticRacer"] = new() { Name = "Star Wars: Galactic Racer", Process = "SWGR-Win64-Shipping, SWGR", Text = "En jeu", Image = "https://cdn.discordapp.com/app-icons/1558690808205414410/78d391e39b8cd75dc4f95f29ce1cfdfa.png?size=512" },
        ["x4Foundations"] = new() { Name = "X4: Foundations", Process = "X4", Text = "En jeu", Image = "https://cdn.discordapp.com/app-icons/1124352539580711073/acd13c7950925fd242608284caabd041.png?size=512" },
        ["sniperElite"] = Sniper("Sniper Elite", 3700, "SniperElite"),
        ["sniperEliteV2"] = Sniper("Sniper Elite V2", 63380, "SniperEliteV2"),
        ["sniperEliteV2Remastered"] = Sniper("Sniper Elite V2 Remastered", 728740, "SEV2_Remastered"),
        ["sniperElite3"] = Sniper("Sniper Elite 3", 238090, "SniperElite3*"),
        ["sniperElite4"] = Sniper("Sniper Elite 4", 312660, "SniperElite4*"),
        ["sniperElite5"] = Sniper("Sniper Elite 5", 1029690, "sniper5_*, sniperelite5"),
        ["sniperEliteResistance"] = Sniper("Sniper Elite: Resistance", 2169200, "sniperresistance*"),
        ["sniperEliteVR"] = Sniper("Sniper Elite VR", 752480, "SniperEliteVR"),
        ["naziZombieArmy"] = Sniper("Sniper Elite: Nazi Zombie Army", 227100, "NZA"),
        ["naziZombieArmy2"] = Sniper("Sniper Elite: Nazi Zombie Army 2", 247910, "NZA2, ZA2"),
        ["sniperGhostWarrior"] = Sniper("Sniper: Ghost Warrior", 34830, "Sniper_x86"),
        ["sniperGhostWarrior2"] = Sniper("Sniper Ghost Warrior 2", 34870, "SniperGhostWarrior2"),
        ["sniperGhostWarrior3"] = Sniper("Sniper Ghost Warrior 3", 368070, "SGW3"),
        ["sniperGhostWarriorContracts"] = Sniper("Sniper Ghost Warrior Contracts", 973580, "SGWContracts"),
        ["sniperGhostWarriorContracts2"] = Sniper("Sniper Ghost Warrior Contracts 2", 1338770, "SGWContracts2"),
    };

    static OtherGameConfig Sniper(string name, int steamApp, string process) => Steam(name, steamApp, process, "🎯 En jeu");

    static OtherGameConfig Steam(string name, int steamApp, string process, string text = "En jeu") => new()
    {
        Name = name, Process = process, Text = text,
        Image = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{steamApp}/library_600x900.jpg",
    };

    /// <summary>Le fichier lu datait de la version « F1 24 seulement ».</summary>
    [JsonIgnore]
    public bool Migrated { get; private set; }
    [JsonIgnore]
    public List<string> NewSections { get; private set; } = new();

    const string HelpText = "Réglages de Multi Presence, expliqués dans README.md. Ils s'appliquent dès que tu enregistres ce fichier.";

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        // Un réglage absent d'une section garde sa valeur par défaut (nom, image… propres à chaque jeu)
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Replace,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // Ancien réglage (à la racine) → réglage de la section « f1 »
    static readonly (string Old, string New)[] FlatF1Keys =
    {
        ("udpPort", "udpPort"), ("forwardTo", "forwardTo"), ("gameProcess", "process"), ("largeImage", "image"),
        ("showFlags", "showFlags"), ("showPosition", "showPosition"), ("showLapTimes", "showLapTimes"),
        ("showTyres", "showTyres"), ("showTeam", "showTeam"), ("showWeather", "showWeather"),
    };

    /// <summary>Au démarrage : crée le fichier s'il manque, convertit l'ancien format ; s'il est illisible, prend les réglages par défaut.</summary>
    public static Config Load(string path)
    {
        if (!File.Exists(path))
        {
            var fresh = new Config();
            try { fresh.Save(path); AppLog.Write($"Réglages créés : {path}"); }
            catch (Exception e) { AppLog.Write($"⚠️ Impossible de créer {path} : {e.Message}"); }
            return fresh;
        }
        var cfg = TryRead(path, out var error);
        if (cfg == null)
        {
            AppLog.Write($"⚠️ config.json illisible ({error}) : réglages par défaut en attendant.");
            return new Config();
        }
        if (!cfg.Migrated && cfg.NewSections.Count > 0)
        {
            try
            {
                File.Copy(path, path + ".bak", true);
                cfg.Save(path);
                AppLog.Write($"Réglages complétés ({string.Join(", ", cfg.NewSections)}), ancienne version gardée dans config.json.bak");
            }
            catch (Exception e) { AppLog.Write($"⚠️ config.json n'a pas pu être complété : {e.Message}"); }
        }
        if (cfg.Migrated)
        {
            try
            {
                File.Copy(path, path + ".bak", true);
                cfg.Save(path);
                AppLog.Write("Réglages convertis pour plusieurs jeux (ancienne version gardée dans config.json.bak)");
            }
            catch (Exception e) { AppLog.Write($"⚠️ Conversion de config.json impossible à enregistrer : {e.Message}"); }
        }
        return cfg;
    }

    /// <summary>null (et l'erreur) si le fichier est invalide.</summary>
    public static Config? TryRead(string path, out string? error)
    {
        error = null;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs);
                return Parse(reader.ReadToEnd());
            }
            catch (IOException) when (attempt < 5) { Thread.Sleep(150); }   // fichier en cours d'écriture
            catch (Exception e) { error = e.Message; return null; }
        }
    }

    static Config Parse(string text)
    {
        var root = JsonNode.Parse(text, new JsonNodeOptions { PropertyNameCaseInsensitive = true },
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
            ?? throw new JsonException("le fichier doit commencer par {");

        bool migrated = false;
        if (root["f1"] == null && FlatF1Keys.Any(k => root.ContainsKey(k.Old)))
        {
            var f1 = new JsonObject();
            foreach (var (old, key) in FlatF1Keys)
                if (root.ContainsKey(old)) { var v = root[old]; root.Remove(old); f1[key] = v; }
            // Ancienne valeur par défaut : elle dépendait d'une image à envoyer sur le portail Discord
            if (f1["image"] is JsonValue image && image.TryGetValue(out string? name) && name == "f1_24") f1.Remove("image");
            root["f1"] = f1;
            root.Remove("_aide");
            migrated = true;
        }

        // Fusion avec les valeurs par défaut, section par section
        var merged = JsonSerializer.SerializeToNode(new Config(), Json)!.AsObject();
        foreach (var (key, value) in root.ToList())
        {
            var target = merged.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (target.Key == null || value == null) continue;
            if (target.Value is JsonObject section && value is JsonObject given)
            {
                foreach (var (k, v) in given.ToList())
                {
                    var name = section.FirstOrDefault(p => p.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Key;
                    if (v == null) continue;
                    if (name != null && section[name] is JsonObject game && v is JsonObject fields)   // un jeu de « others »
                    {
                        foreach (var (field, x) in fields.ToList())
                            if (x != null) game[game.FirstOrDefault(p => p.Key.Equals(field, StringComparison.OrdinalIgnoreCase)).Key ?? field] = x.DeepClone();
                    }
                    else if (name != null) section[name] = v.DeepClone();
                    else if (target.Key == "others" && v is JsonObject) section[k] = v.DeepClone();   // jeu ajouté par l'utilisateur
                }
            }
            else merged[target.Key] = value.DeepClone();
        }
        var cfg = merged.Deserialize<Config>(Json)!;
        cfg.Migrated = migrated;
        // Jeu ajouté depuis : sa section est écrite dans le fichier pour qu'on puisse la régler
        cfg.NewSections = merged.Where(p => p.Key != "_aide" && !root.Any(r => r.Key.Equals(p.Key, StringComparison.OrdinalIgnoreCase)))
            .Select(p => p.Key).ToList();
        if (root["others"] is JsonObject known && merged["others"] is JsonObject all)
            cfg.NewSections.AddRange(all.Where(p => !known.Any(k => k.Key.Equals(p.Key, StringComparison.OrdinalIgnoreCase))).Select(p => p.Key));
        return cfg;
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
}
