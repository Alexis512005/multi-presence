namespace MultiPresence;

/// <summary>Journal texte (log.txt à côté de config.json), gardé sous 1 Mo.</summary>
static class AppLog
{
    static readonly object Gate = new();
    static string? _path;

    public static void Init(string path)
    {
        _path = path;
        try
        {
            var fi = new FileInfo(path);
            if (fi.Exists && fi.Length > 1_000_000) File.Move(path, path + ".old", true);
        }
        catch { /* journal facultatif */ }
    }

    public static void Write(string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} · {message}{Environment.NewLine}";
        lock (Gate)
        {
            try { if (_path != null) File.AppendAllText(_path, line); }
            catch { /* journal facultatif */ }
        }
    }
}
