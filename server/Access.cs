using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

/// <summary>The way into one Homey: where it is, and the token that opens it.</summary>
public abstract class Access
{
    public abstract Task<(Uri Address, string Token)> Enter(CancellationToken stop);
    /// <summary>Homey said no to this token. True: ask again, there is another one to be had.</summary>
    public abstract bool Refused(string token);

    // no proxy and no redirects: what opens Homey goes to that one address in the house and nowhere else
    public static readonly HttpClient Home = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(5), PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>Homey is mostly reached unencrypted, as its own library does it, so only addresses inside the home are accepted.</summary>
    public static Uri CheckAddress(string text)
    {
        text = text.Trim();
        if (!Uri.TryCreate(text.Contains("://") ? text : "http://" + text, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.PathAndQuery != "/" || u.UserInfo != "") throw new FormatException("That is not an address like 192.0.2.10.");
        var inside = IPAddress.TryParse(u.Host, out var ip) ? Inside(ip) : u.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || u.Scheme == "https" && OfHomey(u.Host);
        return inside ? u : throw new FormatException("That address is not on a home network.");
    }
    static bool Inside(IPAddress ip) => IPAddress.IsLoopback(ip) || ip.GetAddressBytes() is [10, ..] or [192, 168, ..] or [172, >= 16 and <= 31, _, _];
    // Homey's own name for an address in the home, with a real certificate: 192-168-1-2.homey.homeylocal.com
    static bool OfHomey(string host) => host.EndsWith(".homey.homeylocal.com", StringComparison.OrdinalIgnoreCase) && IPAddress.TryParse(host.Split('.')[0].Replace('-', '.'), out var ip) && Inside(ip);

    /// <summary>Homey's own id, which it tells without a key.</summary>
    public static async Task<(string Id, string? Version)> Ping(Uri address, CancellationToken stop)
    {
        using var r = await Home.GetAsync(new Uri(address, "/api/manager/system/ping"), stop);
        string? Head(string n) => r.Headers.TryGetValues(n, out var v) ? v.FirstOrDefault() : null;
        return (Head("X-Homey-ID") ?? throw new HomeyException("There is something at that address, but it is not a Homey."), Head("X-Homey-Version"));
    }
}

/// <summary>Homey Pro from 2023 or newer: an API key made by its owner.</summary>
public sealed class KeyAccess(string address, string key) : Access
{
    readonly Uri at = CheckAddress(address);
    public override Task<(Uri, string)> Enter(CancellationToken stop) => Task.FromResult((at, key));
    public override bool Refused(string token) => false;
}

public sealed class HomeyException(string message) : Exception(message);
