using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MultiPresence;

/// <summary>Une présence Discord (« activity » de SET_ACTIVITY). Horodatages en secondes Unix.</summary>
public sealed class Presence
{
    public string? Name, Details, State, LargeImage, LargeText, SmallImage, SmallText;
    public long? Start, End;
    public List<ButtonConfig> Buttons { get; } = new();
    /// <summary>Partie de la ligne 2 qui change sans arrêt (vitesse) : ses changements ne sont pas écrits dans le journal.</summary>
    public string? Live;
    /// <summary>Autres pages du carrousel (lignes 1 et 2) : mission, contrat, chantier… La page de base est celle de la présence.</summary>
    public List<(string Details, string? State)> Pages { get; } = new();

    public static readonly JsonSerializerOptions JsonOut = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Même contenu ? Les horodatages peuvent dériver de 15 s sans renvoi (Discord limite les mises à jour).</summary>
    public bool SameAs(Presence? o) =>
        o != null && Name == o.Name && Details == o.Details && State == o.State && LargeImage == o.LargeImage && LargeText == o.LargeText
        && SmallImage == o.SmallImage && SmallText == o.SmallText && Near(Start, o.Start) && Near(End, o.End)
        && Buttons.Count == o.Buttons.Count
        && Buttons.Zip(o.Buttons).All(p => p.First.Label == p.Second.Label && p.First.Url == p.Second.Url);

    static bool Near(long? a, long? b) => a.HasValue == b.HasValue && (!a.HasValue || Math.Abs(a.Value - b!.Value) <= 15);

    // Discord refuse les textes de moins de 2 caractères et coupe à 128
    static string? Clip(string? s, int max = 128)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        if (s.Length < 2) s += "⠀";
        if (s.Length > max)
        {
            int cut = max - 1;
            if (char.IsHighSurrogate(s[cut - 1])) cut--;   // ne pas couper un emoji en deux
            s = s[..cut] + "…";
        }
        return s;
    }

    public JsonObject ToJson()
    {
        var a = new JsonObject();
        if (Clip(Name) is { } name) a["name"] = name;   // remplace le nom de l'application Discord
        if (Clip(Details) is { } details) a["details"] = details;
        if (Clip(State) is { } state) a["state"] = state;
        if (Start.HasValue || End.HasValue)
        {
            var t = new JsonObject();
            if (Start.HasValue) t["start"] = Start.Value;
            if (End.HasValue) t["end"] = End.Value;
            a["timestamps"] = t;
        }
        var assets = new JsonObject();
        if (!string.IsNullOrWhiteSpace(LargeImage)) assets["large_image"] = LargeImage.Trim();
        if (Clip(LargeText) is { } lt) assets["large_text"] = lt;
        if (!string.IsNullOrWhiteSpace(SmallImage)) assets["small_image"] = SmallImage.Trim();
        if (Clip(SmallText) is { } st) assets["small_text"] = st;
        if (assets.Count > 0) a["assets"] = assets;
        if (Buttons.Count > 0)
            a["buttons"] = new JsonArray(Buttons.Select(b => (JsonNode)new JsonObject { ["label"] = Clip(b.Label, 32), ["url"] = b.Url }).ToArray());
        return a;
    }

    public string Describe() => string.Join(" — ", new[] { Name, Details, State }.Where(x => !string.IsNullOrWhiteSpace(x)));

    /// <summary>Pour le journal : sans la partie qui bouge sans arrêt.</summary>
    public string LogText() => Live == null ? Describe() : Describe().Replace(" · " + Live, "").Replace(" — " + Live, "");

    /// <summary>Base commune à tous les jeux : nom, image et boutons.</summary>
    public static Presence For(Config cfg, GameConfig game)
    {
        var p = new Presence
        {
            Name = string.IsNullOrWhiteSpace(game.Name) ? null : game.Name.Trim(),
            LargeImage = string.IsNullOrWhiteSpace(game.Image) ? null : game.Image.Trim(),
        };
        foreach (var b in cfg.Buttons)
        {
            if (p.Buttons.Count == 2) break;
            if (b == null || string.IsNullOrWhiteSpace(b.Label)) continue;
            if (!Uri.TryCreate(b.Url?.Trim(), UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp)) continue;
            p.Buttons.Add(new ButtonConfig { Label = b.Label.Trim(), Url = u.AbsoluteUri });
        }
        return p;
    }

    public static Presence Menus(Config cfg, GameConfig game, DateTime? gameStart, string details = "Dans les menus")
    {
        var p = For(cfg, game);
        p.Details = details;
        if (cfg.ShowTimer && gameStart.HasValue) p.Start = Unix(gameStart.Value);
        return p;
    }

    public static long Unix(DateTime utc) => (long)(utc - DateTime.UnixEpoch).TotalSeconds;
}
