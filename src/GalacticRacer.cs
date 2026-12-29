using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MultiPresence;

/// <summary>
/// Star Wars: Galactic Racer : le jeu note en direct ses étapes (« breadcrumbs » du rapporteur d'erreurs Sentry, au format
/// MessagePack) : carte chargée, compte à rebours, course, résultats. Deux fichiers se relaient, une centaine d'étapes chacun.
/// </summary>
public sealed class GalacticRacer : IGameDetails
{
    readonly string _root;
    State _s = new();
    DateTime? _session;
    DateTime _next, _seen, _fileTime;

    public GalacticRacer(string? root = null) => _root = root
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarWarsGalacticRacer");

    public GameDetails? Read(DateTime? gameStart, DateTime now)
    {
        if (gameStart != _session) { _session = gameStart; _s = new State(); _next = _fileTime = DateTime.MinValue; _seen = gameStart ?? DateTime.MaxValue; }
        if (gameStart is not { } start || now < _next) return Describe(_s);
        _next = now.AddSeconds(2);
        try
        {
            if (!Directory.Exists(_root)) return null;
            var files = new DirectoryInfo(_root).EnumerateFiles("__sentry-breadcrumb*", SearchOption.AllDirectories).Where(f => f.LastWriteTimeUtc >= start).ToList();
            var newest = files.Count == 0 ? DateTime.MinValue : files.Max(f => f.LastWriteTimeUtc);
            if (newest <= _fileTime) return Describe(_s);
            var steps = new List<(DateTime Time, string Kind, string Value)>();
            foreach (var f in files)
            {
                using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var data = new byte[fs.Length];
                int n = fs.ReadAtLeast(data, data.Length, throwOnEndOfStream: false);
                steps.AddRange(Steps(data.AsSpan(0, n)));
            }
            foreach (var (time, kind, value) in steps.Where(s => s.Time > _seen).OrderBy(s => s.Time)) { _s.Apply(kind, value); _seen = time; }
            _fileTime = newest;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Describe(_s);
    }

    public sealed class State
    {
        public string Map = "";
        public string Stage = "";
        public bool Online, Paused;

        // En multijoueur, les étapes s'appellent « ESimpleRaceGameModeState::Racing » ; en solo, « Racing » tout court
        static readonly HashSet<string> SoloStages = new(StringComparer.Ordinal)
        {
            "WaitForPlayersToArrive", "WaitForLevelToLoad", "WaitForClientsToBeReady", "IntroSequence", "PrepareForEventStart",
            "IgnitionSequence", "Countdown", "RollingStart", "RollingRestart", "Racing", "Outro", "RollingOutro", "Results", "Leaving",
        };

        public void Apply(string kind, string value)
        {
            if (kind == "Map")
            {
                Map = value;
                Stage = "";
                Paused = false;
                if (value.Contains("FrontEnd", StringComparison.OrdinalIgnoreCase)) Online = false;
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
        }
    }

    // Noms de code des planètes, reconnus à leurs décors : usines d'acide = Sentinel I, monastère = Ando Prime, Ravager = Jakku…
    static readonly Dictionary<string, string> Planets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Corgi"] = "Ando Prime", ["Dalmatian"] = "Lantaana", ["Husky"] = "Sentinel I", ["Mastiff"] = "Jakku",
        ["Spaniel"] = "Crait", ["Beagle"] = "Tatooine", ["Whippet"] = "Derven Acos",
    };

    public static GameDetails? Describe(State s)
    {
        if (s.Map.Length == 0 && s.Stage.Length == 0) return null;
        var m = Regex.Match(s.Map, "^L_([A-Za-z]+)_(.+)$");
        string? planet = m.Success ? Planets.GetValueOrDefault(m.Groups[1].Value) : null;
        string kind = m.Success ? m.Groups[2].Value : "";
        if (s.Map.Contains("FrontEnd", StringComparison.OrdinalIgnoreCase)) return new GameDetails("Dans les menus") { Menu = true };

        string on = planet != null ? " · " + planet : "";
        string line1 = kind.StartsWith("Paddock", StringComparison.OrdinalIgnoreCase) ? "🔧 Au paddock" + on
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
        if (kind.StartsWith("Plane", StringComparison.OrdinalIgnoreCase)) line2.Add("Podracers");
        if (s.Online) line2.Add("Multijoueur");
        return new GameDetails(line1, line2.Count == 0 ? null : string.Join(" · ", line2));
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
