namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Models the zone and record calls of a secondary Technitium server that a recovery override uses.</summary>
internal sealed class FakeTechnitiumRecovery : FakeTechnitium
{
    /// <summary>Gets the zones by name.</summary>
    internal Dictionary<string, FakeDnsZone> Zones { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the zones that exist but that the signed-in account may not view: absent from the listing, denied on read.</summary>
    internal HashSet<string> Hidden { get; } = new(StringComparer.Ordinal);

    /// <summary>Answers a records read as a live v15 server does: the closest zone that holds the name answers under its own name, a hidden one is denied, and no zone at all is not found.</summary>
    private string Read(string name)
    {
        var owner = Zones.Keys.Where(zone => name == zone || name.EndsWith("." + zone, StringComparison.Ordinal)).MaxBy(zone => zone.Length);
        if (owner is null)
        {
            return $$"""{"status":"error","errorMessage":"No such zone was found for: {{name}}"}""";
        }

        return Hidden.Contains(owner) ? Denied
            : Ok($$"""{"zone":{"name":"{{owner}}"},"records":[{{string.Join(',', Zones[owner].Records.Where(record => owner == name || record.Name == name).Select(record => record.Json()))}}]}""");
    }

    /// <summary>Gets or sets whether a write is acknowledged without taking effect.</summary>
    internal bool IgnoreWrites { get; set; }

    /// <summary>Adds a zone of the given type with its apex SOA and NS records.</summary>
    /// <param name="name">The zone name.</param>
    /// <param name="type">The native zone type.</param>
    internal FakeDnsZone Add(string name, string type = "Primary")
    {
        var zone = new FakeDnsZone { Type = type };
        zone.Records.Add(new() { Name = name, Type = "SOA" });
        zone.Records.Add(new() { Name = name, Type = "NS", Data = "ns.example.test" });
        Zones[name] = zone;
        return zone;
    }

    /// <summary>Adds an owned address record to a new primary zone.</summary>
    /// <param name="name">The zone and record name.</param>
    /// <param name="address">The address.</param>
    /// <param name="ttl">The time to live.</param>
    /// <param name="comments">The comment.</param>
    internal FakeDnsZone AddOverride(string name, string address, int ttl = 30, string? comments = DnsRecoveryFixture.Owner)
    {
        var zone = Add(name);
        zone.Records.Add(new() { Name = name, Type = "A", Ttl = ttl, Comments = comments, Data = address });
        return zone;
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
            case "zones/list":
                return Ok($$"""{"zones":[{{string.Join(',', Zones.Where(pair => !Hidden.Contains(pair.Key)).Select(pair => $$"""{"name":"{{pair.Key}}","type":"{{pair.Value.Type}}","disabled":{{(pair.Value.Disabled ? "true" : "false")}}}"""))}}]}""");
            case "zones/records/get":
                return Read(form["zone"]);
            case "zones/create":
                if (!IgnoreWrites)
                {
                    Add(form["zone"], form["type"]);
                }

                return Ok();
            case "zones/records/add":
                if (!IgnoreWrites)
                {
                    Zones[form["zone"]].Records.Add(new() { Name = form["domain"], Type = form["type"], Ttl = int.Parse(form["ttl"], System.Globalization.CultureInfo.InvariantCulture), Comments = form["comments"], Disabled = form["disable"] == "true", Data = form["ipAddress"] });
                }

                return Ok();
            case "zones/records/update":
                if (!IgnoreWrites)
                {
                    var record = Zones[form["zone"]].Records.Single(item => item.Type == "A" && item.Data == form["ipAddress"]);
                    record.Data = form["newIpAddress"];
                    record.Ttl = int.Parse(form["ttl"], System.Globalization.CultureInfo.InvariantCulture);
                    record.Comments = form["comments"];
                    record.Disabled = form["disable"] == "true";
                }

                return Ok();
            default:
                return null;
        }
    }
}
