namespace SharedKernel.Android;

/// <summary>Where a phone may be reached over the network when none is attached. adb proves this machine to the phone, not the phone to this machine, so list only addresses you trust.</summary>
/// <param name="Endpoints">The addresses as <c>host:port</c>, in the order they are tried.</param>
/// <param name="MdnsHost">The host whose current port is taken from the services that adb discovers, for a phone whose wireless debugging port changes.</param>
public sealed record AdbSettings(IReadOnlyList<string>? Endpoints = null, string? MdnsHost = null)
{
    /// <summary>Gets the first problem, which starts with a property name, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        // WHY: JSON can hold null entries in spite of the type.
        { Endpoints: { } endpoints } when endpoints.Any(static endpoint => endpoint is null || !PhoneEndpoints.IsEndpoint(endpoint)) => "endpoints must hold addresses such as phone.example.invalid:5555.",
        { MdnsHost: { } host } when !PhoneEndpoints.IsHost(host) => "mdnsHost must be a host name or an address.",
        _ => null,
    };
}
