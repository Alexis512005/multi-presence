namespace MultiPresence;

/// <summary>Tables des spécifications UDP de F1 24, F1 25 et de l'extension 2026 (annexes), traduites.</summary>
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

    public static Track? TrackOf(int id) => id switch
    {
        39 => new("Silverstone (inversé)", "Silverstone, sens inverse", "gb"),
        40 => new("Spielberg (inversé)", "Red Bull Ring, sens inverse", "at"),
        41 => new("Zandvoort (inversé)", "Zandvoort, sens inverse", "nl"),
        42 => new("Madrid", "Circuit de Madrid", "es"),
        _ => id >= 0 && id < Tracks.Length ? Tracks[id] : null,
    };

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
        3 or 4 => "Grand Prix",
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
        26 or 30 => "Carrière défis",
        27 => "Carrière My Team",
        28 => "Carrière pilote",
        29 => "Carrière en ligne",
        75 => "Mode histoire",
        _ => null,
    };

    public static string? Team(int id, int myTeam, int gameYear)
    {
        if (myTeam == 1) return "Mon écurie";
        return id switch
        {
            0 => "Mercedes", 1 => "Ferrari", 2 => "Red Bull Racing", 3 => "Williams", 4 => "Aston Martin",
            5 => "Alpine", 6 => gameYear >= 25 ? "Racing Bulls" : "RB", 7 => "Haas", 8 => "McLaren", 9 => "Sauber",
            // F1 24 dans F1 25
            185 => "Mercedes", 186 => "Ferrari", 187 => "Red Bull Racing", 188 => "Williams", 189 => "Aston Martin",
            190 => "Alpine", 191 => "RB", 192 => "Haas", 193 => "McLaren", 194 => "Sauber",
            // Saison 2026
            476 => "Mercedes", 477 => "Ferrari", 478 => "Red Bull Racing", 479 => "Williams", 480 => "Aston Martin",
            481 => "Alpine", 482 => "Racing Bulls", 483 => "Haas", 484 => "McLaren", 485 => "Audi", 486 => "Cadillac",
            // F2 2024 et 2025
            158 or 465 => "ART Grand Prix", 159 or 466 => "Campos Racing", 160 or 467 => "Rodin Motorsport", 161 or 468 => "AIX Racing",
            162 or 469 => "DAMS", 163 or 470 => "Hitech", 164 or 471 => "MP Motorsport", 165 or 472 => "Prema Racing",
            166 or 473 => "Trident", 167 or 474 => "Van Amersfoort Racing", 168 or 475 => "Invicta Racing",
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
