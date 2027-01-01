namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests the shapes that the style rules accept in test and benchmark code, and the nearest shape that they still report.</summary>
public sealed class CodeKindTests
{
    private const string WholeRead = """
        public sealed class Importer
        {
            public string Read(string path) => File.ReadAllText(path);
        }
        """;

    [Fact]
    public async Task A_whole_read_is_reported_in_production_code_only()
    {
        // Act
        var production = await CodeKindScenario.Production(WholeRead, StyleDiagnosticIds.UnboundedWholeRead);
        var tests = await CodeKindScenario.Tests(WholeRead, StyleDiagnosticIds.UnboundedWholeRead);

        // Assert
        production.ShouldHaveSingleItem();
        tests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("internal", false, true)]
    [InlineData("internal", true, false)]
    [InlineData("public", true, true)]
    public async Task An_undocumented_exception_is_accepted_in_a_helper_that_only_tests_can_call(string accessibility, bool testCode, bool reported)
    {
        // Arrange
        var source = CodeKindScenario.Throwing(accessibility);

        // Act
        var diagnostics = testCode
            ? await CodeKindScenario.Tests(source, StyleDiagnosticIds.UndocumentedThrownException)
            : await CodeKindScenario.Production(source, StyleDiagnosticIds.UndocumentedThrownException);

        // Assert
        diagnostics.Length.ShouldBe(reported ? 1 : 0);
    }

    [Theory]
    [InlineData("internal", false)]
    [InlineData("public", true)]
    public async Task An_undocumented_exception_is_accepted_in_a_helper_that_only_benchmarks_can_call(string accessibility, bool reported)
    {
        // Arrange
        var source = CodeKindScenario.BenchmarkAttribute + CodeKindScenario.Throwing(accessibility);

        // Act
        var diagnostics = await CodeKindScenario.Production(source, StyleDiagnosticIds.UndocumentedThrownException);

        // Assert
        diagnostics.Length.ShouldBe(reported ? 1 : 0);
    }

    [Theory]
    [InlineData("[BenchmarkDotNet.Attributes.Benchmark]", false)]
    [InlineData("[System.Obsolete]", true)]
    public async Task A_benchmark_type_may_return_the_task_it_measures(string attribute, bool reported)
    {
        // Arrange
        var source = CodeKindScenario.BenchmarkAttribute + $$"""
            public class Work
            {
                {{attribute}}
                public Task Measure() => Helper();

                private static async Task Helper() => await Task.Yield();
            }
            """;

        // Act
        var diagnostics = await CodeKindScenario.Production(source, "SKSTYLE021");

        // Assert
        diagnostics.Length.ShouldBe(reported ? 1 : 0);
    }

    [Theory]
    [InlineData("public class Work { public void Run(CancellationToken ct, CancellationToken request) { } }", 0)]
    [InlineData("public class Work { public void Run(CancellationToken caller, CancellationToken request) { } }", 2)]
    [InlineData("public class Work { public void Run(string ct, CancellationToken request) { } }", 1)]
    [InlineData("public sealed record Call(string Name, CancellationToken CancellationToken);", 0)]
    [InlineData("public sealed class Call(string name, CancellationToken cancellationToken) { public string Name => name; public CancellationToken Token => cancellationToken; }", 1)]
    public async Task A_token_name_is_free_beside_ct_and_for_a_record_property(string source, int expected)
    {
        // Act
        var diagnostics = await CodeKindScenario.Production(source, StyleDiagnosticIds.CancellationTokenParameterName);

        // Assert
        diagnostics.Length.ShouldBe(expected);
    }
}
