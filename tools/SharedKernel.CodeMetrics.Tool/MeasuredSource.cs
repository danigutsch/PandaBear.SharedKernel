using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>
/// The compilation of a built project. Generated source takes part so that every symbol resolves, but only written source is measured:
/// the project's own files, unless <c>.editorconfig</c> sets <c>generated_code = true</c> for them, and generated Razor code that maps to a
/// <c>.razor</c> file.
/// </summary>
internal sealed class MeasuredSource
{
    private readonly string _projectDirectory;
    private readonly HashSet<SyntaxTree> _generated;
    private readonly SuppressionArguments _suppressionArguments;

    /// <summary>Compiles the source of the project together with the output of its generators.</summary>
    /// <param name="build">The finished build of the project.</param>
    public MeasuredSource(ProjectBuild build)
    {
        _projectDirectory = build.ProjectDirectory;
        var arguments = CSharpCommandLineParser.Default.Parse(build.CompilerArguments, _projectDirectory, sdkDirectory: null);
        var written = arguments.SourceFiles.DistinctBy(static file => file.Path).Select(file => Parse(file.Path, arguments)).ToArray();
        var output = build.GeneratedFiles.Select(path => Parse(path, arguments)).ToArray();
        var setting = new GeneratedCodeSetting(arguments.AnalyzerConfigPaths);
        _generated = [.. output, .. written.Where(tree => setting.Marks(tree.FilePath))];
        Compilation = CSharpCompilation.Create(
            arguments.CompilationName,
            written.Concat(output),
            arguments.MetadataReferences.Select(reference =>
                MetadataReference.CreateFromFile(Path.Combine(_projectDirectory, reference.Reference), reference.Properties)),
            arguments.CompilationOptions.WithStrongNameProvider(new DesktopStrongNameProvider(arguments.KeyFileSearchPaths)));
        _suppressionArguments = new SuppressionArguments(Compilation);
    }

    /// <summary>Gets the compilation that resolves the symbols.</summary>
    public CSharpCompilation Compilation { get; }

    /// <summary>Gets the errors that would make the measurement incomplete.</summary>
    /// <returns>The compiler errors.</returns>
    public ImmutableArray<Diagnostic> Errors() =>
        [.. Compilation.GetDiagnostics().Where(static diagnostic =>
            diagnostic is { Severity: DiagnosticSeverity.Error, DefaultSeverity: DiagnosticSeverity.Error })];

    /// <summary>Gets the type declarations that contain written source.</summary>
    /// <returns>The declarations.</returns>
    public IEnumerable<TypeDeclarationSyntax> Types() =>
        Compilation.SyntaxTrees.SelectMany(static tree => tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            .Where(type => IsWritten(type) || type.Members.Any(IsWritten));

    /// <summary>Gets the names that the written members of a type declaration use, without those of nested types.</summary>
    /// <param name="type">The type declaration.</param>
    /// <returns>
    /// The names. The render method that Razor generates from markup is left out, and so are the arguments of a suppression or
    /// exemption: they name a rule and a reason for the analyzers, and the type works the same without them.
    /// </returns>
    public IEnumerable<SimpleNameSyntax> Names(TypeDeclarationSyntax type) =>
        type.DescendantNodes(node => node == type
                || (node is not BaseTypeDeclarationSyntax
                    && (node is not MemberDeclarationSyntax || IsWritten(node))
                    && !_suppressionArguments.Contains(node)))
            .OfType<SimpleNameSyntax>()
            .Where(IsWritten);

    /// <summary>Returns true when the node is written source.</summary>
    /// <param name="node">The node to check.</param>
    /// <returns>True for the project's own files that are not marked as generated, and for code that maps to a <c>.razor</c> file.</returns>
    public bool IsWritten(SyntaxNode node) => IsWritten(node.GetLocation());

    /// <summary>Gets the place of a declaration in the file it was written in.</summary>
    /// <param name="node">The declaration.</param>
    /// <returns>The path relative to the project, and the first and last line.</returns>
    public (string File, int Line, int EndLine) Place(SyntaxNode node)
    {
        var location = node.GetLocation();
        var span = Span(location);

        // WHY: A template in component code becomes many generated lines, so the declaration ends where its last written part does.
        var lastLine = _generated.Contains(node.SyntaxTree)
            ? Span(node.DescendantTokens().Select(static token => token.GetLocation()).Last(IsWritten)).EndLinePosition.Line
            : span.EndLinePosition.Line;
        var file = Path.GetRelativePath(_projectDirectory, Path.Combine(_projectDirectory, span.Path)).Replace(Path.DirectorySeparatorChar, '/');
        return (file, span.StartLinePosition.Line + 1, lastLine + 1);
    }

    /// <summary>Gets the line of a location in the file it was written in.</summary>
    /// <param name="location">The location.</param>
    /// <returns>The line number.</returns>
    public int Line(Location location) => Span(location).StartLinePosition.Line + 1;

    private bool IsWritten(Location location)
    {
        var tree = location.SourceTree!;
        if (!_generated.Contains(tree))
        {
            return true;
        }

        var span = location.GetMappedLineSpan();
        return span.HasMappedPath && span.Path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
            && tree.GetLineVisibility(location.SourceSpan.Start) != LineVisibility.Hidden;
    }

    private FileLinePositionSpan Span(Location location) =>
        _generated.Contains(location.SourceTree!) ? location.GetMappedLineSpan() : location.GetLineSpan();

    private static SyntaxTree Parse(string path, CSharpCommandLineArguments arguments)
    {
        using var stream = File.OpenRead(path);
        return CSharpSyntaxTree.ParseText(SourceText.From(stream, arguments.Encoding, arguments.ChecksumAlgorithm), arguments.ParseOptions, path);
    }
}
