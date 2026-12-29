namespace MultiPresence;

/// <summary>
/// Boucle principale (1 fois par seconde, sur un thread à part) : interroge chaque jeu, garde la présence
/// du dernier jeu lancé et l'envoie à Discord quand elle change (5 s minimum entre deux envois : Discord
/// n'accepte que 5 mises à jour toutes les 20 s).
/// </summary>
public sealed class PresenceService : IDisposable
{
    const double MinSendInterval = 5;

    readonly bool _dryRun;
    Config _cfg;
    Config? _pendingCfg;
    int _demoRequest;
    readonly (IGame Game, Func<Config, bool> Enabled)[] _games;
    DiscordIpc? _ipc;
    DateTime _nextConnect;
    string? _lastConnectError;
    string? _lastGameError;
    Presence? _shown;
    DateTime _lastSend;
    bool _force;
    DateTime _carouselStart;
    bool _carousel;
    int _page;
    readonly Dictionary<int, string> _loggedPages = new();
    DateTime _demoStart, _demoUntil;
    System.Threading.Timer? _timer;
    int _busy;

    public string DiscordStatus { get; private set; } = "Discord : démarrage…";
    public string GameStatus { get; private set; } = "Aucun jeu lancé";
    public string PresenceText { get; private set; } = "aucune";
    /// <summary>Problème à signaler par une bulle de notification (null = rien).</summary>
    public string? Warning { get; private set; }

    public PresenceService(Config cfg, bool dryRun, int? f1Port = null)
    {
        _cfg = cfg;
        _dryRun = dryRun;
        _games = new (IGame, Func<Config, bool>)[]
        {
            (new F1Game(f1Port), c => c.F1.Enabled || c.F125.Enabled),
            (new EliteGame(), c => c.Elite.Enabled),
            (new TruckGame("Euro Truck Simulator 2", miles: false, c => c.Ets2), c => c.Ets2.Enabled),
            (new TruckGame("American Truck Simulator", miles: true, c => c.Ats), c => c.Ats.Enabled),
            (new HogwartsGame(), c => c.Hogwarts.Enabled),
            (new BladeGame(), c => c.Blade.Enabled),
            (new StarCitizenGame(), c => c.StarCitizen.Enabled),
            (new OtherGames(), _ => true),   // chaque jeu a son propre « enabled »
        };
    }

    public void Start()
    {
        foreach (var g in _games) g.Game.Configure(_cfg);
        _timer = new System.Threading.Timer(_ => Tick(), null, 300, 1000);
    }

    public void RequestConfig(Config cfg) => Volatile.Write(ref _pendingCfg, cfg);
    public void RequestDemo() => Interlocked.Exchange(ref _demoRequest, 1);

    void ApplyConfig(Config cfg)
    {
        var old = _cfg;
        _cfg = cfg;
        foreach (var g in _games) g.Game.Configure(cfg);
        if (old.DiscordAppId.Trim() != cfg.DiscordAppId.Trim())
        {
            _ipc?.Dispose();
            _ipc = null;
            _shown = null;
            _nextConnect = DateTime.MinValue;
            _lastConnectError = null;
        }
        _force = true;
        AppLog.Write("Réglages rechargés");
    }

    void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try { TickCore(); }
        catch (Exception e) { AppLog.Write("Erreur : " + e); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    void TickCore()
    {
        var now = DateTime.UtcNow;
        if (Interlocked.Exchange(ref _pendingCfg, null) is { } cfg) ApplyConfig(cfg);
        if (Interlocked.Exchange(ref _demoRequest, 0) == 1)
        {
            _demoStart = now;
            _demoUntil = now.AddSeconds(64);
            AppLog.Write("Aperçu sans le jeu (1 min)");
        }

        // Plusieurs jeux ouverts : le dernier lancé passe devant, sauf s'il n'a rien à afficher
        var views = _games.Where(g => g.Enabled(_cfg)).Select(g => SafeTick(g.Game, now)).ToList();
        var open = views.Where(v => v.Open).OrderByDescending(v => v.Started ?? DateTime.MinValue).ToList();
        var active = open.FirstOrDefault(v => v.Presence != null) ?? open.FirstOrDefault();
        var presence = active?.Presence;

        bool demo = now < _demoUntil;
        if (demo) presence = DemoScene((int)((now - _demoStart).TotalSeconds / 8), now);

        GameStatus = (active?.Status ?? "Aucun jeu lancé") + (demo ? " · aperçu en cours" : "");
        Warning = views.Select(v => v.Warning).FirstOrDefault(w => w != null) ?? DiscordWarning();
        Connect(now);
        Push(Page(presence, now), now);
    }

    // Carrousel : base, mission, base, chantier, base… La page de base reste ainsi visible la moitié du temps
    Presence? Page(Presence? p, DateTime now)
    {
        bool carousel = p is { Pages.Count: > 0 } && _cfg.CarouselSeconds > 0;
        if (carousel && !_carousel) _carouselStart = now;   // une mission vient d'apparaître : la page de base reste d'abord
        _carousel = carousel;
        _page = 0;
        if (!carousel) return p;
        int step = (int)((now - _carouselStart).TotalSeconds / Math.Max(10, _cfg.CarouselSeconds));
        _page = step % 2 == 0 ? 0 : step / 2 % p!.Pages.Count + 1;
        if (_page > 0) (p!.Details, p.State) = p.Pages[_page - 1];
        return p;
    }

    // Un problème avec un jeu ne doit pas bloquer les autres
    GameView SafeTick(IGame game, DateTime now)
    {
        try { return game.Tick(now); }
        catch (Exception e)
        {
            if (_lastGameError != e.Message) AppLog.Write($"Erreur ({game.GetType().Name}) : {e}");
            _lastGameError = e.Message;
            return new GameView(false, null, null, "");
        }
    }

    Presence? DemoScene(int scene, DateTime now) => scene switch
    {
        0 => F1Presence.Build(F1Demo.Race(now), _cfg, now, true, null),
        1 => ElitePresence.Build(EliteDemo.Travel(), _cfg, now, now.AddMinutes(-52)),
        2 => TruckPresence.Build(TruckDemo.Delivery(), _cfg, _cfg.Ats, miles: true, now.AddMinutes(-17)),
        3 => HogwartsPresence.Build(HogwartsDemo.Castle(), _cfg, fresh: true, now.AddMinutes(-33)),
        4 => BladePresence.Build(BladeDemo.Fight(), BladeDemo.Names(), _cfg, now.AddMinutes(-21)),
        5 => DemoOther("sniperElite4", new GameDetails("🎯 Viaduc de Regilino"), now.AddMinutes(-38)),
        6 => StarCitizenPresence.Build(StarCitizenDemo.Flight(now), _cfg, now, now.AddMinutes(-27)),
        _ => DemoOther("jediSurvivor", new GameDetails("📍 Koboh", "18 h de jeu"), now.AddMinutes(-44)),
    };

    Presence? DemoOther(string key, GameDetails details, DateTime start) =>
        _cfg.Others.TryGetValue(key, out var game) ? OtherGames.Build(game, _cfg, details, start) : null;

    string? DiscordWarning() => _ipc == null && _lastConnectError != null && _lastConnectError.StartsWith("Application ID refusé")
        ? "Discord refuse l'Application ID de config.json : vérifie-le (README, étape 1)."
        : null;

    void Connect(DateTime now)
    {
        if (_dryRun) { DiscordStatus = "Discord : mode essai, rien n'est envoyé"; return; }
        string id = (_cfg.DiscordAppId ?? "").Trim();
        if (id.Length == 0) { DiscordStatus = "⚠️ Discord : mets ton Application ID dans config.json"; return; }
        if (!id.All(char.IsAsciiDigit)) { DiscordStatus = "⚠️ Discord : l'Application ID ne contient que des chiffres"; return; }

        if (_ipc is { Ready: true })
        {
            DiscordStatus = "Discord : connecté" + (_ipc.User is { } u ? $" ({u})" : "");
            return;
        }
        if (_ipc != null)
        {
            AppLog.Write("Discord : " + (_ipc.Error ?? "connexion perdue"));
            _ipc.Dispose();
            _ipc = null;
            _shown = null;
            _nextConnect = now.AddSeconds(3);
        }
        if (now < _nextConnect) return;

        var ipc = new DiscordIpc(id);
        if (ipc.Connect())
        {
            _ipc = ipc;
            _shown = null;   // Discord n'affiche rien de nous après une (re)connexion
            _lastConnectError = null;
            DiscordStatus = "Discord : connecté" + (ipc.User is { } u ? $" ({u})" : "");
            AppLog.Write("✅ " + DiscordStatus);
            return;
        }

        string err = ipc.Error ?? "connexion impossible";
        ipc.Dispose();
        if (err != _lastConnectError) AppLog.Write("Discord : " + err);
        _lastConnectError = err;
        DiscordStatus = ipc.BadAppId ? "❌ Discord : Application ID refusé (config.json)" : $"⏳ Discord : {err}";
        _nextConnect = now.AddSeconds(ipc.BadAppId ? 60 : 10);
    }

    void Push(Presence? presence, DateTime now)
    {
        bool same = presence == null ? _shown == null : presence.SameAs(_shown);
        if (same && !_force) return;
        if ((now - _lastSend).TotalSeconds < MinSendInterval) return;

        if (_dryRun)
        {
            AppLog.Write("[essai] " + (presence == null ? "effacer la présence" : presence.ToJson().ToJsonString(Presence.JsonOut)));
        }
        else
        {
            if (_ipc is not { Ready: true } || !_ipc.SetActivity(presence?.ToJson())) return;
            // Une page qui revient sans changement n'est pas réécrite dans le journal
            string text = presence == null ? "Présence effacée" : "Présence : " + presence.LogText();
            string? last = _loggedPages.GetValueOrDefault(_page);
            if (!_carousel) _loggedPages.Clear();
            if (last != text) AppLog.Write(text);
            _loggedPages[_page] = text;
        }
        _shown = presence;
        _lastSend = now;
        _force = false;
        PresenceText = presence?.Describe() ?? "aucune";
    }

    public void Dispose()
    {
        if (_timer != null)
        {
            using var done = new ManualResetEvent(false);
            if (_timer.Dispose(done)) done.WaitOne(8000);
            _timer = null;
        }
        while (Volatile.Read(ref _busy) == 1) Thread.Sleep(20);
        try { if (_ipc is { Ready: true } && _shown != null) _ipc.SetActivity(null); } catch { }
        _ipc?.Dispose();
        foreach (var g in _games) g.Game.Dispose();
    }
}
