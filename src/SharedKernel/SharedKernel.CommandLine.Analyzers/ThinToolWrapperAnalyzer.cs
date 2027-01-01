using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.CommandLine.Analyzers;

/// <summary>
/// Reports implementation that a command-line tool executable holds itself instead of delegating it to a library: direct HTTP
/// requests and types that are neither its entry point nor part of its command line.
/// </summary>
/// <remarks>
/// Referencing the package from a project is the opt-in. A build that references it from every project makes the
/// <c>PackAsTool</c> property visible to the compiler, and the analyzer then reports only in projects that set it to true.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ThinToolWrapperAnalyzer : DiagnosticAnalyzer
{
    private const string HelpLinkBase =
        "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.CommandLine.Analyzers/README.md";

    private const string PackAsToolKey = "build_property.PackAsTool";

    private static readonly DiagnosticDescriptor ToolHttpRequestRule = new(
        CommandLineDiagnosticIds.ToolHttpRequest,
        title: "Tools delegate HTTP requests to a library client",
        messageFormat: "Move the HTTP request '{0}' into a client in a library and call that client from the tool",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A tool composes reusable clients. Sending the HTTP request belongs in a library, where it can be tested and reused without the tool.",
        helpLinkUri: HelpLinkBase + "#skcli001");

    private static readonly DiagnosticDescriptor ToolImplementationTypeRule = new(
        CommandLineDiagnosticIds.ToolImplementationType,
        title: "Tool executables declare only their command line",
        messageFormat: "Move type '{0}' out of the tool executable into a library",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A tool executable owns its entry point and the types that define or handle its commands and options. Every other type is implementation that belongs in a library.",
        helpLinkUri: HelpLinkBase + "#skcli002");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(ToolHttpRequestRule, ToolImplementationTypeRule);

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
            if (!IsTool(compilationContext.Options.AnalyzerConfigOptionsProvider.GlobalOptions))
            {
                return;
            }

            var compilation = compilationContext.Compilation;
            var httpClient = compilation.GetTypeByMetadataName("System.Net.Http.HttpClient");
            var invoker = compilation.GetTypeByMetadataName("System.Net.Http.HttpMessageInvoker");
            var jsonExtensions = compilation.GetTypeByMetadataName("System.Net.Http.Json.HttpClientJsonExtensions");
            if (httpClient is not null || invoker is not null || jsonExtensions is not null)
            {
                compilationContext.RegisterOperationAction(
                    operationContext => AnalyzeInvocation(operationContext, httpClient, invoker, jsonExtensions),
                    OperationKind.Invocation);
            }

            if (compilation.GetEntryPoint(compilationContext.CancellationToken) is { } entryPoint)
            {
                compilationContext.RegisterSymbolAction(
                    symbolContext => AnalyzeType(symbolContext, entryPoint.ContainingType),
                    SymbolKind.NamedType);
            }
        });
    }

    // The compiler sees the property only where the build makes it visible; it is then empty in a project that does not set it.
    private static bool IsTool(AnalyzerConfigOptions options) =>
        !options.TryGetValue(PackAsToolKey, out var packAsTool)
        || string.Equals(packAsTool, "true", StringComparison.OrdinalIgnoreCase);

    private static void AnalyzeType(SymbolAnalysisContext context, INamedTypeSymbol entryPointType)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (SymbolEqualityComparer.Default.Equals(type, entryPointType) || IsCommandLineType(type))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(ToolImplementationTypeRule, type.Locations[0], type.Name));
    }

    // A type is part of the command line when its declaration names a System.CommandLine type. A use inside a method body does not
    // count, so implementation does not become part of the command line by reading one parsed value.
    private static bool IsCommandLineType(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (IsFromCommandLine(current))
            {
                return true;
            }
        }

        return type.AllInterfaces.Any(IsFromCommandLine) || type.GetMembers().Any(static member => member switch
        {
            IFieldSymbol field => IsFromCommandLine(field.Type),
            IPropertySymbol property => IsFromCommandLine(property.Type),
            IMethodSymbol method => IsFromCommandLine(method.ReturnType) || method.Parameters.Any(static parameter => IsFromCommandLine(parameter.Type)),
            _ => false,
        });
    }

    private static bool IsFromCommandLine(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => IsFromCommandLine(array.ElementType),
        INamedTypeSymbol named => IsCommandLineNamespace(named.ContainingNamespace) || named.TypeArguments.Any(IsFromCommandLine),
        _ => false,
    };

    private static bool IsCommandLineNamespace(INamespaceSymbol? symbol)
    {
        for (var current = symbol; current is { IsGlobalNamespace: false }; current = current.ContainingNamespace)
        {
            if (current.Name == "CommandLine" && current.ContainingNamespace is { Name: "System", ContainingNamespace.IsGlobalNamespace: true })
            {
                return true;
            }
        }

        return false;
    }

    private static void AnalyzeInvocation(
        OperationAnalysisContext context,
        INamedTypeSymbol? httpClient,
        INamedTypeSymbol? invoker,
        INamedTypeSymbol? jsonExtensions)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod.ReducedFrom ?? invocation.TargetMethod;
        while (method.OverriddenMethod is { } overridden)
        {
            method = overridden;
        }

        var type = method.ContainingType;
        var symbols = SymbolEqualityComparer.Default;
        var isClientRequest = symbols.Equals(type, httpClient)
            && method.Name is "GetAsync" or "GetByteArrayAsync" or "GetStreamAsync" or "GetStringAsync"
                or "PostAsync" or "PutAsync" or "PatchAsync" or "DeleteAsync" or "Send" or "SendAsync";
        var isInvokerRequest = symbols.Equals(type, invoker) && method.Name is "Send" or "SendAsync";
        var isJsonRequest = method.IsExtensionMethod && symbols.Equals(type, jsonExtensions);
        if (isClientRequest || isInvokerRequest || isJsonRequest)
        {
            context.ReportDiagnostic(Diagnostic.Create(ToolHttpRequestRule, invocation.Syntax.GetLocation(), method.Name));
        }
    }
}
