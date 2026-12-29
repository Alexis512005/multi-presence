using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace MultiPresence;

/// <summary>
/// X4: Foundations : l'en-tête de la sauvegarde donne le secteur, le nom du joueur et le temps de jeu. Le secteur y est un numéro
/// de texte (« {20004,230011} ») dont le nom français est dans les archives du jeu.
/// Seules les sauvegardes écrites depuis le lancement du jeu comptent.
/// </summary>
public sealed class X4Saves : IGameDetails
{
    readonly string _root;
    readonly string? _gameDir;
    GameDetails? _details;
    DateTime? _session;
    DateTime _next, _readTime;
    Dictionary<(int Page, int Id), string>? _texts;

    public X4Saves(string? root = null, string? gameDir = null)
    {
        _root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Egosoft", "X4");
        _gameDir = gameDir;
    }

    public GameDetails? Read(DateTime? gameStart, DateTime now)
    {
        if (gameStart != _session) { _session = gameStart; _details = null; _next = _readTime = DateTime.MinValue; }
        if (gameStart is not { } start || now < _next) return _details;
        _next = now.AddSeconds(5);
        try
        {
            if (!Directory.Exists(_root)) return _details;
            var latest = new DirectoryInfo(_root).EnumerateFiles("*.xml.gz", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            if (latest == null || latest.LastWriteTimeUtc < start || latest.LastWriteTimeUtc == _readTime) return _details;
            if (Parse(latest.FullName) is { } d) { _details = d; _readTime = latest.LastWriteTimeUtc; }   // sinon, en cours d'écriture : on réessaie
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { }
        return _details;
    }

    public GameDetails? Parse(string file)
    {
        // Le fichier décompressé peut dépasser 500 Mo : seul le début est lu
        var buffer = new byte[4096];
        int n;
        using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var gz = new GZipStream(fs, CompressionMode.Decompress))
            n = gz.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        string head = Encoding.UTF8.GetString(buffer, 0, n);

        var player = Regex.Match(head, "<player [^>]*>");
        if (!player.Success) return null;
        string Attribute(string tag, string name) => Regex.Match(tag, $" {name}=\"([^\"]*)\"") is { Success: true } a ? WebUtility.HtmlDecode(a.Groups[1].Value) : "";
        string? sector = Sector(Attribute(player.Value, "location"));
        var line2 = new List<string>();
        if (Attribute(player.Value, "name") is { Length: > 0 } who) line2.Add(who);
        if (double.TryParse(Attribute(Regex.Match(head, "<game [^>]*>").Value, "time"), CultureInfo.InvariantCulture, out double s) && s >= 60)
            line2.Add(s >= 3600 ? $"{(int)(s / 3600)} h de jeu" : $"{(int)(s / 60)} min de jeu");
        return new GameDetails(sector != null ? "📍 " + sector : "En jeu", line2.Count == 0 ? null : string.Join(" · ", line2));
    }

    string? Sector(string location)
    {
        if (location.Length == 0) return null;
        if (!location.Contains('{')) return location;
        _texts ??= LoadTexts();
        string text = Resolve(location, 0);
        return text.Length > 0 && !text.Contains('{') ? text : null;
    }

    // « {20003,30001} {20402,9}(Memory of Profit IX) » : renvois vers d'autres textes, et commentaires des traducteurs entre parenthèses
    string Resolve(string text, int depth)
    {
        text = Regex.Replace(text, @"(?<!\\)\([^()]*(?<!\\)\)", "");
        if (depth < 6)
            text = Regex.Replace(text, @"\{\s*(\d+)\s*,\s*(\d+)\s*\}", m =>
                int.TryParse(m.Groups[1].Value, out int page) && int.TryParse(m.Groups[2].Value, out int id) && _texts!.TryGetValue((page, id), out var t) ? Resolve(t, depth + 1) : m.Value);
        return Regex.Replace(text.Replace(@"\(", "(").Replace(@"\)", ")"), @"\s+", " ").Trim();
    }

    Dictionary<(int, int), string> LoadTexts()
    {
        var texts = new Dictionary<(int, int), string>();
        try
        {
            string? dir = _gameDir;
            if (dir == null)
                foreach (var p in Process.GetProcessesByName("X4"))
                    using (p) { try { dir ??= Path.GetDirectoryName(p.MainModule?.FileName); } catch { /* accès refusé */ } }
            if (dir == null) return texts;
            // Archives numérotées : la plus haute remplace les autres. l033 = français, l044 = anglais
            foreach (var name in new[] { "t/0001-l033.xml", "t/0001-l044.xml" })
                foreach (var cat in Directory.EnumerateFiles(dir, "??.cat").OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    if (Extract(cat, name) is not { } xml) continue;
                    using var r = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
                    int page = 0;
                    while (r.Read())
                    {
                        if (r.NodeType != XmlNodeType.Element) continue;
                        if (r.Name == "page") int.TryParse(r.GetAttribute("id"), out page);
                        // 20004 : secteurs, qui renvoient aux systèmes (20003), à leurs noms (20005), aux chiffres romains (20402)…
                        else if (r.Name == "t" && page is >= 20000 and < 21000 && int.TryParse(r.GetAttribute("id"), out int id)) texts[(page, id)] = r.ReadString();
                    }
                    return texts;
                }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException) { AppLog.Write("X4 : noms des secteurs illisibles : " + e.Message); }
        return texts;
    }

    // Index .cat : « chemin taille date md5 » par ligne ; les contenus se suivent dans le .dat
    static byte[]? Extract(string cat, string name)
    {
        long offset = 0;
        foreach (var line in File.ReadLines(cat))
        {
            var parts = line.Split(' ');
            if (parts.Length < 4 || !long.TryParse(parts[^3], out long size)) continue;
            if (line.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase))
            {
                using var fs = new FileStream(Path.ChangeExtension(cat, ".dat"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                fs.Seek(offset, SeekOrigin.Begin);
                var data = new byte[size];
                fs.ReadExactly(data);
                return data;
            }
            offset += size;
        }
        return null;
    }
}
