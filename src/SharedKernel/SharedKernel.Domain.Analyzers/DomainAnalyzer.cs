using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Domain.Analyzers;

/// <summary>
/// Reports diagnostics for SharedKernel domain-model encapsulation conventions.
/// </summary>
/// <remarks>
/// Referencing the analyzer marks a project as a domain-model project: every property is domain state
/// and every static class that only creates results is a domain error catalog. A build that references
/// it from every project makes the <c>SharedKernelDomainProject</c> property visible to the compiler.
/// A project that does not set it to true is then checked only inside its entities, aggregate roots
/// and value objects.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class DomainAnalyzer : DiagnosticAnalyzer
{
    private static readonly SymbolDisplayFormat TypeDisplayFormat = SymbolDisplayFormat.MinimallyQualifiedFormat;

    private static readonly DiagnosticDescriptor NonPrivateSetterRule = new(
        DomainDiagnosticIds.NonPrivateSetter,
        title: "Domain-model properties should not expose non-private setters",
        messageFormat: "Property '{0}' exposes a non-private setter; change domain state through an intent-revealing method and make the setter private",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Domain state should change only through behavior that protects invariants. Use a private setter, an init accessor, or a get-only property, and expose an intent-revealing method for each change.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Domain.Analyzers/README.md#skdom001");

    private static readonly DiagnosticDescriptor MutableCollectionExposureRule = new(
        DomainDiagnosticIds.MutableCollectionExposure,
        title: "Domain-model properties should not expose mutable collections",
        messageFormat: "Property '{0}' exposes mutable collection type '{1}'; expose IReadOnlyCollection<T> or IReadOnlyList<T> over a private collection and add intent-revealing methods",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Callers outside the assembly must not add, remove, or replace domain-owned items directly. Expose a read-only view and keep changes behind aggregate methods. Arrays and List<T> are left to CA1819 and CA1002.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Domain.Analyzers/README.md#skdom002");

    private static readonly DiagnosticDescriptor AmbientClockRule = new(
        DomainDiagnosticIds.AmbientClock,
        title: "Domain code should not read the ambient clock",
        messageFormat: "Use an injected TimeProvider instead of '{0}' so time is controllable in tests and the business time zone is explicit",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "DateTime.Now, UtcNow, Today and DateTimeOffset.Now, UtcNow read the machine clock and local time zone, which makes domain behavior hard to test and hides the business time zone. Pass the date or time in as an argument or use an injected TimeProvider. Guid.CreateVersion7() without a timestamp stamps the identifier with the same clock; pass the time, as in Guid.CreateVersion7(timeProvider.GetUtcNow()).",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Domain.Analyzers/README.md#skdom003");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(NonPrivateSetterRule, MutableCollectionExposureRule, AmbientClockRule, ErrorClassSuffixRule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static compilationContext =>
        {
            var scope = new DomainScope(compilationContext.Compilation, compilationContext.Options.AnalyzerConfigOptionsProvider.GlobalOptions);
            if (scope.IsEmpty)
            {
                return;
            }

            var collectionTypes = new MutableCollectionTypes(compilationContext.Compilation);
            compilationContext.RegisterSymbolAction(
                symbolContext => AnalyzeProperty(symbolContext, scope, collectionTypes),
                SymbolKind.Property);

            var result = compilationContext.Compilation.GetTypeByMetadataName("SharedKernel.Results.Result");
            var genericResult = compilationContext.Compilation.GetTypeByMetadataName("SharedKernel.Results.Result`1");
            if (scope.IsDomainProject && result is not null && genericResult is not null)
            {
                compilationContext.RegisterSymbolAction(
                    symbolContext => AnalyzeErrorClass(symbolContext, result, genericResult),
                    SymbolKind.NamedType);
            }

            if (compilationContext.Compilation.GetTypeByMetadataName("System.Guid") is { } guid)
            {
                compilationContext.RegisterOperationAction(
                    operationContext => AnalyzeIdentifierCreation(operationContext, scope, guid),
                    OperationKind.Invocation);
            }

            var dateTime = compilationContext.Compilation.GetTypeByMetadataName("System.DateTime");
            var dateTimeOffset = compilationContext.Compilation.GetTypeByMetadataName("System.DateTimeOffset");
            if (dateTime is null && dateTimeOffset is null)
            {
                return;
            }

            compilationContext.RegisterOperationAction(
                operationContext => AnalyzePropertyReference(operationContext, scope, dateTime, dateTimeOffset),
                OperationKind.PropertyReference);
        });
    }

    private static void AnalyzeProperty(SymbolAnalysisContext context, DomainScope scope, MutableCollectionTypes collectionTypes)
    {
        if (context.Symbol is not IPropertySymbol property || property.IsImplicitlyDeclared || property.IsOverride || !scope.Contains(property.ContainingType))
        {
            return;
        }

        ReportNonPrivateSetter(context, property);
        ReportMutableCollectionExposure(context, property, collectionTypes);
    }

    private static void AnalyzePropertyReference(
        OperationAnalysisContext context,
        DomainScope scope,
        INamedTypeSymbol? dateTime,
        INamedTypeSymbol? dateTimeOffset)
    {
        var reference = (IPropertyReferenceOperation)context.Operation;
        var property = reference.Property;
        if (!property.IsStatic || property.Name is not ("Now" or "UtcNow" or "Today"))
        {
            return;
        }

        var containingType = property.ContainingType;
        var isDateTime = SymbolEqualityComparer.Default.Equals(containingType, dateTime);
        var isDateTimeOffset = SymbolEqualityComparer.Default.Equals(containingType, dateTimeOffset)
            && property.Name is ("Now" or "UtcNow");
        if ((!isDateTime && !isDateTimeOffset) || !scope.Contains(context.ContainingSymbol.ContainingType))
        {
            return;
        }

        for (var parent = reference.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is INameOfOperation)
            {
                return;
            }
        }

        context.ReportDiagnostic(
            Diagnostic.Create(AmbientClockRule, reference.Syntax.GetLocation(), containingType.Name + "." + property.Name));
    }

    // The overload without a timestamp stamps the identifier with the machine clock.
    private static void AnalyzeIdentifierCreation(OperationAnalysisContext context, DomainScope scope, INamedTypeSymbol guid)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.Name == "CreateVersion7"
            && method.Parameters.IsEmpty
            && SymbolEqualityComparer.Default.Equals(method.ContainingType, guid)
            && scope.Contains(context.ContainingSymbol.ContainingType))
        {
            context.ReportDiagnostic(Diagnostic.Create(AmbientClockRule, invocation.Syntax.GetLocation(), "Guid.CreateVersion7()"));
        }
    }

    private static void ReportNonPrivateSetter(SymbolAnalysisContext context, IPropertySymbol property)
    {
        var setter = property.SetMethod;
        if (setter is null || setter.IsInitOnly)
        {
            return;
        }

        if (setter.DeclaredAccessibility == Accessibility.Private && property.ExplicitInterfaceImplementations.IsEmpty)
        {
            return;
        }

        var location = setter.Locations.FirstOrDefault() ?? property.Locations[0];
        context.ReportDiagnostic(Diagnostic.Create(NonPrivateSetterRule, location, property.Name));
    }

    private static void ReportMutableCollectionExposure(
        SymbolAnalysisContext context,
        IPropertySymbol property,
        MutableCollectionTypes collectionTypes)
    {
        if (!IsVisibleOutsideAssembly(property) || !collectionTypes.IsMutableCollection(property.Type))
        {
            return;
        }

        context.ReportDiagnostic(
            Diagnostic.Create(
                MutableCollectionExposureRule,
                property.Locations[0],
                property.Name,
                property.Type.ToDisplayString(TypeDisplayFormat)));
    }

    private static bool IsVisibleOutsideAssembly(ISymbol symbol)
    {
        for (var current = symbol; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }
}
