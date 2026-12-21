using System.Globalization;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and changes one DHCP scope and its reserved leases over an open administration session.</summary>
/// <remarks>Reservations are added and removed one at a time; the scope update never carries the reservation list, because an empty value there clears all of them.</remarks>
internal sealed class DhcpApi(TechnitiumApi api)
{
    /// <summary>Reads the named scope, if the server holds it, with its reservations.</summary>
    /// <exception cref="InvalidDataException">A native response is incomplete or has an unexpected shape.</exception>
    public async Task<DhcpState> Read(string name, CancellationToken ct)
    {
        var listing = await api.Post("dhcp/scopes/list", [], ct).ConfigureAwait(false);
        var listed = listing["response"]?["scopes"] as JsonArray ?? throw Invalid();
        var summary = listed.Select(item => item as JsonObject ?? throw Invalid()).FirstOrDefault(item => (string?)item["name"] == name);
        if (summary is null)
        {
            return new(false, false, null);
        }

        var reply = await api.Post("dhcp/scopes/get", new() { ["name"] = name }, ct).ConfigureAwait(false);
        var detail = reply["response"] as JsonObject ?? throw Invalid();
        return new(true, (bool?)summary["enabled"] ?? throw Invalid(), Scope(name, detail));
    }

    /// <summary>Creates the scope or updates the fields the declaration owns; a new scope is built enabled, so creating it is the cutover.</summary>
    public async Task Set(DhcpScope scope, CancellationToken ct)
        => _ = await api.Post("dhcp/scopes/set", new()
        {
            ["name"] = scope.Name,
            ["startingAddress"] = scope.Start,
            ["endingAddress"] = scope.End,
            ["subnetMask"] = scope.Mask,
            ["routerAddress"] = scope.Router,
            ["domainName"] = scope.Domain,
            ["dnsUpdates"] = Text(scope.DnsUpdates),
            ["leaseTimeDays"] = scope.LeaseDays.ToString(CultureInfo.InvariantCulture),
            ["leaseTimeHours"] = "0",
            ["leaseTimeMinutes"] = "0",
            ["useThisDnsServer"] = Text(scope.UseThisDnsServer),
            ["dnsServers"] = string.Join(',', scope.DnsServers),
            ["allowOnlyReservedLeases"] = Text(scope.OnlyReserved)
        }, ct).ConfigureAwait(false);

    /// <summary>Adds one reserved lease.</summary>
    public async Task Add(string scope, DhcpReservation reservation, CancellationToken ct)
    {
        var form = new Dictionary<string, string>(StringComparer.Ordinal) { ["name"] = scope, ["hardwareAddress"] = reservation.Mac, ["ipAddress"] = reservation.Ip };
        if (reservation.HostName is not null)
        {
            form["hostName"] = reservation.HostName;
        }

        if (reservation.Comments is not null)
        {
            form["comments"] = reservation.Comments;
        }

        _ = await api.Post("dhcp/scopes/addReservedLease", form, ct).ConfigureAwait(false);
    }

    /// <summary>Removes one reserved lease by hardware address.</summary>
    public async Task Remove(string scope, string mac, CancellationToken ct)
        => _ = await api.Post("dhcp/scopes/removeReservedLease", new() { ["name"] = scope, ["hardwareAddress"] = mac }, ct).ConfigureAwait(false);

    private static DhcpScope Scope(string name, JsonObject detail)
    {
        var leases = detail["reservedLeases"] is null ? [] : detail["reservedLeases"] as JsonArray ?? throw Invalid();
        return new()
        {
            Name = name,
            Start = Address(detail["startingAddress"]),
            End = Address(detail["endingAddress"]),
            Mask = Address(detail["subnetMask"]),
            Router = Address(detail["routerAddress"]),
            Domain = (string?)detail["domainName"] ?? "",
            DnsServers = detail["dnsServers"] is null ? [] : detail["dnsServers"] is JsonArray servers ? [.. servers.Select(item => Address(item))] : throw Invalid(),
            DnsUpdates = (bool?)detail["dnsUpdates"] ?? throw Invalid(),
            LeaseDays = (int?)detail["leaseTimeDays"] ?? throw Invalid(),
            UseThisDnsServer = (bool?)detail["useThisDnsServer"] ?? throw Invalid(),
            OnlyReserved = (bool?)detail["allowOnlyReservedLeases"] ?? throw Invalid(),
            Reservations = [.. leases.Select(item => Lease(item as JsonObject ?? throw Invalid()))]
        };
    }

    private static DhcpReservation Lease(JsonObject lease)
        => new(DhcpAddress.Mac((string?)lease["hardwareAddress"] ?? throw Invalid()), Address(lease["address"]), Optional(lease["hostName"]), Optional(lease["comments"]));

    private static string? Optional(JsonNode? node) => (string?)node is { Length: > 0 } text ? text : null;

    private static string Address(JsonNode? node) => DhcpAddress.Ip((string?)node ?? throw Invalid());

    private static string Text(bool value) => value ? "true" : "false";

    private static InvalidDataException Invalid() => new("Incomplete DNS administration response.");
}
