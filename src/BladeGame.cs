using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MultiPresence;

/// <summary>
/// Blade &amp; Sorcery : le niveau chargé vient du journal Unity (Player.log), ses noms français des données du jeu
/// (bas.jsondb), les statistiques de la sauvegarde du personnage.
/// </summary>
public sealed class BladeGame : IGame
{
    readonly ProcessWatcher _process = new("Blade & Sorcery");
    Config _cfg = new();
    BladeState _s = new();
    BladeNames? _names;
    string? _log;
    long _offset;
    DateTime _nextLogScan, _nextSaveScan, _saveTime;
    string? _saveFile;
    bool _wasRunning;

    static readonly Regex LoadLevel = new(@": Load level (\S+)(?: using mode (\S+))?\s*$", RegexOptions.Compiled);

    public void Configure(Config cfg)
    {
        _cfg = cfg;
        _process.SetName(cfg.Blade.Process);
        _names = null;
        _nextLogScan = _nextSaveScan = DateTime.MinValue;
    }

    public GameView Tick(DateTime now)
    {
        _process.Check(now);
        if (!_process.Running)
        {
            if (_wasRunning) { _s = new BladeState(); _log = null; _names = null; _saveFile = null; }
            _wasRunning = false;
            return new GameView(false, null, null, "Blade & Sorcery : jeu fermé");
        }
        _wasRunning = true;

        _names ??= BladeNames.Load(_cfg.Blade.Process);
        if (now >= _nextLogScan) { _nextLogScan = now.AddSeconds(2); ReadLog(); }
        if (now >= _nextSaveScan) { _nextSaveScan = now.AddSeconds(10); ReadSave(); }

        var c = _cfg.Blade;
        if (_s.Level.Length == 0 || _s.Level.Equals("MainMenu", StringComparison.OrdinalIgnoreCase))
        {
            var menus = _cfg.ShowInMenus ? Presence.Menus(_cfg, c, _process.Started) : null;
            return new GameView(true, _process.Started, menus, _log == null ? "Blade & Sorcery : journal introuvable" : "Blade & Sorcery : dans les menus");
        }
        return new GameView(true, _process.Started, BladePresence.Build(_s, _names, _cfg, _process.Started), "Blade & Sorcery : en jeu");
    }

    void ReadLog()
    {
        string path = LogPath();
        var info = new FileInfo(path);
        // Le jeu recrée Player.log à chaque lancement : un fichier plus ancien est celui de la partie précédente
        if (!info.Exists || (_process.Started is { } start && info.LastWriteTimeUtc < start.AddMinutes(-1))) return;
        if (_log != path) { _log = path; _offset = 0; _s.Level = _s.Mode = ""; AppLog.Write($"Blade & Sorcery : lecture de {path}"); }

        byte[] data;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < _offset) { _offset = 0; _s.Level = _s.Mode = ""; }
            if (fs.Length == _offset) return;
            fs.Seek(_offset, SeekOrigin.Begin);
            data = new byte[fs.Length - _offset];
            fs.ReadExactly(data);
        }
        catch (IOException) { return; }

        int end = Array.LastIndexOf(data, (byte)'\n');
        if (end < 0) return;
        _offset += end + 1;
        // Seules les lignes de chargement de niveau comptent : inutile de tout décoder
        var text = Encoding.UTF8.GetString(data, 0, end + 1);
        int i = 0;
        while ((i = text.IndexOf(": Load level ", i, StringComparison.Ordinal)) >= 0)
        {
            int lineEnd = text.IndexOf('\n', i);
            var m = LoadLevel.Match(text[i..(lineEnd < 0 ? text.Length : lineEnd)]);
            if (m.Success)
            {
                _s.Level = m.Groups[1].Value;
                _s.Mode = m.Groups[2].Success ? m.Groups[2].Value : "";
            }
            i += 13;
        }
    }

    string LogPath()
    {
        if (!string.IsNullOrWhiteSpace(_cfg.Blade.LogFile)) return _cfg.Blade.LogFile.Trim();
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Warpfrog", "BladeAndSorcery", "Player.log");
    }

    // Le personnage joué est celui dont la sauvegarde est la plus récente (écrite en quittant un niveau)
    void ReadSave()
    {
        if (!_cfg.Blade.ShowStats) return;
        string dir = string.IsNullOrWhiteSpace(_cfg.Blade.SaveDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "BladeAndSorcery", "Saves", "Default")
            : _cfg.Blade.SaveDir.Trim();
        try
        {
            var latest = new DirectoryInfo(dir).EnumerateFiles("*.chr").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (latest == null || (latest.FullName == _saveFile && latest.LastWriteTimeUtc == _saveTime)) return;
            using var fs = new FileStream(latest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(fs);
            if (doc.RootElement.TryGetProperty("mode", out var mode) && mode.TryGetProperty("saveData", out var sd))
            {
                _s.Kills = sd.TryGetProperty("kills", out var k) && k.TryGetInt32(out int kills) ? kills : -1;
                _s.Deaths = sd.TryGetProperty("deaths", out var d) && d.TryGetInt32(out int deaths) ? deaths : -1;
            }
            _saveFile = latest.FullName;
            _saveTime = latest.LastWriteTimeUtc;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
    }

    public void Dispose() { }
}

public sealed class BladeState
{
    public string Level = "", Mode = "";
    public int Kills = -1, Deaths = -1;
}

/// <summary>Noms français des niveaux et des modes, lus dans les données du jeu installé (et de ses mods).</summary>
public sealed class BladeNames
{
    public readonly Dictionary<string, string> Levels = new(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, string> Modes = new(StringComparer.OrdinalIgnoreCase);

    public static BladeNames Load(string processName)
    {
        var n = new BladeNames();
        try
        {
            string? exe = null;
            foreach (var p in Process.GetProcessesByName(processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName[..^4] : processName))
                using (p) { try { exe ??= p.MainModule?.FileName; } catch { /* accès refusé */ } }
            if (exe == null) return n;
            n.LoadFrom(Path.Combine(Path.GetDirectoryName(exe)!, Path.GetFileNameWithoutExtension(exe) + "_Data", "StreamingAssets"));
        }
        catch (Exception e) { AppLog.Write("Blade & Sorcery : noms des niveaux illisibles : " + e.Message); }
        return n;
    }

    public void LoadFrom(string streamingAssets)
    {
        string db = Path.Combine(streamingAssets, "Default", "bas.jsondb");
        if (File.Exists(db))
            using (var zip = ZipFile.OpenRead(db))
            {
                foreach (var e in zip.Entries)
                {
                    if (!e.Name.StartsWith("Level_", StringComparison.OrdinalIgnoreCase) || !e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                    using var doc = JsonDocument.Parse(e.Open());
                    AddLevel(doc.RootElement);
                }
                if (zip.GetEntry("Texts/Text_French.json") is { } fr)
                {
                    using var doc = JsonDocument.Parse(fr.Open());
                    foreach (var g in doc.RootElement.GetProperty("textGroups").EnumerateArray())
                    {
                        string group = g.GetProperty("id").GetString() ?? "";
                        if (!g.TryGetProperty("texts", out var texts)) continue;
                        foreach (var t in texts.EnumerateArray())
                        {
                            string id = t.GetProperty("id").GetString() ?? "", text = t.TryGetProperty("text", out var v) ? v.GetString() ?? "" : "";
                            if (text.Length == 0) continue;
                            if (group == "Levels" && Levels.ContainsKey(id)) Levels[id] = text;
                            if (group == "Default" && id == "DungeonSandBoxName") Modes["Sandbox"] = text;
                            if (group == "Default" && id == "DungeonCrystalHuntName") Modes["CrystalHunt"] = text;
                            if (group == "Default" && id == "Survival") Modes["Survival"] = text;
                        }
                    }
                }
            }

        // Niveaux ajoutés par des mods : leur nom anglais, faute de mieux
        string mods = Path.Combine(streamingAssets, "Mods");
        if (Directory.Exists(mods))
            foreach (var f in Directory.EnumerateFiles(mods, "Level_*.json", SearchOption.AllDirectories))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(f), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                    AddLevel(doc.RootElement, onlyNew: true);
                }
                catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            }
    }

    void AddLevel(JsonElement l, bool onlyNew = false)
    {
        if (!l.TryGetProperty("id", out var id) || id.GetString() is not { Length: > 0 } key) return;
        if (onlyNew && Levels.ContainsKey(key)) return;
        string name = l.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String ? nm.GetString()! : key;
        Levels[key] = name;
    }
}

public static class BladePresence
{
    public static Presence Build(BladeState s, BladeNames? names, Config cfg, DateTime? gameStart)
    {
        var c = cfg.Blade;
        var p = Presence.For(cfg, c);
        string level = names?.Levels.GetValueOrDefault(s.Level) ?? Humanize(s.Level);
        string icon = s.Level.Equals("Home", StringComparison.OrdinalIgnoreCase) ? "🏠" : s.Level.Equals("Shop", StringComparison.OrdinalIgnoreCase) ? "🛒" : "⚔️";
        p.Details = c.ShowLevel ? $"{icon} {level}" : "⚔️ En jeu";

        string? mode = s.Mode.Length == 0 || s.Mode == "Default" ? null
            : names?.Modes.GetValueOrDefault(s.Mode) ?? (s.Mode switch { "WaveAssault" => "Vagues d'ennemis", "CrystalHunt" => "Chasse aux cristaux", "Survival" => "Survie", _ => Humanize(s.Mode) });
        p.State = c.ShowMode ? mode : null;

        if (c.ShowStats && s.Kills >= 0)
            p.LargeText = $"💀 {s.Kills.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} ennemis vaincus" + (s.Deaths >= 0 ? $" · {s.Deaths} mort{(s.Deaths > 1 ? "s" : "")}" : "");
        if (c.ShowStats && s.Kills > 0)
            p.Pages.Add(($"💀 {s.Kills.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} ennemis vaincus", s.Deaths >= 0 ? $"{s.Deaths} mort{(s.Deaths > 1 ? "s" : "")}" : null));
        if (cfg.ShowTimer && gameStart.HasValue) p.Start = Presence.Unix(gameStart.Value);
        return p;
    }

    static string Humanize(string id) => Regex.Replace(id, "(?<=[a-z])(?=[A-Z])", " ");
}

/// <summary>Partie factice pour « Aperçu sans le jeu ».</summary>
static class BladeDemo
{
    public static BladeNames Names()
    {
        var n = new BladeNames();
        n.Levels["Citadel"] = "Citadelle";
        n.Modes["Survival"] = "Survie";
        return n;
    }

    public static BladeState Fight() => new() { Level = "Citadel", Mode = "Survival", Kills = 1337, Deaths = 12 };
}
