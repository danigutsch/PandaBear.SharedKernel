using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

public sealed partial class StyleAnalyzer
{
    private const string IntegrationEventTypeName = "SharedKernel.Messaging.IntegrationEvents.IIntegrationEvent";
    private const string IntegrationEventSuffix = "IntegrationEvent";

    private static readonly DiagnosticDescriptor IntegrationEventSuffixRule = new(
        StyleDiagnosticIds.IntegrationEventSuffix,
        title: "Integration event types should end with IntegrationEvent",
        messageFormat: "Integration event type '{0}' should end with 'IntegrationEvent'",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: false,
        description: "Types implementing IIntegrationEvent are the contract that crosses a service boundary; the IntegrationEvent suffix tells them apart from domain events and other messages. Enable this rule where the repository names its own event types. A type that has a generated partial declaration, such as a Protobuf message that protoc generates, takes its name from that schema and is not reported.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle022");

    private static void AnalyzeIntegrationEventSuffix(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        INamedTypeSymbol? integrationEventType)
    {
        if (integrationEventType is null
            || type.ContainingType is not null
            || type.IsAbstract
            || type.TypeKind is not (TypeKind.Class or TypeKind.Struct)
            || type.Name.EndsWith(IntegrationEventSuffix, StringComparison.Ordinal)
            || type.Locations.FirstOrDefault(static location => location.IsInSource) is not { } location
            || !type.AllInterfaces.Any(candidate => SymbolEqualityComparer.Default.Equals(candidate, integrationEventType))
            || type.DeclaringSyntaxReferences.Any(reference => GeneratedSource.Is(reference.SyntaxTree, context.CancellationToken)))
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(IntegrationEventSuffixRule, location, type.Name));
    }
}
