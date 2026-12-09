using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests;

/// <summary>Tests for the integration event suffix rule (SKSTYLE022), which is off until a repository enables it.</summary>
public sealed class IntegrationEventSuffixAnalyzerTests
{
    [Theory]
    [InlineData("public sealed record OrderPlaced(int Id) : IIntegrationEvent;", "OrderPlaced")]
    [InlineData("public sealed class OrderPlacedEvent : IIntegrationEvent { }", "OrderPlacedEvent")]
    [InlineData("public readonly struct OrderPlaced : IIntegrationEvent { }", "OrderPlaced")]
    [InlineData("internal sealed class OrderPlaced : IIntegrationEvent { }", "OrderPlaced")]
    [InlineData("public interface IOrderMessage : IIntegrationEvent; public sealed class OrderPlaced : IOrderMessage { }", "OrderPlaced")]
    [InlineData("public abstract record OrderMessageIntegrationEvent : IIntegrationEvent; public sealed record OrderPlaced : OrderMessageIntegrationEvent;", "OrderPlaced")]
    public async Task Concrete_integration_event_without_suffix_reports_skstyle022(string declarations, string reportedName)
    {
        // Arrange
        var source = IntegrationEventSuffixScenario.Contract + $$"""
            namespace Demo
            {
                using SharedKernel.Messaging.IntegrationEvents;

                {{declarations}}
            }
            """;

        // Act
        var diagnostics = await IntegrationEventSuffixScenario.GetDiagnostics(IntegrationEventSuffixScenario.CreateCompilation(source));

        // Assert
        var diagnostic = diagnostics.ShouldHaveSingleItem();
        var sourceText = await diagnostic.Location.SourceTree.ShouldNotBeNull().GetTextAsync(TestContext.Current.CancellationToken);
        sourceText.ToString(diagnostic.Location.SourceSpan).ShouldBe(reportedName);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldBe($"Integration event type '{reportedName}' should end with 'IntegrationEvent'");
        diagnostic.Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("public sealed record OrderPlacedIntegrationEvent(int Id) : IIntegrationEvent;")]
    [InlineData("public abstract record OrderMessage : IIntegrationEvent;")]
    [InlineData("public interface IOrderMessage : IIntegrationEvent;")]
    [InlineData("public sealed class OrderPlacedHandler { }")]
    [InlineData("public sealed class IntegrationEventNotification<TIntegrationEvent> where TIntegrationEvent : IIntegrationEvent { }")]
    [InlineData("public sealed class OrderEvents { public sealed record Placed(int Id) : IIntegrationEvent; }")]
    public async Task Suffixed_abstract_nested_and_non_event_types_do_not_report_skstyle022(string declarations)
    {
        // Arrange
        var source = IntegrationEventSuffixScenario.Contract + $$"""
            namespace Demo
            {
                using SharedKernel.Messaging.IntegrationEvents;

                {{declarations}}
            }
            """;

        // Act
        var diagnostics = await IntegrationEventSuffixScenario.GetDiagnostics(IntegrationEventSuffixScenario.CreateCompilation(source));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Event_like_type_does_not_report_skstyle022_when_the_integration_event_contract_is_not_referenced()
    {
        // Arrange
        const string source = """
            namespace Demo
            {
                public interface IIntegrationEvent;

                public sealed class OrderPlaced : IIntegrationEvent { }
            }
            """;

        // Act
        var diagnostics = await IntegrationEventSuffixScenario.GetDiagnostics(IntegrationEventSuffixScenario.CreateCompilation(source));

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Integration_event_in_a_compilation_without_an_assembly_name_reports_skstyle022()
    {
        // Arrange
        const string source = IntegrationEventSuffixScenario.Contract + """
            namespace Demo
            {
                public sealed class OrderPlaced : SharedKernel.Messaging.IntegrationEvents.IIntegrationEvent { }
            }
            """;
        var compilation = IntegrationEventSuffixScenario.CreateCompilation(source).WithAssemblyName(null);

        // Act
        var diagnostics = await IntegrationEventSuffixScenario.GetDiagnostics(compilation);

        // Assert
        diagnostics.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Rule_is_off_until_a_repository_enables_skstyle022()
    {
        // Arrange
        const string source = IntegrationEventSuffixScenario.Contract + """
            namespace Demo
            {
                public sealed class OrderPlaced : SharedKernel.Messaging.IntegrationEvents.IIntegrationEvent { }
            }
            """;
        var rule = new StyleAnalyzer().SupportedDiagnostics
            .ShouldHaveSingleItem(static descriptor => descriptor.Id == StyleDiagnosticIds.IntegrationEventSuffix);

        // Act
        var diagnostics = await IntegrationEventSuffixScenario.GetDiagnostics(IntegrationEventSuffixScenario.CreateCompilation(source, ReportDiagnostic.Default));

        // Assert
        rule.IsEnabledByDefault.ShouldBeFalse();
        rule.DefaultSeverity.ShouldBe(DiagnosticSeverity.Warning);
        rule.HelpLinkUri.ShouldEndWith("/SharedKernel.Style.Analyzers/README.md#skstyle022", StringComparison.Ordinal);
        diagnostics.ShouldBeEmpty();
    }
}
