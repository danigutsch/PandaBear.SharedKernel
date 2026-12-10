using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using SharedKernel.Aspire.Analyzers;
using SharedKernel.AspNetCore.Analyzers;
using SharedKernel.Blazor.Analyzers;
using SharedKernel.CommandLine.Analyzers;
using SharedKernel.Domain.Analyzers;
using SharedKernel.EntityFrameworkCore.Analyzers;
using SharedKernel.IO.Analyzers;
using SharedKernel.Mediator.Analyzers;
using SharedKernel.Results.Analyzers;
using SharedKernel.Style.Analyzers;
using SharedKernel.Testing.Analyzers;

namespace SharedKernel.Mediator.Benchmarks;

/// <summary>Provides representative diagnostic-producing synthetic projects for the shipped analyzers.</summary>
internal static class AnalyzerRegressionWorkloads
{
    private const string EfModelSymbols = """
        namespace SharedKernel.EntityFrameworkCore
        {
            public static class UniqueRuleIndexBuilderExtensions { }
        }

        namespace Microsoft.EntityFrameworkCore
        {
            [AttributeUsage(AttributeTargets.Class)]
            public sealed class IndexAttribute(string property) : Attribute
            {
                public string Property { get; } = property;
                public bool IsUnique { get; set; }
            }
        }
        """;

    private const string CognitiveComplexityRule = "SKSTYLE020";

    private const string ServiceAssemblyName = "Contoso.Orders.Api";

    private const string ServiceBoundaries = $"""
        orders  | name     | Orders API
        orders  | assembly | {ServiceAssemblyName}
        orders  | resource | orders-api
        billing | name     | Billing API
        billing | assembly | Contoso.Billing.Api
        billing | resource | billing-api
        """;

    /// <summary>Creates one source workload per diagnostic analyzer at the requested scale.</summary>
    /// <param name="sourceCount">Number of repeated declarations or operations in a workload.</param>
    public static AnalyzerRegressionWorkload[] Create(int sourceCount) =>
    [
        new(new RuntimeEndpointBindingAnalyzer(),
            "using Microsoft.AspNetCore.Builder; using Microsoft.AspNetCore.Routing;\n"
            + Repeat(sourceCount, static id => $$"""
                public static class Routes{{id}}
                {
                    public static void Register(IEndpointRouteBuilder routes, Delegate handler)
                        => routes.MapGet("/sample", handler);
                }
                """)),
        new(new AspireAnalyzer(),
            "public class Resource { public Resource WithImageTag(string tag) => this; } "
            + "public class Host { public void Build(Resource resource) {"
            + string.Concat(Enumerable.Repeat("resource.WithImageTag(\"latest\");", sourceCount)) + "} }"),
        new(new BlazorAnalyzer(),
            "using Microsoft.AspNetCore.Components;\n" + Repeat(sourceCount, static id => $$"""
                public sealed class Page{{id}} : ComponentBase
                {
                    [Inject]
                    public SharedKernel.Mediator.ISender Sender { get; set; } = default!;
                }
                """)),
        new(new DomainAnalyzer(),
            Repeat(sourceCount, static id => $$"""
                public sealed class Tour{{id}}
                {
                    public DateTimeOffset Stamp() => DateTimeOffset.UtcNow;
                }
                """)),
        new(new EntityFrameworkCoreAnalyzer(),
            EfModelSymbols + "\n" + Repeat(sourceCount, static id => $$"""
                [Microsoft.EntityFrameworkCore.Index(nameof(Customer{{id}}.Email), IsUnique = true)]
                public sealed class Customer{{id}}
                {
                    public string Email { get; set; } = string.Empty;
                }
                """)),
        new(new IOAnalyzer(),
            "using System.Net.Http;\n" + Repeat(sourceCount, static id => $$"""
                public sealed class Intake{{id}}
                {
                    public Task<byte[]> Load(HttpContent content) => content.ReadAsByteArrayAsync();
                }
                """)),
        new(new MediatorAnalyzer(), AnalyzerBenchmarkSourceFactory.CreateSource(sourceCount, AnalyzerBenchmarkSourceFactory.ManyDiagnostics)),
        new(new ResultsAnalyzer(),
            "using SharedKernel.Results;\n" + Repeat(sourceCount, static id => $$"""
                public sealed class Handler{{id}}
                {
                    public void Execute() { Run(); }
                    private static Result Run() => Result.Ok();
                }
                """)),
        new(new StyleAnalyzer(),
            Repeat(sourceCount, static id => $"public class Clock{id} {{ public object ReadAsync() => DateTimeOffset.UtcNow; }}")),
        new(new RequireAsyncAnalyzer(),
            Repeat(sourceCount, static id => $$"""
                public sealed class Relay{{id}}
                {
                    public Task Pause(CancellationToken cancellationToken) => Task.Delay(1, cancellationToken);
                }
                """)),
        new(new CognitiveComplexityAnalyzer(),
            Repeat(sourceCount, static id => $$"""
                public sealed class Router{{id}}
                {
                    public int Route(int[] items, bool strict)
                    {
                        var total = 0;
                        foreach (var item in items)
                        {
                            if (item > 0)
                            {
                                for (var index = 0; index < item; index++)
                                {
                                    if (strict && index % 2 == 0)
                                    {
                                        total += index;
                                    }
                                    else if (index > 10 || !strict)
                                    {
                                        total -= index;
                                    }
                                }
                            }
                            else
                            {
                                while (total > 100)
                                {
                                    total = strict ? total / 2 : total - 1;
                                }
                            }
                        }

                        return total;
                    }
                }
                """))
        {
            DiagnosticOptions = ImmutableDictionary<string, ReportDiagnostic>.Empty.Add(CognitiveComplexityRule, ReportDiagnostic.Info),
        },
        new(new TestingAnalyzer(),
            "namespace Xunit { public class FactAttribute : Attribute {} } namespace Cases {"
            + Repeat(sourceCount, static id => $"public class Case{id} {{ [Xunit.Fact] public void BadName() {{ var sut = new object(); }} }}")
            + "}"),
        new(new ThinToolWrapperAnalyzer(),
            "using System.Net.Http;\npublic static class Program { public static void Main() { } }\n"
            + Repeat(sourceCount, static id => $$"""
                public sealed class Fetcher{{id}}
                {
                    public Task<string> Load(HttpClient client) => client.GetStringAsync("https://example.invalid/items");
                }
                """))
        {
            OutputKind = OutputKind.ConsoleApplication,
        },
        new(new ServiceBoundaryHttpAnalyzer(),
            "using System.Net.Http;\n" + Repeat(sourceCount, static id => $$"""
                public sealed class BillingGateway{{id}}
                {
                    public Task<string> Load(HttpClient client) => client.GetStringAsync("https://billing-api/invoices");
                }
                """))
        {
            AssemblyName = ServiceAssemblyName,
            AdditionalFiles = [new InMemoryAdditionalText("ServiceBoundaries.txt", ServiceBoundaries)],
        },
    ];

    private static string Repeat(int sourceCount, Func<string, string> declaration) =>
        string.Join(Environment.NewLine, Enumerable.Range(0, sourceCount)
            .Select(i => declaration(i.ToString(CultureInfo.InvariantCulture))));
}
