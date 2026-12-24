using System.Text;

namespace MultiPresence;

/// <summary>Lecture minimale des sauvegardes Unreal Engine 4 (format GVAS) : juste ce que la présence utilise.</summary>
public static class Gvas
{
    public static object? Get(Dictionary<string, object?> d, string key) => d.TryGetValue(key, out var v) ? v : null;

    public static Dictionary<string, object?> Read(byte[] b)
    {
        var r = new Reader(b);
        if (r.Bytes(4) is not [(byte)'G', (byte)'V', (byte)'A', (byte)'S']) throw new InvalidDataException("pas une sauvegarde Unreal");
        r.I32(); r.I32();                     // versions de sauvegarde et de package
        r.Skip(6); r.I32(); r.Str();          // version du moteur
        r.I32(); r.Skip(r.I32() * 20);        // versions personnalisées
        r.Str();                              // classe de la sauvegarde
        return Props(r);
    }

    /// <summary>null = fichier illisible (en cours d'écriture ou format inattendu).</summary>
    public static Dictionary<string, object?>? TryRead(byte[] b) => Try(() => Read(b));
    /// <summary>Suite de propriétés sans l'en-tête du fichier.</summary>
    public static Dictionary<string, object?>? TryReadBlock(byte[] b) => Try(() => Props(new Reader(b)));

    static T? Try<T>(Func<T> read) where T : class?
    {
        try { return read(); }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or InvalidDataException) { return null; }
    }

    static Dictionary<string, object?> Props(Reader r)
    {
        var d = new Dictionary<string, object?>();
        while (true)
        {
            string name = r.Str();
            if (name is "None" or "") return d;
            string type = r.Str();
            int size = r.I32();
            r.I32();
            d[name] = Value(r, type, size);   // une valeur répétée (tableau statique) garde la dernière
        }
    }

    static void Guid(Reader r) { if (r.U8() != 0) r.Skip(16); }

    static object? Value(Reader r, string type, int size)
    {
        switch (type)
        {
            case "StructProperty":
            {
                string sn = r.Str(); r.Skip(16); Guid(r);
                return Sized(r, size, () => Struct(r, sn));
            }
            case "BoolProperty":
            {
                bool v = r.U8() != 0; Guid(r);
                return v;
            }
            case "ByteProperty":
            case "EnumProperty":
            {
                string en = r.Str(); Guid(r);
                if (type == "ByteProperty" && en == "None") { r.Skip(size); return null; }
                return r.Str();
            }
            case "ArrayProperty":
            {
                string inner = r.Str(); Guid(r);
                return Sized(r, size, () => Array(r, inner, size));
            }
            case "MapProperty":
            case "SetProperty":
            {
                r.Str();
                if (type == "MapProperty") r.Str();
                Guid(r);
                r.Skip(size);
                return null;
            }
        }
        Guid(r);
        switch (type)
        {
            case "StrProperty": case "NameProperty": case "ObjectProperty": return Sized(r, size, r.Str);
            case "IntProperty": return r.I32();
            case "FloatProperty": return r.F32();
            default: r.Skip(size); return null;
        }
    }

    // La taille est connue d'avance : une valeur au format imprévu est sautée sans gêner la suite
    static object? Sized(Reader r, int size, Func<object?> read)
    {
        r.Need(size);
        int end = r.Pos + size;
        var v = Try(read);
        r.Pos = end;
        return v;
    }

    static object? Array(Reader r, string inner, int size)
    {
        int n = r.I32();
        if (inner == "ByteProperty" && n == size - 4) return r.Bytes(n);
        if (inner is not ("StructProperty" or "StrProperty" or "NameProperty")) return null;
        r.Need(n);   // chaque élément prend au moins un octet
        string sn = "";
        if (inner == "StructProperty")
        {
            r.Str(); r.Str(); r.I32(); r.I32();
            sn = r.Str(); r.Skip(16); Guid(r);
        }
        var list = new List<object?>(n);
        for (int i = 0; i < n; i++) list.Add(inner == "StructProperty" ? Struct(r, sn) : r.Str());
        return list;
    }

    static object? Struct(Reader r, string name)
    {
        switch (name)
        {
            case "DateTime": return new DateTime(Math.Clamp(r.I64(), 0, DateTime.MaxValue.Ticks), DateTimeKind.Utc);
            case "Timespan": r.Skip(8); return null;
            case "Guid": r.Skip(16); return null;
            case "Vector": case "Rotator": r.Skip(12); return null;
            case "Quat": r.Skip(16); return null;
            case "LinearColor": r.Skip(16); return null;
            case "Vector2D": r.Skip(8); return null;
            case "IntPoint": r.Skip(8); return null;
            case "Color": r.Skip(4); return null;
            default: return Props(r);
        }
    }

    sealed class Reader(byte[] b)
    {
        public int Pos;
        public void Need(int n) { if (n < 0 || n > b.Length - Pos) throw new InvalidDataException("fin de fichier inattendue"); }
        public byte U8() { Need(1); return b[Pos++]; }
        public int I32() { Need(4); int v = BitConverter.ToInt32(b, Pos); Pos += 4; return v; }
        public float F32() { Need(4); float v = BitConverter.ToSingle(b, Pos); Pos += 4; return v; }
        public long I64() { Need(8); long v = BitConverter.ToInt64(b, Pos); Pos += 8; return v; }
        public byte[] Bytes(int n) { Need(n); var v = b[Pos..(Pos + n)]; Pos += n; return v; }
        public void Skip(int n) { Need(n); Pos += n; }
        public string Str()
        {
            int n = I32();
            if (n == 0) return "";
            if (n > 0) { Need(n); var s = Encoding.Latin1.GetString(b, Pos, n - 1); Pos += n; return s; }
            if (n < -1_000_000) throw new InvalidDataException("chaîne invalide");
            Need(-n * 2); var u = Encoding.Unicode.GetString(b, Pos, (-n - 1) * 2); Pos += -n * 2; return u;
        }
    }
}
