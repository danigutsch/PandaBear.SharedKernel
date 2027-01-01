namespace SharedKernel.Domain.Analyzers.Tests.Unit;

/// <summary>Trait names and values shared by the domain analyzer tests.</summary>
internal static class TestTraits
{
    /// <summary>Component trait value that identifies the SharedKernel.Domain.Analyzers assembly.</summary>
    public const string DomainAnalyzersComponent = "SharedKernel.Domain.Analyzers";
    /// <summary>Capability trait value for the domain encapsulation rules.</summary>
    public const string DomainEncapsulationCapability = "DomainEncapsulation";
    /// <summary>Capability trait value for the domain naming rules.</summary>
    public const string DomainNamingCapability = "DomainNaming";
    /// <summary>Capability trait value for deciding which types belong to the domain model.</summary>
    public const string DomainScopeCapability = "DomainScope";
}
