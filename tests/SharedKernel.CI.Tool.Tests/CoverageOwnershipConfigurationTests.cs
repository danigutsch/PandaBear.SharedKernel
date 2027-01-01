using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards that the repository's <c>coverage.ownership</c> entries name projects that exist.</summary>
[TestScope(TestScope.Architecture)]
public sealed class CoverageOwnershipConfigurationTests
{
    [Fact]
    public async Task Every_owner_entry_names_an_existing_test_project_and_tracked_production_sources()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        using var configuration = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, ".config", "sharedkernel-ci.json"), ct));
        var owners = configuration.RootElement.GetProperty("coverage").GetProperty("ownership").GetProperty("owners");

        var tracked = await TestGit.Run(root, ["ls-files", "-z", "--", "src", "tools"], ct);
        var sources = tracked.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(static path => path.EndsWith(".cs", StringComparison.Ordinal)).ToArray();

        // Act
        var stale = new List<string>();
        foreach (var owner in owners.EnumerateArray())
        {
            var tests = owner.GetProperty("tests").GetString()!;
            if (!File.Exists(Path.Combine(root, "tests", tests, tests + ".csproj")))
            {
                stale.Add(tests);
            }

            foreach (var pattern in owner.GetProperty("covers").EnumerateArray().Select(static cover => cover.GetString()!))
            {
                var directory = Path.GetDirectoryName(Path.Combine(root, pattern))!;
                var wholeProject = pattern.EndsWith("/*", StringComparison.Ordinal);
                var missingProject = wholeProject && !File.Exists(Path.Combine(directory, Path.GetFileName(directory) + ".csproj"));
                if (missingProject || !sources.Any(path => ProjectSelector.Match([pattern], path) is not null))
                {
                    stale.Add(tests + " covers " + pattern);
                }
            }
        }

        // Assert
        owners.GetArrayLength().ShouldBeGreaterThan(0);
        stale.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory.Yaml", "TechnitiumRecordFile")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory.Yaml", "TechnitiumRecordSchema")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory", "AuthoritativeDnsRecord")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory", "DnsAddressData")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory", "DnsRecordData")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory", "DnsServiceData")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory", "DnsTextData")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory", "PrimaryDnsZone")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.InfrastructureInventory", "SyncthingDeviceId")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.ServiceRecovery", "Ed25519RestoreKey")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.ServiceRecovery", "RestoredSyncthingConfig")]
    [InlineData("SharedKernel.Inventory.Tool.Tests.Component", "SharedKernel.ServiceRecovery", "SyncthingRestore")]
    [InlineData("SharedKernel.RepoConfig.Tool.Tests.Component", "SharedKernel.Repositories", "TargetFrameworkVerifier")]
    [InlineData("SharedKernel.RepoConfig.Tool.Tests.Component", "SharedKernel.Repositories.GitHub", "GitHubRoadmapIntake")]
    [InlineData("SharedKernel.RepoConfig.Tool.Tests.Component", "SharedKernel.DevContainers", "DevcontainerVerification")]
    [InlineData("SharedKernel.Secrets.Tool.Tests.Component", "SharedKernel.Secrets", "SopsFileReader")]
    [InlineData("SharedKernel.VaultManager.Tool.Tests.Component", "SharedKernel.Vault/Catalog", "CatalogBuilder")]
    public void Audited_component_ownership_applies_to_the_reviewed_source(string testProject, string directory, string source)
    {
        // Arrange
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        using var configuration = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".config", "sharedkernel-ci.json")));
        var owners = configuration.RootElement.GetProperty("coverage").GetProperty("ownership").GetProperty("owners");
        var owner = owners.EnumerateArray().Where(entry => entry.GetProperty("tests").GetString() == testProject).ShouldHaveSingleItem();
        var patterns = owner.GetProperty("covers").EnumerateArray().Select(static item => item.GetString()!).ToArray();
        var prefix = "src/SharedKernel/" + directory + "/" + source;

        // Act
        var reviewed = ProjectSelector.Match(patterns, prefix + ".cs");
        var addedFile = ProjectSelector.Match(patterns, prefix + ".New.cs");

        // Assert
        reviewed.ShouldNotBeNull();
        addedFile.ShouldBeNull("A new source must have its verified component assertions recorded before it can receive cross-project coverage.");
    }
}
