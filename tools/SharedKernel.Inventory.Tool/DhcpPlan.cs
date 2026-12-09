using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares a declared DHCP scope with one server and lists what <c>apply</c> would change.</summary>
internal sealed class DhcpPlan
{
    private readonly DhcpDeclaration site;

    private DhcpPlan(DhcpDeclaration site, DhcpState live)
    {
        this.site = site;
        Present = live.Present;
        Enabled = live.Enabled;
        if (!site.Cutover)
        {
            // The router still serves the segment, so a scope that exists is a second server on it.
            if (live.Present)
            {
                Problems.Add("The scope exists on the server while the declaration says cutover: false; two DHCP servers on one segment race.");
            }

            return;
        }

        if (!site.Reachable)
        {
            Problems.Add("The server is neither on the host network nor publishing 67/udp, so a scope would never see a client broadcast.");
        }

        if (live.Scope is null)
        {
            Problems.Add("The scope does not exist yet.");
            Missing.AddRange(site.Scope.Reservations);
            return;
        }

        Differences = Compare(site.Scope.Values(), live.Scope.Values());
        var current = live.Scope.Reservations.ToDictionary(lease => lease.Mac, StringComparer.Ordinal);
        var declared = site.Scope.Reservations.Select(lease => lease.Mac).ToHashSet(StringComparer.Ordinal);
        foreach (var wanted in site.Scope.Reservations)
        {
            Classify(wanted, current.GetValueOrDefault(wanted.Mac));
        }

        // Reported, never removed: an address in use that the declaration does not know about is a decision for the site's owner.
        Unmanaged = [.. live.Scope.Reservations.Where(lease => !declared.Contains(lease.Mac)).OrderBy(lease => lease.Mac, StringComparer.Ordinal)];
    }

    /// <summary>Gets whether the scope exists on the server.</summary>
    internal bool Present { get; }

    /// <summary>Gets whether the server reports the scope as enabled.</summary>
    internal bool Enabled { get; }

    /// <summary>Gets the problems that fail verification and block <c>apply</c>.</summary>
    internal List<string> Problems { get; } = [];

    /// <summary>Gets the scope fields that differ.</summary>
    internal IReadOnlyList<DhcpDifference> Differences { get; } = [];

    /// <summary>Gets the declared reservations the server lacks.</summary>
    internal List<DhcpReservation> Missing { get; } = [];

    /// <summary>Gets the declared reservations whose live entry differs.</summary>
    internal List<DhcpDrift> Drifted { get; } = [];

    /// <summary>Gets the live reservations the declaration does not name.</summary>
    internal IReadOnlyList<DhcpReservation> Unmanaged { get; } = [];

    /// <summary>Gets the declared reservations that match.</summary>
    internal List<DhcpReservation> Matching { get; } = [];

    /// <summary>Gets whether verification passes.</summary>
    internal bool Ok => Problems.Count == 0 && Differences.Count == 0 && Missing.Count == 0 && Drifted.Count == 0;

    /// <summary>Gets whether the scope has to be created or updated.</summary>
    internal bool ScopeChange => site.Cutover && (!Present || Differences.Count > 0);

    /// <summary>Gets the number of native writes <c>apply</c> would make.</summary>
    internal int Changes => (ScopeChange ? 1 : 0) + Missing.Count + (Drifted.Count * 2);

    /// <summary>Compares the declaration with the state of one server.</summary>
    internal static DhcpPlan Create(DhcpDeclaration site, DhcpState live) => new(site, live);

    /// <summary>Renders the changes <c>apply</c> would make, in execution order, one action per reservation.</summary>
    internal JsonArray Actions()
    {
        var actions = new List<JsonNode?>();
        if (ScopeChange)
        {
            actions.Add(new JsonObject { ["action"] = Present ? "update_scope" : "create_scope", ["scope"] = site.Scope.Name, ["fields"] = Names(Differences.Select(item => item.Field)) });
        }

        actions.AddRange(Missing.Select(item => (JsonNode?)new JsonObject { ["action"] = "add_reservation", ["mac"] = item.Mac, ["ip"] = item.Ip }));
        actions.AddRange(Drifted.Select(item => (JsonNode?)new JsonObject { ["action"] = "replace_reservation", ["mac"] = item.Declared.Mac, ["ip"] = item.Declared.Ip }));
        return new(actions.ToArray());
    }

    /// <summary>Renders names as a JSON array of strings.</summary>
    internal static JsonArray Names(IEnumerable<string> values) => new(values.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray());

    private static List<DhcpDifference> Compare(IReadOnlyList<(string Field, string Value)> declared, IReadOnlyList<(string Field, string Value)> live)
        => [.. declared.Zip(live).Where(pair => pair.First.Value != pair.Second.Value).Select(pair => new DhcpDifference(pair.First.Field, pair.Second.Value, pair.First.Value))];

    private void Classify(DhcpReservation wanted, DhcpReservation? actual)
    {
        if (actual is null)
        {
            Missing.Add(wanted);
        }
        else if (wanted.Differences(actual) is { Count: > 0 } differences)
        {
            Drifted.Add(new(wanted, differences));
        }
        else
        {
            Matching.Add(wanted);
        }
    }
}
