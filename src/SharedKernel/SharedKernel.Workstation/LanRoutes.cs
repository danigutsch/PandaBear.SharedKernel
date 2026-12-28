using System.Globalization;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Reads as the account how the kernel routes the traffic for the local network.</summary>
/// <param name="declaration">The overlay network.</param>
/// <param name="prefix">The local network.</param>
/// <param name="runner">Runs <c>ip</c>.</param>
internal sealed class LanRoutes(LanRouteDeclaration declaration, LanPrefix prefix, IProcessRunner runner)
{
    /// <summary>The path of <c>ip</c>.</summary>
    public const string Program = "/usr/sbin/ip";

    private const string Limit = "suppress_prefixlen";

    private static readonly string[] OwnMembers = ["priority", "src", "dst", "dstlen", "table", "protocol", Limit];

    private readonly string _overlayTable = declaration.OverlayTable.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reads the routing rules.</summary>
    /// <exception cref="InvalidOperationException">They cannot be read.</exception>
    public async Task<JsonElement[]> Rules(CancellationToken cancellationToken) => await Rows("ip rule show", ["rule", "show"], cancellationToken).ConfigureAwait(false);

    /// <summary>Reports whether a rule selects the table of the overlay network, and that table sends the prefix to the overlay network.</summary>
    /// <param name="rules">The routing rules.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The routes cannot be read.</exception>
    public async Task<bool> IsTakenByOverlay(JsonElement[] rules, CancellationToken cancellationToken)
    {
        // WHY: Without a rule the table can be missing, and ip fails for a missing table.
        if (!rules.Any(SelectsOverlay))
        {
            return false;
        }

        var routes = await Routes(_overlayTable, cancellationToken).ConfigureAwait(false);
        return routes.Any(route => Text(route, "dev") == declaration.OverlayDevice);
    }

    /// <summary>Returns the interface that has the prefix on its link and an address in it, or <see langword="null"/> when the host is not on the local network.</summary>
    /// <exception cref="InvalidOperationException">The routes cannot be read, or the prefix is on several links.</exception>
    public async Task<string?> Link(CancellationToken cancellationToken)
    {
        var routes = await Routes("main", cancellationToken).ConfigureAwait(false);
        string[] devices =
        [
            .. routes.Where(route => Text(route, "scope") == "link" && Text(route, "protocol") == "kernel" && Text(route, "gateway").Length == 0)
                .Select(static route => Text(route, "dev")).Where(device => device != declaration.OverlayDevice).Distinct(StringComparer.Ordinal),
        ];
        if (devices is not [var device])
        {
            return devices.Length == 0 ? null : throw new InvalidOperationException("The local network is on several links, so the rule has no single connection.");
        }

        if (!LanRouteDeclaration.IsDevice(device))
        {
            throw new InvalidOperationException("ip printed a name that is not one of a network interface.");
        }

        var interfaces = await Rows("ip address show", ["address", "show", "dev", device, "scope", "global"], cancellationToken).ConfigureAwait(false);
        return interfaces.Where(row => Text(row, "ifname") == device).SelectMany(static row => List(row, "addr_info")).Any(IsInside) ? device : null;
    }

    /// <summary>Reports whether the kernel has the rule.</summary>
    /// <param name="rules">The routing rules.</param>
    /// <exception cref="InvalidOperationException">Another rule has the priority, the rule has another limit, or the overlay network comes first.</exception>
    public bool IsActive(JsonElement[] rules)
    {
        RefuseAnotherLimit(rules);
        JsonElement[] own = [.. rules.Where(rule => Priority(rule) == declaration.Priority)];
        if (own.Length > 1 || !own.All(IsOwn))
        {
            throw new InvalidOperationException($"Another routing rule of the host has the priority {declaration.Priority}, and was kept. Remove it, or declare another priority.");
        }

        return !rules.Any(rule => SelectsOverlay(rule) && Priority(rule) < declaration.Priority)
            ? own.Length == 1
            : throw new InvalidOperationException(
                $"The table {_overlayTable} has a routing rule that comes before the priority {declaration.Priority}. Declare a lower priority.");
    }

    /// <summary>Refuses the rule with another limit or none, which is a risk on every other network that its connection serves.</summary>
    /// <param name="rules">The routing rules.</param>
    /// <exception cref="InvalidOperationException">The kernel has such a rule.</exception>
    public void RefuseAnotherLimit(JsonElement[] rules)
    {
        foreach (var rule in rules.Where(rule => Priority(rule) == declaration.Priority && IsForPrefix(rule) && !IsOwn(rule)))
        {
            if (!rule.TryGetProperty(Limit, out var value))
            {
                throw LanConnection.ActiveWithAnotherLimit(declaration, null);
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var limit))
            {
                throw LanConnection.ActiveWithAnotherLimit(declaration, limit);
            }
        }
    }

    private static string Text(JsonElement row, string name) => row.TryGetProperty(name, out var value) ? value.ToString() : string.Empty;

    private static IEnumerable<JsonElement> List(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Where(static item => item.ValueKind == JsonValueKind.Object) : [];

    private static long Priority(JsonElement rule) =>
        long.TryParse(Text(rule, "priority"), NumberStyles.None, CultureInfo.InvariantCulture, out var priority)
            ? priority
            : throw new InvalidOperationException("ip rule show printed a rule without a priority.");

    private bool SelectsOverlay(JsonElement rule) => Text(rule, "table") == _overlayTable;

    private bool IsOwn(JsonElement rule) => IsForPrefix(rule) && Text(rule, Limit) == prefix.Suppressed.ToString(CultureInfo.InvariantCulture);

    /// <summary>Reports whether a rule selects the main table for the prefix and for nothing else.</summary>
    private bool IsForPrefix(JsonElement rule) =>
        rule.EnumerateObject().All(static member => OwnMembers.Contains(member.Name, StringComparer.Ordinal))
        && Text(rule, "src") == "all"
        && $"{Text(rule, "dst")}/{Text(rule, "dstlen")}" == prefix.Text
        && Text(rule, "table") is "main" or "254";

    private bool IsInside(JsonElement address) =>
        Text(address, "scope") == "global"
        && Ipv4Range.TryParse($"{Text(address, "local")}/{Text(address, "prefixlen")}", out var own)
        && own.Prefix == prefix.Range.Prefix
        && own.Network == prefix.Range.Network;

    /// <summary>Returns the routes of a table for exactly the prefix.</summary>
    private async Task<JsonElement[]> Routes(string table, CancellationToken cancellationToken)
    {
        var routes = await Rows("ip route show", ["route", "show", "table", table, "exact", prefix.Text], cancellationToken).ConfigureAwait(false);
        return [.. routes.Where(route => Text(route, "dst") == prefix.Text)];
    }

    private async Task<JsonElement[]> Rows(string action, string[] arguments, CancellationToken cancellationToken)
    {
        var json = await prefix.Run(runner, action, Program, ["-j", "-4", .. arguments], cancellationToken).ConfigureAwait(false);
        try
        {
            // WHY: ip prints nothing instead of an empty list for some queries.
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json);
            return [.. document.RootElement.EnumerateArray().Where(static row => row.ValueKind == JsonValueKind.Object).Select(static row => row.Clone())];
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new InvalidOperationException($"{action} printed something else than a JSON list.", exception);
        }
    }
}
