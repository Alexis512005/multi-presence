using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MultiPresence;

/// <summary>
/// Star Wars: Galactic Racer : le jeu note en direct ses étapes (« breadcrumbs » du rapporteur d'erreurs Sentry, au format
/// MessagePack) : carte chargée, compte à rebours, course, résultats. Deux fichiers se relaient, une centaine d'étapes chacun.
/// La place et le record viennent des sauvegardes (GalacticSaves), un peu après l'arrivée ; la place pendant la course n'est écrite nulle part.
/// </summary>
public sealed class GalacticRacer : IGameDetails
{
    readonly string _root;
    GalacticSaves _saves;
    GalacticResult? _result;
    State _s = new();
    DateTime? _session;
    DateTime _next, _seen, _fileTime;

    public GalacticRacer(string? root = null)
    {
        _root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarWarsGalacticRacer");
        _saves = new GalacticSaves(_root);
    }

    public GameDetails? Read(DateTime? gameStart, DateTime now)
    {
        if (gameStart != _session) { _session = gameStart; _s = new State(); _saves = new GalacticSaves(_root); _result = null; _next = _fileTime = DateTime.MinValue; _seen = gameStart ?? DateTime.MaxValue; }
        if (gameStart is not { } start || now < _next) return Describe(_s, _result);
        _next = now.AddSeconds(2);
        try
        {
            if (!Directory.Exists(_root)) return null;
            var files = new DirectoryInfo(_root).EnumerateFiles("__sentry-breadcrumb*", SearchOption.AllDirectories).Where(f => f.LastWriteTimeUtc >= start).ToList();
            var newest = files.Count == 0 ? DateTime.MinValue : files.Max(f => f.LastWriteTimeUtc);
            if (newest > _fileTime)
            {
                var steps = new List<(DateTime Time, string Kind, string Value)>();
                foreach (var f in files)
                {
                    using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    var data = new byte[fs.Length];
                    int n = fs.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);
                    steps.AddRange(Steps(data.AsSpan(0, n)));
                }
                foreach (var (time, kind, value) in steps.Where(s => s.Time > _seen).OrderBy(s => s.Time))
                {
                    var race = _s.RaceMapAt;
                    _s.Apply(kind, value, time);
                    if (_s.RaceMapAt != race) _saves.RaceStarted(time);
                    _seen = time;
                }
                _fileTime = newest;
            }
            _saves.Refresh(now);
            _result = _s.Finished && Planet(_s.RaceMap) is { } planet ? _saves.Result(planet.Code) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Describe(_s, _result);
    }

    public sealed class State
    {
        public string Map = "";
        public string Stage = "";
        public bool Online, Paused;
        /// <summary>Dernière course chargée, et quand. Le paddock et les menus n'en sont pas.</summary>
        public string RaceMap = "";
        public DateTime RaceMapAt;
        /// <summary>Feu vert de la course en cours.</summary>
        public DateTime? RaceStart;
        /// <summary>La dernière course chargée est allée jusqu'à l'arrivée.</summary>
        public bool Finished;

        // En multijoueur, les étapes s'appellent « ESimpleRaceGameModeState::Racing » ; en solo, « Racing » tout court
        static readonly HashSet<string> SoloStages = new(StringComparer.Ordinal)
        {
            "WaitForPlayersToArrive", "WaitForLevelToLoad", "WaitForClientsToBeReady", "IntroSequence", "PrepareForEventStart",
            "IgnitionSequence", "Countdown", "RollingStart", "RollingRestart", "Racing", "Outro", "RollingOutro", "Results", "Leaving",
        };

        public void Apply(string kind, string value, DateTime time = default)
        {
            if (kind == "Map")
            {
                Map = value;
                Stage = "";
                Paused = false;
                RaceStart = null;
                if (value.Contains("FrontEnd", StringComparison.OrdinalIgnoreCase)) Online = false;
                else if (!value.Contains("Paddock", StringComparison.OrdinalIgnoreCase)) (RaceMap, RaceMapAt, Finished) = (value, time, false);
                return;
            }
            if (value == "InProgress_Paused") Paused = true;
            else if (value.StartsWith("InProgress_InHud", StringComparison.Ordinal)) Paused = false;
            int sep = value.IndexOf("GameModeState::", StringComparison.Ordinal);
            if (sep < 0 && !SoloStages.Contains(value)) return;
            string stage = sep < 0 ? value : value[(sep + 15)..];
            if (stage.StartsWith("Pvp", StringComparison.Ordinal)) Online = true;
            Stage = stage;
            if (stage != "Racing") Paused = false;
            if (stage == "Racing") RaceStart ??= time == default ? null : time;
            else if (stage is "PrepareForEventStart" or "Leaving" or "Outro") RaceStart = null;
            if (stage is "Outro" or "RollingOutro") Finished = true;
        }
    }

    // Noms de code des planètes, reconnus à leurs décors : usines d'acide = Sentinel I, monastère = Ando Prime, Ravager = Jakku…
    static readonly Dictionary<string, (string Name, string Code)> Planets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Corgi"] = ("Ando Prime", "COR"), ["Dalmatian"] = ("Lantaana", "DAL"), ["Husky"] = ("Sentinel I", "HSK"), ["Mastiff"] = ("Jakku", "MAS"),
        ["Spaniel"] = ("Crait", "SPA"), ["Beagle"] = ("Tatooine", "BGL"), ["Whippet"] = ("Derven Acos", "WHP"),
    };

    static (string Name, string Code)? Planet(string map) =>
        Regex.Match(map, "^L_([A-Za-z]+)_") is { Success: true } m && Planets.TryGetValue(m.Groups[1].Value, out var p) ? p : null;

    public static string Time(double seconds)
    {
        var t = TimeSpan.FromMilliseconds(Math.Round(seconds * 1000));
        return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds:000}";
    }

    public static GameDetails? Describe(State s, GalacticResult? result = null)
    {
        if (s.Map.Length == 0 && s.Stage.Length == 0) return null;
        var m = Regex.Match(s.Map, "^L_([A-Za-z]+)_(.+)$");
        string? planet = Planet(s.Map)?.Name;
        string kind = m.Success ? m.Groups[2].Value : "";
        string? score = result == null ? null : result.Place > 0 ? $"P{result.Place}" : (result.NewBest ? "nouveau record " : "record ") + Time(result.Best);
        string? last = score == null || Planet(s.RaceMap) is not { } raced ? null : $"Dernière course : {raced.Name}, {score}";
        if (s.Map.Contains("FrontEnd", StringComparison.OrdinalIgnoreCase)) return new GameDetails("Dans les menus", last) { Menu = true };

        string on = planet != null ? " · " + planet : "";
        bool paddock = kind.StartsWith("Paddock", StringComparison.OrdinalIgnoreCase);
        string line1 = paddock ? "🔧 Au paddock" + on
            : s.Paused ? "⏸️ En pause" + on
            : s.Paused ? "⏸️ En pause" + on
            : s.Stage switch
            {
                "Racing" or "InRacePhase" => "🏁 En course" + on,
                "Countdown" or "IgnitionSequence" or "PrepareForEventStart" or "RollingStart" or "RollingRestart" => "🚦 Sur la ligne de départ" + on,
                "Outro" or "RollingOutro" or "Results" or "PostRacePhase" or "PostTourFlow" => "🏆 Course terminée" + on,
                _ when s.Stage.StartsWith("Pvp", StringComparison.Ordinal) && s.Stage != "PvpLaunchEvent" => "🏆 Course terminée" + on,
                _ => planet != null ? "🪐 " + planet : "En jeu",
            };
        var line2 = new List<string>();
        if (paddock && last != null) line2.Add(last);
        else if (score != null) line2.Add(result!.Place > 0 ? "Arrivée " + score : "⏱️ " + char.ToUpper(score[0]) + score[1..]);
        if (kind.StartsWith("Plane", StringComparison.OrdinalIgnoreCase)) line2.Add("Podracers");
        if (s.Online) line2.Add("Multijoueur");
        return new GameDetails(line1, line2.Count == 0 ? null : string.Join(" · ", line2)) { Since = s.Stage == "Racing" ? s.RaceStart : null };
    }

    /// <summary>Étapes utiles d'un fichier. Une fin tronquée (écriture en cours) est ignorée.</summary>
    public static List<(DateTime Time, string Kind, string Value)> Steps(ReadOnlySpan<byte> b)
    {
        var steps = new List<(DateTime, string, string)>();
        int i = 0;
        try
        {
            while (i < b.Length)
            {
                if (Unpack(b, ref i, 0) is not Dictionary<string, object?> step) continue;
                if (step.GetValueOrDefault("data") is not Dictionary<string, object?> data || step.GetValueOrDefault("timestamp") is not string stamp
                    || !DateTime.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var time)) continue;
                if (data.GetValueOrDefault("Map") is string map) steps.Add((time, "Map", map));
                else if (data.GetValueOrDefault("New") is string state) steps.Add((time, "State", state.Trim()));
            }
        }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or InvalidDataException) { }
        return steps;
    }

    static object? Unpack(ReadOnlySpan<byte> b, ref int i, int depth)
    {
        if (depth > 20) throw new InvalidDataException();
        int c = b[i++];
        if (c < 0x80) return (long)c;
        if (c >= 0xe0) return (long)(c - 256);
        if (c < 0x90) return Map(b, ref i, c & 15, depth);
        if (c < 0xa0) return List(b, ref i, c & 15, depth);
        if (c < 0xc0) return Text(b, ref i, c & 31);
        switch (c)
        {
            case 0xc0: return null;
            case 0xc2: case 0xc3: return c == 0xc3;
            case 0xc4: case 0xd9: return Text(b, ref i, (int)Number(b, ref i, 1));
            case 0xc5: case 0xda: return Text(b, ref i, (int)Number(b, ref i, 2));
            case 0xc6: case 0xdb: return Text(b, ref i, checked((int)Number(b, ref i, 4)));
            case 0xca: i += 4; return null;
            case 0xcb: i += 8; return null;
            case >= 0xcc and <= 0xcf: return Number(b, ref i, 1 << (c - 0xcc));
            case >= 0xd0 and <= 0xd3: return Number(b, ref i, 1 << (c - 0xd0));
            case 0xdc: return List(b, ref i, (int)Number(b, ref i, 2), depth);
            case 0xde: return Map(b, ref i, (int)Number(b, ref i, 2), depth);
            default: throw new InvalidDataException();
        }
    }

    static long Number(ReadOnlySpan<byte> b, ref int i, int size)
    {
        var s = b.Slice(i, size);
        i += size;
        return size switch { 1 => s[0], 2 => BinaryPrimitives.ReadUInt16BigEndian(s), 4 => BinaryPrimitives.ReadUInt32BigEndian(s), _ => BinaryPrimitives.ReadInt64BigEndian(s) };
    }

    static string Text(ReadOnlySpan<byte> b, ref int i, int length)
    {
        var s = Encoding.UTF8.GetString(b.Slice(i, length));
        i += length;
        return s;
    }

    static object List(ReadOnlySpan<byte> b, ref int i, int count, int depth)
    {
        for (int k = 0; k < count; k++) Unpack(b, ref i, depth + 1);
        return true;   // aucune liste n'est utilisée
    }

    static Dictionary<string, object?> Map(ReadOnlySpan<byte> b, ref int i, int count, int depth)
    {
        var d = new Dictionary<string, object?>();
        for (int k = 0; k < count; k++)
        {
            string key = Unpack(b, ref i, depth + 1) as string ?? "";
            d[key] = Unpack(b, ref i, depth + 1);
        }
        return d;
    }
}
