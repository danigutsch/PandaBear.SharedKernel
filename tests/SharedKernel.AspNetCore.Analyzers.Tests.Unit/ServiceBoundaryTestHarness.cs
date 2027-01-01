using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Builds compilations and runs the service-boundary analyzer with a catalog for its tests.</summary>
internal static class ServiceBoundaryTestHarness
{
    /// <summary>The identifier of the service-boundary HTTP rule.</summary>
    public const string HttpRuleId = "SKASPNET002";

    /// <summary>The identifier of the invalid-catalog rule.</summary>
    public const string CatalogRuleId = "SKASPNET003";

    /// <summary>The name that makes an additional file a service-boundary catalog.</summary>
    public const string CatalogPath = "ServiceBoundaries.txt";

    /// <summary>Assembly name of the Orders service.</summary>
    public const string OrdersApiAssemblyName = "Contoso.Orders.Api";

    /// <summary>Assembly name of the Billing service.</summary>
    public const string BillingApiAssemblyName = "Contoso.Billing.Api";

    /// <summary>The catalog of the two fixture services; Billing also hosts the Invoicing clients.</summary>
    public const string Catalog = """
        # service | kind | value
        orders  | name              | Orders API
        orders  | assembly          | Contoso.Orders.Api
        orders  | resource          | orders-api
        orders  | resource-constant | Contoso.Resources.ResourceNames.OrdersApi
        orders  | client-namespace  | Contoso.Orders.Contracts.Http

        billing | name              | Billing API
        billing | assembly          | Contoso.Billing.Api
        billing | resource          | billing-api
        billing | resource-constant | Contoso.Resources.ResourceNames.BillingApi
        billing | client-namespace  | Contoso.Billing.Contracts.Http
        billing | client-namespace  | Contoso.Invoicing.Contracts.Http
        billing | client-type       | Contoso.Invoicing.IInvoicingApiClient
        billing | client-type       | Contoso.Invoicing.InvoicingApiClient
        """;

    private const string DefaultUsings = """
        using System;
        using System.Net.Http;
        using System.Threading.Tasks;
        using Demo;
        using ServiceCollection = Demo.ServiceCollection;
        using Microsoft.Extensions.DependencyInjection;
        using Contoso.Invoicing;
        using Contoso.Resources;

        """;

    /// <summary>Compiles test source with the support source and throws if it has compiler errors.</summary>
    /// <param name="source">The C# source to compile after the default usings.</param>
    /// <param name="assemblyName">The assembly name, which decides the service the project belongs to.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    /// <param name="supportSource">The source of the types the test source refers to.</param>
    /// <returns>The compilation.</returns>
    /// <exception cref="InvalidOperationException">The sources do not compile.</exception>
    public static CSharpCompilation CreateCompilation(
        string source,
        string assemblyName = OrdersApiAssemblyName,
        string path = "TestSource.cs",
        string supportSource = ServiceBoundaryTestSupport.Source)
    {
        var compilation = AnalyzerTestHarness.CreateCompilation(
            source,
            DefaultUsings,
            assemblyName: assemblyName,
            path: path);
        var supportTree = CSharpSyntaxTree.ParseText(
            supportSource,
            new CSharpParseOptions(LanguageVersion.Preview),
            path: "ServiceBoundaryTestSupport.cs");
        var compilationWithSupport = compilation.AddSyntaxTrees(supportTree);
        var compilerErrors = compilationWithSupport.GetDiagnostics()
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();

        return compilerErrors.Length > 0
            ? throw new InvalidOperationException(
                "Analyzer test source did not compile:\n"
                + string.Join("\n", compilerErrors.Select(static diagnostic => diagnostic.ToString())))
            : compilationWithSupport;
    }

    /// <summary>Runs the service-boundary analyzer over test source and returns its diagnostics.</summary>
    /// <param name="source">The C# source to analyze after the default usings.</param>
    /// <param name="assemblyName">The assembly name, which decides the service the project belongs to.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    /// <param name="catalog">The text of <c>ServiceBoundaries.txt</c>, or null to pass no catalog.</param>
    /// <param name="supportSource">The source of the types the test source refers to.</param>
    /// <returns>The diagnostics of the analyzer.</returns>
    public static async Task<ImmutableArray<Diagnostic>> GetAnalyzerDiagnostics(
        string source,
        string assemblyName = OrdersApiAssemblyName,
        string path = "TestSource.cs",
        string? catalog = Catalog,
        string supportSource = ServiceBoundaryTestSupport.Source)
    {
        ImmutableArray<AdditionalText> additionalFiles = catalog is null ? [] : [new TestAdditionalText(CatalogPath, catalog)];
        return await GetAnalyzerDiagnostics(source, additionalFiles, assemblyName, path, supportSource).ConfigureAwait(false);
    }

    /// <summary>Runs the service-boundary analyzer over test source with the given additional files.</summary>
    /// <param name="source">The C# source to analyze after the default usings.</param>
    /// <param name="additionalFiles">The additional files of the project.</param>
    /// <param name="assemblyName">The assembly name, which decides the service the project belongs to.</param>
    /// <param name="path">The file path given to the syntax tree.</param>
    /// <param name="supportSource">The source of the types the test source refers to.</param>
    /// <returns>The diagnostics of the analyzer.</returns>
    public static async Task<ImmutableArray<Diagnostic>> GetAnalyzerDiagnostics(
        string source,
        ImmutableArray<AdditionalText> additionalFiles,
        string assemblyName = OrdersApiAssemblyName,
        string path = "TestSource.cs",
        string supportSource = ServiceBoundaryTestSupport.Source)
    {
        var compilation = CreateCompilation(source, assemblyName, path, supportSource);
        return await AnalyzerRun.GetDiagnostics(
            compilation,
            new ServiceBoundaryHttpAnalyzer(),
            additionalFiles,
            optionsProvider: null,
            TestContext.Current.CancellationToken).ConfigureAwait(false);
    }
}
