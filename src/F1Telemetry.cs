using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace MultiPresence;

public sealed class Car
{
    public int Position, LapNum, PitStatus, DriverStatus, ResultStatus, Grid;
    public int TeamId = 255, Ai = 1, MyTeam, VisualTyre, TyreAge;
    public uint BestLapMs;
    public float LapDistance;
    public string Name = "";
    public Car Clone() => (Car)MemberwiseClone();
}

/// <summary>Ce qu'on sait de la session en cours. Les dates sont en UTC.</summary>
public sealed class F1State
{
    public int Format, GameYear;
    public ulong SessionUid;
    public float SessionTime;
    public int PlayerIdx;
    public DateTime LastAnyPacket, LastTrackPacket, LastLobbyPacket, LastTimeAdvance, SessionSeenAt;
    public bool HasSession, SessionEnded, Finished, Chequered;
    /// <summary>Course menée à son terme (ou abandon) : le jeu n'envoie alors plus rien en piste. default = en cours, ou quittée avant la fin.</summary>
    public DateTime RaceEndedAt;
    public int Weather, TrackTemp, AirTemp, TotalLaps, SessionType, TrackId = -1, Formula, TimeLeft,
               TrackLength, GamePaused, Spectating, SpecIdx = 255, SafetyCar, Network, GameMode = -1, ActiveCars, LobbyPlayers;
    public byte[] Weekend = Array.Empty<byte>();
    public int FinalPosition, FinalGrid, FinalResult;
    /// <summary>Vitesse de pointe du joueur depuis le début de la session, en km/h.</summary>
    public int TopSpeed;
    public Car[] Cars = NewCars();

    public static Car[] NewCars() => Enumerable.Range(0, F1Parser.MaxCars).Select(_ => new Car()).ToArray();
    public Car Me => Cars[PlayerIdx is >= 0 and < F1Parser.MaxCars ? PlayerIdx : 0];

    public F1State Clone()
    {
        var c = (F1State)MemberwiseClone();
        c.Cars = Cars.Select(x => x.Clone()).ToArray();
        c.Weekend = (byte[])Weekend.Clone();
        return c;
    }
}

/// <summary>
/// Décodage des paquets UDP de F1 24 (format 2024), F1 25 (2025) et de son extension 2026 (2026).
/// Tailles et positions d'après la « F1 24 UDP Specification » : en-tête 29 octets, session 753, tours 1285,
/// participants 1350, état des voitures 1239, classement final 1020, historique 1460, événement 45.
/// 2025 : noms de 32 caractères (participants 1284), cause du résultat (classement 1042).
/// 2026 : 24 voitures, numéros d'écurie sur 2 octets (participants 1470), état 59 octets par voiture, session plus longue.
/// </summary>
public static class F1Parser
{
    public const int Header = 29, MaxCars = 24;
    const int LapSize = 57, LapHistorySize = 14;

    public static bool Supports(int format) => format is 2024 or 2025 or 2026;

    static int U16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b[o..]);
    static uint U32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b[o..]);

    public static void Apply(F1State s, ReadOnlySpan<byte> b, DateTime now)
    {
        if (b.Length < Header) return;
        s.LastAnyPacket = now;
        int format = U16(b, 0);
        if (format != s.Format) { s.SessionUid = 0; s.HasSession = false; ClearEnd(s); }   // autre jeu ou autre réglage : rien à garder
        s.Format = format;
        s.GameYear = b[2];
        if (!Supports(s.Format)) return;

        int id = b[6];
        if (id == 9)   // salon multijoueur
        {
            s.LastLobbyPacket = now;
            s.RaceEndedAt = default;   // de retour au salon : le résultat n'est plus d'actualité
            s.LobbyPlayers = b.Length > Header ? b[Header] : 0;
            return;
        }

        ulong uid = BinaryPrimitives.ReadUInt64LittleEndian(b[7..]);
        if (uid != 0 && uid != s.SessionUid) NewSession(s, uid, now);

        int player = b[27];
        if (player < MaxCars) s.PlayerIdx = player;
        else if (s.Spectating != 0 && s.SpecIdx < MaxCars) s.PlayerIdx = s.SpecIdx;

        // Paquets envoyés seulement en piste : mouvement, session, tours, télémétrie, état
        if (id <= 2 || id == 6 || id == 7)
        {
            s.LastTrackPacket = now;
            float t = BinaryPrimitives.ReadSingleLittleEndian(b[15..]);
            if (t != s.SessionTime) { s.SessionTime = t; s.LastTimeAdvance = now; }
        }

        switch (id)
        {
            case 1: Session(s, b); break;
            case 2: Laps(s, b); break;
            case 3: Event(s, b, now); break;
            case 4: Participants(s, b); break;
            case 6: Speed(s, b); break;
            case 7: Status(s, b); break;
            case 8: FinalClassification(s, b, now); break;
            case 11: History(s, b); break;
        }
    }

    static void NewSession(F1State s, ulong uid, DateTime now)
    {
        s.SessionUid = uid;
        s.SessionSeenAt = now;
        s.SessionTime = 0;
        s.LastTimeAdvance = now;
        s.HasSession = false;
        ClearEnd(s);
        s.FinalPosition = s.FinalGrid = s.FinalResult = 0;
        s.ActiveCars = s.TopSpeed = 0;
        s.Cars = F1State.NewCars();
    }

    static void ClearEnd(F1State s)
    {
        s.SessionEnded = s.Finished = s.Chequered = false;
        s.RaceEndedAt = default;
    }

    static void Session(F1State s, ReadOnlySpan<byte> b)
    {
        const int o = Header;
        if (b.Length < o + 126) return;
        s.Weather = b[o];
        s.TrackTemp = (sbyte)b[o + 1];
        s.AirTemp = (sbyte)b[o + 2];
        s.TotalLaps = b[o + 3];
        s.TrackLength = U16(b, o + 4);
        s.SessionType = b[o + 6];
        s.TrackId = (sbyte)b[o + 7];
        s.Formula = b[o + 8];
        s.TimeLeft = U16(b, o + 9);
        s.GamePaused = b[o + 14];
        s.Spectating = b[o + 15];
        s.SpecIdx = b[o + 16];
        s.SafetyCar = b[o + 124];          // après les 21 zones de commissaires
        s.Network = b[o + 125];
        if (b.Length > o + 665) s.GameMode = b[o + 665];   // après les 64 prévisions météo et les aides
        if (b.Length >= o + 716)
        {
            int n = Math.Min((int)b[o + 703], 12);
            s.Weekend = b.Slice(o + 704, n).ToArray();
        }
        s.HasSession = true;
    }

    static void Laps(F1State s, ReadOnlySpan<byte> b)
    {
        for (int i = 0; i < MaxCars; i++)
        {
            int o = Header + i * LapSize;
            if (b.Length < o + LapSize) break;
            var c = s.Cars[i];
            c.LapDistance = BinaryPrimitives.ReadSingleLittleEndian(b[(o + 20)..]);
            c.Position = b[o + 32];
            c.LapNum = b[o + 33];
            c.PitStatus = b[o + 34];
            c.Grid = b[o + 43];
            c.DriverStatus = b[o + 44];
            c.ResultStatus = b[o + 45];
        }

        // F1 25 compte les places de départ à partir de 0 en course (et à partir de 1 dans le classement final) : une seule voiture porte alors le 0, le poleman
        if (s.GameYear >= 25)
        {
            var active = s.Cars.Where(c => c.Position > 0).ToList();
            if (active.Count > 1 && active.Count(c => c.Grid == 0) == 1 && active.All(c => c.Grid < active.Count))
                foreach (var c in active) c.Grid++;
        }
    }

    static void Participants(F1State s, ReadOnlySpan<byte> b)
    {
        if (b.Length <= Header) return;
        s.ActiveCars = b[Header];
        bool wide = s.Format >= 2026;
        int size = s.Format == 2025 ? 57 : 60;
        for (int i = 0; i < MaxCars; i++)
        {
            int o = Header + 1 + i * size;
            if (b.Length < o + size) break;
            var c = s.Cars[i];
            c.Ai = b[o];
            c.TeamId = wide ? U16(b, o + 5) : b[o + 3];
            c.MyTeam = b[o + (wide ? 7 : 4)];
            var name = b.Slice(o + (wide ? 10 : 7), s.Format == 2024 ? 48 : 32);
            int z = name.IndexOf((byte)0);
            c.Name = Encoding.UTF8.GetString(z >= 0 ? name[..z] : name).Trim();
        }
    }

    static void Status(F1State s, ReadOnlySpan<byte> b)
    {
        int size = s.Format >= 2026 ? 59 : 55;
        for (int i = 0; i < MaxCars; i++)
        {
            int o = Header + i * size;
            if (b.Length < o + size) break;
            s.Cars[i].VisualTyre = b[o + 26];
            s.Cars[i].TyreAge = b[o + 27];
        }
    }

    // Télémétrie : 60 octets par voiture, 59 au format 2026, puis 3 octets. La vitesse (km/h) vient en premier.
    static void Speed(F1State s, ReadOnlySpan<byte> b)
    {
        int cars = s.Format >= 2026 ? 24 : 22, size = (b.Length - Header - 3) / cars, o = Header + s.PlayerIdx * size;
        if (size is not (59 or 60) || s.PlayerIdx >= cars || s.Spectating != 0) return;
        int speed = U16(b, o);
        if (speed < 500 && speed > s.TopSpeed) s.TopSpeed = speed;
    }

    static void FinalClassification(F1State s, ReadOnlySpan<byte> b, DateTime now)
    {
        int size = s.Format >= 2025 ? 46 : 45, o = Header + 1 + s.PlayerIdx * size;
        if (b.Length < o + size) return;
        s.FinalPosition = b[o];
        s.FinalGrid = b[o + 2];
        s.FinalResult = b[o + 5];
        s.Finished = true;
        if (F1Data.IsRace(s.SessionType) && s.RaceEndedAt == default) s.RaceEndedAt = now;
    }

    static void History(F1State s, ReadOnlySpan<byte> b)
    {
        if (b.Length < Header + 7) return;
        int idx = b[Header];
        if (idx >= MaxCars) return;
        int best = b[Header + 3];   // numéro (1…100) du meilleur tour valide, 0 = aucun
        int lap = Header + 7 + (best - 1) * LapHistorySize;
        s.Cars[idx].BestLapMs = best is >= 1 and <= 100 && b.Length >= lap + 4 ? U32(b, lap) : 0;
    }

    static void Event(F1State s, ReadOnlySpan<byte> b, DateTime now)
    {
        if (b.Length < Header + 4) return;
        var code = Encoding.ASCII.GetString(b.Slice(Header, 4));
        if (code == "SSTA") ClearEnd(s);
        else if (code == "CHQF") s.Chequered = true;
        else if (code == "SEND")
        {
            s.SessionEnded = true;
            if (F1Data.IsRace(s.SessionType) && s.RaceEndedAt == default && RaceDone(s)) s.RaceEndedAt = now;
        }
    }

    // SEND arrive au passage de la ligne, avant le classement officiel, mais aussi quand on quitte en pleine course
    static bool RaceDone(F1State s)
    {
        var me = s.Me;
        return s.Finished || s.Chequered || me.ResultStatus >= 3
            || (s.TotalLaps > 0 && (me.LapNum > s.TotalLaps
                || (me.LapNum == s.TotalLaps && s.TrackLength > 0 && me.LapDistance > s.TrackLength * 0.95f)));
    }
}

/// <summary>Écoute la télémétrie UDP du jeu et, si demandé, la renvoie telle quelle vers d'autres ports.</summary>
public sealed class TelemetryReceiver : IDisposable
{
    readonly object _gate = new();
    readonly F1State _state = new();
    readonly Socket _socket;
    readonly Socket? _forwardSocket;
    readonly List<IPEndPoint> _targets = new();
    readonly Thread _thread;
    volatile bool _stop;

    public int Port { get; }
    /// <summary>Une autre appli écoutait déjà ce port au démarrage (bridge des overlays, SimHub…).</summary>
    public bool SharedPort { get; }

    public TelemetryReceiver(int port, IEnumerable<string> forwardTo)
    {
        Port = port;
        foreach (var target in forwardTo)
        {
            if (!TryEndpoint(target, out var ep))
                AppLog.Write($"⚠️ Renvoi « {target} » ignoré : écris-le sous la forme 127.0.0.1:20778.");
            else if (ep.Port == port && (IPAddress.IsLoopback(ep.Address) || ep.Address.Equals(IPAddress.Any)))
                AppLog.Write($"⚠️ Renvoi « {target} » ignoré : c'est le port d'écoute lui-même.");
            else
                _targets.Add(ep);
        }

        try { SharedPort = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == port); }
        catch { /* information facultative */ }
        if (SharedPort)
            AppLog.Write($"⚠️ Une autre application écoute déjà le port UDP {port} (bridge des overlays, SimHub…) : voir README, « F1 24 avec le bridge des overlays ou SimHub ».");

        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        IgnoreConnectionReset(_socket);
        _socket.ReceiveBufferSize = 1 << 20;
        try { _socket.Bind(new IPEndPoint(IPAddress.Any, port)); }
        catch { _socket.Dispose(); throw; }

        if (_targets.Count > 0)
        {
            _forwardSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            IgnoreConnectionReset(_forwardSocket);
            AppLog.Write("Renvoi de la télémétrie vers " + string.Join(", ", _targets));
        }

        _thread = new Thread(Loop) { IsBackground = true, Name = "f1-udp" };
        _thread.Start();
        AppLog.Write($"Écoute de la télémétrie F1 sur le port UDP {port}");
    }

    public F1State Snapshot() { lock (_gate) return _state.Clone(); }

    void Loop()
    {
        var buffer = new byte[4096];
        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
        while (!_stop)
        {
            int n;
            try { n = _socket.ReceiveFrom(buffer, ref from); }
            catch (SocketException e) when (!_stop && e.SocketErrorCode is SocketError.ConnectionReset or SocketError.MessageSize) { continue; }
            catch
            {
                if (_stop) break;
                Thread.Sleep(200);
                continue;
            }

            if (_forwardSocket != null)
                foreach (var ep in _targets)
                {
                    try { _forwardSocket.SendTo(buffer, 0, n, SocketFlags.None, ep); }
                    catch { /* destinataire absent : sans importance */ }
                }

            try { lock (_gate) F1Parser.Apply(_state, buffer.AsSpan(0, n), DateTime.UtcNow); }
            catch { /* paquet inattendu : ignoré */ }
        }
    }

    // Sans ça, Windows signale une « connexion réinitialisée » sur un socket UDP dès qu'un renvoi tombe sur un port fermé
    static void IgnoreConnectionReset(Socket s)
    {
        const int SIO_UDP_CONNRESET = -1744830452;
        try { s.IOControl(SIO_UDP_CONNRESET, new byte[4], null); } catch { }
    }

    static bool TryEndpoint(string text, out IPEndPoint ep)
    {
        ep = null!;
        var parts = (text ?? "").Trim().Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out int port) || port is < 1 or > 65535) return false;
        string host = parts[0].Equals("localhost", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : parts[0];
        if (!IPAddress.TryParse(host, out var ip)) return false;
        ep = new IPEndPoint(ip, port);
        return true;
    }

    public void Dispose()
    {
        _stop = true;
        try { _socket.Close(); } catch { }
        try { _forwardSocket?.Close(); } catch { }
    }
}
