using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Models Technitium blocking settings, the allowed and blocked zones, block-list loading and the server's own resolver.</summary>
internal sealed class FakeTechnitiumBlocking : FakeTechnitium
{
    private bool downloading;
    private int polls;
    private int nodes;

    /// <summary>Gets or sets whether blocking is on.</summary>
    internal bool Enabled { get; set; }

    /// <summary>Gets or sets the native blocking type.</summary>
    internal string Type { get; set; } = "AnyAddress";

    /// <summary>Gets the configured block-list URLs.</summary>
    internal List<string> Urls { get; } = [];

    /// <summary>Gets the configured bypass entries.</summary>
    internal List<string> Bypass { get; } = [];

    /// <summary>Gets the entries of the allowed zone.</summary>
    internal SortedSet<string> Allowed { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the entries of the blocked zone.</summary>
    internal SortedSet<string> Blocked { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the number of domains in memory.</summary>
    internal int Zones { get; set; }

    /// <summary>Gets or sets the next scheduled update stamp; null omits the field.</summary>
    internal string? NextUpdate { get; set; }

    /// <summary>Gets or sets the domain count a completed download loads.</summary>
    internal int DownloadYields { get; set; } = 5;

    /// <summary>Gets or sets the number of statistics reads a download needs before its domains are loaded.</summary>
    internal int DownloadPolls { get; set; }

    /// <summary>Gets or sets whether a settings update is acknowledged without taking effect.</summary>
    internal bool IgnoreSettings { get; set; }

    /// <summary>Gets the names that the block lists contain.</summary>
    internal HashSet<string> Listed { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets whether every zone listing answers a new deeper node, so that a walk never ends.</summary>
    internal bool Endless { get; set; }

    /// <summary>Gets the names that fail to resolve at all.</summary>
    internal HashSet<string> Missing { get; } = new(StringComparer.Ordinal);

    /// <summary>Applies the state of a server that completed a download of a loaded list.</summary>
    internal void Loaded(int zones = 5)
    {
        Zones = zones;
        NextUpdate = "2030-01-02T00:00:00Z";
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
            case "settings/get":
                return Ok(new JsonObject
                {
                    ["enableBlocking"] = Enabled,
                    ["blockingType"] = Type,
                    ["blockListUrls"] = Urls.Count == 0 ? null : new JsonArray(Urls.Select(url => (JsonNode?)url).ToArray()),
                    ["blockingBypassList"] = new JsonArray(Bypass.Select(entry => (JsonNode?)entry).ToArray()),
                    ["blockListNextUpdatedOn"] = NextUpdate
                }.ToJsonString());
            case "settings/set":
                if (!IgnoreSettings)
                {
                    Enabled = form["enableBlocking"] == "true";
                    Type = form["blockingType"];
                    Replace(Urls, form["blockListUrls"]);
                    Replace(Bypass, form["blockingBypassList"]);
                }

                return Ok();
            case "settings/forceUpdateBlockLists":
                downloading = true;
                polls = 0;
                return Ok();
            case "dashboard/stats/get":
                if (downloading && polls++ >= DownloadPolls && DownloadYields > 0)
                {
                    Loaded(DownloadYields);
                    downloading = false;
                }

                return Ok($$$"""{"stats":{"blockListZones":{{{Zones}}}}}""");
            case "dnsClient/resolve":
                return Ok(Resolve(form["domain"]));
        }

        var parts = request.Path.Split('/');
        SortedSet<string>? entries = parts[0] switch { "allowed" => Allowed, "blocked" => Blocked, _ => null };
        if (Endless && entries is not null && parts[1] == "list")
        {
            var next = ++nodes;
            return Ok($$$"""{"domain":"n{{{next}}}.test","zones":["n{{{next + 1}}}.test"],"records":[]}""");
        }

        return (entries, parts.Length == 2 ? parts[1] : "") switch
        {
            ({ } zone, "add") => Add(zone, form["domain"]),
            ({ } zone, "list") => Ok(List(zone, form["domain"])),
            _ => null
        };
    }

    private static string Add(SortedSet<string> entries, string name)
    {
        entries.Add(name);
        return Ok();
    }

    private static void Replace(List<string> target, string value)
    {
        target.Clear();
        if (value != "false")
        {
            target.AddRange(value.Split(','));
        }
    }

    private string Resolve(string name)
    {
        var blocked = (Enabled && Zones > 0 && Listed.Contains(name) && !Allowed.Contains(name)) || (Enabled && Blocked.Contains(name));
        if (Missing.Contains(name) || blocked && Type == "NxDomain")
        {
            return """{"result":{"RCODE":"NxDomain"}}""";
        }

        var address = blocked ? "0.0.0.0" : "192.0.2.7";
        return $$$"""{"result":{"RCODE":"NoError","Answer":[{"RDATA":{"IPAddress":"{{{address}}}"}}]}}""";
    }

    // Like the server, collapse a chain of nodes that have no entry and one child, so the landed domain can be deeper than the requested one.
    private static string List(SortedSet<string> entries, string requested)
    {
        var landed = requested;
        while (landed.Length > 0 && !entries.Contains(landed) && Children(entries, landed) is [var only])
        {
            landed = only;
        }

        var records = landed.Length > 0 && entries.Contains(landed) ? """[{"name":"x"}]""" : "[]";
        var children = new JsonArray(Children(entries, landed).Select(child => (JsonNode?)child).ToArray()).ToJsonString();
        return $$$"""{"domain":"{{{landed}}}","zones":{{{children}}},"records":{{{records}}}}""";
    }

    private static List<string> Children(SortedSet<string> entries, string parent)
    {
        var suffix = parent.Length == 0 ? "" : "." + parent;
        return [.. entries.Where(entry => entry.EndsWith(suffix, StringComparison.Ordinal) && entry.Length > suffix.Length)
            .Select(entry => entry[..^suffix.Length].Split('.')[^1] + suffix).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }
}
