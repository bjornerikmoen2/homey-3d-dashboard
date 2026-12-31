using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;

/// <summary>Keeps the latest state of the smart home (one Homey, or several), tells every open page about changes, and checks what a page asks for.</summary>
public sealed class House(IHome[] homes, Layout layout, ILogger log)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    readonly ConcurrentDictionary<Channel<string>, byte> pages = new();
    readonly Lock gate = new();
    readonly State[] states = [.. homes.Select(h => new State(h))];
    sealed class State(IHome home)
    {
        public readonly IHome Home = home;
        public Dictionary<string, Device> Devices = [];
        public Dictionary<string, string> ZoneNames = [];
        public Energy? Energy;
        public More More = new(null, null, null);
        public readonly SemaphoreSlim News = new(0);     // the home says that there is something new besides the devices
        public bool Connected;
        public List<Change>? Early;     // what happens while everything is being read
    }

    /// <summary>Runs as long as the program does. Each home on its own: when one is lost, the others go on.</summary>
    public Task Run(CancellationToken stop) => Task.WhenAll(states.Select(s => Run(s, stop)));

    async Task Run(State s, CancellationToken stop)
    {
        for (var pause = 1; !stop.IsCancellationRequested; pause = Math.Min(pause * 2, 60))
            try
            {
                using var lost = CancellationTokenSource.CreateLinkedTokenSource(stop);
                try
                {
                    // first follow, then read: nothing that happens in between is missed
                    var follow = await s.Home.Follow(c => { lock (gate) { s.Early?.Add(c); Apply(s, c); } }, () => s.News.Release(), lost.Token);
                    await ReadAll(s, lost.Token);
                    pause = 1;
                    await await Task.WhenAny(follow, Again(s, lost.Token), AgainMore(s, lost.Token));     // ends by itself: quietly start over
                    await Task.Delay(1000, stop);
                }
                finally { await lost.CancelAsync(); }
            }
            catch (Exception e) when (!stop.IsCancellationRequested)
            {
                log.LogWarning("No connection to {Name}: {Message} Trying again in {Pause} s", s.Home.Name, e.Message, pause);
                lock (gate) { s.Connected = false; Send("lost", new { lost = Lost() }); }
                await Task.Delay(TimeSpan.FromSeconds(pause), stop).ContinueWith(_ => { }, CancellationToken.None);
            }
            catch (OperationCanceledException) { }
    }

    async Task ReadAll(State s, CancellationToken stop)
    {
        lock (gate) s.Early = [];
        try
        {
            var (zones, all) = await s.Home.Read(stop);
            var e = await s.Home.ReadEnergy(stop);
            var more = await s.Home.ReadMore(stop);
            lock (gate)
            {
                var before = s.Connected ? JsonSerializer.Serialize(Everything(), Json) : null;
                s.ZoneNames = zones.ToDictionary(z => z.Id, z => z.Name); s.Devices = all.ToDictionary(d => d.Id); s.Energy = e; s.More = more; s.Connected = true;
                foreach (var c in s.Early) Apply(s, c, silent: true);
                if (JsonSerializer.Serialize(Everything(), Json) != before) Send("home", Everything());
            }
        }
        finally { lock (gate) s.Early = null; }
    }

    /// <summary>The power reading every five seconds, and everything once more every five minutes: new devices, new names, and whatever was missed.</summary>
    async Task Again(State s, CancellationToken stop)
    {
        using var clock = new PeriodicTimer(TimeSpan.FromSeconds(5));
        for (var i = 1; await clock.WaitForNextTickAsync(stop); i++)
        {
            if (i % 60 == 0) { await ReadAll(s, stop); continue; }
            var e = await s.Home.ReadEnergy(stop);
            lock (gate) { s.Energy = e; Send("energy", Power()); }
        }
    }

    /// <summary>Flows, people and messages: a moment after the home says that something is new, and otherwise twice a minute.</summary>
    async Task AgainMore(State s, CancellationToken stop)
    {
        while (true)
        {
            if (await s.News.WaitAsync(TimeSpan.FromSeconds(30), stop)) await Task.Delay(300, stop);     // several often come together
            while (s.News.Wait(0)) { }
            var more = await s.Home.ReadMore(stop);
            lock (gate)
            {
                var before = JsonSerializer.Serialize(Rest(), Json);
                s.More = more;
                if (JsonSerializer.Serialize(Rest(), Json) != before) Send("more", Rest());
            }
            await Task.Delay(1000, stop);
        }
    }

    void Apply(State s, Change c, bool silent = false)
    {
        if (!s.Devices.TryGetValue(c.Device, out var d)) return;
        if (c.Capability == "available") { if (c.Value is not bool there || there == d.Available) return; s.Devices[d.Id] = d with { Available = there }; }
        else if (c.Value is null) { if (!d.Values.Remove(c.Capability)) return; }
        else { if (Equals(d.Values.GetValueOrDefault(c.Capability), c.Value)) return; d.Values[c.Capability] = c.Value; }
        if (!silent) Send("change", new { id = c.Device, cap = c.Capability, value = c.Value });
    }

    /// <summary>All homes together, without those that are out of reach. The prices are the same for all of them.</summary>
    Energy? Power()
    {
        var known = states.Where(s => s.Connected).Select(s => s.Energy).OfType<Energy>().ToArray();
        static double? Sum(IEnumerable<double?> all) => all.OfType<double>().ToArray() is { Length: > 0 } some ? some.Sum() : null;
        return known.Length == 0 ? null : new(Sum(known.Select(e => e.Now)), Sum(known.Select(e => e.Today)), known.Select(e => e.Prices).FirstOrDefault(p => p is not null));
    }
    string[] Lost() => [.. states.Where(s => !s.Connected).Select(s => s.Home.Name)];
    string[] May(State s, Device d) => s.Home.CanSet ? layout.May(d) : [];
    Button[] MayPress(State s, Device d) => s.Home.CanSet ? layout.MayPress(d) : [];

    object Everything() => new
    {
        kind = homes[0].Kind,
        homes = homes.Length,
        lost = Lost(),
        energy = Power(),
        more = Rest(),
        outside = layout.Outside,
        devices = states.SelectMany(s => s.Devices.Values.Select(d =>
        {
            var p = layout.Devices.GetValueOrDefault(d.Id);
            return new { id = d.Id, name = d.Name, kind = d.Class, room = p?.Room ?? layout.Zones.GetValueOrDefault(d.Zone), zone = s.ZoneNames.GetValueOrDefault(d.Zone), at = p?.At, opens = p?.Opens, lamp = layout.Lamp(d), may = May(s, d), buttons = MayPress(s, d).Select(b => new { cap = b.Capability, name = b.Name }), words = d.Words, ok = d.Available, of = Of(s), values = d.Values };
        }))
    };

    // which home it belongs to is only said when there are several
    string? Of(State s) => homes.Length > 1 ? s.Home.Name : null;
    object Rest() => new
    {
        flows = states.Any(s => s.More.Flows is not null) ? states.SelectMany(s => (s.More.Flows ?? []).Select(f => new { id = f.Id, name = f.Name, of = Of(s) })) : null,
        people = states.Any(s => s.More.People is not null) ? states.SelectMany(s => (s.More.People ?? []).Select(p => new { name = p.Name, home = p.Home, asleep = p.Asleep, of = Of(s) })) : null,
        messages = states.Any(s => s.More.Messages is not null) ? states.SelectMany(s => (s.More.Messages ?? []).Select(m => new { id = m.Id, text = m.Text, when = m.When, of = Of(s) })).OrderByDescending(m => m.when).Take(30) : null
    };

    void Send(string kind, object? what)
    {
        var text = $"event: {kind}\ndata: {JsonSerializer.Serialize(what, Json)}\n\n";
        foreach (var p in pages.Keys) if (!p.Writer.TryWrite(text)) p.Writer.TryComplete();     // too slow: it is let go, connects again and gets everything
    }

    /// <summary>One open page: everything first, then the changes as they come, and a sign of life when there are none.</summary>
    public async Task Page(HttpResponse to, CancellationToken gone)
    {
        var mine = Channel.CreateBounded<string>(200);
        lock (gate) { pages[mine] = 0; mine.Writer.TryWrite($"retry: 2000\nevent: home\ndata: {JsonSerializer.Serialize(Everything(), Json)}\n\n"); }
        try
        {
            while (true)
            {
                using var quiet = CancellationTokenSource.CreateLinkedTokenSource(gone); quiet.CancelAfter(TimeSpan.FromSeconds(20));
                try { if (!await mine.Reader.WaitToReadAsync(quiet.Token)) return; }
                catch (OperationCanceledException) when (!gone.IsCancellationRequested) { await to.WriteAsync("event: still\ndata: {}\n\n", gone); }
                while (mine.Reader.TryRead(out var text)) await to.WriteAsync(text, gone);
                await to.Body.FlushAsync(gone);
            }
        }
        catch (OperationCanceledException) { }
        finally { pages.TryRemove(mine, out _); }
    }
    public int Pages => pages.Count;

    readonly ConcurrentDictionary<string, int> wishes = new();
    /// <summary>A page guesses what a wish does to the rest of the lamp, such as that dimming up switches it on. A moment after the last wish it is told how things really are.</summary>
    async Task Settle(State s, string id)
    {
        var mine = wishes.AddOrUpdate(id, 1, (_, n) => n + 1);
        await Task.Delay(2500);
        lock (gate)
            if (wishes[id] == mine && s.Devices.TryGetValue(id, out var d))
                foreach (var c in new[] { "onoff", "dim" }) if (d.Values.TryGetValue(c, out var v)) Send("change", new { id, cap = c, value = v });
    }

    /// <summary>A page asks to start a flow: one of those it has been shown, no other.</summary>
    public async Task<(int Code, string? Wrong)> Start(string id, CancellationToken stop)
    {
        State? s; Flow? f;
        lock (gate)
        {
            s = states.FirstOrDefault(x => x.More.Flows?.Any(y => y.Id == id) == true); f = s?.More.Flows?.First(y => y.Id == id);
            if (s is null || f is null) return (404, "There is no such flow here.");
            if (!s.Connected) return (503, "No connection to the smart home right now.");
        }
        try { await s.Home.Start(f, stop); }
        catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested) { log.LogWarning("Could not start the flow {Name}: {Message}", f.Name, e.Message); return (502, e is HomeyException ? e.Message : "The smart home didn't do it."); }
        log.LogInformation("Flow started: {Name}", f.Name);
        return (200, null);
    }

    /// <summary>A page asks to press a button on a device: one of those it has been shown, no other. What came of it is told by the device itself, as a change.</summary>
    public async Task<(int Code, string? Wrong)> Press(string id, string capability, CancellationToken stop)
    {
        Device? d = null; State? s; Button? b;
        lock (gate)
        {
            if (states.All(x => !x.Connected)) return (503, "No connection to the smart home right now.");
            s = states.FirstOrDefault(x => x.Devices.TryGetValue(id, out d));
            if (s is null || d is null) return (404, "There is no such device.");
            if (!s.Connected) return (503, "No connection to the smart home right now.");
            b = MayPress(s, d).FirstOrDefault(x => x.Capability == capability);
            if (b is null) return (403, "This can only be looked at.");
            if (!d.Available) return (409, "The device doesn't answer.");
        }
        try { await s.Home.Press(id, b, stop); }
        catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested) { log.LogWarning("Could not press {Button} on {Device}: {Message}", b.Name, d.Name, e.Message); return (502, e is HomeyException ? e.Message : "The smart home didn't do it."); }
        log.LogInformation("{Device}: {Button} was pressed", d.Name, b.Name);
        return (200, null);
    }

    /// <summary>A page asks to switch something. Answers with what is wrong, or null when it is done.</summary>
    public async Task<(int Code, string? Wrong)> Set(string id, string capability, JsonElement value, CancellationToken stop)
    {
        Device? d = null; State? s;
        lock (gate)
        {
            if (states.All(x => !x.Connected)) return (503, "No connection to the smart home right now.");
            s = states.FirstOrDefault(x => x.Devices.TryGetValue(id, out d));
            if (s is null || d is null) return (404, "There is no such device.");
            if (!s.Connected) return (503, "No connection to the smart home right now.");
            if (!May(s, d).Contains(capability)) return (403, "This can only be looked at, not switched.");
            if (!d.Available) return (409, "The device doesn't answer.");
        }
        object? v = (capability, value.ValueKind) switch
        {
            ("onoff", JsonValueKind.True) => true,
            ("onoff", JsonValueKind.False) => false,
            ("dim", JsonValueKind.Number) when value.GetDouble() is >= 0 and <= 1 and var n => Math.Round(n, 2),
            _ => null
        };
        if (v is null) return (400, "That value doesn't fit.");
        try
        {
            await s.Home.Set(id, capability, v, stop);
            lock (gate) Apply(s, new(id, capability, v));
        }
        catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested) { log.LogWarning("Could not set {Capability} of {Device}: {Message}", capability, d.Name, e.Message); return (502, e is HomeyException ? e.Message : "The smart home didn't do it."); }
        finally { _ = Settle(s, id); }
        log.LogInformation("{Device}: {Capability} = {Value}", d.Name, capability, Convert.ToString(v, CultureInfo.InvariantCulture));
        return (200, null);
    }
}
