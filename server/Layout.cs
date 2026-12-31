using System.Text.Json;

/// <summary>Where things are in the 3D house, and what may be switched besides lights. A file of our own: the smart home knows zones, not places.</summary>
/// <param name="Zones">zone of the smart home → room in the house file (house.glb)</param>
/// <param name="Devices">device → its place, the door or window it watches, or another room than its zone says</param>
/// <param name="Allow">devices that aren't lights but may be switched all the same, and vacuum cleaners whose buttons may be pressed, one by one</param>
/// <param name="Outside">the device that measures the temperature outside, for the top line</param>
public sealed record Layout(Dictionary<string, string> Zones, Dictionary<string, Place> Devices, string[] Allow, string? Outside = null)
{
    // Only lights can be switched, and what is named in Allow. Even there, only kinds that do no harm: never a lock, an alarm, a garage door, heating or an oven.
    static readonly HashSet<string> Harmless = ["socket", "fan", "tv", "speaker", "mediaplayer"];

    public static Layout Load(string file)
    {
        var l = JsonSerializer.Deserialize<Layout>(File.ReadAllText(file), new JsonSerializerOptions(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
            ?? throw new InvalidDataException(file + " is empty");
        // a part that the file leaves out comes as null, whatever the types say
        return new(l.Zones ?? [], l.Devices ?? [], l.Allow ?? [], l.Outside);
    }

    /// <summary>Gives light, and is counted as a light: what the smart home calls one, and what the layout says is one, such as a lamp on a socket.</summary>
    public bool Lamp(Device d) => d.Class == "light" || Devices.GetValueOrDefault(d.Id)?.Lamp == true;

    /// <summary>The capabilities of this device that the page may set. Everything else is only shown.</summary>
    public string[] May(Device d) =>
        d.Class == "light" || Harmless.Contains(d.Class) && Allow.Contains(d.Id) ? [.. new[] { "onoff", "dim" }.Where(d.Values.ContainsKey)] : [];

    /// <summary>The buttons of this device that the page may press: those of a vacuum cleaner that Allow names. A button on anything else could be one that unlocks a door.</summary>
    public Button[] MayPress(Device d) => d.Class == "vacuumcleaner" && Allow.Contains(d.Id) ? d.Buttons ?? [] : [];
}
/// <param name="Lamp">there is a lamp on this socket: it is shown and counted as a light. That alone doesn't let anybody switch it, Allow does</param>
public sealed record Place(double[]? At = null, string? Opens = null, string? Room = null, bool Lamp = false);
