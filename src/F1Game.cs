namespace MultiPresence;

/// <summary>F1 24 et F1 25 : télémétrie UDP du jeu, sur un seul port pour les deux.</summary>
public sealed class F1Game : IGame
{
    readonly ProcessWatcher _process = new("F1 24"), _process25 = new("F1 25");
    readonly int? _portOverride;
    Config _cfg = new();
    TelemetryReceiver? _rx;
    string? _rxError;
    string _rxKey = "";
    bool _telemetrySeen;
    int _formatWarned;
    (ulong Uid, bool Ended, bool Finished) _end;

    public F1Game(int? portOverride) => _portOverride = portOverride;

    int Port => _portOverride ?? _cfg.F1.UdpPort;

    public void Configure(Config cfg)
    {
        _cfg = cfg;
        _process.SetName(cfg.F1.Process);
        _process25.SetName(cfg.F125.Process);
        bool enabled = cfg.F1.Enabled || cfg.F125.Enabled;
        string key = enabled ? $"{Port}>{string.Join(",", cfg.F1.ForwardTo)}" : "";
        if (key == _rxKey) return;
        _rxKey = key;
        _rx?.Dispose();
        _rx = null;
        _rxError = null;
        if (!enabled) return;
        try { _rx = new TelemetryReceiver(Port, cfg.F1.ForwardTo); }
        catch (Exception e)
        {
            _rxError = $"port UDP {Port} indisponible ({e.Message})";
            AppLog.Write("❌ Télémétrie F1 : " + _rxError);
        }
    }

    public GameView Tick(DateTime now)
    {
        _process.Check(now);
        _process25.Check(now);
        var s = _rx?.Snapshot() ?? new F1State();
        // Sans programme indiqué (console ou autre PC), on se fie aux paquets et à l'année qu'ils portent
        bool remote = string.IsNullOrWhiteSpace(_cfg.F1.Process);
        bool open24 = _cfg.F1.Enabled && _process.Running, open25 = _cfg.F125.Enabled && _process25.Running;
        bool is25 = open24 && open25 ? _process25.Started > _process.Started : open25 || (!open24 && remote && s.GameYear >= 25);
        GameConfig game = is25 ? _cfg.F125 : _cfg.F1;
        remote &= !open24 && !open25;
        bool open = remote ? game.Enabled && (now - s.LastAnyPacket).TotalSeconds < F1Presence.HoldSec : open24 || open25;
        DateTime? started = remote ? (open ? s.SessionSeenAt : null) : is25 ? _process25.Started : _process.Started;
        // Paquets d'avant le lancement : ils viennent de la partie précédente ou de l'autre F1
        if (!remote && started is { } launch && s.LastAnyPacket < launch) s = new F1State();

        string label = is25 ? "F1 25" : "F1 24";
        if (!_telemetrySeen && s.LastAnyPacket != default)
        {
            _telemetrySeen = true;
            AppLog.Write("✅ Télémétrie F1 reçue");
        }
        if (_end != (s.SessionUid, s.SessionEnded, s.Finished))
        {
            if (s.HasSession && (s.SessionEnded || s.Finished))
                AppLog.Write($"{label}, fin de session : SEND {(s.SessionEnded ? "reçu" : "non reçu")}, damier {(s.Chequered ? "oui" : "non")}, classement {(s.Finished ? $"P{s.FinalPosition} (résultat {s.FinalResult})" : "non reçu")}, tour {s.Me.LapNum}/{s.TotalLaps}, P{s.Me.Position}, état {s.Me.ResultStatus}");
            _end = (s.SessionUid, s.SessionEnded, s.Finished);
        }
        string wanted = is25 ? "2025" : "2024";
        bool badFormat = s.Format != 0 && !F1Parser.Supports(s.Format);
        if (badFormat && _formatWarned != s.Format)
            AppLog.Write($"⚠️ Télémétrie au format {s.Format} reçue : dans {label}, règle « Format UDP » sur {wanted}.");
        if (!badFormat && s.Format != 0 && _formatWarned != s.Format) AppLog.Write($"Télémétrie F1 au format {s.Format}");
        if (s.Format != 0) _formatWarned = s.Format;

        string? warning = null;
        string status;
        if (_rxError != null) warning = status = $"❌ {label} : {_rxError}";
        else if (badFormat && (now - s.LastAnyPacket).TotalSeconds < 10)
            warning = status = $"⚠️ {label} : format UDP {s.Format} reçu, règle-le sur {wanted} dans le jeu";
        else if (s.HasSession && (now - s.LastTrackPacket).TotalSeconds < F1Presence.LiveSec) status = label + " : en piste";
        else if ((now - s.LastLobbyPacket).TotalSeconds < F1Presence.LiveSec) status = label + " : salon multijoueur";
        else if (F1Presence.ShowsResult(s, now)) status = label + " : course terminée";
        else if (!badFormat && F1Presence.LongPause(s)) status = label + " : en pause";
        else status = s.LastAnyPacket != default ? label + " : dans les menus" : label + " : lancé, pas encore de télémétrie reçue";

        if (warning == null && _rx is { SharedPort: true })
            warning = $"Le port UDP {Port} est aussi écouté par une autre appli (bridge des overlays, SimHub…). Voir le README.";

        return new GameView(open, started, F1Presence.Build(s, _cfg, now, open, remote ? null : started, game), status, warning);
    }

    public void Dispose() => _rx?.Dispose();
}

/// <summary>Transforme l'état de la télémétrie en présence Discord.</summary>
public static class F1Presence
{
    /// <summary>Sans paquet depuis LiveSec secondes : plus en piste. Une session reste affichée « en pause » HoldSec secondes.</summary>
    public const double LiveSec = 4, HoldSec = 90;
    /// <summary>Après l'arrivée, le jeu n'envoie plus rien : le résultat reste affiché ce temps-là, sauf nouvelle session ou salon.</summary>
    public const double ResultSec = 300;

    public static bool ShowsResult(F1State s, DateTime now) =>
        s.HasSession && F1Data.IsRace(s.SessionType) && s.RaceEndedAt != default && (now - s.RaceEndedAt).TotalSeconds < ResultSec;

    /// <summary>
    /// Pause d'une session solo : le jeu n'envoie plus rien, mais il prévient toujours (SEND) quand on quitte.
    /// Sans ce signal, on est donc encore en pause, même après HoldSec. Pas vérifié en ligne ni en contre-la-montre.
    /// </summary>
    public static bool LongPause(F1State s) =>
        s.HasSession && !s.SessionEnded && !s.Finished && s.RaceEndedAt == default && s.Network == 0
        && !F1Data.IsTimeTrial(s.SessionType) && s.LastLobbyPacket < s.LastTrackPacket;

    /// <returns>null = effacer la présence (jeu fermé).</returns>
    public static Presence? Build(F1State s, Config cfg, DateTime now, bool gameOpen, DateTime? gameStart, GameConfig? game = null)
    {
        game ??= cfg.F1;
        bool ok = F1Parser.Supports(s.Format);
        double sinceTrack = (now - s.LastTrackPacket).TotalSeconds;
        double sinceLobby = (now - s.LastLobbyPacket).TotalSeconds;

        // Session terminée (événement SEND) : seul le résultat d'une course reste affiché, le reste passe aux menus
        bool over = s.SessionEnded && !s.Finished && s.RaceEndedAt == default;
        if (ok && s.HasSession && sinceTrack < LiveSec && !over)
            return Session(s, cfg, game, now, paused: !s.SessionEnded && (s.GamePaused != 0 || (now - s.LastTimeAdvance).TotalSeconds > 3));
        if (ok && sinceLobby < LiveSec)
            return Lobby(s, cfg, game);
        if (ok && s.HasSession && !s.SessionEnded && (sinceTrack < HoldSec || LongPause(s)) && gameOpen)
            return Session(s, cfg, game, now, paused: true);
        if (ok && gameOpen && ShowsResult(s, now))
            return Session(s, cfg, game, now, paused: false);
        if (gameOpen && cfg.ShowInMenus)
            return Presence.Menus(cfg, game, gameStart);
        return null;
    }

    static Presence Base(Config cfg, GameConfig game, F1Data.Track? track)
    {
        var p = Presence.For(cfg, game);
        if (!cfg.F1.ShowFlags || track == null) return p;
        if (p.LargeImage != null) { p.SmallImage = $"https://flagcdn.com/w160/{track.Iso}.png"; p.SmallText = track.Circuit; }
        else p.LargeImage = $"https://flagcdn.com/w640/{track.Iso}.png";
        return p;
    }

    static Presence Session(F1State s, Config cfg, GameConfig game, DateTime now, bool paused)
    {
        var track = F1Data.TrackOf(s.TrackId);
        var me = s.Me;
        var p = Base(cfg, game, track);
        string what = F1Data.SessionName(s.SessionType, s.Weekend);
        p.Details = (s.Spectating != 0 ? "Spectateur · " : "") + $"{what} · {track?.Name ?? "circuit inconnu"}";

        var st = new List<string>();
        string? tyre = cfg.F1.ShowTyres ? F1Data.Tyre(me.VisualTyre) : null;
        int result = s.Finished ? s.FinalResult : me.ResultStatus;
        bool done = F1Data.IsRace(s.SessionType) && (s.Finished || result >= 3 || s.RaceEndedAt != default);
        if (paused && !done) st.Add("⏸️ En pause");

        if (F1Data.IsRace(s.SessionType))
        {
            if (done)
            {
                int pos = s.FinalPosition > 0 ? s.FinalPosition : me.Position;
                int grid = s.FinalGrid > 0 ? s.FinalGrid : me.Grid;
                st.Add(result switch
                {
                    4 or 7 => "Abandon",
                    5 => "Disqualifié",
                    6 => "Non classé",
                    _ => cfg.F1.ShowPosition && pos > 0
                        ? $"🏁 Arrivée P{pos}" + (grid > 0 ? $" (départ P{grid})" : "")
                        : "🏁 Course terminée",
                });
            }
            else if (s.SafetyCar == 3)
            {
                st.Add("Tour de formation");
                if (cfg.F1.ShowPosition && me.Grid > 0) st.Add($"départ P{me.Grid}");
            }
            else
            {
                int cars = s.ActiveCars > 0 ? s.ActiveCars : s.Cars.Count(c => c.Position > 0);
                if (cfg.F1.ShowPosition && me.Position > 0) st.Add(cars > 0 ? $"P{me.Position}/{cars}" : $"P{me.Position}");
                if (me.LapNum > 0) st.Add(s.TotalLaps > 0 ? $"Tour {Math.Min(me.LapNum, s.TotalLaps)}/{s.TotalLaps}" : $"Tour {me.LapNum}");
                if (me.PitStatus > 0) st.Add("🔧 Aux stands");
                else if (s.SafetyCar == 1) st.Add("🚨 Safety car");
                else if (s.SafetyCar == 2) st.Add("🚨 VSC");
                else if (tyre != null) st.Add(tyre);
            }
            if (!paused && !done && s.SafetyCar != 3 && cfg.ShowTimer)
                p.Start = Presence.Unix(now) - (long)s.SessionTime;
        }
        else if (F1Data.IsTimeTrial(s.SessionType))
        {
            st.Add(cfg.F1.ShowLapTimes && me.BestLapMs > 0 ? $"⏱️ Meilleur tour {F1Data.LapTime(me.BestLapMs)}" : "En piste");
            if (!paused && cfg.ShowTimer) p.Start = Presence.Unix(s.SessionSeenAt);
        }
        else   // essais et qualifications
        {
            if (cfg.F1.ShowPosition && me.Position > 0) st.Add($"P{me.Position}");
            if (cfg.F1.ShowLapTimes && me.BestLapMs > 0) st.Add($"⏱️ {F1Data.LapTime(me.BestLapMs)}");
            string? status = me.DriverStatus switch
            {
                0 => "Au garage",
                1 => "Tour lancé",
                2 => "Tour de rentrée",
                3 => "Tour de sortie",
                _ => null,
            };
            if (me.PitStatus > 0 && me.DriverStatus != 0) status = "🔧 Aux stands";
            if (status != null) st.Add(status);
            if (!paused && cfg.ShowTimer && s.TimeLeft > 0) p.End = Presence.Unix(now) + s.TimeLeft;
        }
        if (st.Count == 0) st.Add("En piste");
        p.State = string.Join(" · ", st);

        var lt = new List<string>();
        if (p.SmallImage == null && track != null) lt.Add(track.Circuit);
        if (s.Formula == 2) lt.Add("F2");
        string? mode = F1Data.GameMode(s.GameMode);
        if (mode != null) lt.Add(mode);
        if (s.Network != 0 && (mode == null || !(mode.Contains("ligne") || mode.Contains("Multijoueur")))) lt.Add("En ligne");
        if (cfg.F1.ShowTeam && s.Spectating == 0 && F1Data.Team(me.TeamId, me.MyTeam, s.GameYear) is { } team) lt.Add(team);
        if (cfg.F1.ShowWeather && F1Data.Weather(s.Weather) is { } w) lt.Add($"{w}, piste {s.TrackTemp} °C");
        p.LargeText = lt.Count > 0 ? string.Join(" · ", lt) : null;

        // Carrousel, sauf sur un résultat : écurie et météo, puis meilleur tour en course (en essais, il est déjà sur la page de base)
        if (!done)
        {
            string? team2 = cfg.F1.ShowTeam && s.Spectating == 0 ? F1Data.Team(me.TeamId, me.MyTeam, s.GameYear) : null;
            string? sky = cfg.F1.ShowWeather && F1Data.Weather(s.Weather) is { } sun ? $"{sun}, piste {s.TrackTemp} °C" : null;
            string who = string.Join(" · ", new[] { team2, mode }.OfType<string>());
            if (who.Length > 0) p.Pages.Add(("🏎️ " + who, sky));
            else if (sky != null) p.Pages.Add((sky, null));
            // Pas avant 200 km/h : la pointe grimperait à chaque envoi pendant le premier tour
            string? top = cfg.F1.ShowSpeed && s.Spectating == 0 && s.TopSpeed >= 200 ? $"🚀 Pointe {s.TopSpeed} km/h" : null;
            string? wear = F1Data.IsRace(s.SessionType) && tyre != null && me.TyreAge > 0 ? $"{tyre} · {me.TyreAge} tour{(me.TyreAge > 1 ? "s" : "")}" : null;
            if (F1Data.IsRace(s.SessionType) && cfg.F1.ShowLapTimes && me.BestLapMs > 0)
                p.Pages.Add(($"⏱️ Meilleur tour {F1Data.LapTime(me.BestLapMs)}", (top, wear) is (null, null) ? null : string.Join(" · ", new[] { top, wear }.OfType<string>())));
            else if (top != null) p.Pages.Add((top, wear));
        }
        return p;
    }

    static Presence Lobby(F1State s, Config cfg, GameConfig game)
    {
        var p = Base(cfg, game, null);
        p.Details = "Salon multijoueur";
        if (s.LobbyPlayers > 0) p.State = s.LobbyPlayers == 1 ? "1 joueur" : $"{s.LobbyPlayers} joueurs";
        p.LargeText = "En ligne";
        return p;
    }
}

/// <summary>Course factice pour « Aperçu sans le jeu ».</summary>
static class F1Demo
{
    public static F1State Race(DateTime now)
    {
        var s = new F1State
        {
            Format = 2024, HasSession = true, LastAnyPacket = now, LastTrackPacket = now, LastTimeAdvance = now,
            SessionSeenAt = now.AddMinutes(-31), ActiveCars = 20, PlayerIdx = 0, GameMode = 23,
            TrackId = 5, SessionType = 15, TotalLaps = 78, SessionTime = 1840, TrackTemp = 41, TopSpeed = 288,
        };
        var me = s.Cars[0];
        me.TeamId = 8; me.Position = 3; me.LapNum = 24; me.Grid = 6; me.VisualTyre = 17; me.DriverStatus = 4; me.ResultStatus = 2;
        return s;
    }
}
