using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Models one Technitium DHCP scope: a new scope is built enabled, a scope update keeps the reservations and each reservation has its own add and remove call.</summary>
internal sealed class FakeTechnitiumDhcp : FakeTechnitium
{
    /// <summary>Gets or sets whether the scope exists.</summary>
    internal bool Present { get; set; }

    /// <summary>Gets or sets whether the server reports the scope enabled.</summary>
    internal bool Enabled { get; set; }

    /// <summary>Gets the owned scope fields keyed by their native name.</summary>
    internal Dictionary<string, string> Fields { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the reserved leases in the order they were added.</summary>
    internal List<FakeTechnitiumLease> Leases { get; } = [];

    /// <summary>Gets or sets whether an add is acknowledged without taking effect.</summary>
    internal bool IgnoreAdd { get; set; }

    /// <summary>Gets the native scope detail properties that are replaced by the given node, or removed when the node is <see langword="null"/>.</summary>
    internal Dictionary<string, JsonNode?> Patches { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a body that replaces the scope detail's reserved lease list; null keeps the native list.</summary>
    internal JsonNode? LeaseNode { get; set; }

    /// <summary>Puts the server in the state that <see cref="DhcpFixture.Declaration"/> declares, scope enabled and both reservations present.</summary>
    internal void Converge()
    {
        Present = true;
        Enabled = true;
        Fields["startingAddress"] = "192.0.2.100";
        Fields["endingAddress"] = "192.0.2.199";
        Fields["subnetMask"] = "255.255.255.0";
        Fields["routerAddress"] = "192.0.2.1";
        Fields["domainName"] = "lan.example.test";
        Fields["dnsUpdates"] = "false";
        Fields["leaseTimeDays"] = "2";
        Fields["useThisDnsServer"] = "false";
        Fields["dnsServers"] = "192.0.2.53,192.0.2.54";
        Fields["allowOnlyReservedLeases"] = "false";
        Leases.Clear();
        Leases.Add(new("00-11-22-33-44-56", "192.0.2.10", "printer", "office"));
        Leases.Add(new("00-11-22-33-44-58", "192.0.2.11", null, null));
    }

    /// <inheritdoc />
    protected override string? Route(TechnitiumRequest request)
    {
        if (request.Bearer != Session)
        {
            return """{"status":"invalid-token"}""";
        }

        var form = request.Form;
        switch (request.Path)
        {
            case "dhcp/scopes/list":
                return Ok(new JsonObject { ["scopes"] = Present ? new JsonArray(new JsonObject { ["name"] = "lan", ["enabled"] = Enabled }) : new JsonArray() }.ToJsonString());
            case "dhcp/scopes/get":
                return Ok(Detail().ToJsonString());
            case "dhcp/scopes/set":
                Enabled |= !Present;
                Present = true;
                foreach (var (key, value) in form.Where(pair => pair.Key is not ("name" or "leaseTimeHours" or "leaseTimeMinutes")))
                {
                    Fields[key] = value;
                }

                return Ok();
            case "dhcp/scopes/addReservedLease":
                if (!IgnoreAdd)
                {
                    Leases.Add(new(form["hardwareAddress"].Replace(':', '-'), form["ipAddress"], form.GetValueOrDefault("hostName"), form.GetValueOrDefault("comments")));
                }

                return Ok();
            case "dhcp/scopes/removeReservedLease":
                Leases.RemoveAll(lease => lease.Mac.Equals(form["hardwareAddress"].Replace(':', '-'), StringComparison.OrdinalIgnoreCase));
                return Ok();
            default:
                return null;
        }
    }

    private JsonObject Detail()
    {
        var detail = new JsonObject
        {
            ["startingAddress"] = Fields["startingAddress"],
            ["endingAddress"] = Fields["endingAddress"],
            ["subnetMask"] = Fields["subnetMask"],
            ["routerAddress"] = Fields["routerAddress"],
            ["domainName"] = Fields["domainName"],
            ["dnsUpdates"] = Fields["dnsUpdates"] == "true",
            ["leaseTimeDays"] = int.Parse(Fields["leaseTimeDays"], System.Globalization.CultureInfo.InvariantCulture),
            ["useThisDnsServer"] = Fields["useThisDnsServer"] == "true",
            ["dnsServers"] = new JsonArray(Fields["dnsServers"].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(item => (JsonNode?)item).ToArray()),
            ["allowOnlyReservedLeases"] = Fields["allowOnlyReservedLeases"] == "true",
            ["reservedLeases"] = LeaseNode ?? new JsonArray(Leases.Select(lease => (JsonNode?)new JsonObject
            {
                ["hostName"] = lease.HostName,
                ["hardwareAddress"] = lease.Mac,
                ["address"] = lease.Ip,
                ["comments"] = lease.Comments
            }).ToArray())
        };
        foreach (var (key, value) in Patches)
        {
            detail.Remove(key);
            if (value is not null)
            {
                detail[key] = value.DeepClone();
            }
        }

        return detail;
    }
}
