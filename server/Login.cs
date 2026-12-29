using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

/// <summary>Adds an older Homey: the owner signs in on Homey's own page, in their own browser. This program never sees the password.</summary>
public static class Login
{
    /// <summary>Where Homey's page sends the browser afterwards. The same address must stand in the API client.</summary>
    public const string Back = "http://localhost:8093/homey";

    public static async Task<int> Run()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.Write("What is this Homey called, such as House? "); var name = Console.ReadLine()?.Trim();
        Console.Write("Client ID of your API client: "); var client = Console.ReadLine()?.Trim();
        Console.Write("Client secret (nothing is shown while you paste it, then press Enter): "); var secret = Keys.Hidden();
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(client) || secret.Length == 0) { Console.WriteLine("Nothing saved: a name, a client ID and a client secret are needed."); return 1; }
        try
        {
            using var slow = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var code = await Code(client, slow.Token);
            var (token, refresh) = await AccountAccess.Tokens(client, secret, "authorization_code", "code", code, slow.Token);
            var all = await AccountAccess.Homeys(token, slow.Token);
            if (all.Count == 0) throw new HomeyException("There is no Homey Pro in this account, or it was not chosen on the page.");
            var which = 0;
            if (all.Count > 1)
            {
                for (var i = 0; i < all.Count; i++) Console.WriteLine($"  {i + 1}  {all[i].Name}");
                Console.Write("Which one is it? "); if (!int.TryParse(Console.ReadLine(), out which) || which < 1 || which > all.Count) { Console.WriteLine("Nothing saved."); return 1; }
                which--;
            }
            var account = await AccountAccess.SignIn(new(client, secret, all[which].Id, refresh ?? throw new HomeyException("Athom gave no lasting sign-in.")), token, _ => { }, slow.Token);
            // a session of its own is already there, so this reads from Homey directly
            var homey = new Homey(new(name, account.At, account.Session));
            var (zones, devices) = await homey.Read(slow.Token);
            Console.WriteLine($"Signed in to {all[which].Name}: {zones.Count} zones and {devices.Count} devices.");
            if (await Keys.RightsAreFine(homey, slow.Token) is var no and not 0) return no;
            Keys.Put(new(name, Account: account));
        }
        catch (Exception e) when (e is FormatException or HomeyException or HttpRequestException or HttpListenerException or OperationCanceledException or JsonException)
        { Console.WriteLine($"Nothing saved. {e switch { HomeyException or FormatException => e.Message, HttpListenerException => "Something else is using port 8093 on this computer.", OperationCanceledException => "It took too long.", _ => "No answer from Homey." }}"); return 1; }
        Console.WriteLine($"Saved in {Keys.File}. Start the dashboard again to use it.");
        return 0;
    }

    /// <summary>Opens Homey's page and waits for the browser to come back with a code.</summary>
    static async Task<string> Code(string client, CancellationToken stop)
    {
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        using var door = new HttpListener(); door.Prefixes.Add("http://localhost:8093/"); door.Start();
        using var _ = stop.Register(door.Abort);
        var page = AccountAccess.LoginPage(client, Back, state);
        Console.WriteLine($"Sign in with your Homey account in the browser, and allow reading. If no page opens, open this one yourself:\n{page}");
        if (!Console.IsInputRedirected) try { Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or PlatformNotSupportedException) { }
        while (true)
        {
            HttpListenerContext c;
            try { c = await door.GetContextAsync(); } catch (Exception) when (stop.IsCancellationRequested) { throw new OperationCanceledException(stop); }
            var q = c.Request.QueryString; string? code = q["code"], error = q["error"];
            var ours = c.Request.Url?.AbsolutePath == "/homey" && q["state"] == state && (code ?? error) is not null;     // only the answer to our own question counts
            c.Response.StatusCode = ours ? 200 : 404; c.Response.ContentType = "text/plain; charset=utf-8";
            c.Response.Close(Encoding.UTF8.GetBytes(!ours ? "Nothing here." : code is null ? "You said no. You can close this page." : "Thank you. You can close this page and go back to the other window."), true);
            if (ours) return code ?? throw new HomeyException("The page said no: " + (error!.Length > 100 ? error[..100] : error) + ".");
        }
    }
}
