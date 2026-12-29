using System.Buffers.Binary;
using System.Text;

namespace MultiPresence;

/// <summary>Ce que le jeu a enregistré sur la dernière course : place à l'arrivée (campagne) ou record personnel (épreuves chronométrées).</summary>
public sealed record GalacticResult(int Place, double Best, bool NewBest);

/// <summary>
/// Star Wars: Galactic Racer : sauvegardes au format Unreal 5. GriffinRun*.sav (campagne en cours) donne la place à l'arrivée de
/// chaque course ; GriffinSave*.sav donne, par épreuve chronométrée, le nombre d'essais et le record personnel.
/// Le jeu n'indique pas quelle course il vient d'ajouter : on compare avec les sauvegardes d'avant la course.
/// </summary>
public sealed class GalacticSaves
{
    public sealed record Event(int Tries, double Best);

    readonly string _dir;
    Dictionary<string, Event> _eventsBefore = new(), _events = new();
    List<int> _placesBefore = new(), _places = new();
    DateTime _profileTime, _runTime, _raceAt;

    public GalacticSaves(string root) => _dir = Path.Combine(root, "Saved", "SaveGames");

    /// <summary>Une course se charge : tout ce qui est enregistré à cet instant date d'avant elle.</summary>
    public void RaceStarted(DateTime at)
    {
        _raceAt = at;
        (_eventsBefore, _placesBefore) = (_events, _places);
    }

    public void Refresh(DateTime now)
    {
        if (!Directory.Exists(_dir)) return;
        if (Load("GriffinSave*.sav", ref _profileTime, now) is { } profile && Events(profile) is { Count: > 0 } events)
        {
            if (_events.Count == 0 || _profileTime <= _raceAt) _eventsBefore = events;
            _events = events;
        }
        bool first = _runTime == default;
        if (Load("GriffinRun*.sav", ref _runTime, now) is { } run)
        {
            _places = Places(run);
            if (first || _runTime <= _raceAt) _placesBefore = _places;
        }
    }

    byte[]? Load(string pattern, ref DateTime read, DateTime now)
    {
        var f = new DirectoryInfo(_dir).EnumerateFiles(pattern, SearchOption.AllDirectories).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault();
        if (f == null || f.LastWriteTimeUtc == read || f.Length > 50_000_000 || now - f.LastWriteTimeUtc < TimeSpan.FromSeconds(1)) return null;   // en cours d'écriture : au prochain passage
        var time = f.LastWriteTimeUtc;
        using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var data = new byte[fs.Length];
        fs.ReadExactly(data);
        if (!data.AsSpan().StartsWith("GVAS"u8)) return null;
        read = time;
        return data;
    }

    /// <summary>Résultat de la course qui vient de finir sur cette planète (« SPA »…). null = rien d'enregistré, ou pas sûr.</summary>
    public GalacticResult? Result(string planet)
    {
        if (_places.Count > _placesBefore.Count)
        {
            int i = 0;
            while (i < _placesBefore.Count && _places[i] == _placesBefore[i]) i++;
            return _places[i] > 0 ? new GalacticResult(_places[i], 0, false) : null;
        }
        var played = _events.Where(e => e.Key.Contains($"_{planet}_", StringComparison.OrdinalIgnoreCase)
            && e.Value.Tries > (_eventsBefore.GetValueOrDefault(e.Key)?.Tries ?? 0)).ToList();
        if (played.Count != 1 || played[0].Value.Best <= 0) return null;   // plusieurs épreuves essayées : impossible de savoir laquelle est finie
        double best = played[0].Value.Best, before = _eventsBefore.GetValueOrDefault(played[0].Key)?.Best ?? 0;
        return new GalacticResult(0, best, before <= 0 || best < before);
    }

    /// <summary>Places à l'arrivée, dans l'ordre de la campagne.</summary>
    public static List<int> Places(ReadOnlySpan<byte> b)
    {
        var places = new List<int>();
        for (int i = 0; Next(b, ref i, "FinishPosition\0"u8);)
            if (Value(b, i, "Int8Property\0"u8, 1) is var v and > 0) places.Add((sbyte)b[v]);
        return places;
    }

    /// <summary>Par épreuve (« ARC_TMR_PLANE_SPA_Plane_FWD »…) : essais et record personnel en secondes (0 = aucun).</summary>
    public static Dictionary<string, Event> Events(ReadOnlySpan<byte> b)
    {
        // Classements : les temps des autres joueurs y sont aussi, seul le mien est gardé
        var best = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; Next(b, ref i, "LeaderboardName\0"u8);)
        {
            if (Value(b, i, "StrProperty\0"u8, 0) is not (var v and > 0) || Text(b, v) is not { Length: > 0 } name) continue;
            int from = b[..i].LastIndexOf("Entries\0"u8);
            if (from < 0) continue;
            var board = b[from..i];
            double stat = 0;
            for (int k = 0; Next(board, ref k, "StatValue\0"u8);)
            {
                if (Value(board, k, "DoubleProperty\0"u8, 8) is not (var s and > 0)) continue;
                stat = BinaryPrimitives.ReadDoubleLittleEndian(board[s..]);
                int m = k;
                if (!Next(board, ref m, "IsLocalPlayer\0"u8) || Value(board, m, "BoolProperty\0"u8, 0) is not (var f and > 0)) break;
                if ((board[f - 1] & 0x10) != 0 && double.IsFinite(stat) && stat is > 0 and < 36000) { best[name] = stat; break; }
            }
        }

        var events = new Dictionary<string, Event>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; Next(b, ref i, "Attempts\0"u8);)
        {
            if (Value(b, i, "IntProperty\0"u8, 4) is not (var v and > 0)) continue;
            int end = i - "Attempts\0"u8.Length - 4;                       // juste avant : la ligne du tableau, « …/LDB_X.LDB_X »
            int dot = end < 1 ? -1 : b[..end].LastIndexOf(".LDB_"u8);
            if (dot < 0 || end - dot > 120) continue;
            string name = Encoding.UTF8.GetString(b[(dot + 5)..(end - 1)]);
            if (name.Contains('\0')) continue;
            events[name] = new Event(BinaryPrimitives.ReadInt32LittleEndian(b[v..]), best.GetValueOrDefault(name));
        }
        return events;
    }

    /// <summary>Avance i juste après la prochaine occurrence.</summary>
    static bool Next(ReadOnlySpan<byte> b, ref int i, ReadOnlySpan<byte> what)
    {
        int k = b[i..].IndexOf(what);
        if (k < 0) return false;
        i += k + what.Length;
        return true;
    }

    /// <summary>Après un nom de propriété : longueur et nom du type, 0, taille, drapeaux, puis la valeur, dont on rend la position (-1 = autre chose).</summary>
    static int Value(ReadOnlySpan<byte> b, int i, ReadOnlySpan<byte> type, int size)
    {
        int at = i + 4 + type.Length + 9;
        if (at + size > b.Length || !b[(i + 4)..].StartsWith(type)) return -1;
        return size == 0 || BinaryPrimitives.ReadInt32LittleEndian(b[(at - 5)..]) == size ? at : -1;
    }

    static string? Text(ReadOnlySpan<byte> b, int i)
    {
        if (i + 4 > b.Length) return null;
        int n = BinaryPrimitives.ReadInt32LittleEndian(b[i..]);
        return n is > 1 and < 200 && i + 4 + n <= b.Length ? Encoding.UTF8.GetString(b.Slice(i + 4, n - 1)) : null;
    }
}
