using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.CodeFixes.MSBuild;

namespace SharedKernel.Testing.CodeFixRunner.Tests.Component;

/// <summary>Tests that <c>CodeFixRunEngine.Run</c> applies, skips and reports code fixes against temporary project files.</summary>
public sealed class CodeFixRunEngineTests : IDisposable
{
    private readonly TemporaryDirectory projectDirectory = new();

    [Fact]
    public async Task Cancellation_during_membership_evaluation_removes_the_staged_helper()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (projectPath, sourcePath) = await CodeFixRunnerTestProject.Write(projectDirectory.Path, CodeFixRunnerTestProject.HelperSourceFile, ct);
        using var workspace = new AdhocWorkspace();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var project = workspace.AddProject("Sample.Tests", LanguageNames.CSharp);
        var sourceId = DocumentId.CreateNewId(project.Id);
        var before = project.Solution.WithProjectFilePath(project.Id, projectPath)
            .AddDocument(sourceId, "SampleTests.cs", SourceText.From(CodeFixRunnerTestProject.HelperSourceFile), filePath: sourcePath);
        var helperId = DocumentId.CreateNewId(project.Id);
        var after = before.WithDocumentText(sourceId, SourceText.From("internal class Updated;"))
            .AddDocument(helperId, "SampleTestsHelpers.cs", SourceText.From("internal class Helper;"));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<OperationCanceledException>(async () => await CodeFixFileChanges.Apply(before, after, async (_, path, _, ct) =>
        {
            path.ShouldExistAsFile();
            await cancellation.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return null;
        }, cancellation.Token));
        var projectAfterCancellation = await File.ReadAllTextAsync(projectPath, ct);
        var sourceAfterCancellation = await File.ReadAllTextAsync(sourcePath, ct);

        // Assert
        exception.CancellationToken.ShouldBe(cancellation.Token);
        Path.Combine(projectDirectory.Path, "SampleTestsHelpers.cs").ShouldNotExistAsFile();
        projectAfterCancellation.ShouldBe(CodeFixRunnerTestProject.ProjectFile);
        sourceAfterCancellation.ShouldBe(CodeFixRunnerTestProject.HelperSourceFile);
    }

    [Fact]
    public async Task Run_applies_SKTEST006_code_fix_to_project_file()
    {
        // Arrange
        var projectPath = Path.Combine(projectDirectory.Path, "Sample.Tests.csproj");
        var sourcePath = Path.Combine(projectDirectory.Path, "SampleTests.cs");
        await File.WriteAllTextAsync(projectPath, CodeFixRunnerTestProject.ProjectFile, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(sourcePath, CodeFixRunnerTestProject.SourceFile, TestContext.Current.CancellationToken);

        var options = new CodeFixRunnerOptions(projectPath, "SKTEST006");
        using var error = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);
        var updatedSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(1);
        updatedSource.ShouldContain("using SharedKernel.Testing.Assertions;", StringComparison.Ordinal);
        updatedSource.ShouldContain("(true).ShouldBeTrue()", StringComparison.Ordinal);
        updatedSource.ShouldNotContain("Xunit.Assert.True", StringComparison.Ordinal);
        string.IsNullOrWhiteSpace(error.ToString()).ShouldBeTrue(error.ToString());
    }

    [Fact]
    public async Task Run_applies_SKTEST004_code_fix_to_project_file()
    {
        // Arrange
        var projectPath = Path.Combine(projectDirectory.Path, "Sample.Tests.csproj");
        var sourcePath = Path.Combine(projectDirectory.Path, "SampleTests.cs");
        var helperPath = Path.Combine(projectDirectory.Path, "SampleTestsHelpers.cs");
        await File.WriteAllTextAsync(projectPath, CodeFixRunnerTestProject.ProjectFile, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(sourcePath, CodeFixRunnerTestProject.HelperSourceFile, TestContext.Current.CancellationToken);

        var options = new CodeFixRunnerOptions(projectPath, "SKTEST004");
        using var error = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(1);
        var updatedSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);
        var helperSource = await File.ReadAllTextAsync(helperPath, TestContext.Current.CancellationToken);
        updatedSource.ShouldContain("SampleTestsHelpers.CreateTourId()", StringComparison.Ordinal);
        updatedSource.ShouldNotContain("private static int CreateTourId()", StringComparison.Ordinal);
        helperSource.ShouldContain("internal static class SampleTestsHelpers", StringComparison.Ordinal);
        helperSource.ShouldContain("internal static int CreateTourId()", StringComparison.Ordinal);
        string.IsNullOrWhiteSpace(error.ToString()).ShouldBeTrue(error.ToString());
    }

    [Fact]
    public async Task Run_returns_zero_when_project_has_no_matching_diagnostics()
    {
        // Arrange
        var projectPath = Path.Combine(projectDirectory.Path, "Sample.Tests.csproj");
        var sourcePath = Path.Combine(projectDirectory.Path, "SampleTests.cs");
        await File.WriteAllTextAsync(projectPath, CodeFixRunnerTestProject.ProjectFile, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(sourcePath, CodeFixRunnerTestProject.CleanSourceFile, TestContext.Current.CancellationToken);

        var options = new CodeFixRunnerOptions(projectPath, "SKTEST006");
        using var error = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);
        var updatedSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(0);
        updatedSource.ShouldContain("public void Execute()", StringComparison.Ordinal);
        string.IsNullOrWhiteSpace(error.ToString()).ShouldBeTrue(error.ToString());
    }

    [Fact]
    public async Task Run_reports_unsupported_diagnostics_once_after_applying_supported_fixes()
    {
        // Arrange
        var projectPath = Path.Combine(projectDirectory.Path, "Sample.Tests.csproj");
        var sourcePath = Path.Combine(projectDirectory.Path, "SampleTests.cs");
        await File.WriteAllTextAsync(projectPath, CodeFixRunnerTestProject.ProjectFile, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(sourcePath, CodeFixRunnerTestProject.SupportedAndUnsupportedSourceFile, TestContext.Current.CancellationToken);

        var options = new CodeFixRunnerOptions(projectPath, "SKTEST006");
        using var error = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(1);
        var messages = error.ToString();
        messages.ShouldContain("No code fix available", StringComparison.Ordinal);
        var actualValue = messages.Split("No code fix available", StringSplitOptions.None).Length - 1;
        actualValue.ShouldBe(1);
    }

    [Fact]
    public async Task Run_formats_final_solution_after_applying_multiple_code_fixes()
    {
        // Arrange
        var projectPath = Path.Combine(projectDirectory.Path, "Sample.Tests.csproj");
        var sourcePath = Path.Combine(projectDirectory.Path, "SampleTests.cs");
        await File.WriteAllTextAsync(projectPath, CodeFixRunnerTestProject.ProjectFile, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(sourcePath, CodeFixRunnerTestProject.MultipleSupportedSourceFile, TestContext.Current.CancellationToken);

        var options = new CodeFixRunnerOptions(projectPath, "SKTEST006");
        using var error = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);
        var updatedSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(2);
        updatedSource.ShouldContain("using SharedKernel.Testing.Assertions;", StringComparison.Ordinal);
        updatedSource.ShouldContain("(true).ShouldBeTrue();", StringComparison.Ordinal);
        updatedSource.ShouldNotContain("Xunit.Assert.True", StringComparison.Ordinal);
        updatedSource.ShouldNotContain("True(  true )", StringComparison.Ordinal);
        string.IsNullOrWhiteSpace(error.ToString()).ShouldBeTrue(error.ToString());
    }

    [Fact]
    public async Task Run_applies_SKTEST017_code_fix_when_editorconfig_enables_it()
    {
        // Arrange
        var (projectPath, sourcePath) = await CodeFixRunnerTestProject.Write(
            projectDirectory.Path,
            CodeFixRunnerTestProject.UserMessageOverloadSourceFile,
            TestContext.Current.CancellationToken);
        CodeFixRunnerTestProject.PinRepositorySdk(projectDirectory.Path);
        await File.WriteAllTextAsync(
            Path.Combine(projectDirectory.Path, ".editorconfig"),
            CodeFixRunnerTestProject.UserMessageOverloadEditorConfigFile,
            TestContext.Current.CancellationToken);
        var options = new CodeFixRunnerOptions(projectPath, "SKTEST017");
        using var error = new InvariantStringWriter();
        using var secondError = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);
        var updatedSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);
        var secondFixedCount = await CodeFixRunEngine.Run(options, secondError, TestContext.Current.CancellationToken);
        var secondSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(2);
        updatedSource.ShouldContain("public static void ShouldBePositive(this int actual, string userMessage) =>", StringComparison.Ordinal);
        updatedSource.ShouldContain("WithUserMessage(userMessage, () => actual.ShouldBePositive());", StringComparison.Ordinal);
        updatedSource.ShouldContain("public static int ShouldBeEven(this int actual, string userMessage) =>", StringComparison.Ordinal);
        updatedSource.ShouldContain("WithUserMessage(userMessage, () => actual.ShouldBeEven());", StringComparison.Ordinal);
        string.IsNullOrWhiteSpace(error.ToString()).ShouldBeTrue(error.ToString());
        secondFixedCount.ShouldBe(0);
        secondSource.ShouldBe(updatedSource);
        string.IsNullOrWhiteSpace(secondError.ToString()).ShouldBeTrue(secondError.ToString());
    }

    [Fact]
    public async Task Run_ignores_SKTEST017_that_the_project_turns_off()
    {
        // Arrange
        var (projectPath, sourcePath) = await CodeFixRunnerTestProject.Write(
            projectDirectory.Path,
            CodeFixRunnerTestProject.UserMessageOverloadSourceFile,
            TestContext.Current.CancellationToken);
        CodeFixRunnerTestProject.PinRepositorySdk(projectDirectory.Path);
        await File.WriteAllTextAsync(
            Path.Combine(projectDirectory.Path, ".editorconfig"),
            "root = true\n\n[*.cs]\ndotnet_diagnostic.SKTEST017.severity = none\n",
            TestContext.Current.CancellationToken);
        var options = new CodeFixRunnerOptions(projectPath, "SKTEST017");
        using var error = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);
        var updatedSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(0);
        updatedSource.ShouldBe(CodeFixRunnerTestProject.UserMessageOverloadSourceFile);
        string.IsNullOrWhiteSpace(error.ToString()).ShouldBeTrue(error.ToString());
    }

    [Fact]
    public async Task Run_reports_blocked_SKTEST017_without_fixing_it()
    {
        // Arrange
        var (projectPath, sourcePath) = await CodeFixRunnerTestProject.Write(
            projectDirectory.Path,
            CodeFixRunnerTestProject.BlockedUserMessageOverloadSourceFile,
            TestContext.Current.CancellationToken);
        CodeFixRunnerTestProject.PinRepositorySdk(projectDirectory.Path);
        await File.WriteAllTextAsync(
            Path.Combine(projectDirectory.Path, ".editorconfig"),
            CodeFixRunnerTestProject.UserMessageOverloadEditorConfigFile,
            TestContext.Current.CancellationToken);
        var options = new CodeFixRunnerOptions(projectPath, "SKTEST017");
        using var error = new InvariantStringWriter();

        // Act
        var fixedCount = await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken);
        var updatedSource = await File.ReadAllTextAsync(sourcePath, TestContext.Current.CancellationToken);

        // Assert
        fixedCount.ShouldBe(0);
        updatedSource.ShouldBe(CodeFixRunnerTestProject.BlockedUserMessageOverloadSourceFile);
        error.ToString().ShouldContain("No code fix available for SKTEST017", StringComparison.Ordinal);
        error.ToString().ShouldContain(
            "Assertion 'SampleAssertions.ShouldFail<T>(Action)' has no overload that takes 'string userMessage': "
            + "'SampleAssertions.ShouldFail<T>(Action, string?)' already uses that signature",
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Run_rejects_non_project_or_solution_path()
    {
        // Arrange
        var options = new CodeFixRunnerOptions(Path.Combine(projectDirectory.Path, "sample.txt"), "SKTEST006");
        using var error = new InvariantStringWriter();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<Task>)(async () => await CodeFixRunEngine.Run(options, error, TestContext.Current.CancellationToken)));

        // Assert
        exception.Message.ShouldContain("Expected a .csproj, .sln, or .slnx path.", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        projectDirectory.Dispose();
    }
}
