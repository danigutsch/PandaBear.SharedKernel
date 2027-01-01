using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests that an analyzer run hands additional files to the analyzer, with the governed-literal catalog as the file.</summary>
public sealed class AnalyzerRunAdditionalFilesTests
{
    private const string Source = "class Consumer { string Read() => \"registered\"; }";
    private const string Catalog = "registered|Production|Demo.Keys.Value";

    [Fact]
    public async Task An_additional_file_reaches_the_analyzer()
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation(Source, assemblyName: "Production");
        ImmutableArray<AdditionalText> additionalFiles = [new TestAdditionalText("GovernedLiterals.txt", Catalog)];

        // Act
        var diagnostics = await AnalyzerRun.GetDiagnostics(
            compilation,
            new StyleAnalyzer(),
            additionalFiles,
            optionsProvider: null,
            TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldReportOnce("SKSTYLE012");
    }

    [Fact]
    public async Task Analyzer_config_options_are_still_read_beside_additional_files()
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation(Source, assemblyName: "Production");
        ImmutableArray<AdditionalText> additionalFiles = [new TestAdditionalText("GovernedLiterals.txt", Catalog)];
        var options = new RecordingAnalyzerConfigOptionsProvider();

        // Act
        var diagnostics = await AnalyzerRun.GetDiagnostics(
            compilation,
            new StyleAnalyzer(),
            additionalFiles,
            options,
            TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldReportOnce("SKSTYLE012");
        options.WasRead.ShouldBeTrue("the run must pass the given options provider to the analyzer");
    }

    [Fact]
    public async Task A_default_array_runs_the_analyzer_without_additional_files()
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation(Source, assemblyName: "Production");

        // Act
        var diagnostics = await AnalyzerRun.GetDiagnostics(
            compilation,
            new StyleAnalyzer(),
            additionalFiles: default,
            optionsProvider: null,
            TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldNotReport("SKSTYLE012");
    }

    [Fact]
    public async Task A_missing_compilation_or_analyzer_is_rejected()
    {
        // Arrange
        var compilation = AnalyzerTestHarness.CreateCompilation(Source);
        Func<Task> withoutCompilation = async () => await AnalyzerRun.GetDiagnostics(null!, new StyleAnalyzer(), additionalFiles: [], optionsProvider: null, TestContext.Current.CancellationToken);
        Func<Task> withoutAnalyzer = async () => await AnalyzerRun.GetDiagnostics(compilation, null!, additionalFiles: [], optionsProvider: null, TestContext.Current.CancellationToken);

        // Act
        var missingCompilation = await withoutCompilation.ShouldThrow<ArgumentNullException>();
        var missingAnalyzer = await withoutAnalyzer.ShouldThrow<ArgumentNullException>();

        // Assert
        missingCompilation.ParamName.ShouldBe("compilation");
        missingAnalyzer.ParamName.ShouldBe("analyzer");
    }

    [Fact]
    public void An_in_memory_additional_file_keeps_its_path_and_text()
    {
        // Arrange
        var file = new TestAdditionalText("config/GovernedLiterals.txt", Catalog);

        // Act
        var text = file.GetText(TestContext.Current.CancellationToken).ToString();

        // Assert
        file.Path.ShouldBe("config/GovernedLiterals.txt");
        text.ShouldBe(Catalog);
    }

    [Fact]
    public void An_in_memory_additional_file_requires_a_path_and_content()
    {
        // Act
        var missingPath = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(() => new TestAdditionalText(null!, Catalog));
        var missingContent = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(() => new TestAdditionalText("GovernedLiterals.txt", null!));

        // Assert
        missingPath.ParamName.ShouldBe("path");
        missingContent.ParamName.ShouldBe("content");
    }
}
