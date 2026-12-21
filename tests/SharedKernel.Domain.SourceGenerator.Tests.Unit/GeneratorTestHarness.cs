using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedHarness = SharedKernel.Testing.Roslyn.GeneratorTestHarness;

namespace SharedKernel.Domain.SourceGenerator.Tests.Unit;

/// <summary>Builds compilations and runs the model identity and value object generators for the domain generator tests.</summary>
internal static class GeneratorTestHarness
{
    private const string DefaultUsings = """
        using SharedKernel.Domain;

        """;

    /// <summary>Parses the source with the Domain using prepended at preview language version and compiles it with a reference to the Domain assembly.</summary>
    public static CSharpCompilation CreateCompilation(string source)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(DefaultUsings + source, new CSharpParseOptions(LanguageVersion.Preview));

        return SharedHarness.CreateCompilation(
            [syntaxTree],
            "SharedKernel.Domain.SourceGenerator.Tests.Unit.Dynamic",
            [MetadataReference.CreateFromFile(typeof(IIdentified<>).Assembly.Location)]);
    }

    /// <summary>Runs ModelIdentityGenerator over the compilation and returns what it produced.</summary>
    public static DomainGeneration RunModelIdentityGenerator(CSharpCompilation compilation) =>
        Run(new ModelIdentityGenerator(), compilation);

    /// <summary>Runs ValueObjectGenerator over the compilation and returns what it produced.</summary>
    public static DomainGeneration RunValueObjectGenerator(CSharpCompilation compilation) =>
        Run(new ValueObjectGenerator(), compilation);

    private static DomainGeneration Run(IIncrementalGenerator generator, CSharpCompilation compilation)
    {
        var runResult = SharedHarness.RunAndUpdate([generator], compilation, out var outputCompilation, out _);
        return new DomainGeneration(runResult, outputCompilation);
    }

    /// <summary>Returns the text of the generated source file with the given hint name from the run result.</summary>
    public static string GetGeneratedSource(GeneratorDriverRunResult runResult, string hintName) =>
        SharedHarness.GetGeneratedSource(runResult, hintName);
}
