using System.Reflection;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Assertion helpers for the generator discovery report tests.</summary>
internal static class GeneratorDiscoveryReportTestsHelpers
{
    /// <summary>Asserts that every expected segment occurs in the text, each one after the previous one.</summary>
    public static void AssertOrdered(string actual, params string[] expectedSegments)
    {
        var currentIndex = -1;

        foreach (var expectedSegment in expectedSegments)
        {
            var nextIndex = actual.IndexOf(expectedSegment, currentIndex + 1, StringComparison.Ordinal);
            (nextIndex >= 0).ShouldBeTrue($"Expected segment not found: {expectedSegment}");
            (nextIndex > currentIndex).ShouldBeTrue($"Expected segment out of order: {expectedSegment}");
            currentIndex = nextIndex;
        }
    }

    /// <summary>Compiles the test source with the generated call graph source, loads it and returns the Json property of SharedKernel.Mediator.Generated.MediatorCallGraph.</summary>
    public static string LoadGeneratedCallGraphJson(string source, string generatedCallGraphSource)
    {
        const string runtimeUsings = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;

            """;
        var compilation = GeneratorTestHarness.CreateCompilation(
            [runtimeUsings + source, generatedCallGraphSource],
            assemblyName: "SharedKernel.Mediator.SourceGenerator.Tests.Unit.GeneratedCallGraphRuntime");
        var assembly = GeneratorTestHarness.LoadAssembly(compilation);
        var callGraphType = assembly.GetType("SharedKernel.Mediator.Generated.MediatorCallGraph", throwOnError: true)!;
        return (string)callGraphType
            .GetProperty("Json", BindingFlags.Public | BindingFlags.Static)!
            .GetValue(null)!;
    }
}
