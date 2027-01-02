namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the commands that extract one cluster and check the record of an extraction.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class ExtractionCommandTests
{
    [Fact]
    public async Task A_preview_lists_the_kept_directories_and_changes_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = await ExtractionRepository.Create(ct);

        // Act
        var result = await repository.RunCommand(["extract-cluster", "--cluster", "Apps", "--repository", "owner/source", "--path", "LICENSE", "--root", repository.RootPath], ct);

        // Assert
        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("would keep the following; --force rewrites the clone:", StringComparison.Ordinal);
        result.StandardOutput.ShouldEndWith(LinkTestRepository.Lines("  .config/code-metrics/allowances/tools/App/", "  LICENSE", "  tests/App.Tests/", "  tools/App/"), StringComparison.Ordinal);
        result.StandardError.ShouldBe(LinkTestRepository.Lines("tests/Host/ follows no project; name it with --path to keep it."));
        File.Exists(Path.Combine(repository.RootPath, "src", "Library", "Library.csproj")).ShouldBeTrue();
    }

    [UnixFact]
    public async Task The_mailmap_of_the_working_directory_reaches_the_filter()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = await ExtractionRepository.Create(ct);
        using var outside = new TemporaryDirectory();
        var mailmap = Path.Combine(outside.Path, "mailmap");
        var path = await FilterStandIn.Write(outside.Path, ct);

        // Act
        var result = await repository.RunCommand(
            ["extract-cluster", "--cluster", "Apps", "--repository", "owner/source", "--mailmap", "mailmap", "--root", repository.RootPath, "--force"],
            ct, outside.Path, new Dictionary<string, string?>(StringComparer.Ordinal) { ["PATH"] = path });

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("received --mailmap " + mailmap, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repository_without_a_record_fails_the_verification()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var repository = await ExtractionRepository.Create(ct);

        // Act
        var result = await repository.RunCommand(["verify-extraction", "--root", repository.RootPath], ct);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("provenance", StringComparison.Ordinal);
    }
}
