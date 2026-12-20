using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks exact file and digest comparisons through the public recovery command.</summary>
public sealed class BundleReadbackCommandTests
{
    [Theory]
    [InlineData("alpha/seed", "first")]
    [InlineData("west/roots/custody", "second")]
    public async Task Verifies_a_native_root_and_relative_file_without_disclosing_member_names(string name, string content)
    {
        // Arrange
        using var site = new BundleReadbackFixture();
        site.Write(("./" + name, content));

        // Act
        var result = await site.Verify("{\"version\":1,\"files\":{" + System.Text.Json.JsonSerializer.Serialize(name) + ":null}}");

        // Assert
        result.ExitCode.ShouldBe(0);
        var output = result.Output + result.Error;
        output.ShouldNotContain(name, StringComparison.Ordinal);
        output.ShouldNotContain(content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Returns_sorted_per_member_verdicts_at_the_operators_request()
    {
        // Arrange
        using var site = new BundleReadbackFixture();
        site.Write(("zzz", "sensitive"), ("same", ""), ("different", "changed"));

        // Act
        var result = await site.Verify("""{"version":1,"files":{"absent":null,"same":null,"different":"0000000000000000000000000000000000000000000000000000000000000000"}}""", report: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        var rows = JsonNode.Parse(result.Output)!.AsArray();
        rows.Select(row => (string?)row!["name"]).ToArray().ShouldBe(["absent", "different", "same", "zzz"]);
        rows.Select(row => (string?)row!["verdict"]).ToArray().ShouldBe(["MISSING", "CHANGED", "ok", "UNEXPECTED"]);
        var output = result.Output + result.Error;
        output.ShouldNotContain("sensitive", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repeated_regular_member_is_an_ambiguous_mismatch()
    {
        // Arrange
        using var site = new BundleReadbackFixture();
        site.Write(("node", "first"), ("./node", "first"));

        // Act
        var result = await site.Verify("""{"version":1,"files":{"node":null}}""", report: true);

        // Assert
        result.ExitCode.ShouldBe(1);
        JsonNode.Parse(result.Output)!.AsArray().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{\"version\":1,\"files\":{\"node\":null,\"node\":null}}")]
    [InlineData("{\"version\":2,\"files\":{}}")]
    [InlineData("{\"version\":1,\"files\":{\"../node\":null}}")]
    [InlineData("{\"version\":1,\"files\":{\"node\":\"bad\"}}")]
    public async Task Refuses_unproven_manifest_without_a_member_report(string json)
    {
        // Arrange
        using var site = new BundleReadbackFixture();
        site.Write(("node", "payload"));

        // Act
        var result = await site.Verify(json, report: true);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBeEmpty();
        result.Error.ShouldNotContain("node", StringComparison.Ordinal);
    }
}
