using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Domain.Analyzers.Tests.Unit;

/// <summary>Tests that the domain analyzer reports static classes that only create results (SKDOM004) only where intended.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DomainNamingCapability)]
public sealed class ErrorClassSuffixAnalyzerTests
{
    private const string ResultTypes = """
        namespace SharedKernel.Results
        {
            public readonly struct Result;

            public readonly struct Result<T>;
        }

        """;

    [Fact]
    public async Task Static_class_that_only_creates_results_reports_skdom004()
    {
        // Arrange
        const string source = ResultTypes + """
            namespace Demo.Orders
            {
                using SharedKernel.Results;

                public static class OrderFailures
                {
                    public static Result NotFound() => default;

                    public static Result<int> Invalid(string reason) => default;

                    public static Result<T> Rejected<T>() => default;
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        var sourceText = await diagnostic.Location.SourceTree.ShouldNotBeNull().GetTextAsync(TestContext.Current.CancellationToken);
        diagnostic.Id.ShouldBe(DomainDiagnosticIds.ErrorClassSuffix);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe("Static class 'OrderFailures' only creates results and should end with 'Errors'");
        sourceText.ToString(diagnostic.Location.SourceSpan).ShouldBe("OrderFailures");
    }

    [Fact]
    public async Task Internal_static_class_that_only_creates_results_reports_skdom004()
    {
        // Arrange
        const string source = ResultTypes + """
            namespace Demo.Orders
            {
                using SharedKernel.Results;

                internal static class OrderFailures
                {
                    public static Result NotFound() => default;
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(DomainDiagnosticIds.ErrorClassSuffix);
    }

    [Fact]
    public async Task Only_public_ordinary_methods_decide_whether_a_static_class_is_an_error_class()
    {
        // Arrange
        const string source = ResultTypes + """
            namespace Demo.Orders
            {
                using SharedKernel.Results;

                public static class OrderFailures
                {
                    private static readonly Result Cached;

                    static OrderFailures()
                    {
                        Cached = default;
                    }

                    public static string Code => "order";

                    public static Result NotFound() => Cached;

                    internal static bool IsKnown(string code) => code == Code;

                    private static string Describe() => Code;
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe(DomainDiagnosticIds.ErrorClassSuffix);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain("'OrderFailures'", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static class OrderErrors { public static Result NotFound() => default; }")]
    [InlineData("public static class OrderRules { public static Result Check() => default; public static bool IsOpen() => true; }")]
    [InlineData("public static class OrderRules { public static bool IsOpen() => true; public static Result Check() => default; }")]
    [InlineData("public static class Empty { }")]
    [InlineData("public static class OrderCodes { public static string NotFound => \"order.not_found\"; internal static Result Missing() => default; }")]
    [InlineData("public static class OrderRules { public static bool IsOpen() => true; public static class Failures { public static Result NotFound() => default; } }")]
    [InlineData("public sealed class OrderRules { public static class Failures { public static Result NotFound() => default; } }")]
    [InlineData("public static class OrderBatches { public static Result[] None() => []; }")]
    [InlineData("public static class OrderLoads { public static System.Threading.Tasks.Task<Result> Load() => System.Threading.Tasks.Task.FromResult(default(Result)); }")]
    [InlineData("public static class OrderResultExtensions { public static Result Ensure(this Result result) => result; }")]
    [InlineData("public static class OrderResultExtensions { public static Result NotFound() => default; public static Result<T> Ensure<T>(this Result<T> result) => result; }")]
    [InlineData("public static class OrderResultExtensions { extension(Result result) { public Result Ensure() => result; } }")]
    [InlineData("public sealed class OrderFactory { public static Result Create() => default; }")]
    [InlineData("public abstract class OrderFactory { public static Result Create() => default; }")]
    public async Task Class_that_is_not_an_unsuffixed_error_catalog_is_not_reported(string declaration)
    {
        // Arrange
        var source = ResultTypes + $$"""
            namespace Demo.Orders
            {
                using SharedKernel.Results;

                {{declaration}}
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Result_like_types_outside_the_results_package_are_not_reported()
    {
        // Arrange
        const string source = """
            namespace Demo.Orders
            {
                public readonly struct Result;

                public readonly struct Result<T>;

                public static class OrderFailures
                {
                    public static Result NotFound() => default;

                    public static Result<int> Invalid() => default;
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Partial_error_class_reports_once_skdom004()
    {
        // Arrange
        const string source = ResultTypes + """
            namespace Demo.Orders
            {
                using SharedKernel.Results;

                public static partial class OrderFailures
                {
                    public static Result NotFound() => default;
                }

                public static partial class OrderFailures
                {
                    public static Result Closed() => default;
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(DomainDiagnosticIds.ErrorClassSuffix);
    }
}
