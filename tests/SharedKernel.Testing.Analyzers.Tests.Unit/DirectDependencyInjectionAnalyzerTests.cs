using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using static SharedKernel.Testing.Analyzers.Tests.Unit.DirectDependencyInjectionTestSource;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests direct dependency injection diagnostics and the opt-in test boundary.</summary>
public sealed class DirectDependencyInjectionAnalyzerTests
{
    [Theory]
    [InlineData("[Fact] public void Uses_services() => _ = new ServiceCollection();", "new ServiceCollection()", "ServiceCollection")]
    [InlineData("[TestCase] public void Uses_services() => _ = new Collection();", "new Collection()", "ServiceCollection")]
    [InlineData("[global::Xunit.Theory] public void Uses_services() { ServiceCollection collection = new(); }", "new()", "ServiceCollection")]
    [InlineData("[Fact] public void Uses_services() => services.BuildServiceProvider();", "services.BuildServiceProvider()", "BuildServiceProvider")]
    [InlineData("[Fact] public void Uses_services() => ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);",
        "ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services)", "BuildServiceProvider")]
    [InlineData("[Fact] public void Uses_services() => scopeFactory.CreateScope();", "scopeFactory.CreateScope()", "CreateScope")]
    [InlineData("[Fact] public void Uses_services() => scopeFactory.CreateAsyncScope();", "scopeFactory.CreateAsyncScope()", "CreateAsyncScope")]
    [InlineData("[Fact] public void Uses_services() => provider.CreateScope();", "provider.CreateScope()", "CreateScope")]
    [InlineData("[Fact] public void Uses_services() => provider.CreateAsyncScope();", "provider.CreateAsyncScope()", "CreateAsyncScope")]
    [InlineData("[Fact] public void Uses_services() => Assert.Throws<InvalidOperationException>(() => provider.CreateScope());",
        "provider.CreateScope()", "CreateScope")]
    [InlineData("[Fact] public void Uses_services() { void Open_scope() => provider.CreateScope(); Open_scope(); }",
        "provider.CreateScope()", "CreateScope")]
    public async Task Direct_dependency_injection_calls_in_xUnit_methods_report_the_bound_operation(string member, string location, string operation)
    {
        // Arrange
        var compilation = Compile(member);
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        var errors = compilation.GetDiagnostics(cancellationToken).Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var diagnostics = await compilation.WithAnalyzers([new TestingAnalyzer()]).GetAnalyzerDiagnosticsAsync(cancellationToken);

        // Assert
        errors.ShouldBeEmpty();
        var diagnostic = diagnostics.ShouldReportOnce(DiagnosticId);
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain(operation, StringComparison.Ordinal);
        var text = await diagnostic.Location.SourceTree.ShouldNotBeNull().GetTextAsync(cancellationToken);
        text.ToString(diagnostic.Location.SourceSpan).ShouldBe(location);
    }

    [Theory]
    [InlineData("provider.GetService(typeof(string))")]
    [InlineData("concreteProvider.GetService(typeof(string))")]
    [InlineData("provider.GetRequiredService<string>()")]
    [InlineData("provider.GetServices<string>()")]
    [InlineData("keyedProvider.GetKeyedService(typeof(string), null)")]
    public async Task Reading_a_service_is_allowed(string expression)
    {
        // Arrange
        var compilation = Compile($"[Fact] public void Uses_services() => _ = {expression};");

        // Act
        var diagnostics = await compilation.WithAnalyzers([new TestingAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldNotReport(DiagnosticId);
    }

    [Theory]
    [InlineData(ReportDiagnostic.Suppress, "TestSource.cs")]
    [InlineData(ReportDiagnostic.Warn, "TestSource.g.cs")]
    public async Task Direct_access_rule_respects_suppression_and_generated_code(ReportDiagnostic severity, string path)
    {
        // Arrange
        var compilation = Compile("[Fact] public void Uses_services() => services.BuildServiceProvider();", severity, path);
        var analyzer = new TestingAnalyzer();

        // Act
        var diagnostics = await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        var descriptor = analyzer.SupportedDiagnostics.FirstOrDefault(static descriptor => descriptor.Id == DiagnosticId);

        // Assert
        diagnostics.ShouldNotReport(DiagnosticId);
        descriptor.ShouldNotBeNull().IsEnabledByDefault.ShouldBeTrue();
        descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Warning);
        descriptor.Category.ShouldBe("Testing");
        descriptor.HelpLinkUri.ShouldEndWith("#sktest023", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fixture_operations_and_similarly_named_unrelated_members_are_allowed()
    {
        // Arrange
        var compilation = Compile("""
            public Tests()
            {
                var collection = new Collection();
                _ = collection.BuildServiceProvider();
            }

            public object From_fixture() => provider.GetRequiredService<string>();

            [FixtureFact]
            public void Outside_xUnit() => provider.CreateScope();

            [Fact]
            public void Uses_fixture()
            {
                // new Collection().BuildServiceProvider()
                var text = "provider.GetRequiredService<string>()";
                var item = From_fixture();
                var unrelated = new ServiceCollection();
                unrelated.BuildServiceProvider();
                unrelated.CreateScope();
                unrelated.CreateAsyncScope();
                unrelated.GetService(typeof(string));
                unrelated.GetRequiredService<string>();
            }

            private sealed class FixtureFactAttribute : Attribute;

            private sealed class ServiceCollection
            {
                public void BuildServiceProvider() { }
                public void CreateScope() { }
                public void CreateAsyncScope() { }
                public void GetService(Type type) { }
                public void GetRequiredService<T>() { }
            }
            """);
        var cancellationToken = TestContext.Current.CancellationToken;

        // Act
        var errors = compilation.GetDiagnostics(cancellationToken).Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var diagnostics = await compilation.WithAnalyzers([new TestingAnalyzer()]).GetAnalyzerDiagnosticsAsync(cancellationToken);

        // Assert
        errors.ShouldBeEmpty();
        diagnostics.ShouldNotReport(DiagnosticId);
    }

    [Theory]
    [InlineData("new ServiceCollection().AddTours().BuildServiceProvider()")]
    [InlineData("provider.GetRequiredService<ITourBuilder>().WithPrices()")]
    [InlineData("new ServiceCollection().BuildServiceProvider().StartTours()")]
    public async Task A_test_of_a_library_method_on_the_container_or_its_builder_may_use_the_container(string expression)
    {
        // Arrange
        var compilation = CompileWithTourLibrary($"[Fact] public void Uses_services() => _ = {expression};");

        // Act
        var diagnostics = await compilation.WithAnalyzers([new TestingAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldNotReport(DiagnosticId);
    }

    [Theory]
    [InlineData("new ServiceCollection().AddOwnTours()")]
    [InlineData("new ServiceCollection().AddSingleton(\"tours\")")]
    [InlineData("\"tours\".Describe(new ServiceCollection())")]
    public async Task Registration_methods_of_the_test_project_or_microsoft_do_not_make_the_container_the_subject(string expression)
    {
        // Arrange
        var compilation = CompileWithTourLibrary($"[Fact] public void Uses_services() => _ = {expression};");

        // Act
        var diagnostics = await compilation.WithAnalyzers([new TestingAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        // Assert
        diagnostics.ShouldReportOnce(DiagnosticId);
    }
}
