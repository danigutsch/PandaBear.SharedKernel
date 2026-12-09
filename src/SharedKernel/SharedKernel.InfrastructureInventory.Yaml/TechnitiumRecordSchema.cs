using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Parses the native fields and validates ownership, types, addresses and service data.</summary>
internal static class TechnitiumRecordSchema
{
    /// <summary>Validates an entire desired declaration before producing the primary zones it owns.</summary>
    internal static IReadOnlyList<PrimaryDnsZone> Read(JsonNode rootNode)
    {
        var document = Mapping(rootNode, "technitium_dns");
        var root = Mapping(document["technitium_dns"], "default_record_ttl", "zones");
        var ttl = Ttl(root, "default_record_ttl", 3600);
        var zones = SchemaFields.Sequence(root, "zones", value => Zone(value, ttl));
        Require(zones.Length > 0 && zones.Select(zone => zone.Name).Distinct(StringComparer.Ordinal).Count() == zones.Length);
        return zones;
    }

    private static PrimaryDnsZone Zone(JsonNode? value, int rootTtl)
    {
        var zone = Mapping(value, "name", "type", "default_record_ttl", "records", "allow_unmanaged");
        var name = Name(Text(zone, "name"));
        Require(Optional(zone, "type", "Primary") == "Primary");
        var ttl = Ttl(zone, "default_record_ttl", rootTtl);
        var records = SchemaFields.Sequence(zone, "records", record => Record(record, name, ttl));
        Require(records.Length > 0 && records.Select(r => (r.Name, r.Data.Type)).Distinct().Count() == records.Length);
        var rules = zone["allow_unmanaged"] is not null ? SchemaFields.Sequence(zone, "allow_unmanaged", Rule) : [];
        return new PrimaryDnsZone(name, records, rules);
    }

    private static AuthoritativeDnsRecord Record(JsonNode? value, string zone, int ttl)
    {
        var record = Mapping(value, "name", "type", "ttl", "comments", "disabled", "ip", "text", "priority", "weight", "port", "target");
        var name = Name(Text(record, "name"), true);
        Require(name == zone || name.EndsWith("." + zone, StringComparison.Ordinal));
        var type = Optional(record, "type", "A").ToUpperInvariant();
        string[] fields = type switch
        {
            "A" => ["ip"],
            "TXT" => ["text"],
            "SRV" => ["priority", "weight", "port", "target"],
            _ => throw new FormatException()
        };
        Require(record.All(pair => pair.Key is "name" or "type" or "ttl" or "comments" or "disabled" || fields.Contains(pair.Key, StringComparer.Ordinal)));
        DnsRecordData data = type switch
        {
            "A" => new DnsAddressData(Address(Text(record, "ip").Trim())),
            "TXT" => new DnsTextData(Text(record, "text").Trim()),
            _ => new DnsServiceData(Number(record, "priority"), Number(record, "weight"), Number(record, "port"), Target(Text(record, "target")))
        };
        Require(data is not DnsTextData { Text.Length: 0 });
        Require(bool.TryParse(record["disabled"] is null ? "false" : Text(record, "disabled"), out var disabled));
        var comments = record["comments"] is null ? "" : Text(record, "comments").Trim();
        return new AuthoritativeDnsRecord(name, data, Ttl(record, "ttl", ttl), disabled, comments.Length == 0 ? null : comments);
    }

    private static UnmanagedDnsRule Rule(JsonNode? value)
    {
        var rule = Mapping(value, "name", "type", "reason");
        var pattern = PrimaryDnsZone.CanonicalName(Text(rule, "name"));
        var reason = Text(rule, "reason").Trim();
        var type = Optional(rule, "type", "A").ToUpperInvariant();
        Require(pattern.Length is > 0 and <= 253 && pattern.All(c => char.IsAsciiLetterOrDigit(c) || "._-*?[]!".Contains(c, StringComparison.Ordinal))
            && reason.Length != 0 && type is "A" or "TXT" or "SRV");
        return new UnmanagedDnsRule(pattern, type, reason);
    }

    private static string Name(string value, bool wildcard = false)
    {
        var normalized = value.EndsWith('.', StringComparison.Ordinal) ? value[..^1] : value;
        var labels = normalized.Split('.');
        Require(normalized.Length <= 253 && labels.All(label => label.Length is > 0 and <= 63));
        for (var index = 0; index < labels.Length; index++)
        {
            Require((wildcard && index == 0 && labels[index] == "*") || labels[index].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
        }

        return PrimaryDnsZone.CanonicalName(normalized);
    }

    private static string Target(string value) => value.Trim() == "." ? "." : Name(value.Trim());

    private static string Address(string text)
        => IPAddress.TryParse(text, out var address) && address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == text
            ? text : throw new FormatException();

    private static ushort Number(JsonObject mapping, string field)
        => ushort.TryParse(Text(mapping, field), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : throw new FormatException();

    private static int Ttl(JsonObject mapping, string field, int fallback)
        => mapping.ContainsKey(field) ? SchemaFields.Integer(mapping, field) : fallback;

    private static string Text(JsonObject mapping, string field) => SchemaFields.Text(mapping[field], field);

    private static string Optional(JsonObject mapping, string field, string fallback) => mapping.ContainsKey(field) ? Text(mapping, field) : fallback;

    private static JsonObject Mapping(JsonNode? value, params ReadOnlySpan<string> allowed)
    {
        if (value is not JsonObject mapping)
        {
            throw new FormatException();
        }

        foreach (var pair in mapping)
        {
            Require(allowed.Contains(pair.Key));
        }

        return mapping;
    }

    private static void Require(bool condition)
    {
        if (!condition)
        {
            throw new FormatException();
        }
    }
}
