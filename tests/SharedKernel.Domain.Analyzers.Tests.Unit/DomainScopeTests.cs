namespace SharedKernel.Domain.Analyzers.Tests.Unit;

/// <summary>Tests which types the domain rules check when a build references the analyzer from every project.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DomainScopeCapability)]
public sealed class DomainScopeTests
{
    [Theory]
    [InlineData("")]
    [InlineData("false")]
    public async Task Options_and_error_like_factories_of_another_project_are_not_domain_code(string domainProject)
    {
        // Act
        var diagnostics = await AnalyzerTestHarness.GetProjectDiagnostics(DomainScopeSources.WithoutDomainTypes, domainProject);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    public async Task Every_type_of_a_domain_project_is_domain_code(string domainProject)
    {
        // Act
        var diagnostics = await AnalyzerTestHarness.GetProjectDiagnostics(DomainScopeSources.WithoutDomainTypes, domainProject);

        // Assert
        diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal).ToArray()
            .ShouldBe(
            [
                DomainDiagnosticIds.NonPrivateSetter,
                DomainDiagnosticIds.MutableCollectionExposure,
                DomainDiagnosticIds.AmbientClock,
                DomainDiagnosticIds.AmbientClock,
                DomainDiagnosticIds.ErrorClassSuffix,
            ]);
    }

    [Theory]
    [InlineData("class Tour : SharedKernel.Domain.IEntity<int>")]
    [InlineData("class Tour : Entity")]
    [InlineData("class Tour : SharedKernel.Domain.IAggregateRoot")]
    [InlineData("class Tour : SharedKernel.Domain.ValueObject")]
    public async Task A_domain_type_outside_a_domain_project_is_domain_code(string declaration)
    {
        // Act
        var diagnostics = await AnalyzerTestHarness.GetProjectDiagnostics(DomainScopeSources.DomainType(declaration), string.Empty);

        // Assert
        diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal).ToArray()
            .ShouldBe(
            [
                DomainDiagnosticIds.NonPrivateSetter,
                DomainDiagnosticIds.NonPrivateSetter,
                DomainDiagnosticIds.MutableCollectionExposure,
                DomainDiagnosticIds.AmbientClock,
                DomainDiagnosticIds.AmbientClock,
            ]);
    }
}
