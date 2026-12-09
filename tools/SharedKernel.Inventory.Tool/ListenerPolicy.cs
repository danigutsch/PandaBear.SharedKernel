namespace SharedKernel.Inventory.Tool;

/// <summary>What the declaration says may listen on a host, apart from the sockets that the census finds.</summary>
/// <param name="Declared">Sockets that the host's own deployment declares, address and port.</param>
/// <param name="Expected">Appliance-native listeners that are reachable from the segment: SSH, SMB, the middleware.</param>
/// <param name="ExpectedV6">Listeners expected on a globally routable IPv6 address, which is judged apart from IPv4.</param>
/// <param name="Switched">Ports that exist only while a switchable service runs here; present or absent is correct, so they are never stale.</param>
internal sealed record ListenerPolicy(
    IReadOnlyList<ListenerSocket> Declared,
    IReadOnlyList<ListenerExpectation> Expected,
    IReadOnlyList<ListenerExpectation> ExpectedV6,
    IReadOnlyList<ListenerExpectation> Switched);
