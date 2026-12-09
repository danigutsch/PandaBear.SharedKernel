using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>
/// Reports ordinary HTTP communication from one service to another service of the same repository, as the
/// <c>ServiceBoundaries.txt</c> additional file lists them.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ServiceBoundaryHttpAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        [ServiceBoundaryDiagnostics.HttpRule, ServiceBoundaryDiagnostics.CatalogRule];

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
            var parser = new ServiceBoundaryCatalogParser();
            var hasCatalog = false;
            foreach (var file in compilationContext.Options.AdditionalFiles.Where(IsCatalog))
            {
                hasCatalog = true;
                parser.Read(file, compilationContext.CancellationToken);
            }

            if (!hasCatalog)
            {
                return;
            }

            var errors = parser.Complete();
            if (errors.IsEmpty)
            {
                RegisterCallSites(compilationContext, parser.Catalog);
            }
            else
            {
                compilationContext.RegisterAdditionalFileAction(fileContext => ReportCatalogErrors(fileContext, errors));
            }
        });
    }

    private static bool IsCatalog(AdditionalText file)
    {
        return string.Equals(
            Path.GetFileName(file.Path),
            ServiceBoundaryDiagnostics.CatalogFileName,
            StringComparison.OrdinalIgnoreCase);
    }

    private static void RegisterCallSites(CompilationStartAnalysisContext context, ServiceBoundaryCatalog catalog)
    {
        var source = catalog.FindSource(context.Compilation.AssemblyName);
        if (source is null)
        {
            return;
        }

        var callSites = new HttpCallSites(
            catalog,
            source,
            context.Compilation.GetTypeByMetadataName(HttpSymbols.HttpClientJsonExtensionsMetadataName));
        context.RegisterOperationAction(callSites.AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterOperationAction(
            callSites.AnalyzeAssignment,
            OperationKind.SimpleAssignment,
            OperationKind.CoalesceAssignment);
    }

    private static void ReportCatalogErrors(
        AdditionalFileAnalysisContext context,
        ImmutableArray<ServiceBoundaryCatalogError> errors)
    {
        foreach (var error in errors)
        {
            if (string.Equals(error.Path, context.AdditionalFile.Path, StringComparison.Ordinal))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    ServiceBoundaryDiagnostics.CatalogRule,
                    Location.Create(error.Path, error.Span, error.LineSpan),
                    error.Message));
            }
        }
    }
}
