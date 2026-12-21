namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the <c>security baseline</c> command's document policy checks and the <c>security</c> option parser.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class SecurityBaselineCommandTests
{
    [Fact]
    public async Task Baseline_accepts_repository_document_contracts()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();
        repository.Workspace.WriteFile(".config/security-baseline.json", """{"version":1,"documents":[{"path":"docs/security.md","requiredText":["Controls"]}]}""");
        repository.Workspace.WriteFile("docs/security.md", "# Controls\nDocumented policy.");

        // Act
        var resultRun = await repository.Run("security", "baseline");

        // Assert
        resultRun.ShouldSucceedQuietly();
        resultRun.Output.ShouldContain("Security baseline is current.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"version\":2,\"documents\":[]}")]
    [InlineData("{\"version\":1,\"documents\":[]}")]
    [InlineData("{\"version\":1,\"documents\":[{\"path\":\"../outside.md\",\"requiredText\":[]}]}")]
    [InlineData("{\"version\":1,\"documents\":[{\"path\":\"docs/security.cs\",\"requiredText\":[]}]}")]
    public async Task Baseline_rejects_invalid_or_escaping_document_policy(string policy)
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();
        repository.Workspace.WriteFile(".config/security-baseline.json", policy);

        // Act
        var resultRun = await repository.Run("security", "baseline");

        // Assert
        resultRun.ShouldFail(2, "security:");
    }

    [Fact]
    public async Task Baseline_reports_missing_documents_without_printing_document_contents()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();
        repository.Workspace.WriteFile(".config/security-baseline.json", """{"version":1,"documents":[{"path":"docs/security.md","requiredText":[]}]}""");

        // Act
        var resultRun = await repository.Run("security", "baseline");

        // Assert
        resultRun.ShouldFail(1, "docs/security.md");
    }

    [Fact]
    public async Task Baseline_reports_missing_required_text()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();
        repository.Workspace.WriteFile(".config/security-baseline.json", """{"version":1,"documents":[{"path":"docs/security.md","requiredText":["#815"]}]}""");
        repository.Workspace.WriteFile("docs/security.md", "# Policy\nprivate-document-value");

        // Act
        var resultRun = await repository.Run("security", "baseline");

        // Assert
        resultRun.ShouldFail(1, "required text");
        resultRun.Error.ShouldNotContain("private-document-value", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Baseline_rejects_symbolic_links_outside_the_repository()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();
        using var outside = new TemporaryRepoConfigWorkspace();
        repository.Workspace.WriteFile(".config/security-baseline.json", """{"version":1,"documents":[{"path":"docs/security.md","requiredText":[]}]}""");
        outside.WriteFile("security.md", "outside-private-value");
        Directory.CreateSymbolicLink(Path.Combine(repository.RootPath, "docs"), outside.RootPath);

        // Act
        var resultRun = await repository.Run("security", "baseline");

        // Assert
        resultRun.ExitCode.ShouldBe(2);
        resultRun.Error.ShouldNotContain("outside-private-value", StringComparison.Ordinal);
    }
    [Theory]
    [InlineData("scan")]
    [InlineData("scan", "--output")]
    [InlineData("scan", "--output", " ")]
    [InlineData("scan", "--output", "one", "--output", "two")]
    [InlineData("baseline", "--output", "reports")]
    [InlineData("baseline", "--unknown")]
    public async Task Parser_rejects_invalid_security_command_options(params string[] arguments)
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile(".config/security-baseline.json", """{"version":1,"documents":[{"path":"docs/security.md","requiredText":[]}]}""");
        workspace.WriteFile("docs/security.md", "Policy");
        using var commandLine = CommandLineScenario.In(workspace.RootPath);

        // Act
        var run = await commandLine.Run(["security", .. arguments]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldNotBe(string.Empty);
        run.Output.ShouldNotContain("Security baseline is current.", StringComparison.Ordinal);
        workspace.FileExists("reports/gitleaks.sarif").ShouldBeFalse();
    }
}
