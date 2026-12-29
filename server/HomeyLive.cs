using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

/// <summary>Homey's live connection. Homey speaks Socket.IO 2 (Engine.IO 3); this is the small part of it that is needed: say who we are, subscribe, listen.</summary>
sealed class HomeyLive(Action<string, string, JsonElement> tell) : IDisposable
{
    readonly ClientWebSocket ws = new();
    readonly CancellationTokenSource over = new();
    readonly SemaphoreSlim sending = new(1, 1);
    readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> answers = new();
    readonly ConcurrentDictionary<string, TaskCompletionSource> joined = new();
    string space = "/";
    int number;
    long heard = Environment.TickCount64;

    TaskCompletionSource Joined(string n) => joined.GetOrAdd(n, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

    /// <summary>Comes back when Homey has let us in. The task inside ends when the connection does.</summary>
    public async Task<Task> Start(Uri address, string key, string id, CancellationToken stop)
    {
        using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop); slow.CancelAfter(TimeSpan.FromSeconds(15));
        ws.Options.Proxy = null;
        await ws.ConnectAsync(new UriBuilder(address.Scheme == "https" ? "wss" : "ws", address.Host, address.Port, "/socket.io/", "?EIO=3&transport=websocket").Uri, slow.Token);
        var ended = Listen(stop);
        var enter = Enter(key, id, slow.Token);
        if (await Task.WhenAny(enter, ended) == ended) { await ended; throw new IOException("Homey closed the connection."); }
        await enter;
        return ended;
    }

    async Task Enter(string key, string id, CancellationToken stop)
    {
        await Joined("/").Task.WaitAsync(stop);
        var r = await Ask("handshakeClient", new { token = key, homeyId = id }, stop);
        var n = r.ValueKind == JsonValueKind.Object && r.TryGetProperty("namespace", out var x) ? x.GetString() : null;
        if (string.IsNullOrEmpty(n)) throw new IOException("Homey didn't say where to listen.");
        await Send("40" + n, stop);
        await Joined(n).Task.WaitAsync(stop);
        space = n;
    }

    public async Task Subscribe(string[] uris, CancellationToken stop)
    {
        foreach (var some in uris.Chunk(10)) await Task.WhenAll(some.Select(u => Ask("subscribe", u, stop)));
    }

    async Task<JsonElement> Ask(string what, object with, CancellationToken stop)
    {
        var n = Interlocked.Increment(ref number);
        var answer = answers[n] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await Send($"42{(space == "/" ? "" : space + ",")}{n}{JsonSerializer.Serialize(new[] { what, with })}", stop);
            var a = await answer.Task.WaitAsync(TimeSpan.FromSeconds(10), stop);
            if (a.GetArrayLength() > 0 && a[0].ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.False)) throw new IOException("Homey said no: " + Reason(a[0]));
            return a.GetArrayLength() > 1 ? a[1] : default;
        }
        finally { answers.TryRemove(n, out _); }
    }
    static string Reason(JsonElement e)
    {
        var t = e.ValueKind == JsonValueKind.String ? e.GetString()! : e.ValueKind == JsonValueKind.Object && (e.TryGetProperty("error_description", out var d) || e.TryGetProperty("error", out d) || e.TryGetProperty("message", out d)) ? d.ToString() : "no reason given";
        return t.Length > 200 ? t[..200] : t;
    }

    async Task Send(string text, CancellationToken stop)
    {
        await sending.WaitAsync(stop);
        try { await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, stop); } finally { sending.Release(); }
    }

    async Task Listen(CancellationToken stop)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(stop, over.Token);
        var part = new byte[16384]; using var whole = new MemoryStream();
        while (true)
        {
            whole.SetLength(0); WebSocketReceiveResult r;
            do { r = await ws.ReceiveAsync(part, either.Token); if (r.MessageType == WebSocketMessageType.Close) throw new IOException("Homey closed the connection."); whole.Write(part, 0, r.Count); if (whole.Length > 32 << 20) throw new IOException("Homey sent too much at once."); } while (!r.EndOfMessage);
            heard = Environment.TickCount64;
            if (r.MessageType == WebSocketMessageType.Text) await Take(Encoding.UTF8.GetString(whole.GetBuffer(), 0, (int)whole.Length), either.Token);
        }
    }

    async Task Take(string m, CancellationToken stop)
    {
        if (m.Length == 0) return;
        switch (m[0])
        {
            case '0': _ = Beat(m[1..], stop).ContinueWith(t => t.Exception, TaskScheduler.Default); return;
            case '1': throw new IOException("Homey ended the connection.");
            case '2': await Send("3" + m[1..], stop); return;
            case '4' when m.Length > 1: break;
            default: return;
        }
        // "4", what kind, "/namespace,", a number when an answer belongs to a question, and then JSON
        var i = 2; var from = "/";
        if (i < m.Length && m[i] == '/') { var c = m.IndexOf(',', i); if (c < 0) c = m.Length; from = m[i..c]; i = Math.Min(c + 1, m.Length); }
        var j = i; while (j < m.Length && char.IsAsciiDigit(m[j])) j++;
        var n = j > i && int.TryParse(m.AsSpan(i, j - i), out var x) ? x : -1;
        JsonElement body = default;
        if (j < m.Length) try { using var d = JsonDocument.Parse(m.AsMemory(j)); body = d.RootElement.Clone(); } catch (JsonException) { return; }
        switch (m[1])
        {
            case '0': Joined(from).TrySetResult(); return;
            case '1': throw new IOException("Homey ended the connection.");
            case '4': throw new IOException("Homey said no: " + Reason(body));
            case '3' when body.ValueKind == JsonValueKind.Array: if (answers.TryGetValue(n, out var a)) a.TrySetResult(body); return;
            // [what it is about, what happened, the details]
            case '2' when body.ValueKind == JsonValueKind.Array && body.GetArrayLength() >= 3 && body[0].ValueKind == JsonValueKind.String && body[1].ValueKind == JsonValueKind.String: tell(body[0].GetString()!, body[1].GetString()!, body[2]); return;
        }
    }

    /// <summary>Says "still here" as often as Homey asks for, and gives up when nothing comes back.</summary>
    async Task Beat(string hello, CancellationToken stop)
    {
        int every = 5000, wait = 8000;
        try { using var h = JsonDocument.Parse(hello); if (h.RootElement.TryGetProperty("pingInterval", out var a)) every = Math.Clamp(a.GetInt32(), 1000, 25000); if (h.RootElement.TryGetProperty("pingTimeout", out var b)) wait = Math.Clamp(b.GetInt32(), 5000, 30000); } catch (JsonException) { }
        using var clock = new PeriodicTimer(TimeSpan.FromMilliseconds(every));
        while (await clock.WaitForNextTickAsync(stop))
        {
            if (Environment.TickCount64 - heard > every + wait) { ws.Abort(); return; }
            await Send("2", stop);
        }
    }

    public void Dispose() { over.Cancel(); ws.Dispose(); }
}
