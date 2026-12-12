using System.Text.Json;
using System.Xml.Linq;
using SharedKernel.Testing.Packaging;
using static SharedKernel.RepoConfig.Tool.Tests.Component.NewTestOperations;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Exercises the optional repository-local source in the native NuGet configuration seed.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class LocalNuGetFeedCommandTests
{
    [Fact]
    public async Task Scaffold_and_drift_round_trip_a_mapped_feed_and_the_sdk_restores_an_uncached_package()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var cache = new TemporaryRepoConfigWorkspace();
        const string relativeFeed = ".tmp/fixture & feed";
        const string id = "Fixture.Local.Sample";
        string[] selection = ["--feature", "nuget-config", "--nuget-local-feed", relativeFeed,
            "--nuget-local-package", "Fixture.Local.*", "--nuget-local-package", "Other.Exact", "--nuget-local-package", "Standalone*"];
        string[] create = ["--language", "dotnet", "--feature", "readme", .. selection];

        // Act
        var preview = await Run(repo, create);
        var empty = !Directory.EnumerateFileSystemEntries(repo.RootPath).Any();
        var applied = await Run(repo, [.. create, "--force"]);

        // Assert
        preview.ExitCode.ShouldBe(0, preview.Error);
        empty.ShouldBeTrue();
        applied.ExitCode.ShouldBe(0, applied.Error);
        var config = XDocument.Parse(repo.ReadFile("NuGet.Config")).Root!;
        var local = config.Element("packageSources")!.Elements("add").ShouldHaveSingleItem(entry => (string?)entry.Attribute("value") == relativeFeed);
        var mapping = config.Element("packageSourceMapping")!.Elements("packageSource").ShouldHaveSingleItem(entry =>
            (string?)entry.Attribute("key") == (string?)local.Attribute("key"));
        mapping.Elements("package").Select(entry => (string?)entry.Attribute("pattern")).ShouldBe(["Fixture.Local.*", "Other.Exact", "Standalone*"]);
        config.Element("auditSources")!.Elements("add").Select(entry => (string?)entry.Attribute("key")).ShouldBe(["nuget.org"]);
        var drift = await SeedDrift(repo, "--feature", "nuget-config", "--nuget-local-feed", "./" + relativeFeed,
            "--nuget-local-package", "Standalone*", "--nuget-local-package", "Other.Exact", "--nuget-local-package", "Fixture.Local.*",
            "--nuget-local-package", "Other.Exact");
        drift.ExitCode.ShouldBe(0, drift.Error);
        var other = await SeedDrift(repo, "--feature", "nuget-config");
        other.Output.ShouldBe("different: NuGet.Config" + Environment.NewLine);
        other.ExitCode.ShouldBe(1);

        var feed = Path.GetFullPath(relativeFeed, repo.RootPath);
        _ = NuGetPackageBuilder.WritePackage(feed, id, "1.0.0");
        repo.WriteFile("Consumer.csproj", $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="{{id}}" Version="[1.0.0]" /></ItemGroup>
            </Project>
            """);
        Directory.EnumerateFileSystemEntries(cache.RootPath).ShouldBeEmpty();
        var restore = await TestProcess.Run("dotnet", repo.RootPath,
            ["restore", "Consumer.csproj", "--packages", cache.RootPath, "--configfile", "NuGet.Config", "--disable-build-servers", "-p:NuGetAudit=false"],
            TestContext.Current.CancellationToken);
        restore.ExitCode.ShouldBe(0, restore.StandardOutput + restore.StandardError);
        using var metadata = JsonDocument.Parse(cache.ReadFile("fixture.local.sample/1.0.0/.nupkg.metadata"));
        metadata.RootElement.GetProperty("source").GetString().ShouldBe(feed);
    }

    [Fact]
    public async Task Public_drift_API_accepts_the_standard_configuration_without_any_policy_sources()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        using var output = new InvariantStringWriter();
        var creation = await Run(repo, "--language", "dotnet", "--feature", "readme", "--feature", "nuget-config", "--force");

        // Act
        var status = await RepositorySeedDrift.RunWithSources(repo.RootPath, null, null, ["nuget-config"], null, output, TestContext.Current.CancellationToken);

        // Assert
        creation.ExitCode.ShouldBe(0, creation.Error);
        status.ShouldBe(0);
        output.ToString().ShouldBe("current: NuGet.Config" + Environment.NewLine);
    }

    [Fact]
    public async Task Both_commands_require_nuget_config_when_feed_policy_is_supplied()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        string[] policy = ["--nuget-local-feed", "feed", "--nuget-local-package", "Fixture.*"];

        // Act
        var creation = await Run(repo, ["--feature", "readme", .. policy, "--force"]);
        var drift = await SeedDrift(repo, ["--feature", "agents", .. policy]);

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain("requires the nuget-config feature", StringComparison.Ordinal);
        drift.ExitCode.ShouldBe(1);
        drift.Error.ShouldContain("requires the nuget-config feature", StringComparison.Ordinal);
        Directory.EnumerateFileSystemEntries(repo.RootPath).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, "Fixture.*", "repository-relative")]
    [InlineData("feed", null, "package pattern")]
    [InlineData("../outside", "Fixture.*", "repository-relative")]
    [InlineData("/outside", "Fixture.*", "repository-relative")]
    [InlineData("https://packages.example.test/", "Fixture.*", "repository-relative")]
    [InlineData("%FEED%/foo", "Fixture.*", "repository-relative")]
    [InlineData("wild*card", "Fixture.*", "repository-relative")]
    [InlineData("wild?card", "Fixture.*", "repository-relative")]
    [InlineData("bad<path", "Fixture.*", "repository-relative")]
    [InlineData("bad>path", "Fixture.*", "repository-relative")]
    [InlineData("bad\"path", "Fixture.*", "repository-relative")]
    [InlineData("bad|path", "Fixture.*", "repository-relative")]
    [InlineData("bad\tpath", "Fixture.*", "repository-relative")]
    [InlineData("feed", "*", "package pattern")]
    [InlineData("feed", "Fi*x", "package pattern")]
    [InlineData("feed", "Fi*x*", "package pattern")]
    [InlineData("feed", "A..B", "package pattern")]
    [InlineData("feed", "bad/id", "package pattern")]
    public async Task Invalid_policy_aborts_before_writing(string? feed, string? pattern, string reason)
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        List<string> selection = ["--feature", "nuget-config"];
        if (feed is not null)
        {
            selection.AddRange(["--nuget-local-feed", feed]);
        }

        if (pattern is not null)
        {
            selection.AddRange(["--nuget-local-package", pattern]);
        }

        // Act
        var creation = await Run(repo, ["--language", "dotnet", "--feature", "readme", .. selection, "--force"]);
        var drift = await SeedDrift(repo, [.. selection]);

        // Assert
        creation.ExitCode.ShouldBe(1);
        creation.Error.ShouldContain(reason, StringComparison.Ordinal);
        drift.ExitCode.ShouldBe(1);
        drift.Error.ShouldContain(reason, StringComparison.Ordinal);
        Directory.EnumerateFileSystemEntries(repo.RootPath).ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_and_apply_preserve_an_existing_source_configuration()
    {
        // Arrange
        using var repo = new TemporaryRepoConfigWorkspace();
        repo.WriteFile("NuGet.Config", "owner configuration");
        string[] options = ["--language", "dotnet", "--feature", "readme", "--feature", "nuget-config",
            "--nuget-local-feed", ".tmp/feed", "--nuget-local-package", "Fixture.*"];

        // Act
        var preview = await Run(repo, options);
        var applied = await Run(repo, [.. options, "--force"]);

        // Assert
        preview.Error.ShouldContain("conflict: NuGet.Config", StringComparison.Ordinal);
        applied.Error.ShouldContain("conflict: NuGet.Config", StringComparison.Ordinal);
        preview.ExitCode.ShouldBe(1);
        applied.ExitCode.ShouldBe(1);
        repo.ReadFile("NuGet.Config").ShouldBe("owner configuration");
        repo.FileExists("README.md").ShouldBeFalse();
    }
}
