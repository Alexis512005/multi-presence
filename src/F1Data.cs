namespace MultiPresence;

/// <summary>Tables de la spécification « F1 24 UDP Specification » (annexes), traduites.</summary>
static class F1Data
{
    public sealed record Track(string Name, string Circuit, string Iso);

    // Index = m_trackId
    static readonly Track[] Tracks =
    {
        new("Melbourne", "Circuit de l'Albert Park", "au"),
        new("Paul Ricard", "Circuit Paul Ricard", "fr"),
        new("Shanghai", "Circuit international de Shanghai", "cn"),
        new("Bahreïn", "Circuit international de Bahreïn", "bh"),
        new("Barcelone", "Circuit de Barcelone-Catalogne", "es"),
        new("Monaco", "Circuit de Monaco", "mc"),
        new("Montréal", "Circuit Gilles-Villeneuve", "ca"),
        new("Silverstone", "Circuit de Silverstone", "gb"),
        new("Hockenheim", "Hockenheimring", "de"),
        new("Hungaroring", "Hungaroring", "hu"),
        new("Spa-Francorchamps", "Circuit de Spa-Francorchamps", "be"),
        new("Monza", "Autodromo nazionale de Monza", "it"),
        new("Singapour", "Circuit urbain de Marina Bay", "sg"),
        new("Suzuka", "Circuit de Suzuka", "jp"),
        new("Abou Dabi", "Circuit Yas Marina", "ae"),
        new("Austin", "Circuit des Amériques", "us"),
        new("Interlagos", "Autódromo José Carlos Pace", "br"),
        new("Spielberg", "Red Bull Ring", "at"),
        new("Sotchi", "Autodrome de Sotchi", "ru"),
        new("Mexico", "Autódromo Hermanos Rodríguez", "mx"),
        new("Bakou", "Circuit urbain de Bakou", "az"),
        new("Bahreïn (court)", "Bahreïn, tracé court", "bh"),
        new("Silverstone (court)", "Silverstone, tracé court", "gb"),
        new("Austin (court)", "Circuit des Amériques, tracé court", "us"),
        new("Suzuka (court)", "Suzuka, tracé court", "jp"),
        new("Hanoï", "Circuit de Hanoï", "vn"),
        new("Zandvoort", "Circuit de Zandvoort", "nl"),
        new("Imola", "Autodromo Enzo e Dino Ferrari", "it"),
        new("Portimão", "Autódromo Internacional do Algarve", "pt"),
        new("Djeddah", "Circuit urbain de la corniche de Djeddah", "sa"),
        new("Miami", "Autodrome international de Miami", "us"),
        new("Las Vegas", "Circuit urbain de Las Vegas", "us"),
        new("Losail", "Circuit international de Losail", "qa"),
    };

    public static Track? TrackOf(int id) => id >= 0 && id < Tracks.Length ? Tracks[id] : null;

    // Index = m_sessionType
    static readonly string[] Sessions =
    {
        "Session", "Essais libres 1", "Essais libres 2", "Essais libres 3", "Essais courts",
        "Q1", "Q2", "Q3", "Qualif courte", "Qualif sur un tour",
        "Sprint Shootout 1", "Sprint Shootout 2", "Sprint Shootout 3", "Sprint Shootout court", "Sprint Shootout sur un tour",
        "Course", "Course 2", "Course 3", "Contre-la-montre",
    };

    public static bool IsRace(int type) => type is >= 15 and <= 17;
    public static bool IsTimeTrial(int type) => type == 18;

    public static string SessionName(int type, byte[] weekend)
    {
        // Week-end sprint (avec Sprint Shootout) : la première course est le sprint, la seconde le Grand Prix
        bool sprintWeekend = weekend.Any(t => t is >= 10 and <= 14);
        if (sprintWeekend && type == 15 && weekend.Contains((byte)16)) return "Sprint";
        if (sprintWeekend && type == 16) return "Course";
        return type >= 0 && type < Sessions.Length ? Sessions[type] : "Session";
    }

    public static string? GameMode(int id) => id switch
    {
        0 => "Mode événement",
        3 => "Grand Prix",
        4 => "Grand Prix '23",
        5 => "Contre-la-montre",
        6 => "Écran partagé",
        7 => "Multijoueur personnalisé",
        8 => "Ligue en ligne",
        11 => "Invitation carrière",
        12 => "Invitation championnat",
        13 => "Championnat",
        14 => "Championnat en ligne",
        15 => "Événement hebdo en ligne",
        17 => "Mode histoire",
        19 => "Carrière '22",
        20 => "Carrière '22 en ligne",
        21 => "Carrière '23",
        22 => "Carrière '23 en ligne",
        23 => "Carrière pilote",
        24 => "Carrière en ligne",
        25 => "Carrière My Team",
        26 => "Carrière défis",
        _ => null,
    };

    public static string? Team(int id, int myTeam)
    {
        if (myTeam == 1) return "Mon écurie";
        return id switch
        {
            0 => "Mercedes", 1 => "Ferrari", 2 => "Red Bull Racing", 3 => "Williams", 4 => "Aston Martin",
            5 => "Alpine", 6 => "RB", 7 => "Haas", 8 => "McLaren", 9 => "Sauber",
            _ => null,
        };
    }

    // m_visualTyreCompound (F1 moderne, F1 classique, F2)
    public static string? Tyre(int visual) => visual switch
    {
        16 or 20 => "🔴 Tendres",
        17 or 21 => "🟡 Mediums",
        18 or 22 => "⚪ Durs",
        19 => "🟣 Super-tendres",
        7 => "🟢 Intermédiaires",
        8 or 15 => "🔵 Pluie",
        9 => "Pneus secs",
        10 => "Pneus pluie",
        _ => null,
    };

    public static string? Weather(int id) => id switch
    {
        0 => "☀️ Ensoleillé",
        1 => "🌤️ Quelques nuages",
        2 => "☁️ Couvert",
        3 => "🌦️ Pluie légère",
        4 => "🌧️ Forte pluie",
        5 => "⛈️ Orage",
        _ => null,
    };

    public static string LapTime(uint ms) => $"{ms / 60000}:{ms / 1000 % 60:00}.{ms % 1000:000}";
}
