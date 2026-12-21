using System.Reflection.Metadata;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>Locates the verified PDBs that name each source omitted by the coverage reports.</summary>
internal static class SymbolDocumentIndex
{
    /// <summary>Indexes only the unreported sources for a whole-repository check so their verified symbol files are read once to locate them.</summary>
    /// <exception cref="InvalidDataException">A file with a portable PDB signature has invalid metadata.</exception>
    public static Dictionary<string, List<string>> Read(string root, IEnumerable<string> paths, IEnumerable<string> symbols)
    {
        var index = paths.ToDictionary(static path => path, static _ => new List<string>(), StringComparer.Ordinal);
        if (index.Count == 0)
        {
            return index;
        }

        foreach (var file in symbols)
        {
            using var stream = File.OpenRead(RepositoryPath.Parse(file).ResolveUnder(root));
            if (!PortableSymbols.IsPortable(stream))
            {
                continue;
            }

            try
            {
                using var provider = MetadataReaderProvider.FromPortablePdbStream(stream);
                var reader = provider.GetMetadataReader();
                foreach (var handle in reader.Documents)
                {
                    var path = SourcePath(root, reader, reader.GetDocument(handle));
                    if (path is not null && index.TryGetValue(path, out var references))
                    {
                        references.Add(file);
                    }
                }
            }
            catch (BadImageFormatException exception)
            {
                throw new InvalidDataException(file + " is not a valid portable PDB.", exception);
            }
        }

        return index;
    }

    /// <summary>Resolves the portable document name to its repository-relative source path.</summary>
    public static string? SourcePath(string root, MetadataReader reader, Document document)
    {
        // WHY: Deterministic builds map the source root to /_/.
        var name = reader.GetString(document.Name).Replace('\\', '/');
        return CoberturaReport.Relative(name.StartsWith("/_/", StringComparison.Ordinal) ? name[3..] : name, root);
    }
}
