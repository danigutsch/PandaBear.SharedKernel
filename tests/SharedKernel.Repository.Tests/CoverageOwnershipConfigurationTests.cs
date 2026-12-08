using System.Text.Json;

namespace SharedKernel.Repository.Tests;

/// <summary>Guards that the repository's <c>coverage.ownership</c> entries name projects that exist.</summary>
public sealed class CoverageOwnershipConfigurationTests
{
    [Fact]
    public void Every_owner_entry_names_an_existing_test_project_and_existing_source_projects()
    {
        // Arrange
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        using var configuration = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".config", "sharedkernel-ci.json")));
        var owners = configuration.RootElement.GetProperty("coverage").GetProperty("ownership").GetProperty("owners");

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
                // Each pattern is a project directory followed by "/*".
                var directory = pattern.EndsWith("/*", StringComparison.Ordinal) ? pattern[..^2] : pattern;
                if (!File.Exists(Path.Combine(root, directory, Path.GetFileName(directory) + ".csproj")))
                {
                    stale.Add(tests + " covers " + pattern);
                }
            }
        }

        // Assert
        owners.GetArrayLength().ShouldBeGreaterThan(0);
        stale.ShouldBeEmpty();
    }
}
