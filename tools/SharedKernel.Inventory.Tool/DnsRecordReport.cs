using System.Text.Json.Nodes;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>Produces the existing machine-readable site DNS inventory, plan and applied-action shapes.</summary>
internal static class DnsRecordReport
{
    /// <summary>Renders the validated local record declaration.</summary>
    internal static JsonObject Summary(string path, IReadOnlyList<PrimaryDnsZone> zones)
        => new()
        {
            ["state_file"] = path,
            ["zone_count"] = zones.Count,
            ["record_count"] = zones.Sum(zone => zone.Records.Count),
            ["zones"] = Array(zones.Select(zone => new JsonObject
            {
                ["name"] = zone.Name,
                ["type"] = "Primary",
                ["record_count"] = zone.Records.Count,
                ["records"] = Array(zone.Records.Select(r => Record(zone.Name, r)))
            }))
        };

    /// <summary>Renders a bounded plan without modifying it.</summary>
    internal static JsonObject Plan(DnsRecordPlan plan)
        => new()
        {
            ["ok"] = plan.Converged,
            ["authoritative"] = plan.Authoritative,
            ["missing_zones"] = Array(plan.MissingZones.Select(z => new JsonObject { ["zone"] = z, ["type"] = "Primary" })),
            ["wrong_zone_type"] = Array(plan.WrongTypes.Select(z => new JsonObject { ["zone"] = z.Zone, ["expected_type"] = "Primary", ["actual_type"] = z.Actual })),
            ["missing_records"] = Array(plan.Missing.Select(x => Record(x.Zone, x.Record))),
            ["drifted_records"] = Array(plan.Drifted.Select(x => With(Key(x.Zone, x.Desired), "differences", Differences(x.Zone, x.Current, x.Desired)))),
            ["matching_records"] = Array(plan.Matching.Select(x => Key(x.Zone, x.Record))),
            ["ambiguous_records"] = Array(plan.Ambiguous.Select(x => Key(x.Zone, x.Record))),
            ["unmanaged_records"] = Array(plan.Unmanaged.Where(x => x.Reason is null).Select(x => Record(x.Zone, x.Record))),
            ["unmanaged_allowed_records"] = Array(plan.Unmanaged.Where(x => x.Reason is not null).Select(x => With(Record(x.Zone, x.Record), "allowed_by", x.Reason)))
        };

    /// <summary>Renders the changes made through the administration API.</summary>
    internal static JsonArray Actions(DnsRecordPlan plan)
    {
        var result = Array(plan.MissingZones.Select(z => new JsonObject { ["action"] = "create_zone", ["type"] = "Primary", ["zone"] = z }));
        foreach (var (zone, record) in plan.Missing)
        {
            ((ICollection<JsonNode?>)result).Add(With(With(Key(zone, record), "action", "create_record"), "rdata", Data(record.Data)));
        }

        foreach (var (zone, current, desired) in plan.Drifted)
        {
            ((ICollection<JsonNode?>)result).Add(With(With(Key(zone, desired), "action", "update_record"), "changes", Differences(zone, current, desired)));
        }

        return result;
    }

    private static JsonObject Differences(string zone, AuthoritativeDnsRecord current, AuthoritativeDnsRecord desired)
    {
        var result = new JsonObject();
        var original = Record(zone, current);
        foreach (var (key, value) in Record(zone, desired))
        {
            if (!JsonNode.DeepEquals(original[key], value))
            {
                result[key] = new JsonObject { ["actual"] = original[key]?.DeepClone(), ["expected"] = value?.DeepClone() };
            }
        }

        return result;
    }

    private static JsonObject Key(string zone, AuthoritativeDnsRecord record)
        => new() { ["zone"] = zone, ["name"] = record.Name, ["type"] = record.Data.Type };

    private static JsonObject Record(string zone, AuthoritativeDnsRecord record)
    {
        var result = Key(zone, record);
        result["ttl"] = record.Ttl;
        result["disabled"] = record.Disabled;
        result["comments"] = record.Comments;
        foreach (var (key, value) in Data(record.Data))
        {
            result[key] = value?.DeepClone();
        }

        return result;
    }

    private static JsonObject Data(DnsRecordData data) => data switch
    {
        DnsAddressData a => new() { ["ip"] = a.Address },
        DnsTextData t => new() { ["text"] = t.Text },
        DnsServiceData s => new() { ["priority"] = s.Priority, ["weight"] = s.Weight, ["port"] = s.Port, ["target"] = s.Target },
        _ => throw new InvalidDataException()
    };

    private static JsonObject With(JsonObject node, string key, JsonNode? value)
    {
        node[key] = value;
        return node;
    }

    private static JsonArray Array(IEnumerable<JsonObject> values) => new(values.Cast<JsonNode?>().ToArray());
}
