using Microsoft.CodeAnalysis;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Identifiers and descriptors of the service-boundary rules.</summary>
internal static class ServiceBoundaryDiagnostics
{
    /// <summary>The diagnostic for ordinary HTTP from one catalogued service to another.</summary>
    public const string HttpId = "SKASPNET002";

    /// <summary>The diagnostic for a service-boundary catalog that cannot be used.</summary>
    public const string CatalogId = "SKASPNET003";

    /// <summary>The file name that marks an additional file as a service-boundary catalog.</summary>
    public const string CatalogFileName = "ServiceBoundaries.txt";

    private const string Category = "Architecture";
    private const string HelpLink = "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.AspNetCore.Analyzers/README.md";

    /// <summary>Reports ordinary HTTP from one catalogued service to another.</summary>
    public static readonly DiagnosticDescriptor HttpRule = new(
        HttpId,
        title: "Services should not call other catalogued services over ordinary HTTP",
        messageFormat: "Service '{0}' must not call service '{1}' over ordinary HTTP; "
            + "use a versioned integration event, explicit gRPC, or an in-process module call",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Services listed in ServiceBoundaries.txt communicate through integration events, explicitly approved gRPC, or in-process modules instead of ordinary service-to-service HTTP. The rule reports nothing without a catalog.",
        helpLinkUri: HelpLink + "#skaspnet002",
        customTags: WellKnownDiagnosticTags.NotConfigurable);

    /// <summary>Reports a catalog row that cannot be used.</summary>
    public static readonly DiagnosticDescriptor CatalogRule = new(
        CatalogId,
        title: "Invalid service-boundary catalog",
        messageFormat: "Invalid ServiceBoundaries.txt: {0}",
        category: Category,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Every row of ServiceBoundaries.txt must be well formed and unambiguous. The service-boundary rule reports nothing while the catalog is invalid.",
        helpLinkUri: HelpLink + "#skaspnet003",
        customTags: WellKnownDiagnosticTags.NotConfigurable);
}
