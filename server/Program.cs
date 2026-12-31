// House dashboard: serves the page, holds the connection to the smart home, and is the only one that talks to it.
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

if (args is ["add", ..]) return await Keys.Add();       // asks for a Homey and its key
if (args is ["login", ..]) return await Login.Run();   // the same for an older Homey, with a sign-in
if (args is ["list", ..]) return await Keys.List();     // shows its zones and devices

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddResponseCompression(o => o.MimeTypes = ["text/html", "text/css", "text/javascript", "application/json", "model/gltf-binary"]);
builder.WebHost.ConfigureKestrel(k => { k.AddServerHeader = false; k.Limits.MaxRequestBodySize = 1024; });
var app = builder.Build();

// ALLOW = the home network(s), as 192.0.2.0/24. This computer itself always gets in, everybody else is refused.
var allowed = (Environment.GetEnvironmentVariable("ALLOW") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(IPNetwork.Parse).ToArray();
// HOSTS = names the page may be opened by, besides plain addresses. Without this check a web site elsewhere could point a name of its own at this server and use it through somebody's browser.
var hosts = (Environment.GetEnvironmentVariable("HOSTS") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Append("localhost").ToHashSet(StringComparer.OrdinalIgnoreCase);
// PROXY = the name of the reverse proxy in front, when there is one. It passes on who is really asking, and only its word for that is taken, nobody else's.
var proxy = Environment.GetEnvironmentVariable("PROXY");
var proxyAt = (At: Array.Empty<IPAddress>(), Until: 0L); var asking = new SemaphoreSlim(1, 1);
async Task<bool> IsProxy(IPAddress ip)
{
    if (string.IsNullOrEmpty(proxy)) return false;
    await asking.WaitAsync();
    try
    {
        // its address can change when it is started again
        if (Environment.TickCount64 >= proxyAt.Until) try { proxyAt = ([.. (await Dns.GetHostAddressesAsync(proxy)).Select(V4)], Environment.TickCount64 + 10_000); } catch (SocketException) { proxyAt = ([], Environment.TickCount64 + 2_000); }
        return proxyAt.At.Contains(ip);
    }
    finally { asking.Release(); }
}
static IPAddress V4(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;

static string? Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : null;
// PRETEND=1: made-up devices, even when there is a Homey. PRETEND=a folder: a made-up home of your own, with the same three files. STILL=1: nothing in it changes by itself, for tests and pictures.
var made = Path.Combine(app.Environment.ContentRootPath, "pretend");
bool still = Setting("STILL") == "1", pretend = still || Setting("PRETEND") is not null;
var folder = Setting("PRETEND") is { } own and not "1" ? Path.GetFullPath(own) : made;
var keys = pretend ? [] : Keys.Load();
IHome[] homes = keys.Length > 0 ? [.. keys.Select(k => new Homey(k, app.Logger))] : [new Pretend(Path.Combine(folder, "home.json"), still)];
// the house and the layout of the real home lie beside the keys, outside the project: they say how the family lives
var beside = keys.Length > 0 ? Path.GetDirectoryName(Path.GetFullPath(Keys.File))! : folder;
var places = Setting("LAYOUT") ?? Path.Combine(beside, "layout.json");
var shape = Path.GetFullPath(Setting("HOUSE") ?? Path.Combine(beside, "house.glb"));
if (!File.Exists(shape)) { app.Logger.LogWarning("There is no house file at {File}, so the page shows the example house. HOUSE.md says how to make one", shape); shape = Path.Combine(made, "house.glb"); }
// read once: what runs goes on as it was when the file is replaced, and a new house is shown after the next start
var glb = File.ReadAllBytes(shape); var glbFrom = File.GetLastWriteTimeUtc(shape);
var house = new House(homes, File.Exists(places) ? Layout.Load(places) : new([], [], []), app.Logger);

app.Use(async (ctx, next) =>
{
    var ip = ctx.Connection.RemoteIpAddress is { } from ? V4(from) : null;
    var through = ip is not null && await IsProxy(ip);
    if (through) ip = IPAddress.TryParse(ctx.Request.Headers["X-Real-IP"].ToString(), out var real) ? V4(real) : null;
    if (ip is null || !(allowed.Any(n => n.Contains(ip)) || !through && IPAddress.IsLoopback(ip))) { ctx.Response.StatusCode = 403; return; }
    if (!hosts.Contains(ctx.Request.Host.Host) && !IPAddress.TryParse(ctx.Request.Host.Host, out _)) { ctx.Response.StatusCode = 421; return; }
    var h = ctx.Response.Headers;
    h.CacheControl = "no-cache";
    h.XContentTypeOptions = "nosniff";
    h["X-Robots-Tag"] = "noindex, nofollow";
    h["Referrer-Policy"] = "no-referrer";
    h.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; form-action 'none'; frame-ancestors 'none'; base-uri 'none'";
    await next();
});
app.UseResponseCompression();
app.MapGet("/healthz", () => "ok");
app.MapGet("/api/live", async ctx =>
{
    if (house.Pages >= 40) { ctx.Response.StatusCode = 503; return; }
    ctx.Response.ContentType = "text/event-stream";
    ctx.Response.Headers["X-Accel-Buffering"] = "no";     // a proxy in front must pass each message on at once
    using var end = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, app.Lifetime.ApplicationStopping);
    await house.Page(ctx.Response, end.Token);
});
async Task<IResult> Do(HttpContext ctx, Func<Wish, Task<(int Code, string? Wrong)>?> what)
{
    // only our own page may switch things, not some other web site in the same browser
    if (!Uri.TryCreate(ctx.Request.Headers.Origin, UriKind.Absolute, out var origin) || origin.Authority != ctx.Request.Host.Value || !ctx.Request.HasJsonContentType()) return Results.StatusCode(400);
    Wish? w;
    try { w = await ctx.Request.ReadFromJsonAsync<Wish>(ctx.RequestAborted); } catch (JsonException) { w = null; } catch (BadHttpRequestException e) { return Results.StatusCode(e.StatusCode); }
    if (w?.Id is null || what(w) is not { } doing) return Results.StatusCode(400);
    var (code, wrong) = await doing;
    return wrong is null ? Results.NoContent() : Results.Json(new { wrong }, statusCode: code);
}
app.MapPost("/api/set", (Delegate)((HttpContext ctx) => Do(ctx, w => w.Cap is null ? null : house.Set(w.Id!, w.Cap, w.Value, ctx.RequestAborted))));
app.MapPost("/api/press", (Delegate)((HttpContext ctx) => Do(ctx, w => w.Cap is null ? null : house.Press(w.Id!, w.Cap, ctx.RequestAborted))));
app.MapPost("/api/start", (Delegate)((HttpContext ctx) => Do(ctx, w => house.Start(w.Id!, ctx.RequestAborted))));
app.MapGet("/house.glb", () => Results.File(glb, "model/gltf-binary", lastModified: glbFrom, entityTag: new($"\"{glbFrom.Ticks:x}\"")));
app.UseDefaultFiles();
app.UseStaticFiles();
_ = house.Run(app.Lifetime.ApplicationStopping);
app.Run();
return 0;

record Wish(string? Id, string? Cap, JsonElement Value);
