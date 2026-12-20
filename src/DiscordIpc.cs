using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;

namespace MultiPresence;

/// <summary>
/// Client RPC local de Discord (tube nommé \\.\pipe\discord-ipc-N).
/// Trame : opcode (int32 LE), longueur (int32 LE), JSON UTF-8.
/// Opcodes : 0 poignée de main, 1 message, 2 fermeture, 3 ping, 4 pong.
/// </summary>
public sealed class DiscordIpc : IDisposable
{
    readonly string _appId;
    readonly object _writeGate = new();
    readonly ManualResetEventSlim _answered = new();
    NamedPipeClientStream? _pipe;

    public bool Ready { get; private set; }
    public bool BadAppId { get; private set; }
    public string? User { get; private set; }
    public string? Error { get; private set; }

    public DiscordIpc(string appId) => _appId = appId;

    /// <summary>Se connecte et attend la réponse READY de Discord (6 s maximum).</summary>
    public bool Connect()
    {
        for (int i = 0; i < 10 && _pipe == null; i++)
        {
            var p = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try { p.Connect(200); _pipe = p; }
            catch { p.Dispose(); }
        }
        if (_pipe == null) { Error = "Discord n'est pas lancé"; return false; }

        var pipe = _pipe;
        _ = Task.Run(() => ReadLoop(pipe));
        if (Send(0, new JsonObject { ["v"] = 1, ["client_id"] = _appId }))
            _answered.Wait(TimeSpan.FromSeconds(6));
        if (!Ready)
        {
            Error ??= "Discord ne répond pas";
            Dispose();
        }
        return Ready;
    }

    /// <summary>Affiche une présence, ou l'efface avec null.</summary>
    public bool SetActivity(JsonObject? activity)
    {
        if (!Ready) return false;
        var args = new JsonObject { ["pid"] = Environment.ProcessId };
        if (activity != null) args["activity"] = activity;
        return Send(1, new JsonObject { ["cmd"] = "SET_ACTIVITY", ["args"] = args, ["nonce"] = Guid.NewGuid().ToString() });
    }

    async Task ReadLoop(NamedPipeClientStream pipe)
    {
        var head = new byte[8];
        try
        {
            while (true)
            {
                await pipe.ReadExactlyAsync(head);
                int op = BinaryPrimitives.ReadInt32LittleEndian(head);
                int len = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
                if (len is < 0 or > 1 << 20) throw new IOException("trame Discord invalide");
                var body = new byte[len];
                await pipe.ReadExactlyAsync(body);
                Handle(op, JsonNode.Parse(Encoding.UTF8.GetString(body)) as JsonObject, pipe);
            }
        }
        catch (Exception)
        {
            if (Ready) Error ??= "connexion à Discord perdue";
        }
        finally
        {
            Ready = false;
            _answered.Set();
        }
    }

    void Handle(int op, JsonObject? msg, NamedPipeClientStream pipe)
    {
        switch (op)
        {
            case 1:
                string? cmd = Str(msg?["cmd"]), evt = Str(msg?["evt"]);
                if (cmd == "DISPATCH" && evt == "READY")
                {
                    var user = msg?["data"]?["user"];
                    User = Str(user?["global_name"]) ?? Str(user?["username"]);
                    Error = null;
                    Ready = true;
                    _answered.Set();
                }
                else if (evt == "ERROR")
                {
                    Error = Str(msg?["data"]?["message"]) ?? "erreur Discord";
                    AppLog.Write($"⚠️ Discord a refusé la présence : {Error}");
                }
                break;

            case 2:   // Discord ferme la connexion (4000 = Application ID invalide)
                int code = msg?["code"] is JsonValue v && v.TryGetValue(out int c) ? c : 0;
                Error = Str(msg?["message"]) ?? "Discord a fermé la connexion";
                if (code == 4000) { BadAppId = true; Error = $"Application ID refusé ({Error})"; }
                pipe.Dispose();
                break;

            case 3:   // ping → pong
                if (msg != null) Send(4, msg.DeepClone());
                break;
        }
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    bool Send(int op, JsonNode payload)
    {
        var pipe = _pipe;
        if (pipe == null) return false;
        var body = Encoding.UTF8.GetBytes(payload.ToJsonString(Presence.JsonOut));
        var frame = new byte[8 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, op);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), body.Length);
        body.CopyTo(frame, 8);
        try
        {
            lock (_writeGate) { pipe.Write(frame); pipe.Flush(); }
            return true;
        }
        catch (Exception)
        {
            Error ??= "connexion à Discord perdue";
            Ready = false;
            return false;
        }
    }

    public void Dispose()
    {
        Ready = false;
        try { _pipe?.Dispose(); } catch { }
        _pipe = null;
    }
}
