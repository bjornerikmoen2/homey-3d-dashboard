using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>A made-up home, so the dashboard can be tried before the real one is connected. Lights do as they are told; temperatures drift, people walk about, doors open and close.</summary>
public sealed class Pretend : IHome
{
    readonly bool still;
    readonly List<Zone> zones = [];
    readonly Dictionary<string, Device> devices = [];
    readonly Dictionary<string, double> watts = [], normal = [], usual = [];
    readonly Lock gate = new();
    readonly Random chance = new();
    Action<Change> tell = _ => { };
    Action news = () => { };
    readonly List<(Flow Flow, JsonNode Does)> flows = [];
    readonly Dictionary<(string Device, string Button), JsonObject> does = [];
    readonly List<Person> people = [];
    readonly List<Message> messages = [];
    double kWh = 31.4;
    DateTime last = DateTime.Now;

    public Pretend(string file, bool still)
    {
        this.still = still;
        var j = JsonNode.Parse(File.ReadAllText(file), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
        JsonArray List(string name) => j[name] as JsonArray ?? [];     // a home of one's own may leave things out
        foreach (var z in List("zones")) zones.Add(new((string)z!["id"]!, (string)z["name"]!, (string?)z["parent"]));
        foreach (var d in List("devices"))
        {
            var id = (string)d!["id"]!;
            devices[id] = new(id, (string)d["name"]!, (string)d["zone"]!, (string)d["class"]!, (bool?)d["available"] ?? true, d["values"]!.AsObject().ToDictionary(v => v.Key, v => Plain(v.Value)),
                [.. (d["buttons"] as JsonArray ?? []).Select(b => new Button((string)b!["id"]!, (string)b["name"]!))], (d["words"] as JsonObject)?.ToDictionary(w => w.Key, w => (string)w.Value!));
            foreach (var b in d["buttons"] as JsonArray ?? []) if (b!["does"] is JsonObject then) does[(id, (string)b["id"]!)] = then;
            if (d["watts"] is { } w) watts[id] = (double)w;
            if (devices[id].Values.TryGetValue("measure_temperature", out var t) && t is double n) normal[id] = n;
            if (devices[id].Values.TryGetValue("measure_power", out var p) && p is double u) usual[id] = u;
        }
        foreach (var f in List("flows")) flows.Add((new((string)f!["id"]!, (string)f["name"]!), f));
        foreach (var p in List("people")) people.Add(new((string)p!["id"]!, (string)p["name"]!, (bool)p["home"]!, (bool?)p["asleep"] ?? false));
        foreach (var m in List("messages")) messages.Add(new((string)m!["id"]!, (string)m["text"]!, DateTimeOffset.Now.AddMinutes(-(double)m["minutes"]!)));
    }
    static object? Plain(JsonNode? v) => v?.GetValueKind() switch { JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.Number => (double)v, JsonValueKind.String => (string)v!, _ => null };

    public string Kind => "pretend";
    public string Name => "Pretend";
    public bool CanSet => true;

    public Task<(IReadOnlyList<Zone>, IReadOnlyList<Device>)> Read(CancellationToken stop)
    {
        lock (gate) return Task.FromResult<(IReadOnlyList<Zone>, IReadOnlyList<Device>)>((zones, [.. devices.Values.Select(d => d with { Values = new(d.Values) })]));
    }

    public Task<Energy?> ReadEnergy(CancellationToken stop)
    {
        lock (gate)
        {
            var now = 340 + devices.Values.Sum(d => d.Values.GetValueOrDefault("onoff") is true && watts.TryGetValue(d.Id, out var w) ? w * (d.Values.GetValueOrDefault("dim") as double? ?? 1) : d.Values.GetValueOrDefault("measure_power") as double? ?? 0);
            if (!still) { kWh += now / 1000 * (DateTime.Now - last).TotalHours; last = DateTime.Now; }
            // a winter day: dear in the morning and in the afternoon
            double[] prices = [62, 58, 55, 54, 57, 71, 98, 134, 152, 141, 126, 118, 112, 109, 117, 138, 171, 186, 174, 143, 116, 97, 82, 70];
            return Task.FromResult<Energy?>(new(Math.Round(now), Math.Round(kWh, 1), prices));
        }
    }

    public async Task Set(string id, string capability, object value, CancellationToken stop)
    {
        await Task.Delay(60, stop);     // a real lamp takes a moment too
        lock (gate)
        {
            var d = devices[id];
            Put(d, capability, value);
            // as Homey's lamps do it: dimming up switches on, dimming to nothing switches off
            if (capability == "dim" && d.Values.ContainsKey("onoff")) Put(d, "onoff", (double)value > 0);
            if (capability == "onoff" && value is true && d.Values.GetValueOrDefault("dim") is 0.0) Put(d, "dim", 1.0);
        }
    }

    public async Task Press(string id, Button button, CancellationToken stop)
    {
        await Task.Delay(60, stop);
        lock (gate) if (does.TryGetValue((id, button.Capability), out var then)) foreach (var (c, v) in then) Put(devices[id], c, Plain(v));
    }

    public Task<More> ReadMore(CancellationToken stop) { lock (gate) return Task.FromResult(new More([.. flows.Select(f => f.Flow)], [.. people], [.. messages])); }

    public async Task Start(Flow flow, CancellationToken stop)
    {
        await Task.Delay(60, stop);
        lock (gate)
        {
            var does = flows.First(f => f.Flow.Id == flow.Id).Does;
            if (does["lightsOff"] is not null) foreach (var d in devices.Values.Where(d => d.Class == "light" && d.Available && d.Values.ContainsKey("onoff"))) Put(d, "onoff", false);
            if (does["dim"] is JsonObject dim) foreach (var (id, v) in dim) { Put(devices[id], "dim", (double)v!); Put(devices[id], "onoff", (double)v! > 0); }
            Say($"The flow {flow.Name} was started");
        }
    }
    void Say(string text) { messages.Insert(0, new(Guid.NewGuid().ToString(), text, DateTimeOffset.Now)); if (messages.Count > 30) messages.RemoveAt(30); news(); }

    public Task<Task> Follow(Action<Change> changed, Action more, CancellationToken stop) { lock (gate) { tell = changed; news = more; } return Task.FromResult(Tick(stop)); }
    async Task Tick(CancellationToken stop)
    {
        using var clock = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await clock.WaitForNextTickAsync(stop)) if (!still) lock (gate) Live();
    }

    void Put(Device d, string capability, object? value) { if (!Equals(d.Values.GetValueOrDefault(capability), value)) { d.Values[capability] = value; tell(new(d.Id, capability, value)); } }

    void Live()
    {
        if (people.Count > 0 && chance.Next(45) == 0) { var i = chance.Next(people.Count); var p = people[i] = people[i] with { Home = !people[i].Home, Asleep = false }; Say(p.Home ? $"{p.Name} came home" : $"{p.Name} left home"); }
        foreach (var d in devices.Values)
        {
            if (!d.Available) continue;
            if (normal.TryGetValue(d.Id, out var n) && chance.Next(12) == 0) Put(d, "measure_temperature", Math.Round(n + (chance.NextDouble() - .5) * .8, 1));
            if (d.Values.GetValueOrDefault("alarm_motion") is bool moving && chance.Next(moving ? 6 : 25) == 0) Put(d, "alarm_motion", !moving);
            if (d.Values.GetValueOrDefault("alarm_contact") is bool open && d.Class == "sensor" && chance.Next(open ? 10 : 120) == 0) Put(d, "alarm_contact", !open);
            if (usual.TryGetValue(d.Id, out var p) && p > 0 && chance.Next(5) == 0) Put(d, "measure_power", Math.Round(p * (.95 + chance.NextDouble() * .1)));
        }
    }
}
