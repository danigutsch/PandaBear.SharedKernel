using System.Text.Json.Serialization;

namespace SharedKernel.Android;

/// <summary>
/// Where a phone may be reached over the network when none is attached, and which phone it is. adb proves this machine to the phone, not the phone to
/// this machine, so list only addresses you trust. <see cref="PhoneConfiguration"/> creates only valid settings.
/// </summary>
public sealed record AdbSettings
{
    /// <summary>Creates settings that <see cref="Problem"/> judges.</summary>
    [JsonConstructor]
    internal AdbSettings(IReadOnlyList<string>? endpoints = null, string? mdnsHost = null, string? hardwareSerial = null)
    {
        Endpoints = endpoints;
        MdnsHost = mdnsHost;
        HardwareSerial = hardwareSerial;
    }

    /// <summary>Gets the addresses as <c>host:port</c>, in the order they are tried.</summary>
    public IReadOnlyList<string>? Endpoints { get; }

    /// <summary>Gets the host whose current port is taken from the services that adb discovers, for a phone whose wireless debugging port changes.</summary>
    public string? MdnsHost { get; }

    /// <summary>Gets the serial that the phone reports for its hardware (<c>getprop ro.serialno</c>), or <see langword="null"/> to accept any phone.</summary>
    public string? HardwareSerial { get; }

    /// <summary>Gets the first problem, which starts with a property name, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        // WHY: JSON can hold null entries in spite of the type.
        { Endpoints: { } endpoints } when endpoints.Any(static endpoint => endpoint is null || !PhoneEndpoints.IsEndpoint(endpoint)) => "endpoints must hold addresses such as phone.example.invalid:5555.",
        { MdnsHost: { } host } when !PhoneEndpoints.IsHost(host) => "mdnsHost must be a host name or an address.",
        { HardwareSerial: { } serial } when AdbSerial.Create(serial).IsFailure || PhoneHardware.IsPlaceholder(serial) => "hardwareSerial must be a serial of one phone, not a placeholder.",
        _ => null,
    };
}
