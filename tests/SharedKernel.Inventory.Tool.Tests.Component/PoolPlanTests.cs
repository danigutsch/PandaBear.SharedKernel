using System.Text.Json.Nodes;
using static SharedKernel.Inventory.Tool.Tests.Component.PoolPlanRunner;
using static SharedKernel.Inventory.Tool.Tests.Component.PoolPlanSites;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a pool is created only on blank disks and only when no pool of its identity exists, and that anything doubtful is refused.</summary>
public sealed class PoolPlanTests
{
    [Fact]
    public async Task A_missing_pool_on_blank_disks_is_created_with_the_exact_topology()
    {
        // Act
        var result = await Run(Create());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceedQuietly();
        result.Output.ShouldBe("""{"version":1,"pool":"archive","action":"create","reason":"no pool of this name exists and every declared disk is blank","topology":{"data":[{"type":"mirror","disks":[{"id":"bay-a","device":"sda","serial":"serial-a"},{"id":"bay-b","device":"sdb","serial":"serial-b"}]}],"cache":[],"log":[],"special":[],"dedup":[]}}""" + "\n");
    }

    [Fact]
    public async Task Every_allocation_class_is_planned_in_a_fixed_order_with_the_declared_vdev_order()
    {
        // Arrange
        var site = Create();
        Apply(site, """pool/topology/data=[{"type":"raidz2","disks":[{"id":"bay-a","serial":"serial-a","model":"small","subsystem":"scsi","device":"/dev/sda"},{"id":"bay-b","serial":"serial-b"},{"id":"bay-c","serial":"serial-c"}]}]""");
        Apply(site, """disks/4={"id":"cache-1","device":"nvme0","serial":"serial-n","system":false,"pool":null}""");
        Apply(site, """pool/topology/dedup=[{"type":"stripe","disks":[{"id":"cache-1","serial":"serial-n"}]}]""");

        // Act
        var run = await Run(site);
        var plan = JsonNode.Parse(run.Output)!;

        // Assert
        run.ShouldNotLeakSecrets();
        plan["action"]!.GetValue<string>().ShouldBe("create");
        plan["topology"]!.AsObject().Select(pair => pair.Key).ToArray().ShouldBe(["data", "cache", "log", "special", "dedup"]);
        plan["topology"]!["data"]![0]!["type"]!.GetValue<string>().ShouldBe("raidz2");
        plan["topology"]!["dedup"]![0]!["disks"]![0]!["device"]!.GetValue<string>().ShouldBe("nvme0");
    }

    [Fact]
    public async Task A_deliberate_recreation_with_a_declared_identity_is_created_and_says_so()
    {
        // Arrange
        var site = Create();
        Apply(site, "pool/guid=18446744073709551614", "pool/recreate=true");

        // Act
        var run = await Run(site);
        var plan = JsonNode.Parse(run.Output)!;

        // Assert
        run.ShouldNotLeakSecrets();
        plan["action"]!.GetValue<string>().ShouldBe("create");
        plan["reason"]!.GetValue<string>().ShouldBe("the declared pool is gone and its recreation is declared");
        plan.AsObject().ContainsKey("guid").ShouldBeFalse();
    }

    [Fact]
    public async Task An_imported_pool_that_matches_needs_nothing_whatever_the_member_order_or_device_spelling()
    {
        // Act
        var result = await Run(Imported());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        var plan = JsonNode.Parse(result.Output)!;
        plan["action"]!.GetValue<string>().ShouldBe("none");
        plan["guid"]!.GetValue<string>().ShouldBe("18446744073709551614");
        plan["topology"]!["data"]![0]!["disks"]!.AsArray().Select(disk => (string?)disk!["id"]).ToArray().ShouldBe(["bay-a", "bay-b"]);
    }

    [Fact]
    public async Task An_imported_pool_without_a_declared_identity_and_with_blank_disk_labels_needs_nothing()
    {
        // Arrange
        var site = Imported();
        Apply(site, "pool/guid=", "disks/0/pool=null", "disks/1/pool=null");

        // Act, Assert
        var run = await Run(site);
        run.ShouldNotLeakSecrets();
        run.Output.ShouldContain("\"action\":\"none\"", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"9187\"")]
    [InlineData("9187")]
    public async Task An_exported_pool_with_the_declared_identity_and_disks_is_imported_by_its_GUID(string identity)
    {
        // Arrange
        var site = Exported();
        Apply(site, $"pool/guid={identity}");

        // Act
        var result = await Run(site);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldSucceed();
        var plan = JsonNode.Parse(result.Output)!;
        plan["action"]!.GetValue<string>().ShouldBe("import");
        plan["guid"]!.GetValue<string>().ShouldBe("9187");
        plan["reason"]!.GetValue<string>().ShouldBe("an exported pool with the declared name, GUID and disks exists");
    }

    [Fact]
    public async Task Another_exported_generation_of_the_same_name_does_not_stop_the_declared_one_from_being_imported()
    {
        // Arrange
        var site = Exported();
        Apply(site, """importable/1={"name":"archive","guid":"5","disks":["sdc"]}""");

        // Act, Assert
        var run = await Run(site);
        run.ShouldNotLeakSecrets();
        JsonNode.Parse(run.Output)!["guid"]!.GetValue<string>().ShouldBe("9187");
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Every_ambiguous_or_unsafe_observation_is_refused_with_a_clear_message_and_no_plan(string kind, string message, string[] edits)
    {
        // Arrange
        var site = Baseline(kind);
        Apply(site, edits);

        // Act
        var result = await Run(site);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeRefusedWithoutStandardOutput();
        result.Error.ShouldStartWith("Invalid pool plan input: ", StringComparison.Ordinal);
        result.Error.ShouldContain(message, StringComparison.Ordinal);
    }

    /// <summary>The refused observations.</summary>
    public static TheoryData<string, string, string[]> Refusals => PoolPlanRefusals.Cases();

    [Fact]
    public async Task The_same_observations_always_give_the_same_text()
    {
        // Act, Assert
        var firstRun = await Run(Imported());
        firstRun.ShouldNotLeakSecrets();
        var secondRun = await Run(Imported());
        secondRun.ShouldNotLeakSecrets();
        firstRun.Output.ShouldBe(secondRun.Output);
    }

    [Fact]
    public async Task Standard_input_is_read_like_a_file()
    {
        // Act
        var result = await RunStandardInput(Create().ToJsonString());

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("\"action\":\"create\"", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"version":1,""")]
    [InlineData("""{"version":1,"version":1}""")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task A_document_that_is_not_one_JSON_object_is_refused_without_a_plan(string text)
    {
        // Act
        var result = await RunText(text);

        // Assert
        result.ShouldBeRefusedWithoutStandardOutput();
        result.Error.ShouldStartWith("Invalid pool plan input: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_file_is_refused_without_naming_its_path()
    {
        // Act
        var result = await InventoryCommandHarness.Invoke("storage", "pools", "plan", "--input", Path.Join(Path.GetTempPath(), "absent-pool-plan.json"));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldBe("Invalid pool plan input: The file cannot be read.\n");
    }
}
