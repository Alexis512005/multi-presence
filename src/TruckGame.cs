using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Text.Json;

namespace MultiPresence;

public sealed class TruckState
{
    public bool Live, Paused, OnJob;
    public string From = "", To = "", Cargo = "", Brand = "", Model = "";
    public double MassKg, DistanceM;
    /// <summary>Vitesse en m/s, négative en marche arrière.</summary>
    public double SpeedMs;

    /// <summary>Au menu principal, la télémétrie est active mais il n'y a ni camion ni livraison.</summary>
    public bool Driving => Live && (OnJob || Brand.Length > 0 || Model.Length > 0);
}

/// <summary>
/// Euro Truck Simulator 2 et American Truck Simulator. Le trajet vient du plugin scs-telemetry.dll, lu directement
/// dans sa mémoire partagée. À défaut, d'un service JSON local : scs-telemetry-json-service (port 6969) ou
/// ETS2 Telemetry Server (port 25555). Sans plugin, la présence indique seulement que le jeu tourne.
/// </summary>
public sealed class TruckGame : IGame
{
    static readonly string[] DefaultUrls = { "http://127.0.0.1:6969/", "http://127.0.0.1:25555/api/ets2/telemetry" };
    static readonly HttpClient Http = new(new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3) }) { Timeout = TimeSpan.FromSeconds(4) };

    readonly string _label;
    readonly bool _miles;
    readonly Func<Config, TruckConfig> _section;
    readonly ProcessWatcher _process;
    Config _cfg = new();
    string[] _urls = DefaultUrls;
    int _url;
    Task<TruckState?>? _poll;
    DateTime _nextPoll, _lastOk;
    TruckState _state = new();
    bool _found, _customUrl, _revisionWarned;

    public TruckGame(string label, bool miles, Func<Config, TruckConfig> section)
    {
        _label = label;
        _miles = miles;
        _section = section;
        _process = new ProcessWatcher(label);
    }

    public void Configure(Config cfg)
    {
        _cfg = cfg;
        var c = _section(cfg);
        _process.SetName(c.Process);
        _urls = string.IsNullOrWhiteSpace(c.TelemetryUrl) ? DefaultUrls : new[] { c.TelemetryUrl.Trim() };
        _customUrl = _urls != DefaultUrls;
        _url = 0;
    }

    public GameView Tick(DateTime now)
    {
        _process.Check(now);
        if (!_process.Running)
        {
            _state = new TruckState();
            return new GameView(false, null, null, _label + " : jeu fermé");
        }

        if (!_customUrl && ReadPlugin() is { } direct) Accept(direct, "plugin scs-telemetry", now);
        // Interrogation en arrière-plan : un service absent met 2 s à répondre « connexion refusée »
        else if (_poll is { IsCompleted: true })
        {
            if (_poll.Result is { } fresh) Accept(fresh, _urls[_url], now);
            else if ((now - _lastOk).TotalSeconds > 10)
            {
                if (_found) AppLog.Write($"{_label} : télémétrie perdue");
                _found = false;
                _state = new TruckState();
                _url = (_url + 1) % _urls.Length;
            }
            _poll = null;
            _nextPoll = now.AddSeconds(2);
        }
        else if (_poll == null && now >= _nextPoll) _poll = Poll(_urls[_url]);

        var c = _section(_cfg);
        bool detailed = _found && _state.Driving;
        Presence? presence =
            detailed ? TruckPresence.Build(_state, _cfg, c, _miles, _process.Started)
            : !_found ? Presence.Menus(_cfg, c, _process.Started, "Au volant")
            : _cfg.ShowInMenus ? Presence.Menus(_cfg, c, _process.Started) : null;
        string status = detailed ? $"{_label} : en route" : _found ? $"{_label} : dans les menus" : $"{_label} : lancé, sans télémétrie (voir README)";
        return new GameView(true, _process.Started, presence, status);
    }

    void Accept(TruckState fresh, string source, DateTime now)
    {
        _state = fresh;
        _lastOk = now;
        if (!_found) AppLog.Write($"✅ {_label} : télémétrie trouvée ({source})");
        _found = true;
    }

    // Mémoire partagée du plugin scs-telemetry.dll (RenCloud/scs-sdk-plugin, révision 12 : scs-telemetry-common.hpp)
    const string MapName = "Local\\SCSTelemetry";
    const int Revision = 12;

    TruckState? ReadPlugin()
    {
        var b = new byte[4400];
        try
        {
            using var map = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, b.Length, MemoryMappedFileAccess.Read);
            view.ReadArray(0, b, 0, b.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }   // plugin absent

        int revision = BitConverter.ToInt32(b, 40);
        if (revision == 0) return null;   // plugin en cours de démarrage
        if (revision != Revision)
        {
            if (!_revisionWarned) AppLog.Write($"⚠️ {_label} : plugin scs-telemetry en révision {revision}, il faut la révision {Revision} (version 1.12 ou 1.12.1)");
            _revisionWarned = true;
            return null;
        }
        if (BitConverter.ToInt32(b, 52) != (_miles ? 2 : 1)) return null;   // l'autre jeu

        string Text(int offset)
        {
            var s = b.AsSpan(offset, 64);
            int end = s.IndexOf((byte)0);
            return Encoding.UTF8.GetString(end < 0 ? s : s[..end]).Trim();
        }
        return new TruckState
        {
            Live = b[0] != 0,
            Paused = b[4] != 0,
            OnJob = b[4300] != 0,
            MassKg = BitConverter.ToSingle(b, 748),
            SpeedMs = BitConverter.ToSingle(b, 948),
            DistanceM = BitConverter.ToSingle(b, 1060),
            Brand = Text(2364),
            Model = Text(2492),
            Cargo = Text(2620),
            To = Text(2748),
            From = Text(3004),
        };
    }

    static async Task<TruckState?> Poll(string url)
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url).ConfigureAwait(false));
            return Parse(doc.RootElement);
        }
        catch (Exception) { return null; }   // service absent ou réponse inattendue
    }

    public static TruckState? Parse(JsonElement j)
    {
        if (j.ValueKind != JsonValueKind.Object) return null;
        if (At(j, "TruckValues") != null || At(j, "CommonValues") != null)   // scs-telemetry-json-service
            return new TruckState
            {
                Live = Bool(j, "SdkActive"),
                Paused = Bool(j, "Paused"),
                OnJob = At(j, "SpecialEventsValues.OnJob") != null ? Bool(j, "SpecialEventsValues.OnJob") : Str(j, "JobValues.CityDestination") != "",
                From = Str(j, "JobValues.CitySource"),
                To = Str(j, "JobValues.CityDestination"),
                Cargo = Str(j, "JobValues.CargoValues.Name"),
                MassKg = Num(j, "JobValues.CargoValues.Mass"),
                SpeedMs = Num(j, "TruckValues.CurrentValues.DashboardValues.Speed.Value"),
                DistanceM = Num(j, "NavigationValues.NavigationDistance"),
                Brand = Str(j, "TruckValues.ConstantsValues.Brand"),
                Model = Str(j, "TruckValues.ConstantsValues.Name"),
            };
        if (At(j, "truck") != null && At(j, "game") != null)   // ETS2 Telemetry Server (Funbit)
            return new TruckState
            {
                Live = Bool(j, "game.connected"),
                Paused = Bool(j, "game.paused"),
                OnJob = Str(j, "job.destinationCity") != "",
                From = Str(j, "job.sourceCity"),
                To = Str(j, "job.destinationCity"),
                Cargo = Str(j, "trailer.name"),
                MassKg = Num(j, "trailer.mass"),
                SpeedMs = Num(j, "truck.speed") / 3.6,
                DistanceM = Num(j, "navigation.estimatedDistance"),
                Brand = Str(j, "truck.make"),
                Model = Str(j, "truck.model"),
            };
        return null;
    }

    static JsonElement? At(JsonElement e, string path)
    {
        foreach (var key in path.Split('.'))
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(key, out e)) return null;
        return e.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : e;
    }
    static bool Bool(JsonElement e, string path) => At(e, path)?.ValueKind == JsonValueKind.True;
    static string Str(JsonElement e, string path) => At(e, path) is { ValueKind: JsonValueKind.String } v ? v.GetString()!.Trim() : "";
    static double Num(JsonElement e, string path) => At(e, path) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : 0;

    public void Dispose() { }
}

public static class TruckPresence
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static Presence Build(TruckState s, Config cfg, TruckConfig c, bool miles, DateTime? gameStart)
    {
        var p = Presence.For(cfg, c);
        string truck = $"{s.Brand} {s.Model}".Trim();
        bool job = c.ShowJob && s.OnJob && s.To.Length > 0;
        p.Details = job ? "🚚 " + (s.From.Length > 0 ? $"{s.From} → {s.To}" : s.To) : c.ShowJob ? "🚚 Sans livraison" : "🚚 Sur la route";

        var st = new List<string>();
        if (s.Paused) st.Add("⏸️ En pause");
        if (job)
        {
            if (s.Cargo.Length > 0) st.Add(s.Cargo + (s.MassKg >= 1000 ? $" ({Math.Round(s.MassKg / 1000).ToString(Fr)} t)" : ""));
            if (Distance(s.DistanceM, miles) is { } left) st.Add(left);
        }
        else if (c.ShowTruck && truck.Length > 0) st.Add(truck);
        if (c.ShowSpeed && !s.Paused && Speed(s.SpeedMs, miles) is { } speed) st.Add(p.Live = speed);
        p.State = st.Count > 0 ? string.Join(" · ", st) : null;

        p.LargeText = c.ShowTruck && truck.Length > 0 ? truck : null;
        if (job && c.ShowTruck && truck.Length > 0) p.Pages.Add(("🚛 " + truck, s.Cargo.Length > 0 ? "📦 " + s.Cargo : null));
        if (cfg.ShowTimer && gameStart.HasValue) p.Start = Presence.Unix(gameStart.Value);
        return p;
    }

    // À 5 près : Discord limite les mises à jour. Rien à l'arrêt, en manœuvre ou en marche arrière.
    static string? Speed(double ms, bool miles)
    {
        double v = Math.Round(ms * (miles ? 2.236936 : 3.6) / 5) * 5;
        return v is >= 10 and < 300 ? $"{v:0} {(miles ? "mph" : "km/h")}" : null;
    }

    // Arrondi large : la présence ne change pas à chaque kilomètre
    static string? Distance(double meters, bool miles)
    {
        double d = meters / (miles ? 1609.344 : 1000);
        if (d < 1) return null;
        double step = d >= 100 ? 10 : d >= 20 ? 5 : 1;
        return $"{Math.Round(d / step) * step:0} {(miles ? "mi" : "km")} restants";
    }
}

/// <summary>Livraison factice pour « Aperçu sans le jeu ».</summary>
static class TruckDemo
{
    public static TruckState Delivery() => new()
    {
        Live = true, OnJob = true, From = "Phoenix", To = "Las Vegas", Cargo = "Machines agricoles", MassKg = 18200,
        DistanceM = 395_000, Brand = "Peterbilt", Model = "579", SpeedMs = 24.6,
    };
}
