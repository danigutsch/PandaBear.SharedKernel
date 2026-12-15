using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.AspNetCore.Analyzers.Tests.Unit;

/// <summary>Runs the service-boundary analyzer while the compilation tries one way to switch a diagnostic off.</summary>
public static class DiagnosticSuppressionProbe
{
    private const string SourcePath = "/repository/src/TestSource.cs";
    private const string Call = "client.BaseAddress = new Uri(\"https+http://billing-api\");";

    /// <summary>A way to switch a diagnostic off.</summary>
    public enum Attempt
    {
        /// <summary>No attempt; the baseline.</summary>
        None,

        /// <summary><c>NoWarn</c> of the project, which the compiler turns into a specific diagnostic option of <c>Suppress</c>.</summary>
        NoWarn,

        /// <summary>A <c>dotnet_diagnostic.ID.severity = none</c> entry of an editorconfig file.</summary>
        EditorConfigSeverityNone,

        /// <summary>A <c>dotnet_diagnostic.ID.severity = none</c> entry of a global analyzer config file, the only one that reaches a diagnostic located in an additional file.</summary>
        GlobalConfigSeverityNone,

        /// <summary>A <c>dotnet_diagnostic.ID.severity = suggestion</c> entry of an editorconfig file.</summary>
        EditorConfigSeveritySuggestion,

        /// <summary>A <c>dotnet_analyzer_diagnostic.severity = none</c> entry that applies to every analyzer rule.</summary>
        EditorConfigAllAnalyzersNone,

        /// <summary>A <c>dotnet_analyzer_diagnostic.category-Architecture.severity = none</c> entry.</summary>
        EditorConfigCategoryNone,

        /// <summary>A <c>#pragma warning disable</c> around the statement.</summary>
        Pragma,

        /// <summary>A <c>SuppressMessage</c> attribute on the method.</summary>
        SuppressMessageOnMember,

        /// <summary>A <c>SuppressMessage</c> attribute on the assembly with a scope and target.</summary>
        SuppressMessageGlobal,
    }

    /// <summary>Runs the analyzer over a cross-service call, with the attempt applied, and returns the diagnostics that survive.</summary>
    public static async Task<ImmutableArray<Diagnostic>> Run(Attempt attempt, string catalog = ServiceBoundaryTestHarness.Catalog)
    {
        var statements = attempt == Attempt.Pragma
            ? $"#pragma warning disable {ServiceBoundaryTestHarness.HttpRuleId}\n{Call}\n#pragma warning restore {ServiceBoundaryTestHarness.HttpRuleId}"
            : Call;
        var source = ServiceBoundaryTestData.ConfigureSource(statements);
        if (attempt == Attempt.SuppressMessageOnMember)
        {
            source = source.Replace(
                "public static void Configure(",
                $"[System.Diagnostics.CodeAnalysis.SuppressMessage(\"Architecture\", \"{ServiceBoundaryTestHarness.HttpRuleId}\")]\n    public static void Configure(",
                StringComparison.Ordinal);
        }

        if (attempt == Attempt.SuppressMessageGlobal)
        {
            source = source.Replace(
                "namespace Contoso.Orders.Api;",
                $"[assembly: System.Diagnostics.CodeAnalysis.SuppressMessage(\"Architecture\", \"{ServiceBoundaryTestHarness.HttpRuleId}\", Scope = \"namespaceanddescendants\", Target = \"~N:Contoso.Orders.Api\")]\n\nnamespace Contoso.Orders.Api;",
                StringComparison.Ordinal);
        }

        var compilation = ServiceBoundaryTestHarness.CreateCompilation(source, path: SourcePath);
        var editorConfig = EditorConfig(attempt);
        var configSet = AnalyzerConfigSet.Create(new[] { AnalyzerConfig.Parse(editorConfig, "/repository/.editorconfig") });
        var specific = attempt == Attempt.NoWarn
            ? ImmutableDictionary<string, ReportDiagnostic>.Empty
                .Add(ServiceBoundaryTestHarness.HttpRuleId, ReportDiagnostic.Suppress)
                .Add(ServiceBoundaryTestHarness.CatalogRuleId, ReportDiagnostic.Suppress)
            : ImmutableDictionary<string, ReportDiagnostic>.Empty;
        compilation = compilation.WithOptions(
            compilation.Options
                .WithSpecificDiagnosticOptions(specific)
                .WithSyntaxTreeOptionsProvider(new ConfigSetTreeOptions(configSet)));

        ImmutableArray<AdditionalText> additionalFiles = [new TestAdditionalText(ServiceBoundaryTestHarness.CatalogPath, catalog)];
        return await AnalyzerRun.GetDiagnostics(
            compilation,
            new ServiceBoundaryHttpAnalyzer(),
            additionalFiles,
            new ConfigSetOptions(configSet),
            TestContext.Current.CancellationToken).ConfigureAwait(false);
    }

    private const string GlobalEntry =
        $"dotnet_diagnostic.{ServiceBoundaryTestHarness.HttpRuleId}.severity = none\ndotnet_diagnostic.{ServiceBoundaryTestHarness.CatalogRuleId}.severity = none";

    private static string EditorConfig(Attempt attempt)
    {
        var entry = attempt switch
        {
            Attempt.EditorConfigSeverityNone => $"dotnet_diagnostic.{ServiceBoundaryTestHarness.HttpRuleId}.severity = none\ndotnet_diagnostic.{ServiceBoundaryTestHarness.CatalogRuleId}.severity = none",
            Attempt.EditorConfigSeveritySuggestion => $"dotnet_diagnostic.{ServiceBoundaryTestHarness.HttpRuleId}.severity = suggestion\ndotnet_diagnostic.{ServiceBoundaryTestHarness.CatalogRuleId}.severity = suggestion",
            Attempt.EditorConfigAllAnalyzersNone => "dotnet_analyzer_diagnostic.severity = none",
            Attempt.EditorConfigCategoryNone => "dotnet_analyzer_diagnostic.category-Architecture.severity = none",
            _ => string.Empty,
        };
        return attempt == Attempt.GlobalConfigSeverityNone
            ? $"is_global = true\n{GlobalEntry}\n"
            : $"root = true\n\n[*.cs]\n{entry}\n";
    }

    private sealed class ConfigSetTreeOptions(AnalyzerConfigSet configSet) : SyntaxTreeOptionsProvider
    {
        public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) => GeneratedKind.Unknown;

        public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity) =>
            configSet.GetOptionsForSourcePath(tree.FilePath).TreeOptions.TryGetValue(diagnosticId, out severity);

        public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity) =>
            configSet.GlobalConfigOptions.TreeOptions.TryGetValue(diagnosticId, out severity);
    }

    private sealed class ConfigSetOptions(AnalyzerConfigSet configSet) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions => new Options(configSet.GlobalConfigOptions.AnalyzerOptions);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Options(configSet.GetOptionsForSourcePath(tree.FilePath).AnalyzerOptions);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Options(configSet.GetOptionsForSourcePath(textFile.Path).AnalyzerOptions);

        private sealed class Options(ImmutableDictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }
}
