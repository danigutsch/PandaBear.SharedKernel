using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports an assembly-level <c>InternalsVisibleTo</c> grant to an assembly that is not a test assembly (SKSTYLE030).</summary>
internal static class InternalsVisibleToAnalysis
{
    /// <summary>The analyzer-config key whose comma-separated name patterns replace <see cref="DefaultTestAssemblies"/>; a <c>;</c> starts a comment in an analyzer config file.</summary>
    internal const string TestAssembliesKey = "sharedkernel_style_internals_visible_to_test_assemblies";

    /// <summary>
    /// The default test-assembly name patterns: names ending in <c>Tests</c> (<c>.Tests</c>, <c>.UnitTests</c>,
    /// <c>.GeneratorTests</c>), names with a <c>.Tests.</c> segment (<c>.Tests.Unit</c>, <c>.Tests.Integration</c>), and the
    /// dynamic proxy assembly that Castle DynamicProxy, used by Moq and NSubstitute, emits for mocks of internal types.
    /// </summary>
    internal static readonly ImmutableArray<string> DefaultTestAssemblies = ["*Tests", "*.Tests.*", "DynamicProxyGenAssembly2"];

    private const string AttributeName = "System.Runtime.CompilerServices.InternalsVisibleToAttribute";

    /// <summary>The SKSTYLE030 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.InternalsVisibleToNonTestAssembly,
        title: "Grant InternalsVisibleTo only to test assemblies",
        messageFormat: "'{0}' grants InternalsVisibleTo to '{1}', which is not a test assembly; publish a documented API, move the code to its only user, or link a shared internal source file",
        category: "Design",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A grant between separately versioned assemblies is a hidden contract: it couples their versions and bypasses the public API baselines. Only test assemblies may see internals. A grant from an InternalsVisibleTo item in the project file is reported without a location; a hand-written attribute is reported where it is applied.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle030",
        customTags: [WellKnownDiagnosticTags.CompilationEnd]);

    /// <summary>Reports each grant of the compilation's assembly whose target is not a test assembly.</summary>
    /// <param name="context">The compilation analysis context.</param>
    internal static void Analyze(CompilationAnalysisContext context)
    {
        foreach (var attribute in context.Compilation.Assembly.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != AttributeName || attribute.ConstructorArguments.FirstOrDefault().Value is not string grant)
            {
                continue;
            }

            var target = TargetName(grant);
            var syntax = attribute.ApplicationSyntaxReference;
            var patterns = TestAssemblyPatterns(context.Options.AnalyzerConfigOptionsProvider, syntax?.SyntaxTree);
            if (patterns.Any(pattern => Matches(target, pattern)))
            {
                continue;
            }

            // The SDK writes InternalsVisibleTo items to a generated file, where a located diagnostic would be dropped.
            var location = syntax is null || GeneratedSource.Is(syntax.SyntaxTree, context.CancellationToken)
                ? Location.None
                : Location.Create(syntax.SyntaxTree, syntax.Span);
            context.ReportWrittenCode(Diagnostic.Create(Rule, location, context.Compilation.AssemblyName, target));
        }
    }

    /// <summary>Returns the assembly name of a grant, without a <c>, PublicKey=...</c> suffix.</summary>
    private static string TargetName(string grant)
    {
        var separator = grant.IndexOf(',');
        return (separator < 0 ? grant : grant.Substring(0, separator)).Trim();
    }

    private static ImmutableArray<string> TestAssemblyPatterns(AnalyzerConfigOptionsProvider optionsProvider, SyntaxTree? tree)
    {
        var options = tree is null ? optionsProvider.GlobalOptions : optionsProvider.GetOptions(tree);
        if (!options.TryGetValue(TestAssembliesKey, out var configured))
        {
            return DefaultTestAssemblies;
        }

        var patterns = configured.Split([','], StringSplitOptions.RemoveEmptyEntries)
            .Select(static pattern => pattern.Trim())
            .Where(static pattern => pattern.Length > 0)
            .ToImmutableArray();
        return patterns.IsEmpty ? DefaultTestAssemblies : patterns;
    }

    /// <summary>Matches an assembly name against a pattern in which <c>*</c> stands for any run of characters. Case counts, so <c>*Tests</c> does not match <c>Sample.Contests</c>.</summary>
    private static bool Matches(string name, string pattern) =>
        Regex.IsMatch(name, $@"\A{Regex.Escape(pattern).Replace(@"\*", ".*")}\z", RegexOptions.CultureInvariant);
}
