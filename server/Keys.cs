using System.Text;
using System.Text.Json;

/// <summary>One Homey: either an address and an API key (2023 and newer), or a sign-in (older).</summary>
public sealed record HomeyKey(string Name, string? Address = null, string? Key = null, HomeyAccount? Account = null) { public override string ToString() => Name; }     // never prints a secret by accident

/// <summary>The file with the way into each Homey, outside the project. The secrets are typed in by their owner: dotnet run … -- add, or -- login for an older Homey.</summary>
public static class Keys
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    static readonly Lock gate = new();
    public static string File => Environment.GetEnvironmentVariable("HOMEYS") is { Length: > 0 } f ? f : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".house-dashboard", "homeys.json");
    public static HomeyKey[] Load() => System.IO.File.Exists(File) ? JsonSerializer.Deserialize<HomeyKey[]>(System.IO.File.ReadAllText(File), Json) ?? [] : [];

    /// <summary>Adds a Homey, or takes the place of the one with the same name.</summary>
    public static void Put(HomeyKey k) { lock (gate) Save([.. Load().Where(x => !x.Name.Equals(k.Name, StringComparison.OrdinalIgnoreCase)), k]); }
    public static void Change(string name, Func<HomeyKey, HomeyKey> how) { lock (gate) Save([.. Load().Select(x => x.Name == name ? how(x) : x)]); }
    // written beside it first: a power cut must not leave half a file
    static void Save(HomeyKey[] all)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File))!);
        var how = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) how.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var f = new FileStream(File + ".new", how)) { JsonSerializer.Serialize(f, all, Json); f.Flush(true); }
        System.IO.File.Move(File + ".new", File, true);
    }

    /// <summary>Asks for a name, an address and a key, tries them, and saves them when Homey answers.</summary>
    public static async Task<int> Add()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.Write("What is this Homey called, such as Office? "); var name = Console.ReadLine()?.Trim();
        Console.Write("Its address on the home network, such as 192.0.2.10? "); var address = Console.ReadLine() ?? "";
        Console.Write("The key (nothing is shown while you paste it, then press Enter): "); var key = Hidden();
        if (string.IsNullOrEmpty(name) || key.Length == 0) { Console.WriteLine("Nothing saved: a name and a key are needed."); return 1; }
        using var slow = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        try
        {
            var homey = new Homey(new(name, address, key));
            var (_, version) = await homey.Ping(slow.Token);
            Console.WriteLine($"Found a Homey{(version is null ? "" : ", version " + version)}.");
            var (zones, devices) = await homey.Read(slow.Token);
            Console.WriteLine($"The key works: {zones.Count} zones and {devices.Count} devices.");
            if (await RightsAreFine(homey, slow.Token) is var no and not 0) return no;
        }
        catch (Exception e) when (e is FormatException or HomeyException or HttpRequestException or OperationCanceledException or JsonException)
        { Console.WriteLine($"Nothing saved. {(e is HomeyException or FormatException ? e.Message : "No Homey answered at that address.")}"); return 1; }

        Put(new(name, address.Trim(), key));
        Console.WriteLine($"Saved in {File}. Start the dashboard again to use it.");
        return 0;
    }

    /// <summary>Says what this way in may do. 0 when it is fine; when it may do more than the dashboard needs: 1 when its owner would rather not, 3 when nobody could be asked.</summary>
    public static async Task<int> RightsAreFine(Homey homey, CancellationToken stop)
    {
        string[]? rights; try { rights = await homey.Rights(stop); } catch (HomeyException) { rights = null; }
        if (rights is null) Console.WriteLine("Homey doesn't say what this may do, so I can't tell. The dashboard itself only switches lights and starts the flows in the folder " + Homey.Folder + ".");
        else if (rights.Where(r => !r.EndsWith(".readonly") && !r.StartsWith("resource.") && r is not ("homey.device.control" or "homey.flow.start" or "homey.mood.set")).ToArray() is { Length: > 0 } more)
        {
            Console.WriteLine($"This may do more than the dashboard needs: {string.Join(", ", more)}. Whoever got hold of it could do all that too.");
            if (!Console.IsInputRedirected) Console.Write("Save it anyway (y/n)? ");
            var answer = Console.ReadLine()?.Trim().ToLowerInvariant();
            if (answer is null) return 3;
            if (answer is not ("y" or "yes")) { Console.WriteLine("Nothing saved."); return 1; }
        }
        if (rights is not null)
            foreach (var (what, may, takes) in new[] { ("Switch lights", Homey.MaySet(rights), "control devices"), ("Start flows", Homey.MayStart(rights), "view and start flows"), ("Show who is home", Homey.SeesPeople(rights), "view users"), ("Show messages", Homey.SeesMessages(rights), "view notifications") })
                Console.WriteLine($"  {what}: {(may ? "yes" : "no, that takes a key that may " + takes)}");
        return 0;
    }

    public static string Hidden()
    {
        if (Console.IsInputRedirected) return Console.ReadLine()?.Trim() ?? "";
        var s = new StringBuilder();
        for (var k = Console.ReadKey(true); k.Key != ConsoleKey.Enter; k = Console.ReadKey(true))
            if (k.Key == ConsoleKey.Backspace) { if (s.Length > 0) s.Length--; } else if (!char.IsControl(k.KeyChar)) s.Append(k.KeyChar);
        Console.WriteLine();
        return s.ToString().Trim();
    }

    /// <summary>All zones and devices, to work out which belongs in which room. Shows no keys.</summary>
    public static async Task<int> List()
    {
        Console.OutputEncoding = Encoding.UTF8;
        var bad = 0;
        foreach (var k in Load())
            try
            {
                using var slow = new CancellationTokenSource(TimeSpan.FromSeconds(40));
                var homey = new Homey(k);
                var (zones, devices) = await homey.Read(slow.Token);
                string[]? rights; try { rights = await homey.Rights(slow.Token); } catch (HomeyException) { rights = null; }
                Console.WriteLine($"# {k.Name}: {zones.Count} zones, {devices.Count} devices. It may: {(rights is null ? "Homey doesn't say" : string.Join(", ", rights))}");
                var byId = zones.ToDictionary(z => z.Id);
                string Path(Zone z) => z.Parent is { } p && byId.TryGetValue(p, out var up) ? Path(up) + " / " + z.Name : z.Name;
                foreach (var z in zones.OrderBy(Path))
                {
                    Console.WriteLine($"{Path(z)}  [{z.Id}]");
                    foreach (var d in devices.Where(d => d.Zone == z.Id).OrderBy(d => d.Name)) Console.WriteLine($"    {d.Name}  ({d.Class}{(d.Available ? "" : ", doesn't answer")})  [{d.Id}]  {string.Join(" ", d.Values.Select(v => v.Key + "=" + JsonSerializer.Serialize(v.Value)))}{(d.Buttons is { Length: > 0 } b ? "  Buttons: " + string.Join(", ", b.Select(x => $"{x.Capability} \"{x.Name}\"")) : "")}");
                }
                if (rights is null || Homey.MayStart(rights)) try { foreach (var g in (await homey.AllFlows(slow.Token)).GroupBy(f => f.Where).OrderBy(g => g.Key)) Console.WriteLine($"Flows in {(g.Key == "" ? "no folder" : g.Key)}: {string.Join(", ", g.Select(f => f.Flow.Name + (f.Shown ? " (on the dashboard)" : "")))}"); } catch (HomeyException e) { Console.WriteLine("Flows: " + e.Message); }
                var more = await homey.ReadMore(slow.Token);
                Console.WriteLine($"People: {(more.People is { } who ? string.Join(", ", who.Select(p => p.Name + (p.Asleep ? " (asleep)" : p.Home ? " (home)" : " (away)"))) : "not shown")}. Messages: {more.Messages?.Length.ToString() ?? "not shown"}.");
            }
            catch (Exception e) when (e is FormatException or HomeyException or HttpRequestException or OperationCanceledException or JsonException) { bad++; Console.WriteLine($"# {k.Name}: {(e is HomeyException or FormatException ? e.Message : "no answer")}"); }
        if (Load().Length == 0) Console.WriteLine("No Homey added yet.");
        return bad;
    }
}
