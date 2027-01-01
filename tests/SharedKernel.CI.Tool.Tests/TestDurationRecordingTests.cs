namespace SharedKernel.CI.Tool.Tests;

/// <summary>Covers <c>record-test-durations</c>, which writes the test seconds that <c>slices[].shardSeconds</c> packs.</summary>
[TestScope(TestScope.Component)]
public sealed class TestDurationRecordingTests : IDisposable
{
    private const string Durations = ".config/test-durations.json";

    private readonly RepositoryTestScope scope = new();

    /// <inheritdoc />
    public void Dispose() => scope.Dispose();

    [Fact]
    public async Task The_passed_test_projects_of_the_logs_are_recorded_in_whole_seconds_beside_the_entries_of_other_existing_projects()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        scope.AddTestProject("tests/Other.Tests/Other.Tests.csproj");
        scope.WriteFile(Durations, """{ "tests/Other.Tests/Other.Tests.csproj": 7, "tests/Removed.Tests/Removed.Tests.csproj": 9 }""");
        scope.WriteFile(
            "evidence/validation-library-1-evidence/test.log",
            "\u001b[m/home/runner/work/Repo/Repo/tests/Core.Tests/bin/Release/net11.0/Core.Tests.dll (net11.0|x64) \u001b[32mpassed\u001b[m [\u001b[32m+32\u001b[m/\u001b[31mx0\u001b[m/\u001b[33m?0\u001b[m] \u001b[90m(1m 2s 311ms)\u001b[m\n"
                + "/home/runner/work/Repo/Repo/tests/Failed.Tests/bin/Release/net11.0/Failed.Tests.dll (net11.0|x64) failed [+1/x1/?0] (5s)\n"
                + "/home/runner/work/Repo/Repo/tests/Elsewhere.Tests/bin/Release/net11.0/Elsewhere.Tests.dll (net11.0|x64) passed [+1/x0/?0] (5s)\n");
        scope.AddTestProject("tests/Failed.Tests/Failed.Tests.csproj");

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["record-test-durations", "--evidence", "evidence"], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("Recorded 1 of 2 test projects in .config/test-durations.json.\n");
        var written = await File.ReadAllTextAsync(Path.Combine(scope.Root, Durations), ct);
        written.ShouldBe(
            "{\n  \"tests/Core.Tests/Core.Tests.csproj\": 63,\n  \"tests/Other.Tests/Other.Tests.csproj\": 7\n}\n",
            "A passed project is rounded up to whole seconds; a failed project, a project of another checkout and a removed project are left out.");
    }

    [Fact]
    public async Task The_log_of_a_slice_with_a_runner_does_not_replace_the_seconds_that_size_the_shards_of_the_other_runner()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        scope.Configure("""
            [
              { "name": "library", "projects": [] },
              { "name": "windows", "runner": "windows-latest", "projects": ["tests/Core.Tests/Core.Tests.csproj"] }
            ]
            """);
        scope.WriteFile("evidence/windows/validation-library-evidence/test.log", "/home/runner/work/Repo/Repo/tests/Core.Tests/bin/Release/net11.0/Core.Tests.dll (net11.0|x64) passed [+1/x0/?0] (5s)\n");
        scope.WriteFile("evidence/validation-windows-evidence/test.log", "D:\\a\\Repo\\Repo\\tests\\Core.Tests\\bin\\Release\\net11.0\\Core.Tests.dll (net11.0|x64) passed [+1/x0/?0] (40s)\n");

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["record-test-durations", "--evidence", "evidence"], new ProcessLog().Run, ct);

        // Assert
        result.ShouldSucceed();
        var written = await File.ReadAllTextAsync(Path.Combine(scope.Root, Durations), ct);
        written.ShouldBe("{\n  \"tests/Core.Tests/Core.Tests.csproj\": 5\n}\n");
    }

    [Fact]
    public async Task Evidence_without_a_passed_test_project_of_the_checkout_fails_and_leaves_the_file()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        scope.WriteFile(Durations, "{}\n");
        scope.WriteFile("evidence/test.log", "Test run summary: Passed!\n");

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["record-test-durations", "--evidence", "evidence"], new ProcessLog().Run, ct);

        // Assert
        result.ShouldFail(2, "names a passed test project of this checkout.");
        var kept = await File.ReadAllTextAsync(Path.Combine(scope.Root, Durations), ct);
        kept.ShouldBe("{}\n", "A wrong evidence directory must not empty the measurements.");
    }

    [Fact]
    public async Task A_malformed_durations_file_fails_the_selection_that_shards_by_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        scope.AddTestProject("tests/Other.Tests/Other.Tests.csproj");
        scope.WriteFile(Durations, """{ "tests/Core.Tests/Core.Tests.csproj": 0 }""");
        scope.Configure("""[{ "name": "library", "projects": [], "shardSeconds": 2 }]""");

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ["select", "--github-output", Path.Combine(scope.Root, "github-output.txt")], new ProcessLog().Run, ct);

        // Assert
        result.ShouldFail(2, ".config/test-durations.json must be a JSON object that maps each test project to a positive whole number of seconds.");
    }
}
