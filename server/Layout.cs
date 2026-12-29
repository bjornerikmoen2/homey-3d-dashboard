using System.Text.Json;

/// <summary>Where things are in the 3D house, and what may be switched besides lights. A file of our own: the smart home knows zones, not places.</summary>
/// <param name="Zones">zone of the smart home → room in the house file (house.glb)</param>
/// <param name="Devices">device → its place, the door or window it watches, or another room than its zone says</param>
/// <param name="Allow">devices that aren't lights but may be switched all the same, one by one</param>
public sealed record Layout(Dictionary<string, string> Zones, Dictionary<string, Place> Devices, string[] Allow)
{
    // Only lights can be switched, and what is named in Allow. Even there, only kinds that do no harm: never a lock, an alarm, a garage door, heating or an oven.
    static readonly HashSet<string> Harmless = ["socket", "fan", "tv", "speaker", "mediaplayer"];

    public static Layout Load(string file) =>
        JsonSerializer.Deserialize<Layout>(File.ReadAllText(file), new JsonSerializerOptions(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
        ?? throw new InvalidDataException(file + " is empty");

    /// <summary>The capabilities of this device that the page may set. Everything else is only shown.</summary>
    public string[] May(Device d) =>
        d.Class == "light" || Harmless.Contains(d.Class) && Allow.Contains(d.Id) ? [.. new[] { "onoff", "dim" }.Where(d.Values.ContainsKey)] : [];
}
public sealed record Place(double[]? At = null, string? Opens = null, string? Room = null);
