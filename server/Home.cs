// What the dashboard needs from a smart home. Pretend.cs is a made-up one; the real Homey goes behind the same interface.
// Names follow Homey: zones, devices with a class ("light", "sensor", …), and capabilities ("onoff", "dim" 0–1, "measure_temperature", "alarm_contact", …).
public sealed record Zone(string Id, string Name, string? Parent);
/// <param name="Buttons">what can be pressed on it, such as "Start cleaning"</param>
/// <param name="Words">what its state is called: "run" → "Cleaning". Only for a vacuum cleaner</param>
public sealed record Device(string Id, string Name, string Zone, string Class, bool Available, Dictionary<string, object?> Values, Button[]? Buttons = null, Dictionary<string, string>? Words = null);
/// <summary>A capability that has no value, and only does something when it is pressed.</summary>
public sealed record Button(string Capability, string Name);
/// <param name="Capability">or "available", when a device stops answering or answers again</param>
public sealed record Change(string Device, string Capability, object? Value);
/// <summary>What is not known is null.</summary>
/// <param name="Now">watts</param><param name="Today">kWh since midnight</param><param name="Prices">øre per kWh, one for each hour of today</param>
public sealed record Energy(double? Now, double? Today, double[]? Prices);
/// <summary>A flow of the smart home that the page may start.</summary>
public sealed record Flow(string Id, string Name, bool Advanced = false);
public sealed record Person(string Id, string Name, bool Home, bool Asleep);
/// <summary>A line on Homey's timeline.</summary>
public sealed record Message(string Id, string Text, DateTimeOffset When);
/// <summary>What isn't about devices. Null: this home doesn't have it, or the key may not see it.</summary>
public sealed record More(Flow[]? Flows, Person[]? People, Message[]? Messages);

public interface IHome
{
    /// <summary>"pretend" or "homey": the page says so when nothing is real</summary>
    string Kind { get; }
    /// <summary>Such as "Office": said when the connection to this one is lost</summary>
    string Name { get; }
    /// <summary>False: this home can only be looked at</summary>
    bool CanSet { get; }
    Task<(IReadOnlyList<Zone> Zones, IReadOnlyList<Device> Devices)> Read(CancellationToken stop);
    Task<Energy?> ReadEnergy(CancellationToken stop);
    Task<More> ReadMore(CancellationToken stop);
    /// <summary>Comes back when it is listening, and then tells about every change, and with <paramref name="more"/> that ReadMore has something new. The task inside throws when the connection is lost, and just ends when it wants to be started again.</summary>
    Task<Task> Follow(Action<Change> changed, Action more, CancellationToken stop);
    Task Set(string device, string capability, object value, CancellationToken stop);
    Task Press(string device, Button button, CancellationToken stop);
    Task Start(Flow flow, CancellationToken stop);
}
