using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests.Conventions;

/// <summary>
/// Guards the part of the lock file policy that only this repository sets. <c>release verify-lock-coverage</c> enforces the rest in the
/// repository quality job: unique and sorted exemptions, a lock file for every other project, the packages that exempt projects resolve,
/// and retained <c>src</c> libraries that each lock a package no other lock file covers.
/// </summary>
[TestScope(TestScope.Architecture)]
public static class LockFilePolicyConventionTests
{
    [Fact]
    public static void Only_packable_libraries_under_src_are_lock_exempt()
    {
        // Arrange
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(PackagingConventionTestFiles.GetRepositoryRoot(), ".config", "sharedkernel-repo.json")));
        var exempt = document.RootElement.GetProperty("lockExemptProjects").EnumerateArray().Select(project => project.GetString()!).ToArray();

        // Act
        var outsideSource = exempt.Where(project => !project.StartsWith("src/", StringComparison.Ordinal)).ToArray();

        // Assert
        exempt.ShouldNotBeEmpty();
        string.Join(", ", outsideSource).ShouldBe(string.Empty, "Tests, tools, benchmarks and samples keep their lock file; only libraries under src may be lock-exempt.");
    }
}
