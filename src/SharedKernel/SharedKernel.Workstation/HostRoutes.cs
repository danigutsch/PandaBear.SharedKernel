using System.Text.Json;

namespace SharedKernel.Workstation;

/// <summary>The routes of the host without the default route, and what they mean for the range of a bridge.</summary>
/// <param name="routes">The routes.</param>
internal sealed class HostRoutes(IReadOnlyList<HostRoute> routes)
{
    /// <summary>Gets the routes.</summary>
    public IReadOnlyList<HostRoute> Routes { get; } = routes;

    /// <summary>Reads what <c>ip -4 -json route</c> prints.</summary>
    /// <exception cref="InvalidOperationException">The text is something else.</exception>
    public static HostRoutes Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return new HostRoutes(
            [
                .. document.RootElement.EnumerateArray()
                    .Select(static route => (Destination: route.GetProperty("dst").GetString() ?? string.Empty, Device: Device(route)))
                    .Where(static route => route.Destination != "default")
                    .Select(static route => new HostRoute(route.Destination, route.Device, Ipv4Range.Parse(route.Destination))),
            ]);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidOperationException("The routes of the host are not the JSON that ip prints.", exception);
        }
    }

    /// <summary>
    /// Names the first route of another interface that equals the range of the bridge or lies inside it. The kernel prefers the longest prefix, so
    /// such a route takes traffic that is meant for the bridge.
    /// </summary>
    /// <param name="bridge">The bridge.</param>
    /// <param name="range">The range of the bridge, or <see langword="null"/> to take the routes of the bridge itself.</param>
    public string? Conflict(string bridge, string? range = null) =>
        Overlap(bridge, range, isInside: true) is var (route, own)
            ? $"The route {route.Destination} on {route.Device} takes traffic of the range {own} of the bridge {bridge}."
            : null;

    /// <summary>Names the first wider route of another interface that contains the range of the bridge. The bridge keeps its traffic.</summary>
    public string? Covering(string bridge, string range) =>
        Overlap(bridge, range, isInside: false) is var (route, own)
            ? $"The route {route.Destination} on {route.Device} contains the range {own} of the bridge {bridge}, whose own route is more specific and keeps its traffic."
            : null;

    /// <summary>
    /// Names the first route that overlaps a range in either direction, because a range for a new bridge must be free. A route with a prefix of 0 or
    /// 1 counts as the default route: a VPN installs the two halves in its place.
    /// </summary>
    public string? Used(string range)
    {
        var wanted = Ipv4Range.Parse(range);
        return Routes.Where(route => route.Range.Prefix > 1 && route.Range.Overlaps(wanted))
            .Select(static route => $"the route {route.Destination} on {route.Device}").FirstOrDefault();
    }

    private static string Device(JsonElement route) =>
        route.TryGetProperty("dev", out var device) && device.GetString() is { } name ? UntrustedText.Shown(name) : "no interface";

    private (HostRoute Route, string Own)? Overlap(string bridge, string? range, bool isInside)
    {
        string[] ranges = range is not null ? [range] : [.. Routes.Where(route => route.Device == bridge).Select(static route => route.Destination)];
        return ranges
            .SelectMany(own => Routes
                .Where(route => route.Device != bridge && Ipv4Range.Parse(own) is var held && route.Range.Overlaps(held) && route.Range.Prefix >= held.Prefix == isInside)
                .Select(route => ((HostRoute, string)?)(route, own)))
            .FirstOrDefault();
    }
}
