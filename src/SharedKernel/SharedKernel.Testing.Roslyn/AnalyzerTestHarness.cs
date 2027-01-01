using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SharedKernel.Testing.Roslyn;

/// <summary>
/// Creates Roslyn compilations for analyzer test suites.
/// </summary>
public static class AnalyzerTestHarness
{
    private static readonly Lazy<ImmutableArray<MetadataReference>> TrustedPlatformReferences = new(CreateTrustedPlatformReferences);
    // A reference keeps the metadata of its file in native memory, so each file gets one for the life of the test host.
    private static readonly ConcurrentDictionary<string, MetadataReference> FileReferences = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates a preview C# compilation with trusted-platform and caller-provided references.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/>, <paramref name="defaultUsings"/>, <paramref name="assemblyName"/>, or <paramref name="path"/> is <see langword="null"/>.</exception>
    public static CSharpCompilation CreateCompilation(
        string source,
        string defaultUsings,
        IEnumerable<Assembly>? additionalReferenceAssemblies = null,
        string assemblyName = "SharedKernel.Testing.Roslyn.Dynamic",
        string path = "TestSource.cs")
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(defaultUsings);
        ArgumentNullException.ThrowIfNull(assemblyName);
        ArgumentNullException.ThrowIfNull(path);

        var syntaxTree = CSharpSyntaxTree.ParseText(
            defaultUsings + source,
            new CSharpParseOptions(LanguageVersion.Preview),
            path: path);

        return CSharpCompilation.Create(
            assemblyName,
            [syntaxTree],
            GetMetadataReferences(additionalReferenceAssemblies),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    /// <summary>
    /// Removes the xUnit assemblies that the test host brings into every compilation, so that a rule which treats test code differently
    /// sees production code.
    /// </summary>
    /// <param name="compilation">A compilation from <see cref="CreateCompilation"/>.</param>
    /// <returns>The compilation without a reference to an assembly whose file name starts with <c>xunit</c>.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="compilation"/> is <see langword="null"/>.</exception>
    public static CSharpCompilation WithoutTestFramework(this CSharpCompilation compilation)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        return compilation.RemoveReferences(compilation.References.Where(IsTestFramework));
    }

    /// <summary>Returns whether the reference is an xUnit assembly.</summary>
    internal static bool IsTestFramework(MetadataReference reference) =>
        Path.GetFileName(reference.Display)?.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Returns the cached metadata references for the runtime's trusted platform assemblies.</summary>
    internal static ImmutableArray<MetadataReference> GetTrustedPlatformReferences() => TrustedPlatformReferences.Value;

    private static IEnumerable<MetadataReference> GetMetadataReferences(IEnumerable<Assembly>? additionalReferenceAssemblies)
    {
        foreach (var reference in TrustedPlatformReferences.Value)
        {
            yield return reference;
        }

        foreach (var assembly in additionalReferenceAssemblies ?? [])
        {
            yield return FileReferences.GetOrAdd(assembly.Location, static path => MetadataReference.CreateFromFile(path));
        }
    }

    private static ImmutableArray<MetadataReference> CreateTrustedPlatformReferences()
    {
        var trustedPlatformAssemblies = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
        return string.IsNullOrWhiteSpace(trustedPlatformAssemblies)
            ? throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is required to create Roslyn test compilations.")
            : trustedPlatformAssemblies
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToImmutableArray();
    }
}
