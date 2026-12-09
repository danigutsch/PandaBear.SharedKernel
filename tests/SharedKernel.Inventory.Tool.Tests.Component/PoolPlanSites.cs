using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds synthetic pool plan documents and applies path edits to them.</summary>
internal static class PoolPlanSites
{
    private const string Disks = """
        [{"id":"bay-a","device":"sda","serial":"serial-a","model":"small","subsystem":"scsi","system":false,"pool":null},
         {"id":"bay-b","device":"sdb","serial":"serial-b","model":"large","subsystem":"scsi","system":false,"pool":null},
         {"id":"bay-c","device":"sdc","serial":"serial-c","system":false,"pool":null},
         {"id":"boot-1","device":"sdz","serial":"serial-z","system":true,"pool":null}]
        """;

    private const string Mirror = """{"type":"mirror","disks":[{"id":"bay-a","serial":"serial-a"},{"id":"bay-b","serial":"serial-b"}]}""";

    /// <summary>Returns a site where the pool is missing and every disk is blank.</summary>
    internal static JsonObject Create()
        => JsonNode.Parse("""{"version":1,"pool":{"name":"archive","topology":{"data":[""" + Mirror + """]}},"disks":""" + Disks + ""","pools":[],"importable":[]}""")!.AsObject();

    /// <summary>Returns a site where the pool is imported under the declared GUID with its members in another order.</summary>
    internal static JsonObject Imported()
    {
        var site = Create();
        Apply(site, """pool/guid="18446744073709551614" """, """pools=[{"name":"archive","guid":18446744073709551614,"vdevs":{"data":[{"type":"mirror","disks":["/dev/sdb","sda"]}]}}]""", """disks/0/pool="archive" """, """disks/1/pool="archive" """);
        return site;
    }

    /// <summary>Returns a site where the pool is exported under the declared GUID.</summary>
    internal static JsonObject Exported()
    {
        var site = Create();
        Apply(site, """pool/guid=9187""", """importable=[{"name":"archive","guid":"9187","disks":["sdb","sda"]}]""");
        return site;
    }

    /// <summary>Selects a baseline by name.</summary>
    internal static JsonObject Baseline(string kind) => kind switch
    {
        "imported" => Imported(),
        "exported" => Exported(),
        _ => Create()
    };

    /// <summary>Applies edits of the form <c>path=json</c>; an empty value removes the member.</summary>
    internal static void Apply(JsonObject site, params string[] edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        foreach (var edit in edits)
        {
            var split = edit.IndexOf('=', StringComparison.Ordinal);
            var segments = edit[..split].Split('/');
            var value = edit[(split + 1)..].Trim();
            JsonNode node = site;
            foreach (var segment in segments[..^1])
            {
                node = node is JsonArray array ? array[Index(segment)]! : node[segment]!;
            }

            Assign(node, segments[^1], value.Length == 0 ? null : JsonNode.Parse(value), value.Length == 0);
        }
    }

    private static int Index(string segment) => int.Parse(segment, System.Globalization.CultureInfo.InvariantCulture);

    private static void Assign(JsonNode owner, string last, JsonNode? value, bool remove)
    {
        if (owner is JsonArray items)
        {
            if (remove)
            {
                items.RemoveAt(Index(last));
            }
            else if (Index(last) == items.Count)
            {
                items.Add(value);
            }
            else
            {
                items[Index(last)] = value;
            }

            return;
        }

        if (remove)
        {
            owner.AsObject().Remove(last);
        }
        else
        {
            owner[last] = value;
        }
    }
}
