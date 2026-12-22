using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.PoolDiscoveryFixture;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises topology reconciliation through the operator command before any overrides are persisted.</summary>
public sealed class PoolDiscoveryCommandTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reconciles_native_device_order_or_declared_disk_facts_and_preserves_GUID_precision(bool active)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        if (!active)
        {
            site["active"] = new JsonArray();
            site["importable"] = JsonNode.Parse("""[{"name":"archive","guid":"9187"}]""");
        }

        // Act
        var result = await Resolve(site);

        // Assert
        result.ShouldSucceedQuietly();
        var pool = JsonNode.Parse(result.Output)!["pools"]![0]!;
        pool["name"]!.GetValue<string>().ShouldBe("archive");
        pool["state"]!.GetValue<string>().ShouldBe("present");
        pool[active ? "match_guid" : "import_guid"]!.GetValue<string>().ShouldBe(active ? "18446744073709551614" : "9187");
        var topology = pool["topology"]!;
        topology.AsObject().Select(pair => pair.Key).ToArray().ShouldBe(["data", "cache", "log", "special", "dedup"]);
        var refs = topology["data"]![0]!["disk_identifiers"]!.AsArray();
        refs.Select(disk => (string?)disk!["identifier"]).ToArray().ShouldBe(active ? ["bay-b", "bay-a"] : ["bay-a", "bay-b"]);
    }

    [Theory]
    [InlineData(true, "boot alias")]
    [InlineData(false, "boot alias")]
    [InlineData(false, "foreign topology")]
    [InlineData(true, "foreign pool")]
    [InlineData(false, "foreign pool")]
    [InlineData(false, "unobserved pool")]
    [InlineData(false, "empty boot observation")]
    [InlineData(false, "malformed boot name")]
    [InlineData(false, "missing boot observation")]
    public async Task Refuses_reserved_disks_and_incomplete_ownership_observations(bool active, string evidence)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        if (!active)
        {
            site["active"] = new JsonArray();
        }

        switch (evidence)
        {
            case "boot alias":
                site["bootDisks"] = JsonNode.Parse("""["/dev/vda"]""");
                break;
            case "foreign topology":
                site["active"] = JsonNode.Parse("""[{"name":"other","guid":123,"topology":{"spare":[{"type":"DISK","disk":"vda","children":[]}]}}]""");
                break;
            case "foreign pool":
                site["disks"]![0]!["pool"] = "other";
                break;
            case "unobserved pool":
                site["disks"]![0]!.AsObject().Remove("pool");
                break;
            case "empty boot observation":
                site["bootDisks"] = new JsonArray();
                break;
            case "malformed boot name":
                site["bootDisks"] = JsonNode.Parse("""[false]""");
                break;
            default:
                site.Remove("bootDisks");
                break;
        }

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Rechecks_both_native_names_before_accepting_a_disk_owned_by_this_pool()
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        var disk = site["disks"]![0]!;
        disk["name"] = "primary";
        disk["pool"] = "archive";
        site["bootDisks"] = JsonNode.Parse("""["primary"]""");

        // Act, Assert
        var refused = await Resolve(site);
        refused.ExitCode.ShouldBe(2);

        site["bootDisks"] = JsonNode.Parse("""["vdc"]""");
        var resolved = await Resolve(site);
        resolved.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("/dev/")]
    [InlineData("../device")]
    [InlineData(".")]
    public async Task Requires_a_whole_disk_name_from_the_boot_pool(string name)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        site["bootDisks"]![0] = name;

        // Act, Assert
        var refused = await Resolve(site);
        refused.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Rejects_a_disk_listed_in_two_observed_topologies()
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        var foreign = site["active"]![0]!.DeepClone();
        foreign["name"] = "other";
        site["active"]!.AsArray().Add(foreign);

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("multiple active pools", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ambiguous_device_prevents_all_output()
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        site["disks"]!.AsArray().Add(JsonNode.Parse("""{"devname":"vda","identifier":"another","serial":"third"}"""));

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("device", StringComparison.OrdinalIgnoreCase);
        result.Output.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("changed GUID", "GUID")]
    [InlineData("unexpected vdev class", "section")]
    [InlineData("repeated disk", "disk")]
    [InlineData("missing vdev member", "count")]
    public async Task Refuses_incomplete_or_conflicting_observations_before_writing(string observation, string diagnostic)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        var desired = site["desired"]![0]!;
        var actual = site["active"]![0]!["topology"]!;
        var children = actual["data"]![0]!["children"]!.AsArray();
        switch (observation)
        {
            case "changed GUID":
                desired["match_guid"] = "174";
                break;
            case "unexpected vdev class":
                actual["spare"] = JsonNode.Parse("""[{"type":"DISK","disk":"vdc"}]""");
                break;
            case "repeated disk":
                children[1] = children[0]!.DeepClone();
                break;
            default:
                children.RemoveAt(0);
                break;
        }

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldContain(diagnostic, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("version", "2", "version")]
    [InlineData("desired", "[]", "Declare")]
    [InlineData("desired/0", "7", "object")]
    [InlineData("desired/0/name", "false", "text")]
    [InlineData("desired/0/name", "null", "text")]
    [InlineData("desired/0/topology", "null", "topology")]
    [InlineData("disks", "{}", "array")]
    [InlineData("active/0/guid", "null", "GUID")]
    [InlineData("active/0/guid", "\"invalid\"", "GUID")]
    [InlineData("active/0/topology/data", "[]", "count")]
    [InlineData("active/0/topology/data/0/type", "\"RAIDZ1\"", "type")]
    [InlineData("active/0/topology/data/0/children/0", """{"name":"unobserved"}""", "device")]
    public async Task Rejects_malformed_pool_records_without_returning_a_partial_result(string field, string json, string diagnostic)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        Set(site, field, json);

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldContain(diagnostic, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("""{"identifier":"bay-a","expected_serial":"old"}""", true)]
    [InlineData("""{"identifier":"old","expected_model":"small","expected_devname":"vda","expected_subsystem":"scsi"}""", true)]
    [InlineData("""{"identifier":"unknown"}""", false)]
    [InlineData("""{"expected_subsystem":"scsi"}""", false)]
    public async Task New_pool_disk_selection_respects_identity_precedence_and_unique_facts(string reference, bool accepted)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        site["active"] = new JsonArray();
        Set(site, "desired/0/topology/data/0/disk_identifiers/0", reference);

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(accepted ? 0 : 2);
        if (accepted)
        {
            var pool = JsonNode.Parse(result.Output)!["pools"]![0]!.AsObject();
            pool.ContainsKey("import_guid").ShouldBeFalse();
            var member = pool["topology"]!["data"]![0]!["disk_identifiers"]![0]!;
            member["identifier"]!.GetValue<string>().ShouldBe("bay-a");
        }
        else
        {
            result.Output.ShouldBe(string.Empty);
            result.Error.ShouldContain("disk", StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(17, true)]
    [InlineData(25, false)]
    public async Task Resolves_a_named_import_candidate_only_when_its_declared_GUID_matches(int expected, bool accepted)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        site["active"] = new JsonArray();
        site["importable"] = JsonNode.Parse("""[{"name":"archive","guid":16},{"name":"archive","guid":"17"}]""");
        if (expected != 0)
        {
            site["desired"]![0]!["import_guid"] = expected;
        }

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(accepted ? 0 : 2);
        if (accepted)
        {
            var pool = JsonNode.Parse(result.Output)!["pools"]![0]!;
            pool["import_guid"]!.GetValue<string>().ShouldBe("17");
        }
        else
        {
            result.Output.ShouldBe(string.Empty);
        }
    }

    [Theory]
    [InlineData("device alias", "device")]
    [InlineData("pool alias", "pool")]
    [InlineData("shared disk", "disk")]
    public async Task Refuses_ambiguous_inventory_across_the_complete_snapshot(string observation, string diagnostic)
    {
        // Arrange
        var site = JsonNode.Parse(Snapshot)!.AsObject();
        switch (observation)
        {
            case "device alias":
                var disks = site["disks"]!.AsArray();
                disks.Add(JsonNode.Parse("""{"devname":"spare-a","identifier":"extra-a"}"""));
                disks.Add(JsonNode.Parse("""{"name":"spare-a","identifier":"extra-b"}"""));
                break;
            case "pool alias":
                var active = site["active"]!.AsArray();
                active.Add(JsonNode.Parse("""{"name":"other","guid":21}"""));
                active.Add(JsonNode.Parse("""{"name":"other","guid":22}"""));
                break;
            default:
                var desired = site["desired"]!.AsArray();
                var second = desired[0]!.DeepClone();
                second["name"] = "other";
                desired.Add(second);
                break;
        }

        // Act
        var result = await Resolve(site);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldContain(diagnostic, StringComparison.OrdinalIgnoreCase);
    }
}
