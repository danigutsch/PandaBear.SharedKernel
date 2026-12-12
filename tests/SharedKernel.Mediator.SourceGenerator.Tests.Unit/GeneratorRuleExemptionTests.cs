using SharedKernel.CodeAnalysis;
using SharedKernel.Mediator.GeneratorTests;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Tests that the generator honors a <see cref="RuleExemptionAttribute"/> for SKMED001 and SKMED020 and for no other rule.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DiscoveryCapability)]
public sealed class GeneratorRuleExemptionTests
{
    private const string Header = TestSources.DemoHeader + """
        using SharedKernel.CodeAnalysis;

        """;

    [Theory]
    [InlineData("""[RuleExemption("SKMED001", "The fixture invokes the behavior directly.")] public sealed record MissingTour(int Id) : IQuery<string>;""")]
    [InlineData("""[RuleExemption("skmed001", "The fixture invokes the behavior directly.")] public sealed record MissingTour(int Id) : IQuery<string>;""")]
    [InlineData("""[RuleExemption("SKMED001", "The fixture reads the stream directly.")] public sealed record MissingTour() : IStreamRequest<string>;""")]
    [InlineData("""public static class Fixtures { [RuleExemption("SKMED001", "The fixture invokes the behavior directly.")] public sealed record MissingTour(int Id) : IQuery<string>; }""")]
    public void An_exempted_request_without_a_handler_is_not_reported(string declaration)
    {
        // Act
        var diagnostics = GeneratorRuleExemptionScenario.Diagnostics(Header + declaration);

        // Assert
        diagnostics.ShouldNotContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MissingHandler);
    }

    [Theory]
    [InlineData("""[RuleExemption("SKMED020", "The fixture invokes the behavior directly.")] public sealed record MissingTour(int Id) : IQuery<string>;""")]
    [InlineData("""[RuleExemption("SKMED001", " ")] public sealed record MissingTour(int Id) : IQuery<string>;""")]
    [InlineData("""[RuleExemption("SKMED001", "The fixture invokes the behavior directly.")] public sealed record OtherTour(int Id) : IQuery<string>; public sealed record MissingTour(int Id) : IQuery<string>;""")]
    public void An_exemption_from_another_rule_without_a_reason_or_on_another_request_does_not_hide_a_missing_handler(string declaration)
    {
        // Act
        var diagnostics = GeneratorRuleExemptionScenario.Diagnostics(Header + declaration);

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MissingHandler
                                 && diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("global::Demo.MissingTour", StringComparison.Ordinal));
    }

    [Fact]
    public void An_exemption_from_a_missing_handler_does_not_hide_multiple_handlers()
    {
        // Arrange
        const string source = Header + """
            [RuleExemption("SKMED001", "The fixture invokes the behavior directly.")]
            public sealed record LookupTour(int Id) : IQuery<string>;

            public sealed class FirstHandler : IQueryHandler<LookupTour, string>
            {
                public ValueTask<string> Handle(LookupTour request, CancellationToken ct) => ValueTask.FromResult("first");
            }

            public sealed class SecondHandler : IQueryHandler<LookupTour, string>
            {
                public ValueTask<string> Handle(LookupTour request, CancellationToken ct) => ValueTask.FromResult("second");
            }
            """;

        // Act
        var diagnostics = GeneratorRuleExemptionScenario.Diagnostics(source);

        // Assert
        diagnostics.ShouldContain(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.MultipleHandlers);
    }

    [Theory]
    [InlineData("""[RuleExemption("SKMED020", "The fixture fixes the response type.")]""", false)]
    [InlineData("""[RuleExemption("SKMED001", "The fixture fixes the response type.")]""", true)]
    [InlineData("", true)]
    public void Only_an_exemption_from_the_arity_rule_hides_a_pipeline_with_one_type_parameter(string attribute, bool reported)
    {
        // Arrange
        var source = Header + TestSources.CreateTourWithHandler + $$"""
            {{attribute}}
            public sealed class ValidationBehavior<TRequest> : IPipelineBehavior<TRequest, int>
                where TRequest : IRequest<int>
            {
                public ValueTask<int> Handle(TRequest request, RequestHandlerContinuation<int> next, CancellationToken ct) => next();
            }
            """;

        // Act
        var diagnostics = GeneratorRuleExemptionScenario.Diagnostics(source);

        // Assert
        diagnostics.Any(static diagnostic => diagnostic.Id == MediatorDiagnosticIds.InvalidPipelineGenericArity).ShouldBe(reported);
    }
}
