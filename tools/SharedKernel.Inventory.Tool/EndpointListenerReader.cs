using System.Globalization;
using System.Net;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.EndpointDeclaration;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the <c>listeners</c> section of an endpoint declaration.</summary>
internal static class EndpointListenerReader
{
    private static readonly string[] DefaultTailnet = ["100.64.0.0/10", "fd7a:115c:a1e0::/48"];

    /// <summary>Reads and validates the section.</summary>
    /// <exception cref="FormatException">The section is incomplete, ambiguous or holds an invalid value.</exception>
    internal static EndpointListenerSection Read(YamlValue node)
    {
        var fields = Fields(node, ["address"], ["open", "closed", "census"]);
        var open = fields.TryGetValue("open", out var o) ? Ports(o) : [];
        var closed = fields.TryGetValue("closed", out var c) ? Ports(c) : [];
        var census = fields.TryGetValue("census", out var value) ? Census(value) : null;
        if (open.Intersect(closed).Any() || (open.Count == 0 && closed.Count == 0 && census is null))
        {
            throw new FormatException("listeners must declare open or closed ports or a census, and no port may be both open and closed.");
        }

        return new(Host(fields["address"]), open, closed, census);
    }

    private static EndpointCensus Census(YamlValue node)
    {
        var fields = Fields(node, ["file", "format"], ["reach", "declared", "expected", "expectedV6", "switched", "edgeAttested", "tailnet"]);
        var format = Text(fields["format"]);
        if (format is not ("ss" or "netstat"))
        {
            throw new FormatException("census.format must be ss or netstat.");
        }

        var policy = new ListenerPolicy(List(fields, "declared", Declared), List(fields, "expected", Expectation), List(fields, "expectedV6", Expectation), List(fields, "switched", Expectation));
        var tailnet = fields.TryGetValue("tailnet", out var ranges) ? Items(ranges).Select(Network).ToArray() : DefaultTailnet.Select(static text => IPNetwork.Parse(text)).ToArray();
        DateOnly? attested = fields.TryGetValue("edgeAttested", out var date)
            ? DateOnly.TryParseExact(Text(date), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : throw new FormatException("census.edgeAttested must be a yyyy-MM-dd date.")
            : null;
        return new(FileReference(fields["file"]), format, fields.TryGetValue("reach", out var reach) && Flag(reach), attested, tailnet, policy);
    }

    private static IPNetwork Network(YamlValue value)
        => IPNetwork.TryParse(Text(value), out var network) ? network : throw new FormatException("census.tailnet must list CIDR ranges.");

    private static ListenerExpectation Expectation(YamlValue node)
    {
        var fields = Fields(node, "port", "reason");
        var key = Text(fields["port"]);
        return ListenerExpectation.IsKey(key) ? new(key, Text(fields["reason"])) : throw new FormatException($"listener expectation key '{key}' is neither a port nor a low-high range.");
    }

    private static ListenerSocket Declared(YamlValue value)
    {
        var text = Text(value);
        var split = text.AsSpan().LastIndexOf(':');
        var address = split < 0 ? string.Empty : text[..split].Trim('[', ']');
        if (split < 0 || !int.TryParse(text[(split + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        {
            throw new FormatException("A declared listener must be address:port.");
        }

        return address switch
        {
            "" or "*" => new("0.0.0.0", port),
            _ when IPAddress.TryParse(address, out var ip) => new(ip.ToString(), port),
            _ => throw new FormatException("A declared listener must bind an IP address.")
        };
    }
}
