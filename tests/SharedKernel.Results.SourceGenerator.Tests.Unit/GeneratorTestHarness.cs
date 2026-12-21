using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedHarness = SharedKernel.Testing.Roslyn.GeneratorTestHarness;

namespace SharedKernel.Results.SourceGenerator.Tests.Unit;

/// <summary>
/// Results-specific wrapper over the shared Roslyn test harness that builds compilations referencing the Results assembly and runs the error catalog generator.
/// </summary>
internal static class GeneratorTestHarness
{
    private const string GeneratedHintName = "SharedKernel.Results.Generated.ResultErrorCatalog.g.cs";

    private const string DefaultUsings = """
        using System;
        using SharedKernel.Results;

        """;

    /// <summary>
    /// Parses the source with default usings prepended and creates a compilation that references the Results assembly.
    /// </summary>
    /// <param name="source">The C# source to compile after the default using directives.</param>
    /// <param name="assemblyName">The name given to the compilation's assembly.</param>
    public static CSharpCompilation CreateCompilation(
        string source,
        string assemblyName = "SharedKernel.Results.SourceGenerator.Tests.Unit.Dynamic")
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(DefaultUsings + source, new CSharpParseOptions(LanguageVersion.Preview));

        return SharedHarness.CreateCompilation([syntaxTree], assemblyName, [MetadataReference.CreateFromFile(typeof(Result).Assembly.Location)]);
    }

    /// <summary>
    /// Runs the error catalog generator over the compilation and returns the driver's run result.
    /// </summary>
    /// <param name="compilation">The compilation the generator inspects.</param>
    public static GeneratorDriverRunResult RunGeneratorDriver(CSharpCompilation compilation) =>
        SharedHarness.Run(new ResultErrorCatalogGenerator(), compilation);

    /// <summary>
    /// Runs the error catalog generator over the compilation and returns the compilation that includes the generated sources.
    /// </summary>
    /// <param name="compilation">The compilation the generator inspects.</param>
    /// <param name="diagnostics">The diagnostics the generator reported.</param>
    public static CSharpCompilation RunGeneratorAndUpdate(
        CSharpCompilation compilation,
        out IReadOnlyList<Diagnostic> diagnostics)
    {
        SharedHarness.RunAndUpdate([new ResultErrorCatalogGenerator()], compilation, out var outputCompilation, out var generatorDiagnostics);
        diagnostics = generatorDiagnostics;
        return outputCompilation;
    }

    /// <summary>
    /// Returns the text of the generated error catalog file from the run result.
    /// </summary>
    /// <param name="runResult">The result of a generator driver run.</param>
    public static string GetGeneratedSource(GeneratorDriverRunResult runResult) =>
        SharedHarness.GetGeneratedSource(runResult, GeneratedHintName);

    /// <summary>
    /// Returns the only class declaration of the compilation's only syntax tree, with that tree's semantic model.
    /// </summary>
    /// <param name="compilation">A compilation whose source declares one class.</param>
    public static (ClassDeclarationSyntax Declaration, SemanticModel SemanticModel) GetSingleClass(CSharpCompilation compilation)
    {
        var syntaxTree = compilation.SyntaxTrees.Single();
        var declaration = syntaxTree.GetRoot(TestContext.Current.CancellationToken)
            .DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .ShouldHaveSingleItem();

        return (declaration, compilation.GetSemanticModel(syntaxTree));
    }

    /// <summary>
    /// Compiles the source with the error catalog generator and loads the emitted assembly.
    /// </summary>
    /// <param name="source">The C# source to compile after the default using directives.</param>
    /// <param name="assemblyName">The name given to the emitted assembly.</param>
    public static Assembly LoadGeneratedAssembly(string source, string assemblyName) =>
        Load(RunGeneratorAndUpdate(CreateCompilation(source, assemblyName), out _));

    /// <summary>
    /// Compiles the source without running the error catalog generator and loads the emitted assembly.
    /// </summary>
    /// <param name="source">The C# source to compile after the default using directives.</param>
    /// <param name="assemblyName">The name given to the emitted assembly.</param>
    public static Assembly LoadAssembly(string source, string assemblyName) =>
        Load(CreateCompilation(source, assemblyName));

    private static Assembly Load(CSharpCompilation compilation)
    {
        using var image = new MemoryStream();
        var emitResult = compilation.Emit(image);

        if (!emitResult.Success)
        {
            var errors = emitResult.Diagnostics
                .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .Select(static diagnostic => diagnostic.ToString());
            throw new InvalidOperationException(
                $"Compilation '{compilation.AssemblyName}' failed: {string.Join(Environment.NewLine, errors)}");
        }

        return Assembly.Load(image.ToArray());
    }
}
