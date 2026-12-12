using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the owner-supplied native tool manifest accepted by both scaffold commands.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class DotnetToolManifestCommandTests
{
    [Theory]
    [InlineData("[]", "version 1")]
    [InlineData("""{"isRoot":true,"tools":{}}""", "version 1")]
    [InlineData("""{"version":"1","isRoot":true,"tools":{}}""", "version 1")]
    [InlineData("""{"version":1.5,"isRoot":true,"tools":{}}""", "version 1")]
    [InlineData("""{"version":2,"isRoot":true}""", "version 1")]
    [InlineData("""{"version":1,"tools":{}}""", "isRoot")]
    [InlineData("""{"version":1,"isRoot":"true","tools":{}}""", "isRoot")]
    [InlineData("""{"version":1,"isRoot":true}""", "at least one pinned tool")]
    [InlineData("""{"version":1,"isRoot":true,"tools":[]}""", "at least one pinned tool")]
    [InlineData("""{"version":1,"isRoot":false,"tools":{}}""", "at least one pinned tool")]
    [InlineData("""{"version":1,"version":1,"isRoot":true,"tools":{}}""", "unique properties")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"A":{"version":"1.0","commands":["a"]},"a":{}}}""", "unique NuGet package ID")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"bad..id":{}}}""", "NuGet package ID")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"bad/id":{}}}""", "NuGet package ID")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":null}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":1}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.*","commands":["a"]}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"[1,2)","commands":["a"]}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0-wrong.02","commands":["a"]}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0.0+","commands":["a"]}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0.0a","commands":["a"]}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.2.3.4.5"}}}""", "exact NuGet version")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","rollForward":0}}}""", "rollForward")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","commands":[]}}}""", "at least one command")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0"}}}""", "at least one command")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","commands":"a"}}}""", "at least one command")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","commands":[1]}}}""", "unique portable command")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","commands":[""]}}}""", "unique portable command")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","commands":[".."]}}}""", "unique portable command")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","commands":["a","A"]}}}""", "unique portable command")]
    [InlineData("""{"version":1,"isRoot":true,"tools":{"valid":{"version":"1.0","commands":["../a"]}}}""", "unique portable command")]
    public async Task Invalid_source_reports_the_field_and_leaves_the_target_untouched(string json, string reason)
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var policy = new TemporaryRepoConfigWorkspace();
        policy.WriteFile("tools.json", json);
        string[] selection = ["--feature", "tool-manifest", "--tool-manifest-source", Path.Combine(policy.RootPath, "tools.json")];

        // Act
        var creation = await Run(repo, ["--language", "dotnet", "--feature", "readme", .. selection, "--force"]);
        var drift = await SeedDrift(repo, selection);

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain(reason, StringComparison.Ordinal);
        drift.ExitCode.ShouldBe(1);
        drift.Error.ShouldContain(reason, StringComparison.Ordinal);
        Directory.EnumerateFileSystemEntries(repo.RootPath).ShouldBeEmpty();
    }

    [Fact]
    public async Task Maximum_size_manifest_round_trips_and_an_oversized_source_is_refused()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var policy = new TemporaryRepoConfigWorkspace();
        const string sample = """{"version":1,"isRoot":true,"tools":{"owner":{"version":"1","commands":["owner"]}}}""";
        var source = Path.Combine(policy.RootPath, "tools.json");
        var manifest = sample.PadLeft(1024 * 1024);
        policy.WriteFile("tools.json", manifest);
        string[] selection = ["--feature", "tool-manifest", "--tool-manifest-source", source];

        // Act
        var creation = await Run(repo, ["--language", "dotnet", "--feature", "readme", .. selection, "--force"]);
        var current = await SeedDrift(repo, selection);
        policy.WriteFile("tools.json", manifest + " ");
        var oversized = await SeedDrift(repo, selection);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        current.ExitCode.ShouldBe(0, current.Error);
        oversized.ExitCode.ShouldBe(1);
        oversized.Error.ShouldContain("1 MiB", StringComparison.Ordinal);
        repo.ReadFile(".config/dotnet-tools.json").Length.ShouldBe(manifest.Length);
    }

    [Fact]
    public async Task Generic_owner_manifest_keeps_custom_commands_and_pins()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var policy = new TemporaryRepoConfigWorkspace();
        const string manifest = """{"version":1,"isRoot":false,"tools":{"other.tool":{"version":"1.2.3.4-pre.20+007","commands":["other","other++"]}}}""";
        policy.WriteFile("tools.json", manifest);

        // Act
        var creation = await Run(repo, "--language", "dotnet", "--feature", "readme", "--feature", "tool-manifest",
            "--tool-manifest-source", Path.Combine(policy.RootPath, "tools.json"), "--force");

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        repo.ReadFile(".config/dotnet-tools.json").ShouldBe(manifest);
        repo.FileExists("Directory.Packages.props").ShouldBeFalse();
    }
}
