using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

/// <summary>A sign-in with the owner's Homey account, for a Homey without API keys. Refresh changes now and then; Session and At are kept so that a restart works without the internet.</summary>
public sealed record HomeyAccount(string Client, string Secret, string Homey, string Refresh, string? Session = null, string? At = null) { public override string ToString() => Homey; }

/// <summary>Homey Pro from 2016 to 2019: signs in through Athom (the internet is needed for that), and then talks to Homey directly at home.</summary>
public sealed class AccountAccess(string name, ILogger? log = null) : Access
{
    readonly SemaphoreSlim one = new(1, 1);
    string? refused;
    bool unreachable; DateTime askAthomAfter;

    public override bool Refused(string token) { refused = token; return true; }
    /// <summary>Nobody at the old address: Athom may know a new one. Asked at most every ten minutes.</summary>
    public void NobodyThere() => unreachable = true;

    public override async Task<(Uri Address, string Token)> Enter(CancellationToken stop)
    {
        await one.WaitAsync(stop);
        try
        {
            var a = Keys.Load().FirstOrDefault(k => k.Name == name)?.Account ?? throw new HomeyException("The sign-in is gone from the file.");
            var good = a is { Session: not null, At: not null } && a.Session != refused;
            if (good && !(unreachable && DateTime.UtcNow >= askAthomAfter)) return (CheckAddress(a.At!), a.Session!);
            askAthomAfter = DateTime.UtcNow.AddMinutes(10);
            try
            {
                CanBeSaved();
                a = await SignIn(a, null, x => Keys.Change(name, k => k with { Account = x }), stop);
                log?.LogInformation("{Name}: signed in again", name);
                unreachable = false;
            }
            catch (Exception e) when (good && !stop.IsCancellationRequested) { log?.LogInformation("{Name}: could not ask Athom for a new address ({Message})", name, e.Message); }
            return (CheckAddress(a.At!), a.Session!);
        }
        finally { one.Release(); }
    }

    /// <summary>A refresh token works only once. So before it is used: can the next one be saved? Otherwise the sign-in would be lost for good.</summary>
    void CanBeSaved()
    {
        try { Keys.Change(name, k => k); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new HomeyException($"The sign-in must be renewed, but {Keys.File} can't be written to. The sign-in itself is still good."); }
    }

    // ---------------------------------------------------------------- Athom's side
    // The tests put a stand-in here; anything but this computer itself is ignored.
    static readonly Uri Athom = Uri.TryCreate(Environment.GetEnvironmentVariable("ATHOM"), UriKind.Absolute, out var u) && u.IsLoopback ? u : new("https://api.athom.com");
    static readonly HttpClient cloud = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { BaseAddress = Athom, Timeout = TimeSpan.FromSeconds(20) };

    public static string LoginPage(string client, string back, string state) => new Uri(Athom, $"/oauth2/authorise?client_id={Uri.EscapeDataString(client)}&redirect_uri={Uri.EscapeDataString(back)}&response_type=code&state={state}").AbsoluteUri;

    static async Task<JsonElement> Ask(HttpClient to, HttpRequestMessage ask, string what, CancellationToken stop)
    {
        using var r = await to.SendAsync(ask, stop);
        var text = await r.Content.ReadAsStringAsync(stop);
        JsonElement j = default;
        try { using var d = JsonDocument.Parse(text); j = d.RootElement.Clone(); } catch (JsonException) { }
        if (r.IsSuccessStatusCode && j.ValueKind != JsonValueKind.Undefined) return j;
        var why = j.ValueKind == JsonValueKind.Object ? Text(j, "error_description") ?? Text(j, "error") ?? Text(j, "message") : null;
        if (why?.Contains("resource.homey") == true) throw new HomeyException("The sign-in doesn't include this Homey. Sign in again, and choose this Homey on the page where you say yes.");
        throw new HomeyException($"{what}: answer {(int)r.StatusCode}{(why is null ? "" : ", " + (why.Length > 200 ? why[..200] : why))}.");
    }
    static string? Text(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>A code from the login page, or the refresh token from last time, becomes a new pair of tokens.</summary>
    public static async Task<(string Token, string? Refresh)> Tokens(string client, string secret, string kind, string field, string value, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, "/oauth2/token") { Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = kind, [field] = value }) };
        ask.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(client + ":" + secret)));
        var j = await Ask(cloud, ask, "Athom didn't accept the sign-in", stop);
        return (Text(j, "access_token") ?? throw new HomeyException("Athom gave no token."), Text(j, "refresh_token"));
    }

    static HttpRequestMessage As(string token, HttpMethod how, string path, HttpContent? body = null) => new(how, path) { Content = body, Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) } };

    /// <summary>The owner's Homeys, with the addresses they have at home.</summary>
    public static async Task<List<(string Id, string Name, string[] At)>> Homeys(string token, CancellationToken stop)
    {
        using var ask = As(token, HttpMethod.Get, "/user/me");
        var me = await Ask(cloud, ask, "Athom didn't tell which Homeys there are", stop);
        var all = new List<(string, string, string[])>();
        if (me.TryGetProperty("homeys", out var h) && h.ValueKind == JsonValueKind.Array)
            foreach (var x in h.EnumerateArray())
                if ((Text(x, "_id") ?? Text(x, "id")) is { } id && Text(x, "platform") != "cloud") all.Add((id, Text(x, "name") ?? "Homey", [.. new[] { Text(x, "localUrlSecure"), Text(x, "localUrl") }.OfType<string>()]));
        return all;
    }

    /// <summary>All the way in: Athom says who we are, Homey gives a session of its own. Whatever is new is saved at once, because an old refresh token may not work twice.</summary>
    public static async Task<HomeyAccount> SignIn(HomeyAccount a, string? token, Action<HomeyAccount> save, CancellationToken stop)
    {
        if (token is null)
        {
            (token, var refresh) = await Tokens(a.Client, a.Secret, "refresh_token", "refresh_token", a.Refresh, stop);
            if (refresh is not null && refresh != a.Refresh) save(a = a with { Refresh = refresh });
        }
        var mine = (await Homeys(token, stop)).FirstOrDefault(h => h.Id == a.Homey);
        if (mine.Id is null) throw new HomeyException("That Homey is not in this account any more.");
        Uri? at = null;
        foreach (var text in mine.At)     // first the address with a certificate, then the plain one; never the way through the internet
            try { var u = CheckAddress(text); if ((await Ping(u, stop)).Id == a.Homey) { at = u; break; } }
            catch (Exception e) when (e is FormatException or HttpRequestException or HomeyException || e is OperationCanceledException && !stop.IsCancellationRequested) { }
        if (at is null) throw new HomeyException("Athom knows this Homey, but it doesn't answer on this network.");
        using var pass = As(token, HttpMethod.Post, "/delegation/token?audience=homey", JsonContent.Create(new { }));
        var permit = await Ask(cloud, pass, "Athom gave no permit for this Homey", stop);
        using var knock = new HttpRequestMessage(HttpMethod.Post, new Uri(at, "/api/manager/users/login")) { Content = JsonContent.Create(new { token = permit.GetString() }) };
        knock.Headers.Add("X-Homey-ID", a.Homey);
        var session = await Ask(Home, knock, "Homey didn't let us in", stop);
        save(a = a with { Session = session.ValueKind == JsonValueKind.String ? session.GetString() : throw new HomeyException("Homey's answer to the sign-in was not understood."), At = at.GetLeftPart(UriPartial.Authority) });
        return a;
    }
}
