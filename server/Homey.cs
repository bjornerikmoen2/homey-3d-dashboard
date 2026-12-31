using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

/// <summary>A real Homey, over the home network. It reads everything; what may be switched is decided in House and Layout, and here it is never more than on, off, dimming, pressing a button, and starting a flow.</summary>
public sealed class Homey(HomeyKey k, ILogger? log = null) : IHome
{
    readonly Access access = k.Account is null ? new KeyAccess(k.Address ?? "", k.Key ?? "") : new AccountAccess(k.Name, log);
    double? watts; DateTime askWattsAfter;
    string[]? rights; bool rightsAsked;     // null when Homey doesn't say: then everything can be tried, and Homey itself refuses what the key may not

    public string Name => k.Name;
    public string Kind => "homey";
    public bool CanSet => rightsAsked && (rights is null || MaySet(rights));

    async Task<HttpResponseMessage> Ask(HttpMethod how, string path, string? json, CancellationToken stop)
    {
        for (var first = true; ; first = false)
        {
            var (address, token) = await access.Enter(stop);
            using var ask = new HttpRequestMessage(how, new Uri(address, "/api/manager/" + path));
            ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (json is not null) ask.Content = new StringContent(json, Encoding.UTF8, "application/json");
            var r = await Access.Home.SendAsync(ask, stop);
            if (r.StatusCode != HttpStatusCode.Unauthorized) return r;
            r.Dispose();
            if (!first || !access.Refused(token)) throw new HomeyException("Homey doesn't accept the key.");
        }
    }

    async Task<JsonElement> Get(string path, CancellationToken stop)
    {
        using var r = await Ask(HttpMethod.Get, path, null, stop);
        if (r.StatusCode == HttpStatusCode.Forbidden) throw new HomeyException($"There is no right to read {path.Split('/')[0]}.");
        if (!r.IsSuccessStatusCode) throw new HomeyException($"Homey answered {(int)r.StatusCode} to {path}.");
        await using var body = await r.Content.ReadAsStreamAsync(stop);
        using var j = await JsonDocument.ParseAsync(body, default, stop);
        return j.RootElement.Clone();
    }

    public async Task<(string Id, string? Version)> Ping(CancellationToken stop)
    {
        try { return await Access.Ping((await access.Enter(stop)).Address, stop); }
        catch (Exception e) when (e is HttpRequestException or HomeyException || e is OperationCanceledException && !stop.IsCancellationRequested) { (access as AccountAccess)?.NobodyThere(); throw; }
    }

    /// <summary>What the key may do, such as "homey.device.readonly". Null when Homey doesn't say.</summary>
    public async Task<string[]?> Rights(CancellationToken stop)
    {
        var me = await Get("sessions/session/me", stop);
        foreach (var n in new[] { "intersectedScopes", "scopes" })
            if (me.ValueKind == JsonValueKind.Object && me.TryGetProperty(n, out var s) && s.ValueKind == JsonValueKind.Array) return [.. s.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!)];
        return null;
    }
    static bool Has(string[] rights, params string[] any) => rights.Any(r => r == "homey" || any.Contains(r));
    public static bool MaySet(string[] rights) => Has(rights, "homey.device.control", "homey.device");
    public static bool MayStart(string[] rights) => Has(rights, "homey.flow.start", "homey.flow") && Has(rights, "homey.flow.readonly", "homey.flow");
    public static bool SeesPeople(string[] rights) => Has(rights, "homey.user.readonly", "homey.user");
    public static bool SeesMessages(string[] rights) => Has(rights, "homey.notifications.readonly", "homey.notifications");
    async Task AskRights(CancellationToken stop) { if (rightsAsked) return; try { rights = await Rights(stop); } catch (HomeyException) { } rightsAsked = true; }

    public async Task<(IReadOnlyList<Zone> Zones, IReadOnlyList<Device> Devices)> Read(CancellationToken stop)
    {
        var zones = Get("zones/zone", stop); var devices = Get("devices/device", stop);
        await Task.WhenAll(zones, devices);
        await AskRights(stop);
        return ([.. Items(await zones).Select(z => new Zone(Text(z, "id")!, Text(z, "name") ?? "", Text(z, "parent")))], [.. Items(await devices).Select(AsDevice)]);
    }

    static IEnumerable<JsonElement> Items(JsonElement all) =>
        (all.ValueKind switch { JsonValueKind.Object => all.EnumerateObject().Select(p => p.Value), JsonValueKind.Array => all.EnumerateArray(), _ => [] }).Where(i => i.ValueKind == JsonValueKind.Object && Text(i, "id") is not null);
    static string? Text(JsonElement o, string n) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static object? Plain(JsonElement v) => v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Number => v.GetDouble(), JsonValueKind.String => v.GetString(), _ => null };
    static bool Answers(JsonElement d) => !(d.TryGetProperty("available", out var a) && a.ValueKind == JsonValueKind.False || d.TryGetProperty("ready", out var r) && r.ValueKind == JsonValueKind.False);
    static Device AsDevice(JsonElement d) => new(Text(d, "id")!, Text(d, "name") ?? "", Text(d, "zone") ?? "", Text(d, "virtualClass") ?? Text(d, "class") ?? "other", Answers(d), Values(d).Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value), Buttons(d), Words(d));
    static IEnumerable<(string Id, JsonElement Is)> Capabilities(JsonElement d) =>
        d.TryGetProperty("capabilitiesObj", out var c) && c.ValueKind == JsonValueKind.Object ? c.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object).Select(p => (p.Name, p.Value)) : [];
    /// <summary>A button can be set, but not read. Those for upkeep, such as "reset the meter", are not for everyday use.</summary>
    static Button[] Buttons(JsonElement d) => [.. Capabilities(d).Where(c => Text(c.Is, "type") == "boolean" && Yes(c.Is, "setable") && No(c.Is, "getable") && !Yes(c.Is, "maintenanceAction")).Select(c => new Button(c.Id, Text(c.Is, "title") ?? c.Id))];
    /// <summary>What a vacuum cleaner says that it is doing: Homey's own capability, and the one of the iRobot app. The page looks for them in the same order.</summary>
    static readonly string[] Doing = ["vacuumcleaner_state", "vacuum_state"];
    static Dictionary<string, string>? Words(JsonElement d) =>
        Capabilities(d).Where(c => Doing.Contains(c.Id)).OrderBy(c => Array.IndexOf(Doing, c.Id)).Select(c => c.Is).FirstOrDefault() is { ValueKind: JsonValueKind.Object } s && s.TryGetProperty("values", out var all) && all.ValueKind == JsonValueKind.Array
            ? all.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.Object && Text(v, "id") is not null && Text(v, "title") is not null).DistinctBy(v => Text(v, "id")).ToDictionary(v => Text(v, "id")!, v => Text(v, "title")!) : null;
    static IEnumerable<KeyValuePair<string, object?>> Values(JsonElement d) =>
        Capabilities(d).Select(c => KeyValuePair.Create(c.Id, c.Is.TryGetProperty("value", out var v) ? Plain(v) : null));

    /// <summary>What the house uses right now. The rest (today, prices) waits until a real Homey has shown what its answers look like.</summary>
    public async Task<Energy?> ReadEnergy(CancellationToken stop)
    {
        if (DateTime.UtcNow >= askWattsAfter)
            try
            {
                var live = await Get("energy/live", stop);
                double? W(string n) => live.ValueKind == JsonValueKind.Object && live.TryGetProperty(n, out var t) && t.ValueKind == JsonValueKind.Object && t.TryGetProperty("W", out var w) && w.ValueKind == JsonValueKind.Number ? w.GetDouble() : null;
                watts = W("totalCumulative") ?? W("totalConsumed");
                askWattsAfter = DateTime.UtcNow.AddSeconds(watts is null ? 300 : 10);
            }
            catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested) { watts = null; askWattsAfter = DateTime.UtcNow.AddMinutes(5); log?.LogInformation("{Name}: no power reading ({Message})", Name, e.Message); }
        return watts is { } now ? new(Math.Round(now), null, null) : null;
    }

    /// <summary>Flows are shown when they lie in a folder with this name, or in a folder inside it. So their owner decides in the Homey app what everybody at home may start.</summary>
    public const string Folder = "Dashboard";
    Flow[]? flows; long askFlowsAfter;
    readonly ConcurrentDictionary<string, long> refused = new();

    /// <summary>Something the key may not see, or that this Homey doesn't have, is left out and tried again after five minutes.</summary>
    async Task<T[]?> Maybe<T>(string what, bool? may, Func<Task<T[]>> read)
    {
        if (may == false || refused.TryGetValue(what, out var until) && Environment.TickCount64 < until) return null;
        try { return await read(); }
        catch (HomeyException e) { refused[what] = Environment.TickCount64 + 300_000; log?.LogInformation("{Name}: no {What} ({Message})", Name, what, e.Message); return null; }
    }

    public async Task<More> ReadMore(CancellationToken stop)
    {
        await AskRights(stop);
        if (Environment.TickCount64 >= Volatile.Read(ref askFlowsAfter))
        {
            Volatile.Write(ref askFlowsAfter, Environment.TickCount64 + 300_000);     // a long answer: only now and then, and when Homey says that a flow has changed
            flows = await Maybe("flows", rights is null ? null : MayStart(rights), async () => (await AllFlows(stop)).Where(f => f.Shown).Select(f => f.Flow).ToArray());
        }
        return new(flows,
            await Maybe("people", rights is null ? null : SeesPeople(rights), async () => Items(await Get("users/user", stop)).Where(u => !No(u, "enabled") && Text(u, "name") is { Length: > 0 }).Select(u => new Person(Text(u, "id")!, Text(u, "name")!, Yes(u, "present"), Yes(u, "asleep"))).OrderBy(p => p.Name).ToArray()),
            await Maybe("messages", rights is null ? null : SeesMessages(rights), async () => Items(await Get("notifications/notification", stop)).Select(AsMessage).Where(m => m.Text.Length > 0).OrderByDescending(m => m.When).Take(30).ToArray()));
    }
    static bool Yes(JsonElement o, string n) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    static bool No(JsonElement o, string n) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.False;
    static Message AsMessage(JsonElement m)
    {
        var text = (Text(m, "excerpt") ?? "").Replace("**", "").Trim();     // Homey marks names with **
        return new(Text(m, "id")!, text.Length > 300 ? text[..300] + "…" : text, DateTimeOffset.TryParse(Text(m, "dateCreated"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t : default);
    }

    /// <summary>Every flow, where it lies, and whether the page may show it.</summary>
    public async Task<(Flow Flow, string Where, bool Shown)[]> AllFlows(CancellationToken stop)
    {
        var plain = Get("flow/flow", stop); var advanced = Get("flow/advancedflow", stop); var folders = Get("flow/flowfolder", stop);
        await Task.WhenAll(plain, advanced, folders);
        var byId = Items(await folders).ToDictionary(f => Text(f, "id")!, f => (Name: (Text(f, "name") ?? "").Trim(), Parent: Text(f, "parent")));
        string[] Path(string? f) { var p = new List<string>(); for (; f is not null && p.Count < 20 && byId.TryGetValue(f, out var x); f = x.Parent) p.Insert(0, x.Name); return [.. p]; }
        return [.. Items(await plain).Select(f => (f, false)).Concat(Items(await advanced).Select(f => (f, true))).Select(x =>
        {
            var path = Path(Text(x.Item1, "folder"));
            return (new Flow(Text(x.Item1, "id")!, (Text(x.Item1, "name") ?? "").Trim(), x.Item2), string.Join(" / ", path), path.Contains(Folder, StringComparer.OrdinalIgnoreCase) && !No(x.Item1, "enabled") && !No(x.Item1, "triggerable") && !Yes(x.Item1, "broken"));
        }).OrderBy(x => x.Item1.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task Start(Flow flow, CancellationToken stop)
    {
        using var r = await Ask(HttpMethod.Post, $"flow/{(flow.Advanced ? "advancedflow" : "flow")}/{Uri.EscapeDataString(flow.Id)}/trigger", "{}", stop);
        if (r.StatusCode == HttpStatusCode.Forbidden) throw new HomeyException($"The key for {Name} may not start flows.");
        if (!r.IsSuccessStatusCode) throw new HomeyException($"Homey couldn't start it{await Why(r, stop)}");
    }

    static readonly string[] Besides = ["flow", "users", "presence", "notifications"];
    public async Task<Task> Follow(Action<Change> changed, Action more, CancellationToken stop)
    {
        var (id, _) = await Ping(stop);
        var ids = Items(await Get("devices/device", stop)).Select(d => Text(d, "id")!).ToArray();
        var (address, token) = await access.Enter(stop);     // after the first question, so that it is a token that works
        HomeyLive? live = null;
        live = new HomeyLive((uri, what, data) =>
        {
            if (uri.StartsWith("homey:manager:") && Besides.Contains(uri[14..])) { if (uri.EndsWith(":flow")) { if (what.StartsWith("flowcard")) return; Volatile.Write(ref askFlowsAfter, 0); } more(); return; }
            var device = uri.StartsWith("homey:device:") ? uri[13..] : data.ValueKind == JsonValueKind.Object ? Text(data, "id") : null;
            if (device is null || data.ValueKind != JsonValueKind.Object) return;
            if (what == "capability") { if (Text(data, "capabilityId") is { } c && data.TryGetProperty("value", out var v)) changed(new(device, c, Plain(v))); }
            else if (what is "update" or "device.update") { if (data.TryGetProperty("available", out _)) changed(new(device, "available", Answers(data))); foreach (var (c, v) in Values(data)) changed(new(device, c, v)); }
            else if (what == "device.create") _ = live!.Subscribe(["homey:device:" + device], stop).ContinueWith(t => t.Exception, TaskScheduler.Default);
        });
        try
        {
            var ended = await live.Start(address, token, id, stop);
            await live.Subscribe([.. ids.Select(d => "homey:device:" + d).Prepend("homey:manager:devices")], stop);
            log?.LogInformation("{Name}: following {Count} devices live", Name, ids.Length);
            foreach (var b in Besides) _ = live.Subscribe(["homey:manager:" + b], stop).ContinueWith(t => t.Exception, TaskScheduler.Default);     // the key may not be allowed to: then they are asked for twice a minute
            return Until(ended, live);
        }
        catch (Exception e) when (!stop.IsCancellationRequested)
        {
            live.Dispose();
            log?.LogWarning("{Name}: no live changes ({Message}). Asking every 10 s instead, and trying again in 10 minutes", Name, e.Message);
            return Poll(changed, stop);
        }
    }
    static async Task Until(Task ended, HomeyLive live) { using (live) await ended; throw new IOException("Homey ended the connection."); }

    async Task Poll(Action<Change> changed, CancellationToken stop)
    {
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), stop);
            foreach (var d in Items(await Get("devices/device", stop))) { var id = Text(d, "id")!; changed(new(id, "available", Answers(d))); foreach (var (c, v) in Values(d)) changed(new(id, c, v)); }
        }
    }

    sealed class Line { public readonly SemaphoreSlim Turn = new(1, 1); public int OnOff, Dim; }
    readonly ConcurrentDictionary<string, Line> lines = new();

    /// <summary>One at a time for each device, so that the last wish is the one that stays. A slider sends many: those that have been overtaken while they waited are passed over.</summary>
    public async Task Set(string device, string capability, object value, CancellationToken stop)
    {
        if ((capability, value) is not (("onoff", bool) or ("dim", double))) throw new HomeyException("Only switching on, off and dimming is made.");
        var line = lines.GetOrAdd(device, _ => new());
        ref int Last() => ref capability == "dim" ? ref line.Dim : ref line.OnOff;
        var mine = Interlocked.Increment(ref Last());
        await line.Turn.WaitAsync(stop);
        try
        {
            if (Volatile.Read(ref Last()) != mine) return;
            await Put(device, capability, value, stop);
        }
        finally { line.Turn.Release(); }
    }

    /// <summary>In the order they were pressed, and every one of them: "stop" after "start" must not come first.</summary>
    public async Task Press(string device, Button button, CancellationToken stop)
    {
        var line = lines.GetOrAdd(device, _ => new());
        await line.Turn.WaitAsync(stop);
        try { await Put(device, button.Capability, true, stop); }
        finally { line.Turn.Release(); }
    }

    async Task Put(string device, string capability, object value, CancellationToken stop)
    {
        using var r = await Ask(HttpMethod.Put, $"devices/device/{Uri.EscapeDataString(device)}/capability/{Uri.EscapeDataString(capability)}", JsonSerializer.Serialize(new { value }), stop);
        if (r.StatusCode == HttpStatusCode.Forbidden) throw new HomeyException($"The key for {Name} may only look, not switch.");
        if (!r.IsSuccessStatusCode) throw new HomeyException($"Homey couldn't do it{await Why(r, stop)}");
    }

    /// <summary>What Homey says was wrong. Often it is the app of that device that says it, and the number alone helps nobody.</summary>
    static async Task<string> Why(HttpResponseMessage r, CancellationToken stop)
    {
        var words = "";
        try
        {
            using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync(stop));
            if (j.RootElement.ValueKind == JsonValueKind.Object) words = new[] { "error_description", "error", "message" }.Select(n => Text(j.RootElement, n)).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "";
        }
        catch (JsonException) { }
        words = string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return $" ({(int)r.StatusCode}){(words == "" ? "" : ": " + (words.Length > 200 ? words[..200] + "…" : words))}{(words != "" && ".!?".Contains(words[^1]) && words.Length <= 200 ? "" : ".")}";
    }
}
